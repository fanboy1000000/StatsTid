TASK-15070-T-REPORT

All Docker facts ran green at my tip on a local PostgreSQL 16 cluster, but they remain CI-pending. The gate is green: build 0 errors with 145 warnings (baseline), Unit 2566/2566, DemoSeed 203/203, Regression `Category!=Docker` 220/220. Everything is committed on `worktree-agent-aee03c6af31aaf26b`: `a2727e0b`, then `a0d70563` (red-condition wording only). Nothing was merged, and `src`, `docker`, `tools`, `frontend` and `docs` are untouched.

## First action and anchors
- **Base check:** the worktree was at `bcf9deca` on base `0bd46dfa`, and `git diff --stat 0bd46dfa master -- src tests frontend docker tools` was empty.
- **Anchors that moved:**
  - EE2 moved from `:137`, and its citation at `WeeklyPayrollTests.cs:381-382` now names the new test name.
  - `PayrollSegmentRequestWithoutConfigTests.RecordingHandler` is now at `:191`.

## Facts: new, re-pinned, retired

### Docker (CI-pending)

| Fact | Kind | Expected value (hand-derived) |
|---|---|---|
| `PayrollF1RetiredTests.CalculateAndExport_MonthOpeningMidWeek_PreviousMonthEmployeeApprovedOnly_Calculates` (1a) | F | 200; October opens +2.00 CHAINED, closes +2.00 (22 × 7.40 = 162.80 worked and normed, delta 0.00); stretches `2026-10-01..2026-11-01 ON`; one stored piece, 1–31 Oct. September is a whole `LEDGER_START` record (closing +2.00) with `EMPLOYEE_APPROVED`. |
| `PayrollF1RetiredTests.CalculateAndExport_PreviousMonthEmployedButNeverRecorded_StillRefused_NotRecorded` (1b) | F | After an August ledger start, September employed and never recorded: 409 `payroll-prior-month-not-recorded`, `month` = `2026-09`. Nothing written (W3-10). |
| `PayrollHostWeeklyTests` H3 `CalculateAndExport_October_SeptemberNotApproved_Calculates_NoPieceBeforeOctober` | F | 200, one record, one manifest, one piece 1–31 Oct. |
| `PayrollHostWeeklyTests` H5 `Recalculate_October_SeptemberNotApproved_Corrects` | F | 200, one correction event, one piece 1–31 Oct. |
| `PayrollHostWeeklyTests` H12a `..._ClosingUnchanged_OctoberExported_NamesNothing` | F | Sept ends Wed 30; closing unchanged, so neither response nor audit names October. |
| `PayrollHostWeeklyTests` H12b `..._ClosingChanged_OctoberExported_ResponseAndAuditNameOctober` | R behaviour | Closing +3.00 → recalculated 0; names 2026-10-01..2026-10-31. |
| `PayrollHostWeeklyTests` H13 `Recalculate_ExportedSeptember_OctoberNotExported_NamesNothing` | R behaviour | Closing changed but October not exported, so nothing is named. |
| `PriorMonthExportRaceTests.Export_OfNextMonth_CompletesWhileAnotherTransactionHoldsThePreviousMonthsApprovalRow` | R | Service export completes while September's row is `FOR UPDATE`-locked. |
| `PriorMonthExportRaceHostTests.CalculateAndExport_October_CompletesWhileAnotherTransactionHoldsSeptembersApprovalRow_RecordsTheExport` | F | Same through the host: 200, record, event, manifest. |
| `SplitMonthHostTests.CalculateAndExport_September_AgreementChangeWed16Sep_PaysEachPartUnderItsOwnAgreement_RealEngine` (SP2) | F | Real engine, HK→AC on Wed 16 Sep. Parts 1–15 and 16–30 Sep, each 11 lines and 81.40 h; pieces HK then AC; norm 162.80. |
| `PayrollHostRecalcBlockedTests` AR1, AR2, AR5, AR6, AR10 (all renamed) | F | 200 with frozen pieces read from the manifest: AR1/AR2 one piece, AC (change on the 1st); AR5/AR6 one piece 1–31 Oct (change in September); AR10 two pieces, 1–17 Mar HK and 18–31 Mar AC. |
| `RecalcBlockedLiveRulesetTests.Recalculate_AgreementCodeChange_LiveSet_RecalculatesWithPerSegmentCodes` | Theory | Monday 16 Mar is R; Wednesday 18 Mar is F. HK lines before the change date, AC lines from it, two pieces and no context piece. |
| `WeeklyPayrollTests.Replay_OfAManifestWithAPieceBeforeThePeriod_SendsItUnchanged_PayLinesAndClosingEqualFresh` (W3-8) | R | Hand-built pre-W3 manifest (28–30 Sep piece plus its own config run), real engine, PCS level. Replay sends 2 pieces, same lines as the fresh run, opening 0, closing 0, norm and actual both 162.80, a 9.00 h on 30 Sep counting nowhere. |

