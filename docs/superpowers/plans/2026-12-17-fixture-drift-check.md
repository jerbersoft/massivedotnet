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
| 1 | `MassiveDotNet.FixtureCapture.csproj`, `Program.cs`, `FixtureSource.cs`, `FixtureManifest.cs`, `fixtures.json`, and root `MassiveDotNet.slnx` | `MassiveDotNet.FixtureCapture.Tests.csproj`, `FixtureSourceTests.cs`, `FixtureManifestTests.cs` |
| 2 | `JsonShape.cs` | `JsonShapeTests.cs` |
| 3 | `CaptureCredentials.cs`, `CaptureClient.cs`, `CaptureGuard.cs` | `CaptureCredentialsTests.cs`, `CaptureClientTests.cs`, `CaptureGuardTests.cs`, `RecordingHandler.cs` |
| 4 | `CaptureApplication.cs`, `Program.cs` | `CheckCommandTests.cs`, `CommandWorkspace.cs` |
| 5 | `FixtureRefresh.cs`, `FixtureSource.cs`, `CaptureApplication.cs` | `FixtureSourceTests.cs`, `FixtureRefreshTests.cs`, `RefreshCommandTests.cs`, `CheckCommandTests.cs` |
| 6 | `CLAUDE.md` and `CHANGELOG.md` at the root | `ProjectWiringTests.cs` |
| 7 | Temporary local changes to the existing REST `Fixtures.cs`. Edit `fixtures.json` only for a verified selector correction, an evidenced presence-only `sampleKeys` allowance, or a demonstrably unrepresentative row. | Existing `ReferenceSecFilingsTests.cs` |

## Task 1 · Manifest and source inventory

- [ ] Create the two projects following `tools/MassiveDotNet.CodeGen/MassiveDotNet.CodeGen.csproj`
  and `tests/MassiveDotNet.CodeGen.Tests/MassiveDotNet.CodeGen.Tests.csproj`. Set
  `OutputType=Exe` and `IsPackable=false` on each. Set `IsTestProject=true` and use the same
  three centrally versioned test references in the test project. Reference the new tool from the
  tests and add `InternalsVisibleTo Include="MassiveDotNet.FixtureCapture.Tests"` in the tool.
  Use each project name as its root namespace. Start `Program.cs` with `return 2;` until Task 4
  wires the entry point. In the same step add these members to `MassiveDotNet.slnx` so
  `BuildGateTests.TheSolutionListsExactlyTheProjectsOnDisk` stays green.

  | Solution folder | Project path |
  |---|---|
  | `/tools/` | `tools/MassiveDotNet.FixtureCapture/MassiveDotNet.FixtureCapture.csproj` |
  | `/tests/` | `tests/MassiveDotNet.FixtureCapture.Tests/MassiveDotNet.FixtureCapture.Tests.csproj` |

  Restore the new project graph against the installed package cache.

```bash
fixture_capture_feed=$(mktemp -d)
dotnet restore tests/MassiveDotNet.FixtureCapture.Tests --source "$fixture_capture_feed" -p:NuGetAudit=false
rmdir "$fixture_capture_feed"
```

If the sandbox cannot restore the new projects, the controller runs
`dotnet restore tests/MassiveDotNet.FixtureCapture.Tests -p:NuGetAudit=false` with network
access before this task's `--no-restore` build. This restores both new project files.

- [ ] Add these tests, run the task build and record RED.

| Test | Assertion and intended RED |
|---|---|
| `FixtureSourceTests.ReadsMultilineRawConstantsWithDifferentDelimiters` | A UTF-8 input declares `First` with three quotes and `Second` with four. Their logical bodies are exactly `{"x":1}` and `[]`, respectively. A three-quote-only reader misses `Second`. |
| `FixtureSourceTests.RefusesUnsupportedDuplicateAndUnterminatedConstants` | Theory using `public const string Sample = "{}";`, two valid declarations of `Sample`, and a three-quote opening with no close. All throw `FormatException` with `Invalid fixture source.`. A permissive scan silently drops or replaces a declaration. |
| `FixtureManifestTests.ManifestCoversEveryRestFixture` | From the test assembly's path walk to `MassiveDotNet.slnx`. Read the real source and manifest. Compare name sets from the manifest, `FixtureSource`, and an independent regex matching `public const string NAME` declaration lines. Removing `ReferenceSecFiling` from a test copy or adding `UnlistedFixture` to the source copy must cause `RequireCoverage` to throw `Fixture manifest does not match Fixtures.cs.`. A partial manifest passes only if coverage is skipped. |
| `FixtureManifestTests.RejectsIncompleteRowsAndDuplicateNames` | Theory covering a duplicate name, duplicate JSON key, version `2`, absent `refreshReason` with false, disabled row with a target, an unknown property and a whitespace-only reason. Exact exception message `Invalid fixture manifest.`. A permissive parser accepts at least one case. |
| `FixtureManifestTests.RejectsTargetsThatCanChangeOriginOrCarryCredentials` | Theory using `https://example.invalid/a`, `//example.invalid/a`, `/%252Fexample.invalid/a`, `/%5Ca`, `/%2E%2E/a`, `/a#fragment`, `/a?%2561piKey=x`, `/a?CuRsOr=x`, `/a?x=%q0`, `/a?x=%25q0`, `/a?x=%255C`, `/a?x=%2520`, `/a?x=%250A` and `/a?x=%2523fragment`. Each throws `Invalid fixture manifest.`. A check limited to raw input, path segments or query keys admits at least one case. |
| `FixtureManifestTests.PreservesTheValidatedEscapedTarget` | `/v3/reference/options/contracts/O%3AAAPL211119C00085000?as_of=2021-11-01` loads with its `Target` unchanged. Passing the decoded spelling to the caller loses `%3A`. |
| `FixtureManifestTests.ValidatesAndResolvesSampleArrayPointers` | With `{"a/b":{"~key":[[],[1]]},"*":[],"":[]}`, resolve `""` to the root, `/a~1b/~0key/1` to `[1]`, `/*` and `/` to `[]`. On `[[1]]`, `/0` selects `[1]` and `/00`, `/-`, `/1`, `/2147483648` and `/-1` are unresolved. Manifest rows with `results`, `#/results`, `/a~2b` or `/a~` throw `Invalid fixture manifest.`. Treating a pointer as a comparison path or silently accepting a bad escape fails. |

