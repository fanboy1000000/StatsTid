TASK-15071-T-REPORT

**In plain terms.** HR's follow-up list ("Opfølgning") now has pins that match the new rule: a change lists only the exported months its own dates fall in, a reopen lists nothing, and no row is blocked. The weekly norm keeps its Monday rule; the other three central fields may change on any weekday.

Commit `a6b55408` on `worktree-agent-aedc89624cee97f77`, on top of `952174d9`. Tests only, nothing merged. The local-cluster shim was never committed (both shim files reverted, `git status` clean).

## First action
- `git log` at start showed `952174d9`, then `f31d9397`.
- `git merge-base HEAD master` is `f31d9397`. `git diff --stat f31d9397 master -- src tests frontend docker tools` is empty.
- No anchor moved. TASK-15071 changed only `BackdateWorklistDerivationTests.cs` in tests: 92 deletions, no additions, no changed value.

## Gate
- **Build:** 0 errors, 145 warnings (baseline).
- **Unit:** 2548 of 2548 pass. 2551 at the TASK-15071 tip, minus 3. All 15 reds from TASK-15071's report are fixed.
- **DemoSeed:** 203 of 203.
- **Regression `Category!=Docker`:** 220 of 220.
- **GOLDEN-CHECK:** empty.
- **Scope check:** `git diff --stat 952174d9 HEAD -- src docker tools frontend docs` is empty. `WeeklyContext\b` appears in `src` only in `WeeklyContext.cs`, and in `tests` only in `WeeklyContextTests.cs`.
- **My own retire terms:** `SettlingMondayAfter`, the reopen kind in both spellings, `NextMonthReachOfReopen` and `RecalcBlockedAgreementMidWeek` have no hit in `tests` or `src`.
- **Lock census:** 23 exclusive, 3 shared (static, unchanged; `PayInputsLockCensusTests` ran green on the cluster).

## Local PostgreSQL 16 evidence (CI-W3 is the run of record)
Cluster on port 55660, fresh databases per fact. I stopped and deleted the cluster afterwards, which removed all 299 databases. I excluded no class of mine; none names `:5432`.

**At my tip, all green (122 Docker facts, Failed 0):**

| Class | Passed |
|---|---|
| `HrBackdateWorklistRepositoryTests` | 22 |
| `BackdateWorklistEndpointTests` | 11 |
| `ConfigPublishHandOffTests` | 10 |
| `EmploymentWindowHandOffTests` | 12 |
| `ReopenFlagsNextMonthTests` | 1 |
| `WorklistResidualBlockTests` | 4 |
| `ConfigDateValidationTests` | 4 |
| `CustomaryDayWorklistTests` | 8 |
| `CustomaryDayWorklistAheadTests` | 2 |
| `CustomaryDayWorklistNarrowingTests` | 7 |
| `CustomaryDaySettledYearReportTests` | 1 |
| `ProfileCloseHandOffTests` | 1 |
| `ProfileRecreateHandOffTests` | 1 |
| `SkemaCellClearPayrollTests` | 4 |
| `PayInputsLockCensusTests` | 34 |

**Red on `f31d9397`** (a detached worktree with my test files and the same shim, no `src` changes):
- **Unit:** 15 of 108 red.
- **Docker:** 19 red: 16 in the first batch and 3 in the second; the other 41 passed.
  - The 16 are `Get_WithEmployeeId…`, the ladder, the role-gate, HANDLED_MANUALLY and mixed-role endpoint facts, the two new repository resolve facts, `AppendOnOpenRow`, the two reach facts, the three config-publish facts, `WorklistResidualBlockTests` (WR2), `ReopenFlagsNextMonthTests` and the start-date fact.
  - The 3 are the two `Custom31March_*` facts and the `ConfigDateValidationTests` arm 2.
  - Each failed for its named reason, for example `Collection: ["QUAL-209"]`, `Expected: 2, Actual: 3`, and the reopen's October row.
  - `Resolve_ExportedMonth_TriggerOnFirstOfMonth…` and `SkemaCellClearPayrollTests` stayed green (R, as labelled).

## Task-local mutations
Each was applied in a detached worktree at `a6b55408` and reverted by `git checkout`. They are my own `15071-T/L-n` ids, not the plan's `M-` ids. None of my facts names a type the sprint creates, so the base red is the F proof; the mutations are extra.

