using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using MassiveDotNet.WebSocket.Events;
using MassiveDotNet.WebSocket.Internal;
using NodaTime;

namespace MassiveDotNet.WebSocket;

/// <summary>An authenticated stock stream. Each topic is its own sequence.</summary>
[SuppressMessage(
    "Naming",
    "CA1711:Identifiers should not have incorrect suffix",
    Justification = "\"Stream\" is this SDK's own domain term for a live market data feed "
        + "(MassiveStreamClient, MassiveStreamOptions), not System.IO.Stream; the name is "
        + "deliberate and consistent, not an accidental collision with the BCL suffix.")]
public sealed class MassiveStockStream : IAsyncDisposable
{
    // H2 (Task 12 pre-flight): throttled to at most one raise per this window, measured on the
    // injected clock rather than the wall clock, so a sustained overflow does not produce a
    // DropObserved (and, through the DI bridge, a log line) per dropped event.
    private static readonly Duration DropThrottleWindow = Duration.FromSeconds(1);

    // D-W20: its OWN window and its own state, deliberately not shared with DropThrottleWindow's.
    // A burst of buffer overflows and a burst of off-schema fields are different problems with
    // opposite remedies, so neither must be able to throttle the other into silence.
    private static readonly Duration MalformedThrottleWindow = Duration.FromSeconds(1);

    private readonly MassiveStreamConnection _connection;
    private readonly MassiveStreamOptions _options;
    private readonly IClock _clock;
    private readonly TickerPool _tickers;

    // F4 (Task 12 review round 1): called once, at the end of DisposeAsync, so the client that
    // opened this stream can drop its own reference. Without this, MassiveStreamClient._streams
    // only ever shrinks when the CLIENT itself disposes -- a consumer who opens and closes many
    // streams over the life of a long-running singleton (D28; this type's own remarks say
    // "long-lived and shared") pins a dead MassiveStreamConnection, a TickerPool, and every topic
    // buffer for each one, for the rest of the process.
    private readonly Action? _onDisposed;

    // H3(c) (Task 12 pre-flight): guards the check-create-register sequence in
    // GetOrCreateSink below. Two concurrent first-time callers could
    // otherwise both observe the field as null, each mint their own TopicSink, and each call
    // AddSink -- the second call silently overwrites the first in the connection's sink table,
    // which can leave the FIELD (written by whichever caller's assignment happened last) and the
    // connection's actual dispatch table (written by whichever caller's AddSink call happened
    // last) naming two DIFFERENT sinks, since those two "lasts" need not be the same caller. A
    // caller who then reads the field gets a Subscription the connection was never wired to
    // deliver to -- silently orphaned, receiving nothing, ever. Held only across the synchronous
    // mint-and-register, never across the network round trip that follows, and the sink each call
    // returns is the LOCAL value this lock resolved, not a later re-read of the field: re-reading
    // after the round trip is exactly what let two callers observe different "lasts" in the first
    // place (see StockStreamTests.ConcurrentFirstSubscribesToTheSameTopicAllReturnTheSameSubscription
    // and the Task 12 report for how this was watched failing before this fix).
    //
    // F5 (Task 12 review round 1): also guards _disposed, so GetOrCreate*Sink refuses -- naming
    // THIS type, not the internal MassiveStreamConnection a consumer cannot act on -- rather than
    // minting a sink it will discard, or letting a caller reach a connection that has already torn
    // itself down. Set under this same lock in DisposeAsync, the tightened pairing
    // MassiveStreamClient._streamsLock already uses (see its own remarks): a registration that
    // wins the lock first completes normally, and one that loses it either never started or is
    // refused outright -- no interleaving mints a sink nobody will ever complete.
    private readonly object _sinkLock = new();
    private TopicSink<StockTrade>? _trades;
    private TopicSink<StockQuote>? _quotes;
    private TopicSink<StockAggregate>? _secondAggregates;
    private TopicSink<StockAggregate>? _minuteAggregates;
    private TopicSink<StockImbalance>? _imbalances;
    private TopicSink<StockLimitUpLimitDown>? _limitUpLimitDown;
    private TopicSink<StockFairMarketValue>? _fairMarketValues;
    private bool _disposed;

