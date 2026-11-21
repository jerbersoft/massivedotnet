# Stocks Fair Market Value Topic Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add the `FMV` stocks stream topic to `MassiveDotNet.WebSocket`, so a Business-plan
consumer can subscribe to fair market value through `MassiveStockStream`.

**Architecture:** A seventh topic built exactly like the six that exist: one `StockTopic` member,
one `readonly record struct` event, one hand-written converter over `StreamEventWalk`, and one
subscribe method that reuses `GetOrCreateSink`. Nothing in the connection, the sink or the DI
package changes; the DI package names no topic (checked 2026-11-21).

**Tech Stack:** .NET 10, `System.Text.Json` (`Utf8JsonReader`, a hand-written `JsonConverter<T>`),
NodaTime, xUnit v3.

**Spec:** `docs/superpowers/specs/2026-11-21-stocks-fair-market-value-topic-design.md` (issue #58).
Read it and `CLAUDE.md` before the first task.

**Branch:** `feat/stocks-fmv-topic`, cut from `master`.

## Global Constraints

- No reflection-based serialization; the converter is hand-written and reads every value through
  `StreamEventWalk` (rules 3 and 4, D36).
- The build is warning-free, and every public member carries XML documentation (rules 9 and 10).
- NodaTime only. No BCL `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly` or `TimeSpan` is named
  anywhere, tests included, except through `Duration.…ToTimeSpan()` as the existing tests do
  (rule 12).
- Every new public member has a row in `src/MassiveDotNet.WebSocket/PublicAPI.Unshipped.txt`
  (rule 14). Nothing is added to `PublicAPI.Shipped.txt`.
- CI stays offline. Anything that opens a socket to Massive lives in
  `tests/MassiveDotNet.IntegrationTests` (rule 13).
- The public surface of the six existing topics does not change.
- The fixed names: `StockTopic.FairMarketValue`, wire code `FMV`; `StockFairMarketValue` with
  `Ticker`, `Value`, `TimestampNanoseconds`, `Timestamp`; `StockFairMarketValueConverter`;
  `MassiveStockStream.SubscribeFairMarketValuesAsync`.
- This repository is public. No key, account identifier, consumer name or local path goes into
  code, a fixture, a test name, a document or a commit message (rule 11).
- Commit messages and the pull request description carry no attribution or co-author lines.
- Nothing is pushed, and no pull request is opened, without the owner's word.

## Review Focus

Inputs the spec implies and a person would meet first. Each has its test in the task named.

1. **A whole-number price.** `"fmv":189` reads as `189.0`, not as a refusal (Task 1).
2. **A JSON `null` price.** `"fmv":null` is malformed, like an absent one; it never reads as zero
   (Task 1).
3. **A frame with no `t`.** It reads as `TimestampNanoseconds == 0`, as every other converter
   treats an absent number. Only `fmv` departs from that precedent (Task 1).
4. **One frame carrying a minute bar and a fair value.** On the Business host the two topics share
   a socket and arrive interleaved; each reaches its own subscription (Task 2).
5. **A malformed fair value beside healthy minute bars.** It is counted under `FMV`, and the minute
   bar that follows still arrives (Task 2).

## File Structure

| File | Change | Responsibility |
|------|--------|----------------|
| `src/MassiveDotNet.WebSocket/Events/StockFairMarketValue.cs` | create | The event |
| `src/MassiveDotNet.WebSocket/Internal/StockFairMarketValueConverter.cs` | create | Reads and writes the event |
| `src/MassiveDotNet.WebSocket/StockTopic.cs` | modify | The member and its wire code |
| `src/MassiveDotNet.WebSocket/MassiveStockStream.cs` | modify | The sink field and the subscribe method |
| `src/MassiveDotNet.WebSocket/PublicAPI.Unshipped.txt` | modify | The new public rows |
| `tests/MassiveDotNet.WebSocket.Tests/Fixtures.cs` | modify | The published sample; later the captured frame |
| `tests/MassiveDotNet.WebSocket.Tests/EventParsingTests.cs` | modify | Converter tests |
| `tests/MassiveDotNet.WebSocket.Tests/StockStreamTests.cs` | modify | Subscribe and dispatch tests |
| `tests/MassiveDotNet.WebSocket.Tests/AllocationTests.cs` | modify | The allocation ceiling |
| `tests/MassiveDotNet.IntegrationTests/StreamTopicsLiveTests.cs` | modify | Two live tests |
| `samples/MassiveDotNet.AotSmokeTest/Program.cs` | modify | The converter under Native AOT |
| `docs/performance/2026-09-07-streaming-allocation-figures.md` | modify | The ceiling's row |
| `README.md`, `src/MassiveDotNet.WebSocket/README.md`, `CHANGELOG.md`, `CLAUDE.md`, the spec | modify | Documentation and decision rows |

---

### Task 1: The event and its converter

**Files:**
- Create: `src/MassiveDotNet.WebSocket/Events/StockFairMarketValue.cs`
- Create: `src/MassiveDotNet.WebSocket/Internal/StockFairMarketValueConverter.cs`
- Modify: `src/MassiveDotNet.WebSocket/PublicAPI.Unshipped.txt`
- Test: `tests/MassiveDotNet.WebSocket.Tests/Fixtures.cs`, `tests/MassiveDotNet.WebSocket.Tests/EventParsingTests.cs`

**Interfaces:**
- Consumes: `StreamEventWalk` (`NextProperty`, `Ticker`, `Double`, `Int64`), `TickerPool`,
  `Epoch.FromNanoseconds`.
- Produces: `public readonly record struct StockFairMarketValue` with
  `required string Ticker`, `double Value`, `long TimestampNanoseconds`, and
  `Instant Timestamp => Epoch.FromNanoseconds(TimestampNanoseconds)`;
  `internal sealed class StockFairMarketValueConverter(TickerPool tickers) : JsonConverter<StockFairMarketValue>`.

- [ ] **Step 1: Add the fixture and the failing tests**

In `Fixtures.cs`, beside `StockLimitUpLimitDown`, with a summary saying it is the published sample
and that its `t` is thirteen digits against prose that says nanoseconds:

```csharp
public const string StockFairMarketValue = """
    [{"ev":"FMV","fmv":189.22,"sym":"AAPL","t":1678220098130}]
    """;
```

In `EventParsingTests.cs`, add a `ReadFairMarketValue(string json)` helper shaped like
`ReadLimitUpLimitDown`, and these tests:

```csharp
[Fact]
public void ThePublishedFairMarketValueSampleDeserializes()
{
    StockFairMarketValue value = ReadFairMarketValue(Fixtures.StockFairMarketValue);

    Assert.Equal("AAPL", value.Ticker);
    Assert.Equal(189.22, value.Value);
    Assert.Equal(1678220098130, value.TimestampNanoseconds);
    // The property's definition only. No year is asserted: this sample's t is the thing in doubt.
    Assert.Equal(Epoch.FromNanoseconds(1678220098130), value.Timestamp);
}

[Fact]
public void AFairMarketValueGivenAsAWholeNumberReadsAsADouble() =>
    Assert.Equal(189.0, ReadFairMarketValue("""[{"ev":"FMV","sym":"AAPL","fmv":189,"t":1}]""").Value);

[Fact]
public void AFairMarketValueWithAnUnknownPropertySkipsIt() =>
    Assert.Equal(189.22, ReadFairMarketValue(
        """[{"ev":"FMV","sym":"AAPL","x":{"a":[1,2]},"fmv":189.22,"t":1}]""").Value);

[Fact]
public void AFairMarketValueWithNoTimestampReadsAsZero() =>
    Assert.Equal(0, ReadFairMarketValue("""[{"ev":"FMV","sym":"AAPL","fmv":1.5}]""").TimestampNanoseconds);

[Fact]
public void AFairMarketValueCarryingNoTickerThrowsJsonException()
{
    JsonException error = Assert.Throws<JsonException>(() =>
        ReadFairMarketValue("""[{"ev":"FMV","fmv":1.5,"t":1}]"""));

    Assert.Contains("StockFairMarketValue carried no 'sym'.", error.Message, StringComparison.Ordinal);
}

[Fact]
public void AFairMarketValueCarryingNoValueThrowsJsonException()
{
    JsonException error = Assert.Throws<JsonException>(() =>
        ReadFairMarketValue("""[{"ev":"FMV","sym":"AAPL","t":1}]"""));

    Assert.Contains("StockFairMarketValue carried no 'fmv'.", error.Message, StringComparison.Ordinal);
}

[Theory]
[InlineData("""[{"ev":"FMV","sym":"AAPL","fmv":null,"t":1}]""")]
[InlineData("""[{"ev":"FMV","sym":"AAPL","fmv":"189.22","t":1}]""")]
public void AFairMarketValueThatIsNotANumberThrowsJsonException(string json)
{
    JsonException error = Assert.Throws<JsonException>(() => ReadFairMarketValue(json));

    Assert.Contains("StockFairMarketValue", error.Message, StringComparison.Ordinal);
}
```

Add `AFairMarketValueRoundTripsThroughWriteAndRead`, shaped like
`ALimitUpLimitDownRoundTripsThroughWriteAndRead`, asserting the three members survive and the
written object carries `"ev":"FMV"`.

- [ ] **Step 2: Run them and watch them fail**

Run: `dotnet test tests/MassiveDotNet.WebSocket.Tests --filter "FullyQualifiedName~FairMarketValue"`
Expected: the build fails, because `StockFairMarketValue` does not exist.

- [ ] **Step 3: Write the struct and the converter**

The struct follows `StockLimitUpLimitDown`. Its remarks say: Business plans only, served on
`MassiveFeeds.Business`; the timestamp is nanoseconds, observed on the live wire on 2026-11-19,
while the published sample carries thirteen digits; a live test pins it.

The converter follows `StockLimitUpLimitDownConverter`. It reads `sym` with `walk.Ticker`, `fmv`
with `walk.Double` and `t` with `walk.Int64`, and skips everything else. It records whether `fmv`
was seen, and throws `JsonException` with exactly `StockFairMarketValue carried no 'sym'.` or
`StockFairMarketValue carried no 'fmv'.` when one is absent. If `walk.Double` accepts a JSON
`null`, refuse it in the converter: the theory above decides. `Write` emits `ev`, `sym`, `fmv`
and `t`.

- [ ] **Step 4: Add the public rows**

Build once. RS0016 names each missing row; add them to `PublicAPI.Unshipped.txt`, mirroring the
`StockLimitUpLimitDown` rows in `PublicAPI.Shipped.txt`.

- [ ] **Step 5: Run the tests and watch them pass**

Run: `dotnet test tests/MassiveDotNet.WebSocket.Tests --filter "FullyQualifiedName~FairMarketValue"`
Expected: PASS, and `dotnet build MassiveDotNet.slnx` has no warnings.

- [ ] **Step 6: Commit**

```bash
git add src/MassiveDotNet.WebSocket tests/MassiveDotNet.WebSocket.Tests
git commit -m "feat(websocket): the stocks fair market value event and its converter (#58)"
```

---

### Task 2: The topic and the subscribe method

**Files:**
- Modify: `src/MassiveDotNet.WebSocket/StockTopic.cs`
- Modify: `src/MassiveDotNet.WebSocket/MassiveStockStream.cs`
- Modify: `src/MassiveDotNet.WebSocket/PublicAPI.Unshipped.txt`
- Test: `tests/MassiveDotNet.WebSocket.Tests/StockStreamTests.cs`

**Interfaces:**
- Consumes: `StockFairMarketValue` and `StockFairMarketValueConverter(TickerPool)` from Task 1;
  `GetOrCreateSink<T>(ref TopicSink<T>?, StockTopic, JsonConverter<T>)`.
- Produces: `StockTopic.FairMarketValue`, whose `ToCode()` is `"FMV"`;
  `public Task<MassiveTopicSubscription<StockFairMarketValue>> SubscribeFairMarketValuesAsync(IReadOnlyCollection<string> tickers, CancellationToken cancellationToken = default)`.

- [ ] **Step 1: Write the failing tests**

In `StockStreamTests.cs`:

- Extend `EachTopicSubscribesUnderItsOwnWireCode` with
  `await stream.SubscribeFairMarketValuesAsync(["AAPL"], …)` and
  `Assert.Contains(socket.Sent, frame => frame.Contains("\"params\":\"FMV.AAPL\"", StringComparison.Ordinal));`
- `ARefusedFairMarketValueSubscribeCarriesTheServersWords`: the socket answers
  `[{"ev":"status","status":"error","message":"not authorized"}]`. Assert a
  `MassiveStreamSubscriptionException` with `Parameters == "FMV.AAPL"`, `Unacknowledged == 1` and
  `ServerMessage == "not authorized"`. Model it on the refusal test beside
  `SubscriptionTests.cs`'s `not authorized` remarks.
- `AFrameCarryingAMinuteBarAndAFairMarketValueReachesBothSubscriptions`: subscribe minute
  aggregates and fair value for `MSFT`, then enqueue one frame,
  `[{"ev":"AM","sym":"MSFT","v":1,"s":1,"e":2},{"ev":"FMV","sym":"MSFT","fmv":412.5,"t":1}]`.
  Assert the minute subscription yields a bar for `MSFT` and the fair value subscription yields
  `Value == 412.5`. Read each the way
  `TheTwoAggregateTopicsAreSeparateSequencesDespiteSharingAModel` reads.
- `AFairMarketValueWithNoValueIsCountedAndDoesNotCostMinuteBarsTheirData`: shaped like
  `MalformedObservedCarriesTheTopicTheCountAndTheRefusedValue`. Enqueue
  `[{"ev":"FMV","sym":"MSFT","t":1}]`, then `[{"ev":"AM","sym":"MSFT","v":7,"s":1,"e":2}]`. Assert
  `MalformedObserved` reported topic `"FMV"`, count `1`, and a message containing
  `carried no 'fmv'`; assert the fair value subscription's `MalformedCount == 1`; assert the minute
  bar arrives with `Volume == 7`.

Then find every place that lists all six topics and add the seventh:
`grep -rn "StockTopic.LimitUpLimitDown" tests samples`.

- [ ] **Step 2: Run them and watch them fail**

Run: `dotnet test tests/MassiveDotNet.WebSocket.Tests --filter "FullyQualifiedName~StockStreamTests"`
Expected: the build fails, because `SubscribeFairMarketValuesAsync` does not exist.

- [ ] **Step 3: Add the member, the field and the method**

`StockTopic.FairMarketValue`, last in the enum, documented as wire code `FMV` and Business-only,
with its `ToCode` arm. In `MassiveStockStream`, a `_fairMarketValues` field beside the other six
and the method beside `SubscribeLimitUpLimitDownAsync`, with the same body shape. Its
documentation says the topic is included only in Business plans, names `MassiveFeeds.Business`,
and says a key or host that does not carry it is refused with the server's own words in
`MassiveStreamSubscriptionException.ServerMessage`.

- [ ] **Step 4: Add the public rows**

As in Task 1, from RS0016: the enum member (`= 6`) and the method.

- [ ] **Step 5: Run the whole offline WebSocket suite**

Run: `dotnet test tests/MassiveDotNet.WebSocket.Tests`
Expected: PASS.

- [ ] **Step 6: Commit**

```bash
git add src/MassiveDotNet.WebSocket tests/MassiveDotNet.WebSocket.Tests
git commit -m "feat(websocket): subscribe to stocks fair market value (#58)"
```

---

### Task 3: The allocation ceiling and the AOT smoke test

**Files:**
- Modify: `tests/MassiveDotNet.WebSocket.Tests/AllocationTests.cs`
- Modify: `docs/performance/2026-09-07-streaming-allocation-figures.md`
- Modify: `samples/MassiveDotNet.AotSmokeTest/Program.cs`

**Interfaces:**
- Consumes: `StockFairMarketValueConverter` (Task 1), `SubscribeFairMarketValuesAsync` (Task 2).
- Produces: nothing later tasks use.

- [ ] **Step 1: Write the allocation test**

`ParsingAFairMarketValueAllocatesNothing`, shaped like
`ParsingALimitUpLimitDownBandAllocatesNothing`, over
`[{"ev":"FMV","sym":"MSFT","fmv":412.5,"t":1}]`, asserting `allocated == 0`.

- [ ] **Step 2: Prove the ceiling the way D31 requires**

Temporarily replace the converter's `walk.Ticker(ref reader, tickers, "sym")` with
`walk.String(ref reader, "sym")`. Run
`dotnet test tests/MassiveDotNet.WebSocket.Tests --filter "FullyQualifiedName~ParsingAFairMarketValueAllocatesNothing"`.
Expected: FAIL, reporting the bytes allocated. Note the figure, restore the line, run again.
Expected: PASS.

- [ ] **Step 3: Record it**

Add the row to "The gate's own figures": the assertion's name, `Parse one FMV event, ticker
pooled`, `0 B`, `exactly 0`, and the regression with the figure from Step 2. Put the same
regression note in the test's remarks, as the neighbouring tests do.

- [ ] **Step 4: Put the converter under Native AOT**

In `Program.cs`, beside `StreamLimitUpLimitDownFrame`: a `StreamFairMarketValueFrame` constant with
the frame from Step 1, a read through `StockFairMarketValueConverter`, a console line, and a `FAIL`
return unless the ticker is `MSFT` and the value is `412.5`. Add
`SubscribeFairMarketValuesAsync(["MSFT"])` beside the six subscribe calls further down, following
whatever acknowledges them.

- [ ] **Step 5: Publish and run**

Run: `dotnet publish samples/MassiveDotNet.AotSmokeTest -r <rid> -c Release`, then run the binary.
Expected: zero IL warnings, and exit code 0.

- [ ] **Step 6: Commit**

```bash
git add tests/MassiveDotNet.WebSocket.Tests docs/performance samples
git commit -m "test(websocket): allocation ceiling and AOT coverage for fair market value (#58)"
```

---

### Task 4: The live tests

**Files:**
- Modify: `tests/MassiveDotNet.IntegrationTests/StreamTopicsLiveTests.cs`

**Interfaces:**
- Consumes: `SubscribeFairMarketValuesAsync`, `MassiveFeeds.Business`, `LiveCredentials`.
- Produces: the two tests Task 6 runs.

- [ ] **Step 1: Write the two tests**

A `BusinessOptions()` helper like `Options()`, adding `Feed = MassiveFeeds.Business`.

- `TheFairMarketValueTopicCodeIsAcknowledgedOnTheBusinessFeed`: connect, subscribe `["AAPL"]`,
  assert `stream.ReconnectCount == 0`.
- `ALiveFairMarketValueCarriesANanosecondTimestamp`: subscribe `["*"]`, wait 30 seconds for one
  event as `ALiveBandUpdateCarriesANanosecondTimestamp` does, skip with a reason when none
  arrives, then `Assert.InRange(observed.Timestamp.InUtc().Year, 2020, 2100)`.

In both, a `MassiveStreamAuthenticationException` on connect or a
`MassiveStreamSubscriptionException` on subscribe ends in `Assert.Skip`, with a reason that says
the key is not entitled to fair market value on the Business feed and quotes the server's message.
Each test's summary carries the pinned observation and its date, 2026-11-19.

- [ ] **Step 2: Confirm it compiles and CI still selects no live test**

Run: `dotnet build MassiveDotNet.slnx` and `dotnet test MassiveDotNet.slnx --filter "Category!=Integration"`
Expected: no warnings; PASS. Do not run these two tests here: Task 6 does, on the right key.

- [ ] **Step 3: Commit**

```bash
git add tests/MassiveDotNet.IntegrationTests
git commit -m "test(live): pin the fair market value topic on the Business feed (#58)"
```

---

### Task 5: Documentation and the decision rows

**Files:**
- Modify: `README.md`, `src/MassiveDotNet.WebSocket/README.md`, `CHANGELOG.md`, `CLAUDE.md`
- Modify: `docs/superpowers/specs/2026-11-21-stocks-fair-market-value-topic-design.md`

- [ ] **Step 1: The READMEs and the changelog**

Both READMEs list the subscribe methods: make it seven and add `SubscribeFairMarketValuesAsync`,
saying it needs a Business plan and `Feed = MassiveFeeds.Business`. In `CHANGELOG.md`, one entry
under Unreleased, Added, for `MassiveDotNet.WebSocket`: the topic, the method, the event, the
Business-only note and the nanosecond timestamp.

- [ ] **Step 2: Number the decisions**

In the spec, the five decision headings become `D-W26` to `D-W30`, in order, in the house form
(`### D-W26 · …`), and a closing `### D46 · The row for CLAUDE.md`. In `CLAUDE.md`, add row `D46`
to the architecture decisions: fair market value is a market's topic on that market's facade,
reached on `MassiveFeeds.Business`; its `t` is read as nanoseconds; a frame with no `fmv` is
malformed (D39), not zero; topics are not paired with hosts on the client. The reasons come from
the spec.

- [ ] **Step 3: Run the whole pull request gate**

```bash
dotnet build MassiveDotNet.slnx
dotnet test MassiveDotNet.slnx --filter "Category!=Integration"
dotnet run --project tools/MassiveDotNet.CodeGen && git diff --exit-code src/
dotnet publish samples/MassiveDotNet.AotSmokeTest -r <rid> -c Release
```

Expected: no warnings, every test passing, no generated diff, zero IL warnings.

- [ ] **Step 4: Commit**

```bash
git add README.md src/MassiveDotNet.WebSocket/README.md CHANGELOG.md CLAUDE.md docs/superpowers
git commit -m "docs: fair market value in the READMEs, the changelog and the decision table (#58)"
```

---

### Task 6: The live run, the captured frame, and the pull request

**Blocked until a trading day, and needs the owner.** It needs a Business-entitled key in
`MASSIVE_API_KEY` that nothing else is streaming on at that moment: a second connection evicts the
first.

**Files:**
- Modify: `tests/MassiveDotNet.WebSocket.Tests/Fixtures.cs`, `tests/MassiveDotNet.WebSocket.Tests/EventParsingTests.cs`
- Modify: `src/MassiveDotNet.WebSocket/Events/StockFairMarketValue.cs` (documentation only)

- [ ] **Step 1: Run the two live tests during regular hours**

Run: `dotnet test tests/MassiveDotNet.IntegrationTests --filter "FullyQualifiedName~FairMarketValue"`
Expected: both PASS, neither skipped. A skip means the key or the hour was wrong, not that the
change is good.

- [ ] **Step 2: Capture one frame**

With the key in the environment only, never on a command line or in a file under the repository:

```bash
node -e '
const key = process.env.MASSIVE_API_KEY;
const ws = new WebSocket("wss://business.massive.com/stocks");
ws.onmessage = (m) => { for (const x of [].concat(JSON.parse(m.data))) {
  if (x.ev === "status" && x.status === "connected") ws.send(JSON.stringify({ action: "auth", params: key }));
  else if (x.ev === "status" && x.status === "auth_success") ws.send(JSON.stringify({ action: "subscribe", params: "FMV.AAPL" }));
  else if (x.ev === "FMV") { console.log(JSON.stringify([x])); ws.close(); }
  else if (x.ev === "status") console.error(x.status + ": " + String(x.message ?? "").split(key).join("<key>"));
} };'
```

Review the line it prints: it must hold market data only. If it carries any field beyond `ev`,
`sym`, `fmv` and `t`, stop and take that to the owner before going on.

- [ ] **Step 3: Commit it as a second fixture, with its test**

`Fixtures.StockFairMarketValueLive`, with a summary giving the host and the date of capture. In
`EventParsingTests.cs`:

```csharp
[Fact]
public void TheFairMarketValueTimestampIsNanosecondsNotThePublishedSamplesThirteenDigits()
{
    StockFairMarketValue live = ReadFairMarketValue(Fixtures.StockFairMarketValueLive);

    // The year the frame was captured in. Read as milliseconds this value lands millions of
    // years out, so the year is what tells the two readings apart.
    Assert.Equal(2026, live.Timestamp.InUtc().Year);
}
```

Use the capture's own year if it is not 2026.

Quote the captured timestamp and its date in `StockFairMarketValue`'s remarks, as
`StockLimitUpLimitDown` does.

- [ ] **Step 4: Run the gate again and commit**

The four commands of Task 5, Step 3. Then:

```bash
git add src/MassiveDotNet.WebSocket tests/MassiveDotNet.WebSocket.Tests
git commit -m "test(websocket): pin the fair market value timestamp with a captured frame (#58)"
```

- [ ] **Step 5: Push and open the pull request, on the owner's word**

It references #58 and does not close it. Once merged and green, CI publishes `0.5.0-ci.<run>`.
