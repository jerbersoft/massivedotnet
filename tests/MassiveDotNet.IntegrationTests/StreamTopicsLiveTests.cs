using MassiveDotNet.WebSocket;
using MassiveDotNet.WebSocket.Events;
using Xunit;

namespace MassiveDotNet.IntegrationTests;

/// <summary>
/// Pins the stock stream topic codes, entitlements and timestamp units observed on the live
/// service for issues #21 and #58.
/// </summary>
/// <remarks>
/// An acknowledgement is the strongest evidence available that a topic code is right, because the
/// server answers a code it does not recognise with silence — no acknowledgement and no error
/// (D33). A subscribe that returns rather than throwing is therefore a positive result, not the
/// absence of a negative one.
/// </remarks>
[Collection(SharedStocksSocket.Name)]
public sealed class StreamTopicsLiveTests : LiveApiTest
{
    private static MassiveStreamOptions Options(LivePlan? plan = null)
    {
        LiveCredentials.Require(plan);

        return new MassiveStreamOptions { ApiKey = LiveCredentials.ApiKey! };
    }

    private static MassiveStreamOptions BusinessOptions()
    {
        MassiveStreamOptions options = Options(LivePlan.Business);
        options.Feed = MassiveFeeds.Business;
        return options;
    }

    /// <summary>
    /// Pinned observation, 2026-09-08: the service acknowledges <c>A</c>, <c>AM</c> and
    /// <c>LULD</c>. No assertion is made that data arrives — the market is closed outside trading
    /// hours, and a test that passes only during them fails for a reason unrelated to the SDK.
    /// </summary>
    /// <remarks>
    /// Needs a personal plan: a Stocks Business key is refused <c>A</c> on the real-time feed with
    /// "You don't have access real-time data", observed 2026-12-16.
    /// </remarks>
    [Fact]
    public async Task TheAggregateAndBandTopicCodesAreAcknowledged()
    {
        await using MassiveStreamClient client = new(Options(LivePlan.Personal));
        await using MassiveStockStream stream = await client.ConnectStocksAsync(Ct);

        await stream.SubscribeSecondAggregatesAsync(["AAPL"], Ct);
        await stream.SubscribeMinuteAggregatesAsync(["AAPL"], Ct);
        await stream.SubscribeLimitUpLimitDownAsync(["AAPL"], Ct);

        Assert.Equal(0, stream.ReconnectCount);
    }