| Id | Change | Facts red |
|---|---|---|
| `L-1` | Bounded reach widened to the Monday after its last week, in the dated-write selection, the customs selection and the examination start | 8 exactly: `…Tue29Sep_BoundedAt1Oct_FlagsSeptemberOnly`, `…SelectsMonthsIntersectingInterval…`, `Ok24Publish…`, `PositionMatchEndsTuesday31March…`, `OrganisationMatchEndsTuesday31March…`, both `Custom31March_*`, the start-date June and July fact |
| `L-3` | Agreement arm blocks a non-Monday with `QUAL-209` (a simplified form) | 19 Unit; 9 Docker: the 3 repository facts, 1 `WorklistResidualBlockTests`, 5 endpoint facts |
| `L-4` / `L-5` / `L-6` | `HasOvertime` / `HasMerarbejde` / `NormModel` back on the Monday list | arm 2 of the `ConfigDateValidationTests` fact red each time, naming that field |

Sample assertion failures:
- **`L-1`:** `Expected: [Tuple (2026, 9)] / Actual: [Tuple (2026, 9), Tuple (2026, 10)]`.
- **`L-4`:** `publish … expected 200, got 400: … "field":"HasOvertime","code":"NOT_MONDAY_ALIGNED"`.

No `L-2` ("reopen lands the next month's row again") was built. The reopen fact is F on the base, and its docstring claims no mutation.

## AC-3.5, clause by clause
1. **A dated write lists only its own months:**
   - `HrBackdateWorklistRepositoryTests.WriteForExportedMonths_BackdateTue29Sep_BoundedAt1Oct_FlagsSeptemberOnly`
   - `…SelectsMonthsIntersectingInterval_OneRowPerMonth_BaselineHashPerRow`
   - `ConfigPublishHandOffTests.Ok24PublishMonday5January2026_ListsJanuaryToMarch_NotAprilNorMay`
   - `…PositionMatchEndsTuesday31March_AprilNotListed`
   - `…OrganisationMatchEndsTuesday31March_AprilNotListed`
2. **A customary day:**
   - `CustomaryDayWorklistTests.Custom31March_OnlyAprilExported_ListsNothing_TheDayIsMarchs`
   - `…Custom31March_MarchAndAprilExported_ListsMarchOnly_WithTheDayAsEffectiveFrom`
   - Kept R: `CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn`
3. **A start date set from none:**
   - `EmploymentWindowHandOffTests.StartSetFromNoneToTue30Jun2026_JuneAndJulyExported_ListsJuneOnly_EffectiveFromMon1June`
   - Kept R: `StartSetFromNoneToMon15Jun2026_JuneExported_ListsJune_EffectiveFromMon1June`
   - The open-ended reach (R-5a-80) is kept R: `WriteForExportedMonths_OpenEnded_*`.
4. **A reopen writes no row:** `ReopenFlagsNextMonthTests.Reopen_ApprovedNotExportedSeptember_OctoberAndNovemberExported_WritesNoWorklistRow`. It checks 200, `DRAFT` and one `PeriodReopened` event.
5. **No row is blocked (Unit):**
   - `BackdateWorklistResidualDerivationTests`: `AgreementChange_MidWeekInsideMonth_`, `AgreementChange_Tue8September2026_OnSeptembersRow_`, `AgreementChange_WeekdayFirst_`, `AgreementChange_Tue29September_OnOctobersRow_`, `AgreementChange_AnyDate_` (the `…DerivesNoBlock` family)
   - `BackdateWorklistDerivationTests.RecalcBlockedByForTrigger_April2026_KindByDateMatrix` and `RecalcBlockedBy_Row_EveryKindOnMidWeekDays_Empty`
   - `WorklistTriggerKindsTests.ConfigPublished_KnownAndDerivesNoBlock` and `KnownKinds_AreExactlyTheTen_AndEachDerivesNoBlock`
6. **No row is blocked (Docker):**
   - `HrBackdateWorklistRepositoryTests.Resolve_Recalculated_OnAMidWeekAgreementChangeRow_Succeeds_StampsAnEmptyBlockSet`, `Resolve_HandledManually_OnAMidWeekAgreementChangeRow_StampsAnEmptyBlockSet` and `WriteForExportedMonths_AppendOnOpenRow_…`
   - `WorklistResidualBlockTests.Resolve_Recalculated_MidWeekAgreementChange_GlobalAdmin200_StampsAnEmptyBlockList`
   - Five `BackdateWorklistEndpointTests` facts: the typed-row `Get_…`, the If-Match ladder, the RECALCULATED role-gate fact (leg 4 is now 200), HANDLED_MANUALLY, and mixed-role.
7. **The Monday rule:** `ConfigDateValidationTests.MidWeekDate_WeeklyNormRefusedWithNearestMondays_RegimeFieldsAccepted`. Arm 1 (`WeeklyNormHours`, `NOT_MONDAY_ALIGNED`, Mondays 9 and 16 November) stays refused. Arm 2 now publishes `HasOvertime`, `HasMerarbejde` and `NormModel` on Wednesday 11 November.

