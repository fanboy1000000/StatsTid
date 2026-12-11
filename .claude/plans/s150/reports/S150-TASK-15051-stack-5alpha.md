*Saved verbatim by the Orchestrator on 2026-12-11, from the `constraint-validator` agent's final message (on `3f166866..5bf1c3fd`).*

The stack passes all nine checks. There are no FAIL items, and three FLAGs need an Orchestrator decision. Nothing changed that shouldn't have, and no local-cluster shim was committed.

## FAIL

None.

## FLAG, for the Orchestrator

1. **Deviation 1, the `ReadExportedMonthSpanAsync` removal.**
   - **What changed:** the helper and its SQL constant `SelectExportedMonthSpanSql` were replaced in `src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs` (diff hunks `@@ -1200`, `@@ -2545`).
   - **Against the ruling:** W2d-5 names this helper among those a change must not touch ("a helper another writer calls").
   - **What the code shows:** at the base `3f166866` it has exactly one call site, `HrBackdateWorklistRepository.cs:2196`, inside the customs hand-off. The replacement `ReadExportedMonthsOfAsync` takes over that read, so it was customs-only. I recommend accepting the removal. It is substantively inside the grant, but the ruling's premise was wrong (see Brief contradictions).
   - **Untouched:** `SelectExportedMonthsAsync` (base `:1440`), `ReadActiveSettlementsAsync` and `GetCoveredEmployeesAsync` keep their bodies. Only a remark at `:1465` changed on the first.
   - **Added:** the new helpers `ReadActiveSettlementsOfAsync`, `ReadSubjectsOfAsync` and the three set-based SQL constants. They are new private set-based reads, which W2d-5 allows.

2. **Deviation 2, remark-only hunks in `HrBackdateWorklistRepository.cs`.** The hunks at `:223-232`, `:275-281` and `:1465` change comments only. No ruling grants them; W2d-5 names methods, not remarks. They are accurate and harmless, but they sit outside the granted methods. Accept or reject by the Orchestrator's reading of "remark-only".

3. **Deviation 4, `ApprovalEndpoints.cs` adapters (`:308`, `:331`, `:1808`, `:1858`, `:2336`).**
   - **What changed:** `CustomaryDayRepository customaryDayRepo` became `CustomOfTheDay customOfTheDay` plus `DailyNormCalculator dailyNormCalculator`, and the same change is made in `SendCommandServices`.
   - **Why it is needed:** W2d-16 and C-1 require the send check to call `CustomOfTheDay`, and `ValueOn` needs the day's configuration, so the services must be injected.
   - **Authorisation and routes:** no `MapGet`, `MapPost`, `MapPut` or `MapDelete` line changed, and no `RequireAuthorization` line was removed or altered.
   - **Verdict:** a necessary consequence of W2d-16, not literally ruled. I recommend accepting.

Deviations 3, 5, 6, 7, 8 and 9 are behaviour and gate notes, not scope questions. They are for the Reviewer.

## PASS, with citations

1. **No RuleEngine imports in `src/Backend`, `src/Integrations` or `src/Infrastructure`.** The added lines of `git diff 3f166866..5bf1c3fd -- src` contain no `RuleEngine`.
2. **No database types in `src/RuleEngine`.** The diff has no `src/RuleEngine` file. The only `NpgsqlCommand` additions are in `HrBackdateWorklistRepository.cs` (Infrastructure), at diff lines 1384, 1410, 1434 and 1469.
3. **No hardcoded service URLs.** The added `src` lines contain no `localhost` or `rule-engine`.
4. **No new `DomainEventBase` subclass.** The added `src` lines contain none.
5. **No new routes, and no existing route's authorisation changed.** The diff adds no `Map*` line and removes none, and it removes no `RequireAuthorization`. `ConfigEndpoints.cs` gains `CustomaryDayRepository customsRepo` and a 400 refusal inside the existing profile PUT. `CustomaryDayEndpoints.cs` changes handler bodies only.
6. **No JWT claim serialisation touched.** The anonymous types in the diff are the 400 response bodies, for example in `ConfigEndpoints.cs`. They are not claims.
7. **Scope, commit by commit.**
   - `9a984ca9` (Opus) touches `QuotaUseDeriver.cs`, `HrBackdateWorklistRepository.cs` and `LocalAgreementProfileRepository.cs`. These are exactly the three W2d-5 grants. `CustomaryDayRepository.cs` is untouched.
   - `cc602a52` (Opus) touches `ApprovalEndpoints.cs`, `ConfigEndpoints.cs` and `CustomaryDayEndpoints.cs`. All three are in the "Shared files you touch" table (`TASK-15051.md` about `:287`).
   - The other 13 commits (the 7 TASK-15051-T commits plus the c1 and c2 fix commits) touch only paths under `tests/`. I listed each commit's files with `--name-only` and filtered out `tests/`; the result was empty for every one.
   - The `LocalAgreementProfileRepository.cs` change is +33 lines. It is a single read-only addition, per the diffstat.
8. **No `.FindFirst()` on `scopes`.** The added `src` lines contain none.
9. **Every `shortcut` marker has a valid tag.**
   - `ApprovalEndpoints.cs`, diff line 113: `shortcut(QUAL-BF-017):`, the restated marker per W2d-16.
   - `CustomaryDayEndpoints.cs:592`: `shortcut(F13):`.
   - `CustomaryDayEndpoints.cs:706`: `shortcut(pending):`, the known one.
   - The only other mention is in a test `<c>shortcut(QUAL-BF-013)</c>` doc remark (diff line 3500), which is not a comment-marker form.

**Co-Authored-By trailers.**
- `9a984ca9` and `cc602a52` carry `Claude Opus 5.5 <noreply@anthropic.com>`.
- All 13 test commits carry `Claude Sonnet 5.5 <noreply@anthropic.com>`.
- This is as expected.

**Files that should not change.**
- No golden file, `docker/postgres/99-demo-seed.sql`, `DrawFingerprintTests.cs`, project file, `Directory.Build.props` or `.sln` is in the diff. My filter of the changed-file list returned nothing.

**Untracked shim.**
- No `LocalPgShim.cs` or Testcontainers redirect is in the changed-file list. The 21 files are the 6 `src` files plus the `tests/` files in the diffstat.

## Observed, not in checklist

- The TASK-15051 report's "found, not fixed" items remain stale and outside this diff:
  - `src/SharedKernel/StatsTid.SharedKernel/Calendar/CustomaryDayHours.cs:33-37`;
  - `frontend/src/hooks/useSkema.ts:1263-1267`;
  - ADR-043 `:472` and `:495`;
  - the class remark at `HrBackdateWorklistRepository.cs:1140-1142`.
- The report notes that NU1903 on `Microsoft.Bcl.Cryptography` 10.0.2 breaks a plain restore on master too, so the gate ran with `-p:WarningsNotAsErrors=NU1903`.

## Brief contradictions

- **Checklist-adjacent premise, W2d-5.** It lists `ReadExportedMonthSpanAsync` as a helper "another writer calls". At base `3f166866` its only caller is `HrBackdateWorklistRepository.cs:2196`, inside `WriteForCustomaryDayChangeAsync`, so no other writer calls it. TASK-15051's report deviation 1 says "it was dead". It was in fact customs-only and live, so the report's wording is imprecise too.
- Checklist item 9 says `shortcut(pending)` is at `CustomaryDayEndpoints.cs:706`. That matches. I found no other mismatch.