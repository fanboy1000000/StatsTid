# CI-W3 read list (S150, wave 3)

Run `50502982939` on `bb24d0d6` (`ci/s150-w3`, draft PR #104). Read by hand from the job logs and the trx files, never from the job colours.

## 1. Totals expected

- **Regression:** every fact passes except PIN-1's two (red by design); nothing not-executed, nothing skipped.
- **Unit:** 0 failed, 0 skipped. CI's count includes the Docker-gated Unit facts the local GATE leaves out (local `Category!=Docker` 2501).
- **DemoSeed:** 203.
- **Smoke:** 10. This includes `Orchestrator_WeeklyCalculationTask_RefusedByName_ComposedStack`, renamed in TASK-15074-T.
- **E2E:** 7.
- **vitest:** 1679.
- **docs:** green.

Each difference from CI-W2 (run `49524371895`: Regression 3,499 / 3,501, Unit 2577) is explained by name from W3's task reports.

## 2. PIN-1 (red by design)

- **Cut** both worlds' printed actual text from the Regression log.
- **Compare** with `cmp` against CI-W2's saved text:
  - `.claude/plans/s150/ci-w2/pin1-demo-2026-01-15.actual.txt` (87 lines);
  - `…/pin1-demo-2026-07-15.actual.txt` (92 lines).
- **Expected diff: none** (P-5's W3 cell; W3-8: no payslip moves in W3). Any changed line is a STOP until its cause is named.
- **Save** the new text under `.claude/plans/s150/ci-w3/`.

## 3. PIN-2

`ConfigSeedParityTests.EveryCompiledAgreementOkPosition_DatabaseConfigEqualsCompiled` passes. It is set equality between the compiled and seeded override keys, both empty (15072-T; W3-13).

## 4. The acceptance criteria, by named facts

| AC | Read | Source of the names |
|---|---|---|
| **AC-3.3** | `ProfileMigrationTests` (re-pinned) | 15041-T (W2); re-read here |
| **AC-3.4** | the TASK-15070 stack's named facts, including `PriorMonthExportRaceTests`, WP9 and the May 2026 fact | `reports/TASK-15070-T-report.md` and its fix reports |
| **AC-3.5** | TASK-15071-T's named facts (`ReopenWritesNoWorklistRowTests` and the worklist classes) | `reports/TASK-15071-T-report.md` and its fix reports |
| **AC-3.6** | TASK-15072-T's named facts: PIN-2, G1/G4, the two PreWaveOne facts, the re-pins on `WeeklyNormHours` | `reports/TASK-15072-T-report.md` and its fix reports |
| **AC-3.7** | TASK-15092-T's named facts (`BackdateWorklistS144SchemaTests`, `BackdateWorklistEndpointTests`, `TransferHandOffTests`) | `reports/TASK-15092-T-report.md` and its fix reports |
| **AC-3.8** | TASK-15093-T's facts (non-Docker; already green locally): `EngineConfigRequiredTests`, `MonthlyCoreRouteTests`, `RegressionTests` chains | `reports/TASK-15093-T-report.md`, `…-fix-c1-report.md` |
| **AC-3.9** | TASK-15098-T's census facts (`AgreementConfigSaveKeepsMembersTests`) | `reports/TASK-15098-T-report.md` and its fix report |
| **Smoke** | `Orchestrator_WeeklyCalculationTask_RefusedByName_ComposedStack` | `reports/TASK-15074-T-report.md` |

## 5. The TASK-15074 stack's five names (R-5a-187)

- `OrchestratorTaskReadAuthorizationTests.StoredTaskOfRetiredType_InScopeLocalAdmin_Returns404`
- `OrchestratorTaskReadAuthorizationTests.StoredTaskOfRetiredType_GlobalAdmin_Returns200`
- `OrchestratorTaskReadAuthorizationTests.RefusedRetiredTaskType_StoresNoTaskRecord`
- `TimeProviderRegistrationHostTests.Orchestrator_HostStarts_ValidatorResolves` (its file did not change in W3, so it is not in § 6; read it by name)
- Smoke: `Orchestrator_WeeklyCalculationTask_RefusedByName_ComposedStack`

## 6. Every Docker or Smoke class W3 changed (`git diff --diff-filter=AMR d52c7d71 bb24d0d6 -- tests`, filtered to classes with the Docker trait or the Smoke project)

Every fact in each class below executed and passed. This is read from the trx by class.

- `Regression/Approval/ReopenWritesNoWorklistRowTests.cs`
- `Regression/Compliance/RestCheckDatedConfigTests.cs`
- `Regression/Concurrency/AgreementConfigConcurrencyTests.cs`
- `Regression/Concurrency/AuditVersionTransitionTests.cs`
- `Regression/Concurrency/PayInputsLockCensusTests.cs`
- `Regression/Concurrency/PayInputsLockRaceTests.cs`
- `Regression/Concurrency/PositionOverrideConcurrencyTests.cs`
- `Regression/Config/AgreementConfigSaveKeepsMembersTests.cs`
- `Regression/Config/ConfigDateValidationTests.cs`
- `Regression/Config/DatedLookupScreenTests.cs`
- `Regression/Config/EntitlementConfigFullDayOnlyAdminTests.cs`
- `Regression/Config/PositionOverrideVersionReadTests.cs`
- `Regression/Config/S122CompensationVocabularyTests.cs`
- `Regression/Config/SameDayTieBreakTests.cs`
- `Regression/Contracts/S118AgreementConfigSpecRuntimeTests.cs`
- `Regression/Contracts/S118PositionOverrideSpecRuntimeTests.cs`
- `Regression/Contracts/S119ConfigSpecRuntimeTests.cs`
- `Regression/Contracts/S121EntitlementWriteSpecRuntimeTests.cs`
- `Regression/Contracts/S122CompensationCloneContractTests.cs`
- `Regression/Contracts/SEC032PositionOverrideAuthorizationTests.cs`
- `Regression/Contracts/SEC033AdminConfigValidationTests.cs`
- `Regression/Contracts/SEC034PositionOverrideIdentityImmutableTests.cs`
- `Regression/EmployeeProfile/EmployeeProfileSeederClosedProfileTests.cs`
- `Regression/Hosting/AgreementConfigCreateAtomicHttpTests.cs`
- `Regression/Hosting/AgreementConfigLifecycleAtomicHttpTests.cs`
- `Regression/Hosting/AgreementConfigPreconditionHttpTests.cs`
- `Regression/Hosting/PositionOverrideAtomicHttpTests.cs`
- `Regression/Hosting/PositionOverridePreconditionHttpTests.cs`
- `Regression/Hosting/TimeEntryRouteRetiredTests.cs`
- `Regression/Infrastructure/TxContractTests.cs`
- `Regression/Migrations/BackdateWorklistMigrationTests.cs`
- `Regression/Migrations/BackdateWorklistS144SchemaTests.cs`
- `Regression/Organisation/TransferHandOffTests.cs`
- `Regression/PayPin/ConfigSeedParityTests.cs`
- `Regression/Payroll/AgreementCodeMarqueeTests.cs`
- `Regression/Payroll/ChildSickCallHomePayrollTests.cs`
- `Regression/Payroll/CreatedPersonBackdatedPayrollTests.cs`
- `Regression/Payroll/EmployeeProfileForwardCalcAsOfTests.cs`
- `Regression/Payroll/EmployeeProfileMarqueeTests.cs`
- `Regression/Payroll/EmploymentEdgesTimelineTests.cs`
- `Regression/Payroll/EmploymentWindowLiveRulesetTests.cs`
- `Regression/Payroll/EmploymentWindowPayrollTests.cs`
- `Regression/Payroll/FlexLedgerHostHarness.cs`
- `Regression/Payroll/FlexLedgerHostTests.cs`
- `Regression/Payroll/FlexReExportCompareTests.cs`
- `Regression/Payroll/LocalProfileActivationKeyTests.cs`
- `Regression/Payroll/ManifestPersistenceHostTests.cs`
- `Regression/Payroll/OkTransitionFlexChainTests.cs`
- `Regression/Payroll/PayrollActivityTypeRefusalTests.cs`
- `Regression/Payroll/PayrollF1RetiredTests.cs`
- `Regression/Payroll/PayrollFourEyesRefusalTests.cs`
- `Regression/Payroll/PayrollHostRealEngineTests.cs`
- `Regression/Payroll/PayrollHostRecalcBlockedTests.cs`
- `Regression/Payroll/PayrollHostWeeklyTests.cs`
- `Regression/Payroll/PositionOverrideDeactivationPayrollTests.cs`
- `Regression/Payroll/PriorMonthExportRaceTests.cs`
- `Regression/Payroll/ProfileRecreatePayrollTests.cs`
- `Regression/Payroll/PublishedOnlyInForcePayrollTests.cs`
- `Regression/Payroll/RecalcBlockedLiveRulesetTests.cs`
- `Regression/Payroll/RecalculateDepartedSelfTests.cs`
- `Regression/Payroll/RetroactiveCorrectionManifestTests.cs`
- `Regression/Payroll/RetroactiveCorrectionTrailTests.cs`
- `Regression/Payroll/RetroactiveCorrectionWindowTests.cs`
- `Regression/Payroll/SameDayTieBreakPayrollTests.cs`
- `Regression/Payroll/SkemaCellClearPayrollTests.cs`
- `Regression/Payroll/SplitMonthHostTests.cs`
- `Regression/Payroll/SplitMonthPayrollTests.cs`
- `Regression/Payroll/StaleMonthWalkTests.cs`
- `Regression/Payroll/TransferPayrollBoundaryTests.cs`
- `Regression/Payroll/WeeklyPayrollTests.cs`
- `Regression/Security/OrchestratorTaskReadAuthorizationTests.cs`
- `Regression/Segmentation/DatedConfigBoundaryTests.cs`
- `Regression/Segmentation/FlexLedgerReplayTests.cs`
- `Regression/Segmentation/FrozenConfigReplayTests.cs`
- `Regression/Segmentation/ManifestProjectionRebuildPlanInputsTests.cs`
- `Regression/Segmentation/ProfileBoundaryHydrationTests.cs`
- `Regression/Segmentation/ReplayFrozenInputsTests.cs`
- `Regression/Segmentation/W0ManifestReplayTests.cs`
- `Regression/Skema/Adr032ConsumptionPinTests.cs`
- `Regression/Skema/QuotaUseWriterCensusTests.cs`
- `Regression/Worklist/BackdateWorklistEndpointTests.cs`
- `Regression/Worklist/ConfigPublishHandOffTests.cs`
- `Regression/Worklist/CustomaryDayWorklistTests.cs`
- `Regression/Worklist/EmploymentWindowHandOffTests.cs`
- `Regression/Worklist/HrBackdateWorklistRepositoryTests.cs`
- `Smoke/PayrollCalcAuditSmokeTests.cs`
- `Smoke/SmokeTests.cs`

**Deleted in W3** (absent from the trx by design): `Regression/Approval/ReopenFlagsNextMonthTests.cs`, `Regression/Worklist/WorklistResidualBlockTests.cs`, and six Unit files: `WeeklyContextTests`, `WeeklyCalculationPipelineFetchFailureTests`, `WeeklyPipelineOnCoreTests`, `MidWeekAgreementCheckSameCodeTests`, `NormPeriodWeeksConstantTests`, `BackdateWorklistResidualDerivationTests`.