- [ ] Implement the following interfaces. Use `JsonDocument` plus explicit field checks. Convert
  parse failures to the fixed `FormatException` messages. Reject duplicate keys at every manifest
  object. An enabled row has exactly `name`, `target`, `plan`, `refresh` plus
  `refreshReason` iff false, and optional `sampleArray` and `sampleKeys`. A disabled row
  has exactly `name` and `reason`. Validate `sampleArray` with `SamplePointer.IsValid` and
  accept `sampleKeys` as an object mapping non-root comparison paths to nonblank reasons.
  Check the complete target, including query values, before decoding and after each percent
  decode until stable. At each layer reject `#`, backslashes, whitespace, control characters
  and malformed percent escapes anywhere in the target. Split at the first `?`. Require
  exactly one leading `/` and reject authority syntax and `.` or `..` path segments, including
  when a decoding layer exposes them. Split query fields at `&` and take the key before the
  first `=`. Reject `apiKey` and `cursor` using ordinal case-insensitive comparison. After all
  layers pass, resolve the supplied escaped target against `https://api.massive.com` and verify
  scheme `https`, host `api.massive.com`, port 443, empty user info and empty fragment. Keep
  that supplied escaped target in `FixtureEntry.Target` for the request.

```csharp
internal sealed record FixtureEntry(
    string Name, string? Target, string? Plan, bool Refresh, string? Reason,
    string? RefreshReason, string? SampleArray, IReadOnlyDictionary<string, string> SampleKeys);

// FixtureManifest
internal static IReadOnlyList<FixtureEntry> Load(string json);
internal static void RequireCoverage(IReadOnlyList<FixtureEntry> rows, IEnumerable<string> names);

// SamplePointer, in FixtureManifest.cs
internal static bool IsValid(string pointer);
internal static bool TryResolve(JsonElement root, string pointer, out JsonElement value);

// FixtureSource
internal static FixtureSource Parse(byte[] bytes);
internal IReadOnlyDictionary<string, string> Bodies { get; }
```

  Use the same RFC 6901 token parser in both `SamplePointer` methods. The empty string
  selects the root. Otherwise split on `/` after the leading slash and decode `~1` as `/`
  and `~0` as `~` in one pass. Reject other tilde sequences and URI-fragment form. Match
  object keys ordinally, including empty keys. For arrays accept `0` or a decimal index with
  no leading zero, using ASCII digits. Return false for an invalid pointer, a missing key,
  `-`, an out-of-range index, or traversal through a scalar. An asterisk is an ordinary key.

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

- [ ] Run the task build and tests. With the existing REST test project's assets restored,
  verify the solution membership gate directly.

```bash
dotnet test tests/MassiveDotNet.Rest.Tests --no-restore -m:1 -nodeReuse:false -p:UseSharedCompilation=false -p:NuGetAudit=false \
  --filter 'FullyQualifiedName=MassiveDotNet.Rest.Tests.BuildGateTests.TheSolutionListsExactlyTheProjectsOnDisk'
```

  **Done.** Every current fixture is accounted for. Invalid and incomplete input fails before
  any request path exists. Both projects are in `MassiveDotNet.slnx` and the membership gate passes.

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
| `EscapesRenderedComparisonPathsAfterOrdinalSorting` | Compare `{}` with `{"lineA":1,"line\nbreak":2}`. In order, the two `NEW` findings have paths `$/line` plus a literal LF plus `break`, then `$/lineA`. `EscapePathForDisplay` renders them as `$/line\nbreak` and `$/lineA`, with no literal LF in either string. Sorting after escaping reverses the findings. |
| `RefusesDuplicateJsonMemberNames` | `JsonShape.Read` throws `JsonException` for `{"r":[{"x":1,"x":"2"}]}`. A last-value-wins parser makes the kind depend on order. |

- [ ] Add `JsonShape.cs` with `internal static JsonDocument Read(ReadOnlyMemory<byte> utf8)` and
  `internal static IReadOnlyList<ShapeFinding> Compare(JsonElement fixture, JsonElement live,
  IReadOnlyDictionary<string, string> sampleKeys)`. `ShapeFinding` is an
  internal record carrying `Path`, `Code`, `Detail` and `IsDrift`. Build the union and
  presence counts from the design. Count objects separately from non-object members at a
  mixed node. In `Read`, parse with strict JSON syntax, depth 64 and duplicate names rejected.
  Return the document to be disposed by its caller. If live is null-only
  and that null is already drift, emit `NULL` alone at that node. Sort unescaped `Path`, then
  `Code`, then `Detail` ordinally. Add `internal static string EscapePathForDisplay(string path)`
  to `JsonShape`. Use `JsonEncodedText.Encode(path).ToString()` to JSON-escape the already
  sorted path at render time, leaving out the surrounding JSON string quotes. Keep `Path`
  unescaped for sorting and for matching `sampleKeys` after the `~0`, `~1` and `~2` segment escapes.

- [ ] Rebuild and run. **Done.** The comparison sees every observed kind, reports the first
  differing path for absent branches and leaves ordinary value changes green.

## Task 3 · Credentials, HTTP and capture guard

- [ ] Add the following tests. `RecordingHandler` is a test-only `HttpMessageHandler` with
  `internal RecordingHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)`
  and `internal IReadOnlyList<RecordedRequest> Requests { get; }`. Record each request before
  calling `respond`. `RecordedRequest` carries `HttpMethod Method`, `Uri Uri`,
  `AuthenticationHeaderValue? Authorization` and `byte[]? Content`. Copy content with the request
  token while the request is alive. Record null for no content and an empty array for present,
  zero-length content. Script multiple responses with a queue in the test's callback. Each
  handler is private to one test.

