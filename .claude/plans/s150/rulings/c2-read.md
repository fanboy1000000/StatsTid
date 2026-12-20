# S150 C-2 read-off (run `50618476981` on K `bfd90fc4`, branch `ci/s150-k`)

Read by the Orchestrator on 2026-12-20 from the job logs and the trx files, by name.

## The seven jobs
All seven **success**: build-and-test (11:20:42Z → 13:14:08Z), E2E, Smoke, frontend-build, docs (check_docs.py), gitleaks, lizard.

## Counts (each read from the trx `Counters` or the job log)
- **Unit 2501 / 2501** · **DemoSeed 203 / 203** · **Regression 3536 / 3536** (executed 3536, none skipped or failed) · **Smoke 10 / 10**; 6250 passed, 0 not passed.
- vitest **126 files / 1679** (frontend-build log) · e2e **7 passed** (E2E log).
- Build 0 errors / 145 warnings; **CA2100 distinct sites 114 (baseline 114)**.

## The facts the plan named for C-2
- **PIN-1 2 / 2 on the committed v2 goldens:** `DemoPayLinesPinTests.World20260115_December2025_EqualsGolden` and `World20260715_June2026_EqualsGolden` passed.
- **`PinOracleTests` 3 / 3** (the byte-strict reader fact and both oracle rows): the system's text equals the hand derivation in CI too.
- **`PinWideningFixtureTests` 6 / 6** (five facts, one a two-row theory).
- `PayRecordReaderTests` 1 / 1, `PayRecordJoinTests` 1 / 1, `PayLineCanonicaliserTests` 13 added, `TokenPathPinTests` 14 / 14, `GoldenLegacyPinTests` 2 / 2.
- W4's expected +24 (`SPRINT-150.md`, "The counts") holds by name: `PayLineCanonicaliserTests` 13 + `PinOracleTests` 3 + `PayRecordJoinTests` 1 (non-Docker 17) + `PinWideningFixtureTests` 6 + `PayRecordReaderTests` 1 (Docker 7). 3512 + 24 = 3536.

## Locally on K (plan C-2, `PLAN-s150.md:1158`), run by the Orchestrator on 2026-12-20 against `bfd90fc4` by commit id
- **RETIRE-CHECK** prints only allow-list files: `LocalAgreementProfileMigrator.cs` (entry 4); `EndExclusiveMigrationTests.cs`, `LegacyProfileSchema.cs`, `ProfileMigrationTests.cs` (entry 3); `RoleConfigOverrideRetiredMemberTests.cs` (entry 1); `CalculationResultRetiredMemberTests.cs` (entry 2); the two `PreWaveOne-*.json` fixtures (entry 6). Nothing else.
- **BLOCK-CHECK** prints only `Migrations/BackdateWorklistS144SchemaTests.cs:66`, AC-3.7's schema fact, which names `resolution_blocked_by` to prove the column absent.
- **GOLDEN-CHECK against `853012af`** lists seven paths: PIN-1's two goldens; `G1-events.golden` and `G4-planinputs.golden`; the DemoSeed captures `golden-legacy-smoke.sql`, `99-demo-seed.sql` and `DrawFingerprintTests.cs`. Each is one P-5 allows (checked wave by wave at each GATE).
- **`PayPin/HandDerived` against O-14a's tip `858554cd`:** prints nothing.
- **The `shortcut(pending)` search:** prints nothing.

## The frontend job's steps (all success)
OpenAPI types freshness gate · no-`as` typed-client lint · Playwright layer typecheck · build · vitest.

## The name diff against S149's C-2 (run `46396951654`, K `6fbfa02c`)
Method: `trxdiff.js` collects each suite's distinct `testName` values (theory rows count as cases) from both runs' trx files and lists, per class, how many names were added and how many are gone. A renamed fact shows as one added and one gone. Unit's name totals are one below its counter in both runs (1863 / 1864 and 2500 / 2501): in both runs one Unit name occurs twice, `SegmentSerializationParityTests.PcsReader_PreD5Segment_DefaultsToEmployed(preD5Json: …)`, two theory rows whose display names are the same text, so it is counted once by name.

