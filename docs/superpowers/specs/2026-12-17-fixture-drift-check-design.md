# Local REST fixture drift check and refresh

Issue #27. Design for `feat/fixture-drift-check`, based on `c8a3984`.

## Why

The 72 REST constants exercise deserialization against recorded JSON. D10's nightly sync detects
description changes. A local wire comparison detects a different failure: the description and
the fixture still agree while the service sends a different shape. The controller runs that
comparison with a key before accepting the tool. Streaming fixtures and live error/status pins
remain outside this check.

## D49 · A local tool compares representative requests and refreshes one named fixture

`tools/MassiveDotNet.FixtureCapture` is a non-packable console app. It sends authenticated
GET requests to `https://api.massive.com` and reads the raw JSON with `JsonDocument`. Using SDK
models here would drop unfamiliar members before comparison. The tool uses `Utf8JsonWriter`
for output and adds no package dependency or shipped API. Its entry point owns credential
lookup and the production HTTP handler. The offline tests exercise internal logic with stub
handlers, in-memory credential sources and temporary fixture files.

The committed manifest, `tools/MassiveDotNet.FixtureCapture/fixtures.json`, binds every
constant in `tests/MassiveDotNet.Rest.Tests/Fixtures.cs` to a request or an explicit exclusion.
The local check reports which rows it could compare. A refresh replaces one raw string in
that file and keeps source provenance in its XML documentation. Rule 13 includes the new
offline test assembly. D21 still governs any route that already has a dated live status pin.

## Commands and manifest

```text
Usage:
  FixtureCapture check [--fixture NAME]
  FixtureCapture refresh --fixture NAME
```

Run from a checkout with `dotnet run --project tools/MassiveDotNet.FixtureCapture --` followed
by the arguments above. Resolve the checkout by walking up from `AppContext.BaseDirectory`
to `MassiveDotNet.slnx`, as CodeGen does. The two input paths are fixed relative to that root.
The implementation plan lists the initial request selection for all 72 rows.

```json
{
  "version": 1,
  "fixtures": [
    {
      "name": "ReferenceMarketStatus",
      "target": "/v1/marketstatus/now",
      "plan": "any",
      "refresh": false,
      "refreshReason": "The test pins the published market state and time."
    },
    {
      "name": "ReferenceSecFiling",
      "target": "/v1/reference/sec/filings/0001683168-26-006873",
      "plan": "any",
      "refresh": true
    },
    {
      "name": "ReferenceSecFilingsLastPage",
      "reason": "Trimmed second page with its cursor removed for traversal."
    }
  ]
}
```

- A name is the case-sensitive ASCII C# identifier of a constant. `version` is the number
  `1`. Each listed name must occur exactly once in the manifest and in source. Unknown
  properties, duplicate JSON keys, duplicate names and incomplete rows invalidate the manifest.
  Commit rows in ordinal name order. A disabled row has exactly `name` and a nonblank `reason`.
- An enabled row has `name`, `target`, `plan` (`any`, `personal`, or `business`) and
  `refresh` (a boolean). `refreshReason` is required when `refresh` is false and forbidden
  when true. Optional `sampleArray` is a JSON Pointer to the row-bearing array, with the
  empty pointer identifying a bare array. Optional `sampleKeys` maps an exact non-root
  comparison path to a nonblank, evidenced reason for treating its presence as variable.
- Use a root-relative, already escaped path and query. After validation the only possible
  destination is the fixed HTTPS origin, with no user info or fragment. Reject authority
  syntax, dot path segments, backslashes, whitespace, controls and malformed percent escapes
  in the supplied target or where decoding exposes them. Reject `apiKey` and `cursor` query
  keys case-insensitively after decoding. Each eligible row sends one request. Published and
  derived pages can share an operation. The manifest states whether each is representative.
- `MASSIVE_API_KEY` and `MASSIVE_PLAN` each use a nonblank environment value first, then
  the corresponding assignment in the checkout root's gitignored `.env`. The plan defaults
  to `personal`, and accepts `personal` and `business` case-insensitively. This follows
  `LiveCredentials` without referencing the integration project. An all-row check prints
  a reason for each disabled or other-plan row. An explicitly selected ineligible row exits 2.
  An HTTP refusal on an eligible row is an error. The operator can check one fixture to use
  less quota. Full acceptance uses credentials with the entitlements for the selected rows.

