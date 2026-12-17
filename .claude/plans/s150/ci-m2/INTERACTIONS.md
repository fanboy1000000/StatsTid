# CI-M2 interaction data (TASK-15094, analysis step 2026-12-17)

Source: the authoritative local runs, `t15094/runs/<id>/summary.txt` (never the `*.reuse-1216` or `*.suspect-1216` folders). Base `d52c7d71`; baselines Unit 2577/2577, non-Docker 220/220. Every Docker red is "observed locally" (CI-M2 is the run of record). Reds whose message is an infrastructure fault (23505, 53100, deadlock) are kept apart as "doubtful" and are not counted. Predicted-but-not-observed reds are marked and are not used in the uniqueness arithmetic unless said.

15011-T L-25, L-26, L-27, L-29, L-30, L-30r also have a supplementary run (`runs/<id>.r12`, fresh mode, classes `CustomaryDayWorklistAheadTests`, `CustomaryDayWorklistNarrowingTests`, `CustomaryDaySettledYearReportTests`, plus `EmploymentWindowHandOffTests` for L-25; approved R1 and R2). Each red set below is the main run merged with its r12 run; the main run stays authoritative for every other class.

## 0. Findings that changed the data (status after R1 and R2)

1. **`CustomaryDayWorklistAheadTests`, `CustomaryDayWorklistNarrowingTests` and `CustomaryDaySettledYearReportTests` were in no filter.** The queue lines named `CustomaryDayWorklistTests` (a prefix that matches only that class) and `CustomaryDayRederivationWorklistTests` (a FILE name; the classes in it are the other two). The c3 facts `CustomOnSaturday2January_*` live in `CustomaryDayWorklistAheadTests` (Worklist/CustomaryDayWorklistTests.cs:281). So no main 15011-T run could see them, and the resume brief's "c3 fact is GREEN at d52c7d71" (method finding 3) was never observed (`runs/baseA/docker.trx`). **Resolved by the r12 runs:** the facts now have observed reds under L-26, L-27, L-29 and L-30r; L-30 leaves them green. Still unrun under the other 15011-T mutations (R3, not approved): L-6, L-7, L-11, L-12 and the 15023-T consumers of `CustomOfTheDay`.
2. **`15011-T_L-25`: the three 53100 reds of the overnight run were a disk fault**; the r12 run (all 12 `EmploymentWindowHandOffTests` green) confirms. They are dropped. The 15011-T fresh runs otherwise have no 23505 or 53100.
3. **`PayPin.DemoPayLinesPinTests` (PIN-1)** is not runnable locally (own containers, not shimmed). PIN-1 is red by design at `d52c7d71`: the CI-W2 repeat had Regression 3,499/3,501 and the two failures were PIN-1's, text byte-identical (SPRINT-150.md Handoff CI row, :154; :4177-4178). **Every CI-M2 run's frozen list therefore carries PIN-1's two facts (`World20260115_December2025_EqualsGolden`, `World20260715_June2026_EqualsGolden`) at their base text.** For 15023-T L-1 and L-8 PIN-1 is read by the "demo load failed" assertion text (:4178). `ReplayAfterLiveEditsTests` DID run locally (the flex-fixture classes in the M-19..M-42 runs); M-39's red there is a real assertion failure.

## 1. Per mutation: where it edits, its observed reds, its unique reds

Line numbers are `d52c7d71` (the first changed line of each hunk; the member is found by scanning up from it). "Unique among the mutations that ran the class" = no other mutation that ran the red's class produced it; a mutation that never ran the class might. (Predicted reds below close part of that gap.)

### M-16
- Edits: `src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs:1079` in HrFactsReachStart (declared at line 1063)
- Counts: unit 9 red of 2577; regnd 0 red of 220; docker 8 red of 47
- Observed reds (17):
  - Unit: `Unit.Worklist.HrFactsReachStartTests.ADayWhereARowEnds_IsTested_NotOnlyRowStarts` (StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs:188) — unique among the mutations that ran the class
  - Unit: `Unit.Worklist.HrFactsReachStartTests.Create_OffFrom1June_StartsOnSunday31May` (StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs:46) — unique among the mutations that ran the class
  - Unit: `Unit.Worklist.HrFactsReachStartTests.FirstDifferingDayWins_NotTheLastBoundary` (StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs:172) — unique among the mutations that ran the class
  - Unit: `Unit.Worklist.HrFactsReachStartTests.InPlaceUpdate_UndoOffFrom1June_StartsOnSunday31May` (StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs:87) — unique among the mutations that ran the class
  - Unit: `Unit.Worklist.HrFactsReachStartTests.Replace_OffFrom1JulyBecomesOffFrom15July_StartsOnTuesday30June` (StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs:130) — unique among the mutations that ran the class
  - Unit: `Unit.Worklist.HrFactsReachStartTests.Supersede_OnThenOffFrom1June_StartsOnSunday31May` (StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs:72) — unique among the mutations that ran the class
  - Unit: `Unit.Worklist.HrFactsReachStartTests.TheEarliestOfTwoDifferingBoundariesWins` (StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs:233) — unique among the mutations that ran the class
  - Unit: `Unit.Worklist.HrFactsReachStartTests.Void_OnlyRowOffFrom1July_StartsOnTuesday30June` (StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs:116) — unique among the mutations that ran the class
  - Unit: `Unit.Worklist.HrFactsReachStartTests.Void_ScheduledOffFrom1July_StartsOnTuesday30June` (StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs:102) — unique among the mutations that ran the class
  - Docker: `Regression.Config.HrFactsReachTests.ChangeFromMay_ListsEveryLaterExportedMonth_AheadOfTheCalendarToo` (StatsTid.Tests.Regression/Config/HrFactsReachTests.cs:162) — unique among the mutations that ran the class
  - Docker: `Regression.Config.HrFactsReachTests.ChangeWhollyInTheFuture_ListsTheMonthExportedAhead` (StatsTid.Tests.Regression/Config/HrFactsReachTests.cs:184) — unique among the mutations that ran the class
  - Docker: `Regression.Config.HrFactsReachTests.Create_OffFrom1June_ListsMay` (StatsTid.Tests.Regression/Config/HrFactsReachTests.cs:61) — unique among the mutations that ran the class
  - Docker: `Regression.Config.HrFactsReachTests.InPlaceUpdate_UndoOffFrom1June_ListsMay` (StatsTid.Tests.Regression/Config/HrFactsReachTests.cs:98) — unique among the mutations that ran the class
  - Docker: `Regression.Config.HrFactsReachTests.Replace_OffFrom1JulyBecomesOffFrom15July_ListsJune` (StatsTid.Tests.Regression/Config/HrFactsReachTests.cs:140) — unique among the mutations that ran the class
  - Docker: `Regression.Config.HrFactsReachTests.Supersede_OnThenOffFrom1June_ListsMay` (StatsTid.Tests.Regression/Config/HrFactsReachTests.cs:78) — unique among the mutations that ran the class
  - Docker: `Regression.Config.HrFactsReachTests.Void_ScheduledOffFrom1July_ListsJune` (StatsTid.Tests.Regression/Config/HrFactsReachTests.cs:120) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.SchemeExitPlacementTests.Backdated_IntoAnExportedJune_TheWorklistListsJune_JunesCorrectionWritesTheExit` (StatsTid.Tests.Regression/Payroll/SchemeExitPlacementTests.cs:97) — unique among the mutations that ran the class
- Unique reds: 17 (all marked UNIQUE above)

### M-19
- Edits: `src/Integrations/StatsTid.Integrations.Payroll/Services/PeriodCalculationService.cs:2473` in EnsurePayInputsUnchanged (declared at line 2463)
- Counts: unit 2 red of 2577; regnd 0 red of 220; docker 1 red of 82
- Observed reds (3):
  - Unit: `Unit.Payroll.MembershipRecheckTests.CustomAddedAfterTheCalculation_Refused` (StatsTid.Tests.Unit/Payroll/MembershipRecheckTests.cs:73) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.MembershipRecheckTests.CustomPaidModeEditedAfterTheCalculation_Refused` (StatsTid.Tests.Unit/Payroll/MembershipRecheckTests.cs:97) — unique among the mutations that ran the class
  - Docker: `Regression.Concurrency.MembershipCustomsRecheckTests.CustomEdit_TripsTheRecheck` (StatsTid.Tests.Regression/Concurrency/MembershipCustomsRecheckTests.cs:105) — unique among the mutations that ran the class
- Unique reds: 3 (`CustomAddedAfterTheCalculation_Refused`, `CustomPaidModeEditedAfterTheCalculation_Refused`, `CustomEdit_TripsTheRecheck`)

### M-25
- Edits: `docker/postgres/init.sql:4953` in CHECK payroll_export_records_balances_paired; `docker/postgres/init.sql:5522` in CHECK payroll_export_records_balances_paired
- Counts: unit 0 red of 2577; regnd 0 red of 220; dockerfresh 2 red of 65
- Observed reds (2):
  - Docker: `Regression.Migrations.HarnessDdlMatchesInitSqlTests.HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")` (StatsTid.Tests.Regression/Migrations/HarnessDdlMatchesInitSqlTests.cs:120) — shared with M-c2-1, M-c2-2a, M-c2-2b, M-c2-2c, M-c2-2d, M-c2-2d-null
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.LeaverWithNonZeroClosing_RefusedByCheck` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:196) — unique among the mutations that ran the class
- Unique reds: 1 (`LeaverWithNonZeroClosing_RefusedByCheck`)

### M-26
- Edits: `src/Integrations/StatsTid.Integrations.Payroll/Services/FlexLedgerOpening.cs:332` in Derive (declared at line 294)
- Counts: unit 1 red of 2577; regnd 0 red of 220; docker 3 red of 82
- Observed reds (4):
  - Unit: `Unit.Payroll.StaleMonthComparisonTests.EarliestDifferenceWins_TwoMonthsDiffer_TheEarlierIsNamed` (StatsTid.Tests.Unit/Payroll/StaleMonthComparisonTests.cs:207) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.StaleMonthWalkTests.Deep_MarchAndAprilExported_OffFromFirstMarch_MayNamesFebruaryThenMarchThenApril` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:179) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.StaleMonthWalkTests.InteriorOld_FebruaryMarchAprilAtPlus30_OffTenthToNineteenthFebruary_MayNamesFebruary_ThenInOrder` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:253) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.StaleMonthWalkTests.LateUndo_MayWithTheExit_JuneAndJulyExported_OnSavedAtFirstJune_AugustNamesMay` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:214) — shared with M-28, M-29
