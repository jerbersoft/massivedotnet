# Local REST Fixture Drift Check Implementation Plan

Implement in task order on `feat/fixture-drift-check`, based on `c8a3984`.

**Goal.** Compare committed REST fixture shapes with the live wire locally and refresh one
eligible fixture in place.

**Architecture.** The CLI reads a committed request manifest and the existing raw-string
constants. Internal logic parses and compares JSON, sends one GET per eligible row and applies a
guarded source splice for refresh. Tests use the internal entry points and a recording handler.

**Tech stack.** .NET 10, `HttpClient`, `System.Text.Json` DOM and writer, xUnit v3.

**Spec.** [Local REST fixture drift check and refresh](../specs/2026-12-17-fixture-drift-check-design.md)

## Global constraints

- Read `CLAUDE.md` and the design. Rule 9 keeps the build warning-free. Use no new runtime
  dependencies, no reflection serialization and no named BCL temporal types. The shipped
  libraries, generated sources and public API files require no changes.
- Keep every test offline. Tests call library methods in the executable assembly with injected
  dependencies. The CLI entry point and its real credential and HTTP adapters are local-only.
  Build the integration project with the solution. The controller alone performs Task 7.
- Keep the console and test projects non-packable. Require complete manifest coverage for
  `tests/MassiveDotNet.Rest.Tests/Fixtures.cs`. Use synthetic credentials in tests and never
  read the checkout's credential file in an implementation task.
- Each test table gives the exact method name, assertion and intended RED. Compile errors
  from the missing named API are an initial RED. If a regression case passes as soon as its
  API compiles, temporarily break the relevant branch and record the failing assertion before
  restoring it. Record RED and GREEN with the command and relevant output. Leave the work
  in the tree for the controller.

Use the following flags for every sandbox build. Tasks 1–5 build the test project directly.
After each successful build run its entire assembly, or add `-class "Fully.Qualified.Class"`
for the task-specific RED. The solution gate is in Task 6.

```bash
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
fixture_capture_tests=tests/MassiveDotNet.FixtureCapture.Tests
dotnet build "$fixture_capture_tests" --no-restore -m:1 -nodeReuse:false -p:UseSharedCompilation=false -p:NuGetAudit=false
dotnet "$fixture_capture_tests/bin/Debug/net10.0/MassiveDotNet.FixtureCapture.Tests.dll"
```

## Files and order

| Task | Tool files under `tools/MassiveDotNet.FixtureCapture/` | Tests under `tests/MassiveDotNet.FixtureCapture.Tests/` |
|---|---|---|
| 1 | `MassiveDotNet.FixtureCapture.csproj`, `Program.cs`, `FixtureSource.cs`, `FixtureManifest.cs`, `fixtures.json` | `MassiveDotNet.FixtureCapture.Tests.csproj`, `FixtureSourceTests.cs`, `FixtureManifestTests.cs` |
| 2 | `JsonShape.cs` | `JsonShapeTests.cs` |
| 3 | `CaptureCredentials.cs`, `CaptureClient.cs`, `CaptureGuard.cs` | `CaptureCredentialsTests.cs`, `CaptureClientTests.cs`, `CaptureGuardTests.cs`, `RecordingHandler.cs` |
| 4 | `CaptureApplication.cs`, `Program.cs` | `CheckCommandTests.cs`, `CommandWorkspace.cs` |
| 5 | `FixtureRefresh.cs`, `FixtureSource.cs`, `CaptureApplication.cs` | `FixtureSourceTests.cs`, `FixtureRefreshTests.cs`, `RefreshCommandTests.cs` |
| 6 | `MassiveDotNet.slnx`, `CLAUDE.md`, `CHANGELOG.md` at the root | `ProjectWiringTests.cs` |
| 7 | Temporary local changes to the existing REST `Fixtures.cs` | Existing `ReferenceSecFilingsTests.cs` |

## Task 1 · Manifest and source inventory

- [ ] Create the two projects following `tools/MassiveDotNet.CodeGen/MassiveDotNet.CodeGen.csproj`
  and `tests/MassiveDotNet.CodeGen.Tests/MassiveDotNet.CodeGen.Tests.csproj`. Set
  `OutputType=Exe` and `IsPackable=false` on each. Set `IsTestProject=true` and use the same
  three centrally versioned test references in the test project. Reference the new tool from the
  tests and add `InternalsVisibleTo Include="MassiveDotNet.FixtureCapture.Tests"` in the tool.
  Use each project name as its root namespace. Start `Program.cs` with `return 2;` until Task 4
  wires the entry point. Restore the new project graph against the installed package cache.

```bash
fixture_capture_feed=$(mktemp -d)
dotnet restore tests/MassiveDotNet.FixtureCapture.Tests --source "$fixture_capture_feed" -p:NuGetAudit=false
rmdir "$fixture_capture_feed"
```

If the required packages are absent, report `dotnet restore MassiveDotNet.slnx` once the
projects are included in the solution, or `dotnet restore tests/MassiveDotNet.FixtureCapture.Tests`
for this task alone, for the controller to run with network access.

- [ ] Add these tests, run the task build and record RED.

| Test | Assertion and intended RED |
|---|---|
| `FixtureSourceTests.ReadsMultilineRawConstantsWithDifferentDelimiters` | A UTF-8 input declares `First` with three quotes and `Second` with four. Their logical bodies are exactly `{"x":1}` and `[]`, respectively. A three-quote-only reader misses `Second`. |
| `FixtureSourceTests.RefusesUnsupportedDuplicateAndUnterminatedConstants` | Theory using `public const string Sample = "{}";`, two valid declarations of `Sample`, and a three-quote opening with no close. All throw `FormatException` with `Invalid fixture source.`. A permissive scan silently drops or replaces a declaration. |
| `FixtureManifestTests.ManifestCoversEveryRestFixture` | From the test assembly's path walk to `MassiveDotNet.slnx`. Read the real source and manifest. Compare name sets from the manifest, `FixtureSource`, and an independent regex matching `public const string NAME` declaration lines. Removing `ReferenceSecFiling` from a test copy or adding `UnlistedFixture` to the source copy must cause `RequireCoverage` to throw `Fixture manifest does not match Fixtures.cs.`. A partial manifest passes only if coverage is skipped. |
| `FixtureManifestTests.RejectsIncompleteRowsAndDuplicateNames` | Theory covering a duplicate name, duplicate JSON key, version `2`, absent `refreshReason` with false, disabled row with a target, an unknown property and a whitespace-only reason. Exact exception message `Invalid fixture manifest.`. A permissive parser accepts at least one case. |
| `FixtureManifestTests.RejectsTargetsThatCanChangeOriginOrCarryCredentials` | Theory using `https://example.invalid/a`, `//example.invalid/a`, `/%5Ca`, `/%2E%2E/a`, `/a#fragment`, `/a?%2561piKey=x`, `/a?CuRsOr=x` and `/a?x=%q0`. Each fails validation. A raw-prefix-only check admits an encoded forbidden form. |

