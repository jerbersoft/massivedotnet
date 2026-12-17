# A seventh stocks topic: fair market value (`FMV`)

Issue #58. `MassiveDotNet.WebSocket` is the only shipped package that changes. The seventh topic
uses the same subscription machinery as the other six.

**Status: approved by the owner on 2026-11-21. Built on `feat/stocks-fmv-topic` on 2026-12-16/17.**

## Why

A base Business licence streams two things for stocks and refuses the rest. Observed on a Business
key on 2026-11-19, on `wss://business.massive.com/stocks`:

| Topic | Answer |
|-------|--------|
| `T.*`, `Q.*` | `not authorized` |
| `A.*` | `not authorized` |
| `AM.*` | subscribed; one bar per ticker per minute |
| `FMV.*` | subscribed; 22,794 events in a 10-second wildcard listen at about 11:15 ET |

Fair market value was the only real-time price on that licence. Before this change `StockTopic`
lacked an `FMV` member, and the internal `SubscribeRawAsync` returned no sequence. A Business
consumer had minute bars and nothing between them.

Everything else a Business licence uses is already here: both hosts (`MassiveFeeds.Business`,
`MassiveFeeds.DelayedBusiness`), the six other topics, and REST, which is the same host and the
same routes on every plan.

## What is established, and what is not

**Established.**

- Massive documents seven stocks stream topics, and `FMV` was the only one `StockTopic` lacked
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
  so the last of the three says nothing about a key that does. On 2026-11-19 `socket.massive.com`
  also refused `T`, `Q` and `AM` on that Business key.
- `t` arrived in Unix nanoseconds on 2026-11-19. A probe that read it as milliseconds computed a
  lag of about −3 × 10^13 minutes, implying a raw value near 1.795 × 10^18. The probe kept no raw
  frame, so it left the field set open. Massive's documentation says nanoseconds and its published
  sample carries thirteen digits (`1678220098130`), the same kind of discrepancy seen for `LULD`
  (D-W15).
- On 2026-12-16 at about 17:18 ET, `wss://business.massive.com/stocks` sent 60 `FMV` events in one
  listen. All 60 carried a 19-digit `t` in Unix nanoseconds and exactly the four documented fields,
  `ev`, `sym`, `fmv` and `t`. The event committed as `Fixtures.StockFairMarketValueLive` carried
  `1797459481572318743`. The capture confirms the unit and field set for that listen and shows that
  `FMV` published after 16:00 ET. The converter skips any unfamiliar fields the service may add.

**Not established.**

- Whether `FMV` publishes before 09:30 ET. The documentation gives no schedule.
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

### D-W26 · FMV sits on `MassiveStockStream`

`StockTopic.FairMarketValue`, wire code `FMV`, and
`MassiveStockStream.SubscribeFairMarketValuesAsync(tickers, cancellationToken)` returning
`MassiveTopicSubscription<StockFairMarketValue>`. A caller reaches it by connecting with
`Feed = MassiveFeeds.Business`, exactly as for any other topic on that host.

Acknowledgement counting (D33), the bounded drop-oldest buffer (D34), the verbatim refusal (D37),
the malformed-field drop (D39) and reconnect replay apply unchanged: they belong to the sink and
the connection, not to the topic. `UnsubscribeAsync(StockTopic.FairMarketValue, …)` needs nothing
new.

The other markets' fair market value goes on their own facades when those exist.

### D-W27 · The event is a struct with three stored members and a computed timestamp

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

### D-W28 · `t` is read as nanoseconds, pinned by a captured frame and a live test

As with `LULD`, the property is `TimestampNanoseconds`. The event's documentation records the
published sample's discrepancy and the timestamp from the 2026-12-16 capture. The offline test
checks that the captured event's UTC year is 2026. For a timestamp that still parses, the live test
checks the 19-digit lower bound (`t` greater than 10^18) and a UTC year in 2020–2100. If a unit
change makes every event malformed, a non-zero `MalformedCount` fails the test at the 30-second
timeout. Only a quiet feed skips on timeout.

### D-W29 · A missing or non-finite `fmv` makes the event malformed