- Unique reds: 3 (`EarliestDifferenceWins_TwoMonthsDiffer_TheEarlierIsNamed`, `Deep_MarchAndAprilExported_OffFromFirstMarch_MayNamesFebruaryThenMarchThenApril`, `InteriorOld_FebruaryMarchAprilAtPlus30_OffTenthToNineteenthFebruary_MayNamesFebruary_ThenInOrder`)

### M-27
- Edits: `src/Integrations/StatsTid.Integrations.Payroll/Services/PeriodCalculationService.cs:1158` in DeriveFlexOpeningAtAdmissionAsync (declared at line 1131)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 2 red of 82
- Observed reds (2):
  - Docker: `Regression.Payroll.StaleMonthWalkTests.EmploymentDateCorrection_UnchangedMembership_RefusesNothing` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:297) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.StaleMonthWalkTests.HireOnTwentiethFebruary_OffTenthToFourteenth_MarchRefusesNothing_ALaterChangeNamesFebruary_ItsCorrectionClears` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:357) — shared with M-28
- Unique reds: 1 (`EmploymentDateCorrection_UnchangedMembership_RefusesNothing`)

### M-28
- Edits: `src/Integrations/StatsTid.Integrations.Payroll/Services/FlexLedgerOpening.cs:313` in Derive (declared at line 294)
- Counts: unit 3 red of 2577; regnd 0 red of 220; docker 8 red of 82
- Observed reds (11):
  - Unit: `Unit.Payroll.StaleMonthComparisonTests.Admission_BuildsTheTimelineFromTheRowsItHolds_OneMembershipRead_TheTimelineTheMonthFreezes` (StatsTid.Tests.Unit/Payroll/StaleMonthComparisonTests.cs:290) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.StaleMonthComparisonTests.CorrectionRecheck_ComparesTheStretches_AStaleEarlierMonthIsALedgerChange` (StatsTid.Tests.Unit/Payroll/StaleMonthComparisonTests.cs:352) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.StaleMonthComparisonTests.SIncluded_ADifferenceOnlyInTheLedgerStartMonth_NamesS_MBeingSPlusOne` (StatsTid.Tests.Unit/Payroll/StaleMonthComparisonTests.cs:141) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.StaleMonthWalkTests.ChangeInsideLedgerStartMonth_NamesS` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:327) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.StaleMonthWalkTests.HireOnTwentiethFebruary_OffTenthToFourteenth_MarchRefusesNothing_ALaterChangeNamesFebruary_ItsCorrectionClears` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:357) — shared with M-27
  - Docker: `Regression.Payroll.StaleMonthWalkTests.LateUndo_MayWithTheExit_JuneAndJulyExported_OnSavedAtFirstJune_AugustNamesMay` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:214) — shared with M-26, M-29
  - Docker: `Regression.Payroll.StaleMonthWalkTests.MidMonthLeaver_ALaterChangeToItsRecordedMonth_IsNamed_ItsCorrectionClears` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:393) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.StaleMonthWalkTests.OffSchemeMonthChainedFromANonZeroClosing_JulyNamesJune_NothingWritten` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:519) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.StaleMonthWalkTests.ReExportOfARecordedMonth_WithAStaleEarlierMonth_RefusedStale_NeverTheSameHashNoOp` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:554) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.StaleMonthWalkTests.Simple_FebruaryExported_OffFromFirstMarch_MarchNamesFebruary` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:146) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.StaleMonthWalkTests.Undo_JuneNamesMay` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:100) — shared with M-38
- Unique reds: 8 (all marked UNIQUE above)

### M-29
- Edits: `src/Integrations/StatsTid.Integrations.Payroll/Services/PayrollExportService.cs:374` in ExportAsync (declared at line 193)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 5 red of 82
- Observed reds (5):
  - Docker: `Regression.Payroll.SchemeExitPlacementTests.ForwardDated_OffFromThe1stOfJuly_JunesCalculationWritesTheExit_JulyIsOffScheme` (StatsTid.Tests.Regression/Payroll/SchemeExitPlacementTests.cs:62) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.SchemeExitTests.OffFromTheFirstMonth_LedgerStartZeroToZero_OffScheme` (StatsTid.Tests.Regression/Payroll/SchemeExitTests.cs:243) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.SchemeExitTests.OffMonth_OffSchemeZeroZero_RejoinChains` (StatsTid.Tests.Regression/Payroll/SchemeExitTests.cs:275) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.SchemeExitTests.OnOffOn_AcrossMonths_ExitInJune_JulyOffSchemeZero_AugustChainsZero_CorrectionOfJulyKeepsAllThree` (StatsTid.Tests.Regression/Payroll/SchemeExitTests.cs:151) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.StaleMonthWalkTests.LateUndo_MayWithTheExit_JuneAndJulyExported_OnSavedAtFirstJune_AugustNamesMay` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:214) — shared with M-26, M-28
- Unique reds: 4 (`ForwardDated_OffFromThe1stOfJuly_JunesCalculationWritesTheExit_JulyIsOffScheme`, `OffFromTheFirstMonth_LedgerStartZeroToZero_OffScheme`, `OffMonth_OffSchemeZeroZero_RejoinChains`, `OnOffOn_AcrossMonths_ExitInJune_JulyOffSchemeZero_AugustChainsZero_CorrectionOfJulyKeepsAllThree`)

### M-30
- Edits: `src/Infrastructure/StatsTid.Infrastructure/LocalAgreementProfileMigrator.cs:330` in RunMigrationAsync (declared at line 193)
- Counts: unit 0 red of 2577; regnd 0 red of 220; dockerfresh 2 red of 10
- Observed reds (2):
  - Docker: `Regression.Config.ProfileMigrationTests.RetiredFlexCapKey_AsTheOnlyKey_CreatesNoProfileRow` (StatsTid.Tests.Regression/Config/ProfileMigrationTests.cs:294) — unique among the mutations that ran the class
  - Docker: `Regression.Config.ProfileMigrationTests.RetiredFlexCapKey_IsDroppedByNameAndCounted_AlongsideALiveKey` (StatsTid.Tests.Regression/Config/ProfileMigrationTests.cs:255) — unique among the mutations that ran the class
- Unique reds: 2 (`RetiredFlexCapKey_AsTheOnlyKey_CreatesNoProfileRow`, `RetiredFlexCapKey_IsDroppedByNameAndCounted_AlongsideALiveKey`)

### M-34
- Edits: `src/Backend/StatsTid.Backend.Api/Endpoints/SkemaEndpoints.cs:2332` in the local function FindPaidAbsenceDayBoundBreachAsync (inside MapSkemaEndpoints, which starts at line 227)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 1 red of 47
- Observed reds (1):
  - Docker: `Regression.Skema.SkemaDayAsPayCountsItTests.PaidAbsenceOnHoliday_Refused` (StatsTid.Tests.Regression/Skema/SkemaDayAsPayCountsItTests.cs:136) — unique among the mutations that ran the class
- Unique reds: 1 (`PaidAbsenceOnHoliday_Refused`)

### M-38
- Edits: `src/Integrations/StatsTid.Integrations.Payroll/Services/PeriodCalculationService.cs:2282` in BuildMembershipTimeline (declared at line 2262)
- Counts: unit 5 red of 2577; regnd 0 red of 220; docker 3 red of 82
- Observed reds (8):
  - Unit: `Unit.Payroll.FlexMembershipStretchesTests.Stretches_TwoAdjacentFactsWithTheSameState_GiveOneRun` (StatsTid.Tests.Unit/Payroll/FlexMembershipStretchesTests.cs:85) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.MembershipBoundaryFreezeTests.MembershipChange_CutsTheMonth_AtTheChangeDay_AsAnEmployeeProfileChange` (StatsTid.Tests.Unit/Payroll/MembershipBoundaryFreezeTests.cs:54) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.MembershipBoundaryFreezeTests.RegimeOnlyRow_AndNullToExplicitOnRow_AddNoBoundary` (StatsTid.Tests.Unit/Payroll/MembershipBoundaryFreezeTests.cs:93) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.MembershipTimelineTests.FrozenTimeline_NullToExplicitOn_OneRun` (StatsTid.Tests.Unit/Payroll/MembershipTimelineTests.cs:240) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.MembershipTimelineTests.FrozenTimeline_RegimeOnlyRow_OneRun` (StatsTid.Tests.Unit/Payroll/MembershipTimelineTests.cs:213) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.StaleMonthWalkTests.NullToExplicitOn_RefusesNothing` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:449) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.StaleMonthWalkTests.RegimeOnlyEdit_RefusesNothing` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:425) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.StaleMonthWalkTests.Undo_JuneNamesMay` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:100) — shared with M-28
- Unique reds: 7 (all marked UNIQUE above)