- [ ] Implement the following interfaces. Use `JsonDocument` plus explicit field checks. Convert
  parse failures to the fixed `FormatException` messages. Reject duplicate keys at every manifest
  object. An enabled row has exactly `name`, `target`, `plan`, `refresh` plus
  `refreshReason` iff false, and optional `sampleArray` and `sampleKeys`. A disabled row
  has exactly `name` and `reason`. Accept `sampleArray` as an RFC 6901 pointer and
  `sampleKeys` as an object mapping non-root comparison paths to nonblank reasons.
  For route validation, split path and query at the first `?`, require a single leading
  `/`, inspect path segments and query keys at each percent-decoding step, and verify the final
  resolved URI has scheme HTTPS, host `api.massive.com`, port 443, empty user info and
  empty fragment. Use the supplied escaped target for the request after validation.

```csharp
internal sealed record FixtureEntry(
    string Name, string? Target, string? Plan, bool Refresh, string? Reason,
    string? RefreshReason, string? SampleArray, IReadOnlyDictionary<string, string> SampleKeys);

// FixtureManifest
internal static IReadOnlyList<FixtureEntry> Load(string json);
internal static void RequireCoverage(IReadOnlyList<FixtureEntry> rows, IEnumerable<string> names);

// FixtureSource
internal static FixtureSource Parse(byte[] bytes);
internal IReadOnlyDictionary<string, string> Bodies { get; }
```

  A coverage failure throws `FormatException` with `Fixture manifest does not match Fixtures.cs.`.
  Test the two set differences directly so unit-test failure output names absent rows and extra
  rows. Source grammar requires four leading spaces and `public const string NAME = ` followed
  by at least three quotes on a single line. The matching close is eight spaces, the same
  number of quotes and a semicolon. Match LF and CRLF. Strip the eight-space prefix from
  each content line, excluding the line break immediately inside each delimiter. Any
  declaration of a public string constant outside that grammar is a format error. Decode
  UTF-8 strictly and accept a leading BOM. Read the repository-relative paths directly from
  disk so inputs stay current after a local edit.