Several fixtures assert closed historical values or hand-edited cases. The SEC filings
list hard-codes a request ID and a specific cursor in offline assertions. The list remains
checkable with a fixed filing date, and its derived terminal page remains excluded. The
fixed `ReferenceSecFiling` and `ReferenceSecFilingFiles` captures can be refreshed individually.
Their existing tests assert values for a named public filing and, for the files page, the
presence of a next page. The controller re-runs the existing tests after an actual refresh.
A published body can remain checkable when its literal values are illustrative, provided
the request can produce comparable records. The four retired or never-served stocks
operations and the pinned IPO revision retain their explicit exclusions. `ReferenceTenKSections`
selects the served `vX` revision of the shared sample.

## Shapes and reporting

Each node has a set of observed kinds: Object, Array, String, Number, Boolean and Null. True
and false both count as Boolean. Integers, decimals and exponents all count as Number.
Object keys are exact and ordinal. Collapse all elements of an array into an item node
recursively. When that node observes multiple objects, collect their key union and the
number of objects in which each member appeared. Count only object occurrences for that
denominator. Keep separate object and array children for mixed-kind nodes. Ignore element
count, order and primitive values. For example, two live rows carrying `{"a":1}` and
`{"b":null}` have an object item with optional `a` of kind Number and optional `b`
of kind Null. Omission and explicit null carry separate evidence.

Comparison walks the shared kinds and visits the union of keys when both sides observe an
object. The path starts at `$`. Append `/property` and use `/*` for any array element.
Escape a member name's `~`, `/` and `*` as `~0`, `~1` and `~2`.
Report at the first absent member or unobserved branch of a subtree. Sort by path then
diagnostic kind, ordinally. Property names pass through JSON escaping for display so
control characters and embedded line breaks stay in one line.

| Observation | Diagnostic | Effect |
|---|---|---|
| Key seen only live | `NEW <path> - live field` | Advisory. The sample can omit a field and the readers tolerate additional members. |
| Key seen only in the fixture, and it appeared in every fixture object at that node | `MISSING <path> - fixture field absent live` | Drift, subject to the presence cases below. |
| Key seen only in the fixture, and intermittently present there, named in the row's `sampleKeys`, or exactly `$/next_url` | `SAMPLE <path> - fixture field absent in this sample` | Advisory. This is observed or documented presence variability. |
| Both sides supply non-null kinds and those sets differ | `KIND <path> - fixture <kinds>, live <kinds>` | Drift. Join the kinds with `, ` in ordinal order. |
| Live includes explicit null where the fixture observed only non-null kinds | `NULL <path> - live contains null` | Drift, including a live null-only node. |
| Fixture includes explicit null and live does not | `UNOBSERVED <path> - null absent in this sample` | Advisory. |
| Only one side has evidence for a non-null kind, unless the live null above is already drift | `UNOBSERVED <path> - non-null kind observed on one side` | Advisory. |
| Both sides have arrays and exactly one is empty across all occurrences | `UNOBSERVED <path>/* - array items observed on one side` | Advisory for nested arrays. A live empty array at `sampleArray` is an error when the fixture's selected array has items. |

`sampleKeys` changes only the severity of a fixture-only key. Both sides still compare
kinds and nulls at that path when present. `next_url` is subject to the same rule because
cursor presence depends on whether the request has another page. On the fixture side the
configured `sampleArray` pointer must resolve to a nonempty array. A missing or wrong-kind
live value is compared as usual. A zero-row live sample at that array prints
`ERROR <name> - Empty response sample.` so it cannot stand in for an observed item shape.

Check prints one `OK <name>`, `DRIFT <name>`, `SKIP <name> - <reason>` or
`ERROR <name> - <message>` per selected row in ordinal order, then its indented path
diagnostics. A new live field yields advisory output even when a row is `OK`. A comparison
with drift reaches exit 1 if every request completed. Request failures, invalid input
and runs with zero comparisons exit 2. Use a deliberate kind change, such as changing
`results` from an object to an array, for the negative live acceptance case. The clean
acceptance requires actual comparisons and zero drift and errors on each entitled plan pass.

## Credential boundary and HTTP