### M-39
- Edits: `src/Integrations/StatsTid.Integrations.Payroll/Services/PeriodCalculationService.cs:3655` in ReplayAsync (declared at line 3619)
- Counts: unit 14 red of 2577; regnd 0 red of 220; docker 1 red of 82
- Observed reds (15):
  - Unit: `Unit.Payroll.FlexCapExceptionFreezeTests.Replay_SendsTheFrozenException_NeverAsksTheReader_AndNeedsNone` (StatsTid.Tests.Unit/Payroll/FlexCapExceptionFreezeTests.cs:195) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.MembershipBoundaryFreezeTests.W0Manifest_WithoutTheWaveOneMembers_Replays_OnAServiceWithNeitherReader` (StatsTid.Tests.Unit/Payroll/MembershipBoundaryFreezeTests.cs:496) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "FROM_TIME without a time")` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:231) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "HOURS without hours")` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:231) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "a missing entry")` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:231) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "closure day with a paid mode")` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:231) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "paid day off without a paid mode")` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:231) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "two entries on one date")` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:231) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "unknown kind")` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:231) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "unknown paid mode")` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:231) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "unknown part")` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:231) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.Replay_OfAProofWithoutCustoms_SendsAnEmptyCustomsList_AndNoMembership` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:124) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.Replay_SendsTheFrozenValues_NotTheLiveOnes` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:94) — unique among the mutations that ran the class
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.ValidCustomsList_PassesTheCheck_AndIsSent` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:258) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.ReplayAfterLiveEditsTests.ReplayOfARecordedMonth_AfterLiveEditsToCustomsMembershipAndOfficeHours_ReproducesIt` (StatsTid.Tests.Regression/Payroll/ReplayAfterLiveEditsTests.cs:79) — unique among the mutations that ran the class
- Unique reds: 15 (all marked UNIQUE above)

### M-42
- Edits: `src/Integrations/StatsTid.Integrations.Payroll/Services/FlexLedgerOpening.cs:318` in Derive (declared at line 294); `src/Integrations/StatsTid.Integrations.Payroll/Services/FlexLedgerOpening.cs:346` in Derive (declared at line 294)
- Counts: unit 1 red of 2577; regnd 0 red of 220; docker 1 red of 82
- Observed reds (2):
  - Unit: `Unit.Payroll.StaleMonthComparisonTests.NoEmployedDayMonth_IsSkipped_ItsSuccessorIsCompared` (StatsTid.Tests.Unit/Payroll/StaleMonthComparisonTests.cs:187) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.StaleMonthWalkTests.NoEmployedDayMonthWithMembershipChange_NotNamed_SuccessorCase4c` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:483) — unique among the mutations that ran the class
- Unique reds: 2 (`NoEmployedDayMonth_IsSkipped_ItsSuccessorIsCompared`, `NoEmployedDayMonthWithMembershipChange_NotNamed_SuccessorCase4c`)

### 15011-T_L-5
- Edits: `src/Backend/StatsTid.Backend.Api/Endpoints/CustomaryDayEndpoints.cs:476` in the customary-day void route lambda (inside MapCustomaryDayEndpoints)
- Counts: unit 0 red of 2577; regnd 1 red of 220; dockerfresh 1 red of 52
- Observed reds (2):
  - non-Docker: `Regression.Concurrency.PayInputsLockCallSiteCensusTests.EveryPayInputsLockCallSite_HasADisposition` (StatsTid.Tests.Regression/Concurrency/PayInputsLockCensusTests.cs:1483) — unique among the mutations that ran the class
  - Docker: `Regression.Concurrency.PayInputsLockCensusTests.CustomaryDayVoid_WaitsFirst_HoldsNothingElse` (StatsTid.Tests.Regression/Concurrency/PayInputsLockCensusTests.cs:781) — unique among the mutations that ran the class
- Unique reds: 2 (`EveryPayInputsLockCallSite_HasADisposition`, `CustomaryDayVoid_WaitsFirst_HoldsNothingElse`)

### 15011-T_L-6
- Edits: `src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs:2317` in WriteForCustomaryDayChangeAsync (declared at line 2234)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 0 red of 18; dockerfresh 5 red of 109
- Observed reds (5):
  - Docker: `Regression.Config.CustomaryDayVoidTests.VoidANotYetStartedCustom_InsideASettledYear_ListsTheSettledYear_OneTrigger` (StatsTid.Tests.Regression/Config/CustomaryDayVoidTests.cs:95) — shared with 15011-T_L-7
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.AgreementScopedCustom_ListsOnlyThatAgreementsEmployeesOfTheOrganisation` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:143) — shared with 15011-T_L-7, 15011-T_L-27
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.CreateWithdrawReinstate_EachWriteListsMarchAndTheSettledYear_OneTriggerEach` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:55) — shared with 15011-T_L-7, 15011-T_L-27
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:114) — shared with 15011-T_L-7, 15011-T_L-27, 15011-T_L-29
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.TwoSettledYearsOfDifferentTypes_AreAppendedInCanonicalOrder_AfterTheExportedMonth` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:201) — shared with 15011-T_L-25, 15011-T_L-27
- Unique reds: **none**
- Predicted, not observed: `Worklist.CustomaryDaySettledYearReportTests.CustomOverABookingInASettledYear_LandsTheSkipReportThenTheDatePrediction_NeverMerged`, `Worklist.CustomaryDayWorklistNarrowingTests.TheEndDateItself_IsListed`, `Worklist.CustomaryDayWorklistNarrowingTests.TheStartDateItself_IsListed`, `Worklist.CustomaryDayWorklistNarrowingTests.CustomOutrankedByAnotherOnTheDay_ListsNoRowForThatEmployee_ButListsTheOneItWins` — by reading, partial run: L-6 deletes the settled-year upsert (:2317). TheEndDateItself :204, TheStartDateItself :237 and, beyond the review's list, CustomOutrankedByAnotherOnTheDay :129 fail `Assert.Equal(2, rows.Count)` in AssertMarchAndSettledYearAsync (:348). The :39 fact is red either way: with no settled-year row `Assert.Single` fails, with only the skip report's row `Assert.Equal(2, year.Triggers.Count)` (:59) does. The transfer fact :272 and the Ahead facts stay green (no settled year in them).

### 15011-T_L-7
- Edits: `src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs:2251` in WriteForCustomaryDayChangeAsync (declared at line 2234)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 0 red of 18; dockerfresh 5 red of 109
- Observed reds (5):
  - Docker: `Regression.Config.CustomaryDayVoidTests.VoidANotYetStartedCustom_InsideASettledYear_ListsTheSettledYear_OneTrigger` (StatsTid.Tests.Regression/Config/CustomaryDayVoidTests.cs:95) — shared with 15011-T_L-6
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.AgreementScopedCustom_ListsOnlyThatAgreementsEmployeesOfTheOrganisation` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:143) — shared with 15011-T_L-6, 15011-T_L-27
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.BoundaryWeek_31March_IsPaidByApril_ListsAprilWithTheDayAsEffectiveFrom` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:173) — shared with 15011-T_L-11, 15011-T_L-12
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.CreateWithdrawReinstate_EachWriteListsMarchAndTheSettledYear_OneTriggerEach` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:55) — shared with 15011-T_L-6, 15011-T_L-27
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:114) — shared with 15011-T_L-6, 15011-T_L-27, 15011-T_L-29
- Unique reds: **none**
- Predicted, not observed: `Worklist.CustomaryDayWorklistAheadTests.CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary`, `Worklist.CustomaryDaySettledYearReportTests.CustomOverABookingInASettledYear_LandsTheSkipReportThenTheDatePrediction_NeverMerged`, `Worklist.CustomaryDayWorklistNarrowingTests.TheEndDateItself_IsListed`, `Worklist.CustomaryDayWorklistNarrowingTests.TheStartDateItself_IsListed`, `Worklist.CustomaryDayWorklistNarrowingTests.TransferToAnotherOrganisationAndBack_BookingOnADayInTheOtherOrganisation_IsUntouched_TheOneStillInTheWritersIsRecounted`, `Worklist.CustomaryDayWorklistNarrowingTests.CustomOutrankedByAnotherOnTheDay_ListsNoRowForThatEmployee_ButListsTheOneItWins` — by reading, partial run: L-7 gives the trigger a fresh Guid (HrBackdateWorklistRepository.cs:2251), so every fact that asserts the trigger's event id goes red in the three customs classes it never ran: the Ahead :297 fact (AssertTrigger :309), the SettledYearReport :39 fact (:73, :78: both triggers), TheEndDateItself :204 and TheStartDateItself :237 (through AssertMarchAndSettledYearAsync, :356), the transfer fact :272 (AssertTrigger :304), and, beyond the review's list, CustomOutrankedByAnotherOnTheDay :129 (same helper). Not predicted: the Ahead :327 fact and DayBefore/DayOnePast (no trigger assertion).

### 15011-T_L-8
- Edits: `src/Backend/StatsTid.Backend.Api/Endpoints/CustomaryDayEndpoints.cs:245` in the customary-day withdraw route lambda (inside MapCustomaryDayEndpoints)
- Counts: unit 0 red of 2577; regnd 0 red of 220; dockerfresh 1 red of 52
- Observed reds (1):
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.WithdrawFromAfterTheDay_ReachesNoDay_ListsNothing` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:248) — unique among the mutations that ran the class
- Unique reds: 1 (`WithdrawFromAfterTheDay_ReachesNoDay_ListsNothing`)