    // Every sink this stream has created, in creation order, so disposal ends every sequence
    // without naming each topic. Naming them one by one is how a topic gets left out of DisposeAsync
    // and its consumer's `await foreach` parks forever. Guarded by _sinkLock, the same lock that
    // guards the fields above and _disposed.
    private readonly List<ITopicSink> _createdSinks = [];

    private readonly object _dropThrottleLock = new();
    private Instant? _lastDropObservedAt;

    private readonly object _malformedThrottleLock = new();
    private Instant? _lastMalformedObservedAt;

    internal MassiveStockStream(
        MassiveStreamConnection connection, MassiveStreamOptions options, IClock clock, Action? onDisposed = null)
    {
        _connection = connection;
        _options = options;
        _clock = clock;
        _tickers = new TickerPool(options.TickerPoolCapacity);
        _onDisposed = onDisposed;
    }

    /// <summary>How many times the underlying connection has been re-established.</summary>
    public int ReconnectCount => _connection.ReconnectCount;

    /// <summary>When the connection was last re-established.</summary>
    public Instant? LastReconnected => _connection.LastReconnected;

    /// <summary>
    /// How many times the server has evicted this connection to make room for another on the same
    /// key.
    /// </summary>
    /// <remarks>
    /// Eviction is the only documented disconnect cause that announces itself, and without this it
    /// is the one a consumer cannot tell apart from a slow-consumer close or a network drop. Read
    /// it from a <see cref="Reconnected"/> handler: reconnect is on by default, so an eviction
    /// normally ends in a reconnect rather than a stop, and <see cref="Faulted"/> -- which carries
    /// <see cref="MassiveStreamEvictedException"/> -- fires only for a stream configured not to
    /// reconnect (D42).
    /// <para>
    /// A rising count while <see cref="ReconnectCount"/> rises with it means something else is
    /// using this key: on stocks the older connection is the one closed, so two processes that both
    /// reconnect will keep displacing each other indefinitely. The SDK does not intervene -- the
    /// remedy is a second connection on the plan, or one fewer process, and neither is the SDK's
    /// call to make.
    /// </para>
    /// </remarks>
    public int EvictionCount => _connection.EvictionCount;

    /// <summary>
    /// What the server said the last time it evicted this connection, verbatim, or
    /// <see langword="null"/> if it never has.
    /// </summary>
    /// <remarks>
    /// Reported rather than categorised, as <see cref="MassiveStreamAuthenticationException.ServerMessage"/>
    /// is (D35). Unlike the pending cause behind <see cref="MassiveStreamEvictedException"/>, this
    /// is cumulative and survives every reconnect: it answers "has this stream ever been evicted",
    /// which is a different question from whether any particular drop was one.
    /// </remarks>
    public string? LastEvictionMessage => _connection.LastEvictionMessage;

    /// <summary>Raised after a reconnect, carrying the running count.</summary>
    /// <remarks>A reconnect means messages were missed; the protocol offers no way to recover them.</remarks>
    public event Action<int>? Reconnected
    {
        add => _connection.Reconnected += value;
        remove => _connection.Reconnected -= value;
    }