| Test | Assertion and intended RED |
|---|---|
| `CaptureCredentialsTests.EnvironmentWinsAndFallbackUsesOnlyNamedAssignments` | Inject environment key `from-env` and fallback lines `# MASSIVE_API_KEY=ignored`, `OTHER=value`, ` MASSIVE_API_KEY = 'from-settings' `, `MASSIVE_PLAN="BuSiNeSs"`. Assert key `from-env`, plan `business`. With a blank env key, assert `from-settings`. When both variables are in env the fallback delegate is never called. Inverted precedence or eager settings I/O fails. |
| `CaptureCredentialsTests.ReadsSettingsOnceAndTreatsBlankAssignmentsAsAbsent` | With blank env values and fallback lines `MASSIVE_API_KEY='  '` and `MASSIVE_PLAN=`, assert `ResolvePlan()` returns `personal` and `RequireKey()` throws `MASSIVE_API_KEY is required.`. Call both again and assert the settings delegate was invoked once and its result was enumerated once. A reread or treating a blank quoted value as a token fails. |
| `CaptureCredentialsTests.MissingAndInvalidCredentialsHaveFixedMessages` | Assert `MASSIVE_API_KEY is required.` for missing key, `MASSIVE_API_KEY has an invalid Bearer token format.` for `bad key`, `MASSIVE_PLAN must be personal or business.` for `test-invalid-plan`. An unset plan reads `personal`. An exception that echoes input fails the exact assertion. |
| `CaptureCredentialsTests.DoesNotTrimUnmatchedQuotes` | Fallback `MASSIVE_API_KEY='fixture-test-token` throws `MASSIVE_API_KEY has an invalid Bearer token format.` and `MASSIVE_PLAN='business"` throws `MASSIVE_PLAN must be personal or business.`. Trimming quote characters independently accepts a malformed assignment. |
| `CaptureClientTests.SendsOneBearerGetAndDoesNotFollowCursor` | `/v3/reference/tickers/types?asset_class=stocks&locale=us` becomes `https://api.massive.com/v3/reference/tickers/types?asset_class=stocks&locale=us`. Assert one recorded GET with `Authorization` equal to `Bearer fixture-test-token` and `Content` null. Compare the returned bytes to UTF-8 `{"next_url":"https://example.invalid/elsewhere","results":[{}]}`. A second request, query authentication, request content or parsed SDK model fails. |
| `CaptureClientTests.ProductionHandlerDisablesRedirectsAndCookies` | Construct the handler via its factory. Assert `AllowAutoRedirect` and `UseCookies` are false and `MaxResponseDrainSize` is 0. Defaults allow redirects, cookies and draining on disposal. The test sends no request with this handler. |
| `CaptureClientTests.FailedStatusAndTransportDoNotExposeServerText` | Stub a `302` with a different-host Location, `403`, `429`, and a thrown `HttpRequestException("fixture-test-token")`. Assert `CaptureRequestException.StatusCode` is 302, 403, 429 or null with exact messages `HTTP 302.`, `HTTP 403.`, `HTTP 429.` and `Request failed.`. Following a redirect or echoing transport details fails. |
| `CaptureClientTests.ReportsNonOkStatusWithoutReadingAnOversizedBody` | A `403` response advertises `Content-Length: 8388609` and has content that fails if opened or read. Assert `CaptureRequestException.StatusCode` is 403, message `HTTP 403.` and zero body accesses. Buffered completion can fail before making the status available. |
| `CaptureClientTests.RefusesResponsesPastTheBufferLimit` | With the same client, stream two `200` responses without `Content-Length`, one of 8388608 bytes and one of 8388609 bytes. Assert the former returns all bytes and the latter throws `CaptureRequestException` with null status and `Request failed.`. A header-only limit accepts the second response. |
| `CaptureClientTests.FetchTimeoutAndCallerCancellationCoverTheResponseBody` | Return `200` headers immediately and a content stream whose reads wait for cancellation. Set the test client's `Timeout` to one second with target-typed `new(0, 0, 1)`. Without caller cancellation expect `CaptureRequestException` with null status and `Request failed.`. In a separate call cancel the caller token when the read starts and expect `OperationCanceledException`. A timeout that stops at headers leaves the read waiting. |
| `CaptureGuardTests.RejectsRawEscapedAndEncodedSecrets` | With key `fixture-test-token` refuse `{"request_id":"fixture-test-token"}`, `{"x":"fixture-test-\u0074oken"}`, `{"x":"fixture-test-%2574oken"}`, `{"x":"https://example.invalid/?%2561piKEY%253Dother"}`, and `{"fixture-test-token":1}`. The exception says only `Response contains sensitive data.`. A raw-only scanner misses escaped forms. |
| `CaptureGuardTests.RejectsNestedPercentEscapesInRawText` | `EnsureRawTextSafe` with key `fixture-test-token` refuses raw text `fixture-test-%2574oken` and `%2561piKEY%253Dother` with `Response contains sensitive data.`. Decoding only JSON strings misses both raw-text cases. |
| `CaptureGuardTests.RejectsAccountIdentifiersAndKeepsPublicIdentifiers` | Refuse `{"x":[{"AcCoUnT_Id":17}]}`, `{"account-number":null}`, `{"x":"https://example.invalid/a?user_id=1"}`, `{"x":"https://example.invalid/accounts/123"}`, `{"x":"/a?user_id=1"}`, `{"x":"?user_id=1"}` and `{"x":"a?%2575ser%255fid=1"}`. Accept `{"ticker":"AAPL","cik":"0000320193","filing_id":"public-filing","request_id":"r","x":"/a?cik=1"}`. An absolute-only query scan or broad identifier wildcard fails. |

- [ ] Implement `CaptureCredentials.cs` with `internal string ResolvePlan()` and
  `internal string RequireKey()` on an
  internal `CaptureCredentials(Func<string, string?> environment, Func<IEnumerable<string>> settings)`.
  Use a nonblank trimmed environment value before consulting the fallback for that variable.
  Ignore blank lines and lines starting with `#` after trimming. Split at the first `=`,
  match the trimmed name ordinally, and use its first assignment. Trim the value and remove
  one matching outer pair of single or double quotes. Leave unmatched or mismatched quotes
  in place for validation. Blank or whitespace-only values after quote removal are absent.
  Call the injected settings delegate and materialize its lines once on first fallback.
  Production uses the fixed checkout-root `.env`, with a missing file treated as empty.
  Default the plan to `personal` and return `personal` or `business` in lowercase after
  ordinal case-insensitive validation. Use RFC 6750 Bearer token characters (ASCII alphanumeric
  and `-._~+/`, then optional trailing `=`) and require a nonempty token before padding.
  Use `CaptureCredentialsException` for the three fixed diagnostics in the tests.

