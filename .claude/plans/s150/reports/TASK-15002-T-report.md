# TASK-15002-T report (test-qa; branch `s150-15002-t`, tip `059b7384`, three commits on TASK-15002's `d9e39ceb`; worktree `.claude/worktrees/agent-a55b7d1787468c26e`) — Orchestrator's faithful condensation; the full text is in the agent transcript

## Facts
**Non-Docker Unit (run locally, kind N): `PayrollAbsenceRequestTests.cs`, R-D1's pin.**
- `AbsenceCall_CarriesTheSegmentsConfigAndEntries`: HK 37 h, `normModel` sent as a JSON number (ruling 15), entries for the 22 weekdays of March 2026 at 7.4 h. Red if payroll drops `config` or `entries`, or writes the config with string enums.
- `AbsenceCall_MonthWithNoWork_StillSendsConfigAndAnEmptyEntriesList`.
- `ClipListOnTheTimelineAnswer_ReachesTheResult`: the result carries exactly (2026-03-03, VACATION, 7.4, 0).
- `NoClips_TheResultCarriesNoList_AbsentFromItsJson`: an absent list and an empty list both leave the result's list null, and the JSON has no key.
- Harness changes: `RecordingRuleEngine.Call` gains `Body`, and `TimelineSuccess` takes a `clippedAbsences` argument (`EmploymentWindowPcsFixture.cs`).

**Non-Docker Unit (kind N): `S150ExportEventsStoredReadTests.cs`** (assigned item 3). Hand-written pre-S150 literals of `PayrollExportGenerated` and `RetroactiveCorrectionRequested` read `ClippedAbsences == null`, and their other members read as written.

**Docker Regression (written, CI-pending):**
- **`Qual284RegisterExampleTests.PayrollHalf_SqlSeeded_ClosesZero`** (Theory ×3: vacation, sick, unpaid leave). The 35 h HK config is in force from 1 June 2026, 22 rows at 7.4 h are stored by SQL, and May's ledger closes at 10.00.
  - Hand derivation: planned day 7.00, room 7.00, each row allocated 7.00.
  - Expected: `ABSENCE_CALC` is 22 lines of 7.00 h (154.00 h in all), opening and closing flex both 10.00, and the clip list is 22 × (date, type, 7.4, 7.0).
  - Fails on master (corrected at Step 5a c1, 2026-12-01; the original line said "closing 18.80"):
    - At `784d8a39` payroll sends the absence call neither member, so the pay lines are the stored hours, 22 × 7.4 = 162.80 h. A request with only one member is refused.
    - Flex is already bounded there (TASK-15000), so closing already equals opening. That assertion is a control, not a red.
    - Only the 7.00 h per line, the 154.00 total and the clip-list assertion fail.
- **`Qual284RegisterExampleTests.PayrollHalf_BothEventsCarryTheClipList`** (N): `PayrollExportGenerated`, and `RetroactiveCorrectionRequested` after `/recalculate`, both carry the 22 rows.
- **`Qual284ZeroUseTests.PayrollHalf_Sick37Vacation37_Planned37_NoVacationLine_Named`** (F): the norm is cut to 18.5 h by SQL, so planned is 3.7 h.
  - Expected: the only absence line is SICK_DAY 3.7, with no VACATION line. The clip list is exactly (10 Jun, VACATION, 3.7, 0), and closing equals opening.
- **`Qual284PayrollFixture.cs`**: an abstract base on `DatedPayrollFixture` (SQL config seed, absence insert, June employee and ledger, event read), which TASK-15006 can reuse.
- **`ReplayFrozenInputsTests.Replay_V3ManifestUnderV4Engine_RefusesReplayEvaluationModelChanged`** (kind R): it records under v3, replays under v4, and expects `replay-evaluation-model-changed`.