This closes the gap the close section recorded as "not split by task in the log": every Regression class added or gone from S149 to S150 is named below.

```text
Regression: old 3009, new 3536, added 624, removed 97, net 527
     -4   Approval.ReopenFlagsNextMonthTests
+1        Approval.ReopenWritesNoWorklistRowTests
+24       Approval.SendCheckCalendarTests
+11       Approval.SendCheckClosureDayTests
+5        Approval.SiblingReadMonthGateTests
+8   -1   Approval.TeamOverviewAggregateTests
+10       Balance.FlexOutcomeSummaryTests
+1   -1   Balance.ScreenMonthNormTests
+1   -1   Balance.YearOverviewTests
+1        Compliance.RestCheckDatedConfigTests
+4        Concurrency.FlexCapExceptionRecheckTests
+3        Concurrency.MembershipCustomsRecheckTests
+1        Concurrency.PayInputsLockCallSiteCensusTests
+14  -1   Concurrency.PayInputsLockCensusTests
+11       Config.AgreementConfigSaveKeepsMembersTests
+1   -1   Config.ConfigDateValidationTests
+13       Config.CustomaryDayFromTimeValidationTests
+2        Config.CustomaryDayOnRequestTests
+6        Config.CustomaryDayVoidTests
+1        Config.DatedLookupScreenTests
+3   -2   Config.EmployeeHrFactsTests
+5        Config.HrFactsForwardDatingTests
+8        Config.HrFactsReachTests
+37       Config.HrFactsVoidReplaceTests
+3        Config.LocalProfileNewColumnsTests
+1   -2   Config.LocalProfileValidationTests
+3   -3   Config.PositionOverrideVersionReadTests
+3        Config.ProfileMigrationTests
+2        Contracts.S116ApprovalSpecRuntimeTests
+2   -2   Contracts.S118PositionOverrideSpecRuntimeTests
+1        Contracts.S119ConfigSpecRuntimeTests
+2        Contracts.S120BalanceSpecRuntimeTests
+3        Contracts.S150FlexCapExceptionSpecRuntimeTests
+4   -4   Contracts.SEC033AdminConfigValidationTests
+1   -1   EmployeeProfile.ScheduledProfileChangeEndpointTests
+6        FlexCap.FlexCapExceptionRaceTests
+45       FlexCap.FlexCapExceptionTests
+4   -1   Hosting.EngineConfigRequiredTests
+6        Hosting.EvaluateAbsenceAllocationRouteTests
+27       Hosting.MonthlyCoreRouteTests
+3   -3   Migrations.BackdateWorklistS144SchemaTests
+1        Migrations.PayrollExportRecordCheckInitSqlTextTests
+59       Migrations.PayrollExportRecordCheckTests
+5        Migrations.ProfileFlexAboveCapActionCheckTests
+2   -2   Organisation.TransferHandOffTests
+13       PayPin.PayLineCanonicaliserTests
+1        PayPin.PayRecordJoinTests
+1        PayPin.PayRecordReaderTests
+3        PayPin.PinOracleTests
+6        PayPin.PinWideningFixtureTests
+2        Payroll.ClockTimeCustomRefusalTests
+5        Payroll.CustomaryDayRederivationTests
+1   -1   Payroll.EmploymentEdgesTimelineTests
+2   -2   Payroll.FlexCapCrossingTests
+3        Payroll.FlexCapExceptionPayTests
+8        Payroll.FlexCapOutcomeTests
+5        Payroll.FlexReExportCompareTests
+4        Payroll.LeaverFlexTests
+1        Payroll.MembershipCutPayLinesTests
+1        Payroll.OkTransitionFlexChainTests
+2        Payroll.PayrollExportEventMirrorTests
+1        Payroll.PayrollExportRecordTests
+2        Payroll.PayrollF1RetiredTests
+1   -1   Payroll.PayrollHostRealEngineTests
+5   -5   Payroll.PayrollHostRecalcBlockedTests
+4   -10  Payroll.PayrollHostWeeklyTests
+2        Payroll.PayrollReadersReadBackTests
+1   -1   Payroll.PositionOverrideDeactivationPayrollTests
+1   -1   Payroll.PriorMonthExportRaceHostTests
+1   -1   Payroll.PriorMonthExportRaceTests
+9        Payroll.Qual284RegisterExampleTests
+2        Payroll.Qual284ZeroUseTests
+2   -1   Payroll.RecalcBlockedLiveRulesetTests
+4        Payroll.ReplayAfterLiveEditsTests
+2        Payroll.SchemeExitPlacementTests
+6        Payroll.SchemeExitTests
+1   -1   Payroll.SkemaCellClearPayrollTests
+2   -2   Payroll.SplitMonthHostTests
+4   -4   Payroll.SplitMonthPayrollTests
+14       Payroll.StaleMonthWalkTests
+1   -1   Payroll.TransferPayrollBoundaryTests
+10  -9   Payroll.WeeklyPayrollTests
+4   -3   RegressionTests
+3        Security.OrchestratorTaskReadAuthorizationTests
+3   -2   Segmentation.ReplayFrozenInputsTests
+1        Segmentation.W0ManifestReplayTests
+1        Skema.CustomaryDayEmployeeLockRaceTests
+4        Skema.ParkedSkemaSaveTests
+10       Skema.QuotaGateJudgedChangeTests
+4        Skema.QuotaUseRederivationTests
+15       Skema.QuotaUseWriterCensusTests
+3        Skema.SettledYearRederivationTests
+12       Skema.SettledYearSkemaSaveTests
+8        Skema.SettlementReversalRederivationTests
+19       Skema.SkemaDayAsPayCountsItTests
+6   -1   Skema.SkemaFullDayOnlyGuardTests
+1        Skema.SkemaSaveWorklistOrderTests
+6        TestSupport.FlexLedgerSeedDefaultStretchesTests
+6   -5   Worklist.BackdateWorklistEndpointTests
+4   -4   Worklist.ConfigPublishHandOffTests
+1        Worklist.CustomaryDaySettledYearReportTests
+2        Worklist.CustomaryDayWorklistAheadTests
+7        Worklist.CustomaryDayWorklistNarrowingTests
+8        Worklist.CustomaryDayWorklistTests
+2   -1   Worklist.EmploymentWindowHandOffTests
+7   -7   Worklist.HrBackdateWorklistRepositoryTests
     -5   Worklist.WorklistResidualBlockTests

Unit: old 1863, new 2500, added 844, removed 207, net 637
+8        AbsenceRuleTests
+4        AuditMappers.ClippedAbsencesAuditMapperTests
+1        AuditMappers.EntitlementBalanceRevaluedAuditMapperTests
+3        AuditMappers.FlexCapExceptionChangedAuditMapperTests
+27       Calendar.DanishCalendarTests
+1   -3   Calendar.DayNormTests
+14       Calendar.MonthNormTests
+14       Calendar.PlannedHoursTests
     -20  Calendar.WeeklyContextTests
+11  -6   Config.LocalProfileValidationTests
+24       Config.ProfileOverlayLocalSettingsTests
     -10  DanishPublicHolidaysTests
+1        Events.BackdateWorklistRowResolvedRetiredMemberTests
+2   -6   FlexBalanceRuleTests
+2        Infrastructure.WorklistRowOrderTests
+4        Models.CalculationResultRetiredMemberTests
+10  -5   NormCheckRuleTests
+3   -2   Orchestrator.OrchestratorReadAccessTests
+3   -8   Orchestrator.OrchestratorScopeEnforcementTests
     -4   Orchestrator.WeeklyCalculationPipelineFetchFailureTests
     -1   Orchestrator.WeeklyPipelineOnCoreTests
+3   -3   OvertimeRuleTests
+1   -1   Payroll.EmploymentWindowSegmentSkipTests
+6        Payroll.FlexCapExceptionFreezeTests
+7        Payroll.FlexMembershipStretchesTests
+14       Payroll.MembershipBoundaryFreezeTests
+13       Payroll.MembershipRecheckTests
+7        Payroll.MembershipTimelineTests
     -3   Payroll.MidWeekAgreementCheckSameCodeTests
+4   -4   Payroll.MonthEndCrossingTests
+6        Payroll.PayrollAbsenceRequestTests
+14       Payroll.PayrollFlexInputsRequestTests
     -2   Payroll.PayrollPlanRefusalProblemTests
+2   -3   Payroll.PcsNeverSilentTests
     -1   Payroll.PieceCoverageTests
+12       Payroll.StaleMonthComparisonTests
+12       Rules.AbsenceClassificationTests
+2        Rules.AcademicDayParityTests
+211      Rules.CustomOfTheDayParityTests
+84       Rules.DayAllocationCaseTableTests
+3        Rules.DayAllocationRoundingTests
+1   -1   Rules.EvaluationModelMarkerTests
+34       Rules.FlexCapExceptionRuleTests
+24       Rules.FlexCapTests
+26       Rules.FlexStretchIdentityTests
+1        Rules.FullDayOnlySetTests
+3   -3   Rules.LegacyDispatchOnCoreTests
+51       Rules.MonthlyCoreTests
+17       Rules.MonthlyTimelineCoreTests
+11       Rules.PaidAbsenceDayBoundRoomTests
+6        Rules.QuotaJudgeChangeTests
+1        Rules.QuotaTypeSetTests
+39       Rules.QuotaUseCaseTableTests
+1   -1   Rules.RestPeriodNotCheckedTests
     -1   Rules.RuleRegistryClassificationTests
+15       Rules.SchemeExitTests
+7        Rules.ScreenParityTests
+1   -1   Rules.SickCodeCreditThroughEngineTests
+2        Rules.TransactionalDerivationTests
     -19  Rules.WeeklyTimelineCoreTests
+11       Segmentation.CustomaryDayPrecedenceTests
+11       Segmentation.PlanInputsStageOneMembersTests
+3        Serialization.S150EntitlementBalanceRevaluedStoredReadTests
+2        Serialization.S150ExportEventsStoredReadTests
+2        Serialization.S150FlexRecordMembersStoredReadTests
+2   -6   Sprint11Tests
+10  -6   Sprint14PositionOverrideTests
+8   -6   SupplementRuleTests
     -12  Validation.NormPeriodWeeksConstantTests
     -12  Validation.PositionOverrideValidatorTests
+1   -2   Worklist.BackdateWorklistAuditMapperTests
     -33  Worklist.BackdateWorklistDerivationTests
     -19  Worklist.BackdateWorklistResidualDerivationTests
+3        Worklist.BackdateWorklistResponseShapeTests
     -2   Worklist.BackdateWorklistSerializationTests
+16       Worklist.HrFactsReachStartTests
+2   -1   Worklist.WorklistTriggerKindsTests

DemoSeed: old 180, new 203, added 30, removed 7, net 23
+10  -4   AllocatedMonthTests
+7   -3   DanishHolidaysTests
+2        DrawFingerprintTests
+1        GeneratorCultureTests
+7        MovePassTests
+3        MovedAbsenceLogTests

```