    // H1 (ruling override -- "the most important item in the task"): the brief exposed
    // Reconnected/ReconnectCount/LastReconnected but not this, even though Task 11 built an entire
    // single-terminal-stop path (MassiveStreamConnection.StopPermanently) whose whole purpose is
    // that a consumer learns WHY a stream stopped for good. Without forwarding it, a consumer sees
    // `await foreach` simply end and cannot tell an authentication failure from their own
    // disposal -- the design that counts drops has no business hiding gaps, arriving at the exact
    // layer facing the caller. Forwarded exactly as Reconnected already is, add/remove straight
    // through to the connection.
    /// <summary>Raised once the stream has stopped for good and will not reconnect.</summary>
    /// <remarks>
    /// Three terminal stops reach this: reconnect disabled, an authentication failure surfacing
    /// during a reconnect attempt, and a parse failure that is never reconnectable. Each raises
    /// this, with the exception that ended the stream, before completing every subscription's
    /// sequence -- so a consumer whose <c>await foreach</c> ends can learn why, rather than merely
    /// observing that it did.
    /// </remarks>
    public event Action<Exception>? Faulted
    {
        add => _connection.Faulted += value;
        remove => _connection.Faulted -= value;
    }

    /// <summary>
    /// Raised when a reconnect re-sent this stream's subscriptions and the server did not
    /// acknowledge all of them, carrying the pairs that went unacknowledged.
    /// </summary>
    /// <remarks>
    /// Degraded, not terminal, and distinct from <see cref="Faulted"/> for that reason: the socket
    /// is up and every acknowledged topic is still delivering, so no sequence ends. It exists
    /// because the server answers an unrecognised topic with silence rather than an error (D33), so
    /// a replay nobody checks can leave a topic unsubscribed on a connection
    /// <see cref="Reconnected"/> has already reported as healthy -- a stream that looks alive and
    /// delivers nothing, indistinguishable from a quiet market.
    /// <para>
    /// The pairs stay in the subscription registry, so the next reconnect replays them again. A
    /// consumer that wants them back sooner can re-subscribe, which is acknowledgement-counted the
    /// ordinary way and throws if the server ignores it again.
    /// </para>
    /// </remarks>
    public event Action<MassiveStreamSubscriptionException>? SubscriptionsLost
    {
        add => _connection.SubscriptionsLost += value;
        remove => _connection.SubscriptionsLost -= value;
    }

    /// <summary>
    /// Raised when a topic buffer overflowed and dropped an event, naming the topic's wire code
    /// and that topic's own running drop count, throttled to at most once a second so a sustained
    /// overflow does not produce an unbounded stream of notifications.
    /// </summary>
    /// <remarks>
    /// F7 (Task 12 review round 1): the count travels IN the event rather than requiring a caller
    /// to separately hold every subscription and read its own
    /// <see cref="MassiveTopicSubscription{T}.DroppedCount"/> -- the original signature took no
    /// topic at all, which left no correct way for the DI package's <c>LogStreamHealth</c> to
    /// report on more than one topic (see that method's own remarks). Every handler is invoked
    /// with its own try/catch (F1): a notification that something was dropped must never itself
    /// take down the whole live feed -- exactly the defect Task 11 fixed for
    /// <c>MassiveStreamConnection.Faulted</c>, twenty lines from this one.
    /// <para>
    /// The one-a-second throttle is shared across every topic on this stream, not scoped per topic:
    /// a sustained overflow on one topic can therefore delay, or entirely suppress, another topic's
    /// own report through this event. Nothing is lost to a consumer who reads
    /// <see cref="MassiveTopicSubscription{T}.DroppedCount"/> instead -- that counter stays exact
    /// per topic no matter what this event manages to raise.
    /// </para>
    /// </remarks>
    public event Action<string, long>? DropObserved;