- [ ] Populate `fixtures.json` with `"version": 1` and the rows below, sorted ordinally.
  These are initial representative requests derived from the fixture comments, bodies and
  existing live request coverage. The controller validates the wire evidence in Task 7.
  The cells `—` mean omission. In enabled rows use `"plan": "any"` unless specified.
  In the refresh column `yes` gives `"refresh": true`. Otherwise use `"refresh": false`
  and expand the indicated `refreshReason` verbatim. The financial rows follow the
  refusal recorded by `ReferenceFinancialStatementsLiveTests` on 2026-12-16. The
  Business capture rows carry FMV as recorded in their fixture comments.

  | Code | Exact `refreshReason` |
  |---|---|
  | P | The tests assert values from the published sample. |
  | C | The tests replay the committed cursor and assert recorded values. |
  | L | The tests assert the recorded reference list count and order. |
  | V | The tests assert values from a particular live capture. |

  | Fixture | `target` | `sampleArray` | Refresh | Plan override |
  |---|---|---|---|---|
  | MarketHolidays | `/v1/marketstatus/upcoming` | `""` | P | — |
  | ReferenceBalanceSheets | `/stocks/financials/v1/balance-sheets?cik=0000320193&fiscal_year=2025&fiscal_quarter=3&timeframe=quarterly&limit=1` | `/results` | P | personal |
  | ReferenceCashFlowStatements | `/stocks/financials/v1/cash-flow-statements?cik=0000320193&fiscal_year=2025&fiscal_quarter=3&timeframe=quarterly&limit=1` | `/results` | P | personal |
  | ReferenceConditions | `/v3/reference/conditions?asset_class=stocks&data_type=trade&id=2` | `/results` | P | — |
  | ReferenceDisclosureTaxonomy | `/stocks/taxonomies/vX/disclosures?limit=5` | `/results` | P | — |
  | ReferenceDividends | `/v3/reference/dividends?ticker=AAPL&ex_dividend_date.gte=2021-01-01&ex_dividend_date.lte=2021-12-31&limit=2&sort=ex_dividend_date&order=desc` | `/results` | C | — |
  | ReferenceEightKDisclosures | `/stocks/filings/8-K/vX/disclosures?cik=0000320193&tickers=AAPL&filing_date=2025-01-14&limit=5` | `/results` | P | — |
  | ReferenceEightKText | `/stocks/filings/8-K/vX/text?ticker=AAPL&filing_date=2025-01-14&limit=2` | `/results` | P | — |
  | ReferenceExchanges | `/v3/reference/exchanges?asset_class=stocks&locale=us` | `/results` | L | — |
  | ReferenceFilingIndex | `/stocks/filings/vX/index?ticker=AAPL&form_type=10-K&filing_date=2025-10-31&limit=2` | `/results` | P | — |
  | ReferenceFloat | `/stocks/vX/float?ticker=AAPL&limit=5&sort=effective_date` | `/results` | P | — |
  | ReferenceForm3Filings | `/stocks/filings/vX/form-3?tickers=PPHC&filing_date=2026-03-30&limit=5` | `/results` | P | — |
  | ReferenceForm4Filings | `/stocks/filings/vX/form-4?tickers=PAM&filing_date=2026-03-30&transaction_code=A&limit=5` | `/results` | P | — |
  | ReferenceIncomeStatements | `/stocks/financials/v1/income-statements?cik=0000320193&fiscal_year=2025&fiscal_quarter=3&timeframe=quarterly&limit=1` | `/results` | P | personal |
  | ReferenceIpos | `/vX/reference/ipos?ticker=RAPP&ipo_status=history&listing_date.gte=2024-01-01&listing_date.lte=2024-12-31&limit=5` | `/results` | P | — |
  | ReferenceMarketStatus | `/v1/marketstatus/now` | — | The test pins the published market state and time. | — |
  | ReferenceNews | `/v2/reference/news?ticker=UBS&published_utc.gte=2024-06-24&published_utc.lt=2024-06-25&limit=10` | `/results` | C | — |
  | ReferenceOptionsContract | `/v3/reference/options/contracts/O%3AAAPL211119C00085000?as_of=2021-11-01` | — | P | — |
  | ReferenceOptionsContracts | `/v3/reference/options/contracts?underlying_ticker=AAPL&contract_type=call&expiration_date=2021-11-19&as_of=2021-11-01&strike_price.gte=85&strike_price.lte=90&expired=true&limit=10` | `/results` | P | — |
  | ReferenceRatios | `/stocks/financials/v1/ratios?ticker=AAPL&limit=1` | `/results` | P | personal |
  | ReferenceRelatedCompanies | `/v1/related-companies/AAPL` | `/results` | P | — |
  | ReferenceRiskFactorTaxonomy | `/stocks/taxonomies/vX/risk-factors?taxonomy.gte=1&limit=5` | `/results` | P | — |
  | ReferenceRiskFactors | `/stocks/filings/vX/risk-factors?ticker=MGLD&filing_date=2025-09-19&limit=5` | `/results` | P | — |
  | ReferenceSecFiling | `/v1/reference/sec/filings/0001683168-26-006873` | — | yes | — |
  | ReferenceSecFilingFiles | `/v1/reference/sec/filings/0001683168-26-006873/files?limit=2&sort=sequence&order=asc` | `/results` | yes | — |
  | ReferenceSecFilings | `/v1/reference/sec/filings?type=10-K&filing_date=20260902&limit=2&sort=filing_date&order=desc` | `/results` | C | — |
  | ReferenceShortInterest | `/stocks/v1/short-interest?ticker=A&settlement_date=2025-03-14&limit=5` | `/results` | P | — |
  | ReferenceShortVolume | `/stocks/v1/short-volume?ticker=A&date=2025-03-25&limit=5` | `/results` | P | — |
  | ReferenceSplits | `/v3/reference/splits?ticker=AAPL&execution_date.gte=2005-01-01&execution_date.lte=2020-12-31&limit=5` | `/results` | C | — |
  | ReferenceTenKSections | `/stocks/filings/10-K/vX/sections?ticker=AAPL&filing_date=2023-11-03&section=risk_factors&limit=2` | `/results` | C | — |
  | ReferenceThirteenFHoldings | `/stocks/filings/vX/13-F?filer_cik=0001067983&filing_date=2024-11-14&limit=10` | `/results` | P | — |
  | ReferenceTickerDetails | `/v3/reference/tickers/AAPL?date=2024-01-16` | — | P | — |
  | ReferenceTickerEvents | `/vX/reference/tickers/META/events?types=ticker_change` | `/results/events` | P | — |
  | ReferenceTickerTypes | `/v3/reference/tickers/types?asset_class=stocks&locale=us` | `/results` | L | — |
  | ReferenceTickers | `/v3/reference/tickers?market=stocks&ticker=A&date=2024-01-16&limit=1` | `/results` | C | — |
  | StocksAggregates | `/v2/aggs/ticker/AAPL/range/1/day/2024-01-02/2024-01-10?adjusted=true&sort=asc&limit=2` | `/results` | C | — |
  | StocksDividends | `/stocks/v1/dividends?ticker=AAPL&ex_dividend_date=2025-08-11&limit=5` | `/results` | P | — |
  | StocksEma | `/v1/indicators/ema/AAPL?timestamp.gte=2024-01-01&timestamp.lte=2024-03-31&timespan=day&window=10&limit=2` | `/results/values` | P | — |
  | StocksGroupedDaily | `/v2/aggs/grouped/locale/us/market/stocks/2026-08-07?adjusted=true&include_otc=false` | `/results` | P | — |
  | StocksLastQuote | `/v2/last/nbbo/AAPL` | — | P | — |
  | StocksLastTrade | `/v2/last/trade/AAPL` | — | P | — |
  | StocksMacd | `/v1/indicators/macd/AAPL?timestamp.gte=2024-01-01&timestamp.lte=2024-03-31&timespan=day&short_window=12&long_window=26&signal_window=9&limit=2` | `/results/values` | C | — |
  | StocksMovers | `/v2/snapshot/locale/us/markets/stocks/gainers` | `/tickers` | P | — |
  | StocksOpenClose | `/v1/open-close/AAPL/2024-01-05?adjusted=true` | — | P | — |
  | StocksPreviousClose | `/v2/aggs/ticker/AAPL/prev?adjusted=true` | `/results` | P | — |
  | StocksQuotes | `/v3/quotes/AAPL?timestamp=2024-01-16&order=asc&limit=50&sort=timestamp` | `/results` | C | — |
  | StocksRsi | `/v1/indicators/rsi/AAPL?timestamp.gte=2024-01-01&timestamp.lte=2024-03-31&timespan=day&window=14&limit=2` | `/results/values` | P | — |
  | StocksSma | `/v1/indicators/sma/AAPL?timestamp.gte=2024-01-01&timestamp.lte=2024-03-31&timespan=day&window=10&expand_underlying=true&limit=2` | `/results/values` | C | — |
  | StocksSnapshot | `/v2/snapshot/locale/us/markets/stocks/tickers/AAPL` | — | P | — |
  | StocksSnapshotLive | `/v2/snapshot/locale/us/markets/stocks/tickers/AAPL` | — | V | business |
  | StocksSnapshots | `/v2/snapshot/locale/us/markets/stocks/tickers?tickers=AAPL,MSFT` | `/tickers` | P | — |
  | StocksSnapshotsLive | `/v2/snapshot/locale/us/markets/stocks/tickers?tickers=AAPL,MSFT` | `/tickers` | V | business |
  | StocksSplits | `/stocks/v1/splits?ticker=AAPL&execution_date=2005-02-28&limit=5` | `/results` | P | — |
  | StocksTrades | `/v3/trades/AAPL?timestamp=2024-01-16&order=asc&limit=50&sort=timestamp` | `/results` | C | — |

  Use this initial `sampleKeys` entry. All other rows omit `sampleKeys` until supported by
  measured or documented presence variability.

  | Fixture | Path | Reason |
  |---|---|---|
  | ReferenceOptionsContract | `$/results/additional_underlyings` | Additional deliverables depend on whether the contract was adjusted. |

  | Disabled fixture | Exact `reason` |
  |---|---|
  | ReferenceIposV1 | The v1 route has a dated 404 pin under D21. |
  | ReferenceNewsLastPage | Hand-written terminal page for traversal. |
  | ReferenceSecFilingsLastPage | Trimmed second page with its cursor removed for traversal. |
  | ReferenceTickersLastPage | Hand-written terminal page for traversal. |
  | SingularWithoutResults | Hand-written success envelope with its payload removed. |
  | StocksDevTrades | Hand-written sample for the unreleased dev route with a dated 404 pin. |
  | StocksExchanges | The stocks exchanges route has a dated 404 pin under D21. |
  | StocksExchangesLastPage | Hand-written terminal page for traversal of a route with a dated 404 pin. |
  | StocksHistoricQuotes | The retired v2 quote route has a dated 404 pin under D21. |
  | StocksHistoricTrades | The retired v2 trade route has a dated 404 pin under D21. |
  | StocksMacdLastPage | Hand-written terminal page for traversal. |
  | StocksMoversLive | Movers capture trimmed to two records from a changing ranking. |
  | StocksMoversWithoutConditions | Capture trimmed to the one record exercising omitted trade conditions. |
  | StocksQuotesLastPage | Hand-written terminal page for traversal. |
  | StocksSmaLastPage | Hand-written terminal page for traversal. |
  | StocksSnapshotsMissingDecimals | Capture trimmed to the one untraded ticker exercising omitted decimal fields. |
  | StocksTradesLastPage | Hand-written terminal page for traversal. |
  | Unauthorized | Hand-written authentication error envelope. |

