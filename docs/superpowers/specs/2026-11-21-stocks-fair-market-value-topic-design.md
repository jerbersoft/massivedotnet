# A seventh stocks topic: fair market value (`FMV`)

Issue #58. Touches `MassiveDotNet.WebSocket` only. A small change: one topic, built the way the
other six are.

**Status: approved by the owner on 2026-11-21. Nothing is built.**

## Why

A base Business licence streams two things for stocks and refuses the rest. Observed on a Business
key on 2026-11-19, on `wss://business.massive.com/stocks`:

| Topic | Answer |
|-------|--------|
| `T.*`, `Q.*` | `not authorized` |
| `A.*` | `not authorized` |
| `AM.*` | subscribed; one bar per ticker per minute |
| `FMV.*` | subscribed; 22,794 events in a 10-second wildcard listen at about 11:15 ET |

So on that licence fair market value is the only real-time price, and the SDK cannot deliver it:
`StockTopic` has no member for it, and `SubscribeRawAsync` is internal and returns no sequence. A
Business consumer has minute bars and nothing between them.

Everything else a Business licence uses is already here: both hosts (`MassiveFeeds.Business`,
`MassiveFeeds.DelayedBusiness`), the six other topics, and REST, which is the same host and the
same routes on every plan.

## What is established, and what is not

**Established.**

- Massive documents seven stocks stream topics, and `FMV` is the only one `StockTopic` lacks
  (documentation index read 2026-11-21).
- The documented message has four fields: `ev` (`"FMV"`), `sym`, `fmv` (a number) and `t` (an
  integer). The documented endpoint is `wss://business.massive.com/stocks`, and the topic is
  Business-only.
- **FMV is scoped to a market, which answers the question #58 left open.** #58 took it to be one
  topic on the business feed, outside any market path. The documentation gives it a page per market
  (stocks, options, forex, crypto), the stocks page names the `/stocks` path, and the 2026-11-19
  subscribe was made on that path. It belongs on the market's own facade.
- The same key was answered `not authorized` for `FMV.*` on `socket.massive.com`,
  `delayed.massive.com` and `delayed-business.massive.com`. That key carried no delayed expansion,
  so the last of the three says nothing about a key that does.
- `t` arrived in Unix nanoseconds on 2026-11-19. A probe that read it as milliseconds computed a
  lag of about −3 × 10^13 minutes, which is a value near 1.795 × 10^18.

**Not established.**

- The documentation contradicts itself on `t`: its prose says nanoseconds and its published sample
  carries thirteen digits (`1678220098130`). The same class of defect as `LULD` (D-W15).
- No raw frame was kept from the probe, so whether the wire carries more than the four documented
  fields is unknown. The walk skips what a converter does not read, so an extra field is harmless.
- Whether `FMV` publishes before 09:30 and after 16:00 ET. The documentation does not say. It does
  not change this design.
- What a key with no Business plan is told on the Business host: an authentication failure, or a
  refused subscribe. Not probed.

## Approaches considered

1. **A typed seventh topic** (chosen). The pattern exists six times. The change is one enum member,
   one struct, one converter and one method.
2. **Make `SubscribeRawAsync` public and hand back raw frames.** Rejected. A consumer would parse
   the JSON itself, outside `StreamEventWalk`, with no malformed count and no pooled tickers, and
   D-W1 made topics an enum because a mistyped code fails in silence.
3. **The consumer opens its own socket for `FMV`.** Rejected. A plan allows one connection per
   cluster, so a second socket on the Business host evicts the one carrying minute bars (D42), and
   it would write authentication, reconnect and backpressure a second time.

The owner decided on 2026-11-21 that the SDK change comes first. Between these three there is one
sensible way.

## Decisions

Each takes the next free `D-W` number when the plan is written.

### FMV sits on `MassiveStockStream`

`StockTopic.FairMarketValue`, wire code `FMV`, and
`MassiveStockStream.SubscribeFairMarketValuesAsync(tickers, cancellationToken)` returning
`MassiveTopicSubscription<StockFairMarketValue>`. A caller reaches it by connecting with
`Feed = MassiveFeeds.Business`, exactly as for any other topic on that host.

Acknowledgement counting (D33), the bounded drop-oldest buffer (D34), the verbatim refusal (D37),
the malformed-field drop (D39) and reconnect replay apply unchanged: they belong to the sink and
the connection, not to the topic. `UnsubscribeAsync(StockTopic.FairMarketValue, …)` needs nothing
new.

The other markets' fair market value goes on their own facades when those exist. This change
references #58 and does not close it.

### The event is a struct of three members

```csharp
public readonly record struct StockFairMarketValue
{
    public required string Ticker { get; init; }       // sym, interned
    public double Value { get; init; }                 // fmv
    public long TimestampNanoseconds { get; init; }    // t
    public Instant Timestamp => Epoch.FromNanoseconds(TimestampNanoseconds);
}
```

