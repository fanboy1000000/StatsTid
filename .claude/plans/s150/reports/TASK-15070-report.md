TASK-15070-REPORT

**In plain words.** Payroll used to settle overtime one Monday-to-Sunday week at a time ("F1"), so a month that began mid-week also paid the previous month's last few days. That forced three extra rules:
- an agreement change in the middle of a week was refused;
- a month could not be calculated until the previous month was approved;
- the export re-checked that approval under a database lock ("Do 7").

Since W2b the engine settles each calendar month on its own days, so this machinery had no job left. This task removes it from payroll. What stays:
- the flex ledger's own months-in-order refusals;
- the one day of hours payroll reads before each month. That day catches a night shift that starts on the last evening of the previous month and runs past midnight.

No pay line changes for a month that opens on a Monday. Both pinned demo months do, so PIN-1 should not move.

Committed `bcf9deca` on `worktree-agent-aee03c6af31aaf26b`. Not merged.

## First action, and anchors
- My worktree was at `5b557e1e`, behind local master `0bd46dfa`. I fast-forwarded to `0bd46dfa`.
- I checked every anchor the brief cites before editing. The brief's "at master" numbers were all right (`:4296-4305`, `:4455-4457`, `:4499-4689`, `:4969-5122`, `PayrollExportService.cs:335-345`/`:645-704`, `RetroactiveCorrectionService.cs:697-722`, and the others). The ledger row's older numbers (`:3753`, `:4448`, `:337`) were superseded by the brief, as it says.

## What changed (all paths under the repo root)
**Deleted (4 files):**
- `src/Integrations/StatsTid.Integrations.Payroll/Services/PriorMonthNotApprovedException.cs`
- `…/Services/PeriodNotCalculableException.cs`
- `…/Services/IPriorPeriodApprovalReader.cs`
- `…/Services/ApprovalPeriodPriorPeriodReader.cs`

**Code and remarks:**
- **`…/Services/PeriodCalculationService.cs`** (5,951 → 5,514 lines):
  - removed the approval reader's field, constructor parameter and assignment;
  - removed `PeriodCalculationOutcome.PriorMonthApprovalRequired` and `AdmittedCalculation.PriorMonthApproved`;
  - `AdmitAsync` now does the flex opening, then the hours read;
  - `DeriveEvaluationInputsAsync` builds no context pieces;
  - `HoursReadStart` (`:4249`) is now `periodStart.AddDays(-1)`;
  - removed `PlanHistories.SameAgreementCodeRowStarts` and its read loop; `ReadPlanHistoriesAsync`'s `afterExclusive` is now `periodStart.AddDays(-1)`;
  - deleted `EmployedContextDays`, `BuildContextPiecesAsync`, `ContextVersionDatesAsync`, `ApprovedStatus` (the only helper used solely by deleted code), `EnsureNoMidWeekAgreementChange`, `PriorMonthRequiringApproval` and `EnsurePriorMonthApprovedAsync`;
  - removed the two `NormPeriodWeeks` copies (`CopyWithLines`, `WithManifestId`);
  - rewrote the remarks (listed below).