Send a Bearer header on the request to the fixed origin (D2). Disable automatic redirects
and cookies. Read the first response's headers before opening its body. Report a status
other than 200 by numeric code without reading the body. Stream the 200 body with a cap
of 8 MiB. Apply the HTTP client's default timeout and the caller's cancellation token
throughout the fetch, including body reads. There is no pagination, redirect following or
automatic retry. A successful response must parse as one valid JSON value with unique member
names. The capture safety check also runs on check inputs before displaying paths from them.

Before replacing source, inspect the raw body and each decoded JSON property name and string.
Refuse the active key (ordinal substring), `apiKey=` (ordinal case-insensitive substring),
or an account identifier. Apply the same checks to percent-decoded forms, including nested
escaping. An account identifier is a JSON member or query key named `account`, `accountid`,
`accountidentifier`, `accountnumber`, `userid`, `organizationid` or `subscriptionid`,
after ignoring ASCII case, hyphens and underscores, or the identifier segment immediately
after `/account/` or `/accounts/` in an absolute HTTP(S) URL. This identifies account-bearing
fields structurally, even when their value is numeric or null. Public market identifiers
such as `ticker`, `cik`, `filing_id` and `request_id` are distinct. Review the resulting
diff before committing a real capture.

Use fixed messages, validated fixture names, numeric HTTP status and safe
comparison paths. Filter the active key at the output boundary as a backstop. Guard checks
precede normalization so a secret in a volatile field also refuses the capture. The candidate
source must pass the same check for every preserved fixture body. Scan its full text for the
active key and `apiKey=` before opening a temporary file, including comments. The plan specifies
exact command output, including failure codes.

## Normalization and replacement

Write each object with keys sorted by `StringComparer.Ordinal`, including nested objects.
Use two-space indentation, LF inside the normalized JSON, default JSON string escaping
and no terminal newline in the logical body. Keep array order and raw number spelling.
Normalize only the top-level string-valued `request_id` to `"fixture-capture"` and the
top-level string-valued `next_url` to
`"https://api.massive.com/?cursor=fixture-capture"`. Keep absence, null and any other
kind as observed. The fixed URL retains the presence and same-origin semantics of a real
cursor for a stub. Rows asserting the original ID or replaying a specific cursor cannot
be refreshed. Other JSON fields retain their values. Idempotence is byte equality on
a second refresh of an already normalized capture whose upstream data is unchanged apart
from object order and these two volatile strings.

Use the source format already in `Fixtures.cs`. A line-oriented reader recognizes the
indented `public const string NAME =` declaration followed by the raw-string delimiter
and the indented closing delimiter. It decodes strict UTF-8 with an optional BOM and
rejects an unsupported constant declaration, duplicates or an unterminated literal.
Only replace the span from the opening quote through the closing quote, excluding the
semicolon. Use a delimiter one quote longer than the longest consecutive run of quotes
in the normalized body, with a minimum of three. Indent every content line to the
closing delimiter's eight-space prefix. Use the declaration's LF or CRLF inside the
replacement. Keep every other byte, including the BOM, comments and neighboring constants.

A changed replacement uses an exclusive sibling lock for cooperating refreshes, checks
that the source still equals the original snapshot, and writes a same-directory temporary
file before atomic replacement. A byte-identical replacement returns unchanged without
writing. Release the lock and remove owned temporary files on completion or handled
failure. An edit made by another tool before the final source check fails the refresh.
Run refresh on a checkout where an editor is idle while the final replacement takes place.

## Verification and limits

- Check paths with variants in token kind and explicit null, multi-row and nested arrays,
  an empty live sample, and both presence directions. A manifest test reads the real
  fixture source and checks exact coverage without pinning the number 72.
- Refresh through a stub HTTP handler twice with volatile fields changed. Check byte
  equality on the second call, prove the selected literal contains the normalized JSON
  after the first call, and test BOM, CRLF, delimiter choice and refusal before any write.
- CI builds the solution and runs the new stub tests through `Category!=Integration`.
  The existing workflow credential check scans for references to Massive or Polygon
  secrets. Solution membership supplies the test discovery and build wiring.
- The controller runs the CLI against an entitled key for each plan, then reruns one
  deterministic check over a deliberately altered local fixture and refreshes the fixed
  SEC filing. The existing SEC tests must pass on the refreshed body. A measured real
  mismatch remains drift until it is understood. A documented sampling allowance needs
  path-level evidence or a demonstrably unrepresentative fixture. Keep the zero-drift
  baseline pending if a real mismatch or entitlement problem prevents that acceptance.