    /// <summary>
    /// Pinned observation, 2026-09-08: this key is not entitled to the imbalance topic. The server
    /// answers <c>{"ev":"status","status":"error","message":"not authorized"}</c> rather than the
    /// <c>success</c> a subscribe expects, so the acknowledgement count falls short and the
    /// subscribe throws.
    /// </summary>
    /// <remarks>
    /// D21's posture: the observation is pinned and dated so it flips the day the entitlement
    /// changes, where a skip would read as green.
    /// <para>
    /// Moved by #60, which is what this test was written to force. It previously pinned only the
    /// type and the parameter, because the message then claimed the server "ignores a topic code it
    /// does not recognise" — the inference it makes from silence, and not what happened here. The
    /// server's own words are now carried through verbatim, so they are what this asserts: this is
    /// the test that flips the day Massive rewords the refusal, and the SDK reports what it says
    /// rather than categorising it (D37).
    /// </para>
    /// </remarks>
    [Fact]
    public async Task TheImbalanceTopicIsStillNotAuthorizedOnThisKey()
    {
        await using MassiveStreamClient client = new(Options());
        await using MassiveStockStream stream = await client.ConnectStocksAsync(Ct);

        MassiveStreamSubscriptionException error =
            await Assert.ThrowsAsync<MassiveStreamSubscriptionException>(() =>
                stream.SubscribeImbalancesAsync(["AAPL"], Ct));

        Assert.Equal("NOI.AAPL", error.Parameters);
        Assert.Equal(1, error.Unacknowledged);

        // Verbatim, as observed on 2026-09-08. A fixture cannot make this claim: it asserts the SDK
        // agrees with a recording, where this asserts the service still says what it said.
        Assert.Equal("not authorized", error.ServerMessage);
        Assert.Contains("not authorized", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Pinned observation, 2026-09-08: <c>LULD</c>'s <c>t</c> is Unix nanoseconds, against the
    /// documentation's own prose claiming milliseconds (D-W15). This is the test that flips the day
    /// either the wire or the documentation moves.
    /// </summary>
    /// <remarks>
    /// Band updates flow continuously during regular hours and not at all outside them, so this
    /// skips rather than fails when no event arrives within the window — an honest report to a
    /// person reading the output, not a false signal, since a run outside market hours proves
    /// nothing either way.
    /// <para>
    /// Needs a personal plan: a Stocks Business key is refused <c>LULD.*</c> on the real-time feed
    /// with "not authorized", observed 2026-12-16.
    /// </para>
    /// </remarks>
    [Fact]
    public async Task ALiveBandUpdateCarriesANanosecondTimestamp()
    {
        await using MassiveStreamClient client = new(Options(LivePlan.Personal));
        await using MassiveStockStream stream = await client.ConnectStocksAsync(Ct);

        MassiveTopicSubscription<StockLimitUpLimitDown> bands =
            await stream.SubscribeLimitUpLimitDownAsync(["*"], Ct);

        using CancellationTokenSource window = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        window.CancelAfter(NodaTime.Duration.FromSeconds(30).ToTimeSpan());

        StockLimitUpLimitDown? observed = null;

        try
        {
            await foreach (StockLimitUpLimitDown band in bands.WithCancellation(window.Token))
            {
                observed = band;
                break;
            }
        }
        catch (OperationCanceledException)
        {
            // Falls through to the skip below.
        }

        Assert.SkipWhen(
            observed is null,
            "No limit up-limit down event arrived within 30 seconds. Band updates flow only during "
                + "regular trading hours, so this proves nothing outside them.");

        // Read as milliseconds, a nanosecond value of this magnitude lands roughly fifty-six
        // million years out, so the year is what distinguishes the two readings.
        int year = observed!.Value.Timestamp.InUtc().Year;

        Assert.InRange(year, 2020, 2100);
    }

    /// <summary>
    /// On 2026-11-19, <c>wss://business.massive.com/stocks</c> acknowledged <c>FMV</c> and sent
    /// 22,794 events in a 10-second wildcard listen at about 11:15 ET. On 2026-12-16, it
    /// acknowledged <c>FMV</c> again and sent 60 AAPL events after the close at about 17:18 ET,
    /// each with a 19-digit <c>t</c>.
    /// </summary>
    /// <remarks>
    /// On 2026-11-19, the same key received <c>not authorized</c> for <c>FMV</c> on
    /// <c>socket.massive.com</c>, <c>delayed.massive.com</c> and <c>delayed-business.massive.com</c>.
    /// On 2026-12-16, <c>delayed-business.massive.com</c> again returned <c>not authorized</c> for
    /// <c>FMV</c>.
    /// </remarks>
    [Fact]
    public async Task TheFairMarketValueTopicCodeIsAcknowledgedOnTheBusinessFeed()
    {
        await using MassiveStreamClient client = new(BusinessOptions());
        await using MassiveStockStream stream = await client.ConnectStocksAsync(Ct);

        await stream.SubscribeFairMarketValuesAsync(["AAPL"], Ct);

        Assert.Equal(0, stream.ReconnectCount);
    }

    /// <summary>
    /// On 2026-11-19, <c>wss://business.massive.com/stocks</c> acknowledged <c>FMV</c> and sent
    /// 22,794 events in a 10-second wildcard listen at about 11:15 ET. On 2026-12-16, it
    /// acknowledged <c>FMV</c> again and sent 60 AAPL events after the close at about 17:18 ET.
    /// Every <c>t</c> in that listen had 19 digits, consistent with Unix nanoseconds.
    /// </summary>
    /// <remarks>
    /// On 2026-11-19, the same key received <c>not authorized</c> for <c>FMV</c> on
    /// <c>socket.massive.com</c>, <c>delayed.massive.com</c> and <c>delayed-business.massive.com</c>.
    /// On 2026-12-16, <c>delayed-business.massive.com</c> again returned <c>not authorized</c> for
    /// <c>FMV</c>.
    /// </remarks>
    [Fact]
    public async Task ALiveFairMarketValueCarriesANanosecondTimestamp()
    {
        await using MassiveStreamClient client = new(BusinessOptions());
        await using MassiveStockStream stream = await client.ConnectStocksAsync(Ct);

        MassiveTopicSubscription<StockFairMarketValue> values =
            await stream.SubscribeFairMarketValuesAsync(["*"], Ct);

        using CancellationTokenSource window = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        window.CancelAfter(NodaTime.Duration.FromSeconds(30).ToTimeSpan());

        StockFairMarketValue? observed = null;

        try
        {
            await foreach (StockFairMarketValue value in values.WithCancellation(window.Token))
            {
                observed = value;
                break;
            }
        }
        catch (OperationCanceledException) when (window.IsCancellationRequested && !Ct.IsCancellationRequested)
        {
            long malformedCount = values.MalformedCount;

            if (malformedCount != 0)
            {
                Assert.Fail(
                    $"Fair market value frames arrived and were refused as malformed. Count was {malformedCount}.");
            }

            Assert.Skip("No fair market value event arrived within 30 seconds.");
        }

        StockFairMarketValue update = Assert.NotNull(observed);
        Assert.True(
            update.TimestampNanoseconds > 1_000_000_000_000_000_000,
            $"Expected Unix nanoseconds, received {update.TimestampNanoseconds}.");
        Assert.InRange(update.Timestamp.InUtc().Year, 2020, 2100);
    }
}
