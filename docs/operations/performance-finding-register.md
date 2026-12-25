# Performance finding register (F-series)

**Status**: living document. Created 2026-08-03 (S126) to give the F-series a durable home.

**Shortcuts (2026-11-08, [PAT-032](../knowledge-base/patterns/PAT-032-comments-say-what-is-true-now-shortcuts-are-registered.md)).**
A performance limit an agent accepts on purpose is a `shortcut(F<n>): <the limit>; upgrade when <trigger>` comment
in the code, pointing at its row here; `tools/check_docs.py` check 5 fails CI when the id has no row.

## Why this file exists

The original F1–F6 performance analysis was produced during S125 and **never written to a file**. It
survived only as list positions in `docs/sprints/SPRINT-125.md:667-671` and
`.claude/refinements/REFINEMENT-f1-period-status-n-plus-1.md:295` (the refinement file has since been
removed — `.claude/refinements/` is transient per-sprint scratch, which is itself the point of this
register). F1, F2, F3, F5 and F6 each carried
an inline label in those lines and so remained identifiable; **F4 carried none and its description was
lost.** The owner ruled (2026-08-03) to re-derive it by a fresh sweep rather than guess, and to record
the result durably. This file is that record.

The lesson is the file, not the finding: an analysis that lives in a conversation is one context
window away from being unrecoverable.

---

## The register