### Unit
- `CalculationResultRetiredMemberTests`: 2 facts × 2 option sets (payroll's `JsonOptions` and `JsonSerializerDefaults.Web`). The member is skipped on read and not written back.
- `MonthEndCrossingTests.HoursReadStart_IsTheDayBeforeThePeriod` (renamed): Oct → 30 Sep, Jan 2027 → 31 Dec 2026; June and Feb unchanged.
- `PcsNeverSilentTests.October2026_OpensMidWeek_CalculatesWithNoPreviousMonthRegistration` (F).

### Re-pinned on the period's own days (labelled `// S150 TASK-15070:`)
Docker:
- `WeeklyPayrollTests` WP5 (renamed `..._NoMarchDayReachesTheEngine`)
- `EmploymentWindowPayrollTests` ×2
- `EmploymentWindowLiveRulesetTests`
- `RetroactiveCorrectionWindowTests`
- `TransferPayrollBoundaryTests` (renamed `..._BeforeJuly_CutsNothingInJuly`)
- `ProfileRecreatePayrollTests`
- `PayrollActivityTypeRefusalTests`: the typed-entry arm now sits on 30 Sep, the first day of the hours window.
- `ReplayFrozenInputsTests` RC1/RC2: moved to Oct 5/6.

Unit:
- `EmploymentWindowSegmentSkipTests` ×3
- `EmploymentWindowAlignedWindowMergeTests`
- `SplitMonthPcsTests`
- `PieceCoverageTests`
- `PayrollFlexInputsRequestTests` ×2
- `FlexCapExceptionFreezeTests` ×2
- `MembershipBoundaryFreezeTests` ×7

### Retired, with reason
- **`PayrollHostWeeklyTests`:** H4, H6, H7, H8, H9, H10 and H14. Their subjects (the retired refusals and the Sunday-ending month) are covered by H3, H12a, 1a and AR10.
- **`ReplayFrozenInputsTests` RP2:** its subject, a context piece's fraction, no longer exists.
- **`PieceCoverageTests.ContextPieceWhoseRecordEndsBeforeItsLastDay_RefusedAsRecordGap`:** same reason.
- **`MidWeekAgreementCheckSameCodeTests`:** file deleted.
- **`SplitMonthHostTests` IB3:** replaced by SP2.
- **`PcsNeverSilentTests`:** the old fact 1 and the June fact are folded into the new fact 1.

### Nine-file census, plus EE2
- **`PriorMonthNotApproved` set:** `PayrollHostWeeklyTests`, `PriorMonthExportRaceTests` (both halves) and `ReplayFrozenInputsTests` re-pinned. `ReplayFrozenInputsTests.Replay_AfterPriorMonthReopened_ByteIdentical_FreshCalcRefused409` is renamed `Replay_NeverConsultsTheLiveSources_ByteIdentical` and keeps its replay half (W3-11).
- **Mid-week agreement-change set:** the six files are re-pinned or retired as listed above. In `PayrollPlanRefusalProblemTests` the planner variant stays.
- **EE2:** `EmploymentEdges_LeaverTue29Sep_SeptemberSettlesWeek_OctoberEvaluatesNothing` is now `EmploymentEdges_LeaverTue29Sep_SeptemberEndsOnLastDay_OctoberEvaluatesNothing`. The September timeline covers 1–29 Sep, and the citation in WP4 moved with it.

## Recorder race
`PayrollSegmentRequestWithoutConfigTests.RecordingHandler` now records into a `ConcurrentQueue<Exchange>` and exposes `Exchanges` as a snapshot. In the census of recording handlers:
- **Already locked:** `ComplianceEmploymentWindowTests`, `ComplianceWorklessMonthTests`, `RuleEngineAuthForwardingTests`, `EmploymentEdgesTimelineTests`, `EmploymentWindowLiveRulesetTests`, `EmploymentWindowPayrollTests`, `RetroactiveCorrectionWindowTests`, `SplitMonthPayrollTests`, `WeeklyPayrollTests`, `ReplayEchoRuleEngine`, Unit `EmploymentWindowPcsFixture.RecordingRuleEngine`, `PcsNeverSilentTests.StubEngine`, `FrozenInputsRefusalTests`.
- **Not a parallel writer:** `FakeWindowResolver.Calls` (planning is sequential).
- **Deleted by TASK-15074:** `WeeklyCalculationPipelineFetchFailureTests`.
- **Argued, not proven:** `RuleEngineFailureLoggingTests.CapturingLogger.Warnings` is a plain list. It is asserted with `Assert.Single`, so a concurrent write would already show as a flake. I did not read the product's logging call site.

## Local PostgreSQL evidence
Port 55660, `STATSTID_LOCAL_PG_FRESH=1`. A throwaway shim shadowed `PostgreSqlBuilder` and `PostgreSqlContainer`, so one new file covered all 18 container classes. It was never committed; the cluster is stopped and deleted, and the exclude line is removed.
- **Classes excluded:** none run that hard-code 5432.
- **At the tip:**
  - 356/356 green over the whole `Regression.Payroll.` and `Regression.Segmentation.` namespaces, `EmployeeProfileSeederClosedProfileTests` and `LeaverHrOnlyTests`.
  - `FlexLedgerHostTests` ran inside that set.
  - Smoke and E2E were not run.
- **Base `0bd46dfa`, first:** the unedited `Payroll.` namespace was 304/304 green. At the tip with the old expectations, 23 facts were red, all from TASK-15070.
- **Base `0bd46dfa`, my host-level F facts:** 16 red of 35, with the 409 or 422 bodies observed.
  - **Not re-run on base:** the PCS-level F facts, because my fixtures omit the approval reader and would fail for that reason alone. I did not run RecalcBlockedLive, EmploymentEdges, EmploymentWindow* or RetroactiveCorrectionWindow there.
  - **Evidence for those:** at the tip the old expectation failed (the 23 reds above) and the new one passes.
  - **H12a, H12b and H13:** on base these fail on the 409 because no August approval is seeded. H12b and H13 are R in behaviour but red on base as written.
  - **Unit on base:** with my edits applied, 24 red, including `Replay_OfAMonthOpeningMidWeek_Succeeds`, which fails there only because the reader is unregistered.

## My `L-<n>` (base sha `a2727e0b`, isolated worktree, local cluster)

| L | Change | Facts red | One failure |
|---|---|---|---|
| L-1 | `HoursReadStart` returns the period start | 6 of 6 in `MonthEndCrossingTests`; Unit only, not run in CI | `Expected: 30-09-2026  Actual: 01-10-2026` |
| L-2 | A month opening mid-week is refused again | 16 of 26 over the five host classes I ran (incl. 1a, H3, H5, H12a/b, H13, AR1/2/5/6/10, SP2, the Transfer fact) | `expected 200, got 409 ... "kind":"payroll-prior-month-not-recorded"` |
| L-3 | Replay drops pieces ending before the period | WP5b only | `Expected: [(28-09, 30-09), (01-10, 31-10)]  Actual: [(01-10, 31-10)]` |
| L-4 | Sunday test restored | H12a only; `FlexLedgerHostTests` stays green | `the response must not name a next period (nextPeriodToRecalculateStart)` |
| L-5 | `NormPeriodWeeks` brought back | the 2 write-back rows | `Collection: [..., "errorMessage", "normPeriodWeeks", ...]` |
| L-6 | Do 7 restored, a `FOR SHARE` on the previous month's row | service fact and host fact | `the request did not complete while a transaction held September's approval row ... (request task status: WaitingForActivation)` |

Not run: a "context pieces restored" mutation (1a's no-piece assertion is argued), and "deserialiser refuses unmapped members".

## Measured
- **Tests only:** 45 files, +1,200 / −1,684 against `bcf9deca`.
- **Unit:** 2566 total, same as TASK-15070's tip (2566, 24 red there). I retired 3 facts (2 mid-week same-code, 1 piece-coverage), folded 3 into the new fact 1, and added 4 new rows.
- **Docker facts:** 7 added, 13 re-pinned or renamed, 8 retired.

## Brief contradictions
- **W3-11 and "Do 7's service-level fact is F":** on master the service waited only when the context carried `PriorMonthToRecheck`, which only the host set. The service fact is therefore R, and the host twin is the F evidence.
- **"The reopen half (`PRIOR_MONTH_REOPENED`, 3 hits at master) is in `PriorMonthExportRaceTests`":** that file has none. The hits are in `ReopenFlagsNextMonthTests` and `SkemaCellClearPayrollTests`.
- **Brief fact 2:** "June and February unchanged" holds.

## Declared deviations (renames, old → new)
- `HoursReadStart_IsTheDayBeforeTheOpeningMonday` → `HoursReadStart_IsTheDayBeforeThePeriod`.
- EE2: see above.
- The renames of the PCS and host facts are in their docstrings, with these old → new forms:
  - `Recalculate_MondayAgreementCodeChange_LiveSet_RecalculatesWithPerSegmentCodes` → `Recalculate_AgreementCodeChange_LiveSet_RecalculatesWithPerSegmentCodes` (now a Theory).
  - `OkBoundary_April2026_NoOvertime_Plus2400_OK26Key_ContextCarries30And31March` → `..._NoMarchDayReachesTheEngine`.
  - `TransferTue30June2026_InJulysOpeningWeek_CutsTheContextPiece` → `TransferTue30June2026_BeforeJuly_CutsNothingInJuly`.
- Beyond the brief, I rewrote false "opening week" and "approved previous month" remarks in the payroll-side files, and kept the approval seeding.
- I removed dead helpers in `PayrollHostRecalcBlockedTests`, `SplitMonthHostTests` and `PriorMonthExportRaceTests`. `WaitUntilAsync` stays: about 40 other facts use it.

## Not built / not checked
- Smoke and E2E not run.
- The W3-12 census hits that belong to later tasks were left alone.
  - **15071-T:** `ReopenFlagsNextMonthTests`, `SkemaCellClearPayrollTests`, `CustomaryDayWorklistTests`, `WorklistResidualBlockTests`, `EmploymentWindowHandOffTests`.
  - **15073-T and others:** `MonthlyTimelineCoreTests`, `LegacyDispatchOnCoreTests`, `MonthAsWeekCharacterizationTests`, `FlexLedgerOpeningTests:212`.
  - **15076:** `WeeklyContextTests`, `BackdateWorklistResidualDerivationTests`.
- The Sunday-half red on base itself was not observed, because August is unapproved there. It is observed under L-4.

## Found, not fixed
- None new in `src`. The three false remarks TASK-15070 listed (`BoundaryCause.cs:107-108`, `RetroactiveCorrectionRequestedAuditMapper.cs:24-25`, `ApprovalEndpoints.cs:2177-2186`) are still the Orchestrator's and TASK-15071's.
- **Stale fact names:** `WeeklyPayrollTests.cs:266` and the class name `WeeklyPayrollTests` still carry week vocabulary; I did not rename them.

## Shortcuts taken
None.

## Gate results
1. **Build:** `StatsTid.sln` 0 errors, 145 warnings (baseline).
2. **Tests:** Unit 2566/2566, DemoSeed 203/203, Regression `Category!=Docker` 220/220. The static pay-inputs lock census is unchanged.
3. **GOLDEN-CHECK:** empty.
4. **Scope:** `git diff --stat bcf9deca HEAD -- src docker tools frontend docs` is empty.
5. **`PriorMonthNotApproved|agreement-change-mid-week` in `src tests`:** 0 hits.
6. **RETIRE-CHECK in `tests`:** the full pattern still hits other tasks' files, listed above.

**Docker facts for the CI-W3 read, all CI-pending:** the 20 facts above and the re-pinned list.

Files are in `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-aee03c6af31aaf26b\tests`. New files:
- `StatsTid.Tests.Regression\Payroll\PayrollF1RetiredTests.cs`
- `StatsTid.Tests.Unit\Models\CalculationResultRetiredMemberTests.cs`

Logs and scripts are in `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\t70t\`.