    /// <summary>
    /// Raised when the wire sent a value a converter would not accept and the event was dropped,
    /// naming the topic's wire code, that topic's own running malformed count, and the exception
    /// saying which field and which value — throttled to at most once a second so a sustained
    /// off-schema field does not produce an unbounded stream of notifications.
    /// </summary>
    /// <remarks>
    /// Separate from <see cref="DropObserved"/> on purpose (D-W20), and not a duplicate of it. A
    /// drop is the consumer's own backpressure, fixed by raising
    /// <see cref="MassiveStreamOptions.TopicBufferCapacity"/> or doing less work in the loop; this
    /// is Massive's wire disagreeing with the SDK's schema, which the consumer cannot fix at all.
    /// Reporting both through one signal would hand them advice that cannot work.
    /// <para>
    /// The exception travels with the raise because it is the only route the refused value has out
    /// of the SDK. A malformed event was terminal until issue #65, so its message reached a
    /// consumer through <see cref="Faulted"/>; now that the connection survives, nothing else
    /// carries it. Every handler is invoked with its own try/catch (F1): a notification about one
    /// dropped event must never itself end the live feed.
    /// </para>
    /// <para>
    /// The one-a-second throttle is shared across every topic on this stream, not scoped per topic
    /// (D-W20): a sustained burst of malformed events on one topic can therefore delay, or entirely
    /// suppress, another topic's own report through this event. Nothing is lost to a consumer who
    /// reads <see cref="MassiveTopicSubscription{T}.MalformedCount"/> instead -- that counter stays
    /// exact per topic no matter what this event manages to raise.
    /// </para>
    /// </remarks>
    public event Action<string, long, JsonException>? MalformedObserved;

    /// <summary>Subscribes to tick-level trades.</summary>
    /// <param name="tickers">Symbols, or <c>*</c> for every symbol.</param>
    /// <param name="cancellationToken">Cancels the subscribe.</param>
    /// <returns>
    /// This stream's trade sequence. Calling again widens the ticker set and returns the same
    /// sequence, so a topic has one buffer and one consumer however many times it is called.
    /// </returns>
    /// <exception cref="ObjectDisposedException">The stream has been disposed.</exception>
    /// <exception cref="MassiveStreamSubscriptionException">
    /// The server acknowledged fewer subscriptions than were requested.
    /// </exception>
    public async Task<MassiveTopicSubscription<StockTrade>> SubscribeTradesAsync(
        IReadOnlyCollection<string> tickers,
        CancellationToken cancellationToken = default)
    {
        TopicSink<StockTrade> sink = GetOrCreateSink(ref _trades, StockTopic.Trades, new StockTradeConverter(_tickers));

        await _connection.SubscribeAsync(StockTopic.Trades.ToCode(), tickers, cancellationToken);

        return sink.Subscription;
    }

    /// <summary>Subscribes to NBBO quotes.</summary>
    /// <param name="tickers">Symbols, or <c>*</c> for every symbol.</param>
    /// <param name="cancellationToken">Cancels the subscribe.</param>
    /// <returns>This stream's quote sequence, on the same terms as trades.</returns>
    /// <exception cref="ObjectDisposedException">The stream has been disposed.</exception>
    /// <exception cref="MassiveStreamSubscriptionException">
    /// The server acknowledged fewer subscriptions than were requested.
    /// </exception>
    public async Task<MassiveTopicSubscription<StockQuote>> SubscribeQuotesAsync(
        IReadOnlyCollection<string> tickers,
        CancellationToken cancellationToken = default)
    {
        TopicSink<StockQuote> sink = GetOrCreateSink(ref _quotes, StockTopic.Quotes, new StockQuoteConverter(_tickers));

        await _connection.SubscribeAsync(StockTopic.Quotes.ToCode(), tickers, cancellationToken);

        return sink.Subscription;
    }