## Each Regression class added or gone, by the S150 tasks that touched it
Method: `attrib.js` finds the file declaring each class at K (or at `853012af` for a class that is gone) and lists the TASK ids in the subjects of the commits in `853012af..bfd90fc4` that touch it. Every class resolved to a file and to at least one task. Where several tasks touched one file, the table names all of them; it does not say which task added which fact. That needs the task records, which the close section cites per wave.

| Class | Added | Gone | File | S150 tasks whose commits touch it |
|---|---|---|---|---|
| Approval.ReopenFlagsNextMonthTests |  | -4 | `Approval/ReopenFlagsNextMonthTests.cs` | 15071-T |
| Approval.ReopenWritesNoWorklistRowTests | +1 |  | `Approval/ReopenWritesNoWorklistRowTests.cs` | 15071-T |
| Approval.SendCheckCalendarTests | +24 |  | `Approval/SendCheckCalendarTests.cs` | 15023, 15023-T, 15051-T |
| Approval.SendCheckClosureDayTests | +11 |  | `Approval/SendCheckClosureDayTests.cs` | 15051-T |
| Approval.SiblingReadMonthGateTests | +5 |  | `Approval/SiblingReadMonthGateTests.cs` | 15054-T |
| Approval.TeamOverviewAggregateTests | +8 | -1 | `Approval/TeamOverviewAggregateTests.cs` | 15050-T, 15054-T |
| Balance.FlexOutcomeSummaryTests | +10 |  | `Balance/FlexOutcomeSummaryTests.cs` | 15054-T |
| Balance.ScreenMonthNormTests | +1 | -1 | `Balance/ScreenMonthNormTests.cs` | 15050-T |
| Balance.YearOverviewTests | +1 | -1 | `Balance/YearOverviewTests.cs` | 15050-T |
| Compliance.RestCheckDatedConfigTests | +1 |  | `Compliance/RestCheckDatedConfigTests.cs` | 15041-T, 15098-T |
| Concurrency.FlexCapExceptionRecheckTests | +4 |  | `Concurrency/FlexCapExceptionRecheckTests.cs` | 15061-T |
| Concurrency.MembershipCustomsRecheckTests | +3 |  | `Concurrency/MembershipCustomsRecheckTests.cs` | 15013-T |
| Concurrency.PayInputsLockCallSiteCensusTests | +1 |  | `Concurrency/PayInputsLockCensusTests.cs` | 15004-T, 15011-T, 15012-T, 15041-T, 15051-T, 15060-T, 15072-T |
| Concurrency.PayInputsLockCensusTests | +14 | -1 | `Concurrency/PayInputsLockCensusTests.cs` | 15004-T, 15011-T, 15012-T, 15041-T, 15051-T, 15060-T, 15072-T |
| Config.AgreementConfigSaveKeepsMembersTests | +11 |  | `Config/AgreementConfigSaveKeepsMembersTests.cs` | 15098-T |
| Config.ConfigDateValidationTests | +1 | -1 | `Config/ConfigDateValidationTests.cs` | 15041, 15041-T, 15071-T, 15072, 15072-T |
| Config.CustomaryDayFromTimeValidationTests | +13 |  | `Config/CustomaryDayFromTimeValidationTests.cs` | 15051-T |
| Config.CustomaryDayOnRequestTests | +2 |  | `Config/CustomaryDayOnRequestTests.cs` | 15011-T |
| Config.CustomaryDayVoidTests | +6 |  | `Config/CustomaryDayVoidTests.cs` | 15011-T |
| Config.DatedLookupScreenTests | +1 |  | `Config/DatedLookupScreenTests.cs` | 15098-T |
| Config.EmployeeHrFactsTests | +3 | -2 | `Config/EmployeeHrFactsTests.cs` | 15012, 15012-T, 15013-T, 15014, 15015 |
| Config.HrFactsForwardDatingTests | +5 |  | `Config/HrFactsForwardDatingTests.cs` | 15012-T |
| Config.HrFactsReachTests | +8 |  | `Config/HrFactsReachTests.cs` | 15012-T |
| Config.HrFactsVoidReplaceTests | +37 |  | `Config/HrFactsVoidReplaceTests.cs` | 15012-T |
| Config.LocalProfileNewColumnsTests | +3 |  | `Config/LocalProfileNewColumnsTests.cs` | 15041-T |
| Config.LocalProfileValidationTests | +1 | -2 | `Config/LocalProfileValidationTests.cs` | 15041-T |
| Config.PositionOverrideVersionReadTests | +3 | -3 | `Config/PositionOverrideVersionReadTests.cs` | 15041, 15041-T, 15072-T |
| Config.ProfileMigrationTests | +3 |  | `Config/ProfileMigrationTests.cs` | 15041-T |
| Contracts.S116ApprovalSpecRuntimeTests | +2 |  | `Contracts/S116ApprovalSpecRuntimeTests.cs` | 15054, 15054-T, 15060-T |
| Contracts.S118PositionOverrideSpecRuntimeTests | +2 | -2 | `Contracts/S118PositionOverrideSpecRuntimeTests.cs` | 15041-T, 15072-T |
| Contracts.S119ConfigSpecRuntimeTests | +1 |  | `Contracts/S119ConfigSpecRuntimeTests.cs` | 15041-T, 15098-T |
| Contracts.S120BalanceSpecRuntimeTests | +2 |  | `Contracts/S120BalanceSpecRuntimeTests.cs` | 15054-T, 15060-T |
| Contracts.S150FlexCapExceptionSpecRuntimeTests | +3 |  | `Contracts/S150FlexCapExceptionSpecRuntimeTests.cs` | 15060-T |
| Contracts.SEC033AdminConfigValidationTests | +4 | -4 | `Contracts/SEC033AdminConfigValidationTests.cs` | 15041-T, 15072-T |
| EmployeeProfile.ScheduledProfileChangeEndpointTests | +1 | -1 | `EmployeeProfile/ScheduledProfileChangeEndpointTests.cs` | 15003-T, 15004-T, 15011-T |
| FlexCap.FlexCapExceptionRaceTests | +6 |  | `FlexCap/FlexCapExceptionRaceTests.cs` | 15060-T |
| FlexCap.FlexCapExceptionTests | +45 |  | `FlexCap/FlexCapExceptionTests.cs` | 15060, 15060-T |
| Hosting.EngineConfigRequiredTests | +4 | -1 | `Hosting/EngineConfigRequiredTests.cs` | 15002-T, 15074-T, 15093-T |
| Hosting.EvaluateAbsenceAllocationRouteTests | +6 |  | `Hosting/EvaluateAbsenceAllocationRouteTests.cs` | 15000-T, 15002-T, 15006, 15093-T |
| Hosting.MonthlyCoreRouteTests | +27 |  | `Hosting/MonthlyCoreRouteTests.cs` | 15030-T, 15031-T, 15093-T |
| Migrations.BackdateWorklistS144SchemaTests | +3 | -3 | `Migrations/BackdateWorklistS144SchemaTests.cs` | 15092-T |
| Migrations.PayrollExportRecordCheckInitSqlTextTests | +1 |  | `Migrations/PayrollExportRecordCheckTests.cs` | 15040-T, 15060-T |
| Migrations.PayrollExportRecordCheckTests | +59 |  | `Migrations/PayrollExportRecordCheckTests.cs` | 15040-T, 15060-T |
| Migrations.ProfileFlexAboveCapActionCheckTests | +5 |  | `Migrations/ProfileFlexAboveCapActionCheckTests.cs` | 15040-T |
| Organisation.TransferHandOffTests | +2 | -2 | `Organisation/TransferHandOffTests.cs` | 15004-T, 15071, 15071-T, 15092, 15092-T |
| PayPin.PayLineCanonicaliserTests | +13 |  | `PayPin/PayLineCanonicaliserTests.cs` | 15082 |
| PayPin.PayRecordJoinTests | +1 |  | `PayPin/PayRecordJoinTests.cs` | 15082 |
| PayPin.PayRecordReaderTests | +1 |  | `PayPin/PayRecordReaderTests.cs` | 15082 |
| PayPin.PinOracleTests | +3 |  | `PayPin/PinOracleTests.cs` | 15082 |
| PayPin.PinWideningFixtureTests | +6 |  | `PayPin/PinWideningFixtureTests.cs` | 15081 |
| Payroll.ClockTimeCustomRefusalTests | +2 |  | `Payroll/ClockTimeCustomRefusalTests.cs` | 15043-T, 15051-T |
| Payroll.CustomaryDayRederivationTests | +5 |  | `Payroll/CustomaryDayRederivationTests.cs` | 15051-T |
| Payroll.EmploymentEdgesTimelineTests | +1 | -1 | `Payroll/EmploymentEdgesTimelineTests.cs` | 15013-T, 15030, 15043-T, 15061-T, 15070, 15070-T, 15073 |
| Payroll.FlexCapCrossingTests | +2 | -2 | `Payroll/FlexCapCrossingTests.cs` | 15031-T |
| Payroll.FlexCapExceptionPayTests | +3 |  | `Payroll/FlexCapExceptionPayTests.cs` | 15061-T |
| Payroll.FlexCapOutcomeTests | +8 |  | `Payroll/FlexCapOutcomeTests.cs` | 15043-T |
| Payroll.FlexReExportCompareTests | +5 |  | `Payroll/FlexReExportCompareTests.cs` | 15043-T, 15070-T |
| Payroll.LeaverFlexTests | +4 |  | `Payroll/LeaverFlexTests.cs` | 15043-T |
| Payroll.MembershipCutPayLinesTests | +1 |  | `Payroll/MembershipCutPayLinesTests.cs` | 15043-T |
| Payroll.OkTransitionFlexChainTests | +1 |  | `Payroll/OkTransitionFlexChainTests.cs` | 15043-T, 15070-T |
| Payroll.PayrollExportEventMirrorTests | +2 |  | `Payroll/PayrollExportEventMirrorTests.cs` | 15043-T |
| Payroll.PayrollExportRecordTests | +1 |  | `Payroll/PayrollExportRecordTests.cs` | 15043-T |
| Payroll.PayrollF1RetiredTests | +2 |  | `Payroll/PayrollF1RetiredTests.cs` | 15070-T |
| Payroll.PayrollHostRealEngineTests | +1 | -1 | `Payroll/PayrollHostRealEngineTests.cs` | 15030-T, 15070-T |
| Payroll.PayrollHostRecalcBlockedTests | +5 | -5 | `Payroll/PayrollHostRecalcBlockedTests.cs` | 15070-T |
| Payroll.PayrollHostWeeklyTests | +4 | -10 | `Payroll/PayrollHostWeeklyTests.cs` | 15070-T |
| Payroll.PayrollReadersReadBackTests | +2 |  | `Payroll/PayrollReadersReadBackTests.cs` | 15013-T |
| Payroll.PositionOverrideDeactivationPayrollTests | +1 | -1 | `Payroll/PositionOverrideDeactivationPayrollTests.cs` | 15031-T, 15041-T, 15073-T |
| Payroll.PriorMonthExportRaceHostTests | +1 | -1 | `Payroll/PriorMonthExportRaceTests.cs` | 15070, 15070-T |
| Payroll.PriorMonthExportRaceTests | +1 | -1 | `Payroll/PriorMonthExportRaceTests.cs` | 15070, 15070-T |
| Payroll.Qual284RegisterExampleTests | +9 |  | `Payroll/Qual284RegisterExampleTests.cs` | 15002-T, 15006 |
| Payroll.Qual284ZeroUseTests | +2 |  | `Payroll/Qual284ZeroUseTests.cs` | 15002-T, 15006 |
| Payroll.RecalcBlockedLiveRulesetTests | +2 | -1 | `Payroll/RecalcBlockedLiveRulesetTests.cs` | 15013-T, 15061-T, 15070, 15070-T |
| Payroll.ReplayAfterLiveEditsTests | +4 |  | `Payroll/ReplayAfterLiveEditsTests.cs` | 15051-T |
| Payroll.SchemeExitPlacementTests | +2 |  | `Payroll/SchemeExitPlacementTests.cs` | 15043-T |
| Payroll.SchemeExitTests | +6 |  | `Payroll/SchemeExitTests.cs` | 15043-T |
| Payroll.SkemaCellClearPayrollTests | +1 | -1 | `Payroll/SkemaCellClearPayrollTests.cs` | 15070, 15071-T |
| Payroll.SplitMonthHostTests | +2 | -2 | `Payroll/SplitMonthHostTests.cs` | 15030-T, 15070-T |
| Payroll.SplitMonthPayrollTests | +4 | -4 | `Payroll/SplitMonthPayrollTests.cs` | 15013-T, 15030-T, 15031-T, 15041-T, 15061-T, 15070, 15070-T, 15072-T |
| Payroll.StaleMonthWalkTests | +14 |  | `Payroll/StaleMonthWalkTests.cs` | 15044-T, 15070-T |
| Payroll.TransferPayrollBoundaryTests | +1 | -1 | `Payroll/TransferPayrollBoundaryTests.cs` | 15041-T, 15070-T |
| Payroll.WeeklyPayrollTests | +10 | -9 | `Payroll/WeeklyPayrollTests.cs` | 15013-T, 15030-T, 15031-T, 15041-T, 15061-T, 15070, 15070-T, 15073-T |
| RegressionTests | +4 | -3 | `RegressionTests.cs` | 15030-T, 15031-T, 15041, 15041-T, 15073, 15073-T, 15093, 15093-T |
| Security.OrchestratorTaskReadAuthorizationTests | +3 |  | `Security/OrchestratorTaskReadAuthorizationTests.cs` | 15074-T |
| Segmentation.ReplayFrozenInputsTests | +3 | -2 | `Segmentation/ReplayFrozenInputsTests.cs` | 15000-T, 15002-T, 15030-T, 15070, 15070-T |
| Segmentation.W0ManifestReplayTests | +1 |  | `Segmentation/W0ManifestReplayTests.cs` | 15013-T, 15030-T, 15043-T, 15070 |
| Skema.CustomaryDayEmployeeLockRaceTests | +1 |  | `Skema/CustomaryDayEmployeeLockRaceTests.cs` | 15051-T |
| Skema.ParkedSkemaSaveTests | +4 |  | `Skema/ParkedSkemaSaveTests.cs` | 15004-T |
| Skema.QuotaGateJudgedChangeTests | +10 |  | `Skema/QuotaGateJudgedChangeTests.cs` | 15003-T |
| Skema.QuotaUseRederivationTests | +4 |  | `Skema/QuotaUseRederivationTests.cs` | 15003-T, 15041-T |
| Skema.QuotaUseWriterCensusTests | +15 |  | `Skema/QuotaUseWriterCensusTests.cs` | 15004-T, 15051-T, 15072-T |
| Skema.SettledYearRederivationTests | +3 |  | `Skema/SettledYearRederivationTests.cs` | 15004-T, 15006 |
| Skema.SettledYearSkemaSaveTests | +12 |  | `Skema/SettledYearSkemaSaveTests.cs` | 15003-T |
| Skema.SettlementReversalRederivationTests | +8 |  | `Skema/SettlementReversalRederivationTests.cs` | 15004-T |
| Skema.SkemaDayAsPayCountsItTests | +19 |  | `Skema/SkemaDayAsPayCountsItTests.cs` | 15050, 15050-T |
| Skema.SkemaFullDayOnlyGuardTests | +6 | -1 | `Skema/SkemaFullDayOnlyGuardTests.cs` | 15003-T, 15006, 15050-T |
| Skema.SkemaSaveWorklistOrderTests | +1 |  | `Skema/SkemaSaveWorklistOrderTests.cs` | 15011-T |
| TestSupport.FlexLedgerSeedDefaultStretchesTests | +6 |  | `TestSupport/FlexLedgerSeedDefaultStretchesTests.cs` | 15040-T, 15043-T |
| Worklist.BackdateWorklistEndpointTests | +6 | -5 | `Worklist/BackdateWorklistEndpointTests.cs` | 15071-T, 15092-T |
| Worklist.ConfigPublishHandOffTests | +4 | -4 | `Worklist/ConfigPublishHandOffTests.cs` | 15004-T, 15041-T, 15071-T |
| Worklist.CustomaryDaySettledYearReportTests | +1 |  | `Worklist/CustomaryDayRederivationWorklistTests.cs` | 15051, 15051-T |
| Worklist.CustomaryDayWorklistAheadTests | +2 |  | `Worklist/CustomaryDayWorklistTests.cs` | 15011-T, 15051-T, 15071-T |
| Worklist.CustomaryDayWorklistNarrowingTests | +7 |  | `Worklist/CustomaryDayRederivationWorklistTests.cs` | 15051, 15051-T |
| Worklist.CustomaryDayWorklistTests | +8 |  | `Worklist/CustomaryDayWorklistTests.cs` | 15011-T, 15051-T, 15071-T |
| Worklist.EmploymentWindowHandOffTests | +2 | -1 | `Worklist/EmploymentWindowHandOffTests.cs` | 15071-T, 15092, 15092-T |
| Worklist.HrBackdateWorklistRepositoryTests | +7 | -7 | `Worklist/HrBackdateWorklistRepositoryTests.cs` | 15011-T, 15012-T, 15071-T, 15092, 15092-T |
| Worklist.WorklistResidualBlockTests |  | -5 | `Worklist/WorklistResidualBlockTests.cs` | 15071-T, 15092-T |