- **`…/Services/PayrollExportService.cs`:** removed the Do 7 call, `AssertPriorMonthApprovedForShareAsync` and `PayrollExportContext.PriorMonthToRecheck`; made the lock-order remarks true.
- **`…/Services/RetroactiveCorrectionService.cs`:** removed the Sunday test from `NextPeriodToRecalculateAsync` (`:689`) and rewrote its remarks.
- **`…/Services/PayrollPlanRefusalProblem.cs`:** removed the week variant (`TryCreate(PeriodNotCalculableException)`, `MidWeekAgreementChangeSentence`, `Reason` and the constructor's `reason`). The planner variant is unchanged.
- **`…/Payroll/Program.cs`:** removed the reader registration, the two `PeriodNotCalculableException` catch arms, the three `PriorMonthNotApprovedException` arms, the `PriorMonthNotApproved(...)` helper and the `PriorMonthToRecheck` setter.
- **`src/SharedKernel/StatsTid.SharedKernel/Models/CalculationResult.cs`:** the member is gone. **`…/Segmentation/CalculationResultMerger.cs`:** its copy is gone (`:142`), and the remarks at `:91` and `:204` are fixed.
- **Comment lines only (W3-4):**
  - `IRecordedHoursReader.cs:8-16`, `ProjectionHoursReader.cs:64-70`, `IOrganisationHistoryReader.cs:29` (now points to `IRecordedHoursReader`), `HttpRuleClassificationProvider.cs:65-66` (16 rules, checked against `RuleRegistry`);
  - `PlanInputs.cs:43-47`, `:54`, `:82`, `SplitBehavior.cs:20`, `:32`, `MergeStrategy.cs:48`, `Span.cs:22`, `Events/RetroactiveCorrectionRequested.cs:51-56`, `:61-63`.

## The hours read and the history reads
- **Hours read:** starts on the day before the period's first day (W3-6). The method keeps its name.
- **History reads:** `afterExclusive = periodStart − 1`, so they read dates in `[periodStart, periodEnd]`.
- **Why the night shift still lands:**
  - The shift's row is filed on the previous month's last day, and the new read covers exactly that day.
  - The shift is split at midnight, and the after-midnight half is dated the 1st, which a piece covers.
  - The half before midnight is covered by no piece, so it is sent nowhere.
- **Verified by a reverted probe:** I changed `MonthEndCrossingTests`' October fact to expect a read from 30 Sep and no earlier entry. It passed, with 2.00 h on 1 Oct and 3.00 h conserved across both months. The file was then restored byte-identical. The Sunday-31-January fact passes unchanged.
- **No plan changes:** every consumer of the history dates (`BoundaryDetector`, `CandidateSegmentStarts`, `ReadLocalProfileActivationsAsync`, `ReadConfigVersionDatesAsync`) filters to `(periodStart, periodEnd]`.

## A new calculation's pieces, and a replay's
- **New calculation:** one piece per EMPLOYED segment, so nothing before the period.
- **Replay:** sends its manifest's frozen pieces exactly as recorded, including the context pieces of a manifest recorded before this change (ADR-016 D10). `ReplayAsync` still calls only `FrozenEvaluationInputs` and `EvaluateAsync`, never admission (R42).
- **The recheck:** both rechecks build their fresh inputs with `DeriveEvaluationInputsAsync`, which is now the only place in payroll that creates a `FrozenPiece`.
  - The export compares against its own request's `outcome.PlanInputs` (`PayInputsRecheckFor`).
  - The correction recalculates first, then compares against its own outcome (`RetroactiveCorrectionService.cs:355`, `:417`).
  - So both sides of `EnsurePayInputsUnchanged` come from the same code, and both lose the context pieces together.

## The refusals as built
- **An agreement change on any day:** the month is paid part by part, each part under its own wage-type key. Nothing refuses it any more.
- **A previous month that is employed and recorded but not approved:** the month calculates.
- **A previous month that is employed but has no record (after the ledger start):** `409 payroll-prior-month-not-recorded`. Before this change it answered `payroll-prior-month-not-approved`.
- **Unchanged:** `payroll-prior-month-stale`, and the planner's split 422.

## The export's lock order after the change (checked against Block C)
- **Order:** pay-inputs lock (shared, first) → `payroll-ledger-` → the flex and pay-inputs rechecks (reads) → this month's approval `FOR UPDATE` → the record. One row lock fewer than before.
- **Correction:** unchanged.
- **No inversion:** the export now holds only advisory locks and one approval row. A reopen takes the approval row, then does a plain read, and takes neither payroll advisory key. No `employee-` lock is involved.
- **Lock census:** unchanged at 31 lines (26 code sites: 23 exclusive and 3 shared, plus 5 doc mentions).

## The correction's next-period rule as built
- M+1 is named only when M+1's opening is stale and M+1 is exported. Stale means this correction changed M's closing, or M lost every employed day while holding a ledger record.
- The Sunday test is gone. The remarks at `RetroactiveCorrectionService.cs:123-132`, `:150`, `:469-476` and `:667-688`, the result's members and the event's members now say so.
- The event's members keep their shape; only their meaning narrows.

## `CalculationResult.NormPeriodWeeks`
- **Removed at:** `CalculationResult.cs:12`, `CalculationResultMerger.cs:142`, and PCS `:5176` (remark), `:5271`, `:5479`.
- **Old payloads still read:**
  - The payloads are the engine's answers, read by `JsonSerializer.Deserialize<CalculationResult>(…, JsonOptions)` at PCS `:5140` and `:5200`.
  - Nothing in `src` sets `UnmappedMemberHandling`, so an unknown member is ignored.
  - No event or table stores a `CalculationResult`. The Events folder names it only in one `cref`, and no event or `init.sql` column holds `RuleResults`. The engine no longer names the member at all.

## The remarks
- **The carry's anchors, re-anchored:** `:40-43`, `:742`, `:922-925`, `:1830-1841`, `:5324` (TASK-15030's "week by week", R-D60's set).
- **Also rewritten:** `:30-36`, `:48-66`, `:200`, `:215`, `:233`, `:253`, `:552` (an exception-message pointer), `:770`, `:897-918`, `:973-1011`, `:1355`, `:1415`, `:1430-1444`, `:1730-1766`, `:1855-1903`, `:2158`, `:2293`, `:2357-2368`, `:2570`, `:2604`, `:2675-2679`, `:2777-2898`, `:3592-3602`, `:3779`, `:3858`, `:4101`, `:4110`, `:4157`, `:4297-4305`, `:4363-4441`, `:4698-4756`, `:4893-4897`, `:4944`, `:5721`.
- **TASK-15030's sixth remark** (`:5665-5671`) was already true; untouched.
- **Marker example values:** PCS `:770` and `PlanInputs.cs:82` now give `monthly-norm-v1`.

## The censuses (true counts)
- **`WeeklyContext\b` in `src/Integrations`:** 8 → 0.
- **`PriorMonthNotApproved|agreement-change-mid-week` in `src`:** 21 + 5 → 0. `prior-month-not-approved` in `src`: 0.
- **`NormPeriodWeeks`, scoped:** 6 → 0.
- **Remark census:** 105 → 7.
  - Six are mine and true now (PCS `:1791-1792`, `:3721`, `:3802`, `:5284`; `PlanInputs.cs:45`): they describe how a manifest recorded before this change is stored.
  - One is outside my grants: `BoundaryCause.cs:107-108` (see Found, not fixed).
- **Class census:** `src` 0. In `tests`, 17 hits remain, all in docstrings or string literals that still compile (TASK-15070-T's):
  - `PayrollHostRealEngineTests.cs:137`, `:213`, `:298`; `PayrollHostWeeklyTests.cs:268`;
  - `PriorMonthExportRaceTests.cs:44`, `:62`, `:323-324`, `:355`;
  - `SplitMonthPayrollTests.cs:27`; `WeeklyPayrollTests.cs:28`, `:44-45`; `ReplayFrozenInputsTests.cs:599`;
  - `OrganisationHistoryWiringTests.cs:67` (now asserts nothing useful); `PcsNeverSilentTests.cs:69`, `:81`.
  - `SameCodeRowStarts` matched nothing even at master (see Brief contradictions).
- **`new PeriodCalculationService(` in tests:** 24 files, all with named arguments past the fifth, so removing a middle parameter shifts no call.
- **RETIRE-CHECK with W3-12's term:** 514 hits, none in my files.
  - TASK-15071: the worklist repository, the reopen hook, the date route, `BackdateWorklistRowCreated`.
  - TASK-15076: `WeeklyContext.cs`, `WeeklyContextTests`.
  - TASK-15072: the configuration rows and `init.sql`. TASK-15075: `frontend`.
  - TASK-15071-T: `ReopenFlagsNextMonthTests`, `BackdateWorklistResidualDerivationTests`, `SkemaCellClearPayrollTests` (`PRIOR_MONTH_REOPENED`).
  - TASK-15070-T: `PayrollHostWeeklyTests` (14), `PayrollHostRecalcBlockedTests` (6), `PriorMonthExportRaceTests` (6), `SplitMonthHostTests` (3), `ReplayFrozenInputsTests` (3), `MidWeekAgreementCheckSameCodeTests` (2), `CreatedPersonBackdatedPayrollTests` (1), `EmployeeProfileSeederClosedProfileTests:190` (1).
  - The rest are allow-list entries.

## The failing tests, for TASK-15070-T
**Unit: 24 red of 2,566.** Each traces to a retired piece; none indicates a defect.
- **No context piece any more.** March 2026 opens on a Sunday, so its old opening week began Mon 23 Feb, and those facts expected that piece:
  - `EmploymentWindowAlignedWindowMergeTests.Leaver_AlignedWindowRule_OneEmployedSegment_MergedResultSucceeds`
  - `EmploymentWindowSegmentSkipTests`: `ContextPiece_PromotedToDepartmentHead1Sep2026_…` (expected 31 Aug), `FlexCarry_PassesThroughNotEmployedMiddleSegment_Unchanged`, `LeaverPlan_EmployedEvaluationsSucceed_DoesNotShortCircuit`
  - `FlexCapExceptionFreezeTests`: `ActiveException_CutMonth_…`, `Replay_SendsTheFrozenException_…`
  - `MembershipBoundaryFreezeTests`: all seven (`CustomOnAContextDay_…`, `CustomsPerConfigurationRun_…`, both `DayAfter_…`, `EachPieceFreezes…`, `MembershipChangeOnTheFirstDayOfM_…`, `NotRecorded_…`)
  - `PayrollFlexInputsRequestTests`: `Replay_SendsTheFrozenValues_NotTheLiveOnes`, `Requests_CarryTheFrozenCustoms_…`
  - `PieceCoverageTests`: `ContextPieceWhoseRecordEndsBeforeItsLastDay_RefusedAsRecordGap`, `CoveredThroughout_PiecesUnchanged`
  - `SplitMonthPcsTests.TwoEmployedSegments_TimelinePiecesCoverBothSegments`
- **The new read start:** both failing `MonthEndCrossingTests.HoursReadStart_IsTheDayBeforeTheOpeningMonday` cases (1 Oct 2026 and 1 Jan 2027; the two cases that open on a Monday pass), and `MonthEndNightShift_Wed30Sep…` (expects a read from 27 Sep plus a context entry).
- **The approval check is gone:** `PcsNeverSilentTests.NoApprovalReader_OctoberWithEmployedSeptemberDays_Throws_NamesRegistration`.
- **Reflection over the removed week check:** `MidWeekAgreementCheckSameCodeTests.SameCodeRowStart_…` and `HireDatedRow_…` (parameter-count mismatch).

**Docker facts I expect to go red (CI-pending, not run):**
- `PayrollHostRecalcBlockedTests`: five `…_Returns422_AgreementChangeMidWeek_…` facts.
- `SplitMonthHostTests.Recalculate_AgreementChangeWed18Mar_Returns422_…`.
- `PayrollHostWeeklyTests`:
  - the 409 facts at `:273`, `:302`, `:333`;
  - the week-check-first facts at `:470`, `:507`;
  - `Recalculate_ExportedSeptember_OctoberExported_ResponseAndAuditNameOctober` (`:582`: October is no longer named when the closing is unchanged).
- `PriorMonthExportRaceTests` (service fact: the export no longer blocks) and `PriorMonthExportRaceHostTests`.
- `PayrollHostRealEngineTests`: the MD-21 facts.
- `WeeklyPayrollTests`: context-day facts such as `OkBoundary_April2026_…ContextCarries30And31March`, `TwoMonths_…`, `OpeningWeekFractionChange_…`.
- `EmploymentEdgesTimelineTests.EmploymentEdges_LeaverTue29Sep_SeptemberSettlesWeek_…`.
- `ReplayFrozenInputsTests.Replay_AfterPriorMonthReopened_…`: keeps its replay half (W3-11) and is probably green, but its name is stale.

**DemoSeed:** 203/203. **Regression (non-Docker):** 220/220.

**Test lines touched under contract 10 (W3-2, deletion only).** Line numbers are the base `0bd46dfa`'s. "[V]" or "[A]" marks a line where the removed member was what the fact varied or asserted. The 44 test lines I changed rather than deleted are each the old line with one argument removed; my helper refused any other edit.

*Regression:*
- `Payroll/AgreementCodeMarqueeTests.cs:230-231`, `EmployeeProfileMarqueeTests.cs:406-407`, `EmploymentWindowLiveRulesetTests.cs:399-400`, `EmploymentWindowPayrollTests.cs:481-482`, `LocalProfileActivationKeyTests.cs:556-557`, `RecalcBlockedLiveRulesetTests.cs:617-618`, `RetroactiveCorrectionManifestTests.cs:501-502`, `RetroactiveCorrectionWindowTests.cs:335-336`, `Segmentation/ProfileBoundaryHydrationTests.cs:175-176`: each the PCS builder's "not about the prior-month check" comment and its `priorPeriodApprovalReader:` argument.
- `RetroactiveCorrectionTrailTests.cs:250`, `SplitMonthPayrollTests.cs:552`, `WeeklyPayrollTests.cs:894`, `Segmentation/FlexLedgerReplayTests.cs:60`: the argument only.
- `EmploymentEdgesTimelineTests.cs:204`: the argument. `:252-259`: the private `AlwaysApprovedPriorPeriods` fake.
- `PayrollSegmentRequestWithoutConfigTests.cs:147-148`: its comment and argument. `:229-235`: the `AlwaysApproved` fake.
- `PriorMonthExportRaceTests.cs`, fact `Export_PriorMonthReopenedWhileExportWaits_…`: `:128` `PriorMonthToRecheck` [V]; `:196-198` the `PriorMonthNotApprovedException` assertion and its two period asserts [A].
- `EmployeeProfileForwardCalcAsOfTests.cs:78`: `approval:`.
- `SkemaCellClearPayrollTests.cs:167` (the `var approval` line), `:168`, `:175` (argument).
- `Segmentation/FrozenConfigReplayTests.cs:97` (var), `:100`, `:101`, `:248`, `:298` (argument).
- `Segmentation/ManifestProjectionRebuildPlanInputsTests.cs:67-69` and `Segmentation/W0ManifestReplayTests.cs:66-68`: the var line and two arguments each.
- `Segmentation/ReplayFrozenInputsTests.cs`:
  - the `Pcs` helper's parameter (`:110`) and its argument (`:113`);
  - the `var approval` line in 13 facts (`:153`, `:191`, `:227`, `:264`, `:298`, `:328`, `:361`, `:392`, `:422`, `:452`, `:493`, `:534`, `:584`), and `, approval` removed from both calls in each (`:154-155` … `:585-586`);
  - `Replay_AfterPriorMonthReopened_…`: `:640`, `:641`, `:649` (the throwing reader sentinel), `:658` (blank), `:659` [V], `:660-663` [A];
  - `Replay_NeverConsultsTheProfileResolver_ByteIdentical`: `:693`, `:694`, `:702`.
- `Segmentation/ReplayTestKit.cs`: `:68` (the `BuildPcs` parameter), `:106` (argument), `:264-284` (`FakeApprovalReader`), `:285-293` (`ThrowingApprovalReader`).
- `Segmentation/TestFixtures.cs`: `:287-288` (comment and argument), `:490-501` (`AlwaysApprovedPriorPeriods` fake).

*Unit:*
- `Payroll/EmploymentRecordGapDiagnosticsTests.cs:260-261`, `MonthEndCrossingTests.cs:242-243`, `PcsConstructionCouplingTests.cs:95-96`, `RuleEngineFailureLoggingTests.cs:134-135`: comment and argument.
- `EmploymentWindowPcsFixture.cs:282-283` (comment and argument) and `:304-314` (the shared fake).
- `FlexCapExceptionFreezeTests.cs:214`, `:309`; `FlexLedgerOpeningTests.cs:437`; `FrozenInputsRefusalTests.cs:285`; `MembershipBoundaryFreezeTests.cs:410`, `:454`, `:531`; `OrganisationHistoryWiringTests.cs:56`; `SplitMonthPcsTests.cs:226`: argument only.
- `SplitMonthPcsTests.cs:155`, fact `TwoEmployedSegments_TimelineAwareRules_MergedRowIsTheTimelineRow`: `Assert.Equal(5, norm.NormPeriodWeeks)` [A].
- `Segmentation/SinglePlanEvaluationMergerTests.cs:34` (the `Row` helper's `NormPeriodWeeks` [V]) and `:60` (`SinglePlanEvaluation_OneResult_…`'s assert [A]).
- `PcsNeverSilentTests.cs`:
  - `:77` and `:101` `approval: null` [V];
  - `:123`, `:125`, `:132` (`approval.Calls` [A]);
  - `:161` and `:168` [V];
  - `:191` (parameter), `:206` (argument), `:231-238` and `:239-251` (the two fakes).
- **Whole facts, where the removed member was the only subject:**
  - `MidWeekAgreementCheckSameCodeTests.cs:59-71`, `DifferentCodeRowStart_Tuesday10November2026_IsRefusedMidWeek` [A];
  - `PayrollPlanRefusalProblemTests.cs:145-226`: the section header, `WeekVariant_HasReasonAgreementChangeMidWeek_NoRuleId` and `WeekVariant_SerializedJson_HasNoDateNoEmployeeId` [A], and the helpers `ChangeDate` and `WeekRefusal()`.

## Measured
- **`src`:** 20 files, +261 / −1,117. **Tests:** 39 files, +44 / −316. That is 316 lines out (272 deleted plus 44 rewritten without an argument) and only the 44 rewritten lines in.
- **File sizes:** PCS 5,951 → 5,514; `PayrollExportService` 1,314 → 1,226; `RetroactiveCorrectionService` 900 → 886; `PayrollPlanRefusalProblem` 182 → 116; Payroll `Program.cs` 1,306 → 1,235.
- **Fewer database reads per calculation of a month opening mid-week:** the approval read, the context pieces' profile and configuration-date reads, and two agreement-code reads per agreement date (from the same-code loop). Not timed.
- **The export takes one row lock fewer.**

## Brief contradictions
- **Contract 3 and the census pattern say `SameCodeRowStarts`.** The code names the member `PlanHistories.SameAgreementCodeRowStarts` (PCS `:4382` at master) and the local variable `sameCodeRowStarts`, so the case-sensitive census matched nothing in `src` even at master. I removed both.
- **Contract 10's list missed some lines my removals stopped compiling:**
  - the `CalculationResult.NormPeriodWeeks` lines (`SplitMonthPcsTests.cs:155`, `SinglePlanEvaluationMergerTests.cs:34`, `:60`);
  - five files that use only `FakeApprovalReader` (`SkemaCellClearPayrollTests`, `FrozenConfigReplayTests`, `ManifestProjectionRebuildPlanInputsTests`, `W0ManifestReplayTests`, `EmployeeProfileForwardCalcAsOfTests`).
  - The "32 files" count is right for its grep; 39 test files are touched in total.
- **The gate text gives baseline Unit 2,577; R-D94 gives 2,569.** My run is 2,566, which is 2,569 less the 3 facts deleted whole.

## Declared deviations
- **W3-2's grant covers more than contract 10's list.** I read it as covering every line my removals stop compiling (the bullets above). I also deleted the comment line that describes each removed argument, and blank lines left over from deleted classes and facts. All edits are deletions.
- **How I chose between deleting a fact and leaving it red:** I deleted a fact whole only where removing its lines would leave a green fact asserting nothing (3 facts). Facts that still compile but fail are left red for TASK-15070-T (`PcsNeverSilentTests` fact 1, the race facts, the reflection facts).
- **W3-3:** reader, fakes, registration, parameter and throw all deleted.
- **W3-4:** comment lines only in the granted files, plus one string. The organisation reader's refusal message pointed at the deleted registration ("beside the prior-month approval reader"); it now says "beside ApprovalPeriodRepository" (PCS `:530`). No test asserts that text.
- **W3-6:** method name kept. **W3-7:** built as ruled. **W3-8:** no marker change.
- **`PayrollPlanRefusalProblem`:** `Reason` removed as the brief proposed. `EmployedSegmentCount` and `RuleId` stay nullable with `JsonIgnore`, so the planner variant serialises byte for byte as before.
- **Line endings:** files I edited with `sed` are LF in the working tree. The index stores LF either way, so the commit content is unaffected.

## Not built / not checked
- **No test written.** `PayrollF1RetiredTests`, `CalculationResultRetiredMemberTests`, the W3-8 replay fact and the W3-11 re-pin are TASK-15070-T's. The October night-shift probe was a local check I reverted, not a pin.
- **Not run (CI-pending):** the Docker facts, Smoke and E2E.
- **Not edited (Orchestrator):** docs, the registers, the audit catalog (item 11), and the "two windows" record (item 3).

## Found, not fixed
- **`src/SharedKernel/StatsTid.SharedKernel/Segmentation/BoundaryCause.cs:107-108`** still says an agreement change inside a settled week "is still refused (payroll's week check)". Now false; the file is outside my grants.
- **`src/Infrastructure/StatsTid.Infrastructure/AuditMappers/RetroactiveCorrectionRequestedAuditMapper.cs:24-25`** says M+1 is named "when this correction changed a week that month already paid". Now false (Infrastructure, outside my scope).
- **`src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs:2177-2186`** (TASK-15071's) still claims the next month's export is serialised against a reopen through Do 7. That is now false: a reopen and the next month's export can both commit with no row. This is the window your item 3 names.
- **Other false remarks left alone, per the brief:** the worklist, reopen and date-route remarks and `EmploymentDateEndpoints.cs:970` (TASK-15071's); `WeeklyContext.cs` (TASK-15076's).
- **Test remarks now false (TASK-15070-T):**
  - `EmploymentWindowLiveRulesetTests.cs:232` (a `cref` to the deleted fake), `PayrollCalcAuditSmokeTests.cs:81-84`, `EmployeeProfileSeederClosedProfileTests.cs:190`;
  - the class docstrings of `PcsNeverSilentTests` and `MidWeekAgreementCheckSameCodeTests`;
  - `ReplayFrozenInputsTests.cs:596-622`.
- **Docs now false (Orchestrator):**
  - ADR-016 D10: "context days included", "the day before its opening week's Monday", "never consults the prior-month approval";
  - ADR-016 inventory row 6's `HoursReadStart` reasoning;
  - ADR-016 D4's "what still stops a payroll month";
  - ADR-034: the D4 note of 2026-11-23 (the previous month's `FOR SHARE`), its Consequences cross-reference, and amendment 2026-11-04 item 2.
- **One ruled day nothing reads:** the history reads fetch dates on the period's first day (W3-6), but every consumer filters them out. Harmless; noted only.

## Shortcuts taken
None.

## Gate results
- **1. Build** (`dotnet build StatsTid.sln -m:2 --no-incremental`): 0 errors, 145 warnings, the same as baseline. CA2100 is at its cap of 114; no new rule ids.
- **2. Tests:** Unit 2,542 of 2,566 pass (24 red, listed above); DemoSeed 203/203; Regression `Category!=Docker` 220/220.
- **3. GOLDEN-CHECK:** empty.
- **4. Scope:** nothing under `frontend`, `docs`, `docker`, `tools`, Backend, Infrastructure, RuleEngine or Orchestrator. Under `src/SharedKernel` only the 7 named files. Under `tests` only the deletions and argument removals listed above.
- **5.** `git grep -n "WeeklyContext\b" -- src/Integrations` prints nothing.
- **6.** The censuses are classified above.

Census and log files are in `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\t15070\`: `deleted.log` (per-edit log), `deleted-base.txt` (base line numbers), `remarks-before.txt` / `remarks-after.txt`, `retire-after.txt`, `unit-gate.txt`, `regression-gate.txt`, `build-gate.txt`.