- [ ] Run the task build and tests. **Done.** Every current fixture is accounted for.
  Invalid and incomplete input fails before any request path exists.

## Task 2 · Compare observed JSON shapes

- [ ] In `JsonShapeTests.cs` write these tests. Run with
  `-class "MassiveDotNet.FixtureCapture.Tests.JsonShapeTests"` and record RED.

| Test | Assertion and intended RED |
|---|---|
| `ValuesOrderAndArrayCountDoNotChangeShape` | Compare `[{"x":1,"b":true},{"x":2,"b":false}]` with `[{"b":false,"x":1.25e2}]`. No messages. Value, order or count comparison flags a difference. |
| `ArrayItemsUnifyAcrossEveryRowAndNestedArray` | Compare `[[{"a":1},{"b":true}]]` with `[[{"a":2}],[{"b":false}]]`. No messages. First-row-only traversal loses a key. |
| `ReportsNewAndMissingFieldsWithDifferentSeverity` | `{"old":1}` versus `{"new":1}` gives advisory `NEW $/new - live field` then drift `MISSING $/old - fixture field absent live`. Symmetric severity fails. |
| `ReportsFixtureOptionalKeysAsSampleDifferences` | `[{"x":1},{"y":true}]` versus `[{"y":false}]` reports only `SAMPLE $/*/x - fixture field absent in this sample`. Treating all union keys as universally present flags drift. |
| `PresenceAllowanceKeepsKindAndNullChecks` | With `$/x` allowed, `{"x":1}` versus `{}` gives `SAMPLE`. Versus `{"x":"1"}` gives `KIND $/x - fixture Number, live String`. Versus `{"x":null}` gives `NULL $/x - live contains null`. A blanket subtree exemption loses the latter two. |
| `ExplicitNullAndMissingPropertyAreDifferent` | `[{"x":1},{}]` versus `[{"x":2},{"x":null}]` reports one `NULL $/*/x - live contains null`. In reverse, it reports `UNOBSERVED $/*/x - null absent in this sample`. Counting missing values as explicit null masks the drift. |
| `NullOnlyAndEmptyArraySupplyNoItemKind` | `{"a":null,"b":[]}` versus `{"a":2,"b":[{"x":3}]}` gives the non-null and item advisories at `$/a` and `$/b/*` and the null-absent advisory at `$/a`. An empty array provides no item kind or `NEW` at `x`. |
| `MixedKindsKeepObjectAndArrayChildren` | `[{"a":1},[true],4]` versus `[{"a":"s"},[false],"s"]` reports drift `KIND $/* - fixture Array, Number, Object, live Array, Object, String` and `KIND $/*/a - fixture Number, live String`. Replacing a mixed node with one kind suppresses a change. |
| `EscapesPathSegmentsAndTreatsOnlyRootNextUrlAsOptional` | `{"next_url":"a","a/b~*":{"next_url":"b"}}` versus `{"a/b~*":{}}` gives `MISSING $/a~1b~0~2/next_url - fixture field absent live` and `SAMPLE $/next_url - fixture field absent in this sample`. A name-wide cursor exemption or ambiguous paths fails. |
| `RefusesDuplicateJsonMemberNames` | `JsonShape.Read` throws `JsonException` for `{"r":[{"x":1,"x":"2"}]}`. A last-value-wins parser makes the kind depend on order. |

- [ ] Add `JsonShape.cs` with `internal static JsonDocument Read(ReadOnlyMemory<byte> utf8)` and
  `internal static IReadOnlyList<ShapeFinding> Compare(JsonElement fixture, JsonElement live,
  IReadOnlyDictionary<string, string> sampleKeys)`. `ShapeFinding` is an
  internal record carrying `Path`, `Code`, `Detail` and `IsDrift`. Build the union and
  presence counts from the design. Count objects separately from non-object members at a
  mixed node. In `Read`, parse with strict JSON syntax, depth 64 and duplicate names rejected.
  Return the document to be disposed by its caller. If live is null-only
  and that null is already drift, emit `NULL` alone at that node. If converting shape paths
  to display strings, escape control characters at display time, after ordinal sorting.
  For the two findings of code `UNOBSERVED` at the same path, use ordinal detail as the
  last sort key.