### 15011-T_L-9
- Edits: `src/Infrastructure/StatsTid.Infrastructure/CustomaryDayRepository.cs:138` in FindOverlapAsync (declared at line 131)
- Counts: unit 0 red of 2577; regnd 0 red of 220; dockerfresh 1 red of 17
- Observed reds (1):
  - Docker: `Regression.Config.CustomaryDayVoidTests.AVoidedCustom_NoLongerBlocksItsDay` (StatsTid.Tests.Regression/Config/CustomaryDayVoidTests.cs:142) — unique among the mutations that ran the class
- Unique reds: 1 (`AVoidedCustom_NoLongerBlocksItsDay`)

### 15011-T_L-10
- Edits: `src/Backend/StatsTid.Backend.Api/Endpoints/CustomaryDayEndpoints.cs:378` in the customary-day reinstate route lambda (inside MapCustomaryDayEndpoints)
- Counts: unit 0 red of 2577; regnd 0 red of 220; dockerfresh 1 red of 51
- Observed reds (1):
  - Docker: `Regression.Config.CustomaryDayOnRequestTests.OnRequestCustom_RefusedOnCreateAndUpdate` (StatsTid.Tests.Regression/Config/CustomaryDayOnRequestTests.cs:38) — unique among the mutations that ran the class
- Unique reds: 1 (`OnRequestCustom_RefusedOnCreateAndUpdate`)

### 15011-T_L-11
- Edits: `src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs:2276` in WriteForCustomaryDayChangeAsync (declared at line 2234)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 0 red of 18; dockerfresh 1 red of 109
- Observed reds (1):
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.BoundaryWeek_31March_IsPaidByApril_ListsAprilWithTheDayAsEffectiveFrom` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:173) — shared with 15011-T_L-7, 15011-T_L-12
- Unique reds: **none**

### 15011-T_L-12
- Edits: `src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs:2285` in WriteForCustomaryDayChangeAsync (declared at line 2234)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 0 red of 18; dockerfresh 1 red of 109
- Observed reds (1):
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.BoundaryWeek_31March_IsPaidByApril_ListsAprilWithTheDayAsEffectiveFrom` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:173) — shared with 15011-T_L-7, 15011-T_L-11
- Unique reds: **none**

### 15011-T_L-24
- Edits: `src/Backend/StatsTid.Backend.Api/Endpoints/SkemaEndpoints.cs:3717` in the Skema save route lambda (inside MapSkemaEndpoints): the settled-year worklist loop
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 1 red of 13
- Observed reds (1):
  - Docker: `Regression.Skema.SkemaSaveWorklistOrderTests.SettledYearsOfTwoTypes_ListedInCanonicalOrder_NotInRequestOrder` (StatsTid.Tests.Regression/Skema/SkemaSaveWorklistOrderTests.cs:40) — unique among the mutations that ran the class
- Unique reds: 1 (`SettledYearsOfTwoTypes_ListedInCanonicalOrder_NotInRequestOrder`)

### 15011-T_L-25
- Edits: `src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs:2315` in WriteForCustomaryDayChangeAsync (declared at line 2234)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 0 red of 18; dockerfresh 4 red of 109; supplementary r12 (fresh) 0 red of 22
- Observed reds (1):
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.TwoSettledYearsOfDifferentTypes_AreAppendedInCanonicalOrder_AfterTheExportedMonth` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:201) — shared with 15011-T_L-6, 15011-T_L-27
- Unique reds: **none**

### 15011-T_L-26
- Edits: `src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs:2281` in WriteForCustomaryDayChangeAsync (declared at line 2234)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 0 red of 18; dockerfresh 0 red of 109; supplementary r12 (fresh) 2 red of 10
- Observed reds (2):
  - Docker: `Regression.Worklist.CustomaryDayWorklistAheadTests.CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:327) — shared with 15011-T_L-27, 15011-T_L-29, 15011-T_L-30r
  - Docker: `Regression.Worklist.CustomaryDayWorklistAheadTests.CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:297) — shared with 15011-T_L-27, 15011-T_L-29
- Unique reds: **none**

### 15011-T_L-27
- Edits: `src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs:2277` in WriteForCustomaryDayChangeAsync (declared at line 2234)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 0 red of 18; dockerfresh 4 red of 109; supplementary r12 (fresh) 6 red of 10
- Observed reds (10):
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.AgreementScopedCustom_ListsOnlyThatAgreementsEmployeesOfTheOrganisation` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:143) — shared with 15011-T_L-6, 15011-T_L-7
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.CreateWithdrawReinstate_EachWriteListsMarchAndTheSettledYear_OneTriggerEach` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:55) — shared with 15011-T_L-6, 15011-T_L-7
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:114) — shared with 15011-T_L-6, 15011-T_L-7, 15011-T_L-29
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.TwoSettledYearsOfDifferentTypes_AreAppendedInCanonicalOrder_AfterTheExportedMonth` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:201) — shared with 15011-T_L-6, 15011-T_L-25
  - Docker: `Regression.Worklist.CustomaryDaySettledYearReportTests.CustomOverABookingInASettledYear_LandsTheSkipReportThenTheDatePrediction_NeverMerged` (StatsTid.Tests.Regression/Worklist/CustomaryDayRederivationWorklistTests.cs:39) — unique among the mutations that ran the class
  - Docker: `Regression.Worklist.CustomaryDayWorklistAheadTests.CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:327) — shared with 15011-T_L-26, 15011-T_L-29, 15011-T_L-30r
  - Docker: `Regression.Worklist.CustomaryDayWorklistAheadTests.CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:297) — shared with 15011-T_L-26, 15011-T_L-29
  - Docker: `Regression.Worklist.CustomaryDayWorklistNarrowingTests.CustomOutrankedByAnotherOnTheDay_ListsNoRowForThatEmployee_ButListsTheOneItWins` (StatsTid.Tests.Regression/Worklist/CustomaryDayRederivationWorklistTests.cs:129) — unique among the mutations that ran the class
  - Docker: `Regression.Worklist.CustomaryDayWorklistNarrowingTests.TheEndDateItself_IsListed` (StatsTid.Tests.Regression/Worklist/CustomaryDayRederivationWorklistTests.cs:204) — unique among the mutations that ran the class
  - Docker: `Regression.Worklist.CustomaryDayWorklistNarrowingTests.TheStartDateItself_IsListed` (StatsTid.Tests.Regression/Worklist/CustomaryDayRederivationWorklistTests.cs:237) — unique among the mutations that ran the class
- Unique reds: 4 (`CustomOverABookingInASettledYear_LandsTheSkipReportThenTheDatePrediction_NeverMerged`, `CustomOutrankedByAnotherOnTheDay_ListsNoRowForThatEmployee_ButListsTheOneItWins`, `TheEndDateItself_IsListed`, `TheStartDateItself_IsListed`)

### 15011-T_L-28
- Edits: `src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs:1486` in SelectExportedMonthsAsync (declared at line 1486); `src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs:1510` in SelectExportedMonthsAsync (declared at line 1486)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 1 red of 18; dockerfresh 4 red of 109
- Observed reds (5):
  - Docker: `Regression.EmployeeProfile.ScheduledProfileChangeEndpointTests.PUT_FutureDated_InALaterMonth_ListsTheMonthExportedAhead_NotTheEarlierOne` (StatsTid.Tests.Regression/EmployeeProfile/ScheduledProfileChangeEndpointTests.cs:556) — unique among the mutations that ran the class
  - Docker: `Regression.Worklist.HrBackdateWorklistRepositoryTests.WriteForExportedMonths_OpenEnded_From2December_ListsJanuaryExportedAhead_NotNovember` (StatsTid.Tests.Regression/Worklist/HrBackdateWorklistRepositoryTests.cs:1265) — shared with 15011-T_L-30
  - Docker: `Regression.Worklist.HrBackdateWorklistRepositoryTests.WriteForExportedMonths_OpenEnded_From2November_ListsNovemberAndJanuary_NothingForTheUnexportedDecember` (StatsTid.Tests.Regression/Worklist/HrBackdateWorklistRepositoryTests.cs:1291) — unique among the mutations that ran the class
  - Docker: `Regression.Worklist.HrBackdateWorklistRepositoryTests.WriteForExportedMonths_OpenEnded_ListsTheNextMonthExportedAhead_WithTheCurrentOnes` (StatsTid.Tests.Regression/Worklist/HrBackdateWorklistRepositoryTests.cs:1239) — unique among the mutations that ran the class
  - Docker: `Regression.Worklist.HrBackdateWorklistRepositoryTests.WriteForExportedMonths_OpenEnded_SelectsEveryExportedMonthFromTheChangesMonth_EvenOneExportedAhead` (StatsTid.Tests.Regression/Worklist/HrBackdateWorklistRepositoryTests.cs:172) — shared with 15011-T_L-30
- Unique reds: 3 (`PUT_FutureDated_InALaterMonth_ListsTheMonthExportedAhead_NotTheEarlierOne`, `WriteForExportedMonths_OpenEnded_From2November_ListsNovemberAndJanuary_NothingForTheUnexportedDecember`, `WriteForExportedMonths_OpenEnded_ListsTheNextMonthExportedAhead_WithTheCurrentOnes`)
- Predicted, not observed: `Config.HrFactsReachTests.ChangeFromMay_ListsEveryLaterExportedMonth_AheadOfTheCalendarToo`, `Config.HrFactsReachTests.ChangeWhollyInTheFuture_ListsTheMonthExportedAhead` — by reading, class run only under M-16: L-28 clips the open-ended reach at `FirstDayOfNextMonth(Today)`; the HR-facts write calls `WriteForExportedMonthsAsync` with `toExclusive: null` (HrBackdateWorklistRepository.cs:2473), and with the clock at 30 June 2026 July (exported ahead) is dropped. :162 expects May, June, July and loses July; :184 loses its only row.