**Smoke (CI-only):** `PayrollCalcAuditSmokeTests` seeds one VACATION row stored at 8.0 h on emp001 (AC, 10 Mar 2026). It expects one `ABSENCE_CALC` line of 7.4 h and `clippedAbsences` = (2026-03-10, VACATION, 8.0, 7.4). This proves the composed `/calculate-and-export` → `/evaluate-absence` hop.

## The fake check
- Every Unit fake answers the new payload; Unit is green.
- The Docker fakes return fixed answers whatever the body. The exception is `EmploymentWindowPayrollTests`, handled in item 1.
- Real-engine Docker facts with stored absences put them on days without work, so allocated equals stored.

## Assigned items
1. **`EmploymentWindowPayrollTests`.** The vacations were moved off worked days by removing 8 and 22 April from the fact's entries. On a day with no work, the real engine allocates the stored hours (7.4, and 5.92 on the 0.8 side), so the stub's answer is exactly the real rule's. The stub was kept rather than copying the engine's arithmetic into it. The remarks were made true, and the expected values are unchanged. CI-pending.
2. **(a)** `EngineConfigRequiredTests`'s comment and class summary are corrected: the config is optional, and the neither-member 200 stays. **(b)** `EvaluateAbsenceAllocationRouteTests` names M-8 on the route fact and in the class summary.
3. Done (`S150ExportEventsStoredReadTests`).
4. **G1-R:** nothing moved; the golden diff is empty.

## Mutation evidence
Run in a detached worktree at `03e0a9b8`, restored, removed and pruned.

| Mutation | Red |
|---|---|
| Absence payload drops `entries` (`PeriodCalculationService.cs:5040`) | both request facts (KeyNotFound on `entries`) |
| Absence call written with `JsonOptions` | `AbsenceCall_CarriesTheSegmentsConfigAndEntries` (normModel Expected: Number) |
| The result's `ClippedAbsences = null` (`:1751`) | `ClipListOnTheTimelineAnswer_ReachesTheResult` |
| Empty list not normalised to null | `NoClips_...(engineSendsAnEmptyList: True)` |
| Both events' `ClippedAbsences` default to an empty list | both `S150ExportEventsStoredReadTests` facts |

Expected Docker reds:
- the register ×3, zero-use and events facts, if payroll drops `entries` or `config`;
- the events fact, if either service leaves the list unset;
- zero-use, under engine M-5;
- the v3 replay fact, under MD-34.

## Measured
- **Build:** 0 errors, 146 warnings (`--no-incremental`).
- **Suites:** Unit 1909/1909 (+7), DemoSeed 180/180, Regression `Category!=Docker` 185/185.
- **Diffs:** the golden check and the `src` diff against `d9e39ceb` are both empty.

## Brief contradictions
- **The id M-8 is two things.** The plan's mutation list gives M-8 to 15003-T's "quota gate applied to a re-derived rise". The 15000-T fix-up and the Orchestrator's item 2b use M-8 for the `ProfileConfig` pass-through at `RuleRegistry.cs:391`. Tell them apart before CI-M0 reads "M-8".
- **G1 covers serialization only,** and no existing test showed payroll writing the list into either event. Hence the Docker events fact.

## Declared deviations
- The register config is a SQL-inserted dated row (an archive plus an ACTIVE copy), not an admin-route publish. The brief says all are seeded by SQL.
- `PayrollHalf_BothEventsCarryTheClipList` was added beyond the two named facts.

## Not built / not checked
- Docker and Smoke facts not run: CI-pending.
- Not verified that the real engine accepts an 18.5 h norm against HK's unchanged overtime thresholds.
- The `/recalculate` response and the audit rows do not carry the clip list (TASK-15002's open items).

## Found, not fixed
- `tests/StatsTid.Tests.Unit/Rules/RestPeriodNotCheckedTests.cs:294` still cites `EvaluationModelMarkerTests.Timeline_EvaluationModel_IsWeeklyTimelineV3`; the fact is now named `...V4`.
- The two request-member facts fail by `KeyNotFoundException` when `entries` is missing, not by a named assertion.

## Shortcuts taken
None.