- [ ] Rebuild and run. **Done.** The comparison sees every observed kind, reports the first
  differing path for absent branches and leaves ordinary value changes green.

## Task 3 · Credentials, HTTP and capture guard

- [ ] Add the following tests. `RecordingHandler` is a test-only `HttpMessageHandler` that
  stores method, URI and Authorization for each request and returns a response supplied by the
  test. Give it a queue or a function so more than one response can be scripted. Each handler
  is private to one test.

| Test | Assertion and intended RED |
|---|---|
| `CaptureCredentialsTests.EnvironmentWinsAndFallbackUsesOnlyNamedAssignments` | Inject environment key `from-env` and fallback lines `# MASSIVE_API_KEY=ignored`, `OTHER=value`, ` MASSIVE_API_KEY = 'from-settings' `, `MASSIVE_PLAN="BuSiNeSs"`. Assert key `from-env`, plan `business`. With a blank env key, assert `from-settings`. When both variables are in env the fallback delegate is never called. Inverted precedence or eager settings I/O fails. |
| `CaptureCredentialsTests.MissingAndInvalidCredentialsHaveFixedMessages` | Assert `MASSIVE_API_KEY is required.` for missing key, `MASSIVE_API_KEY has an invalid Bearer token format.` for `bad key`, `MASSIVE_PLAN must be personal or business.` for `test-invalid-plan`. An unset plan reads `personal`. An exception that echoes input fails the exact assertion. |
| `CaptureClientTests.SendsOneBearerGetAndDoesNotFollowCursor` | `/v3/reference/tickers/types?asset_class=stocks&locale=us` becomes the exact HTTPS Massive URI. One GET, header `Bearer fixture-test-token`, empty request body, response `{"next_url":"https://example.invalid/elsewhere","results":[{}]}`. A second request, query authentication or parsed SDK model fails. |
| `CaptureClientTests.ProductionHandlerDisablesRedirectsAndCookies` | Construct the handler via its factory, inspect `AllowAutoRedirect` and `UseCookies`, assert both false. Defaults fail. The test sends no request with this handler. |
| `CaptureClientTests.FailedStatusAndTransportDoNotExposeServerText` | Stub a `302` with a different-host Location, `403`, `429`, and a thrown `HttpRequestException("fixture-test-token")`. Responses report exactly `HTTP 302.`, `HTTP 403.`, `HTTP 429.`, and `Request failed.`. An error that reads the body into diagnostics or follows a redirect fails. |
| `CaptureClientTests.RefusesResponsesPastTheBufferLimit` | Use a response containing `8 * 1024 * 1024 + 1` bytes. Expect `Request failed.`. The default buffer would accept it. |
| `CaptureGuardTests.RejectsRawEscapedAndEncodedSecrets` | With key `fixture-test-token` refuse `{"request_id":"fixture-test-token"}`, `{"x":"fixture-test-\u0074oken"}`, `{"x":"fixture-test-%2574oken"}`, `{"x":"https://example.invalid/?%2561piKEY%253Dother"}`, and `{"fixture-test-token":1}`. The exception says only `Response contains sensitive data.`. A raw-only scanner misses escaped forms. |
| `CaptureGuardTests.RejectsAccountIdentifiersAndKeepsPublicIdentifiers` | Refuse `{"x":[{"AcCoUnT_Id":17}]}`, `{"account-number":null}`, `{"x":"https://example.invalid/a?user_id=1"}` and `{"x":"https://example.invalid/accounts/123"}`. Accept `{"ticker":"AAPL","cik":"0000320193","filing_id":"public-filing","request_id":"r"}`. A top-level-only scan or broad identifier wildcard fails. |

- [ ] Implement `CaptureCredentials.cs` with `ResolvePlan()` and `RequireKey()` on an
  internal `CaptureCredentials(Func<string, string?> environment, Func<IEnumerable<string>> settings)`.
  Trim env values, then parse the first matching assignment by splitting at its first
  `=`, comparing names ordinally and removing one matching pair of single or double
  quotes around a trimmed value. Ignore blank lines and lines starting with `#`. Treat a
  missing file as empty settings in the production adapter. Memoize the injected
  settings only when first needed. Use RFC 6750 Bearer token characters (ASCII alphanumeric
  and `-._~+/`, then optional trailing `=`) and require a nonempty token before padding.
  Expose only fixed failure messages.

- [ ] Implement `CaptureClient.cs` with `CreateProductionHandler()` returning
  `SocketsHttpHandler` configured as in the tests, and
  `FetchAsync(string target, string key, CancellationToken cancellationToken)` on an internal
  client wrapping an injected `HttpClient`. Set the client buffer cap to `8 * 1024 * 1024`
  bytes before sending, keep the default timeout and use the default buffered completion mode.
  A per-request timeout is `Request failed.`. Caller-requested cancellation propagates.
  The return value is the response body bytes. Dispose request and response. Reserve
  application-controlled exception messages for `HTTP <code>.` and `Request failed.`.
  The runner handles cancellation separately and supplies an already validated target.

- [ ] Implement `CaptureGuard.EnsureSafe(JsonElement root, string rawJson, string key)`.
  Walk each property name and string token, apply the design's exact account-name set and
  credential checks, and examine the raw text for the key and `apiKey=`. Inspect URL query
  key names and the path segments specified in the design in decoded string values with an
  absolute HTTP(S) URL. For percent escapes, repeatedly unescape while the string changes
  and shrinks, checking each spelling. Decode JSON strings through the DOM before checking
  escaped forms. Throw only `Response contains sensitive data.` for a refusal.

- [ ] Build and run. **Done.** The transport has a fixed credential destination, and the
  guard refuses encoded credential and account fields using body-free diagnostics.

## Task 4 · Check command and exit contract

- [ ] Add the tests in `CheckCommandTests.cs`. `CommandWorkspace.cs` creates a temporary
  root, minimal source and manifest at the design's relative paths, two output writers and
  injected credential and handler delegates. Dispose it after each test. Use xUnit's
  cancellation token. Unless stated otherwise, the manifest names one eligible fixture
  `Sample` with target `/sample`, plan `any`, `refresh: true` and body `{"x":1}`.