### 15011-T_L-29
- Edits: `src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs:2277` in WriteForCustomaryDayChangeAsync (declared at line 2234)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 0 red of 18; dockerfresh 1 red of 109; supplementary r12 (fresh) 2 red of 10
- Observed reds (3):
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:114) — shared with 15011-T_L-6, 15011-T_L-7, 15011-T_L-27
  - Docker: `Regression.Worklist.CustomaryDayWorklistAheadTests.CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:327) — shared with 15011-T_L-26, 15011-T_L-27, 15011-T_L-30r
  - Docker: `Regression.Worklist.CustomaryDayWorklistAheadTests.CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:297) — shared with 15011-T_L-26, 15011-T_L-27
- Unique reds: **none**

### 15011-T_L-30
- Edits: `src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs:1497` in SelectExportedMonthsAsync (declared at line 1486)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 0 red of 18; dockerfresh 3 red of 109; supplementary r12 (fresh) 0 red of 10
- Observed reds (3):
  - Docker: `Regression.Worklist.BackdateWorklistEndpointTests.Resolve_ExportedMonth_TriggerOnFirstOfMonth_AsRecalculated_GlobalAdmin200_StampsEmptySet` (StatsTid.Tests.Regression/Worklist/BackdateWorklistEndpointTests.cs:386) — unique among the mutations that ran the class
  - Docker: `Regression.Worklist.HrBackdateWorklistRepositoryTests.WriteForExportedMonths_OpenEnded_From2December_ListsJanuaryExportedAhead_NotNovember` (StatsTid.Tests.Regression/Worklist/HrBackdateWorklistRepositoryTests.cs:1265) — shared with 15011-T_L-28
  - Docker: `Regression.Worklist.HrBackdateWorklistRepositoryTests.WriteForExportedMonths_OpenEnded_SelectsEveryExportedMonthFromTheChangesMonth_EvenOneExportedAhead` (StatsTid.Tests.Regression/Worklist/HrBackdateWorklistRepositoryTests.cs:172) — shared with 15011-T_L-28
- Unique reds: 1 (`Resolve_ExportedMonth_TriggerOnFirstOfMonth_AsRecalculated_GlobalAdmin200_StampsEmptySet`)

### 15011-T_L-30r
- Edits: `src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs:2411` in ExportedMonthsSelectedBy (declared at line 2409)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 0 red of 18; dockerfresh 0 red of 109; supplementary r12 (fresh) 1 red of 10
- Observed reds (1):
  - Docker: `Regression.Worklist.CustomaryDayWorklistAheadTests.CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:327) — shared with 15011-T_L-26, 15011-T_L-27, 15011-T_L-29
- Unique reds: **none**

### 15023-T_L-1
- Edits: `src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs:2710` in ExecuteSendAsync (declared at line 2375)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 12 red of 54
- Observed reds (12):
  - Docker: `Regression.Approval.SendCheckCalendarTests.AgreementChange_EachDayUsesTheAgreementInForceOnIt_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:296) — shared with 15023-T_L-6
  - Docker: `Regression.Approval.SendCheckCalendarTests.CustomCoveredDay_CountsInTotalAndCovered_AndIsNotMissing` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:82) — unique among the mutations that ran the class
  - Docker: `Regression.Approval.SendCheckCalendarTests.December24_EmptyWithWholePaidGivenToAllCustom_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:101) — unique among the mutations that ran the class
  - Docker: `Regression.Approval.SendCheckCalendarTests.December24_WholeDayClosureDay_Covers_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:136) — unique among the mutations that ran the class
  - Docker: `Regression.Approval.SendCheckCalendarTests.EmployeeApprove_ByIdAdapter_December24WithCustom_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:442) — unique among the mutations that ran the class
  - Docker: `Regression.Approval.SendCheckCalendarTests.June5_EmptyWithWholePaidGivenToAllCustom_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:64) — unique among the mutations that ran the class
  - Docker: `Regression.Approval.SendCheckCalendarTests.June5_RecurringWholePaidGivenToAllCustom_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:334) — shared with 15023-T_L-8
  - Docker: `Regression.Approval.SendCheckCalendarTests.Transfer_EachDayUsesTheOrganisationInForceOnIt_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:256) — shared with 15023-T_L-3
  - Docker: `Regression.Approval.SendCheckClosureDayTests.HalfTimer_ScaledHoursCustomFillingTheDay_Covers_Sent` (StatsTid.Tests.Regression/Approval/SendCheckClosureDayTests.cs:202) — unique among the mutations that ran the class
  - Docker: `Regression.Approval.SendCheckClosureDayTests.PaidFromTimeCustom_AtTheWindowsStart_Covers_Sent` (StatsTid.Tests.Regression/Approval/SendCheckClosureDayTests.cs:149) — unique among the mutations that ran the class
  - Docker: `Regression.Approval.SendCheckClosureDayTests.PaidHoursCustom_FillingTheDay_Covers_Sent` (StatsTid.Tests.Regression/Approval/SendCheckClosureDayTests.cs:113) — unique among the mutations that ran the class
  - Docker: `Regression.Approval.SendCheckClosureDayTests.WholeDayClosureDay_OnTheOnlyEmptyWeekday_MonthIsSent` (StatsTid.Tests.Regression/Approval/SendCheckClosureDayTests.cs:47) — unique among the mutations that ran the class
- Unique reds: 9 (all marked UNIQUE above)
- Predicted, not observed: `PayPin.DemoPayLinesPinTests.World20260115_December2025_EqualsGolden`, `PayPin.DemoPayLinesPinTests.World20260715_June2026_EqualsGolden` — DemoPayLinesPinTests builds its own container (not shimmed); PIN-1 is red by design at d52c7d71, so the reading is the "demo load failed" assertion text (SL:4177).

### 15023-T_L-2
- Edits: `src/Backend/StatsTid.Backend.Api/Services/CustomOfTheDay.cs:185` in ToPrecedenceInput (declared at line 173)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 1 red of 54
- Observed reds (1):
  - Docker: `Regression.Approval.SendCheckCalendarTests.December24_VoidedCustom_NotCovered` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:190) — unique among the mutations that ran the class
- Unique reds: 1 (`December24_VoidedCustom_NotCovered`)

### 15023-T_L-3
- Edits: `src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs:2267` in WithoutCustomCoveredDaysAsync (declared at line 2266); `src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs:2288` in WithoutCustomCoveredDaysAsync (declared at line 2266); `src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs:2711` in ExecuteSendAsync (declared at line 2375)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 2 red of 35
- Observed reds (2):
  - Docker: `Regression.Approval.SendCheckCalendarTests.Transfer_CustomsOnTheWrongSideOfTheTransfer_Refused` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:274) — unique among the mutations that ran the class
  - Docker: `Regression.Approval.SendCheckCalendarTests.Transfer_EachDayUsesTheOrganisationInForceOnIt_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:256) — shared with 15023-T_L-1
- Unique reds: 1 (`Transfer_CustomsOnTheWrongSideOfTheTransfer_Refused`)

### 15023-T_L-4
- Edits: `src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs:2277` in WithoutCustomCoveredDaysAsync (declared at line 2266)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 1 red of 35
- Observed reds (1):
  - Docker: `Regression.Approval.SendCheckCalendarTests.RecordGap_Refused422_NamingTheDay_NotAServerError` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:389) — unique among the mutations that ran the class
- Unique reds: 1 (`RecordGap_Refused422_NamingTheDay_NotAServerError`)

### 15023-T_L-5
- Edits: `src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs:2303` in WithoutCustomCoveredDaysAsync (declared at line 2266)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 6 red of 35
- Observed reds (6):
  - Docker: `Regression.Approval.SendCheckCalendarTests.December24_PartDayFromTime_NotCovered` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:149) — unique among the mutations that ran the class
  - Docker: `Regression.Approval.SendCheckCalendarTests.December24_PartDayHours_NotCovered` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:162) — unique among the mutations that ran the class
  - Docker: `Regression.Approval.SendCheckClosureDayTests.HalfTimer_ScaledHoursCustomNotFillingTheDay_Refused_NamingTheDay` (StatsTid.Tests.Regression/Approval/SendCheckClosureDayTests.cs:185) — unique among the mutations that ran the class
  - Docker: `Regression.Approval.SendCheckClosureDayTests.PaidFromTimeCustom_LeavingRoom_Refused_NamingTheDay` (StatsTid.Tests.Regression/Approval/SendCheckClosureDayTests.cs:166) — unique among the mutations that ran the class
  - Docker: `Regression.Approval.SendCheckClosureDayTests.PaidFromTimeCustom_OnAWeekdayWithNoWindow_Refused422_NeverA500` (StatsTid.Tests.Regression/Approval/SendCheckClosureDayTests.cs:222) — unique among the mutations that ran the class
  - Docker: `Regression.Approval.SendCheckClosureDayTests.PaidHoursCustom_LeavingRoom_Refused_NamingTheDay` (StatsTid.Tests.Regression/Approval/SendCheckClosureDayTests.cs:131) — unique among the mutations that ran the class
- Unique reds: 6 (`December24_PartDayFromTime_NotCovered`, `December24_PartDayHours_NotCovered`, `HalfTimer_ScaledHoursCustomNotFillingTheDay_Refused_NamingTheDay`, `PaidFromTimeCustom_LeavingRoom_Refused_NamingTheDay`, `PaidFromTimeCustom_OnAWeekdayWithNoWindow_Refused422_NeverA500`, `PaidHoursCustom_LeavingRoom_Refused_NamingTheDay`)

### 15023-T_L-6
- Edits: `src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs:2267` in WithoutCustomCoveredDaysAsync (declared at line 2266); `src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs:2298` in WithoutCustomCoveredDaysAsync (declared at line 2266); `src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs:2711` in ExecuteSendAsync (declared at line 2375)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 2 red of 35
- Observed reds (2):
  - Docker: `Regression.Approval.SendCheckCalendarTests.AgreementChange_CustomsOnTheWrongSideOfTheChange_Refused` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:314) — unique among the mutations that ran the class
  - Docker: `Regression.Approval.SendCheckCalendarTests.AgreementChange_EachDayUsesTheAgreementInForceOnIt_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:296) — shared with 15023-T_L-1