| id | Finding | Status |
|----|---------|--------|
| F1 | Period-status projection: per-pending-employee authorization storm (27,001 commands / 13.8s at K=1000) | **DONE** S125 (TASK-12501) — 9 commands / 79ms, flat in K. ⚠ **S131 guard-quality note (2026-08-19)**: the S106 forest/search constant-query-count guards count a REPOSITORY COPY of the endpoints' reads, not the endpoints — a handler-side per-row query (the exact guarded regression class) would not move the count (QUAL-119). |
| F2 | Un-cancelled fetch effects (reported as "StrictMode double-fetch") | **MOSTLY DONE** S126 — 13 hooks + 3 components; ⚠ census MISSED `useApprovalsByMonth` + `useMyReportsByMonth` (both `[year, month]`-keyed, still unguarded). ⚠ **S131 census-classification CORRECTION (2026-08-19)**: `usePositionOverrides` + `useWageTypeMappings` were classified "mount-only fetches (cannot exhibit it) — deliberately left alone", but their `fetchAll` is re-invoked by every mutation AND exposed as `refetch`, so overlapping responses CAN land out of order (QUAL-028, Likely). Same class as the two missed hooks above — fold into the F2 remainder. |
| F3 | Route-level code splitting (entry chunk 594 kB) | **DONE** S125 (TASK-12504) — 209 kB, −61% |
| F4 | *description lost; re-derived below* | RE-DERIVED 2026-08-03 — see below |
| F5 | Flex-balance full-stream replay on the consolidated `employee-{id}` stream | **DONE** S126 — see below |
| F6 | Loading-flash perception | **OPEN.** *2026-11-29 (S149): React 19 holds the placeholder at least ~0.3 s on each page's first visit. The owner accepted it, and preloading page code after login is queued as the candidate remedy (see "2026-11-29" below).* **The S126 measurement was RETRACTED** (harness measured full page loads, and its stop condition was true before the route mounted). Chunk sizes valid; durations and the 250 ms threshold are not. |
| F7 | One extra single-row read per admitted manager–employee pair on the my-reports list and Teamoversigt (S147, TASK-14725) | **OPEN — accepted, revisit** (S147 Step 7a fix; Fable's TASK-14725 review, NOTE 6). See below |
| F8 | The holiday-balance seed's sum runs on every save that touches an entitlement type, even when the balance row exists (S148, TASK-14842) | **OPEN — accepted, revisit** (both TASK-14842 5a lenses: no merge blocker). See below |
| F9 | A long configuration publish holds the "pay inputs" lock while it lists the worklist rows it reaches, and every other pay-input writer waiting behind it fails after 30 seconds instead of waiting (S148, TASK-14823) | **OPEN — registered, revisit** (TASK-14823 stack Step 5a cycle 1, ruling R6). See below |
| F10 | Every weekday resolves its own agreement configuration (no reuse across days): about 135 configuration reads for one Skema month read with a position, about 780 for a year overview (S148, TASK-14825) | **DONE** S148 (TASK-14828, the T14b stack, merged `b5f167aa`, 2026-11-23) — reuse restored per stretch of unchanged days; CI figures: year overview median 728 ms (CI-W5a) → 386 ms (CI-W5); at CI-W5 a Skema month read 113 ms, a save 47 ms. See below |
| F11 | The Regression suite's CI step grew from about 75 minutes to about 2 h 15 min during S148, almost all of it container start-up for new Docker test classes run one at a time (S148, CI-W1 to CI-W6) | **OPEN — registered, revisit** (CI-W1 and CI-W1b; carried to the close). See below. *C-2 (run 45700916293, 2026-11-25): build-and-test 1 h 30 min, against 2 h 17 min at CI-W6; the runner varies, so the trend needs more runs.* *S150 (R-5a-50, 2026-12-02): TASK-15004-T adds about 32 Docker facts at one fresh container each, roughly 10 to 20 minutes more; its seven reversal facts touch one employee each and could share a container.* *S154 (TASK-15400, 2026-12-23): the step had reached 3 h 1 min, of which 28 min were tests and the rest mostly a fresh database per test. It now runs as ten parts, the slowest 21 min 30 s (run 51436002978). Still open: one database server per part with a copied template, which would cut the start-up time itself.* |
| F12 | A re-derivation inside a writer's transaction resolves each weekday's configuration alone, with no reuse across days: three layer reads per weekday on the writer's transaction plus one pooled profile read (S150, TASK-15003) | **OPEN — registered, revisit** (TASK-15003's declared shortcut, registered at its merge; ruling R-5a-15: Low in W0; at least Medium after TASK-15004, set on a measured figure). **Medium since TASK-15004's merge (2026-12-02, R-5a-50):** no timing was measured; the derived read count puts F12's layer reads (828 on a back-dated demo publish) below the fixed per-employee cost recorded as F13. **S150 W2d (TASK-15050; W2d-10):** the marker now sits in `DailyNormCalculator.ResolveConfigForProfileAsync`, its trigger restated (upgrade when a measured re-derivation's layer reads exceed its fixed per-employee cost, or with F13's upgrade); the same re-derivation now also reads the organisation's customs once per re-derived working day (`ConsumptionCalculator.cs`, a second `shortcut(F12)`), covered by the same upgrade. See below |
| F13 | A configuration write that re-derives holds one `employee-` lock per covered employee for its whole transaction (the publish, the local profile, the four override writes, and since TASK-15051 the customs writer): every covered employee's Skema save waits for it, and above PostgreSQL's lock-table size the write fails outright (S150, TASK-15004) | **OPEN — registered, revisit** (TASK-15004's declared shortcut, registered at its merge; Medium, R-5a-49). Upgrade before any dataset above about 10,000 covered employees per write, or when CI shows the wait. See below |
| F14 | A customary-day write holds the exclusive pay-inputs lock for its whole transaction: since TASK-15051 it re-derives every covered employee's bookings on the days whose custom changes, one employee at a time with about thirty statements per re-derived booking day, so payroll and every dated writer wait for the whole write (S150, TASK-15011; re-scoped at TASK-15051's merge) | **OPEN — registered, revisit** (R-5a-73; R-5a-151 item 1). The hand-off's per-day reads are retired (set-based since TASK-15051). **Measured:** 1.0-1.5 s for the demo world's 1,925 covered employees; 60 s for 3,251 employees with 6,459 booking days re-derived. **Medium.** Upgrade before one write can re-derive about 3,000 booking days (about 30 s, F9's cliff), or with F12's upgrade. See below |
| F15 | The holiday calendar rebuilds a year's holidays on every `IsHoliday` call: about 45 % of the monthly core's time and most of its allocations (S150, TASK-15030) | **OPEN — registered, revisit** (measured, not fixed: small against one HTTP round trip per month). Upgrade: a per-year cache or a precomputed lookup, when a bulk recalculation is timed. See below |
| F16 | The year overview reads the employment record once per working day: 512 of the 680 database commands of one page load (S155, TASK-15507) | **OPEN — registered, revisit** (older than S155, counted there). See below |
| F17 | HR's list of vacation debts works out one person-year at a time: 9.3 seconds for 2,000 people (S159, TASK-15706) | **FIXED in S159, before it shipped:** 0.15 seconds. It can come back. See below |

---

## F4 — re-derivation sweep (2026-08-03)

### Method and scope (recorded so the sweep is reproducible)

Deliberately targeted the two defect families F1 and F5 belong to, since whatever F4 was, it sat
alongside them in one analysis:

1. **Per-item query loops (N+1)** — `foreach` blocks containing awaited calls, across
   `src/Backend/StatsTid.Backend.Api/Endpoints/`.
2. **Unbounded or superlinear reads in request paths** — `SELECT` against append-only/growing tables
   (`events`, `audit_projection`, `approval_periods`), `GetAll*` repository methods, every `COUNT(*)`
   and every `OFFSET` in `src/Infrastructure/` and `src/Backend/`, excluding test, backfill and
   rebuild code.

**Bias check applied throughout**: "invisible in demo data" is the shared signature of F1 and F5 — the
demo world ships zero time registrations and a shallow audit history, so cost that tracks *system age*
or *history depth* cannot show up locally. That, not raw query count, was the discriminator.

### Inventory and disposition — every hit, including the ones dismissed

| Site | Shape | Disposition |
|---|---|---|
| `AuditProjectionRepository.cs:189` | exact `COUNT(*)` over filtered `audit_projection`, **per page request** | **DEFECT — the F4 re-derivation.** See below |
| `AuditProjectionRepository.cs:211` | `LIMIT/OFFSET` deep paging over the same table | **DEFECT (same finding, second mechanism)** |
| `AuditProjectionRepository.cs:104` | unfiltered `COUNT(*)` | Not applicable — no request-path caller; tests + backfill only |
| `ApprovalPeriodRepository.cs:1282`, `:1388` | shared `matched` CTE feeding `COUNT(*)` + page in ONE round-trip | Accepted — already the good pattern, deliberately documented at `:1195-1197`; bounded by org employees, not history |
| `UnitRepository.cs:216` | `LIMIT/OFFSET` | Accepted — bounded by unit count (administrative cardinality) |
| `PostgresEventStore.cs:195` `ReadAllAsync` | `OFFSET/LIMIT`, `maxCount` default 1000 | Accepted — explicitly bounded |
| `PostgresEventStore.cs:88` `ReadStreamAsync` | full-stream replay | Already **F5**; not double-counted |
| `AgreementConfigRepository`, `EntitlementConfigRepository`, `OrganizationRepository`, `PositionOverrideRepository`, `WageTypeMappingRepository` — `GetAllAsync` | unpaged full-table reads | Accepted — config tables, bounded by administrative cardinality (dozens), not by usage or age |
| `BalanceEndpoints.cs:927` | `foreach` over 3 probe anchors with awaited resolves | Accepted — fixed bound of 3, through cached helpers |
| `ReportingLineEndpoints.cs:1466`, `:1440`, `:1415` | per-row loops closing vikar/edge rows | Accepted — write paths, bounded by one user's active rows; one event per row is required by ADR-018 |
| `AdminEndpoints.cs:2050`, `:2733` | per-edge / per-descendant loops | Accepted — bounded by one user's edges / subtree, not by history |
| `SegmentManifestProjectionRebuilder.cs:131`, `:144` | `FROM events` unbounded | Accepted — offline rebuild tool, not a request path |

### The finding

**The audit-log read is the one place where per-request cost grows with SYSTEM AGE rather than with
data size — and it grows two ways at once.**

`GET` audit log (`AuditEndpoints.cs:44`) → `AuditProjectionRepository.QueryByOrgScopeAsync` (`:153`; named `GetPageAsync` when this finding was written):

1. **`SELECT COUNT(*) FROM audit_projection WHERE {visibility AND filters}` on every page request**
   (`:189`). An exact count cannot short-circuit: it must traverse every matching row. `audit_projection`
   is append-only with one row per audited event and **no retention or partitioning**
   (`docs/generated/db-schema.md:1038-1064`), so this is O(matching rows) and rises forever. The
   partial indexes (`idx_audit_projection_target_org_time` etc.) make it an index-only scan rather
   than a heap scan — which lowers the constant and does not change the growth.
2. **`LIMIT @limit OFFSET @offset` (`:211`)** — PostgreSQL walks and discards every skipped row, so
   deep pages are O(offset) on top of the count.

**Why it is invisible today**: exactly F1's and F5's signature. A freshly seeded demo has a few hundred
audit rows, so both terms are microseconds. A Danish state agency running this for three years has
millions, and the audit page is an HR/compliance surface that is *expected* to be paged deeply — the
one access pattern where OFFSET is worst.

**Confidence that this is what F4 was**: moderate, not certain. It is the strongest remaining member
of the F1/F5 family and the only surviving request-path read whose cost tracks system age. It may not
be the original F4. That is recorded rather than smoothed over — the register's value is the current
inventory, not the archaeology.

### Suggested remedy (not yet ruled)

- Replace the exact count with either a **keyset (seek) pagination** scheme on
  `(occurred_at DESC, projection_id DESC)` — which the existing indexes already support and which
  removes both terms at once — or an approximate/《capped》count (`COUNT(*)` over a bounded subquery)
  where an exact total is not a requirement.
- Keyset pagination changes the API contract (no arbitrary page jumps), so it needs an owner ruling
  before implementation. **Do not do this opportunistically inside unrelated work.**

---

## F5 — resolved (S126)

**The defect**: `employee-{id}` is the CONSOLIDATED stream (ADR-018 D6) and grows with every time
registration, so it is unbounded in employment length. Four call sites answered "what is the latest
flex balance?" four different ways — three by replaying and deserializing the entire stream in memory
(`BalanceEndpoints` `/summary` + year overview, `TimeEndpoints` `/flex-balance`), one by a hand-rolled
inline `DISTINCT ON` with per-field JSON extraction and its own culture-sensitive parse
(`ApprovalEndpoints`).

**The fix**: one rule, two shapes, on `PostgresEventStore` —
`ReadLatestOfTypeAsync<T>` (single stream, via `IEventStore`) and `ReadLatestOfTypePerStreamAsync<T>`
(batch). Both select `data` and go through `EventSerializer`, so the JSON key names and camelCase
convention stay owned by the serializer instead of being restated in the API layer.
`EventSerializer.EventTypeNameOf<T>()` supplies the `event_type` discriminator so a rename cannot
silently produce an always-empty read. **All four consumers repointed** — no exceptions.

*S146 note (2026-10-24, TASK-14607, merged `88eb3da6`):* the four consumers no longer exist. The flex screens read the recorded ledger closing (`payroll_export_records` through `FlexLedgerReadRepository`), and `/flex-balance` and `FlexBalanceUpdated` are deleted. `ReadLatestOfTypeAsync` and `ReadLatestOfTypePerStreamAsync` remain, pinned by `LatestEventReadTests`, but have no production caller, so the index below no longer serves a production workload. Retiring the reads and re-justifying the index (`init.sql:36-48`) is a later tidy item.

**The index fork, resolved with evidence** (the AC required measurement, not reasoning). On a
1,100-event stream whose single `FlexBalanceUpdated` sits at version 5, with 18,001
`FlexBalanceUpdated` rows across 300 streams so the type is NOT selective (as in production):

| | Plan | Rows removed by filter | Buffers |
|---|---|---|---|
| before | `Index Scan Backward` on `(stream_id, stream_version)`, filtering `event_type` | **1095** | **782** |
| after | `Index Scan` on `(stream_id, event_type, stream_version DESC)`, `Index Cond` covers both | 0 | **4** |

So "bounded" was **not** earned by the query rewrite alone — the composite index
`idx_events_stream_type_version` is what makes it O(1). Added to `init.sql` as
`CREATE INDEX IF NOT EXISTS`, which is already the idempotent pattern there and so reaches legacy
databases on re-run without a separate guarded ALTER.

**Behaviour delta, stated rather than claimed away**: the old form deserialized every preceding
event, so a malformed or unregistered `event_type` anywhere on the stream threw; the new form never
reads those rows. Strictly more robust, but a difference — and it is exactly what
`LatestEventReadTests.DeepStream_WithUnreadableEarlierRow_OldFullReplayThrows_BoundedReadSucceeds`
uses as its red/green discriminator, since command count cannot separate the two (1 vs 1) and a
wall-clock threshold would be a flake generator.

## F2 — reclassified and resolved (S126)

**The reported finding was a non-defect.** React 18 double-invokes effects in DEV builds only;
production is unaffected, so "StrictMode double-fetch" is not a performance problem and removing
StrictMode would be strictly negative — it is the detector, not the fault.

**What it was signalling**: effect-driven fetches had no cancellation discipline at all.
`frontend/src` contained **zero** `AbortController` uses, and only `useSearch` (a `cancelled` flag)
and `useYearOverview` (a `latestRequestId` ref) carried any stale-response guard. The reachable defect
is a stale **write**, not a wasted request: when an effect's inputs change mid-flight, two responses
race and the last to ARRIVE wins — which may be for inputs the user has already left. This project has
shipped and fixed that class before (S123 TASK-12301).

**Census discipline**: the scope is not "every effect". It is effects whose dependencies can change
while a request is in flight. Mount-only fetches (`useApprovals`, `useForest`, `usePositionOverrides`,
`useWageTypeMappings`) cannot exhibit it and were deliberately left alone. Two hooks that *looked*
guarded (`useAdmin`, `useSkema`) were not — the grep matched the word *"ignored"* in prose comments.

**Fixed**: 13 hooks + 3 component-level sites (`AuditLogView`, `MyPeriods`, `AgreementConfigEditor`),
standardised on the existing in-repo `latestRequestId` ref pattern rather than introducing a third
convention. `AuditLogView` fetches imperatively on paging, so its race is reachable despite `[]`
dependencies — and because its handler also calls `setPage` from the response, a stale landing would
make the pager itself jump backwards. `AgreementConfigEditor` also sets the ETag, so a stale landing
would arm the next `If-Match` with the wrong version — a display race becoming a write failure.

**Deliberately NOT done**: threading `AbortSignal` through the generated `apiClient`. The defect is the
stale write, not the wasted byte, and the client is generated code (PAT-012) — a larger blast radius
for no additional correctness. Revisit only if a wasted in-flight request becomes a measured cost.

**Verification**: `staleResponseGuard.test.ts`, and the guard was **falsified** — with the guard
removed, 3 of its 4 tests fail. The 4th (unmount) passes either way, because React 18 made
setState-after-unmount a silent no-op; it is labelled in-file as a crash guard that does NOT exercise
the stale-response guard, rather than being left to read as evidence.

## F6 — PARTIAL (S126). Read the limitation before acting on this.

F6 is measure-then-decide: the remedy (skeletons vs. delayed spinners vs. keeping the previous view
mounted) is determined by the durations, so choosing one first would be guessing.

### What WAS measured (production build, 2026-08-03, post-F3)

Per-route lazy chunk sizes — the transfer that the Suspense fallback is waiting on:

| Route chunk | raw | gzip |
|---|---|---|
| entry (`index`) | 209.22 kB | 68.08 kB |
| `OrganisationOgMedarbejdere` | 110.00 kB | 30.96 kB |
| `Select` (shared) | 47.61 kB | 16.97 kB |
| `SkemaPage` | 34.46 kB | 11.64 kB |
| `AgreementConfigEditor` | 34.18 kB | 7.24 kB |
| `TeamOversigt` | 26.16 kB | 8.22 kB |
| `ConfigManagement` | 19.76 kB | 6.17 kB |
| every other route chunk | ≤ 10.72 kB | ≤ 3.07 kB |

**What this supports**: apart from `OrganisationOgMedarbejdere` (31 kB gzip), every route chunk is
under ~12 kB gzipped. At those sizes the fetch is tens of milliseconds on any realistic connection —
below the threshold where a spinner helps, and squarely in the range where showing one reads as a
flash of broken UI. That is consistent with F3's deliberate choice not to put a spinner in the route
fallback, and it makes "add spinners" the *least* likely correct remedy.

### ⛔ RETRACTED 2026-08-04 — THE MEASUREMENT BELOW DOES NOT MEASURE WHAT IT CLAIMS

**Do not act on the durations, the 250 ms threshold, or the "round-trips dominate" conclusion.** The
S126 Step-7a external lens found the harness invalid on two counts, both verified:

1. **It never measured an SPA route transition.** `page.goto()` performs a FULL DOCUMENT navigation —
   entry chunk, app boot and login state included — not the client-side route change F6 is about.
2. **The stop condition was already true before the route mounted.** `<main>` permanently contains
   `mainInner` and the Suspense fallback element (`AppLayout.tsx:16-17`, fallback `:27`), so
   `expect(main).not.toBeEmpty()` succeeds while the lazy chunk is still loading. The timer was read
   before the text assertion, so the recorded interval is "shell present", not "route content
   visible".

Consequences: the localhost figures are meaningless for F6; the throttled figures measure full page
loads under throttling, which is why they looked round-trip-dominated — that is a property of a cold
document load, not of a route transition. **The finding that "throttled durations do not track chunk
size" is therefore unsupported**, and so is the 250 ms threshold derived from it.

This is the register's own recurring lesson, committed to the register itself: a measurement that looks
like evidence and is not. The chunk-size table further up IS still valid (it comes from the build
output, not this harness) — but it was never sufficient on its own, which is why the durations were
sought in the first place.

**F6 returns to OPEN.** A valid harness must: drive client-side navigation (in-app link clicks or
router navigation, not `goto`), and stop on the ROUTE's own content appearing — e.g. a per-route
testid rendered by the page component — not on `<main>` being non-empty. The spec also needs excluding
from the default Playwright run, which starts the dev server and so contradicts its production-build
requirement.

### Measured durations (2026-08-03) — ⛔ SEE RETRACTION ABOVE

**Method**: production build served by `vite preview` (:3001, using the `preview.proxy` block added to
`vite.config.ts` for this — `server.proxy` does not apply to preview, which is why earlier timings
could only have come from the dev server, where on-demand transform inflates the very interval being
measured). Driven by `frontend/e2e/f6-route-transition-timing.spec.ts` (since deleted along with the
retraction — a future F6 harness starts from the requirements above, not from this spec), timing navigation → first
non-empty `<main>`. Because F3's Suspense fallback is an empty placeholder, that interval IS the blank
period the user sees. Backend: the real 7-service compose stack.

| Route (chunk) | localhost cold | localhost warm | throttled* |
|---|---|---|---|
| SkemaPage (34 kB) | 29 ms | 58 ms | **2754 ms** |
| ArsoversigtPage (8 kB) | 23 ms | 21 ms | 1755 ms |
| MyPeriods (6 kB) | 29 ms | 23 ms | 1754 ms |
| TeamOversigt (26 kB) | 26 ms | 24 ms | 925 ms |
| OrganisationOgMedarbejdere (110 kB) | 26 ms | 22 ms | 1400 ms |
| AuditLogView (5 kB) | 24 ms | 23 ms | 1531 ms |
| AgreementConfigList (7 kB) | 21 ms | 22 ms | 1059 ms |

\* ~400 kbit/s, 400 ms RTT via CDP — a deliberately pessimistic agency-VPN-shaped profile, chosen to
find the CEILING of the blank interval rather than to model a carrier.

### The finding — and it is not the one the chunk sizes suggested

1. **On a fast connection there is no problem at all.** 21–58 ms, with cold and warm
   indistinguishable. Adding a spinner here would CREATE the flash it was meant to cure. F3's choice
   of an empty fallback was correct.
2. **On a slow connection the blank interval is 0.9–2.8 SECONDS** — unambiguously long enough to read
   as a broken page, and this is the population a remedy would exist for.
3. **⚠ The throttled durations do NOT track chunk size.** `TeamOversigt` (26 kB) is the FASTEST at
   925 ms while `MyPeriods` (6 kB) takes 1754 ms and `OrganisationOgMedarbejdere` (110 kB) — 4× the
   next largest chunk — sits mid-pack at 1400 ms. So **the chunk transfer is not the dominant term;
   the number of sequential round-trips is** (400 ms RTT × document → entry chunk → route chunk → the
   page's own API calls). This is the opposite of what the chunk-size table alone implies, and it is
   why the sizes were not allowed to stand as the answer.

### Decision (threshold + remedy)

- **Threshold: 250 ms.** Below it, render nothing — every localhost measurement is 5–10× under this,
  so fast connections never see an indicator.
- **Above it, show a skeleton** in the route fallback. Every throttled measurement is 3.7–11× over,
  so slow connections always get feedback.
- A single *delayed* indicator therefore serves both regimes; a plain spinner serves neither.
- **Do NOT pursue further chunk-size reduction as an F6 remedy** — finding 3 shows it would buy
  little. If the throttled figure needs to come down, the lever is **removing sequential round-trips**
  (e.g. preloading the route chunk on nav hover/intent, or parallelising each page's first API call
  with its chunk fetch), not smaller bundles. That is a separate, larger piece of work and is NOT
  committed here.

**Implementation is deliberately not done.** F6 was scoped as measure-then-decide; the measurement and
the threshold are the deliverable. The skeleton itself is a UI task for a later sprint, now backed by
numbers instead of intuition.

### 2026-11-29: S149 changed the placeholder's timing; owner ruling "accept + follow-up"

*Plain language.* S149 moved the frontend to React 19 and React Router 8. React 19 deliberately keeps a loading placeholder on screen for **at least about 0.3 seconds** ("fallback throttling", `FALLBACK_THROTTLE_MS = 300` in `react-dom-client.development.js:30031`), even when the page's code arrives sooner. React 18 removed it as soon as the code arrived.

So the first time a user opens each page in a session, the content area stays an empty placeholder for at least ~0.3 s. Before, it was often a flash of a few tens of milliseconds. An already-loaded page still swaps in with no placeholder.

**Navigation behaves like first load.** `RouteErrorBoundary.tsx:82` keys the boundary on the path, so every navigation remounts the `Suspense` and shows its fallback. React Router's `startTransition` therefore does not keep the previous page on screen in this app. This was measured with the real `AppLayout` and `RouteErrorBoundary`, using simulated chunk delays, in S149 TASK-14914's fix-up and Fable's review:

| Case | Placeholder | Page |
|---|---|---|
| Navigation, 100 ms chunk | at +12 ms | at +320 ms |
| Navigation, 600 ms chunk | — | at +642 ms |
| First load, 30 ms chunk | — | at +341 ms |

**Owner ruling (2026-11-29, AskUserQuestion): "Accept + follow-up".**
- Accepted as React's intended anti-flicker behaviour, and recorded here.
- **Preloading every page's code after login** is queued as F6's leading candidate remedy, so first visits are instant too (ROADMAP § 2, Usability). It is a later sprint's work; S149 changes no behaviour.
- The real-bundle figure is taken from CI-W4's preview e2e run (TASK-14912 ruling R-2).

The F6 measure-then-decide question stays open on the remedy, not on the cause.

## F7 — the manager-grace read per admitted pair (S147, recorded 2026-11-05)

**What it is.** TASK-14725 made a leaver's manager lose authority at D+6 by date (S147 Step 7a; SEC-058). Once a
manager path has admitted the actor, the shared approver predicate asks one more question: is the subject past the
grace? On the live paths that is one more single-row read by primary key, `users` by `user_id` joined to its
organisation (`DesignatedApproverAuthorizer.cs:443-458`, `QueryPastManagerGraceAsync`, at `0a64c1eb`). Two list
reads call the predicate once per admitted pair: the manager's my-reports list (`ApprovalPeriodRepository.cs:464`)
and Teamoversigt (`:581`). Each therefore gains one read per employee the manager may act on. HR's tree counts
(`:915`) use the prefetched authority facts, which now carry the end date inside the existing four queries
(`IAuthorityFactsSource.cs`), so they are unchanged.

**Size.** Linear in the manager's own team, and each read is a primary-key lookup. Not the F1 class, which was an
organisation-wide fan-out. Not measured.

**Disposition: accepted, revisit.** The tidy option: let the pair's existing read, `SameOrganisationAsync`
(`DesignatedApproverAuthorizer.cs:706`), carry the end date, so the pair costs one read instead of two. Revisit if a
team grows large, or if one of these lists moves onto a hot path.

## F8 — the balance seed's sum on every save (S148, recorded 2026-11-12)

**What it is.** TASK-14842 (QUAL-196) seeds a missing holiday-balance row from the sum of the employee's current
bookings for that type and holiday year (`EntitlementBalanceRepository.SumCurrentFeriedageAsync`). The sum runs
before the ensure-row insert, so it runs on every save that touches an entitlement type, even when the row already
exists and the result is thrown away: one extra indexed read of one employee's year of absence rows per holiday type
per save, inside the per-employee lock. The year-end carryover also makes two to three config reads for its seed.

**Size.** One read per type per save, bounded by one employee's year. Not the F1 class. Not measured.

**Disposition: accepted, revisit.** Both TASK-14842 5a lenses rated it no merge blocker (Codex cycle 1, NOTE; Fable
cycle 1, N-3). The tidy option, recommended by Codex: compute the sum inside the insert itself
(`INSERT … SELECT … WHERE NOT EXISTS`, keeping `ON CONFLICT` and the lock), so it runs only when the row is created.
Revisit if Skema saves measure slow, or the next time the repository's writers are opened.

## F9 — the pay-inputs lock's 30-second cliff behind a long publish (S148, recorded 2026-11-20)

**What it is.** Since TASK-14823, the six configuration writes (the agreement-config publish, the four position-override
writes and a local-profile write) take the shared "pay inputs" advisory lock `(148, 1)` exclusive first and hold it while
they list, per matching employee, every payroll-exported month and settled holiday year the change reaches
(`HrBackdateWorklistRepository.WriteForConfigurationChangeAsync`: per-employee reads, and one worklist upsert, event and
audit row per listed month, all under the lock). Every other taker of `(148, 1)` waits: the Backend's pay-input writers
(TASK-14821) and, from TASK-14831, payroll's exports and corrections. But the lock statement
(`PayInputsLock.AcquireExclusiveAsync`) runs under Npgsql's default 30-second command timeout (no `CommandTimeout` is set
anywhere in `src`), so a waiter behind a holder longer than 30 seconds fails with a 500 and writes nothing, rather than
waiting its turn. `PayInputsLock.cs:38-46` says "Blocks until granted"; TASK-14831 corrects that remark (carried). *2026-11-25:* TASK-14831 did not correct it: `PayInputsLock.cs:38` still says "Blocks until granted" (at `6ab643a7`); the S148 C-1 comment sweep corrects it to state the timeout (`.claude/plans/s148/C1-comment-sweep-spec.md`, block S-42). CI-W5 (run 45280970629) measured a 1,200-row publish answering 2,046 ms after the release, with five waiting exports answering at 2,137–2,157 ms, far from the 30-second cliff (lock figure (1); ADR-034's D4 note of 2026-11-23). Disposition unchanged.

**Size.** Measured locally only (TASK-14823-T, `ConfigPublishTimingTests`; PostgreSQL 16.14 on the development machine,
`fsync=off`, Debug build, one measured publish after one warm-up): 300 people with four exported months each, 1,200 rows,
**2,960 ms** of publish wall clock (the whole request, an upper bound on the lock hold). Extrapolated (not measured):
about 3,000 people with four paid months reach 30 seconds. **CI figure (CI-W5a, run 44728481380, 2026-11-20; the same
fact on GitHub's runner):** `CONFIG_PUBLISH_TIMING persons=300 exportedMonths=4 rowsLanded=1200 publishWallClockMs=2146`,
so **2,146 ms**; at that rate about 4,200 people with four exported months reach 30 seconds (extrapolated, not measured).
*S150 note, 2026-12-19 (R-5a-190, Fable NOTE 2):* since S150's TASK-15071 (AC-3.5) a bounded change keeps its own dates, so this fact's HK OK24 publish dated 5 January 2026 reaches January to March only (April is paid under OK26): it now lands **900** rows, not 1,200 (re-pinned by TASK-15100). **CI-W4 (run 50523569165, 2026-12-19):** `CONFIG_PUBLISH_TIMING persons=300 exportedMonths=4 reachedMonths=3 rowsLanded=900 publishWallClockMs=1527`, about **1.70 ms a row** against CI-W5a's 2,146 / 1,200 = 1.79 ms a row. Compare per row, never the raw milliseconds across the two row counts; the per-row figure shows no real change.

**Disposition: registered, revisit** (TASK-14823 stack Step 5a cycle 1, Fable WARNING 1; ruling R6). Not a correctness
defect: a timed-out waiter rolls back and writes nothing. Two known closures: set the lock statement's timeout
deliberately with a designed "busy, retry" answer, or batch the hand-off so the hold stays short. Revisit at TASK-14831 (payroll recordings become waiters on the same statement), and before any institution with
thousands of employees is modelled.
## F10 — per-day configuration resolution in the norm calculator (S148, recorded 2026-11-20)

**What it is.** TASK-14825 made every configuration read dated and fail-closed (C-1). `DailyNormCalculator` now resolves
the configuration for each weekday separately through `IAgreementConfigLookup` (central, then the position override,
then the local profile, each in force that day): two reads per lookup, three with a position. Its earlier cache keyed
on (organisation, agreement, OK version, position) without the day, which would have handed one day's configuration to
another once reads were dated, so it was removed (ruling B6; correctness first). One calculator pass over a month is
about 22 lookups. A Skema month read runs the calculator twice (`dailyNorm` and `consumptionBasis`) plus a month-end
scalar: about 45 lookups, **about 135 configuration reads with a position, 90 without**. The year overview's month loop
is **about 780 reads**. These are traced from the code, not measured.

**Size.** Local timing lines from TASK-14825-T (throwaway PostgreSQL 16 cluster, not CI evidence): the year overview
median 895 ms over five reads after a warm-up. **CI figure (CI-W5a, run 44728481380, 2026-11-20):**
`YEAROVERVIEW-TIMING year=2026 reads_ms=[728,718,737,729,712] median_ms=728`, so **728 ms** median for the year overview.
The Teamoversigt "before" figure from the same run (N-3; the comparison is TASK-14828-T's at CI-W5): 1,024 ms median for a
300-person roster, 115 ms for 30.

**Disposition: registered, revisit.** The `shortcut(F10)` comment at `DailyNormCalculator.cs:151` points here.
TASK-14828 restores reuse per stretch of days with no dated change in agreement, OK version, position, organisation or
any layer's applies-from date, and the reuse covers every repeated caller in a request (ruling R4, carried into its
plan row); TASK-14828-T measures a complete Skema month read and save beside the year overview. This row closes when
that lands and the figures fall. **Disposition (2026-11-25): DONE (plan O-16; the T14b stack, ruling R4).** TASK-14828 (`f68ed12a`, merged in the T14b stack `b5f167aa`, 2026-11-23) makes `DailyNormCalculator` resolve a configuration once per stretch of days whose key and every layer's applies-from date are unchanged, shared by every caller in one HTTP request (`DailyNormCalculator.cs:43-60`, `:137`), and removed the `shortcut(F10)` comment (no match at `6ab643a7`). A stretch never serves a day outside it, so the correctness that removed the old cache (ruling B6) holds. **Reads** (TASK-14828's local measurement, not CI): a Skema month read 90 (135 with a position) → 14, with a mid-month version change; a year overview about 526 → 30 (the "about 780" above was traced, not measured). **Time** (CI, GitHub's runner): the year overview's median 728 ms at CI-W5a (run 44728481380, before) → 386 ms at CI-W5 (run 45280970629, after); at CI-W5 a Skema month read took 113 ms and a Skema save 47 ms (no CI "before" figure exists for those two). Teamoversigt's 300-person March median moved 1,024 → 958 ms, which refuted N-3 (no new F-row).
## F11 — the Regression suite's CI time (S148, recorded 2026-11-25)

**What it is.** Each Docker-gated Regression class starts its own PostgreSQL container (Testcontainers), and many
boot a whole Backend host. The Regression assembly runs its test collections one at a time
(`tests/StatsTid.Tests.Regression/xunit.runner.json`, `parallelizeTestCollections: false`, the S64 override recorded in
`docs/operations/s64-regression-debt-census.md`), so every new class adds its start-up cost in series. S148 added 99
Docker-gated test files (319 at the S147 close `e553777e`, 416 at `6ab643a7`).

**Size (CI figures, GitHub's runner).** Before S148 the regression step took about 75 minutes. CI-W1 (run 43011040973):
117 minutes, of which the tests themselves summed to 554 s. CI-W1b (run 43027618243, with `--blame-hang-timeout 15m`):
about 120 minutes (13:18 → 15:18 UTC), no hang dump, so the time is steady start-up, not a hang. CI-W4 (run 44352425811):
started 16:53 UTC, Regression finished 19:01 UTC. CI-W5 (run 45280970629): build-and-test 2 h 16 min. CI-W6 (run
45582399602): build-and-test 2 h 17 min, Regression alone 2 h 15 min, 2,969 facts (CI-W0b: 2,444).

**Disposition: registered, revisit.** Not a correctness defect: the cost is feedback time (each evidence run blocks a
wave for over two hours) and runner minutes. `.github/workflows/ci.yml` sets no `timeout-minutes`. Known options: one
container per collection shared across classes (an xUnit collection fixture); resource-isolated collections that can
run in parallel (the S64 override's own revisit condition); or the Docker suite split across jobs. Revisit when the step
passes 3 hours, or at S149's refinement if stage 1 adds a comparable number of Docker classes.

## F12 — per-day configuration resolution in the transactional re-derivation (S150, recorded 2026-12-01)

**What it is.**
- S150's quota-use re-derivation (TASK-15003, QUAL-284) recomputes each affected day's allocation inside the writer's own transaction, after its employee lock.
- It must see the transaction's own uncommitted change, so it reads configuration through `IAgreementConfigTransactionalLookup` on the writer's connection.
- It must not use the request's stretch set that fixed F10 (ruling R14): a set filled before the lock could hold a figure the transaction has since changed.
- So `DailyNormCalculator.ComputeNormForProfileAsync(conn, tx, …)` resolves each weekday alone, with the horizon set to the day. That is three layer reads per weekday on `(conn, tx)` (central, position override, local profile), plus one pooled read of the dated profile (obligation 6).
- This is F10's shape before its fix, confined to the transactional path.

**Size** (traced, not measured).
- Only days carrying a quota absence are re-derived; work-only days exit early.
- **The multiplier:** employees × quota days × 3 layer reads, plus one pooled profile read per day.
- **Each call builds a fresh stretch set,** so employees with an identical organisation, agreement and position re-read the same layers (Fable's TASK-15003 review).

**Severity** (ruling R-5a-15).
- **Low in W0.** A Skema save or a profile edit touches one employee's booked quota days.
- **At least Medium after TASK-15004.** A configuration publish re-derives every covered employee inside the exclusive pay-inputs lock, which blocks every payroll export and every other dated writer while it runs.
- TASK-15004 reports the measured read count and transaction time, and its Step 5a sets the severity on that figure.

**Disposition: registered, revisit.**
- Two `shortcut(F12)` comments point here:
  - `DailyNormCalculator.ResolveConfigForProfileAsync(conn, tx, …)`, the layer reads. Its trigger was restated by W2d-10 (S150 TASK-15050): upgrade when a measured re-derivation's layer reads exceed its fixed per-employee cost, or with F13's upgrade.
  - `ConsumptionCalculator.cs` (S150 TASK-15050): one read of the organisation's customs per re-derived working day, on `(conn, tx)` so the transaction sees a custom it has just written (W2d-1). The same upgrade, a transaction-scoped read set handed in by the caller, covers it.
- **The upgrade:** a transaction-scoped stretch set handed in by the caller. It still reads only on `(conn, tx)`, and removes most of the cost without version-date overloads. The fuller alternative is `(conn, tx)` overloads of the three version-date reads.
- **Condition of the upgrade** (ruling R-5a-19): R24's "no pooled read" is today pinned only at the lookup. Whoever builds the upgrade adds a fact that fails if the transactional entry reaches a pooled version-date read.

## F13 — one lock per covered employee in a re-deriving configuration write (S150, recorded 2026-12-02)

**What it is.**
- Since S150 (TASK-15004) every dated configuration write re-derives the quota use of the bookings it affects, inside its own transaction: the agreement-config publish, the local profile and the four position-override writes.
- Before reading, it locks every covered employee in one statement (`EmployeeConsumptionLock.AcquireManyAsync`, hashed keys in a fixed order), under the exclusive pay-inputs lock, and holds those locks until it commits (Block C).
- **The wait.** Every covered employee's Skema save waits for the whole write.
- **The ceiling.** Each advisory lock takes a slot in PostgreSQL's shared lock table, whose documented guarantee is `max_locks_per_transaction` × (`max_connections` + prepared transactions): 64 × 100 = 6,400 at default settings, shared by all sessions. A write whose covered set exceeds what is free fails with "out of shared memory" and rolls back whole, so it cannot be done at all.

**Size** (R-5a-15; derived from the code and the demo generator, not timed):
- **Reads.** A back-dated AC/OK26 publish on the full demo dataset locks 1,915 employees and makes about 6,130 reads. About 4,840 are on the transaction: the fixed two per employee (3,830), plus F12's layer reads (828). About 1,290 are pooled.
- **The ceiling, probed** (Fable's TASK-15004 review, a throwaway PostgreSQL 16 at default settings, otherwise idle): 12,000 keys were taken and 30,000 failed with "out of shared memory". The idle figure exceeds the documented guarantee because spare shared memory was free; a busy server may fail lower. The demo's 1,915 fit.
- **The timing** is not yet measured. CI-W0's `PayInputsLockTimingTests.LargePublishWhileExportsWait_Recorded` (`publishFromReleaseToAnswerMs`, 300 covered people without bookings) gives the fixed cost against S148's figure. *(S150 close, 2026-12-20: measured once at CI-W0, run `46777311955`: the 300-person publish answered **2,226 ms** after the release and the five waiting exports **2,301–2,315 ms**, against S148's CI-W5 2,046 ms and 2,137–2,157 ms (`SPRINT-148.md:3584`). W0's re-derivation adds about **180 ms (about 9 %)** to a 300-person publish whose people have no bookings. One run, so noisy; `SPRINT-150.md`, CI-W0's read-off. Since TASK-15071 (AC-3.5) the same fact reaches three months, not four (900 rows; see F9's S150 note), so later runs compare per row.)*

**Disposition: registered, revisit. Medium** (R-5a-49).
- The seven `shortcut(F13)` comments point here: `AgreementConfigEndpoints.cs`, `ConfigEndpoints.cs`, four in `PositionOverrideEndpoints.cs`, and, since TASK-15051, `CustomaryDayEndpoints.cs` (one helper serving the four customs routes). So does `AcquireManyAsync`'s doc.
- **Upgrade before any dataset above about 10,000 covered employees per write**, or when CI shows the wait.
- **The candidates:**
  - a set-based pre-read of the covered employees' users and quota rows that skips employees with no bookings in reach, so only employees with bookings are locked;
  - re-deriving in bounded batches, each under its own lock set;
  - raising `max_locks_per_transaction` as an operational stopgap.

## F14 — the customs writer's worklist hand-off under the exclusive lock (S150, recorded 2026-12-02)

**What it is.**
- Since S150 W1 (TASK-15011), every customary-day write (create, withdraw, reinstate, void) takes the pay-inputs lock exclusive as its first statement. Last in its transaction, it lists HR's worklist rows for the paid months and settled holiday years the change reaches (`HrBackdateWorklistRepository.WriteForCustomaryDayChangeAsync`).
- The hand-off makes per-employee reads for every covered employee of the organisation:
  - the earliest exported month;
  - one exported-month selection per reached day;
  - the active settlements;
  - when rows land, the subject, the reset months, the upserts and the events.
- **The wait.** Payroll's exports and corrections, and every dated pay-input writer, wait behind it for the whole hand-off. A waiter that passes Npgsql's 30-second command timeout fails (F9's cliff).

**Size.** Estimates from the two Step 5a lenses on `2ceb514e`; nothing is timed.
- **Codex:** a recurring custom valid ten years back, across 3,370 covered employees, makes about 33,700 month-selection queries plus about 6,740 export and settlement reads. At 0.25 to 1 ms each that is about **10 to 40 seconds**, before the upserts.
- **Fable:** three to six round trips per covered employee, which is seconds for a 1,000-person organisation.
- **Both lenses:** it has the same shape and breadth as the local-profile hand-off that already exists.

**Disposition: registered, revisit** (R-5a-73).
- **Not fixed in W1,** because TASK-15051 (W2d) rewrites this writer. It becomes a re-deriving writer for the affected set (Block C), and rewriting the reads twice in one sprint buys nothing.
- **TASK-15051's brief carries the upgrade:**
  - set-based reads of the earliest export and the active settlements, one statement each for all covered employees;
  - the exported-month selection batched across the reached days;
  - the fixture "a recurring custom over several years, full demo headcount" measured under the lock, on the local PostgreSQL cluster or on CI.
- **The `shortcut(F14)` comment** at the hand-off's per-employee loop points here. It is added in TASK-15011's Step 5a cycle 2.
- **If TASK-15051 is cut,** this row stays open, with the same upgrade.

**Re-scoped at TASK-15051's merge (2026-12-11; R-5a-151 item 1).** TASK-15051 rewrote the writer. The hand-off half of this row is done, and the cost moved to the re-derivation.
- **The hand-off is set-based now:**
  - one statement for all exports;
  - one for all active settlements;
  - one subject read covering every employee with a settlement;
  - one reset-month read per agreement, OK version and type;
  - the month selection in memory.
  - Its `shortcut(F14)` is retired.
- **What still holds the lock:** the re-derivation, one covered employee at a time. Each takes its users row, its absence rows, and about thirty statements per re-derived booking day (F12's per-day class: the profile, three configuration layers, the customs, the agreement and entitlement reads, and the apply writes). All of it runs under the exclusive pay-inputs lock.
- **Measured** (TASK-15051's report; a throwaway PostgreSQL 16 cluster, wall clock per HTTP write; statement counts from the server log or `pg_stat_statements`):
  - demo world, STYX1, 1,925 covered employees, no booking on the custom's days: create 1,464 ms; withdraw, reinstate and void 1.0-1.3 s; a single-date closure 983 ms;
  - a constructed case, 3,251 covered employees with 6,459 booking days re-derived: create **59.8 s** (196,866 statements); withdraw 26.0 s; reinstate, void and a closure about 2.4 s each.
- **The threshold.** At about 9 ms per re-derived booking day, one write passes 30 s at about **3,000 re-derived booking days**. Every pay-input writer waiting behind it then fails (F9's cliff, `PayInputsLock.cs:44-46`). The demo world's largest organisation stays under it: about 19 s even if all 1,925 covered employees had booked the day.
- **Disposition: registered, revisit. Medium** (R-5a-151 item 1, on Fable's Step 5a cycle-1 WARNING that the first marker said only "when measured as a problem").
  - The `shortcut(F14)` comment at the re-derivation loop (`CustomaryDayEndpoints.cs`, `RederiveAndListAsync`) points here, with the numeric trigger.
  - **Upgrade before one write can re-derive about 3,000 booking days, or with F12's upgrade.** The candidate is a set-based read of the covered employees holding a quota row on the custom's days, so employees with no booking cost nothing, plus F12's reuse of the per-day configuration.
  - Its cousins: F9 (the cliff itself), F12 (the per-day reads) and F13 (the employee locks the same write holds).

## F15 — the holiday calendar's per-call rebuild in the monthly core (S150, recorded 2026-12-03)

**What it is.** `DanishCalendar.IsHoliday` rebuilds the year's holiday set (Easter and its offsets) on every call. The monthly core calls it once per evaluated weekday, plus once per day that holds an absence or a customary day, plus one or two per credited custom: about 22 calls for a plain month and 27 for a month with two absence days and one custom (TASK-15030's report).

**Size.** Measured by TASK-15030 with a Release scratch program (5,000,000 `IsHoliday` calls; the best of 5 runs of 10,000 core evaluations):
- one call costs about **242 ns** and allocates **640 B**; a precomputed lookup costs about 4.2 ns;
- the core costs about **11.2 µs** per employee-month for a plain month and **14.9 µs** for a typical one, and `IsHoliday` is about **45 %** of that, with about 140 to 170 MB of garbage per 10,000 evaluations.

**Disposition: registered, revisit.** It is about half the core's time but small against the one HTTP round trip payroll makes per employee-month, so it is not fixed in S150. Upgrade: cache each year's holiday set (or precompute a lookup) inside the calendar, keeping `DanishCalendar` the one holiday authority; take it when a bulk recalculation (a whole organisation's months) is timed and the core shows in the profile.

## F16 — the year overview's employment-record read per working day (S155, recorded 2026-12-24)

**What it is.** `DailyNormCalculator.ComputeRangeAsync` asks for the employment record day by day. A year has about 255
working days, and each read makes two database commands.

**Size.** Measured by `YearOverviewDifferenceReadsTests` on a private PostgreSQL 16: 256 reads and 680 commands for a whole
year, the same with 1 and with 60 days of absence. S155's own calculation reads the records in three commands
(`DatedRecordTimeline`) and adds none per day. The time was not measured apart; F10 has the page's time.

**Disposition: registered, revisit.** Upgrade: let the norm loop take its records from the same timeline; the page then makes
about 170 commands. The test's limits of 256 and 680 go down with it.

## F17 — the list of vacation debts (S159, recorded 2026-12-25)

One organisation, 2,000 people, one finished year each, 20 with a debt; median of five reads on a private PostgreSQL 16.
Limit: 2 seconds (`VacationDebtTimingTests`).

| Version | Time |
|---|---|
| Every year with vacation taken is worked out in full | 9,325 ms |
| Years where nothing can be owed are set aside first | 147 ms |

**How.** Somebody who took no more than they would have earned with the lowest yearly quota of any agreement, plus the
days brought in, owes nothing. The rule itself is not written twice. A year with a decision is never set aside.

**It can come back.** Every vacation quota is 25 days today. One agreement with a much lower quota makes the shortcut set
almost nobody aside, and the timing test seeds its own rows, so it would not notice. One person's year overview became 3 to
20 ms slower; its command limit is 681 now (one read for the debts).

## Standing convention

Any future performance analysis is written HERE as it is produced, with each finding carrying a
one-line description at minimum. A finding that exists only as an identifier in a sprint log is a
finding that will be lost.