- [ ] Implement `CaptureClient.cs` with `internal CaptureClient(HttpClient client)`,
  `internal static SocketsHttpHandler CreateProductionHandler()` with redirects and cookies
  disabled and `MaxResponseDrainSize = 0` to prevent background body reads on disposal,
  and `internal Task<byte[]> FetchAsync(string target, string key,
  CancellationToken cancellationToken = default)`. The runner owns the injected client and
  supplies the validated escaped target. Send one Bearer GET to `https://api.massive.com`
  with `HttpCompletionOption.ResponseHeadersRead`. For any status other than 200 throw
  `CaptureRequestException` immediately, without opening or reading the content.
  For 200, stream the body and enforce the cap of `8 * 1024 * 1024` (8388608) bytes during
  reads, even without `Content-Length`. Return the body bytes on success. Keep the production
  `HttpClient.Timeout` default of 100 seconds. Link the caller's token and set
  `CancelAfter(client.Timeout)` before sending, then use that linked token through the final
  body read. Dispose request, response, stream and linked token source.
  `CaptureRequestException` has `internal int? StatusCode { get; }`. A non-200 sets that
  property and has the fixed message `HTTP <code>.` with invariant decimal digits. A transport
  or body I/O failure, cap breach or timeout has null status and `Request failed.`. Propagate
  caller-requested cancellation as `OperationCanceledException`. The runner maps these typed
  failures without using server text or underlying exception messages.

- [ ] Implement `internal static void CaptureGuard.EnsureSafe(JsonElement root, string rawJson,
  string key)` and `internal static void CaptureGuard.EnsureRawTextSafe(string rawText, string key)`
  as members of `CaptureGuard`. Apply `EnsureRawTextSafe` to the raw JSON. In the raw text,
  decoded property names and decoded string values, look for the key as an ordinal substring
  and `apiKey=` as an ordinal case-insensitive substring. Check the original spelling and each
  successive percent-decoded form until stable, including nested escapes in the raw text.
  In decoded property names and URL query keys, reject `account`, `accountid`, `accountidentifier`,
  `accountnumber`, `userid`, `organizationid` and `subscriptionid` after ignoring ASCII case,
  hyphens and underscores. Inspect query syntax in string values at every decoding layer, for
  absolute and relative URLs including query-only references. Take the query after `?` and
  before `#`, split at `&` and inspect each key before the first `=`. In absolute HTTP(S) URLs
  also refuse a nonempty identifier segment immediately after `/account/` or `/accounts/`.
  Use the DOM for JSON string unescaping. Throw `SensitiveCaptureException` with only
  `Response contains sensitive data.` for a refusal.

- [ ] Build and run. **Done.** The transport has a fixed credential destination, and the
  guard refuses encoded credential and account fields using body-free diagnostics.

## Task 4 · Check command and exit contract

- [ ] Add the tests in `CheckCommandTests.cs`. `CommandWorkspace.cs` creates a temporary
  root with `tests/MassiveDotNet.Rest.Tests/Fixtures.cs` and
  `tools/MassiveDotNet.FixtureCapture/fixtures.json`, two output writers and injected
  environment, settings and `RecordingHandler` factory delegates. Dispose it after each
  test. Use xUnit's cancellation token. Unless stated otherwise, inject key
  `fixture-test-token` and plan `personal`. The manifest names one eligible fixture `Sample`
  with target `/sample`, plan `any`, `refresh: true` and body `{"x":1}`.

| Test | Assertion and intended RED |
|---|---|
| `CheckReportsAdvisoryFieldsAndLeavesTheSourceUntouched` | Stub `{"x":2,"z":true}`. Stdout is `OK Sample`, `  NEW $/z - live field`, then `Checked 1, drift 0, skipped 0, errors 0.`. Exit 0, stderr empty, file bytes identical. A value comparison or write in check mode fails. |
| `CheckReturnsOneForAChangedKind` | Stub `{"x":"1"}`. Stdout is `DRIFT Sample`, `  KIND $/x - fixture Number, live String`, `Checked 1, drift 1, skipped 0, errors 0.`. Exit 1. A checker that prints drift but exits 0 fails. |
| `CheckContinuesAfterRequestErrorsAndSortsRows` | Supply rows `Zulu`, `Alpha` and `Other` in that order. `Alpha` gets 403, `Other` changes kind and `Zulu` matches. Assert lines start `ERROR Alpha - HTTP 403.`, `DRIFT Other`, then `OK Zulu` with the `Other` detail in place. Summary `Checked 2, drift 1, skipped 0, errors 1.`, exit 2, three requests. An early abort or exit 1 loses the transport error. |
| `CheckSkipsExcludedRowsAndRowsOnTheOtherPlan` | On personal with eligible `Sample`, disabled `Disabled` having reason `Derived page.` and business `Other`, assert one request, `SKIP Disabled - Derived page.`, `SKIP Other - Requires MASSIVE_PLAN=business.` and summary `Checked 1, drift 0, skipped 2, errors 0.`. Single `--fixture Other` sends no request, prints that skip and exits 2. |
| `CheckRedactsEarlySkipsBeforeWriting` | Disabled `Alpha` with reason `Uses fixture-test-token.` sorts before eligible `Sample`. Assert stdout starts with `SKIP Alpha - Uses [redacted].`, then `OK Sample`, with one request. Neither writer contains `fixture-test-token`. Printing a skip before key resolution leaks the key. |
| `CheckRendersComparisonPathsAsSingleJsonEscapedLines` | With fixture `{}` and live `{"lineA":1,"line\nbreak":2}`, assert the indented `NEW $/line\nbreak - live field` and `NEW $/lineA - live field` each occupy one line and occur in that order. Rendering an unescaped path or sorting after escaping fails. |
| `AnEmptyLiveSampleCannotReportACleanShape` | With `sampleArray: "/results"`, compare `{"results":[{"x":1}]}` with `{"results":[]}`. Expect `ERROR Sample - Empty response sample.`, summary `Checked 0, drift 0, skipped 0, errors 1.` and exit 2. Comparison on the empty set cannot stand in for coverage. |
| `RejectsAConfiguredArrayPointerWithNoFixtureItems` | With `sampleArray: "/results"` and fixture `{"results":[]}`, assert exit 2, stderr `Invalid fixture manifest.` and zero requests. Validating only the live response sends a pointless request. |
| `CheckPreflightsEveryEligibleFixtureBeforeTheFirstRequest` | `Alpha` is a valid eligible row. Eligible `Zulu` has either malformed JSON `{` or body `{"results":[]}` with pointer `/results`. Assert exit 2, empty stdout, zero requests and no handler construction. Stderr is respectively `Invalid fixture source.` or `Invalid fixture manifest.`. Per-row validation in the fetch loop sends `Alpha` first. |
| `InvalidInputsNeverEchoArgumentsOrResponseBodies` | Theory for unknown flag `--fixture-test-token`, unknown fixture selected by the name `fixture-test-token`, malformed response containing that text and a valid response with that text in a property name. Expect the relevant fixed message below, exit 2, and neither writer contains the marker. No request for either invalid CLI case. |
| `AllSkippedCannotReportACleanCheck` | Manifest with one disabled row. Assert `Checked 0, drift 0, skipped 1, errors 0.`, exit 2, and zero calls to the environment, settings and handler delegates. In the wrong-plan-only variant, supply `personal` for `MASSIVE_PLAN` from env and assert no `MASSIVE_API_KEY`, settings or handler access. Resolving a key or returning success fails. |
| `NullRepositoryRootUsesTheAppContextWalk` | Call `RunAsync` with a null root, `check --fixture ReferenceSecFiling`, synthetic environment values, a settings delegate that throws if called and a stub 403. Assert one GET to `https://api.massive.com/v1/reference/sec/filings/0001683168-26-006873`, `ERROR ReferenceSecFiling - HTTP 403.` and exit 2. A null-root rejection cannot reach the stub. |
| `RefreshIsNotYetAvailable` | `refresh --fixture Sample` with an injected root that does not exist returns 2, writes `Refresh is not yet available.` on stderr, leaves stdout empty and calls none of the injected environment, settings or handler delegates. Workspace lookup or usage output is premature. |

