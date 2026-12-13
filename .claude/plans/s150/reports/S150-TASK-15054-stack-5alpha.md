*Saved verbatim by the Orchestrator on 2026-12-13, from the `constraint-validator` agent's final message (on `50565d6c..384b7cb5`). Both FLAGs concern deviations R-D70 had already accepted by name (the helper `BalanceEndpoints.FlexOutcomeOf`; the comment-only edits).*

**Summary.** The stack stays inside its declared scope, and all nine checks pass. It adds a nested `flexOutcome` to the balance summary and to each team-overview row, with a single mapping helper and four new columns in one SQL statement. Two FLAGs go to the Orchestrator, both about declared deviations. I changed and ran nothing.

## FAIL
None.

## FLAG
1. **Deviation 4: `BalanceEndpoints.FlexOutcomeOf` (`src/Backend/StatsTid.Backend.Api/Endpoints/BalanceEndpoints.cs`, new `internal static` method near line 1478).**
   - It sits outside the summary handler's body, and no ruling names it. R-D63 and R-D69 grant "the summary's flex block and response".
   - It is a pure mapping with no authorisation or behaviour of its own. `ApprovalEndpoints.cs` calls it at about line 1543 so the two screens cannot drift apart (PAT-012).
   - I judge it within the intent of the grant, but no ruling covers it. It needs an explicit acceptance.
2. **Deviation 5: comment-only edits in `ApprovalResponses.cs` (the `NormExpected` note near lines 154-159 and the field-count remark) and in `ApprovalEndpoints.cs` (the `(2f)` remark near lines 1289-1294, the state remark, the row-count remark).**
   - The `ApprovalResponses.cs` file is in the grant. The `(2f)`, state and row-count remarks are inside the flex read and the row, so they are covered.
   - The `NormExpected` note is not in the flex code. It restates the norm as the per-day norm (the W2d-9 and TASK-15050 territory).
   - W2d-9 struck contract 6's remark duty only for `BalanceEndpoints.cs:164-173` and `ApprovalEndpoints.cs:1343-1354` and `:1398-1400`. No ruling names the `ApprovalResponses.cs` `NormExpected` note.
   - The note was false after TASK-15050, so PAT-032 supports the edit. It is comment-only and the file is in the grant, so it is low risk. It still needs explicit acceptance.
3. **R-D69's `(2h1)` grant.**
   - The log message text changed (`ApprovalEndpoints.cs` near line 1381), with the placeholders `{Year}`, `{Month}` and `{RosterCount}` unchanged. This is the one granted non-comment line, and it is as ruled.
   - The `(2h1)` remark was rewritten, as granted.
   - No other non-comment line changed outside the flex read, the row, the response records and the new helper.

## PASS
1. **No RuleEngine or Payroll code.** The diff has no match for `StatsTid.RuleEngine` or `StatsTid.Payroll`. The new `FlexLedgerReadRepository.cs` text says it "does not reference payroll's code" and only reads the `payroll_export_records` table read-only (ADR-034 D4).
2. **Nothing in `src/RuleEngine` changed.**
3. **No hardcoded URLs.** The grep found none in the diff.
4. **No new `DomainEventBase` subclass.** `EventSerializer._eventTypeMap` is untouched.
5. **Authorisation unchanged.**
   - The diff adds no `MapGet`, `MapPost`, `MapPut` or `MapDelete`.
   - `BalanceEndpoints.cs` shows `}).RequireAuthorization("EmployeeOrAbove")` only as unchanged context, after the added `FlexOutcome: flexOutcome` argument.
   - The added comment in `BalanceEndpoints.cs` says the checks are decided before the read, and no check line changed.
   - In `ApprovalEndpoints.cs` the withholding condition is the same `submittedToManager && recordedFlex is not null` that gates `FlexBalance`.
6. **No JWT claim serialisation touched.**
7. **Scope, commit by commit.**
   - `83b94355` (Opus) touches exactly the five granted files: `FlexLedgerReadRepository.cs`, `BalanceEndpoints.cs`, `ApprovalEndpoints.cs`, `Contracts/BalanceResponses.cs` and `Contracts/ApprovalResponses.cs`. It touches no HR-facts file.
   - `384b7cb5` (Sonnet) touches only files under `tests/`:
     - `Approval/SiblingReadMonthGateTests.cs`
     - `Approval/TeamOverviewAggregateTests.cs`
     - `Balance/FlexOutcomeSummaryTests.cs`
     - `Contracts/S120BalanceSpecRuntimeTests.cs`
     - `TestSupport/FlexLedgerSeed.cs`
     - `TestSupport/FlexOutcomeAssert.cs`
8. **No `.FindFirst()`.** The grep found none.
9. **No `shortcut` markers.** The grep found none.

## Reporting items
- **Co-Authored-By trailers.** `83b94355` has Claude Opus 5.5 and `384b7cb5` has Claude Sonnet 5.5, as expected.
- **Frozen files.** None changed: no golden file, `99-demo-seed.sql`, `DrawFingerprintTests.cs`, project file, `Directory.Build.props`, `openapi.json` or `api-types.ts`. The grep over the name list matched nothing.
- **Local-cluster shim.** No `LocalPgShim.cs` or Testcontainers redirect is in the diff, and no `:5432` hard-coding was added in tests.
- **Lock census.** The diff adds no lock lines, so it still counts 21 exclusive and 3 shared.

## Observed, not in checklist
- The repository's new SQL is parameterised. The `CASE WHEN flex_exit_kind = 'LEAVER' THEN NULL` expression nulls the leaver's exit date inside the query for every caller (W2d-14, ADR-040 D7), which fits the ruling.
- `FlexOutcome` is an optional last parameter on both response records, so existing constructions compile, as R-D69 required.
- `FlexLedgerSeed.cs` and `S120BalanceSpecRuntimeTests.cs` are existing test files that `384b7cb5` modified. They are in `tests/**`, so within scope. The Reviewer may want to confirm that the edit to `S120BalanceSpecRuntimeTests.cs` (7 lines) only adapts a contract and weakens no assertion.
- `NpgsqlCommand` appears only in the new test code under `tests/`, which is fine.

## Brief contradictions
None. The brief's file list and ruling references match the tree.

Report files, all under `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s150\`: `TASK-15054.md`, `TASK-15054-T.md` and `reports\TASK-15054-report.md`. The diff is in the worktree `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2d-15054`.