| Test | Assertion and intended RED |
|---|---|
| `CheckReportsAdvisoryFieldsAndLeavesTheSourceUntouched` | Stub `{"x":2,"z":true}`. Stdout is `OK Sample`, `  NEW $/z - live field`, then `Checked 1, drift 0, skipped 0, errors 0.`. Exit 0, stderr empty, file bytes identical. A value comparison or write in check mode fails. |
| `CheckReturnsOneForAChangedKind` | Stub `{"x":"1"}`. Stdout is `DRIFT Sample`, `  KIND $/x - fixture Number, live String`, `Checked 1, drift 1, skipped 0, errors 0.`. Exit 1. A checker that prints drift but exits 0 fails. |
| `CheckContinuesAfterRequestErrorsAndSortsRows` | Supply rows `Zulu`, `Alpha` and `Other` in that order. `Alpha` gets 403, `Other` changes kind and `Zulu` matches. Assert lines start `ERROR Alpha - HTTP 403.`, `DRIFT Other`, then `OK Zulu` with the `Other` detail in place. Summary `Checked 2, drift 1, skipped 0, errors 1.`, exit 2, three requests. An early abort or exit 1 loses the transport error. |
| `CheckSkipsExcludedRowsAndRowsOnTheOtherPlan` | On personal with eligible `Sample`, disabled `Disabled` having reason `Derived page.` and business `Other`, assert one request, `SKIP Disabled - Derived page.`, `SKIP Other - Requires MASSIVE_PLAN=business.` and summary `Checked 1, drift 0, skipped 2, errors 0.`. Single `--fixture Other` sends no request, prints that skip and exits 2. |
| `AnEmptyLiveSampleCannotReportACleanShape` | With `sampleArray: "/results"`, compare `{"results":[{"x":1}]}` with `{"results":[]}`. Expect `ERROR Sample - Empty response sample.`, summary `Checked 0, drift 0, skipped 0, errors 1.` and exit 2. Comparison on the empty set cannot stand in for coverage. |
| `RejectsAConfiguredArrayPointerWithNoFixtureItems` | With `sampleArray: "/results"` and fixture `{"results":[]}`, assert exit 2, stderr `Invalid fixture manifest.` and zero requests. Validating only the live response sends a pointless request. |
| `InvalidInputsNeverEchoArgumentsOrResponseBodies` | Theory for unknown flag `--fixture-test-token`, unknown fixture selected by the name `fixture-test-token`, malformed response containing that text and a valid response with that text in a property name. Expect the relevant fixed message below, exit 2, and neither writer contains the marker. No request for either invalid CLI case. |
| `AllSkippedCannotReportACleanCheck` | Manifest with one disabled row. Assert `Checked 0, drift 0, skipped 1, errors 0.`, exit 2, and no credential or handler access. Returning success based on drift count alone fails. |

- [ ] Implement the entry point around
  `internal static Task<int> CaptureApplication.RunAsync(string[] args, string? repositoryRoot,
  TextWriter output, TextWriter error, Func<string, string?> environment,
  Func<IEnumerable<string>> settings, Func<HttpMessageHandler> handler,
  CancellationToken cancellationToken)`.
  The only check forms are `check` and `check --fixture NAME`, with exact lowercase tokens.
  Parse the refresh form now and connect it in Task 5. Validate source and complete manifest
  coverage before credential access. A named row is selected by an ordinal match. For an
  eligible row with `sampleArray`, resolve the pointer in the fixture and require a nonempty
  array before issuing its request. Resolve it in the response to detect a present empty array.
  Parse both documents with `JsonShape.Read` and run the guard before reporting any path.
  A source JSON parse failure is
  `Invalid fixture source.`; an invalid array pointer in source is `Invalid fixture manifest.`.
  Check processes rows sequentially. Resolve the plan only when an enabled row was selected,
  and the key and handler only when there is a request to send. All rows with plan `any`
  qualify under either plan. Catch expected I/O, HTTP, JSON and cancellation failures with
  fixed messages, and ensure the process boundary cannot print an unhandled exception with
  raw input. Replace any occurrence of the active key in a rendered output line with
  `[redacted]` before writing.

  ```text
  Usage:
    FixtureCapture check [--fixture NAME]
    FixtureCapture refresh --fixture NAME
  ```

  | Condition | Exact output |
  |---|---|
  | Invalid arguments | Usage above on stderr |
  | Startup failure | Fixed diagnostic on stderr, for example `Could not locate the repository root (MassiveDotNet.slnx).`, `Unknown fixture.`, `Invalid fixture manifest.`, `Invalid fixture source.`, `Fixture manifest does not match Fixtures.cs.`, `Could not read fixture inputs.`, a credential message from Task 3, or `FixtureCapture failed.` for an unexpected process failure |
  | Per-row match, drift or skip | `OK <name>`, `DRIFT <name>`, or `SKIP <name> - <reason>` on stdout. Wrong plan uses `Requires MASSIVE_PLAN=<plan>.`. |
  | Per-row error | `ERROR <name> - <message>` on stdout. Message is from Task 3, `Invalid JSON response.` or `Empty response sample.`. |
  | Comparison detail | Two leading spaces followed by `<code> <path> - <detail>` on stdout |
  | Check summary | `Checked <n>, drift <n>, skipped <n>, errors <n>.` on stdout. Checked includes both OK and DRIFT. |
  | Cancellation | `Cancelled.` on stderr, exit 2 |

  Exit 0 for at least one check comparison and zero drift or errors. Exit 1 for drift when
  there are no errors. Exit 2 for request errors, invalid input, cancellation or zero
  completed comparisons. Wire `Program.cs` to locate the root as CodeGen does, use
  `Console.Out`, `Console.Error`, `Environment.GetEnvironmentVariable`, the root's
  gitignored credential file and the production handler factory. Supply the process's
  cancellation token and cancel it from `Console.CancelKeyPress`.

- [ ] Rebuild and run. **Done.** The check command has a stable output and exit contract
  and a stubbed negative case, and its only production entry point is the local executable.

## Task 5 · Normalize and refresh the selected raw string