- [ ] Implement the entry point around
  `internal static Task<int> CaptureApplication.RunAsync(string[] args, string? repositoryRoot,
  TextWriter output, TextWriter error, Func<string, string?> environment,
  Func<IEnumerable<string>>? settings, Func<HttpMessageHandler> handler,
  CancellationToken cancellationToken = default)`.
  The only check forms are `check` and `check --fixture NAME`, with exact lowercase tokens.
  Parse `refresh --fixture NAME` now. Until it is connected, a valid refresh form exits 2
  with `Refresh is not yet available.` on stderr before any workspace or credential access.
  For a null `repositoryRoot`, use the CodeGen walk from `AppContext.BaseDirectory` up to
  the first directory containing `MassiveDotNet.slnx`. Use a supplied root directly.
  If `settings` is null, provide a lazy checkout-root `.env` adapter to `CaptureCredentials`.
  A missing file is empty. Other settings I/O failures use `Could not read credential settings.`.

  Validate the source declarations, every manifest row and complete coverage before plan or
  key lookup. Select a named row by ordinal match. Resolve `MASSIVE_PLAN` only when an enabled
  row was selected. All rows with plan `any` qualify under either plan. Before the first HTTP
  request, preflight every selected eligible row by parsing its fixture body with `JsonShape.Read`
  and resolving any `sampleArray` via `SamplePointer.TryResolve`. Require it to select a nonempty
  array in the fixture. Any parse or pointer failure aborts the entire check with exit 2 and
  `Invalid fixture source.` or `Invalid fixture manifest.` respectively on stderr. Parse each
  response with `JsonShape.Read` and run `CaptureGuard.EnsureSafe` on both inputs before reporting
  comparison paths. Resolve the same pointer in the response. A present empty array is a row
  error. Compare a missing or wrong-kind live value as usual.

  Process rows sequentially in ordinal name order. Buffer early `SKIP` lines until the active
  key has been resolved on a run that will fetch. If startup or key resolution fails, emit the
  fixed stderr diagnostic and discard pending skips. For an all-skipped run, emit skips and the
  summary through the same output boundary with no active key. A disabled-only selection calls
  neither credential delegate. A wrong-plan selection may resolve the plan to establish
  eligibility. Neither case resolves `MASSIVE_API_KEY` or constructs an HTTP handler. For fetching
  runs build one `HttpClient` from the handler factory after preflight and key resolution, use
  `new CaptureClient(client)` and dispose the client when finished.

  Write all stdout and stderr lines through one boundary. Replace every ordinal occurrence of a
  resolved active key with `[redacted]` before writing. Redaction takes precedence over the
  exact strings below, including for early skips. Map expected failures by type and close the
  process boundary with `FixtureCapture failed.` for unexpected exceptions.

  ```text
  Usage:
    FixtureCapture check [--fixture NAME]
    FixtureCapture refresh --fixture NAME
  ```

  | Condition | Exact output |
  |---|---|
  | Invalid arguments | Usage above on stderr |
  | Refresh recognized before wiring | `Refresh is not yet available.` on stderr, exit 2 |
  | Startup failure | Fixed diagnostic on stderr, exit 2. Use `Could not locate the repository root (MassiveDotNet.slnx).`, `Unknown fixture.`, `Invalid fixture manifest.`, `Invalid fixture source.`, `Fixture manifest does not match Fixtures.cs.`, `Could not read fixture inputs.`, `Could not read credential settings.`, `MASSIVE_API_KEY is required.`, `MASSIVE_API_KEY has an invalid Bearer token format.`, `MASSIVE_PLAN must be personal or business.`, or `FixtureCapture failed.` as appropriate. |
  | Per-row match, drift or skip | `OK <name>`, `DRIFT <name>`, or `SKIP <name> - <reason>` on stdout. Wrong plan uses `Requires MASSIVE_PLAN=<plan>.`. |
  | Per-row error | `ERROR <name> - <message>` on stdout. Map `CaptureRequestException.StatusCode` to `HTTP <code>.` or `Request failed.` when null, `SensitiveCaptureException` to `Response contains sensitive data.`, and invalid response JSON or a live empty sample to `Invalid JSON response.` or `Empty response sample.` respectively. |
  | Comparison detail | Two leading spaces followed by `<code> <path> - <detail>` on stdout. Pass the sorted finding's `Path` through `JsonShape.EscapePathForDisplay` when rendering. |
  | Check summary | `Checked <n>, drift <n>, skipped <n>, errors <n>.` on stdout. Checked includes both OK and DRIFT. |
  | Cancellation | `Cancelled.` on stderr, exit 2 |

  Exit 0 for at least one check comparison and zero drift or errors. Exit 1 for drift when
  there are no errors. Exit 2 for request errors, invalid input, cancellation or zero
  completed comparisons. Wire `Program.cs` to `RunAsync` with null root and settings,
  `Console.Out`, `Console.Error`, `Environment.GetEnvironmentVariable` and
  `CaptureClient.CreateProductionHandler`. Supply the process's cancellation token and
  cancel it from `Console.CancelKeyPress`.