A struct because it is tick-level and high-volume (D4). `double` because prices are `double`
throughout the SDK (D38), and the REST snapshot already exposes the same quantity as
`TickerSnapshot.FairMarketValue`, a `double?`. The raw epoch value with its unit in the name (D5),
as `StockLimitUpLimitDown` carries it.

### `t` is read as nanoseconds, and a live test pins it

The treatment `LULD` got: the property is `TimestampNanoseconds`, its documentation says the
published sample disagrees and gives the date of the observation, and a live test asserts the year
of a real event, so it flips the day the wire or the documentation moves.

### A frame with no `fmv` is malformed

The converter throws for a missing `sym`, as every converter does, and also for a missing `fmv`.
The other converters let an absent number read as zero. Here the number is the whole event, and a
fair value of zero is a wrong price that deserializes cleanly. The throw costs one dropped event,
counted on `MalformedCount` (D39).

This departs from precedent. It is the one call in this document the owner may want to overturn.

### No host check on the client

`FMV` is refused out loud on every host observed but the Business one, so the server's own words
reach the caller through `MassiveStreamSubscriptionException.ServerMessage` (D37). The SDK does not
pair topics with hosts: entitlements move, and the posture is that the server rejects (D9). The
method's documentation says the topic is Business-only and names `MassiveFeeds.Business`.

## Scope

- `StockTopic.cs`: the member and its `ToCode` arm.
- `Events/StockFairMarketValue.cs`: the struct.
- `Internal/StockFairMarketValueConverter.cs`: hand-written over `StreamEventWalk` (D36). It reads
  `sym`, `fmv` and `t`, skips anything else, and writes all three back with `ev`.
- `MassiveStockStream.cs`: the sink field and the subscribe method.
- `PublicAPI.Unshipped.txt`: the new members (rule 14).
- `README.md` and `src/MassiveDotNet.WebSocket/README.md`: the method lists. `CHANGELOG.md`: one
  line under Unreleased.
- `samples/MassiveDotNet.AotSmokeTest`: one `FMV` frame through the converter and one subscribe
  line, beside the six already there (rules 3 and 4).
- `docs/performance/2026-09-07-streaming-allocation-figures.md`: the new ceiling (D31).
- `CLAUDE.md`: the decision rows.

Nothing in core, REST or flat files. The DI package's log bridge is expected to need nothing, since
it reads drop and malformed counts by wire code; the plan confirms that before relying on it.

## Testing

Offline, in `MassiveDotNet.WebSocket.Tests`:

- `EventParsingTests`: Massive's published sample parses to the three members, as #58's acceptance
  asks. An unknown property is skipped. A missing `sym` or a missing `fmv` throws. No assertion is
  made on the `Instant` the sample's `t` yields, because that sample is the thing in doubt.
- `StockStreamTests`: the subscribe sends `FMV.<ticker>`, counts acknowledgements, and surfaces a
  `not authorized` status as `ServerMessage`.
- `AllocationTests`: the ceiling is added the way D31 requires. Break the path first, watch the
  assertion go red, then write the figure down beside the regression that proved it.

Live, in `StreamTopicsLiveTests`, in the `SharedStocksSocket` collection, connecting to
`MassiveFeeds.Business`:

- The `FMV` code is acknowledged.
- A live event's timestamp lands in a plausible year. It skips when no event arrives in 30 seconds,
  as the `LULD` test does.

Both need a Business-entitled key. On a key the service refuses, they skip and give the server's
own words as the reason.

When the live tier first runs on a trading day, one frame is captured, reviewed and committed as a
second fixture, and the converter's documentation quotes its timestamp, as `LULD`'s does. **The
change does not merge before that run:** until then the nanosecond reading rests on one probe.

## Constraints worth restating

- A live stream test opens a socket on the key it is given. Run on a key that another process is
  streaming on, it evicts that process's connection. The Business live tests run on a key nothing
  else is streaming on at that moment.
- No key and no account identifier appears in a fixture, a test name or a document (rule 11). A
  captured frame is reviewed before it is committed.

## How it ships

A merge to `master` that passes CI publishes `0.5.0-ci.<run>` on its own. A consumer on a floating
prerelease reference takes it on its next restore. No stable release is needed.

## Non-goals

- `FMV` for options, forex and crypto. Massive documents all three; this package ships only the
  stocks facade.
- Any REST change. `TickerSnapshot.FairMarketValue` is already public.
- Keeping the latest value per ticker, or conflating updates. The buffer drops the oldest and
  counts it (D34); what a consumer keeps is its own business.
- Moving the existing live stream tests to a Business key. On a Business key `socket.massive.com`
  refuses `T`, `Q` and `AM` (observed 2026-11-19), so the live stream tier as written needs a key
  on a personal plan. What becomes of it if that plan is retired is a separate change, and the
  owner's decision.

## What would make this a failure

- A timestamp unit that compiles and is wrong.
- Any change to the public surface of the six existing topics.
- An allocation per event.

## Left to the builder

Test names, the decision numbers, the wording of the XML documentation, and whether the struct's
member is `Value` or `FairMarketValue`.