- [ ] Add these tests and record RED. Reuse `CommandWorkspace` and `RecordingHandler`.

| Test | Assertion and intended RED |
|---|---|
| `FixtureRefreshTests.SortKeysAndKeepArrayOrderAndNumberSpelling` | Body `{"z":[{"b":1.0,"a":9007199254740993},{"a":2}],"a":null}` normalizes to two-space LF-indented JSON with outer order `a,z`, inner order `a,b`, unchanged numeric spellings and array order, and no terminal LF. Floating-point roundtripping or sorting arrays fails. |
| `FixtureRefreshTests.NormalizesOnlyTopLevelStringVolatileTokens` | With `{"z":{"request_id":"nested"},"next_url":"https://api.massive.com/a?cursor=one","request_id":"populated"}`, expect the two exact sentinels from the design and `"nested"` intact. Separate theory keeps an absent token absent and null token null. A blanket key rewrite or removal fails. |
| `FixtureSourceTests.ReplacePreservesBomCrlfCommentsAndNeighborBytes` | Embed two constants, XML comments, a non-ASCII character and mixed line endings in a BOM-prefixed byte array. Use CRLF on the first opening line, replace that fixture, compare the expected complete byte array and parse both constants. Whole-file line-ending normalization or a semicolon change breaks equality. |
| `FixtureSourceTests.ReplaceUsesOneMoreQuoteThanTheLongestRun` | Exercise the splicer directly with synthetic body `before """ after`. Assert four quotes on each delimiter, with the content and suffix preserved. A hard-coded three collides. |
| `RefreshCommandTests.RefreshWithUnchangedDataProducesNoSecondDiff` | Two scripted 200s for `Sample` use identical data and reversed key order, distinct `request_id` and `next_url` strings. First prints `REFRESHED Sample`, second `UNCHANGED Sample`, both exit 0. Verify the selected constant after the first write, neighboring bytes, exact identical bytes after the second, two requests total and absence of temporary files. Keeping volatile values causes a second diff. |
| `RefreshCommandTests.RefusesSensitiveBodiesBeforeTouchingTheSource` | Use each refused body from Task 3, including `{"request_id":"fixture-test-token"}`. Exit 2 and `ERROR Sample - Response contains sensitive data.`. Original file and directory entries are identical. A guard after normalization misses the volatile-field credential. |
| `RefreshCommandTests.RefusesSensitiveDataElsewhereInCandidateSource` | Theory injecting the active key or `apiKey=other` in a neighboring comment, or `{"account_id":7}` in a neighboring constant. Expect exit 2, `ERROR Sample - Response contains sensitive data.`, and unchanged source and directory entries. Guarding only the response lets sensitive bytes reach the temp file. |
| `RefreshCommandTests.IneligibleRefreshSendsNoRequest` | A published-sample row is checkable but has `refresh: false`, `refreshReason: "Published values."`. Expect `SKIP Sample - Published values.`, exit 2 and zero requests. Ignoring refresh eligibility sends a request. |
| `RefreshCommandTests.ConcurrentSourceEditPreventsReplacement` | In the stub handler, add a comment to the source after the command took its snapshot. Expect exit 2 and `ERROR Sample - Fixtures.cs changed during refresh.`. The edited bytes and directory entries survive. Blind replacement loses the edit. |
| `FixtureRefreshTests.ActiveReplacementLockPreventsASecondWrite` | Pre-own `.Fixtures.cs.fixture-capture.lock` in the temporary source directory. Attempt a changed replacement. The error is `Another refresh is replacing Fixtures.cs.`. The original bytes and the pre-existing lock survive. Concurrent refreshes without a lock can overwrite each other. |

- [ ] In `FixtureRefresh.cs` implement `Normalize(JsonElement response)` with
  `Utf8JsonWriter` using `Indented = true`, `IndentSize = 2`, `IndentCharacter = ' '`
  and `NewLine = "\n"`. Sort object properties recursively and write original numeric
  tokens via `WriteRawValue`. Keep ordinary values. Use `"fixture-capture"` for the
  top-level string `request_id` and `"https://api.massive.com/?cursor=fixture-capture"`
  for the top-level string `next_url`. Require a JSON object or array for refresh,
  and use `Invalid JSON response.` for a scalar, invalid syntax or duplicate keys.

- [ ] Add `internal byte[] Replace(string name, string body)` to `FixtureSource`.
  Track the original bytes, the literal's opening and closing quote offsets and the
  opening line's newline. Build LF or CRLF line breaks from that newline, prefix
  body lines with eight spaces and compute the quote run as in the design. Strict UTF-8
  plus explicit BOM preservation gives byte round-tripping outside the selected span.
  Validate the selected fixture JSON and run the response guard before normalizing.
  For an eligible `sampleArray`, apply the same live empty-row check as check mode.
  Before writing the candidate, scan its complete text for the active key and
  case-insensitive `apiKey=`. Parse and guard the JSON of each preserved body.
  Use `Invalid fixture source.` for unparseable source and the guard's fixed message for
  sensitive data. Finish these checks before acquiring a lock or opening a temp file.

- [ ] In `FixtureRefresh.cs` implement
  `ReplaceFile(string path, byte[] original, byte[] candidate)` returning true on
  replacement, false on unchanged. For an unchanged candidate confirm the current bytes
  match the snapshot and return before opening a lock or temp file. For a changed
  candidate, hold `.Fixtures.cs.fixture-capture.lock` (exclusive create, no sharing)
  while comparing current bytes to the snapshot and writing
  `.Fixtures.cs.fixture-capture-<guid>.tmp` with exclusive create in the same directory.
  Close the temp then atomically overwrite the source with `File.Move` using overwrite.
  Delete only files owned by this invocation, in `finally`. The application reports
  `Could not replace Fixtures.cs.` for other write errors. A lock left by abrupt process
  termination may be removed after confirming that no refresh is active.

- [ ] Connect `refresh --fixture NAME` in `CaptureApplication`. Use the same selection,
  credential, HTTP and guard paths. Send one request for one eligible fixture. Print
  `REFRESHED <name>` or `UNCHANGED <name>` and exit 0. Skip or failure uses the same per-row
  messages and exit 2, with no check summary. When a source edit invalidates the snapshot,
  a fresh invocation starts with the newer source.