- [ ] Rebuild and run. **Done.** The check command has a stable output and exit contract
  and a stubbed negative case, and its only production entry point is the local executable.

## Task 5 · Normalize and refresh the selected raw string

- [ ] Add these tests and record RED. Reuse `CommandWorkspace` with synthetic key
  `fixture-test-token`, plan `personal` and `RecordingHandler`. In `RefreshCommandTests`,
  put `Sample` between constants `Before` and `After` with bodies `{"before":1}` and
  `{"after":2}`. Give both neighbors disabled manifest rows with exactly `name` and
  `reason: "Neighbor fixture."`. The selected row is `Sample`, target `/sample`, plan `any`,
  `refresh: true` and body `{"x":1}` unless a test overrides it. Inject `RefreshFileOperations`
  to record every exclusive create, move and delete. Clear the recorder before the second
  invocation in the idempotence test. Assert zero calls at refusal and unchanged boundaries.

| Test | Assertion and intended RED |
|---|---|
| `FixtureRefreshTests.SortKeysAndKeepArrayOrderAndNumberSpelling` | Body `{"z":[{"b":1.0,"a":9007199254740993},{"a":2}],"a":null}` normalizes to two-space LF-indented JSON with outer order `a,z`, inner order `a,b`, unchanged numeric spellings and array order, and no terminal LF. Floating-point roundtripping or sorting arrays fails. |
| `FixtureRefreshTests.NormalizesOnlyTopLevelStringVolatileTokens` | With `{"z":{"request_id":"nested"},"next_url":"https://api.massive.com/a?cursor=one","request_id":"populated"}`, expect `"https://api.massive.com/?cursor=fixture-capture"` and `"fixture-capture"` at the top level and `"nested"` intact. Separate theory keeps an absent token absent and null token null. A blanket key rewrite or removal fails. |
| `FixtureSourceTests.ReplacePreservesBomCrlfCommentsAndNeighborBytes` | Embed two constants, XML comments, a non-ASCII character and mixed line endings in a BOM-prefixed byte array. Use CRLF on the first opening line, replace that fixture, compare the expected complete byte array and parse both constants. Whole-file line-ending normalization or a semicolon change breaks equality. |
| `FixtureSourceTests.ReplaceUsesOneMoreQuoteThanTheLongestRun` | Exercise the splicer directly with synthetic body `before """ after`. Assert four quotes on each delimiter, with the content and suffix preserved. A hard-coded three collides. |
| `RefreshCommandTests.RefreshWithUnchangedDataProducesNoSecondDiff` | Script `{"x":2,"request_id":"one","next_url":"https://api.massive.com/a?cursor=one"}` and `{"next_url":"https://api.massive.com/a?cursor=two","request_id":"two","x":2}`. First prints `REFRESHED Sample`, second `UNCHANGED Sample`, both exit 0. Verify the selected body is sorted `next_url`, `request_id`, `x` with both sentinels and `x: 2` after the first write. Verify neighboring bytes, identical second file bytes, two requests, absence of temporary files and zero file-operation calls on the second run. Rewriting identical bytes fails the recorder assertion. |
| `RefreshCommandTests.AcceptsScalarJsonWithoutASampleArray` | Each of `"scalar"`, `12.50e+1`, `true`, `false` and `null` as the complete 200 body yields `REFRESHED Sample` and exit 0. Parse the replaced fixture and assert its body exactly equals that scalar spelling. A root-kind restriction refuses valid JSON. |
| `RefreshCommandTests.PreflightsTheSelectedFixtureBeforeFetching` | Theory using `Sample` body `{` with no pointer, or `{"results":[]}` with `/results`. Expect respectively `ERROR Sample - Invalid fixture source.` or `ERROR Sample - Invalid fixture manifest.` on stdout, exit 2, empty stderr and no requests or file-operation calls. Validating after fetch sends a request for invalid input. |
| `RefreshCommandTests.RequiresAConfiguredSampleArrayInTheReplacement` | With `Sample` body `{"results":[{}]}` and `sampleArray: "/results"`, stub `{"results":[]}`, `{}`, `{"results":{}}` or `true`. Assert exit 2, `ERROR Sample - Empty response sample.` for the empty array and `ERROR Sample - Invalid JSON response.` for the other cases, with zero file-operation calls. Replacing with a body without a nonempty selected array invalidates the fixture. |
| `RefreshCommandTests.RefusesSensitiveBodiesBeforeTouchingTheSource` | Use the refused bodies below as 200 responses. Exit 2 and `ERROR Sample - Response contains sensitive data.`. Assert zero file-operation calls and identical original file bytes and directory entries. A guard after normalization misses the volatile-field credential. |
| `RefreshCommandTests.RefusesSensitiveDataElsewhereInCandidateSource` | With live body `{"x":2}`, inject `fixture-test-token`, `apiKey=other` or `fixture-test-%2574oken` in an `After` comment, or replace the `After` body with `{"account_id":7}`. Expect exit 2, `ERROR Sample - Response contains sensitive data.`, zero file-operation calls and unchanged source and directory entries. Guarding only the response lets sensitive bytes reach the temp file. |
| `RefreshCommandTests.IneligibleRefreshSendsNoRequest` | A published-sample row is checkable but has `refresh: false`, `refreshReason: "Published values."`. Expect `SKIP Sample - Published values.`, exit 2 and zero requests. Ignoring refresh eligibility sends a request. |
| `RefreshCommandTests.ConcurrentSourceEditPreventsReplacement` | Stub `{"x":2}`. In `CreateNew` for `.Fixtures.cs.fixture-capture-<guid>.tmp`, append `// concurrent edit` to the source after the initial snapshot check. Expect exit 2 and `ERROR Sample - Fixtures.cs changed during refresh.`. Assert the edited bytes survive, the move was never called and the owned temp and lock were removed. Checking only before the temp write loses the edit. |
| `FixtureRefreshTests.ActiveReplacementLockPreventsASecondWrite` | Pre-own `.Fixtures.cs.fixture-capture.lock` in the temporary source directory. Attempt a changed replacement. Expect `FixtureReplacementException` with `Another refresh is replacing Fixtures.cs.`. The original bytes and the pre-existing lock survive. Concurrent refreshes without a lock can overwrite each other. |
| `FixtureRefreshTests.LockCreationIoFailureReportsAWriteError` | With no lock present, inject an `IOException` from `CreateNew` for the lock. Expect `FixtureReplacementException` with `Could not replace Fixtures.cs.`, no temp create, move or delete, and intact source. Mapping every lock I/O failure to contention gives the wrong diagnostic. |

  Refused responses are `{"request_id":"fixture-test-token"}`, `{"x":"fixture-test-\u0074oken"}`,
  `{"x":"fixture-test-%2574oken"}`, `{"x":"https://example.invalid/?%2561piKEY%253Dother"}`,
  `{"fixture-test-token":1}`, `{"x":[{"AcCoUnT_Id":17}]}`, `{"account-number":null}`,
  `{"x":"https://example.invalid/a?user_id=1"}`, `{"x":"https://example.invalid/accounts/123"}`,
  `{"x":"/a?user_id=1"}`, `{"x":"?user_id=1"}` and `{"x":"a?%2575ser%255fid=1"}`.