    // One creator for every topic. Holds the check-create-register sequence, the disposal refusal,
    // and the drop wiring in one place, so a new topic is a field and a call rather than another
    // copy of this body. The locking argument is unchanged and is documented on _sinkLock above:
    // the sink returned is the LOCAL value this lock resolved, never a re-read of the field after
    // the round trip, which is what let two concurrent first callers observe different winners.
    //
    // The converter is constructed by the caller even when the sink already exists, so a repeat
    // subscribe allocates one converter it discards. Subscribing is a network round trip that
    // happens once or twice per topic per process; the alternative is a factory delegate, which
    // allocates a closure on every call instead.
    private TopicSink<T> GetOrCreateSink<T>(
        ref TopicSink<T>? field, StockTopic topic, JsonConverter<T> converter)
    {
        lock (_sinkLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (field is null)
            {
                string topicCode = topic.ToCode();
                TopicSink<T> sink = new(topicCode, _options.TopicBufferCapacity, converter);

                sink.ItemDropped += () => OnItemDropped(topicCode, sink.Subscription.DroppedCount);
                sink.EventMalformed += error =>
                    OnEventMalformed(topicCode, sink.Subscription.MalformedCount, error);
                _connection.AddSink(sink);
                _createdSinks.Add(sink);
                field = sink;
            }

            return field;
        }
    }

    /// <summary>Subscribes to second-by-second aggregate bars.</summary>
    /// <param name="tickers">Symbols, or <c>*</c> for every symbol.</param>
    /// <param name="cancellationToken">Cancels the subscribe.</param>
    /// <returns>
    /// This stream's second-bar sequence. Calling again widens the ticker set and returns the same
    /// sequence, so a topic has one buffer and one consumer however many times it is called.
    /// </returns>
    /// <exception cref="ObjectDisposedException">The stream has been disposed.</exception>
    /// <exception cref="MassiveStreamSubscriptionException">
    /// The server acknowledged fewer subscriptions than were requested.
    /// </exception>
    public async Task<MassiveTopicSubscription<StockAggregate>> SubscribeSecondAggregatesAsync(
        IReadOnlyCollection<string> tickers,
        CancellationToken cancellationToken = default)
    {
        TopicSink<StockAggregate> sink = GetOrCreateSink(
            ref _secondAggregates,
            StockTopic.SecondAggregates,
            new StockAggregateConverter(_tickers, StockTopic.SecondAggregates.ToCode()));

        await _connection.SubscribeAsync(StockTopic.SecondAggregates.ToCode(), tickers, cancellationToken);

        return sink.Subscription;
    }

    /// <summary>Subscribes to minute-by-minute aggregate bars.</summary>
    /// <param name="tickers">Symbols, or <c>*</c> for every symbol.</param>
    /// <param name="cancellationToken">Cancels the subscribe.</param>
    /// <returns>
    /// This stream's minute-bar sequence, separate from the second-bar sequence even though both
    /// carry <see cref="StockAggregate"/>: sinks are keyed by wire code, not by type.
    /// </returns>
    /// <exception cref="ObjectDisposedException">The stream has been disposed.</exception>
    /// <exception cref="MassiveStreamSubscriptionException">
    /// The server acknowledged fewer subscriptions than were requested.
    /// </exception>
    public async Task<MassiveTopicSubscription<StockAggregate>> SubscribeMinuteAggregatesAsync(
        IReadOnlyCollection<string> tickers,
        CancellationToken cancellationToken = default)
    {
        TopicSink<StockAggregate> sink = GetOrCreateSink(
            ref _minuteAggregates,
            StockTopic.MinuteAggregates,
            new StockAggregateConverter(_tickers, StockTopic.MinuteAggregates.ToCode()));

        await _connection.SubscribeAsync(StockTopic.MinuteAggregates.ToCode(), tickers, cancellationToken);

        return sink.Subscription;
    }

