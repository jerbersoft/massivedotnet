# MassiveDotNet

A .NET 10 SDK for the **Massive** market data platform (formerly Polygon.io), covering the
REST API, WebSocket streams, and S3 flat files.

Design goals, in priority order: **complete endpoint coverage**, **Native AOT compatibility**,
**minimal allocation**, then ergonomics. Where the first three conflict with convenience, they win —
but never silently: prefer an additive opt-in surface over degrading the default one.

---

## Non-negotiables

Every rule below names how it is enforced. A rule with no enforcement mechanism is a suggestion,
and does not belong in this section.

| # | Rule | Enforced by |
|---|------|-------------|
| 1 | Every non-deprecated REST operation in `specs/openapi.json` is reachable from the public API. | `EndpointCoverageTests` — build fails |
| 2 | Deprecated operations ship, marked `[Obsolete]`. `vX`-prefixed and `dev` operations ship, marked `[Experimental]`. Nothing is silently omitted, and nothing is removed or re-marked on a live observation (D21). | `EndpointCoverageTests` — every mapped entry point carries the attribute exactly where the spec's `x-polygon-deprecation` extension or `vX`-prefixed/`dev` route says so; build fails |
| 3 | No reflection-based serialization anywhere in shipped code. `System.Text.Json` source generation only. | AOT smoke publish must emit **zero** IL warnings |
| 4 | Shipped libraries set `IsAotCompatible` and `IsTrimmable`. | `src/Directory.Build.props`, verified by AOT publish |
| 5 | Generated files (`*.g.cs`) are never hand-edited. Hand-written members go in the matching `partial`. | CI regenerates and fails on any diff |
| 6 | The generator is deterministic: same inputs produce byte-identical output. | CI idempotency check |
| 7 | `MassiveDotNet` (core) references **no** external package other than NodaTime (rule 12) and `System.Threading.RateLimiting` (D30). Every other project stays dependency-free unless listed here. | CI assertion on the restore graph |
| 8 | `Microsoft.Extensions.*` appears only in `MassiveDotNet.Extensions.DependencyInjection`. | CI assertion on the restore graph |
| 9 | Builds are warning-free. `TreatWarningsAsErrors` is on and is not to be relaxed per-project, with one carve-out: the documentation warnings CS1591 and CS1573 are suppressed outside `src`, in the `Directory.Build.props` of `tests/`, `tools/`, and `benchmarks/`, because rule 10 is scoped to the shipped libraries. The style rules that can fail a build are the floor named in `.editorconfig`; the rest are suggestions on purpose. | CI build; `BuildGateTests` asserts the floor and the carve-out's placement |
| 10 | Every public member of a shipped library carries XML documentation. | `GenerateDocumentationFile`, set repo-wide because IDE0005 needs it, plus warnings-as-errors on CS1591 — which only `src` leaves unsuppressed |
| 11 | API keys are never logged, echoed in exception messages, or written to disk. | Code review; see decision D2 |
| 13 | **CI runs entirely offline.** No live API key is ever placed in CI, and no test that calls the service executes there. Integration tests against the live API are committed and run locally; CI excludes them by category but still compiles them, so public API drift breaks the build. | CI holds no credential secret, asserts no workflow references one, and asserts the exclusion actually selected no live test |
| 14 | **The public API surface is a reviewed file.** Every public member of a shipped library has an entry in that project's `PublicAPI.Unshipped.txt`, so adding, removing or retyping anything public is a diff somebody reads. | `Microsoft.CodeAnalysis.PublicApiAnalyzers` — RS0016 on a member with no entry, RS0017 on an entry with no member, both promoted to errors by rule 9 |
| 12 | **NodaTime is the SDK's only temporal vocabulary.** No BCL `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, or `TimeSpan` may be named anywhere in the repository's source. See [Temporal types](#temporal-types) for the vocabulary, the BCL boundary, and the required patterns. | `TemporalTypeTests` — reflection over the public surface, plus a comment- and literal-aware source scan; build fails. `BannedSymbols.txt` adds RS0030 at compile time, which covers *uses* only — see [How this is enforced](#how-this-is-enforced) |

---

## Architecture decisions

Terse by design. The rationale matters more than the restatement — if you are considering
reversing one of these, the "why" column is the argument you need to defeat.

| ID | Decision | Why |
|----|----------|-----|
| D1 | Endpoints are **generated** from `specs/openapi.json` + `specs/endpoints.map.json`; output is **committed**. | 147 operations with 1,182 comparator params. Hand-writing drifts from the spec; committing the output keeps diffs reviewable and adds no consumer build step. |
| D2 | Auth defaults to `Authorization: Bearer`, not the `apiKey` query parameter the spec declares. | Query strings leak into access logs, proxies, and browser history. Query-string auth remains available via `MassiveAuthenticationScheme`. |
| D3 | Errors surface as exceptions (`MassiveApiException`), not `Result<T>`. | Idiomatic for .NET; allocates only on the failure path. |
| D4 | Tick-level types (`Agg`, `Trade`, `Quote`) are `readonly record struct`. Reference types (`Ticker`, `Dividend`, …) are `record` classes. | A 50k-row response allocates one array instead of 50k objects. Structs cost nothing ergonomically where nobody null-checks a row; classes stay where nullability is meaningful. |
| D5 | Timestamps are stored as raw `long` epoch values; `DateTimeOffset` is a computed property. | Conversion happens only when read, so a large series costs nothing until the value is wanted. |
| D6 | Two-level API: `client.Stocks.ListAggregatesAsync(...)`. Groups are `readonly struct` over the shared transport. | Mirrors the platform's own taxonomy; navigation allocates nothing. |
| D7 | `net10.0` only. No multi-targeting. | Keeps `ref struct`, collection expressions, and current AOT behaviour available without `#if` ladders. |
| D8 | Packages: `MassiveDotNet` (core) · `.Rest` · `.WebSocket` · `.FlatFiles` · `.Extensions.DependencyInjection`. | REST consumers never pull streaming or S3 code; core stays dependency-free (rules 7–8). |
| D9 | Vendor datasets (Benzinga, ETF Global, Fed, TMX, Fable — 28 operations) ship in `.Rest` like any other endpoint. | They are ordinary REST operations; entitlement is the server's concern, not the SDK's. |
| D10 | `specs/openapi.json` is normalized (sorted keys, 2-space indent) before committing. | Upstream key ordering is unstable; without this every nightly refresh is a meaningless 20k-line diff. |
| D13 | No Massive key is stored as a CI secret, and no test that calls the live API executes in CI. Live integration tests are committed and run locally, excluded from the CI run by category while still compiling there. | A key in CI leaks through build logs, consumes account quota on every push, makes the build depend on a third party's uptime, and cannot work for pull requests from forks — where secrets are deliberately withheld. Committed fixtures give the same wire fidelity, are reviewable in a diff, make failures reproducible years later, and keep the suite fast and deterministic. Fixtures do drift from the live API, which is what the locally run live tier and the nightly spec sync (D10) exist to catch. Excluding that tier rather than skipping it inside the CI run matters: a skip reports into the same summary and reads as green, whereas a project CI never invokes makes no claim at all. |
| D12 | NodaTime replaces BCL date and time types throughout the public API, and was core's only permitted external dependency until D30 added a second. | Market data is unforgiving about temporal ambiguity: bars are Eastern Time, tick timestamps are epoch nanoseconds, corporate actions are calendar dates with no time or zone, and sessions cross DST boundaries. `DateTime` conflates all of these behind one type whose meaning depends on an easily-lost `Kind` flag, and `DateOnly` cannot express a zone at all. NodaTime makes the distinction between an instant, a local date, and a zoned time unrepresentable-if-wrong rather than merely documented. Verified Native AOT clean at 3.3.3, including TZDB zone resolution, so it costs nothing against rules 3 and 4. The rule is strict rather than public-surface-only because a BCL type in a private field or local is the seed of the next one in a signature; the only sanctioned contact is an inline conversion at a BCL call site, which names no type. |
| D11 | The endpoint catalog served by the Massive MCP server is a **build-time** input to the map only. It is never a runtime dependency, and never a test fixture source for wire formats. | Its `call_api` flattens JSON into DataFrames, so it cannot represent the wire envelope. Its docs *do* carry asset-class ownership and comparator groupings the OpenAPI description lacks. |
| D14 | Pagination cursors are followed **verbatim**, but only when `next_url` names the same origin as the configured `BaseAddress`. A mismatch throws rather than following. | `next_url` is absolute, carries no key, and is chosen by the response body — so following it unconditionally sends the caller's API key to whatever host a server names, which is rule 11's concern arriving by another route. Verbatim matters independently: the aggregates cursor rewrites a path segment (`2024-01-01` becomes `1704776400000`), so rebuilding a cursor from the original arguments silently restarts the traversal. An opt-out was rejected — it is an option nobody finds before filing a bug, and everybody finds after reading a workaround online. The cost is understood: if Massive ever shards pagination onto a second hostname this throws where a naive client would keep working, which is the correct failure. |
| D15 | Comparator variants (`.gt` `.gte` `.lt` `.lte` `.any_of` `.all_of`) collapse to **one filter-typed parameter per field**: `RangeFilter<T>`, `SetFilter<T>`, `Filter<T>`, or `ArrayFilter<T>`, chosen by the generator from the exact suffix set the spec declares. Equality is the implicit conversion from `T`. Rendering lives in `RequestUriBuilder`, not in generated code. | 1,182 flat parameters gave one endpoint a 114-argument method. The field is the unit the platform documents; typing it by capability makes an unsupported comparator a compile error rather than a silently dropped parameter. Grouping is read from the spec so it cannot drift, and an unrecognised suffix set fails generation instead of guessing. One rendering implementation is tested once rather than in 93 generated files. Element types are a closed set (`string`, `int`, `long`, `double`, `LocalDate`, `DateOrTimestamp`, `DateOrNanoseconds`); `Instant` is excluded because it carries no wire precision. |
| D16 | Nested object schemas bind to **named models in the map**, generated from the spec and verified structurally at every site that names them. An object with no binding fails generation. | 184 nested sites across 55 operations collapse to 60 shapes, and their public names (`Greeks`, `NewsPublisher`) are worth a human's row in the map: path-derived names would give the three stocks snapshot operations three identical `Day` types. A name may cover only one shape, so every reuse site is checked — property names must match exactly and the model may not require what the site makes optional — while scalar types are trusted from the model row, because the description's own formats disagree at sites that are plainly the same thing. Failing on an unbound object is what stops a required nested object from shipping as a `string` that throws at deserialization. |
| D17 | The `result` row has two kinds, `array` and `object`, and an omitted `property` means the body is the payload. A paginated object result returns `MassivePagedResult<T>` and enumerates the array its model row names as `items`; a paginated object with no `items` keeps a `Get` whose cursor, if one ever arrives, throws. Every singular `Get` returns `T`, and a 200 without its payload throws. | Fifty operations are not an array under `results`: 28 return one object there, 20 of which — the indicators — genuinely paginate over `results.values` with a per-page `underlying`, and 22 have no `results` at all. `MassivePage<T>` cannot hold an object with two halves, and discarding `underlying` would silently drop what `expand_underlying` asked for. Pagination stays spec-detected: the map only says where the items are, so it cannot drift. `Task<T?>` on every `Get` was rejected because the description's requiredness is unreliable and every unknown-ticker probe returned 404; a 200 without a payload is the same class of failure as a body that will not deserialize, and is reported the same way. |
| D18 | Stability is **read from the spec**, never declared in the map: `x-polygon-deprecation` marks a deprecated operation, and a `vX`-prefixed or `dev` route segment or `x-polygon-experimental` marks an experimental one (`dev` since D22, the prefix since D23). Deprecated entry points carry `[Obsolete]` with diagnostic `MASSIVE0002`, a warning, whose message names the .NET method that supersedes them; experimental ones carry `[Experimental("MASSIVE0001")]`, an error until a consumer suppresses it. Only the public entry points are marked. | The issue that asked for this had the map carry a `stability` column, but the description already says both things, and a second source is one that drifts. The extension alone is not enough — it appears on two of the fourteen `vX` routes — so the path is the primary signal. Dedicated diagnostic ids let a consumer with warnings-as-errors suppress this SDK's deprecations without hiding every other CS0618, and make the experimental opt-in a single `NoWarn` entry. A replacement is resolved from the docs-site slug the description carries rather than restated in the map, so generation refuses a deprecated operation whose replacement is unmapped instead of emitting a message that names nothing. Models, envelopes, and the JSON context stay unmarked so the SDK's own generated code compiles without suppressions. |
| D19 | A `type: array` query parameter that carries no comparators binds to `T[]?` and renders **comma-joined**, each element escaped, an empty array omitted like `null`. Its element type comes from the same closed set as a filter's, checked at generation. | The description declares neither `style` nor `explode` on these parameters, and the OpenAPI default for that omission is the repeated-key form, `tickers=A&tickers=B`. The service does not honour it: probed live, that form returned one ticker where the comma-joined form returned both, so following the standard would silently drop every value after the first, and the parameter's own prose says comma-separated. It is not a `SetFilter` because the field is the list, not a comparator over a scalar field, so there is no suffix to render. An empty array is omitted because an optional parameter is never sent as empty, and on the one family that has these, `tickers=` and an absent `tickers` mean the same thing anyway. The live proof lands with the snapshot operations that use it, since a fixture cannot tell the two wire forms apart. |
| D20 | Tick-level timestamp filters bind to `DateOrNanoseconds`, a second core value type with the unit in its name. It joins the closed element set beside `DateOrTimestamp`, and the map names whichever the endpoint documents. | The v3 trades and quotes `timestamp` takes "a date or a nanosecond timestamp". `DateOrTimestamp` renders an `Instant` as Unix milliseconds, so binding it there would compile and ask for a moment in 1970; adding nanosecond factories to it would keep one type but leave its implicit `Instant` conversion rendering the wrong unit on half the endpoints. Two types make the wrong unit unrepresentable. Binding the filter to `LocalDate` alone was rejected because it drops the nanosecond form the API documents, which is rule 2's silent omission arriving on the request side. |
| D21 | The description is the contract for what ships. An operation the live tier observes retired, unserved, or otherwise drifted stays mapped and keeps the stability the description gives it; the live test that saw it pins the observation, dated, so it flips the day the service changes. When the nightly sync drops the route, the map row, the generated methods, and `CoverageBaseline` go in one commit — the only sanctioned decrease — noted as breaking in the changelog. | Both retired v2 tick routes and the unserved stocks exchanges route answered 404 on 2026-09-02 while the description still declared them. Removing or re-marking on that evidence needs an exclusion list, which is the second stability source D18 exists to forbid, and a rule keyed on a live observation cannot be enforced, because CI never sees the live service (rule 13). Massive's own signal for removal is the description, which the sync watches nightly, and a pinned 404 costs one live test where a skip would read as green. The cost is a runtime 404 for a consumer who ignores an `[Obsolete]` warning that already names the replacement, or who calls a stable-marked route the service has not yet stood up; both are the description's error to correct, not the SDK's to guess at. |
| D22 | A `dev` route segment reads as experimental exactly as `vX` does: from the path, never from the map. `/stocks/dev/trades/{ticker}` therefore ships as `Stocks.ListDevTradesAsync`, marked `[Experimental]` and named after its route. | The segment is Massive's own marker that the route is unreleased: it is in the description and the MCP catalog, absent from the docs site, and answered a plain-text 404 on 2026-09-03. "May change or be removed without notice" is exactly the experimental message, and an opt-in error is the right default for a route that does not yet answer. Leaving it unmapped was rejected because it needs an exclusion list, which is a second stability source (D18), and is rule 2's silent omission; asking Massive was rejected because the answer would still need a description-side signal before the generator could act on it. The name follows the route rather than a word like "Preview", so a reader can find the row from the path, and the method goes with the segment when the route is released under a version. The cost if wrong is an opt-in method that 404s, the posture D21 already accepts, and its pinned live test flips the day the route is served. |
| D23 | A route segment that **starts with** `vX` reads as experimental, so `vX_0` marks `/stocks/filings/10-K/vX_0/sections` exactly as `vX` marks its sibling. Read from the path, never from the map. | The description carries both a `vX` and a `vX_0` revision of the 10-K sections route, and only the `vX` one is served: `vX_0` answered a plain-text 404 on 2026-09-03. An equality reading ships the `vX_0` operation unmarked and stable, which contradicts Massive's own convention, and marking it from the map is the second stability source D18 forbids. A prefix is the smallest reading that covers every revision Massive might number; `dev` stays an exact match because it is a word, not a version. The cost if wrong is an `[Experimental]` on a route Massive considers released, which the next spec sync corrects the day the segment changes. |
| D24 | A `oneOf` with exactly one branch reads as that branch, in `Spec.Shape` and `Spec.Collect`; a `oneOf` of scalars stays a scalar; a `oneOf` with more than one branch of which any is an object fails generation. | The description uses the one-branch form once, on the ticker events items, and the generator read it as an array of strings, which would have failed on every real response: the silent wrong binding D16 exists to prevent. A scalar union stays a scalar because the news parameters declare one and go through the same classifier. An object union has no honest model binding, so it is refused rather than guessed; none exists today. |
| D26 | When the description declares two revisions of one route, the served, documented revision takes the plain method name and the other carries its version segment: `ListIposAsync` for `/vX/reference/ipos` beside `ListIposV1Async`, `List10KSectionsAsync` for the `vX` sections route beside `List10KSectionsVx0Async`. The rename lands in the D21 removal commit when Massive retires a revision. | Naming is the map's job, so this is not a second stability source: both revisions ship and both are marked from the path (D18). Giving the plain name to the versioned route because the description promotes it was rejected: `ListIposAsync` would 404 today, and the cost at the transition, one breaking rename noted in the changelog, is the same either way. D25 is reserved for the SEC filings plan. |
| D25 | A route that serves a document where the description declares JSON ships **as declared**, and a hand-written download sits beside it: `GetFilingFileAsync` returns the declared `FilingFile` and throws on the HTML the service sends, while `DownloadFilingFileAsync` copies the bytes to a caller's stream through the same generated URI builder. `MassiveHttpTransport.DownloadAsync` inspects no content type. | The SEC filing file route declares a metadata object and serves `text/html` with either `Accept` header, observed 2026-09-03. A map-level `kind: document` would have the map overriding the description on a live observation, which is the second stability source D18 and D21 forbid, so the generated method stays as declared and its pinned live test flips the day either side moves. The download is hand-written because nothing in the description says it exists. Returning a `Stream` was rejected because it ties the response's lifetime to a value the caller may forget to dispose, and returning a `string` is wrong for the graphics and PDFs a filing carries. The content type is not inspected because the caller asked for the bytes and the files listing already names each file's type, name, and size. |
| D27 | `AddMassive` takes an API key or an `Action<MassiveClientOptions>`, and **no** `IConfiguration` overload. A consumer reads the values themselves: `options.ApiKey = configuration["Massive:ApiKey"]`. | `MassiveClientOptions.Timeout` is a NodaTime `Duration`, which the configuration binder cannot convert. Probed on 2026-09-03: a section declaring `"Timeout": "00:00:30"` bound clean, published Native AOT with zero warnings, raised nothing at runtime, and left the 100-second default in place. That is the silent wrong binding D16 exists to forbid, arriving on the configuration side — and worse than D16's case, because the type is right and only the value is missing, so nothing downstream can notice. Shipping the overload with a hand-written `Timeout` special case was rejected: it fixes the one property the SDK owns today and quietly breaks on the next non-BCL type added to the options. The indexer costs a consumer one line, uses no reflection, and fails visibly when the key is absent. |
| D28 | The transport and the client register as **singletons** over one `HttpClient` resolved from `IHttpClientFactory`, not through the typed-client pattern `AddHttpClient<MassiveRestClient>`. The primary handler carries `PooledConnectionLifetime`, and no handler lifetime is configured. | A typed client registers **transient**, and `MassiveRestClient` implements `IDisposable`, so the container tracks one undisposed instance per resolution in the root scope for the process lifetime — a leak that grows with traffic. It also contradicts the type's own documented contract, that it is long-lived and shared. Holding one `HttpClient` forgoes the factory's handler rotation, which is the acknowledged cost; rotation is not what keeps DNS fresh, `PooledConnectionLifetime` is, and core's non-DI transport already relies on exactly that, so both paths now age connections the same way. Neither wrapper owns what it is handed, so nothing here disposes the factory's client. |
| D29 | A traversal refuses a `next_url` **identical to the cursor it just followed**, throwing rather than requesting that page again. The comparison is against one cursor, not a set of every cursor seen, and no page cap is imposed. | A self-referential cursor re-requests one page forever, burning quota until #5's rate limiting surfaces it as a 429 — and yielding duplicates that look like real results the whole time. A `MaxPages` cap was rejected because the number is arbitrary in both directions: high enough to be safe for a genuine traversal is too high to bound a runaway usefully, and low enough to bound it truncates real results, which is the silent data loss the SDK refuses elsewhere. Comparing after resolution rather than before also catches the `":"` / `"?"` / `"#"` family, which is not blank, resolves same-origin, and settles on a fixed point like `/:` — so one check covers both shapes. Keeping a set of every cursor would catch multi-page cycles too, but its state grows with the page count, which is precisely the property `EnumerateAsync` promises not to have and `RetainsNoMemoryProportionalToThePagesTraversed` pins; a cycle through two or more distinct cursors therefore still hangs, and that is the accepted cost, taken because no such cycle has been observed while unbounded memory on a long traversal is a certainty. It throws rather than stopping quietly because a silent stop is indistinguishable from a complete traversal. |
| D30 | Core takes a second package, `System.Threading.RateLimiting`, and rule 7 names it. Throttling and retry ship as two `DelegatingHandler`s configured from `MassiveClientOptions`, both **off** unless the caller sets their option, composed **auth outermost, then retry, then the limiter**. | The free tier is 5 requests a minute, so a throttle is the difference between an SDK that works and one that 429s on the sixth call — but the SDK cannot know a caller's tier, so imposing one by default would throttle a paid key to a free key's rate. Writing the limiter by hand was rejected: a correct token bucket with fair queueing and cancellation is exactly the code a platform library should not own, and the package meets the bar D12 set for NodaTime — it published Native AOT with zero warnings, and it carries no transitive dependency on net10, so rules 3, 4, and 8 are untouched and only rule 7's count changes. Ordering is load-bearing and fails silently: `MassiveAuthenticationHandler` **mutates the request URI** under the query scheme (D2), so a retry handler placed outside it appends `apiKey=` once per attempt — probed, and the request still succeeds, so nothing surfaces while the key lands in the access log three times, which is rule 11 arriving by another route. The limiter sits innermost so every physical attempt spends a permit, since a retry is a request the server also counts. A `Retry-After` longer than `MaxBackoff` is **not** waited out: the 429 surfaces with its hint intact rather than parking the caller's task for an hour on a number a server chose. Retry is skipped for a request carrying content, because re-sending one is not guaranteed; every route the SDK has is a GET, so nothing is lost today and the guard is what keeps that true. |
| D32 | A **struct** model is read and written by a generated `JsonConverter<T>` that reads its properties straight off the `Utf8JsonReader`; class models keep `System.Text.Json`'s own machinery. Scalars go through the hand-written `JsonValueReader`, arrays through `PooledArrayConverter<T>`, and a property whose type is outside the closed set fails generation. | `System.Text.Json` reads an object by boxing a converter-shaped state machine and driving each `init` accessor through it, which costs about 456 bytes per row -- paid 50,000 times on one page of aggregates, and roughly 70% of issue #47. Reading the tokens directly costs nothing per row, which takes 50,000 rows from 38,737,296 bytes to 4,402,864: the array it returns, plus 2,864 bytes of request and envelope that do not grow with the row count. The struct/class line is not a second question: D4 made a type a struct precisely because it arrives in bulk, so the models worth a converter are exactly the ones already marked. Class models are left alone because they cost less per row to begin with (376 against 480 measured), arrive in tens rather than tens of thousands, and carry nested models, enums, and NodaTime types that would each need a reader before the emitter could write one. The closed set is refused rather than extended by guessing, for D16's reason: a binding that is wrong here fails at deserialization, where a refusal fails at generation. The accepted cost is 17 more rooted types in an AOT image, and a converter that must be kept honest by hand -- `StructModelJsonContractTests` is what does that, pinning ordinal case-sensitive matching, last-value-wins, presence-checked `required`, wholesale skipping of unknown properties, and strict number handling against the built-in path they were written over. `Write` is generated rather than left throwing, because a consumer serializing a model works today and taking that away would be a worse regression than the allocation. |
| D37 | A subscribe the server **refuses out loud** reports what it said, not what a shortfall infers. `OnStatus` records the message of any non-`success` status against whichever acknowledgement slot is armed, and `MassiveStreamSubscriptionException` carries it as `ServerMessage` — `null` when the server said nothing. The wait is **not** short-circuited, and no second exception type is introduced. | D33 made acknowledgement counting the mechanism because the server **says nothing** about a topic it does not recognise, so a shortfall is the only evidence there is. That holds for silence and not for a refusal: `{"ev":"status","status":"error","message":"not authorized"}` answered `NOI.*` on an unentitled key (2026-09-08), the SDK discarded it, and the caller was told the server ignores a topic code it does not recognise — sending them to check their spelling when the fix is their plan. Reachable today on `T` or `Q` for any Basic stocks key, so it is not the new topics' problem. The window still runs in full because that same frame arrived **ahead** of the acknowledgements for the pairs that were accepted: completing early would report still-in-flight pairs as unacknowledged, trading a wrong message for wrong data. A refusal names no pair, so it cannot be attributed by content the way an acknowledgement is; it goes to whoever is **sending**, which is the inverse of D33's crediting order and is why the two read as contradictory until you notice one has text to match and the other does not. Two slots, cleared on arming as well as teardown, for D33's own reason — a caller subscribing inside a replay's verification window must neither erase the replay's reason nor inherit it. A distinct exception type was rejected: the only thing a separate catch clause buys is knowing the failure is **permanent**, and `error` covers unrelated causes distinguished only by prose, exactly as `auth_failed` does under D35 — a category invented from one observation is the second source of truth D18 forbids, arriving on the exception surface. Scrubbing the prose for rule 11 was also rejected: D35 already echoes `auth_failed` verbatim at the one point the key genuinely was just sent, so scrubbing only here is inconsistent, and the exact check reaches for `ApiKey` to build an exception where D35 deliberately wipes it from a rented buffer. |
| D31 | Allocation is gated, time is not. `AllocationTests` asserts byte ceilings in the offline suite; `benchmarks/MassiveDotNet.Benchmarks` produces the comparative figures and **never** runs in CI. The Rest test project sets `TieredCompilation=false`, each ceiling carries roughly 20% headroom over a measured figure recorded beside it, and `benchmarks/` joins the rule 12 source scan. | The two need different instruments because only one of them is reproducible on a shared runner: measured across five processes the same code allocated the same byte count every time, while a timing assertion there is noise. Tiered compilation was the single source of variance -- 50,000-row deserialization reported either 38,737,296 or 36,473,232 bytes depending on which tier the measured call ran at -- and turning it off costs 0.35s on a 1.6s project. The accepted cost is that the gate's figure is the colder one, about 104 bytes per row above what a fully warmed client pays, so a regression visible only on the warmed path would not fail the build; that is the price of a gate that does not flake. Headroom absorbs a runtime patch bump and nothing larger: the comparator test was first written with a form's worth of slack, let a deliberate per-form string concatenation through, and was tightened until it failed. Every ceiling was set by regressing its path and watching the assertion go red, because a guard nobody has seen fail is indistinguishable from a clean tree -- and the traversal ceiling earns its place that way, since `RetainsNoMemoryProportionalToThePagesTraversed` **passed** under an accumulating traversal whose garbage is released before it is measured. The benchmarks are in the solution though never run, so public API drift breaks their build rather than rotting them, which is rule 13's bargain for the live tier. |
| D33 | Streaming topics are a typed enum, and **every** subscription is acknowledgement-counted. A caller's shortfall throws from `SubscribeAsync`. A **reconnect replay's** is reported out-of-band through `SubscriptionsLost`, carrying the same `MassiveStreamSubscriptionException` and naming only the pairs that went unanswered; the wait for those acknowledgements runs **off the read loop**, bounded by `HandshakeTimeout`. `Reconnected` still fires when the socket returns, unchanged, and the registry keeps an unacknowledged pair so the next reconnect replays it again. | The server acknowledges a valid topic with an unknown ticker and **silently drops an unknown topic** — no acknowledgement, no error (probed 2026-09-07). So the usual posture of letting the server reject a bad value (D9) does not apply: it does not reject, it ignores, and a caller would see a healthy connection producing nothing forever. The enum makes the observed mistake unrepresentable; counting guards the ones not yet observed, because a subscription that silently does not exist is indistinguishable from a quiet market (D29's argument). The replay was the acknowledged gap until #52, and the reason it stayed open is why the fix has the shape it does: the replay runs **on the read loop**, and the acknowledgements it waits for are delivered **by that same loop**, so awaiting them there deadlocks the loop against itself. Moving only the *wait* off the loop resolves that — the loop returns to reading immediately and is what completes the wait it is no longer blocked on — and the deadline is a real timer rather than a check performed as messages arrive, because the failure being caught is a topic that produces **no** messages, where an opportunistic check would never run. The replay tracks its acknowledgements in a second slot beside the caller's rather than sharing one: `SubscribeAsync` assigns over that slot, so a caller subscribing inside the verification window would erase what the replay is waiting on and report a loss against a server that answered — a false alarm on the one signal that has to be trusted. One acknowledgement credits exactly one waiter, replay first, since the replay is sent while `_subscribeGate` is held and the server answers in the order it was asked. `Reconnected` was left alone deliberately: firing it only after verification either cannot fire at all on a shortfall, so a consumer never learns the stream returned, or fires anyway and promises something it did not check — and either way `ReconnectCount` and `LastReconnected` would have to move with it or disagree with it. A second signal is strictly less surface for the same information. The accepted cost is that a consumer who handles neither `SubscriptionsLost` nor the DI package's log bridge still loses a topic quietly, which is D34's bargain, reached by the same road. |
| D34 | Each topic owns one bounded buffer that drops the **oldest** event and counts it exactly; the read loop never blocks, and the DI package bridges the count to `ILogger`. | Every topic shares one socket, so a writer that waits stalls the read loop, closes the receive window, and gets the connection dropped for being a slow consumer — losing the topics that were keeping up. Throwing on overflow was rejected because market data is bursty and the open auction alone would trip it. The accepted cost is that a consumer who never reads `DroppedCount` loses data quietly, which the logging bridge narrows without core learning that logging exists (rule 8). |
| D35 | Authentication is a message, not a header, and its failure is terminal: the exception carries the server's message verbatim and reconnect never retries it. | `auth_failed` carries two unrelated failures — a refused key and a plan without WebSocket access — distinguished only by prose, and on the test key five of six markets answer the latter. The SDK cannot categorise them without reading prose, so it reports what the server said. Retrying would hammer the service until the account is limited, and the server closes abruptly after `auth_failed` anyway. Rule 11 gets harder here than under D2: a key in a frame body is one `ToString()` away from a log file, so the frame is built into a rented buffer, sent, wiped, and never rendered into an exception. |
| D36 | Streaming event converters are **hand-written**, not generated, and every one walks its object through a single shared cursor, `StreamEventWalk`, which skips any property the converter does not consume and reads every value through `JsonValueReader`. | D1's premise is that the generator reads a machine-readable description; there is none for the streaming wire. Generating would mean curating a second source of truth by hand — the same field names, types, and units in JSON rather than C# — losing compile-time checking and the per-field prose that argues why a name disagrees with Massive's own documentation (D-W15), and buying rules 5 and 6's regeneration and determinism obligations for artefacts with no upstream that can drift. Twenty-four converters across six markets is real repetition, and the cursor is what answers it: with the walk extracted, a converter is a property list. The extraction is not optional polish. #20's whole-branch review named this exact defect shape — a walk that reads a value off the raw reader, or fails to `Skip()` an unrecognised property — and could not extract it because no instance survived on that branch; a missed `Skip()` does not throw, it leaves the reader mid-value so the next property is read from the wrong token, which is D32's silently-wrong binding arriving where nothing refuses it. The same review watched two other shapes fixed per-member seven times before anyone generalised them, which is why this one is settled with four converters in the tree rather than twenty-four. The cursor holds the reader as a parameter rather than a field because `CS9050` forbids a ref field to a ref struct and `CS8350` forbids a `ref struct` receiver from taking one, both confirmed against the compiler; a plain `struct` receiver is what compiles, and the cost is `ref reader` at every call site. |
| D38 | The fractional-share family -- `dv`, `dav`, `ds`, `decimal_size`, `decimal_volume`, 31 sites the description declares `type: string` -- binds to **`decimal`**, on both packages, named on the map row like any other type override. `JsonValueReader.ReadDecimal` **proves** each parse lossless by formatting the result back and comparing bytes, refusing anything that does not match; `JsonValueWriter.WriteDecimalString` returns it to the wire as a string. Prices stay `double`. | Every row of a trades page allocated a string for a number: `Trade.DecimalSize` is `required`, so every row paid for one, and a `decimal` lives in the row instead. Measured through the public API on 2026-09-09, a 50,000-row trades page went from 9,122,432 B to 7,922,432 B -- 1,200,000 B and 50,000 GC-tracked objects, net of the 400,000 B the array itself gains, since `Trade` grows from 112 to 120 bytes when an 8-byte reference becomes a 16-byte value. That is D32's argument, and the piece D32 left on the table, since its closed set had no `decimal` for the generator to bind. The wire's own distinction is followed rather than second-guessed -- these five fields are declared strings precisely because they cannot survive as JSON numbers, and prices are declared numbers -- so `double` is not on the table here and `decimal` is not on the table there. Round-tripping rather than digit-counting is the load-bearing part: `decimal.TryParse` **rounds silently and returns `true`** when a value's scaled integer overflows its 96-bit mantissa, which digit count does not predict -- `8827.8140001491929689677164477` rounds at 29 digits while `12345678901234567890123456789` does not, and a threshold set at 29 leaked 22,300 silent roundings across a 3,000,000-value corpus, where the round-trip check leaked none in either direction. It costs 19 ns against a parse that already costs 54, and it is what keeps this from being the silently-wrong binding D16 and D32 exist to refuse. The guard enforces canonical spelling as a side effect -- `.5`, `+4989.0`, `004989.0`, `4989.`, `1e5` are all refused -- which is stricter than "never rounds" and is accepted deliberately: Massive's wire is canonical today -- checked against the live service on 2026-09-09, across a fifty-trade page and the snapshot sites, which is the one claim here a fixture structurally cannot make and so is pinned by a live test -- a refusal is visible where a normalisation is not, and if a non-canonical form is ever observed the fix is a normalising pre-pass, not abandoning the guard. Every official client binds this family to a string, which was checked and is close to neutral: none of them was choosing between a string and a decimal, because Go, JS, and Python have no such type to reach for, and the Go client's stated reason -- "kept as a string so that the precision the server sends is preserved" -- is a description of `decimal`, not an argument against it. Two costs are taken knowingly. A value type carries no presence check, so `Trade.decimal_size` no longer throws when absent; that check was never backed by anything trustworthy, since the description's requiredness is unreliable (D17) and this model's own siblings are typed nullable in the map because the service omits fields it marks required -- the check existed only because a required reference type needs `required` to satisfy CS8618. And nine public properties change type, which is free before #19 tags anything and a changelog-noted break the moment it does. |
| D39 | A malformed **field** drops one event, counted on its own `MalformedCount` and reported through its own throttled `MalformedObserved` carrying the `JsonException`; a malformed **frame** stays terminal. `JsonValueReader`'s range failure echoes the offending token, capped at 32 bytes; its two sibling messages do not. | One `z` the reader refused ended a connection that multiplexes trades, quotes and both aggregate windows — four times in ten minutes in production — so one symbol's off-schema field took down the trade feed sharing that same socket. The catch sits in `TopicSink<T>.Write` because `Dispatch` hands it a struct **copy** of the frame reader while the real one is already parked on the failed object's end token: the loop resumes with no resync, and the sink is also the type that knows `T` and owns the count. The boundary is drawn there and nowhere wider — a malformed `ev` throws from `ReadEventCode`, which drives the real reader, stranding it mid-object with no topic to attribute the loss to, so that stays terminal. G3's reasoning is untouched and strengthened: the SDK now neither reconnects **nor** stops over a parse failure; only its conclusion that the failure is terminal changed. A second counter and a second signal were chosen against D33's "a second signal is strictly less surface for the same information", because it is **not** the same information — a slow consumer raises `TopicBufferCapacity` and an off-schema vendor cannot do anything, so one counter would hand a consumer advice that cannot work, which is #64's complaint reproduced deliberately; each throttle keeps its own window so a burst of one cannot mask the other. The exception travels with the raise because the two halves of #65 work against each other: the improved message reached consumers through `Faulted` precisely **because** the failure was terminal, so making it non-terminal without carrying the exception would swallow the evidence and leave the question of what `z` should be permanently undecidable. The echo reverses `JsonValueReader`'s standing "no method echoes the offending value" contract, and the confinement is the rule 11 argument rather than care taken per site: `OutOfRange` is reachable only after a caller has checked `TokenType == Number`, so its bytes are provably a JSON number and an API key is not one — where `NotExact` reads a String token, whose class of value is unbounded, and `Expected` names a token type and has nothing to quote. `StockAggregate.AverageTradeSize` stays `long`: Massive documents `z` as an `integer`, so retyping it would be a breaking public change made on a guess contradicting the vendor, and this work is what produces the evidence to revisit it. |
| D40 | Teardown sends a close frame and does not wait for the reply: `IMassiveWebSocket.CloseOutputAsync` replaces `CloseAsync`, called from `DisposeAsync` and from the reconnect handover through one swallow-everything helper bounded by a private 2-second `Duration`. No public member is added. | `ClientWebSocket.Dispose()` **aborts** -- it does not perform the closing handshake -- so the SDK never told the server a disconnect was deliberate. That matters more than hygiene on a plan allowing one connection per cluster, where a client that aborts and immediately reconnects may collide with a connection the server has not yet reaped. The handshake is not merely skipped but structurally **unreachable** on both teardown paths: `CloseAsync` waits for the server's close reply, and collecting it needs something pumping `ReceiveAsync` -- `DisposeAsync` has already cancelled `_shutdown` and joined `ReadLoopTask`, and the reconnect handover runs ON the read loop. So the literal fix issue #66 proposed would park every teardown until a timeout for a reply that cannot arrive. Closing earlier instead is worse: the loop would receive our own close frame, which `FrameReader` reports as `MassiveStreamException` and G3 treats as reconnectable, so a polite close would trigger a reconnect on the way down. `CloseOutputAsync` **replaces** `CloseAsync` rather than joining it, because an added member would leave the declared-implemented-uncalled shape #66 exists to remove, merely relocated; keeping the old name over send-only semantics was rejected as a name that misleads. The reconnect call site is not decorative: the adapter's `State is Open or CloseReceived` guard has two live arms -- a message past `MaxMessageBytes` faults the loop with the socket still `Open`, and a server-sent close leaves it `CloseReceived`, which the SDK now answers for the first time. A genuine abort leaves it `Aborted` and is skipped, which is the case the production logs actually show, so this makes no claim about those. The timeout is a private constant, not a `MassiveStreamOptions` property, because it is public surface under rules 10 and 14 for a number no consumer can tune; `HandshakeTimeout` is not reused because "handshake" here means the opening one and its 10s is sized for a different quantity. The token source is standalone rather than linked to `_shutdown`, which is load-bearing: `DisposeAsync` cancels `_shutdown` before reaching the socket, so linking would silently stop the frame ever being sent while every "did not throw" test still passed. Every failure is swallowed, matching `DisposeAsync`'s two existing catch blocks, and the description is always `null`, which puts rule 11 out of reach by construction. The benefit rests on one more assumption this row names because no offline test can verify it: `ClientWebSocketAdapter.DisposeAsync` aborts the socket immediately after `CloseOutputAsync` returns, which is safe only because `ClientWebSocket.Dispose()` closes the underlying socket with default linger, so bytes already handed to the kernel still drain. `MassiveStockStream` gains no public shutdown member: `await using` already gets the close, a second teardown member would be more surface for the same thing, and an additive member can be added later without a break. The full RFC 6455 handshake is deferred, not refused -- it needs a pump alive during teardown, which means reordering disposal and teaching the read loop to recognise its own deliberate close so G3 does not reconnect through it. |
| D41 | Both date converters check the raw token length **before** the unescaped fast path, not inside the copying one, so `Parse` is unreachable with more than `MaxRawLength` (64) bytes and every value its failure messages quote is bounded. Nothing is lifted out of `JsonValueReader`, and no message stops naming the value it refused. | `LocalDateJsonConverter` and `InstantJsonConverter` already refused a value past 64 bytes -- but only on the copying path, which runs for an escaped value or one split across buffer segments. The fast path, which is every response the service actually sends, called `Parse(reader.ValueSpan)` with **no length check at all**, so a pathological String token was rendered into the exception message whole and, through the DI package's log bridge, into a log line. That is the unbounded echo D39 capped for numbers, arriving by a path D39 did not look at. #67 proposed lifting `EchoNumber` into a shared helper and deciding once whether a String echo is capped or refused; reading the code retired that fork. One guard per converter fixes all four echo sites at once, and the bound it establishes is structural in exactly the way `OutOfRange`'s is -- `Parse` is `private static` with both call sites past the check, so a third caller cannot be added without confronting the invariant, which is #67's own complaint that the safety here is circumstantial, answered. Capping to 32 was rejected as strictly worse: it buys a smaller number at the cost of reintroducing the multi-byte-truncation caveat `EchoNumber`'s remarks carry, which cannot arise when a value is echoed whole or not at all, and it does not settle the rule 11 question either, since a 32-byte String can be an API key exactly as a 64-byte one can. Refusing to echo was rejected because `found '2024-13-45'` is the entire diagnostic value these messages have, and refusing buys nothing real: a key that ever reached a `format: date` field would already be sitting in the caller's deserialized object graph on the success path, so declining to print it defends nothing. 64 is not an arbitrary cap but the constant already meaning "longer than any escaped spelling of a valid value", so anything echoed stays inside a plausible-value envelope. The accepted cost is that a malformed date longer than 64 bytes now reports `found a longer value` rather than naming itself -- which is what the copying path has always done, so it is not a new class of message -- plus one length read on the fast path, which allocates nothing. |
| D42 | A `max_connections` status is recorded for the **whole connection**, not only for whatever request happens to be in flight. `StopPermanently` substitutes `MassiveStreamEvictedException` for the drop the status precedes, and the eviction is separately kept as `EvictionCount` and `LastEvictionMessage`, cumulative, beside `ReconnectCount` and `LastReconnected`. The pending cause is scoped to one socket; the counters are never cleared. The status **also** stays the refusal of a subscribe in flight. Not terminal -- the reconnect policy is unchanged -- and no new event. | Eviction is the only documented disconnect cause that announces itself, and it was the only one the SDK could not report. D37 kept a refusal only while `_pendingAcks` or `_replayAcks` was armed, which is right for a subscribe and leaves a status aimed at the connection no path at all: with nothing in flight the message was discarded and the consumer saw a bare abort carrying no close code, indistinguishable from a slow consumer or a network drop -- so an operator audits their own throughput while the real cause is a second process on the same key. Massive's knowledge base documents the message and says the OLDER connection is the one closed on `/stocks`, `/futures`, `/indices` and `/forex`; this repo saw it live on 2026-09-09, where it reached a test only because a subscribe happened to be in flight. Nothing is raised from `OnStatus`: it runs on the read loop and the paths around it hold `_ackLock`, which is D33's deadlock shape. It is not terminal because D35's argument does not transfer -- a refused key is refused on every retry, while an eviction is caused by another process and need not recur -- and the cost is named rather than avoided: two clients on a one-connection plan will keep displacing each other, and the remedy (another connection on the plan, or one fewer process) is not the SDK's to choose. It is the connection's cause **and** the subscribe's refusal because both are true and answer different questions; routing it to one would either regress the 2026-09-09 observation or leave the connection unexplained, and recording it consumes nothing the acknowledgement bookkeeping needs. The cumulative pair is the half a `Faulted`-only fix would have missed, and it is not optional: reconnect is **on by default**, `TryReconnectAsync` returns false only when it is `null`, and every other path either reconnects or exits through the cancellation filter -- neither of which raises `Faulted` -- so reporting only through the exception would do nothing on the default configuration, which is precisely the two-clients case that motivated the work. A second event was still rejected under D33: a property carries the same distinction D39 needed a second signal for, at no event cost, because `Reconnected` already fires at the exact moment the question is asked, so an `Evicted` event would be a new signal firing at the same instant as an existing one. The pending cause is socket-scoped because the status precedes the close it explains -- left armed for the connection's life it would charge an unrelated failure hours later to an eviction already survived -- while the counters are never cleared because "has this stream ever been evicted" is a different question from "was this drop one". `ReadLoopTask` rethrows the substituted exception rather than the raw drop, so it and `Faulted` cannot disagree about why the stream stopped, which is the shape G5 already gives an authentication failure surfacing during a reconnect. Rule 11 holds by the same structure as D35: the text is the server's own prose, and the key travels only in the SDK's auth frame, never in a reply. One thing stays unobserved and this row says so rather than implying otherwise -- whether the read loop actually reads the status before the abort on an established connection with nothing in flight. The vendor says it is sent; a slow consumer may never read a frame sent just before a drop. If it never arrives, the cost is a path that does not fire and counters that stay at zero, and nothing else about the stream changes. |
| D43 | The throttle's limiter is built with `AutoReplenishment = false`, and the handler owns the timer that calls `TryReplenish()`. `ReplenishmentPeriod` stays `Window / PermitsPerWindow` at **tick** precision; the handler's tick interval is `clamp(period / 2, 5 ms, 1 s)` and sets only how late a permit can be, never the rate. No public member is added. | The automatic path adds a flat `TokensPerPeriod` on every firing and, in the runtime's own words, trusts the timer to be close enough -- so the delivered rate was whatever `System.Threading.Timer` could express, and three unrelated-looking failures had one cause. A period is given to the timer in whole milliseconds, so a fractional one over-delivered: 2.5 ms became 2 ms, measured at 497 a second against a configured 400, and #70 measured +7% at 7,000 a minute and +15% at 45,000. A period under 1 ms truncates to 0, which `Timer` stores as fire-once, so the limiter refilled once at construction while the bucket was still full and never again -- measured as 1 request released in two seconds against a configured 1,500, with `QueueLimit`'s `int.MaxValue` default meaning everything else waited forever and nothing reported it. And a firing the runtime delayed lost its permit for good, which is what made exactly 1 ms under-deliver. The manual path instead adds the fill rate times the time that actually elapsed, with the rate computed from `ReplenishmentPeriod.Ticks`, so none of the three is reachable: a fractional period is honoured exactly, a sub-millisecond period works, and a late tick catches up. That was true and incomplete -- the manual path introduced a fourth failure of its own, which shipped in 0.4.0 and is the last paragraph of this row (#72). Measured across #70's own table after the change, every row from 600 to 120,000 a minute delivers 99-100% of what was configured. Keeping automatic replenishment and choosing whole-millisecond periods with a larger `TokensPerPeriod` was rejected: it is exact only by making the refill a block instead of a slice -- 7,000 a minute divides into whole milliseconds only as seven tokens every 60 ms, which is precisely the block refill this handler's period exists to avoid, since two adjacent blocks can land in one server window -- and any period small enough to stay a slice is fractional again, so it reintroduces the same rounding by another route. The tick interval is a latency bound rather than a rate, and the clamp is what makes the bound a fact instead of luck: the limiter ignores a replenish arriving before a full period has elapsed and dates the next from when it accepted rather than when it was due, so a tick scheduled one period after the last lands a hair short from time to time and is skipped, and the permit waits one interval. On the free tier's 12 s period, permits 6/7/8 arrived at 12.0/24.0/37.0 s against an ideal 12/24/36 -- one interval late, once -- where removing the cap gave 42.0 s; an interval equal to the period measured 36.0 s in the same run, which is drift falling favourably rather than structure, and is why this is stated as a bound. The 5 ms floor is what keeps the ticker off the fire-once cliff the fix exists to remove, costing 200 wakeups a second while idle against the thousand-plus a second the caller configured; the 1 s cap costs one wakeup a second on any allowance slower than two a second and buys a latency bound that no slower allowance would otherwise have. Both are private constants rather than `MassiveRateLimitOptions` properties for D40's reason. The gates are **one-sided**, which is what lets a wall-clock assertion sit in the offline tier against D31's "time is not gated": the stall test is all-or-nothing, and the over-delivery test asserts only an upper bound on delivered rate, which load and jitter can lower but never raise -- neither is the two-sided tolerance D31 keeps out, so a shared runner cannot flake them. The accepted cost is that they prove **red** only on a machine quick enough to reach the broken code's own ceiling, about 500 timer firings a second for the over-delivery row; on a much slower one the unfixed tree would under-deliver and the test would pass for the wrong reason, so the red proofs are recorded here and were run on the development machine, never in CI. The tick interval itself is argued and measured but deliberately **not** gated: a latency assertion is an upper bound on time, which is the one direction a loaded runner genuinely can fail. The 1-tick floor on the period survives, now reachable only above roughly 600 million permits a minute; refusing it in `Validate` was rejected as a public behaviour change for a configuration nobody holds, and at ten million requests a second the allowance is not the constraint. Disposal order is load-bearing only in the cheap direction: the ticker goes first, and a firing already under way was harmless while the callback was a bare `TryReplenish`, which returns without touching a disposed limiter -- checked rather than assumed, since an unhandled exception raised on a thread-pool timer callback ends the process. **The fourth failure, #72.** Driving replenishment by hand moved the clock into the handler's hands without moving all of it: the limiter returns from `TryReplenish` while the bucket is full **before** dating itself, and acquiring a lease never dates it either, so its clock freezes for exactly as long as a caller is idle. The first tick after a request finally drains the bucket then adds the fill rate times that whole idle, capped at `TokenLimit` -- the burst, and then the entire allowance again immediately behind it. Measured on the free tier, 65 s idle released **10 requests inside one second** against a configured five a minute, where 0.3.0's automatic path released 5: a flat `TokensPerPeriod` per firing has the right idle behaviour and the wrong rate, and the manual path has the right rate and the wrong idle behaviour. Every gate written for #70 spends the burst before it measures anything, which is exactly why this sat underneath a table reading 99-100% on every row -- the bucket was never left full and stale, so the idle path went entirely unexercised. The handler now keeps its own record of when the two clocks were last in step and, once a full period's credit has banked with the bucket still full, takes one permit and replenishes: that gives the limiter the room it needs to accept the elapsed time and date itself from it, discarding credit a full bucket could never have held anyway. Nudging on **every** tick, which is what the issue proposed, stops the second burst the same way but spends a permit whether or not the credit to replace it has accrued, so a slow allowance sits permanently one short -- measured 39 of 40 at the gate, and 4 of 5 on the free tier, a 20% haircut on the burst D30 calls the difference between an SDK that works on that tier and one that 429s on the sixth call. The staleness guard is what makes the nudge net-zero instead, because it fires only where the replenish is guaranteed to return the permit it took. Owning the bucket outright was never on the table: that reverses D30, and queueing, fairness and cancellation are the parts D30 declined to own. After the fix the same probe releases 5 after any idle, and permits 6/7/8 land at 12.00/24.00/36.00 s -- burst intact, cadence exact, and better than the 12.0/24.0/37.0 recorded above. Two costs are named rather than avoided. The nudge leans on the same undocumented behaviour the rest of this row already leans on -- that a replenish into a bucket with room adds the fill rate times the elapsed time and dates the limiter from now -- so it adds no new dependency on runtime internals; but if a future runtime ever dates the clock on a full bucket too, the nudge becomes unnecessary and starts costing a permit once a period rather than saving one, and `KeepsTheWholeBurstAvailableAfterSittingIdle` asserts exactly that quantity, so it is what would report it. And the disposal race called harmless above no longer is, because `Tick` now reads statistics and takes a permit: it catches `ObjectDisposedException` itself, and an `Interlocked` guard keeps two overlapping firings from spending two permits against credit that guarantees only one. |
| D44 | The retry handler also retries a **transport failure**: an `HttpRequestException` thrown in place of a response, whose `HttpRequestError` is on an **allow-list** of the categories that describe the connection (`Unknown`, `NameResolutionError`, `ConnectionError`, `SecureConnectionError`, `HttpProtocolError`, `ResponseEnded`). It uses the same `MaxAttempts` and backoff, and never retries once the handler's token is cancelled. A timeout and a failure while reading the body stay unretried. | The handler's remarks promised this from `5c0fd04`, but the loop retried on status alone, so a connection reset failed the call on its first attempt however high `MaxAttempts` was set (#73). `Unknown` is on the list because it is what the runtime actually reports for a reset mid-send: `HttpConnection.MapSendException` wraps a bare `IOException` under it (dotnet/runtime v10.0.0). A list of only the categories that look like connection failures would have missed the one case observed. The same category also carries the runtime's wrap of an `InvalidOperationException` mid-send, which a retry will not cure; that costs at most `MaxAttempts` sends too. It is an allow-list rather than a deny-list so that a category a later runtime adds keeps today's behaviour until someone decides otherwise. The six left out fail identically on every attempt, the transport-level equivalent of a non-429 4xx: they describe an answer (`InvalidResponse`, `ConfigurationLimitExceeded`), a negotiation (`VersionNegotiationError`, `ExtendedConnectNotSupported`), or credentials and proxies (`UserAuthenticationError`, `ProxyTunnelError`). `SecureConnectionError` is retried knowingly. A handshake reset is transient and a certificate refusal is not, the category cannot tell them apart, and guessing wrong costs at most `MaxAttempts` sends. The cancellation check is not decorative. `SocketsHttpHandler` already reports a failure under a cancelled token as a cancellation, but an inner handler need not, and with a zero backoff nothing else stops a second send for a caller who has given up. The same check leaves an `HttpClient.Timeout` unretried, since that timeout cancels this token. Neither a timeout nor a body-read failure could be retried here anyway, and the remarks now say so: `HttpClient.Timeout` spans the whole pipeline, and under `ResponseHeadersRead` the body is read after this handler has returned. |
| D45 | `MassiveClientOptions.ApiKeyProvider` (`Func<string>?`) supplies the key on **every request** and wins over `ApiKey`. The authentication handler calls it once per send, outside retry; a null or whitespace answer fails that request with an `InvalidOperationException` naming the option, and an exception it throws propagates unchanged. No `IOptionsMonitor`, and no handler rebuild. | The registered pipeline is built once and held for the process lifetime (D28), so a key read at construction cannot follow a rotation; a consumer that swaps keys at runtime would otherwise need a second client-lifetime model. A delegate keeps core free of `Microsoft.Extensions.*` (rules 7–8) and AOT-clean, and reading it outside retry keeps one key per logical request, so the query scheme still appends it once (D30, rule 11). |
| D46 | Fair market value is a topic on its market's facade. For stocks, use `MassiveStockStream.SubscribeFairMarketValuesAsync` with `Feed = MassiveFeeds.Business`. The converter reads `t` as Unix nanoseconds. An event with a missing or non-finite `fmv` is dropped and counted as malformed (D39). The client sends the topic to the configured host and leaves entitlement to the server. | Massive documents `FMV` per market, and the Business host acknowledged it on `/stocks` on 2026-11-19. The published sample carries a thirteen-digit `t`. The frame captured on 2026-12-16 establishes the nanosecond unit on the wire. Defaulting a missing `fmv` to zero would deliver a false price, and accepting numeric overflow would deliver infinity. A raw-frame API would make callers parse their own JSON without pooled tickers or malformed counts, and a second socket can evict the one carrying minute bars (D42). A client host table would go stale as entitlements change (D9). The accepted costs are one counted drop for a malformed event and a subscribe attempt before the caller gets the server's own words on refusal (D37). |
| D47 | `JsonValueReader` refuses non-finite doubles through the shared range failure for `ReadDouble` and `ReadNullableDouble` (D39). Underflow is accepted. The stock FMV converter drops its local finite check. The generated REST context registers `FiniteDoubleJsonConverter` so class models share the rule. | A price that overflows reads cleanly as infinity and then fails on the way back out because `Utf8JsonWriter` refuses non-finite numbers. A wrong price that reads cleanly is worse than a refusal, which the reader already promised. `1e-400` rounds to zero under IEEE 754, so accepting that finite result preserves legitimate tiny inputs. The cost is a deliberate departure from System.Text.Json's built-in deserialization, pinned by `StructModelJsonContractTests.RejectsAPriceThatOverflowsToInfinityReadBySystemTextJson`. The initial fix (#134) covered REST struct models and streaming converters. <br><br>**Class models, #137.** The generated REST context registers `FiniteDoubleJsonConverter` once, keeping D32's class object handling and applying `ReadDouble` to `double` and `double?` on every current and future REST class model. Source generation roots the converter for Native AOT and applies it without per-property annotations. A scalar converter receives the value token and target type, so its message identifies `FiniteDoubleJsonConverter.Read`. System.Text.Json supplies the JSON path when available. The shared range failure quotes only a bounded number token (D39, rule 11). Writes use the same number formatting as the built-in converter. The class and struct paths now agree on overflow, closing the split recorded under #134. |
| D48 | Cross-market snapshots live in the top-level `client.Snapshots` group. `ListUniversalSnapshotsAsync` and `EnumerateUniversalSnapshotsAsync` share the description's `/v3/snapshot` operation. | One request can mix stocks, options, crypto, forex, and indices. A single group reflects that scope, with the same allocation-free navigation as the other REST groups (D6). Callers looking under an asset group have to switch groups to reach the route. The remarks on `StocksGroup.ListSnapshotsAsync` point to `SnapshotsGroup.ListUniversalSnapshotsAsync`, and the REST package README shows `client.Snapshots` alongside the other groups. |
| D49 | `MassiveDotNet.FixtureCapture` checks first-page JSON shape locally. Its manifest gives every compiled REST fixture a target or exclusion. Live additions are advisory. A guarded refresh replaces one named constant. CI runs the offline tests. | The wire can change between OpenAPI updates (D10). Raw JSON exposes members the SDK readers discard, and a single-literal diff makes recapture reviewable. The accepted costs are local quota, coverage limited by plan and first-page sampling, and manual recapture for fixtures without refresh enabled. |

---

## Layout

```
BannedSymbols.txt           Rule 12's compile-time half, read by BannedApiAnalyzers from the root
                            Directory.Build.props. Every line carries text: a bare `#` parses as an
                            empty symbol and collides with the next one (RS0031).
CHANGELOG.md                Keep a Changelog format. A breaking change names what moved and why.
src/*/PublicAPI.Shipped.txt  The locked public surface (rule 14). Unshipped.txt holds what is
src/*/PublicAPI.Unshipped.txt  staged for the next release; cutting one moves the second into the
                            first. Generated once by the analyzer, then hand-reviewed like a diff.
src/*/README.md             Per-package readme, packed into that package's nuget.org page.
SECURITY.md                 Private vulnerability reporting, and what is in and out of scope.
CONTRIBUTING.md             Signpost for contributors; the conventions stay here in CLAUDE.md.
CODE_OF_CONDUCT.md          Contributor Covenant, naming the enforcement contact.
.env.example                The two variables the live tier reads: the key, and the plan it belongs
                            to. Never carries a real key.
specs/openapi.json          Vendored OpenAPI description. Refreshed by CI; never edited by hand.
specs/endpoints.map.json    Curated map: what the spec does NOT say (asset class, method names,
                            .NET parameter names and types, property names for anonymous schemas).
tools/MassiveDotNet.CodeGen Build-time generator. Never shipped, never a consumer dependency.
tools/MassiveDotNet.FixtureCapture
                            Local REST fixture shape check and guarded single-fixture refresh (D49).
tools/MassiveDotNet.FixtureCapture/fixtures.json
                            Request targets, plan requirements, refresh policy, and exclusions.
src/MassiveDotNet           Core: options, transport, auth, exceptions, enums, pooled URI building.
src/MassiveDotNet.Rest      REST client. Generated/ is machine-owned; everything else is hand-written.
                            Generated/Serialization holds the JSON context and one converter per
                            struct model (D32).
src/MassiveDotNet.WebSocket WebSocket streaming client: reconnect with backoff, per-topic
                            backpressure, and the hand-written event converters (D33-D36), which
                            all walk their objects through StreamEventWalk.
src/MassiveDotNet.Extensions.DependencyInjection
                            AddMassive: IHttpClientFactory wiring, options validation, and the
                            only project permitted to reference Microsoft.Extensions.* (rule 8).
tests/                      Unit tests, the endpoint-coverage contract tests, and the generator's diagnostic tests.
samples/MassiveDotNet.AotSmokeTest
                            Publishes Native AOT in CI to prove rules 3 and 4.
benchmarks/MassiveDotNet.Benchmarks
                            BenchmarkDotNet comparisons against the naive baselines. Run locally,
                            never in CI (D31); the committed figures live in docs/performance/.
```

---

## Working on this

### Adding endpoints

**Sequencing.** Work is **stocks only** until the owner says otherwise. That means stocks REST
endpoints, stocks streaming, and the shared core, codegen, and tooling they rely on. The Options
(#10), Crypto (#11), Forex (#12), Futures (#13), Indices (#14), and Vendor datasets (#16) REST
groups, and the other markets' streaming topics (#53-#57), are on hold. Do not start them, and do
not propose them as next work. The cross-market Snapshots group (#17) has landed.

1. Add a row to `specs/endpoints.map.json`. Supply only what the spec lacks: `group`, `method`,
   .NET parameter names and types, and property names for anonymous result schemas.
   A nested object, or the element of a nested array of objects, needs its own `models` row with a
   pointer through its parent and a `model` reference on the parent's property row (D16).
   The `result` row says whether the payload is one model or an array of it (`kind`) and where it
   sits (`property`, omitted when the body itself is the payload); a paginated object's model row
   names the array it enumerates as `items` (D17).
   Everything else — paths, parameter lists, requiredness, enum members, nullability, prose — is read
   from the spec so it cannot drift. So is stability: a deprecated operation's `[Obsolete]` message
   names the method that replaces it, so map the replacement before the operation it supersedes,
   or generation refuses (D18). A row that names a core enum, such as `SortOrder`, is checked
   against the members the spec declares for that parameter: a member the enum lacks fails
   generation, while a member the operation omits is accepted, since the server rejects it (#37).
2. Regenerate: `dotnet run --project tools/MassiveDotNet.CodeGen`
3. Raise `CoverageBaseline` in `EndpointCoverageTests` to the new count.
4. Add a deserialization test using the endpoint's **published sample response** as the fixture.
5. `dotnet test` and confirm the AOT smoke test still publishes clean.

### Cutting a release

All four packages share one `VersionPrefix`, in `src/Directory.Build.props`, and it is **the version
being prepared, not the one last released**.

1. Confirm `master` is green and the live tier passes locally.
2. Move each `PublicAPI.Unshipped.txt` into its `PublicAPI.Shipped.txt` — the surface being released
   is, from that point, shipped. Keep `#nullable enable` as the first line of both.
3. Update `CHANGELOG.md`: retitle the unreleased section to the version and the date, **and fix
   the reference-style link definitions at the foot** — add one for the new version, and point
   `[Unreleased]` at `compare/v<new version>...HEAD`. Nothing enforces this and the omission is
   invisible in review: an undefined reference renders as plain text rather than a broken link,
   which is how `## [0.3.0]` shipped with no definition and `[Unreleased]` kept comparing from
   v0.2.0 for a whole cycle.
4. Publish a GitHub Release tagged `v<VersionPrefix>`. That is the **only** trigger that produces a
   stable version; `publish.yml` refuses a stable publish from anything else, and asserts the tag
   matches what the tree packs.
5. **Then bump `VersionPrefix`** to the next version. This step is not optional and not cosmetic:
   NuGet orders every prerelease of a version below the release of that version, so leaving it at a
   released version publishes `-ci.N` builds that no consumer can ever resolve as latest —
   permanently invisible, and occupying permanent public version slots, because nuget.org has no
   delete.

Every push that passes CI on `master` publishes `<VersionPrefix>-ci.<run number>` automatically, so
the prerelease stream needs no action.

Authentication is OIDC Trusted Publishing, not an API key. The repository holds **no** long-lived
credential of any kind — `PublishWorkflowTests` fails if a `secrets.*` reference reappears in
`publish.yml`.

### Constraints the generator must respect

- `RequestUriBuilder` is a `ref struct`, so it **cannot** appear in an `async` method — not even
  without crossing an `await`. Each endpoint therefore emits three methods: a public entry point,
  a synchronous `Build{Method}Uri`, and an async `Send{Method}Async`.
- `.g.cs` files suppress the project's nullable context, so the generated header re-enables it
  explicitly with `#nullable enable`.
- A **path parameter is required whether or not the description flags it**. OpenAPI mandates the
  flag; the SEC v1 description omits it on `filing_id` and `file_id`, and reading it literally
  would default those to `null` and append an empty segment. `Spec.Parameters` therefore reads
  requiredness as `in == "path" || required` (D-R3).
- Prose from the OpenAPI description contains HTML intended for the docs site. Run it through
  `Prose.Clean` before emitting it into XML comments; escape it unless it is map-authored markup.

### Before opening a PR

```bash
dotnet build MassiveDotNet.slnx                                    # must be warning-free
dotnet test MassiveDotNet.slnx
dotnet run --project tools/MassiveDotNet.CodeGen && git diff --exit-code src/  # must be clean
dotnet publish samples/MassiveDotNet.AotSmokeTest -r <rid> -c Release          # zero IL warnings
```

---

## Temporal types

Market data is unforgiving about temporal ambiguity. An aggregate window is Eastern Time, a tick
timestamp is epoch nanoseconds, a dividend's ex-date is a calendar date carrying no time or zone at
all, and a trading session crosses DST boundaries twice a year. `DateTime` collapses all of these
into one type whose meaning depends on a `Kind` flag that is trivially lost across a serialization
boundary. NodaTime keeps them distinct types, so the wrong one does not compile.

### Vocabulary

| Domain concept | Type | Example in this SDK |
|----------------|------|---------------------|
| A moment on the global timeline | `Instant` | `Agg.Timestamp`, `LastTrade.SipTimestamp`, `NewsArticle.PublishedUtc` |
| A calendar date with no time or zone | `LocalDate` | Ex-dividend date, split execution date, IPO date |
| A wall-clock time in a named zone | `ZonedDateTime` | Session open and close in `America/New_York` |
| A wall-clock time with no date or zone attached | `LocalTime` | `StockImbalance.AuctionTime` |
| A date and time with no zone attached | `LocalDateTime` | Rare; prefer `Instant` or `ZonedDateTime` |
| An elapsed amount of time | `Duration` | `MassiveClientOptions.Timeout`, `RetryAfter` |
| The current moment | `IClock` / `SystemClock.Instance` | Never `DateTime.UtcNow` — an injected clock is also testable |

On wire DTOs, store the raw epoch value as a `long` and expose the NodaTime type as a computed
property (decision D5), so the conversion is paid only when the value is actually read:

```csharp
[JsonPropertyName("t")]
public long TimestampMilliseconds { get; init; }

[JsonIgnore]
public Instant Timestamp => Instant.FromUnixTimeMilliseconds(TimestampMilliseconds);
```

### The BCL boundary

Rule 12 cannot mean "no `TimeSpan` value ever exists at runtime". Several BCL APIs have `TimeSpan`
in their signatures, and no SDK can change that. What the rule *does* mean is that the type is
**never named in our source** — no declarations, no typed locals, no static calls like
`TimeSpan.FromMinutes`. Every crossing is an inline conversion through NodaTime's own methods.

The distinction is not cosmetic. A `TimeSpan` in a private field or a local is how the next one
ends up in a public signature; forbidding the name removes the gradient.

**Producing** a value for a BCL API — convert at the call site:

```csharp
// correct: the type is never named
handler.PooledConnectionLifetime = Duration.FromMinutes(2).ToTimeSpan();
httpClient.Timeout = options.Timeout.ToTimeSpan();

// wrong: names the type, and drops the domain type on the floor
handler.PooledConnectionLifetime = TimeSpan.FromMinutes(2);
```

**Consuming** a value from a BCL API — pattern match, so the temporary is implicitly typed:

```csharp
// correct: `delta` is inferred, never written down
Duration? retryAfter = response.Headers.RetryAfter?.Delta is { } delta
    ? Duration.FromTimeSpan(delta)
    : null;

// wrong: a typed local, invisible to reflection but caught by the source scan
TimeSpan? delta = response.Headers.RetryAfter?.Delta;
```

### Known boundary points

Every place the SDK touches a BCL temporal signature. Extend this table when a new one appears.

| API | Direction | Pattern | Where |
|-----|-----------|---------|-------|
| `HttpClient.Timeout` | produce | `options.Timeout.ToTimeSpan()` | `MassiveHttpTransport` ctor |
| `SocketsHttpHandler.PooledConnectionLifetime` | produce | `Duration.FromMinutes(2).ToTimeSpan()` | `MassiveHttpTransport` ctor |
| `RetryConditionHeaderValue.Delta` | consume | pattern match, then `Duration.FromTimeSpan` | `MassiveHttpTransport.CreateExceptionAsync` |
| `RetryConditionHeaderValue(TimeSpan)` | produce | `retryAfter.ToTimeSpan()` | `StubHandler` (tests) |
| `HttpClient.Timeout` | produce | `options.Timeout.ToTimeSpan()` | `AddMassive`'s `ConfigureHttpClient` |
| `SocketsHttpHandler.PooledConnectionLifetime` | produce | `Duration.FromMinutes(2).ToTimeSpan()` | `AddMassive`'s primary handler |
| `Task.Delay` | produce | `Task.Delay(backoff.ToTimeSpan(), cancellationToken)` | `MassiveRetryHandler.WaitAsync` |
| `TokenBucketRateLimiterOptions.ReplenishmentPeriod` | produce | `period.ToTimeSpan()` | `MassiveRateLimitHandler` ctor |
| `RateLimitLease` `RetryAfter` metadata | consume | pattern match, then `Duration.FromTimeSpan` | `MassiveRateLimitHandler.SendAsync` |
| `new Timer(…, TimeSpan, TimeSpan)` | produce | `interval.ToTimeSpan()`, twice | `MassiveRateLimitHandler` ctor |
| `Stopwatch.GetElapsedTime` | consume | pattern match, then `Duration.FromTimeSpan` | `MassiveRetryHandlerTests` |
| `ClientWebSocketOptions.KeepAliveInterval` | produce | `keepAlive.ToTimeSpan()` | `ClientWebSocketAdapter` ctor |
| `CancellationTokenSource.CancelAfter` | produce | `cts.CancelAfter(timeout.ToTimeSpan())` | `MassiveStreamConnection.ConnectAsync` |
| `CancellationTokenSource.CancelAfter` | produce | `cts.CancelAfter(timeout.ToTimeSpan())` | `MassiveStreamConnection.SubscribeAsync` |
| `CancellationTokenSource.CancelAfter` | produce | `cts.CancelAfter(timeout.ToTimeSpan())` | `MassiveStreamConnection.VerifyReplayAsync` |
| `CancellationTokenSource.CancelAfter` | produce | `timeout.CancelAfter(CloseTimeout.ToTimeSpan())` | `MassiveStreamConnection.CloseQuietlyAsync` |
| `Task.Delay` | produce | `Task.Delay(delay.ToTimeSpan(), cancellationToken)` | `MassiveStreamConnection.TryReconnectAsync` |
| `Task.WaitAsync(TimeSpan)` | produce | `task.WaitAsync(Duration.FromSeconds(5).ToTimeSpan(), ct)` | WebSocket tests |
| `CancellationTokenSource.CancelAfter` | produce | `cts.CancelAfter(Duration.FromSeconds(5).ToTimeSpan())` | WebSocket tests |
| `Task.Delay` | produce | `Task.Delay(Duration.FromMilliseconds(20).ToTimeSpan(), ct)` | `DispatchTests`, `ReconnectTests`, `ReplayVerificationTests` |
| `CancellationTokenSource.CancelAfter` | produce | `window.CancelAfter(Duration.FromSeconds(30).ToTimeSpan())` | `StreamTopicsLiveTests` |
| `CancellationTokenSource.CancelAfter` | produce | `expiry.CancelAfter(window.ToTimeSpan())` | `RateLimitHandlerTests` |
| `Task.Delay` | produce | `Task.Delay(idle.ToTimeSpan(), Ct)` | `RateLimitHandlerTests` |

Anticipated, for work not yet written:

| API | Arrives with | Pattern |
|-----|--------------|---------|
| SigV4 `x-amz-date` signing timestamp | flat files (#22) | `clock.GetCurrentInstant()` formatted with an `InstantPattern`; never `DateTime.UtcNow` |

### How this is enforced

Three layers, because no one of them is sufficient. The first is a compile-time analyzer; the other
two are `TemporalTypeTests`.

1. **`BannedSymbols.txt`**, read by `Microsoft.CodeAnalysis.BannedApiAnalyzers` and wired in the root
   `Directory.Build.props` so no project can be created without it. It reports a banned type as
   RS0030, which rule 9 turns into a build error, so the mistake arrives in the editor rather than
   in a test run. What it covers was measured, not assumed: RS0030 fires on a **use** —
   `TimeSpan.FromMinutes(2)`, or a `typeof` — and stays **silent on a declaration**, since both
   `private static readonly TimeSpan x` and `private TimeSpan X => default` compile clean under it.
   That is the inverse of what layer 3 is best at, which is why this is an addition and never a
   reason to weaken the test. `TemporalTypeTests` takes a five-line `#pragma warning disable RS0030`
   over its own list of forbidden types, the same exemption it already holds from the source scan
   and for the same reason.
2. **Reflection** over the exported surface of all four shipped assemblies — properties, fields,
   methods, operators, and constructors. Operators are deliberately included: an implicit
   conversion from a BCL type would reintroduce it into the public API.
3. **A source scan** over `benchmarks`, `samples`, `src`, `tests`, and `tools`. Reflection cannot
   see local variables or static calls, so this catches what layer 2 structurally cannot.
   `EveryDirectoryHoldingSourceIsScanned` compares that list against the directories that actually
   hold C#, in both directions, so a new tree cannot be covered only by whoever remembers it. It strips comments,
   string literals (raw and verbatim included), and character literals before matching, preserving
   newlines so reported line numbers stay accurate.

Naming a forbidden type in a **comment is fine** — the scan strips them — which is why the boundary
sites in `MassiveHttpTransport` can explain themselves in prose.

`TemporalTypeTests.cs` is the only file exempt from the scan, since expressing the rule requires
naming the types. Two further tests guard the scanner itself: one asserts it flags an offending
declaration, the other that it ignores the same identifiers inside comments and literals, so it
cannot pass merely because its stripping ate the input.

---

## Testing

The suite has two tiers. **CI runs only the offline tier**, which is rule 13 and is not negotiable
for convenience.

| Tier | Project | Runs in CI | Needs a key |
|------|---------|------------|-------------|
| Offline | `MassiveDotNet.Rest.Tests` | yes | no |
| Offline | `MassiveDotNet.CodeGen.Tests` | yes | no |
| Offline | `MassiveDotNet.Extensions.DependencyInjection.Tests` | yes | no |
| Offline | `MassiveDotNet.WebSocket.Tests` | yes | no |
| Offline | `MassiveDotNet.FixtureCapture.Tests` | yes | no |
| Live | `MassiveDotNet.IntegrationTests` | **no** — compiled only | yes |

`benchmarks/MassiveDotNet.Benchmarks` is not a tier: it asserts nothing and `dotnet test` never
invokes it. It is in the solution so it compiles, and so public API drift breaks its build rather
than rotting it — the same bargain rule 13 makes for the live tier. The gate that *does* run is
`AllocationTests`, in the offline tier above (D31).

```bash
dotnet test MassiveDotNet.slnx --filter "Category!=Integration"   # what CI runs
dotnet test MassiveDotNet.slnx --filter "Category=Integration"    # live, local only
```

The live project stays in the solution deliberately. It is never executed by CI, but it is still
**compiled** there, so a change to the public API breaks the build rather than rotting unnoticed
until someone next runs it.

Excluded, not skipped. A test that skips inside the CI run still reports into the same summary and
reads as green; a project CI never invokes makes no claim at all. Locally the same tests *do* skip
when no key is present, with a reason naming the variable to set — that is honest feedback to a
person reading the output, not a false signal in an automated gate. CI additionally holds no key,
so a live test could not pass there even if the filter were removed.

**Which plan the key is on.** `MASSIVE_PLAN` says whether the key belongs to a `personal`
(individual) plan or a `business` one, and means `personal` when unset. The two entitle different
data — a Stocks Business key is refused real-time SIP topics and the financial statements, and only
a business plan carries fair market value — so a test that needs one plan's data names it, through
`LiveApiTest.RequiredPlan` for a whole class or `LiveCredentials.Require` for one test, and skips
under the other with a reason naming the variable. A test that names no plan runs under both, and
that is the default to keep: name a plan only for an entitlement a live run was actually refused,
and date the refusal beside it. A value naming neither plan fails every live test rather than
quietly running the wrong set, and is not echoed, in case a key was pasted there by mistake.

### Where fixtures come from

In order of preference:

1. **Massive's published sample responses.** Every endpoint's documentation carries one. These are
   the canonical shape and should be the default fixture for a new endpoint.
2. **Captured live responses.** When a sample is absent, incomplete, or suspected of being out of
   date, a developer with their own key captures the real response locally, reviews it, and commits
   it as a fixture. The key stays in a gitignored `.env` and never leaves the machine.
3. **Hand-written JSON.** Only for cases the service cannot easily be made to produce — a malformed
   body, a truncated stream, an error envelope for a status code you cannot trigger on demand.

A captured fixture is reviewed before committing: confirm it carries no account identifiers, and
that no URL in it embeds a key. Bearer authentication keeps keys out of request URLs (D2), which is
one reason it is the default.

### Checking REST fixture drift

Committed fixtures give reproducible failures, reviewable diffs, a fast suite, and tests that work
on a fork's pull request where secrets are deliberately unavailable.

The nightly spec sync (D10) diffs the OpenAPI description and opens a pull request. The local
fixture check (D49) compares the raw JSON shape of the first live page with the committed fixture
for each eligible request. It compares field presence, observed JSON kinds, and explicit nulls.
Live-only fields are advisory. A consistently present fixture field missing live is drift, subject
to the root `next_url` and documented `sampleKeys` presence allowances. Different non-null kind
sets are drift when both sides observe a non-null kind. A newly observed null is also drift.

Run these from the checkout root. `NAME` is the case-sensitive fixture constant name.

```bash
dotnet run --project tools/MassiveDotNet.FixtureCapture -- check
dotnet run --project tools/MassiveDotNet.FixtureCapture -- check --fixture NAME
dotnet run --project tools/MassiveDotNet.FixtureCapture -- refresh --fixture NAME
```

Keep editors and other writers idle during `refresh`. A save to `Fixtures.cs` between the final
snapshot check and the overwrite can be lost.

`MASSIVE_API_KEY` and `MASSIVE_PLAN` each take a nonblank environment value first, then the
corresponding assignment in the checkout root's gitignored `.env`. The plan defaults to `personal`
and accepts `personal` and `business` case-insensitively. An all-row check reports exclusions and
rows for the other plan as `SKIP`. Rows marked `any` are eligible under either plan.

`check` exits 0 after at least one comparison with zero drift and zero errors, 1 when there is
drift and zero errors, and 2 for errors or zero comparisons, including an ineligible named fixture.

The manifest has 76 rows, with 57 targets and 19 exclusions. Keep one row per fixture in ordinal
name order. `FixtureManifestTests.ManifestCoversEveryRestFixture` checks the manifest and source
reader against the public string constants on the compiled `Fixtures` type. A target supplies a
root-relative request, a `plan` (`any`, `personal`, or `business`), and `refresh`. An exclusion
supplies `name` and `reason`. A target with `refresh: false` requires `refreshReason`. Both reason
fields reject control characters in the parsed text. They also reject `apiKey=` through up to 8
layers of percent decoding and refuse text that needs another layer. Use `sampleKeys` only for
evidenced presence variability at an exact path. When `sampleArray` identifies the row-bearing
array, an empty live sample there is an error.

`CaptureClient` owns its `HttpClient` and sends a Bearer-authenticated GET to
`https://api.massive.com`. It reads headers first and streams the successful body with an 8 MiB
cap. Its fetch timeout covers headers and body and defaults to 90,000 ms, also its maximum. That
deadline is below `HttpClient`'s 100 s default, so only the capture timeout can fire. `CaptureGuard`
checks for credentials and account identifiers, limits percent decoding to 8 layers, and fails
closed if another layer would be needed. Output redacts the active key as `***` once resolved.

Only `ReferenceSecFiling` and `ReferenceSecFilingFiles` allow refresh. A refresh normalizes the
response and atomically replaces the selected literal after checking the source snapshot. It exits
0 with `REFRESHED NAME` or `UNCHANGED NAME` and 2 on refusal or failure. If the write committed
and lock removal failed, stdout still prints `REFRESHED NAME`, stderr names
`.Fixtures.cs.fixture-capture.lock`, and the command exits 2.

Review the diff for the single-literal change and check the capture for embedded credentials and
account identifiers. Rebuild and run the matching offline SEC tests after either refresh.

```bash
git diff -- tests/MassiveDotNet.Rest.Tests/Fixtures.cs
dotnet test tests/MassiveDotNet.Rest.Tests --filter "FullyQualifiedName~ReferenceSecFilingsTests"
```

### What the live tier is for

Only what fixtures structurally cannot verify:

- **Authentication actually works** against the real service, rather than against a stub that was
  told to accept it.
- **The wire format still matches.** A fixture asserts the SDK agrees with a recording of the past;
  a live call asserts it agrees with the service today.
- **Error envelopes are real.** The OpenAPI description declares every error response with an empty
  schema, so `MassiveErrorPayload` is an informed guess. `ErrorHandlingLiveTests` is what confirms
  the guess, and is the highest-value test in the suite.
- **Assumptions about behaviour the spec does not state**, such as whether an unknown ticker yields
  an empty result or an error status.

Do not port assertions here that a fixture already covers. Every live test costs quota, wall time,
and a dependency on Massive being up.

Run the live tier after finishing an endpoint group, and before tagging a release. If it reveals
that a response shape has moved, follow [Checking REST fixture drift](#checking-rest-fixture-drift)
(D49) to check and recapture the endpoint's fixture. If it reveals a route the service no longer
serves, or has not yet stood up, pin the status it answers with and the date you saw it, and leave
the operation mapped as the description declares it (D21). The pin flips the day the service
changes, where a skip would read as green.

---

## Conventions

- **Naming**: groups are `{Asset}Group`; methods are verb-first and `Async`-suffixed
  (`ListAggregatesAsync`, `GetLastTradeAsync`). `CancellationToken` is always the last parameter,
  always defaulted.
  A model or method named after an SEC form spells a leading form number, because C# forbids a
  leading digit — `TenKSection`, `EightKDisclosure`, `ThirteenFHolding` — and keeps a trailing
  one: `Form3Filing`, `Form4Filing`, `List10KSectionsAsync`, `List13FHoldingsAsync`.
- **Pagination**: the 100 operations whose success schema declares `next_url` get two methods —
  `ListXxxAsync` returning `MassivePage<T>` (one page, reporting whether more exist) and
  `EnumerateXxxAsync` returning `IAsyncEnumerable<T>` (every page, one in flight at a time).
  When the page is one object rather than an array, `List` returns `MassivePagedResult<T>` and
  `Enumerate` yields the elements of the array the model row names as `items` (D17). A paginated
  object whose model names no `items` has nothing to enumerate, so it keeps a single `Get`
  returning `T` that throws if the server ever sends a cursor it cannot follow. The 47 that do
  not paginate return `T[]`, or `T` for a singular result. Pagination is detected from the spec,
  never declared in the map. `Enumerate`/`List` follows the BCL's `Directory.EnumerateFiles` /
  `Directory.GetFiles` distinction; avoid "Stream", which in this SDK means WebSockets.
- **Filters**: a field that carries comparator variants becomes one optional parameter typed
  `RangeFilter<T>`, `SetFilter<T>`, `Filter<T>`, or `ArrayFilter<T>` by its suffix set; a plain
  `T` converts implicitly to equality. The map names the **element** type on the base field's row
  (`"ex_dividend_date": { "type": "LocalDate" }`), never the filter type, and never a row keyed by
  a variant. Grouping is detected from the spec, never declared in the map (D15). Element types
  are a closed set: `string`, `int`, `long`, `double`, `LocalDate`, `DateOrTimestamp`, and
  `DateOrNanoseconds`; the last two differ only in the unit an `Instant` renders as, and the map
  names whichever the endpoint documents (D20). Calendar dates (`format: date`) are `LocalDate` on
  parameters and models alike, read by `LocalDateJsonConverter`, and date-times are `Instant`,
  read by `InstantJsonConverter`. A field whose own schema is `type: array` and carries no
  comparators is not a filter: it binds to `T[]?` and renders comma-joined as the plain field,
  with an empty array omitted (D19). A map override names the C# type, `string[]`, the same way it
  does for any plain parameter.
- **Enums**: an enum parameter binds a core enum when its member set crosses groups or sits in a
  path: `MarketType` for `asset_class` and `market`, `SortOrder` for `order`, `ContractType` for
  `contract_type`, and `AggregateTimespan`, `SeriesType`, and `SnapshotDirection` where they
  already apply. Every other enum parameter, including per-endpoint `sort` fields and sets one
  operation owns such as the ticker `type`, stays `string`; the server rejects a bad value with a
  400, the same posture as an entitlement (D9). A row naming a core enum is checked one way
  against the members the spec declares (#37).
- **Models**: a nested object, or the element of a nested array of objects, is its own `models`
  row with a pointer through its parent (`results/items/publisher`,
  `results/items/insights/items`), and the parent's property row names it with `model`; the
  generator composes `T`, `T?`, `T[]`, or `T[]?` from the spec, so the map never restates
  requiredness or array-ness. A free-form object with no declared properties takes an explicit
  `type` of `Dictionary<string, T>`. `format: date-time` properties are `Instant`, read by
  `InstantJsonConverter`. A model may also be an endpoint's whole payload: `kind: object` with a
  `property` binds one object on the envelope, and an omitted `property` binds the body itself,
  whose model row omits `pointer` (or points at `items` for a body array). A paginated object's
  model row names its `items` once, and the generator refuses one that is absent, not an array of
  objects, or unbound (D17). Names are domain nouns, prefixed by family only where it
  disambiguates; reuse a model across operations only where the generator's structural check
  passes (D16).
- **Stability**: a deprecated operation's entry points carry
  `[Obsolete("…", DiagnosticId = "MASSIVE0002")]`, a warning whose message names the replacement;
  a `vX`-prefixed or `dev` operation's carry `[Experimental("MASSIVE0001")]`, an error until a consumer opts in
  with `<NoWarn>$(NoWarn);MASSIVE0001</NoWarn>` or a `#pragma`. Both are read from the spec, never
  declared in the map (D18). A test or sample project that exercises such an endpoint suppresses
  the id in its own `.csproj`, as the REST and integration test projects do for the deprecated
  tick endpoints; nothing is ever suppressed inside generated code.
- **Nullability**: enabled everywhere. Optional query parameters are nullable and omitted from the
  request when `null` — never sent as empty.
- **Temporal**: see [Temporal types](#temporal-types). Rule 12 is strict and machine-checked.
- **Allocation**: build request URIs through `RequestUriBuilder`, never `UriBuilder` or a
  `Dictionary`. Deserialize from the response stream; never buffer a body into a string first.
  Every array property carries `PooledArrayConverter<T>`, and every struct model carries a
  generated `JsonConverter<T>` reading it from the tokens (D32); a struct model property outside
  that converter's closed type set -- `string`, `bool`, `int`, `long`, `double`, `decimal`, their
  nullable forms, and arrays of those -- fails generation rather than binding to something that
  throws at deserialization. Extending the set means adding a reader to `JsonValueReader` first.
  `decimal` is the one member whose wire token is not its own: it reads a JSON string and writes
  one back through `JsonValueWriter`, and the map names it on the row of a field the description
  declares `type: string` but documents as a number (D38).
- **Comments**: explain *why*, not *what*. The generator's output is read by humans in review, so
  emitted comments are held to the same standard as hand-written ones.
- **Style**: `.editorconfig` does two separate jobs and the distinction matters. It records the
  house style — file-scoped namespaces, expression bodies where a member fits on one line — as
  *preferences*, which change no gate and exist so an editor stops disagreeing with the tree. It
  separately raises four rules to warnings, and those are the gate: IDE0005, IDE0035, IDE0051,
  IDE0052. Add to that floor only a rule that catches a defect rather than expresses taste, and
  only when it is already at zero violations, so turning it on is a promise about future code and
  not a cleanup someone has to review. Everything else stays a suggestion deliberately.
- **Tests**: prefer driving the real public API through a stubbed `HttpMessageHandler` over testing
  internals. See [Testing](#testing) for where fixtures come from and why the suite runs offline.
- **Commits**: do not commit or push unless asked.