- [ ] In `FixtureRefresh.cs` implement `internal static string Normalize(JsonElement response)` with
  `Utf8JsonWriter` using `Indented = true`, `IndentSize = 2`, `IndentCharacter = ' '`
  and `NewLine = "\n"`. Sort object properties recursively and write original numeric
  tokens via `WriteRawValue`. Keep ordinary values. Use `"fixture-capture"` for the
  top-level string `request_id` and `"https://api.massive.com/?cursor=fixture-capture"`
  for the top-level string `next_url`. Accept any single valid JSON value, including a
  scalar, when there is no `sampleArray` constraint. Use `Invalid JSON response.` for
  invalid syntax or duplicate keys. Return a logical body without a terminal newline.

- [ ] Add `internal byte[] Replace(string name, string body)` to `FixtureSource`.
  Track the original bytes, the literal's opening and closing quote offsets and the opening
  line's newline. Replace from the opening quote through the closing quote, excluding the
  semicolon. Match the opening line's LF or CRLF and prefix body lines with eight spaces.
  Use one more quote than the longest consecutive quote run in the body, with a minimum of
  three. Strict UTF-8 and explicit BOM preservation keep bytes outside that span identical.
  Before requesting the selected eligible row, parse its fixture body with `JsonShape.Read`.
  If `sampleArray` is set, use `SamplePointer.TryResolve(JsonElement root, string pointer,
  out JsonElement value)` to require a nonempty array. Parse the 200 response with
  `JsonShape.Read` and pass its DOM and raw text to `CaptureGuard.EnsureSafe` before
  normalizing. For a configured `sampleArray`, use the same resolver in the response.
  A resolved empty array gives `Empty response sample.`. A missing or wrong-kind value
  gives `Invalid JSON response.` because the replacement must remain a valid fixture.
  Scan the complete candidate source text with `CaptureGuard.EnsureRawTextSafe`, including
  comments. Parse and guard every preserved fixture body with `JsonShape.Read` and
  `CaptureGuard.EnsureSafe`. Finish these checks before acquiring a lock or opening a temp file.

- [ ] In `FixtureRefresh.cs` implement `internal static bool ReplaceFile(string path, byte[] original,
  byte[] candidate, RefreshFileOperations? fileOperations = null)` returning true on
  replacement and false on unchanged. Define `internal sealed record RefreshFileOperations(
  Func<string, Stream> CreateNew, Action<string, string> MoveOverwriting, Action<string> Delete)`.
  Route each mutating filesystem operation through that seam. Production uses `FileMode.CreateNew`,
  `FileAccess.Write` and `FileShare.None` for `CreateNew`, `File.Move` with `overwrite: true`
  for `MoveOverwriting`, and `File.Delete` for `Delete`.

  For an unchanged candidate, confirm the current bytes match the snapshot and return before
  any mutation call. For a changed candidate acquire sibling `.Fixtures.cs.fixture-capture.lock`
  first, then compare current bytes to the snapshot. Write `.Fixtures.cs.fixture-capture-<guid>.tmp`
  by exclusive create in the same directory. Close the temp, re-read `Fixtures.cs` and compare it
  byte-for-byte to the original snapshot immediately before `MoveOverwriting`. A mismatch at
  either comparison gives `Fixtures.cs changed during refresh.`. Release the lock and delete
  only files owned by this invocation in `finally`.

  An `IOException` from the lock's exclusive create with an existing file at that lock path
  gives `Another refresh is replacing Fixtures.cs.`. Other I/O and permission failures give
  `Could not replace Fixtures.cs.`. Use `FixtureReplacementException` with those fixed messages
  or the snapshot mismatch message. A lock left by abrupt process termination may be removed
  after confirming that no refresh is active.

- [ ] Replace the `Refresh is not yet available.` branch and its `RefreshIsNotYetAvailable`
  test with the refresh path and the `RefreshCommandTests` above. Keep the existing `RunAsync`
  signature and add an internal overload with `RefreshFileOperations? refreshFiles` immediately
  before `CancellationToken cancellationToken`. The original overload supplies null. Pass
  `refreshFiles` to `FixtureRefresh.ReplaceFile` and keep the credential, output redaction and
  HTTP adapters shared. Send one request for one eligible fixture.

  Invalid arguments, workspace read errors, malformed source declarations, invalid manifest
  syntax or coverage, unknown fixture names and credential failures remain startup diagnostics
  on stderr. After selecting an eligible refresh row, failures of its fixture JSON or its
  configured pointer, a preserved body's JSON, the response, the capture guard or replacement
  use `ERROR <name> - <message>` on stdout and exit 2. Use `Invalid fixture source.` for
  unparseable fixture JSON, `Invalid fixture manifest.` for a fixture-side pointer failure,
  `Invalid JSON response.` or `Empty response sample.` for response validation, and
  `Response contains sensitive data.` for `SensitiveCaptureException`. Map `CaptureRequestException`
  to `HTTP <code>.` or `Request failed.` from `StatusCode`. Use the fixed replacement diagnostic
  for `FixtureReplacementException`. Cancellation is `Cancelled.` on stderr and exit 2.
  An ineligible row prints `SKIP <name> - <reason>` and exits 2. Use `reason` for disabled
  rows, `Requires MASSIVE_PLAN=<plan>.` for plan mismatches and `refreshReason` for an eligible
  check row with `refresh: false`. Success prints
  `REFRESHED <name>` or `UNCHANGED <name>` and exits 0. Omit the check summary in refresh.