- Unique reds: 1 (`AgreementChange_CustomsOnTheWrongSideOfTheChange_Refused`)

### 15023-T_L-7
- Edits: `src/Backend/StatsTid.Backend.Api/Services/CustomOfTheDay.cs:184` in ToPrecedenceInput (declared at line 173)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 1 red of 54
- Observed reds (1):
  - Docker: `Regression.Approval.SendCheckCalendarTests.December24_WithdrawnCustom_NotCovered` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:351) — unique among the mutations that ran the class
- Unique reds: 1 (`December24_WithdrawnCustom_NotCovered`)

### 15023-T_L-8
- Edits: `src/Backend/StatsTid.Backend.Api/Services/CustomOfTheDay.cs:177` in ToPrecedenceInput (declared at line 173)
- Counts: unit 0 red of 2577; regnd 0 red of 220; docker 1 red of 54
- Observed reds (1):
  - Docker: `Regression.Approval.SendCheckCalendarTests.June5_RecurringWholePaidGivenToAllCustom_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:334) — shared with 15023-T_L-1
- Unique reds: **none**
- Predicted, not observed: `PayPin.DemoPayLinesPinTests.World20260115_December2025_EqualsGolden`, `PayPin.DemoPayLinesPinTests.World20260715_June2026_EqualsGolden` — as L-1.

### M-c2-1
- Edits: `docker/postgres/init.sql:4945` in CHECK payroll_export_records_balances_paired; `docker/postgres/init.sql:5514` in CHECK payroll_export_records_balances_paired
- Counts: unit 0 red of 2577; regnd 0 red of 220; dockerfresh 5 red of 65
- Observed reds (5):
  - Docker: `Regression.Migrations.HarnessDdlMatchesInitSqlTests.HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")` (StatsTid.Tests.Regression/Migrations/HarnessDdlMatchesInitSqlTests.cs:120) — shared with M-25, M-c2-2a, M-c2-2b, M-c2-2c, M-c2-2d, M-c2-2d-null
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.ForfeitedOrPaid_WithRemovedHoursZeroOrNull_RefusedByCheck(state: "FORFEITED", removed: null)` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:337) — unique among the mutations that ran the class
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.ForfeitedOrPaid_WithRemovedHoursZeroOrNull_RefusedByCheck(state: "PAID_1_1", removed: null)` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:337) — unique among the mutations that ran the class
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.LedgerRecord_WithNullRemovedOrDailyExcess_RefusedByCheck(which: "dailyExcess")` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:471) — unique among the mutations that ran the class
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.LedgerRecord_WithNullRemovedOrDailyExcess_RefusedByCheck(which: "removed")` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:471) — unique among the mutations that ran the class
- Unique reds: 4 (`ForfeitedOrPaid_WithRemovedHoursZeroOrNull_RefusedByCheck(state: "FORFEITED", removed: null)`, `ForfeitedOrPaid_WithRemovedHoursZeroOrNull_RefusedByCheck(state: "PAID_1_1", removed: null)`, `LedgerRecord_WithNullRemovedOrDailyExcess_RefusedByCheck(which: "dailyExcess")`, `LedgerRecord_WithNullRemovedOrDailyExcess_RefusedByCheck(which: "removed")`)

### M-c2-2a
- Edits: `docker/postgres/init.sql:4952` in CHECK payroll_export_records_balances_paired; `docker/postgres/init.sql:5521` in CHECK payroll_export_records_balances_paired
- Counts: unit 0 red of 2577; regnd 0 red of 220; dockerfresh 4 red of 65
- Observed reds (4):
  - Docker: `Regression.Migrations.HarnessDdlMatchesInitSqlTests.HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")` (StatsTid.Tests.Regression/Migrations/HarnessDdlMatchesInitSqlTests.cs:120) — shared with M-25, M-c2-1, M-c2-2b, M-c2-2c, M-c2-2d, M-c2-2d-null
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.ExitDate_OutsideTheRecordsMonth_RefusedByCheck(date: "2025-06-09")` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:489) — unique among the mutations that ran the class
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.ExitDate_OutsideTheRecordsMonth_RefusedByCheck(date: "2026-05-31")` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:489) — unique among the mutations that ran the class
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.ExitDate_OutsideTheRecordsMonth_RefusedByCheck(date: "2026-07-01")` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:489) — unique among the mutations that ran the class
- Unique reds: 3 (`ExitDate_OutsideTheRecordsMonth_RefusedByCheck(date: "2025-06-09")`, `ExitDate_OutsideTheRecordsMonth_RefusedByCheck(date: "2026-05-31")`, `ExitDate_OutsideTheRecordsMonth_RefusedByCheck(date: "2026-07-01")`)

### M-c2-2b
- Edits: `docker/postgres/init.sql:4958` in CHECK payroll_export_records_balances_paired; `docker/postgres/init.sql:5527` in CHECK payroll_export_records_balances_paired
- Counts: unit 0 red of 2577; regnd 0 red of 220; dockerfresh 4 red of 65
- Observed reds (4):
  - Docker: `Regression.Migrations.HarnessDdlMatchesInitSqlTests.HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")` (StatsTid.Tests.Regression/Migrations/HarnessDdlMatchesInitSqlTests.cs:120) — shared with M-25, M-c2-1, M-c2-2a, M-c2-2c, M-c2-2d, M-c2-2d-null
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.OffScheme_WithAnExitOrRemovedOrExcludedHours_RefusedByCheck(what: "dailyExcess")` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:510) — unique among the mutations that ran the class
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.OffScheme_WithAnExitOrRemovedOrExcludedHours_RefusedByCheck(what: "exit")` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:510) — unique among the mutations that ran the class
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.OffScheme_WithAnExitOrRemovedOrExcludedHours_RefusedByCheck(what: "removed")` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:510) — unique among the mutations that ran the class
- Unique reds: 3 (`OffScheme_WithAnExitOrRemovedOrExcludedHours_RefusedByCheck(what: "dailyExcess")`, `OffScheme_WithAnExitOrRemovedOrExcludedHours_RefusedByCheck(what: "exit")`, `OffScheme_WithAnExitOrRemovedOrExcludedHours_RefusedByCheck(what: "removed")`)

### M-c2-2c
- Edits: `docker/postgres/init.sql:4961` in CHECK payroll_export_records_balances_paired; `docker/postgres/init.sql:5530` in CHECK payroll_export_records_balances_paired
- Counts: unit 0 red of 2577; regnd 0 red of 220; dockerfresh 2 red of 65
- Observed reds (2):
  - Docker: `Regression.Migrations.HarnessDdlMatchesInitSqlTests.HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")` (StatsTid.Tests.Regression/Migrations/HarnessDdlMatchesInitSqlTests.cs:120) — shared with M-25, M-c2-1, M-c2-2a, M-c2-2b, M-c2-2d, M-c2-2d-null
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.Breach_WhenTheMonthEndsInAnExit_RefusedByCheck_ElseAccepted` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:531) — unique among the mutations that ran the class
- Unique reds: 1 (`Breach_WhenTheMonthEndsInAnExit_RefusedByCheck_ElseAccepted`)

### M-c2-2d
- Edits: `docker/postgres/init.sql:4948` in CHECK payroll_export_records_balances_paired; `docker/postgres/init.sql:5517` in CHECK payroll_export_records_balances_paired
- Counts: unit 0 red of 2577; regnd 0 red of 220; dockerfresh 2 red of 65
- Observed reds (2):
  - Docker: `Regression.Migrations.HarnessDdlMatchesInitSqlTests.HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")` (StatsTid.Tests.Regression/Migrations/HarnessDdlMatchesInitSqlTests.cs:120) — shared with M-25, M-c2-1, M-c2-2a, M-c2-2b, M-c2-2c, M-c2-2d-null
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.Stretches_MustMatchTheFormat_NullAndMalformedRefused_WellFormedAccepted` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:555) — shared with M-c2-2d-null
- Unique reds: **none**

### M-c2-2d-null
- Edits: `docker/postgres/init.sql:4947` in CHECK payroll_export_records_balances_paired; `docker/postgres/init.sql:5516` in CHECK payroll_export_records_balances_paired
- Counts: unit 0 red of 2577; regnd 0 red of 220; dockerfresh 3 red of 65
- Observed reds (3):
  - Docker: `Regression.Migrations.HarnessDdlMatchesInitSqlTests.HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")` (StatsTid.Tests.Regression/Migrations/HarnessDdlMatchesInitSqlTests.cs:120) — shared with M-25, M-c2-1, M-c2-2a, M-c2-2b, M-c2-2c, M-c2-2d
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.LedgerRecord_WithoutStretches_RefusedByCheck(stretches: null)` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:273) — unique among the mutations that ran the class
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.Stretches_MustMatchTheFormat_NullAndMalformedRefused_WellFormedAccepted` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:555) — shared with M-c2-2d
- Unique reds: 1 (`LedgerRecord_WithoutStretches_RefusedByCheck(stretches: null)`)