    /// <summary>Subscribes to net order imbalance auction events.</summary>
    /// <param name="tickers">Symbols, or <c>*</c> for every symbol.</param>
    /// <param name="cancellationToken">Cancels the subscribe.</param>
    /// <returns>This stream's imbalance sequence, on the same terms as the other topics.</returns>
    /// <exception cref="ObjectDisposedException">The stream has been disposed.</exception>
    /// <exception cref="MassiveStreamSubscriptionException">
    /// The server acknowledged fewer subscriptions than were requested -- including every pair when
    /// the account's plan does not cover this topic, which the server refuses rather than ignores
    /// (issue #60).
    /// </exception>
    public async Task<MassiveTopicSubscription<StockImbalance>> SubscribeImbalancesAsync(
        IReadOnlyCollection<string> tickers,
        CancellationToken cancellationToken = default)
    {
        TopicSink<StockImbalance> sink = GetOrCreateSink(
            ref _imbalances, StockTopic.Imbalances, new StockImbalanceConverter(_tickers));

        await _connection.SubscribeAsync(StockTopic.Imbalances.ToCode(), tickers, cancellationToken);

        return sink.Subscription;
    }

    /// <summary>Subscribes to limit up-limit down price band events.</summary>
    /// <param name="tickers">Symbols, or <c>*</c> for every symbol.</param>
    /// <param name="cancellationToken">Cancels the subscribe.</param>
    /// <returns>This stream's band sequence, on the same terms as the other topics.</returns>
    /// <exception cref="ObjectDisposedException">The stream has been disposed.</exception>
    /// <exception cref="MassiveStreamSubscriptionException">
    /// The server acknowledged fewer subscriptions than were requested.
    /// </exception>
    public async Task<MassiveTopicSubscription<StockLimitUpLimitDown>> SubscribeLimitUpLimitDownAsync(
        IReadOnlyCollection<string> tickers,
        CancellationToken cancellationToken = default)
    {
        TopicSink<StockLimitUpLimitDown> sink = GetOrCreateSink(
            ref _limitUpLimitDown, StockTopic.LimitUpLimitDown, new StockLimitUpLimitDownConverter(_tickers));

        await _connection.SubscribeAsync(StockTopic.LimitUpLimitDown.ToCode(), tickers, cancellationToken);

        return sink.Subscription;
    }

    /// <summary>Subscribes to fair market value updates.</summary>
    /// <remarks>
    /// This topic is included only in Business plans. Connect using <see cref="MassiveFeeds.Business"/>.
    /// </remarks>
    /// <param name="tickers">Symbols, or <c>*</c> for every symbol.</param>
    /// <param name="cancellationToken">Cancels the subscribe.</param>
    /// <returns>This stream's fair market value sequence, on the same terms as the other topics.</returns>
    /// <exception cref="ObjectDisposedException">The stream has been disposed.</exception>
    /// <exception cref="MassiveStreamSubscriptionException">
    /// The server acknowledged fewer subscriptions than were requested. If the key or host lacks
    /// access to this topic, the server refuses the request and its own words appear in
    /// <see cref="MassiveStreamSubscriptionException.ServerMessage"/>.
    /// </exception>
    public async Task<MassiveTopicSubscription<StockFairMarketValue>> SubscribeFairMarketValuesAsync(
        IReadOnlyCollection<string> tickers,
        CancellationToken cancellationToken = default)
    {
        TopicSink<StockFairMarketValue> sink = GetOrCreateSink(
            ref _fairMarketValues, StockTopic.FairMarketValue, new StockFairMarketValueConverter(_tickers));

        await _connection.SubscribeAsync(StockTopic.FairMarketValue.ToCode(), tickers, cancellationToken);

        return sink.Subscription;
    }

    // The count carried is the subscription's own running total AT THE MOMENT of the drop that
    // triggered this call -- not necessarily the total once a whole burst has finished. The
    // throttle below is edge-triggered (raises on the first qualifying drop in a fresh window, then
    // silently discards every further call until the window elapses), and single-threaded (the
    // read loop is this stream's only writer), so there is no later point at which a throttled-out
    // call's own, more current count could still be reported: DropObservedIsThrottledToAtMostOncePerSecond
    // pins this by asserting the exact number, not just that a raise happened. This is unchanged
    // throttle behaviour, not new for F7 -- only the count now travels with the raise at all.
    private void OnItemDropped(string topicCode, long droppedCount)
    {
        Instant now = _clock.GetCurrentInstant();

        lock (_dropThrottleLock)
        {
            if (_lastDropObservedAt is { } last && now - last < DropThrottleWindow)
            {
                return;
            }

            _lastDropObservedAt = now;
        }

        EventRaiser.Raise(DropObserved, topicCode, droppedCount);
    }