## Renames (old → new)
- `…CustomaryDayWorklistTests.BoundaryWeek_31March_IsPaidByApril_ListsAprilWithTheDayAsEffectiveFrom` → the two `Custom31March_*` facts above. Its `15011-T/L-11` and `L-12` lose their target, and the docstring says so.
- `EmploymentWindowHandOffTests.StartSetFromNoneToTue30Jun2026_JulyExported_ListsJuly_EffectiveFromMon29June` → the June-and-July fact above.
- `ConfigPublishHandOffTests.Ok24PublishMonday5January2026_ListsJanuaryToApril_NotMay` → `…ListsJanuaryToMarch_NotAprilNorMay`.
- `ConfigPublishHandOffTests.PositionMatchEndsSunday29March_AprilNotListed` → `PositionMatchEndsTuesday31March_AprilNotListed`.
- `ConfigPublishHandOffTests.OrganisationMatchEndsSunday29March_AprilNotListed` → `OrganisationMatchEndsTuesday31March_AprilNotListed`. Both re-pinned on a Tuesday 31 March end (move on 1 April), which is red on the base; the Sunday versions passed on any rule.
- `HrBackdateWorklistRepositoryTests.WriteForExportedMonths_BackdateTue29Sep_BoundedAt1Oct_FlagsSeptemberAndOctober` → `…FlagsSeptemberOnly`.
- `WorklistResidualBlockTests.Resolve_Recalculated_MidWeekAgreementChange_GlobalAdmin409_BlockedByResidual` → `…GlobalAdmin200_StampsAnEmptyBlockList`, built as the brief says.
- `BackdateWorklistEndpointTests.Resolve_ExportedMonth_AsRecalculated_Hr403_LocalAdmin403_GlobalAdmin409Blocked_ForeignHrStillScope403` → `…GlobalAdmin200_ForeignHrStillScope403`.
- `BackdateWorklistEndpointTests.Resolve_ExportedMonth_AsHandledManually_…_StampsBlockSet` → `…_StampsEmptyBlockSet`.
- `ReopenFlagsNextMonthTests.Reopen_…_OctoberAndNovemberExported_WritesOctoberOnly` → `…WritesNoWorklistRow`.
- `SkemaCellClearPayrollTests.ClearAfterPriorMonthReopen_NextMonthFlagged_ExportUntouched` → `ClearAfterReopen_NoWorklistRow_EarlierExportUntouched`. It is now R: August exported, September reopened, no worklist row, August's export snapshot untouched. Its old seeded state, an exported month over an unrecorded one, is unreachable under the ledger's order rule.
- `ConfigDateValidationTests.MidWeekDateForWeekReadField_RefusedWithNearestMondays` → the `MidWeekDate_…` fact above. I added an optional `normModel` parameter to `ConfigBody`.
- Also changed:
  - Each new mid-week arm has its own key (v1 dated Monday 2 November), so the predecessor is exactly v1 and arm 3 for 15072-T is undisturbed.
  - `ConfigPublishHandOffTests.TwoMatchingIntervals…`: only its docstring changed.
  - The R5(a) docstring now says September only.
  - `CustomaryDayWorklistTests.cs:322` now says `15011-T/L-30r`, which is the d86 comment-only fix.