### 15044-T_L-7
- Edits: `src/Integrations/StatsTid.Integrations.Payroll/Services/PeriodCalculationService.cs:1245` in RecheckFlexOpeningUnderLockAsync (declared at line 1197)
- Counts: unit 1 red of 2577; regnd 0 red of 220; docker 1 red of 82
- Observed reds (2):
  - Unit: `Unit.Payroll.StaleMonthComparisonTests.Recheck_ALedgerStartBeforeTheTimeline_IsALedgerChange_NeverACutOutsideIt` (StatsTid.Tests.Unit/Payroll/StaleMonthComparisonTests.cs:384) — unique among the mutations that ran the class
  - Docker: `Regression.Payroll.FlexLedgerRaceTests.TwoFirstExports_EarlierMonthFirst_LaterGetsLedgerChanged_RetryChains` (StatsTid.Tests.Regression/Payroll/FlexLedgerRaceTests.cs:272) — unique among the mutations that ran the class
- Unique reds: 2 (`Recheck_ALedgerStartBeforeTheTimeline_IsALedgerChange_NeverACutOutsideIt`, `TwoFirstExports_EarlierMonthFirst_LaterGetsLedgerChanged_RetryChains`)

## 2. Shared reds (every pair whose observed red sets intersect)

- **All seven init.sql mutations (M-25, M-c2-1, 2a, 2b, 2c, 2d, 2d-null) share one red: `Migrations.HarnessDdlMatchesInitSqlTests.HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`** (observed under each). It is not counted in any pair below.
- M-25 / M-c2-1: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-25 / M-c2-2a: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-25 / M-c2-2b: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-25 / M-c2-2c: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-25 / M-c2-2d: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-25 / M-c2-2d-null: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-26 / M-28: 1 shared — `LateUndo_MayWithTheExit_JuneAndJulyExported_OnSavedAtFirstJune_AugustNamesMay`
- M-26 / M-29: 1 shared — `LateUndo_MayWithTheExit_JuneAndJulyExported_OnSavedAtFirstJune_AugustNamesMay`
- M-27 / M-28: 1 shared — `HireOnTwentiethFebruary_OffTenthToFourteenth_MarchRefusesNothing_ALaterChangeNamesFebruary_ItsCorrectionClears`
- M-28 / M-29: 1 shared — `LateUndo_MayWithTheExit_JuneAndJulyExported_OnSavedAtFirstJune_AugustNamesMay`
- M-28 / M-38: 1 shared — `Undo_JuneNamesMay`
- 15011-T_L-6 / 15011-T_L-7: 4 shared — `VoidANotYetStartedCustom_InsideASettledYear_ListsTheSettledYear_OneTrigger`, `AgreementScopedCustom_ListsOnlyThatAgreementsEmployeesOfTheOrganisation`, `CreateWithdrawReinstate_EachWriteListsMarchAndTheSettledYear_OneTriggerEach`, `RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow`
- 15011-T_L-6 / 15011-T_L-25: 1 shared — `TwoSettledYearsOfDifferentTypes_AreAppendedInCanonicalOrder_AfterTheExportedMonth`
- 15011-T_L-6 / 15011-T_L-27: 4 shared — `AgreementScopedCustom_ListsOnlyThatAgreementsEmployeesOfTheOrganisation`, `CreateWithdrawReinstate_EachWriteListsMarchAndTheSettledYear_OneTriggerEach`, `RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow`, `TwoSettledYearsOfDifferentTypes_AreAppendedInCanonicalOrder_AfterTheExportedMonth`
- 15011-T_L-6 / 15011-T_L-29: 1 shared — `RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow`
- 15011-T_L-7 / 15011-T_L-11: 1 shared — `BoundaryWeek_31March_IsPaidByApril_ListsAprilWithTheDayAsEffectiveFrom`
- 15011-T_L-7 / 15011-T_L-12: 1 shared — `BoundaryWeek_31March_IsPaidByApril_ListsAprilWithTheDayAsEffectiveFrom`
- 15011-T_L-7 / 15011-T_L-27: 3 shared — `AgreementScopedCustom_ListsOnlyThatAgreementsEmployeesOfTheOrganisation`, `CreateWithdrawReinstate_EachWriteListsMarchAndTheSettledYear_OneTriggerEach`, `RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow`
- 15011-T_L-7 / 15011-T_L-29: 1 shared — `RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow`
- 15011-T_L-11 / 15011-T_L-12: 1 shared — `BoundaryWeek_31March_IsPaidByApril_ListsAprilWithTheDayAsEffectiveFrom`
- 15011-T_L-25 / 15011-T_L-27: 1 shared — `TwoSettledYearsOfDifferentTypes_AreAppendedInCanonicalOrder_AfterTheExportedMonth`
- 15011-T_L-26 / 15011-T_L-27: 2 shared — `CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn`, `CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary`
- 15011-T_L-26 / 15011-T_L-29: 2 shared — `CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn`, `CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary`
- 15011-T_L-26 / 15011-T_L-30r: 1 shared — `CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn`
- 15011-T_L-27 / 15011-T_L-29: 3 shared — `RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow`, `CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn`, `CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary`
- 15011-T_L-27 / 15011-T_L-30r: 1 shared — `CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn`
- 15011-T_L-28 / 15011-T_L-30: 2 shared — `WriteForExportedMonths_OpenEnded_From2December_ListsJanuaryExportedAhead_NotNovember`, `WriteForExportedMonths_OpenEnded_SelectsEveryExportedMonthFromTheChangesMonth_EvenOneExportedAhead`
- 15011-T_L-29 / 15011-T_L-30r: 1 shared — `CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn`
- 15023-T_L-1 / 15023-T_L-3: 1 shared — `Transfer_EachDayUsesTheOrganisationInForceOnIt_Sent`
- 15023-T_L-1 / 15023-T_L-6: 1 shared — `AgreementChange_EachDayUsesTheAgreementInForceOnIt_Sent`
- 15023-T_L-1 / 15023-T_L-8: 1 shared — `June5_RecurringWholePaidGivenToAllCustom_Sent`
- M-c2-1 / M-c2-2a: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-c2-1 / M-c2-2b: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-c2-1 / M-c2-2c: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-c2-1 / M-c2-2d: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-c2-1 / M-c2-2d-null: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-c2-2a / M-c2-2b: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-c2-2a / M-c2-2c: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-c2-2a / M-c2-2d: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-c2-2a / M-c2-2d-null: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-c2-2b / M-c2-2c: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-c2-2b / M-c2-2d: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-c2-2b / M-c2-2d-null: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-c2-2c / M-c2-2d: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-c2-2c / M-c2-2d-null: 1 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`
- M-c2-2d / M-c2-2d-null: 2 shared — `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`, `Stretches_MustMatchTheFormat_NullAndMalformedRefused_WellFormedAccepted`

## 3. Mutations without a unique red (R9), and what that forbids

A mutation X may sit in a CI run with a set S of others only if X has at least one red that no member of S produces. For each mutation with no unique red this lists each of its reds and who else produces it: X is safe in a run only if that run leaves out every producer of at least one of them. Mutations whose every red is also red under one other mutation Y are **subsets** of Y: they cannot share a run with Y.

- **15011-T_L-6**: no unique red. Each red and its other producers:
  - `VoidANotYetStartedCustom_InsideASettledYear_ListsTheSettledYear_OneTrigger`: 15011-T_L-7
  - `AgreementScopedCustom_ListsOnlyThatAgreementsEmployeesOfTheOrganisation`: 15011-T_L-7, 15011-T_L-27
  - `CreateWithdrawReinstate_EachWriteListsMarchAndTheSettledYear_OneTriggerEach`: 15011-T_L-7, 15011-T_L-27
  - `RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow`: 15011-T_L-7, 15011-T_L-27, 15011-T_L-29
  - `TwoSettledYearsOfDifferentTypes_AreAppendedInCanonicalOrder_AfterTheExportedMonth`: 15011-T_L-25, 15011-T_L-27
- **15011-T_L-7**: no unique red. Each red and its other producers:
  - `VoidANotYetStartedCustom_InsideASettledYear_ListsTheSettledYear_OneTrigger`: 15011-T_L-6
  - `AgreementScopedCustom_ListsOnlyThatAgreementsEmployeesOfTheOrganisation`: 15011-T_L-6, 15011-T_L-27
  - `BoundaryWeek_31March_IsPaidByApril_ListsAprilWithTheDayAsEffectiveFrom`: 15011-T_L-11, 15011-T_L-12
  - `CreateWithdrawReinstate_EachWriteListsMarchAndTheSettledYear_OneTriggerEach`: 15011-T_L-6, 15011-T_L-27
  - `RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow`: 15011-T_L-6, 15011-T_L-27, 15011-T_L-29
- **15011-T_L-11**: no unique red. Each red and its other producers:
  - `BoundaryWeek_31March_IsPaidByApril_ListsAprilWithTheDayAsEffectiveFrom`: 15011-T_L-7, 15011-T_L-12
  - subset of: 15011-T_L-7, 15011-T_L-12 (cannot share a run with any of these)
- **15011-T_L-12**: no unique red. Each red and its other producers:
  - `BoundaryWeek_31March_IsPaidByApril_ListsAprilWithTheDayAsEffectiveFrom`: 15011-T_L-7, 15011-T_L-11
  - subset of: 15011-T_L-7, 15011-T_L-11 (cannot share a run with any of these)
- **15011-T_L-25**: no unique red. Each red and its other producers:
  - `TwoSettledYearsOfDifferentTypes_AreAppendedInCanonicalOrder_AfterTheExportedMonth`: 15011-T_L-6, 15011-T_L-27
  - subset of: 15011-T_L-6, 15011-T_L-27 (cannot share a run with any of these)
- **15011-T_L-26**: no unique red. Each red and its other producers:
  - `CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn`: 15011-T_L-27, 15011-T_L-29, 15011-T_L-30r
  - `CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary`: 15011-T_L-27, 15011-T_L-29
  - subset of: 15011-T_L-27, 15011-T_L-29 (cannot share a run with any of these)
- **15011-T_L-29**: no unique red. Each red and its other producers:
  - `RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow`: 15011-T_L-6, 15011-T_L-7, 15011-T_L-27
  - `CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn`: 15011-T_L-26, 15011-T_L-27, 15011-T_L-30r
  - `CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary`: 15011-T_L-26, 15011-T_L-27
  - subset of: 15011-T_L-27 (cannot share a run with any of these)
- **15011-T_L-30r**: no unique red. Each red and its other producers:
  - `CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn`: 15011-T_L-26, 15011-T_L-27, 15011-T_L-29
  - subset of: 15011-T_L-26, 15011-T_L-27, 15011-T_L-29 (cannot share a run with any of these)
- **15023-T_L-8**: no unique red. Each red and its other producers:
  - `June5_RecurringWholePaidGivenToAllCustom_Sent`: 15023-T_L-1
  - subset of: 15023-T_L-1 (cannot share a run with any of these)
- **M-c2-2d**: no unique red. Each red and its other producers:
  - `HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")`: M-25, M-c2-1, M-c2-2a, M-c2-2b, M-c2-2c, M-c2-2d-null
  - `Stretches_MustMatchTheFormat_NullAndMalformedRefused_WellFormedAccepted`: M-c2-2d-null
  - subset of: M-c2-2d-null (cannot share a run with any of these)