    // The same edge-triggered throttle as OnItemDropped, with its own window and its own lock
    // (D-W20): the first qualifying event in a fresh window raises and every later one in that
    // window is discarded outright, so the count carried is the running total at that first event,
    // not the total once a burst has finished. Sharing the drop throttle's state would let a
    // buffer-overflow burst silence this, and the two report problems with opposite remedies.
    private void OnEventMalformed(string topicCode, long malformedCount, JsonException error)
    {
        Instant now = _clock.GetCurrentInstant();

        lock (_malformedThrottleLock)
        {
            if (_lastMalformedObservedAt is { } last && now - last < MalformedThrottleWindow)
            {
                return;
            }

            _lastMalformedObservedAt = now;
        }

        EventRaiser.Raise(MalformedObserved, topicCode, malformedCount, error);
    }

    // L1 (Task 14 ruling): an internal escape hatch so a live test can send a topic StockTopic
    // deliberately cannot express (D-W1) -- the enum exists precisely because the server silently
    // ignores a topic code it does not recognise, and the highest-value test in the streaming tier
    // proves that observation still holds. Internal so no consumer can reach it; #21's facades for
    // the other five markets get their own typed topics rather than reusing this.
    /// <summary>Subscribes by the raw wire topic code rather than the <see cref="StockTopic"/> enum.</summary>
    /// <param name="topicCode">The wire code, such as <c>T</c>, or one the enum cannot express.</param>
    /// <param name="tickers">Symbols, or <c>*</c> for every symbol.</param>
    /// <param name="cancellationToken">Cancels the subscribe.</param>
    /// <returns>A task completing once the server has acknowledged every pair.</returns>
    /// <exception cref="ObjectDisposedException">The stream has been disposed.</exception>
    /// <exception cref="MassiveStreamSubscriptionException">
    /// The server acknowledged fewer subscriptions than were requested -- including every pair, when
    /// it does not recognise <paramref name="topicCode"/> at all.
    /// </exception>
    internal Task SubscribeRawAsync(
        string topicCode, IReadOnlyCollection<string> tickers, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return _connection.SubscribeAsync(topicCode, tickers, cancellationToken);
    }

    /// <summary>Stops receiving a topic for the given symbols.</summary>
    /// <param name="topic">The topic.</param>
    /// <param name="tickers">The symbols to drop.</param>
    /// <param name="cancellationToken">Cancels the unsubscribe.</param>
    /// <returns>A task completing once the message has been sent.</returns>
    /// <exception cref="ObjectDisposedException">The stream has been disposed.</exception>
    public Task UnsubscribeAsync(
        StockTopic topic,
        IReadOnlyCollection<string> tickers,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return _connection.UnsubscribeAsync(topic.ToCode(), tickers, cancellationToken);
    }

    /// <summary>Closes the stream and ends every topic sequence.</summary>
    public async ValueTask DisposeAsync()
    {
        ITopicSink[] created;

        lock (_sinkLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            created = [.. _createdSinks];
        }

        // Completed here rather than left to the connection's own CompleteAllSinks: that runs only
        // after the read loop has been awaited, so relying on it would delay every consumer's
        // `await foreach` ending by the length of that drain. Complete() is TryComplete()
        // underneath, so the connection completing them again below is a no-op.
        foreach (ITopicSink sink in created)
        {
            sink.Complete();
        }

        await _connection.DisposeAsync();

        // F4: last, so the client only ever unregisters a stream that has genuinely finished
        // tearing itself down.
        _onDisposed?.Invoke();
    }
}