## Retired, with the reason
- **Block-only facts ("no trigger kind derives a block after TASK-15071; the mechanism is removed by TASK-15092 (R-D91)"). Master line numbers (`f31d9397`), for TASK-15092-T's brief:**
  - `HrBackdateWorklistRepositoryTests.cs:838` `Resolve_Recalculated_OnBlockedRow_ThrowsRecalcBlocked_WritesNothing`
  - `HrBackdateWorklistRepositoryTests.cs:874` `…StaleVersion_ThrowsConcurrencyBeforeBlock`
  - `HrBackdateWorklistRepositoryTests.cs:902` `Resolve_HandledManually_OnBlockedRow_StampsBlockSetOnRowAndEvent`
  - `BackdateWorklistEndpointTests.cs:436` `Resolve_ExportedMonth_Blocked_AsRecalculated_StaleIfMatch_Is412_Not409`
  - `BackdateWorklistDerivationTests`, hollow once nothing can block:
    - `:93` `RecalcBlockedBy_Row_IsASet_SortedDistinct`
    - `:122` `…SettledYearRow_AlwaysEmpty_…`
    - `:405` `…FactoredOverload_EqualsRowOverload_…`
    - `:458` `…FactoredOverload_SettledYearKind_Empty_…`
  - Two further subjects:
    - `WorklistResidualBlockTests.Get_ContextDayAgreementChange_OnNextMonthsRow_RecalcBlockedByResidual` (`:165`; its premise, a context day on the next month's row, is gone).
    - `BackdateWorklistResidualDerivationTests`: `ResidualMatrix_AgreesWithTheSharedWeekPredicate` (`:88`, replaced by `AgreementChange_AnyDate_DerivesNoBlock`) and both `KnownDrift_QUAL210_*` facts (`:115`, `:139`; there is no week test left to disagree with payroll's).
  - Re-pinned on an unblocked row instead, as the ruling directs: the typed-row GET, the If-Match ladder, the role-gate and HANDLED_MANUALLY facts, and the mixed-role fact.
- **Week-rule-only guards:**
  - `HrBackdateWorklistRepositoryTests.WriteForExportedMonths_BackdateBoundedAtMonday28Sep_DoesNotFlagOctober` (`:1205`) guarded the widening's off-by-one. It stays green under `L-1`, so it caught nothing.
  - `ReopenFlagsNextMonthTests`, three facts: the one-row fact, the "October not exported" guard and the "May / June" guard.
- **W3-2 audit of TASK-15071's deletions.** Every `[A]` fact had the removed member as its only subject. None keeps a subject, so none is re-pinned:
  - `IsStrictlyInsideMonth_January2026_Fenceposts`
  - `SettlingMondayAfter_…`
  - both `NextMonthReachOfReopen_…`
  - The reach and reopen behaviour they stood for is pinned by the Docker facts above. The reach helpers are private to the repository, so there is no Unit-level pin.
  - TASK-15071 changed no expected value, name or date.

## Brief contradictions
1. **Fact 1c, July-only.**
   - **Claim:** a start date set from none to Tuesday 30 June 2026, with only July exported, lists July with `EffectiveFrom` 2026-07-01.
   - **Code:** TASK-15071 lists nothing, so the interval 1 July to 30 June is empty.
   - **Reasoning:** I think the code is right. Every July day is on or after 30 June, so none changes, and AC-3.5 says "only the months its own dates fall in". Per the brief I did not substitute the code's behaviour, so the July-only case is unpinned. Please settle it. If you confirm "nothing listed", add `…OnlyJulyExported_ListsNothing`, one line.
   - **What I pinned instead:** June and July both exported lists June only, `EffectiveFrom` 1 June. That red-on-base fact already shows July is not listed.
2. **The census** misses `ConfigPublishHandOffTests` (as R-D97 ruled), and `CreatedPersonBackdatedPayrollTests.cs:38` still says `QUAL-209`. Its docstring describes the old check in the past tense and is true, so I left it (not mine).
3. **`ReplayFrozenInputsTests.cs:426`** says "October's opening week, which is no longer read". That is true, so I left it.

## Declared deviations
- The two `ConfigPublish…EndsSunday29March` facts were re-pinned on Tuesday 31 March, not retired, so they have a red.
- The class and file name `ReopenFlagsNextMonthTests` is kept (named in the CI read list) although it now asserts the opposite. Say if you want it renamed.
- `CustomaryDayRederivationWorklistTests` is a file name, not a class. The classes inside (`…SettledYearReportTests`, `…NarrowingTests`) ran.

## Not built / not checked
- Every Docker fact is **CI-pending**; the cluster run is evidence only.
- No `L-2` mutation.
- I did not rename `ReopenFlagsNextMonthTests`.
- I did not touch `PriorMonthExportRaceTests.cs` or `ReplayFrozenInputsTests.cs`; neither holds a worklist assertion.
- Not run locally: classes that name `:5432`, and the other files from the broad census (payroll and rule files, owned by 15070-T, 15072-T and 15073-T).

## Found, not fixed
- `BackdateWorklistResponses.cs:48-49` (the Orchestrator's, at the merge).
- Block-mechanism asserts I re-pinned to `[]` or `{}`: `15092-T` must edit these again. They are `BackdateWorklistEndpointTests` (5 facts), `WorklistResidualBlockTests` (WR1, WR2), the two new repository resolve facts, `AppendOnOpenRow`, the Unit derivation facts and `WorklistTriggerKindsTests`.
- `BackdateWorklistDerivationTests.RecalcBlockedBy_FactoredOverload_AugustFenceposts_ProfileChange_NeverBlocks` keeps a dead `if (blocked)` branch naming `QUAL-149`; the mutation ids `MB-6p` and `M-4` in older docstrings are retired. I left both.
- `ConfigDateValidationTests`' arm 2 is one fact, so a regression in the first sub-arm hides the later ones. The three `L` mutations each reddened their own arm, so each arm is reachable.

## Shortcuts taken
None.