**A run is valid when every member has at least one red that no other member produces.** The hard pairs, by observed reds only, are those where one set lies wholly inside the other: the inner mutation then has no red of its own in any run that holds both, so the two never share a run. Mutations in section 3 that are inside nothing (L-6, L-7, L-26-by-prediction) are not barred from pairs, only from sets that cover all of their reds (check each red's producers above).

- 15011-T_L-11 is inside 15011-T_L-7
- 15011-T_L-11 is inside 15011-T_L-12
- 15011-T_L-12 is inside 15011-T_L-7
- 15011-T_L-12 is inside 15011-T_L-11
- 15011-T_L-25 is inside 15011-T_L-6
- 15011-T_L-25 is inside 15011-T_L-27
- 15011-T_L-26 is inside 15011-T_L-27
- 15011-T_L-26 is inside 15011-T_L-29
- 15011-T_L-29 is inside 15011-T_L-27
- 15011-T_L-30r is inside 15011-T_L-26
- 15011-T_L-30r is inside 15011-T_L-27
- 15011-T_L-30r is inside 15011-T_L-29
- 15023-T_L-8 is inside 15023-T_L-1
- M-c2-2d is inside M-c2-2d-null

The only reds left that are predicted, not observed, are the two PIN-1 facts of 15023-T L-1 and L-8 (they share them; run apart, SL:4177). Everything else in this file is observed.

**R9 for the 15011-T set after R1 and R2 (the subset relations are in the list above):**
- Inside relations among the 15011-T set (inner mutation has no red of its own where the outer is present): L-11 and L-12 each inside the other and both inside L-7; L-25 inside L-6 and L-27; **L-26 inside L-27 and L-29 (both Ahead facts); L-30r inside L-26, L-27 and L-29 (the :327 Ahead fact); L-29 inside L-27 (Recurring and the two Ahead facts)**.
- 15011-T mutations with NO unique red: L-6, L-7, L-11, L-12, L-25, L-26, L-29, L-30r. With a unique red: L-5, L-8, L-9, L-10, L-24, L-27 (the SettledYearReport fact and three Narrowing facts: `TheEndDateItself_IsListed`, `TheStartDateItself_IsListed`, `CustomOutrankedByAnotherOnTheDay_...`), L-28, L-30 (the endpoint fact `Resolve_ExportedMonth_TriggerOnFirstOfMonth_...StampsEmptySet`).
- Consequence: L-26, L-29 and L-30r each need L-27 out of their run; L-26 and L-29 never share a run (L-26 is inside L-29); L-30r shares with neither L-26 nor L-29; L-29 may sit with L-26-free runs only. L-30 may sit with any of them.
- R-D86: CI-M2 carries both L-30 and L-30r. They mutate two live, different paths (`SelectExportedMonthsAsync`, the HR backdate selection; `ExportedMonthsSelectedBy`, the customs path), each with its own observed reds, and they share no red: they may sit in one run.

## 4. Textual conflicts (`git apply --check` of one after the other, both orders; same-file pairs only)

Pairs that do not apply together (each is conflicting in both orders): 
- 15011-T_L-11 + 15011-T_L-27
- 15011-T_L-11 + 15011-T_L-29
- 15011-T_L-25 + 15011-T_L-6
- 15011-T_L-27 + 15011-T_L-29
- 15023-T_L-1 + 15023-T_L-3
- 15023-T_L-1 + 15023-T_L-6
- 15023-T_L-2 + 15023-T_L-7
- 15023-T_L-3 + 15023-T_L-4
- 15023-T_L-3 + 15023-T_L-6
- M-25 + M-c2-2a
- M-c2-1 + M-c2-2d
- M-c2-1 + M-c2-2d-null
- M-c2-2b + M-c2-2c
- M-c2-2d + M-c2-2d-null

Every other pair of patches that touch the same file applies in both orders (`t15094/pairs.txt`, 235 lines).

## 5. Masking, by reading the code

## 4b. R-D86 (the Orchestrator's ruling on 15011-T L-30 and L-30r)

CI-M2 carries both. L-30 (HrBackdateWorklistRepository.cs:1497, `SelectExportedMonthsAsync`) has 3 observed reds on the HR backdate selection and none in the customs classes. L-30r (:2411, `ExportedMonthsSelectedBy`) has one observed red, the c3 fact `CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn`, which L-30 leaves green. No shared red, no textual conflict listed.

- (reasoned) **15023-T L-1 masks L-2..L-7.** L-1 does not call `WithoutCustomCoveredDaysAsync` at all, so no custom covers any day; the facts L-2..L-7 turn red (voided / withdrawn custom not covered, wrong side of a transfer or agreement change, part-day not covered, record gap) all expect a REFUSAL and stay green when nothing is covered. Consistent with the observed sets: none of L-2..L-7's reds is in L-1's set. L-8's one red is inside L-1's. L-1 runs alone (as EXPECTED.md of W2A says).
- (reasoned) **15011-T L-6 against L-7 (and L-25).** L-6 deletes the settled-year upsert; L-7 changes the trigger's event id; four reds are common (observed). L-6 alone additionally reddens `TwoSettledYearsOfDifferentTypes_...`, L-7 alone `BoundaryWeek_31March_...` (observed). Run together, the shared four are attributable to either; the two single-owner reds still tell them apart. L-6/L-25 conflict textually.
- (reasoned) **15011-T L-26, L-27, L-29 (examined-until bound), L-11 (first-examined), L-12, L-30r.** L-26, L-27, L-29 each shorten the same upper bound, so the union of two is the same as the shorter one: they cannot be told apart in one run (and L-27/L-29, L-11/L-27, L-11/L-29 conflict textually). L-30r and L-12 both narrow the month selection; either hides the other where they bite the same day.
- (reasoned) **M-26 / M-28 / M-42 (same function, `FlexLedgerOpening`).** M-28 starts the walk after the ledger start, M-26 compares stretches for P only, M-42 moves the employed-in skip. Textually they stack. M-26 limits the stretch compare to P, so a stretch difference in S or an interior month that M-28's reds depend on is not compared either way: stacking M-26 with M-28 or M-42 changes which month is named first. Shared reds already observed: LateUndo (M-26, M-28, M-29), HireOnTwentieth (M-27, M-28).
- (reasoned) **M-38 against M-26/27/28/42 and M-19.** M-38 changes the frozen timeline those facts and M-19's recheck run through (census section 3). Observed: it adds `Undo_JuneNamesMay` (shared with M-28), nothing for M-26/27/42. Keep it out of any run carrying them unless the extras are accepted.
- (reasoned) **M-28 and M-29 (same run), and the init.sql mutations.** M-28's red `OffSchemeMonthChainedFromANonZeroClosing_JulyNamesJune_NothingWritten` is a CHECK violation (`23514 payroll_export_records_balances_paired`) when M-28 runs alone: its row opens at 5.00 and the OFF_SCHEME zero-zero branch refuses it. M-c2-2b keeps that zero-zero branch, so it would NOT remove the red. What changes the reading is M-29: it writes the OFF_SCHEME month with no balances, which the CHECK's all-null branch accepts, so July answers 200 and the fact fails at StaleMonthWalkTests.cs:531 on the 409 assertion instead of on 23514. The fact stays red either way; only the message differs.
- (reasoned) **M-29 against M-25 / M-c2-*.** None expected: M-29 writes a record with null balances, the CHECK has a branch for it; no M-29 red is a CHECK fault (observed: all 409 or value mismatches).
- (reasoned) **M-25 and the M-c2 set.** Every clause mutation only LOOSENS the CHECK, and each fact refuses one chosen row; stacking two non-conflicting clause mutations cannot turn the other's refused row into an accepted one except where both clauses refuse that same row (the ExitDate rows refuse by the BETWEEN clause alone; the LEAVER closing row refuses by M-25's clause alone). Conflicts are textual: M-25/2a, 1/2d, 1/2d-null, 2d/2d-null, 2b/2c.
- (observed) **M-34 against its own second check.** The census feared R-5a-142's second check would mask M-34; it does not (reads the same `plannedHours`). Red `PaidAbsenceOnHoliday_Refused` observed.