The converter throws for a missing `sym` and requires a finite numeric `fmv`. Defaulting an
absent `fmv` to zero would turn missing data into a price. `Utf8JsonReader.TryGetDouble` accepts
`1e309` as infinity, so the converter checks finiteness locally and throws a `JsonException` with
the message `StockFairMarketValue carried a non-finite 'fmv'.` The local check is the interim fix
pending the core-wide reader fix in #134. Each throw costs one dropped event, counted on
`MalformedCount` (D39).

### D-W30 · The server decides which hosts serve FMV

On the other hosts tested, the server refused `FMV` with `not authorized`.
`MassiveStreamSubscriptionException.ServerMessage` carries that refusal (D37). Entitlements can
change, so the server decides whether a topic is served on the selected host (D9). The method's
documentation says the topic is Business-only and names `MassiveFeeds.Business`.

### D46 · The row for `CLAUDE.md`

The five decisions above collapse to **D46**. `FMV` belongs on its market's facade, reached for
stocks through `MassiveFeeds.Business`. The captured frame establishes `t` as Unix nanoseconds.
An event with missing or non-finite `fmv` is dropped and counts toward `MalformedCount` (D39).
The server decides whether the topic is available on the chosen host. When it sends a refusal,
`MassiveStreamSubscriptionException.ServerMessage` carries the server's own words. A silent
acknowledgement shortfall leaves `ServerMessage` null (D37).

## Scope

- `StockTopic.cs`: the member and its `ToCode` arm.
- `Events/StockFairMarketValue.cs`: the struct.
- `Internal/StockFairMarketValueConverter.cs`: hand-written over `StreamEventWalk` (D36). It reads
  `sym`, `fmv` and `t`, skips anything else, and writes all three back with `ev`.
- `MassiveStockStream.cs`: the sink field and the subscribe method.
- `PublicAPI.Unshipped.txt`: the new members (rule 14).
- `README.md` and `src/MassiveDotNet.WebSocket/README.md`: the method lists. `CHANGELOG.md`: one
  entry under Unreleased.
- `samples/MassiveDotNet.AotSmokeTest`: one `FMV` frame through the converter and the subscribe
  and enumeration path rooted for analysis (rules 3 and 4).
- `docs/performance/2026-09-07-streaming-allocation-figures.md`: the new ceiling (D31).
- `CLAUDE.md`: the decision rows.

The DI package's existing log bridge reads drop and malformed counts by wire code, so it covers
`FMV` through the same stream events.

## Testing

Offline, in `MassiveDotNet.WebSocket.Tests`:

- `EventParsingTests` checks the published sample's three stored members and the definition of
  `Timestamp`. The captured fixture supplies the UTC year check. The tests also cover the write
  and read round trip, unknown fields, a missing `t` defaulting to zero, and rejection of missing
  `sym` and missing, non-numeric or non-finite `fmv`.
- `StockStreamTests` checks `FMV.<ticker>` on the wire, the acknowledgement shortfall and
  `not authorized` as `ServerMessage`. It also checks mixed `AM` and `FMV` dispatch and that a
  missing `fmv` counts as malformed while minute bars keep arriving.
- `AllocationTests` enforces 0 B to parse one event after the ticker is pooled. Replacing the
  pooled read with a fresh string raised the allocation to 32 B and failed the assertion (D31).

Live, in `StreamTopicsLiveTests`, in the `SharedStocksSocket` collection, connecting to
`MassiveFeeds.Business`:

- The `FMV` code is acknowledged.
- The timestamp test applies D-W28 to the first parsed event from a wildcard subscription.

Both use `LiveCredentials.Require(LivePlan.Business)` and run with `MASSIVE_PLAN=business`. A
connection or subscription refusal on a key declared Business fails the test.

The 2026-12-16 capture met the pre-merge requirement for a reviewed, committed live fixture. The
event's XML documentation quotes its timestamp.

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
- Moving personal-only live stream tests to a Business key. Those tests skip under
  `MASSIVE_PLAN=business`. The Business-only `FMV` tests skip under `MASSIVE_PLAN=personal`, the
  default when the flag is unset.

## What would make this a failure

- A timestamp unit that compiles and is wrong.
- Any change to the public surface of the six existing topics.
- An allocation per event.

## Left to the builder

The approved design left the test names, decision numbers, XML documentation wording, and the choice
of `Value` or `FairMarketValue` for the price member to the builder.