- [ ] Rebuild and run. **Done.** A guarded splice replaces one literal, and a second
  refresh over unchanged data writes nothing. A refusal or concurrent edit preserves the source.

## Task 6 · CI discovery and contributor documentation

- [ ] Create `tests/MassiveDotNet.FixtureCapture.Tests/ProjectWiringTests.cs`.
  `FixtureCaptureProjectsAreInTheSolutionAndOnlyTheTestProjectIsDiscoverable` locates the
  checkout by walking from `AppContext.BaseDirectory` to `MassiveDotNet.slnx`. Read the
  solution with `XDocument`. Assert `tools/MassiveDotNet.FixtureCapture/MassiveDotNet.FixtureCapture.csproj`
  in `/tools/` and `tests/MassiveDotNet.FixtureCapture.Tests/MassiveDotNet.FixtureCapture.Tests.csproj`
  in `/tests/`, with `IsPackable=false` on both and `IsTestProject=true` declared only on the
  test project. Task 1 already added both solution entries. For RED, temporarily remove the
  test-project entry from the in-memory XML before asserting membership, then restore the
  assertion against the real document for GREEN.

- [ ] Verify the existing CI wiring. The `build` job in `.github/workflows/ci.yml` restores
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

- [ ] Ensure the full solution has restored assets. If needed, the controller runs
  `dotnet restore MassiveDotNet.slnx` before any solution `--no-restore` build. Build the
  solution warning-free and run the five offline assemblies directly.

```bash
dotnet build MassiveDotNet.slnx --no-restore -m:1 -nodeReuse:false -p:UseSharedCompilation=false -p:NuGetAudit=false
for fixture_capture_suite in Rest WebSocket CodeGen Extensions.DependencyInjection FixtureCapture; do
  dotnet "tests/MassiveDotNet.$fixture_capture_suite.Tests/bin/Debug/net10.0/MassiveDotNet.$fixture_capture_suite.Tests.dll"
done
```

  Record any failures per assembly. The preflight observed these six Debug direct-runner
  cases in `MassiveDotNet.Rest.Tests.AllocationTests`.

  | Theory | `rows` | `ceiling` in bytes |
  |---|---:|---:|
  | `DeserializingAggregateRowsStaysUnderItsCeiling` | `1_000` | `109_000` |
  | `DeserializingAggregateRowsStaysUnderItsCeiling` | `10_000` | `1_059_000` |
  | `DeserializingAggregateRowsStaysUnderItsCeiling` | `50_000` | `5_283_000` |
  | `DeserializingTradeRowsStaysUnderItsCeiling` | `1_000` | `170_000` |
  | `DeserializingTradeRowsStaysUnderItsCeiling` | `10_000` | `1_675_000` |
  | `DeserializingTradeRowsStaysUnderItsCeiling` | `50_000` | `8_715_000` |

- [ ] **Controller gate.** Build Release and run the CI-style filter under `dotnet test`.
  In `--list-tests`, confirm `FixtureManifestTests.ManifestCoversEveryRestFixture` and
  `ProjectWiringTests.FixtureCaptureProjectsAreInTheSolutionAndOnlyTheTestProjectIsDiscoverable`
  are discovered and no `LiveTests` are listed. The filtered Release test run is the
  allocation gate. Its result stays pending until the controller runs it.

```bash
dotnet build MassiveDotNet.slnx --no-restore -c Release -m:1 -nodeReuse:false -p:UseSharedCompilation=false -p:NuGetAudit=false
dotnet test MassiveDotNet.slnx --no-build -c Release --filter "Category!=Integration" --list-tests
dotnet test MassiveDotNet.slnx --no-build -c Release --verbosity normal --filter "Category!=Integration"
```

- [ ] **Done.** The solution compiles the tool, the offline selection covers the new assembly,
  and the documented local commands and manifest policy match the implementation.

## Task 7 · Controller runs live acceptance

Only the controller runs these commands. Supply the key through the environment or the
checkout-root credential file. Select the plan matching the supplied key. Use a disposable
local checkout or preserve the source bytes for restoration. Run the snapshots while their
expected fields are populated. Keep the record to fixture names, path diagnostics, exit codes
and the reviewed source diff.

- [ ] **Clean baseline.** Run the all-row check with the available entitled Business key and
  `MASSIVE_PLAN=business` for the `business` and `any` rows. Record `ReferenceBalanceSheets`,
  `ReferenceCashFlowStatements`, `ReferenceIncomeStatements` and `ReferenceRatios` as uncovered
  until a suitably entitled personal key is available. Complete that pass with
  `MASSIVE_PLAN=personal` when the key is available.

```bash
dotnet run --project tools/MassiveDotNet.FixtureCapture --no-build -- check
```

  Each entitled pass must exit 0 with `drift 0`, `errors 0`, at least one compared row and
  all eligible rows compared. Change `tools/MassiveDotNet.FixtureCapture/fixtures.json` only
  on evidence from real results. Correct a selector whose route or parameters select different
  records from those intended. For presence-only sample variability, add the exact path and
  nonblank evidenced reason under `sampleKeys`. Disable a row only with evidence that its
  fixture lacks a comparable request, using exactly `name` and a nonblank `reason`.
  Preserve genuine structural drift in the report and keep zero-drift acceptance pending until
  it is resolved. Statuses 401, 403, 404, 429 and empty results give no comparison evidence.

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

  In particular, `GetFilingBuildsThePathAndDeserializesTheObject` still asserts request URI
  `https://api.massive.com/v1/reference/sec/filings/0001683168-26-006873`, filing ID
  `0001683168-26-006873`, filing date `20260902` and the single entity's company name
  `MYX Inc.` with the refreshed constant. Restore the original source bytes after acceptance.
  Keep any independent recapture in its own reviewed change.

- [ ] **Done.** Record the Business and personal results separately, leaving personal
  acceptance pending while its four rows are uncovered. The deliberate kind mutation exits 1.
  The fixed live recapture compiles, passes the existing tests and leaves zero second diff
  against unchanged upstream. The controller records any other unfinished acceptance criterion.