- [ ] Rebuild and run. **Done.** A guarded splice replaces one literal, and a second
  refresh over unchanged data writes nothing. A refusal or concurrent edit preserves the source.

## Task 6 · Solution, CI discovery and contributor documentation

- [ ] Create `tests/MassiveDotNet.FixtureCapture.Tests/ProjectWiringTests.cs`.
  `FixtureCaptureProjectsAreInTheSolutionAndOnlyTheTestProjectIsDiscoverable` locates the
  checkout as Task 1 does, reads `MassiveDotNet.slnx` with `XDocument`, and asserts the two
  exact project paths in the expected `/tools/` and `/tests/` folders, with
  `IsPackable=false` on both and `IsTestProject=true` declared only on the test project.
  RED before editing the solution is the missing console and test project paths.

- [ ] Add the two solution members. The `build` job in `.github/workflows/ci.yml` restores
  and builds the solution, runs `dotnet test ... --filter "Category!=Integration"`, then
  checks the filtered list for `LiveTests`. `no-live-credentials` scans workflows for
  references matching `secrets\.[A-Za-z_]*(MASSIVE|POLYGON)[A-Za-z_]*`. The new tests
  need no integration marker or credentials. Existing CI commands discover them with
  solution membership and have no production CLI invocation.

- [ ] In `CLAUDE.md`, add D49 after the last architecture row, using `D49` even if
  D47 and D48 land separately. Record the local tool, manifest coverage, first-page
  shape comparison, advisory additions, guarded single-constant refresh and offline CI.
  Add the tool and manifest to Layout, add `MassiveDotNet.FixtureCapture.Tests` to the
  Offline table, and replace the Testing paragraph that gives the spec sync sole
  responsibility for detecting moves. Document local `check`, `check --fixture NAME`,
  `refresh --fixture NAME`, the credential precedence and plan selection, exit meanings,
  diff review and the matching offline test. Keep the existing D21 status pins in place.
  Add this under `CHANGELOG.md` `[Unreleased]` · Added.

  > **Repository tooling** — local REST fixture shape checks and guarded, single-fixture
  > refresh through `MassiveDotNet.FixtureCapture` (#27).

- [ ] Build the solution warning-free and run the five offline assemblies directly.

```bash
dotnet build MassiveDotNet.slnx --no-restore -m:1 -nodeReuse:false -p:UseSharedCompilation=false -p:NuGetAudit=false
for fixture_capture_suite in Rest WebSocket CodeGen Extensions.DependencyInjection FixtureCapture; do
  dotnet "tests/MassiveDotNet.$fixture_capture_suite.Tests/bin/Debug/net10.0/MassiveDotNet.$fixture_capture_suite.Tests.dll"
done
```

  Record the six known direct-runner REST allocation cases if they occur. The controller runs
  the CI-style filter under the normal harness for the allocation gate.

- [ ] **Done.** The solution compiles the tool, the offline selection covers the new assembly,
  and the documented local commands and manifest policy match the implementation.

## Task 7 · Controller runs live acceptance

Only the controller runs these commands. Supply the key through the environment or the
checkout-root credential file. Select the plan matching the supplied key. Use a disposable
local checkout or preserve the source bytes for restoration. Run the snapshots while their
expected fields are populated. Keep the record to fixture names, path diagnostics, exit codes
and the reviewed source diff.

- [ ] **Clean baseline.** Run the all-row check once with a suitably entitled personal key
  and once with a suitably entitled Business key, each with matching `MASSIVE_PLAN`.

```bash
dotnet run --project tools/MassiveDotNet.FixtureCapture --no-build -- check
```

  Expected exit 0, `drift 0` and `errors 0` on both runs, at least one compared row per run,
  and each eligible row compared on its required plan. Confirm the initially proposed routes
  and parameters against real results. If a request selects different records from those
  intended, correct the selector. For a demonstrated presence-only sample difference, record
  its precise path and reason, or document why the entire sample lacks a comparable request.
  Genuine structural drift blocks the zero-drift acceptance until resolved and remains visible
  in the report. Do not treat 401, 403, 404, 429 or empty results as a successful comparison.

- [ ] **Deliberately altered fixture.** Confirm
  `dotnet run --project tools/MassiveDotNet.FixtureCapture --no-build -- check --fixture ReferenceSecFiling`
  prints `OK ReferenceSecFiling` and exits 0. In that fixture alone, replace the value of
  `results` with `[]`. Run the same command. The check must now report
  `DRIFT ReferenceSecFiling` and `KIND $/results - fixture Array, live Object`, summary
  `Checked 1, drift 1, skipped 0, errors 0.`, and exit 1. Restore the original source bytes.

- [ ] **Live refresh compiles and the existing tests pass.** Run the command below.
  Expect exit 0 and `REFRESHED ReferenceSecFiling`. Review the diff for the expected
  single-literal change, account identifiers and embedded credentials. Rebuild and execute
  the existing SEC filing test class against the refreshed source. Run the refresh again
  against the same fixed record and compare the file bytes with the first refresh.
  Expected `UNCHANGED ReferenceSecFiling` and exit 0 when the record stayed unchanged.

```bash
dotnet run --project tools/MassiveDotNet.FixtureCapture --no-build -- refresh --fixture ReferenceSecFiling
dotnet build tests/MassiveDotNet.Rest.Tests --no-restore -m:1 -nodeReuse:false -p:UseSharedCompilation=false -p:NuGetAudit=false
dotnet tests/MassiveDotNet.Rest.Tests/bin/Debug/net10.0/MassiveDotNet.Rest.Tests.dll \
  -class "MassiveDotNet.Rest.Tests.ReferenceSecFilingsTests"
```

  In particular, `GetFilingBuildsThePathAndDeserializesTheObject` still asserts the accession
  number, form type and public CIK with the refreshed constant. Restore the original source
  bytes after acceptance. Keep any independent recapture in its own reviewed change.

- [ ] **Done.** Both live plan passes are clean, the deliberate kind mutation exits 1 and
  the fixed live recapture compiles, passes the existing tests and leaves zero second diff
  against unchanged upstream. The controller records any unfinished acceptance criterion.
