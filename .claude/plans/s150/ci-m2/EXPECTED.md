# CI-M2 expected reds (TASK-15094, frozen at `d52c7d71`, analysis step 2026-12-17)

One section per mutation, in the shape of `ci-m0/EXPECTED-runs.md`. A run's frozen list is every fact the mutation turns red, in any suite. "Observed locally" = seen red on the local PostgreSQL 16 cluster, fresh database per Docker class where the class needs it (CI-M2 is the run of record). "Predicted, not observed" says why. Reds with an infrastructure message are not frozen: they are listed under "doubtful".

15011-T L-25, L-26, L-27, L-29, L-30, L-30r also have a supplementary run (`runs/<id>.r12`, fresh mode, classes `CustomaryDayWorklistAheadTests`, `CustomaryDayWorklistNarrowingTests`, `CustomaryDaySettledYearReportTests`, plus `EmploymentWindowHandOffTests` for L-25; approved R1 and R2). Each red set below is the main run merged with its r12 run; the main run stays authoritative for every other class.

**Class coverage caveat.** The class lists below are `FullyQualifiedName~` prefixes. `CustomaryDayRederivationWorklistTests` is a file name and matched nothing; `CustomaryDayWorklistAheadTests`, `CustomaryDayWorklistNarrowingTests` and `CustomaryDaySettledYearReportTests` were not selected by any MAIN 15011-T run (the r12 runs cover them for L-25, L-26, L-27, L-29, L-30, L-30r; L-6, L-7, L-11, L-12 are still unrun there), and the customs consumers of `CustomOfTheDay` (`CustomaryDayRederivationTests`, `QuotaUseWriterCensusTests`, `CustomaryDayEmployeeLockRaceTests`) were not run under 15023-T L-2, L-7, L-8. A 15011-T or 15023-T list below is therefore complete only for the classes it names; CI-M2 is the run of record and an unlisted red there is a census miss, not a defect, when the mutation explains it.

**PIN-1 is red by design at `d52c7d71`.** The CI-W2 repeat (run 49524371895) had Regression 3,499/3,501 and the two failures were `PayPin.DemoPayLinesPinTests.World20260115_December2025_EqualsGolden` and `World20260715_June2026_EqualsGolden`, text byte-identical (SPRINT-150.md Handoff CI row :154; :4177-4178). **Every CI-M2 run's frozen list carries these two facts at their base text**, whatever the run's mutations; they are not that run's reds. For 15023-T L-1 and L-8 PIN-1 is additionally read by the "demo load failed" assertion text (SPRINT-150.md:4178): a changed text, not the base one, is the mutation's red.

Baselines at `d52c7d71`: Unit 2577/2577, Regression `Category!=Docker` 220/220. Every mutation now has an observed red list (no empty list).

## M-16
- Patch: `.claude/plans/s150/ci-m2/M-16.patch`
- Rule it breaks: HR-facts reach start: `BackdateWorklistDerivation.HrFactsReachStart` returns the change day instead of the day before it, so an exit that ends on the last day of a month does not reach that month.
- Frozen red list:
  - Unit: `Unit.Worklist.HrFactsReachStartTests.ADayWhereARowEnds_IsTested_NotOnlyRowStarts` (StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs:188) — observed locally
  - Unit: `Unit.Worklist.HrFactsReachStartTests.Create_OffFrom1June_StartsOnSunday31May` (StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs:46) — observed locally
  - Unit: `Unit.Worklist.HrFactsReachStartTests.FirstDifferingDayWins_NotTheLastBoundary` (StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs:172) — observed locally
  - Unit: `Unit.Worklist.HrFactsReachStartTests.InPlaceUpdate_UndoOffFrom1June_StartsOnSunday31May` (StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs:87) — observed locally
  - Unit: `Unit.Worklist.HrFactsReachStartTests.Replace_OffFrom1JulyBecomesOffFrom15July_StartsOnTuesday30June` (StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs:130) — observed locally
  - Unit: `Unit.Worklist.HrFactsReachStartTests.Supersede_OnThenOffFrom1June_StartsOnSunday31May` (StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs:72) — observed locally
  - Unit: `Unit.Worklist.HrFactsReachStartTests.TheEarliestOfTwoDifferingBoundariesWins` (StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs:233) — observed locally
  - Unit: `Unit.Worklist.HrFactsReachStartTests.Void_OnlyRowOffFrom1July_StartsOnTuesday30June` (StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs:116) — observed locally
  - Unit: `Unit.Worklist.HrFactsReachStartTests.Void_ScheduledOffFrom1July_StartsOnTuesday30June` (StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs:102) — observed locally
  - Docker: `Regression.Config.HrFactsReachTests.ChangeFromMay_ListsEveryLaterExportedMonth_AheadOfTheCalendarToo` (StatsTid.Tests.Regression/Config/HrFactsReachTests.cs:162) — observed locally
  - Docker: `Regression.Config.HrFactsReachTests.ChangeWhollyInTheFuture_ListsTheMonthExportedAhead` (StatsTid.Tests.Regression/Config/HrFactsReachTests.cs:184) — observed locally
  - Docker: `Regression.Config.HrFactsReachTests.Create_OffFrom1June_ListsMay` (StatsTid.Tests.Regression/Config/HrFactsReachTests.cs:61) — observed locally
  - Docker: `Regression.Config.HrFactsReachTests.InPlaceUpdate_UndoOffFrom1June_ListsMay` (StatsTid.Tests.Regression/Config/HrFactsReachTests.cs:98) — observed locally
  - Docker: `Regression.Config.HrFactsReachTests.Replace_OffFrom1JulyBecomesOffFrom15July_ListsJune` (StatsTid.Tests.Regression/Config/HrFactsReachTests.cs:140) — observed locally
  - Docker: `Regression.Config.HrFactsReachTests.Supersede_OnThenOffFrom1June_ListsMay` (StatsTid.Tests.Regression/Config/HrFactsReachTests.cs:78) — observed locally
  - Docker: `Regression.Config.HrFactsReachTests.Void_ScheduledOffFrom1July_ListsJune` (StatsTid.Tests.Regression/Config/HrFactsReachTests.cs:120) — observed locally
  - Docker: `Regression.Payroll.SchemeExitPlacementTests.Backdated_IntoAnExportedJune_TheWorklistListsJune_JunesCorrectionWritesTheExit` (StatsTid.Tests.Regression/Payroll/SchemeExitPlacementTests.cs:97) — observed locally
- Unique red(s): `ADayWhereARowEnds_IsTested_NotOnlyRowStarts`, `Create_OffFrom1June_StartsOnSunday31May`, `FirstDifferingDayWins_NotTheLastBoundary`, `InPlaceUpdate_UndoOffFrom1June_StartsOnSunday31May`, `Replace_OffFrom1JulyBecomesOffFrom15July_StartsOnTuesday30June`, `Supersede_OnThenOffFrom1June_StartsOnSunday31May`, `TheEarliestOfTwoDifferingBoundariesWins`, `Void_OnlyRowOffFrom1July_StartsOnTuesday30June`, `Void_ScheduledOffFrom1July_StartsOnTuesday30June`, `ChangeFromMay_ListsEveryLaterExportedMonth_AheadOfTheCalendarToo`, `ChangeWhollyInTheFuture_ListsTheMonthExportedAhead`, `Create_OffFrom1June_ListsMay`, `InPlaceUpdate_UndoOffFrom1June_ListsMay`, `Replace_OffFrom1JulyBecomesOffFrom15July_ListsJune`, `Supersede_OnThenOffFrom1June_ListsMay`, `Void_ScheduledOffFrom1July_ListsJune`, `Backdated_IntoAnExportedJune_TheWorklistListsJune_JunesCorrectionWritesTheExit`
- Expected greens worth reading: EmployeeHrFactsTests (all green); the other Unit facts of HrFactsReachStartTests (7 of 16).
- Docker classes run: `HrFactsReachTests, EmployeeHrFactsTests, SchemeExitPlacementTests`
- Sent to CI-M2: PLAN:385, SL:3141, SL:7860

## M-19
- Patch: `.claude/plans/s150/ci-m2/M-19.patch`
- Rule it breaks: `EnsurePayInputsUnchanged` compares the configuration runs with `CustomaryDays = null`, so a custom edited after the calculation no longer trips the recheck.
- Frozen red list:
  - Unit: `Unit.Payroll.MembershipRecheckTests.CustomAddedAfterTheCalculation_Refused` (StatsTid.Tests.Unit/Payroll/MembershipRecheckTests.cs:73) — observed locally
  - Unit: `Unit.Payroll.MembershipRecheckTests.CustomPaidModeEditedAfterTheCalculation_Refused` (StatsTid.Tests.Unit/Payroll/MembershipRecheckTests.cs:97) — observed locally
  - Docker: `Regression.Concurrency.MembershipCustomsRecheckTests.CustomEdit_TripsTheRecheck` (StatsTid.Tests.Regression/Concurrency/MembershipCustomsRecheckTests.cs:105) — observed locally
- Unique red(s): `CustomAddedAfterTheCalculation_Refused`, `CustomPaidModeEditedAfterTheCalculation_Refused`, `CustomEdit_TripsTheRecheck`
- Expected greens worth reading: FlexCapExceptionRecheckTests green: TASK-15061's flex-cap-exception comparison does not mask the customs comparison, so `CustomEdit_TripsTheRecheck` still goes red.
- Docker classes run: reused-DB `StaleMonthWalkTests, SchemeExitTests, SchemeExitPlacementTests, FlexLedgerRaceTests, ReplayAfterLiveEditsTests, FlexLedgerHostTests, FlexLedgerStaleChainHostTests, FlexLedgerStaleChainRaceTests, FlexReExportCompareTests, FlexLedgerReplayTests, MembershipCustomsRecheckTests, FlexCapExceptionRecheckTests`
- Sent to CI-M2: PLAN:413, SL:2307, SL:2432, SL:3141

## M-25
- Patch: `.claude/plans/s150/ci-m2/M-25.patch`
- Rule it breaks: The CHECK `payroll_export_records_balances_paired` loses its LEAVER-closing clause (`flex_exit_kind IS DISTINCT FROM 'LEAVER' OR closing_balance = 0`), in both places in init.sql.
- Frozen red list:
  - Docker: `Regression.Migrations.HarnessDdlMatchesInitSqlTests.HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")` (StatsTid.Tests.Regression/Migrations/HarnessDdlMatchesInitSqlTests.cs:120) — observed locally
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.LeaverWithNonZeroClosing_RefusedByCheck` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:196) — observed locally
- Unique red(s): `LeaverWithNonZeroClosing_RefusedByCheck`
- Expected greens worth reading: `PayrollExportRecordCheckInitSqlTextTests` (non-Docker) stays green: both places are changed alike (220 of 220).
- Docker classes run: fresh-DB `PayrollExportRecordCheckTests, HarnessDdlMatchesInitSqlTests`
- Sent to CI-M2: PLAN:386, SL:5236, SL:5412

## M-26
- Patch: `.claude/plans/s150/ci-m2/M-26.patch`
- Rule it breaks: Stale-month walk compares the stretches for the month P only (`x == p`), not for the months between the ledger start and P.
- Frozen red list:
  - Unit: `Unit.Payroll.StaleMonthComparisonTests.EarliestDifferenceWins_TwoMonthsDiffer_TheEarlierIsNamed` (StatsTid.Tests.Unit/Payroll/StaleMonthComparisonTests.cs:207) — observed locally
  - Docker: `Regression.Payroll.StaleMonthWalkTests.Deep_MarchAndAprilExported_OffFromFirstMarch_MayNamesFebruaryThenMarchThenApril` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:179) — observed locally
  - Docker: `Regression.Payroll.StaleMonthWalkTests.InteriorOld_FebruaryMarchAprilAtPlus30_OffTenthToNineteenthFebruary_MayNamesFebruary_ThenInOrder` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:253) — observed locally
  - Docker: `Regression.Payroll.StaleMonthWalkTests.LateUndo_MayWithTheExit_JuneAndJulyExported_OnSavedAtFirstJune_AugustNamesMay` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:214) — observed locally
- Unique red(s): `EarliestDifferenceWins_TwoMonthsDiffer_TheEarlierIsNamed`, `Deep_MarchAndAprilExported_OffFromFirstMarch_MayNamesFebruaryThenMarchThenApril`, `InteriorOld_FebruaryMarchAprilAtPlus30_OffTenthToNineteenthFebruary_MayNamesFebruary_ThenInOrder`
- Expected greens worth reading: M-29's other reds stay green; ChangeInsideLedgerStartMonth_NamesS (M-28's) stays green under M-26.
- Docker classes run: reused-DB `StaleMonthWalkTests, SchemeExitTests, SchemeExitPlacementTests, FlexLedgerRaceTests, ReplayAfterLiveEditsTests, FlexLedgerHostTests, FlexLedgerStaleChainHostTests, FlexLedgerStaleChainRaceTests, FlexReExportCompareTests, FlexLedgerReplayTests, MembershipCustomsRecheckTests, FlexCapExceptionRecheckTests`
- Sent to CI-M2: PLAN:387; CARRY; SL:6038-6043

## M-27
- Patch: `.claude/plans/s150/ci-m2/M-27.patch`
- Rule it breaks: Admission builds the membership timeline with the employment dates added as off rows, so a hire-date correction with unchanged membership is wrongly refused.
- Frozen red list:
  - Docker: `Regression.Payroll.StaleMonthWalkTests.EmploymentDateCorrection_UnchangedMembership_RefusesNothing` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:297) — observed locally
  - Docker: `Regression.Payroll.StaleMonthWalkTests.HireOnTwentiethFebruary_OffTenthToFourteenth_MarchRefusesNothing_ALaterChangeNamesFebruary_ItsCorrectionClears` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:357) — observed locally
- Unique red(s): `EmploymentDateCorrection_UnchangedMembership_RefusesNothing`
- Docker classes run: reused-DB `StaleMonthWalkTests, SchemeExitTests, SchemeExitPlacementTests, FlexLedgerRaceTests, ReplayAfterLiveEditsTests, FlexLedgerHostTests, FlexLedgerStaleChainHostTests, FlexLedgerStaleChainRaceTests, FlexReExportCompareTests, FlexLedgerReplayTests, MembershipCustomsRecheckTests, FlexCapExceptionRecheckTests`
- Sent to CI-M2: PLAN:388; CARRY

## M-28
- Patch: `.claude/plans/s150/ci-m2/M-28.patch`
- Rule it breaks: Stale-month walk starts at the month after the ledger start (`s.AddMonths(1)`), so a change inside the ledger-start month is not named.
- Frozen red list:
  - Unit: `Unit.Payroll.StaleMonthComparisonTests.Admission_BuildsTheTimelineFromTheRowsItHolds_OneMembershipRead_TheTimelineTheMonthFreezes` (StatsTid.Tests.Unit/Payroll/StaleMonthComparisonTests.cs:290) — observed locally
  - Unit: `Unit.Payroll.StaleMonthComparisonTests.CorrectionRecheck_ComparesTheStretches_AStaleEarlierMonthIsALedgerChange` (StatsTid.Tests.Unit/Payroll/StaleMonthComparisonTests.cs:352) — observed locally
  - Unit: `Unit.Payroll.StaleMonthComparisonTests.SIncluded_ADifferenceOnlyInTheLedgerStartMonth_NamesS_MBeingSPlusOne` (StatsTid.Tests.Unit/Payroll/StaleMonthComparisonTests.cs:141) — observed locally
  - Docker: `Regression.Payroll.StaleMonthWalkTests.ChangeInsideLedgerStartMonth_NamesS` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:327) — observed locally
  - Docker: `Regression.Payroll.StaleMonthWalkTests.HireOnTwentiethFebruary_OffTenthToFourteenth_MarchRefusesNothing_ALaterChangeNamesFebruary_ItsCorrectionClears` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:357) — observed locally
  - Docker: `Regression.Payroll.StaleMonthWalkTests.LateUndo_MayWithTheExit_JuneAndJulyExported_OnSavedAtFirstJune_AugustNamesMay` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:214) — observed locally
  - Docker: `Regression.Payroll.StaleMonthWalkTests.MidMonthLeaver_ALaterChangeToItsRecordedMonth_IsNamed_ItsCorrectionClears` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:393) — observed locally
  - Docker: `Regression.Payroll.StaleMonthWalkTests.OffSchemeMonthChainedFromANonZeroClosing_JulyNamesJune_NothingWritten` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:519) — observed locally
  - Docker: `Regression.Payroll.StaleMonthWalkTests.ReExportOfARecordedMonth_WithAStaleEarlierMonth_RefusedStale_NeverTheSameHashNoOp` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:554) — observed locally
  - Docker: `Regression.Payroll.StaleMonthWalkTests.Simple_FebruaryExported_OffFromFirstMarch_MarchNamesFebruary` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:146) — observed locally
  - Docker: `Regression.Payroll.StaleMonthWalkTests.Undo_JuneNamesMay` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:100) — observed locally
- Unique red(s): `Admission_BuildsTheTimelineFromTheRowsItHolds_OneMembershipRead_TheTimelineTheMonthFreezes`, `CorrectionRecheck_ComparesTheStretches_AStaleEarlierMonthIsALedgerChange`, `SIncluded_ADifferenceOnlyInTheLedgerStartMonth_NamesS_MBeingSPlusOne`, `ChangeInsideLedgerStartMonth_NamesS`, `MidMonthLeaver_ALaterChangeToItsRecordedMonth_IsNamed_ItsCorrectionClears`, `OffSchemeMonthChainedFromANonZeroClosing_JulyNamesJune_NothingWritten`, `ReExportOfARecordedMonth_WithAStaleEarlierMonth_RefusedStale_NeverTheSameHashNoOp`, `Simple_FebruaryExported_OffFromFirstMarch_MarchNamesFebruary`
- Expected greens worth reading: Reading note for `OffSchemeMonthChainedFromANonZeroClosing_JulyNamesJune_NothingWritten`: alone, M-28 fails it with 23514 (the CHECK refuses the 5.00-opening OFF_SCHEME row). In a run with M-29 it fails at StaleMonthWalkTests.cs:531 on the 409 assertion instead (M-29 writes the OFF_SCHEME month without balances, the CHECK's all-null branch accepts it, July answers 200). Same fact, same red, different message: not a defect.
- Docker classes run: reused-DB `StaleMonthWalkTests, SchemeExitTests, SchemeExitPlacementTests, FlexLedgerRaceTests, ReplayAfterLiveEditsTests, FlexLedgerHostTests, FlexLedgerStaleChainHostTests, FlexLedgerStaleChainRaceTests, FlexReExportCompareTests, FlexLedgerReplayTests, MembershipCustomsRecheckTests, FlexCapExceptionRecheckTests`
- Sent to CI-M2: PLAN:389; CARRY

## M-29
- Patch: `.claude/plans/s150/ci-m2/M-29.patch`
- Rule it breaks: A wholly off month is written as a raw record: the balances are left null when the cap state is OFF_SCHEME, so the next month finds no recorded balances.
- Frozen red list:
  - Docker: `Regression.Payroll.SchemeExitPlacementTests.ForwardDated_OffFromThe1stOfJuly_JunesCalculationWritesTheExit_JulyIsOffScheme` (StatsTid.Tests.Regression/Payroll/SchemeExitPlacementTests.cs:62) — observed locally
  - Docker: `Regression.Payroll.SchemeExitTests.OffFromTheFirstMonth_LedgerStartZeroToZero_OffScheme` (StatsTid.Tests.Regression/Payroll/SchemeExitTests.cs:243) — observed locally
  - Docker: `Regression.Payroll.SchemeExitTests.OffMonth_OffSchemeZeroZero_RejoinChains` (StatsTid.Tests.Regression/Payroll/SchemeExitTests.cs:275) — observed locally
  - Docker: `Regression.Payroll.SchemeExitTests.OnOffOn_AcrossMonths_ExitInJune_JulyOffSchemeZero_AugustChainsZero_CorrectionOfJulyKeepsAllThree` (StatsTid.Tests.Regression/Payroll/SchemeExitTests.cs:151) — observed locally
  - Docker: `Regression.Payroll.StaleMonthWalkTests.LateUndo_MayWithTheExit_JuneAndJulyExported_OnSavedAtFirstJune_AugustNamesMay` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:214) — observed locally
- Unique red(s): `ForwardDated_OffFromThe1stOfJuly_JunesCalculationWritesTheExit_JulyIsOffScheme`, `OffFromTheFirstMonth_LedgerStartZeroToZero_OffScheme`, `OffMonth_OffSchemeZeroZero_RejoinChains`, `OnOffOn_AcrossMonths_ExitInJune_JulyOffSchemeZero_AugustChainsZero_CorrectionOfJulyKeepsAllThree`
- Expected greens worth reading: `StaleMonthWalkTests.Deep_MarchAndAprilExported_...` stays green under M-29 (the census's "at a later step" claim did not hold).
- Docker classes run: reused-DB `StaleMonthWalkTests, SchemeExitTests, SchemeExitPlacementTests, FlexLedgerRaceTests, ReplayAfterLiveEditsTests, FlexLedgerHostTests, FlexLedgerStaleChainHostTests, FlexLedgerStaleChainRaceTests, FlexReExportCompareTests, FlexLedgerReplayTests, MembershipCustomsRecheckTests, FlexCapExceptionRecheckTests`
- Sent to CI-M2: PLAN:390; CARRY; SL:5820, SL:5971

## M-30
- Patch: `.claude/plans/s150/ci-m2/M-30.patch`
- Rule it breaks: The profile migrator stops recognising the retired flex-cap key by name (it falls through to the generic path).
- Frozen red list:
  - Docker: `Regression.Config.ProfileMigrationTests.RetiredFlexCapKey_AsTheOnlyKey_CreatesNoProfileRow` (StatsTid.Tests.Regression/Config/ProfileMigrationTests.cs:294) — observed locally
  - Docker: `Regression.Config.ProfileMigrationTests.RetiredFlexCapKey_IsDroppedByNameAndCounted_AlongsideALiveKey` (StatsTid.Tests.Regression/Config/ProfileMigrationTests.cs:255) — observed locally
- Unique red(s): `RetiredFlexCapKey_AsTheOnlyKey_CreatesNoProfileRow`, `RetiredFlexCapKey_IsDroppedByNameAndCounted_AlongsideALiveKey`
- Docker classes run: fresh-DB `ProfileMigrationTests`
- Sent to CI-M2: PLAN:391; SL:5739

## M-34
- Patch: `.claude/plans/s150/ci-m2/M-34.patch`
- Rule it breaks: Day bound reads the section 7 nr. 2 day on a weekday holiday: a zero planned day gets the full weekday norm, so a paid absence on a holiday is accepted.
- Frozen red list:
  - Docker: `Regression.Skema.SkemaDayAsPayCountsItTests.PaidAbsenceOnHoliday_Refused` (StatsTid.Tests.Regression/Skema/SkemaDayAsPayCountsItTests.cs:136) — observed locally
- Unique red(s): `PaidAbsenceOnHoliday_Refused`
- Expected greens worth reading: R-5a-142's second check does not mask the edit: it reads the same `plannedHours` variable (SkemaEndpoints.cs:2329 inserts after it), so both checks see the inflated day. The other 46 facts of the six classes stay green.
- Docker classes run: reused-DB `SkemaDayAsPayCountsItTests, PaidAbsenceDayBoundTests, PaidAbsenceDayBoundRaceTests, SkemaCellClearBoundTests, ChildSickSaveTests, Adr032ConsumptionPinTests`
- Sent to CI-M2: PLAN:402; CARRY; SL:6304

## M-38
- Patch: `.claude/plans/s150/ci-m2/M-38.patch`
- Rule it breaks: Frozen membership timeline makes one run per HR-facts row (`|| rows.Any(r => r.EffectiveFrom == day)`), so a regime-only or null-to-explicit-on row adds a boundary. Extra reading, not a uniqueness claim.
- Frozen red list:
  - Unit: `Unit.Payroll.FlexMembershipStretchesTests.Stretches_TwoAdjacentFactsWithTheSameState_GiveOneRun` (StatsTid.Tests.Unit/Payroll/FlexMembershipStretchesTests.cs:85) — observed locally
  - Unit: `Unit.Payroll.MembershipBoundaryFreezeTests.MembershipChange_CutsTheMonth_AtTheChangeDay_AsAnEmployeeProfileChange` (StatsTid.Tests.Unit/Payroll/MembershipBoundaryFreezeTests.cs:54) — observed locally
  - Unit: `Unit.Payroll.MembershipBoundaryFreezeTests.RegimeOnlyRow_AndNullToExplicitOnRow_AddNoBoundary` (StatsTid.Tests.Unit/Payroll/MembershipBoundaryFreezeTests.cs:93) — observed locally
  - Unit: `Unit.Payroll.MembershipTimelineTests.FrozenTimeline_NullToExplicitOn_OneRun` (StatsTid.Tests.Unit/Payroll/MembershipTimelineTests.cs:240) — observed locally
  - Unit: `Unit.Payroll.MembershipTimelineTests.FrozenTimeline_RegimeOnlyRow_OneRun` (StatsTid.Tests.Unit/Payroll/MembershipTimelineTests.cs:213) — observed locally
  - Docker: `Regression.Payroll.StaleMonthWalkTests.NullToExplicitOn_RefusesNothing` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:449) — observed locally
  - Docker: `Regression.Payroll.StaleMonthWalkTests.RegimeOnlyEdit_RefusesNothing` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:425) — observed locally
  - Docker: `Regression.Payroll.StaleMonthWalkTests.Undo_JuneNamesMay` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:100) — observed locally
- Unique red(s): `Stretches_TwoAdjacentFactsWithTheSameState_GiveOneRun`, `MembershipChange_CutsTheMonth_AtTheChangeDay_AsAnEmployeeProfileChange`, `RegimeOnlyRow_AndNullToExplicitOnRow_AddNoBoundary`, `FrozenTimeline_NullToExplicitOn_OneRun`, `FrozenTimeline_RegimeOnlyRow_OneRun`, `NullToExplicitOn_RefusesNothing`, `RegimeOnlyEdit_RefusesNothing`
- Docker classes run: reused-DB `StaleMonthWalkTests, SchemeExitTests, SchemeExitPlacementTests, FlexLedgerRaceTests, ReplayAfterLiveEditsTests, FlexLedgerHostTests, FlexLedgerStaleChainHostTests, FlexLedgerStaleChainRaceTests, FlexReExportCompareTests, FlexLedgerReplayTests, MembershipCustomsRecheckTests, FlexCapExceptionRecheckTests`
- Sent to CI-M2: CARRY; SL:6083, SL:152, SL:7860 (extra reading)

## M-39
- Patch: `.claude/plans/s150/ci-m2/M-39.patch`
- Rule it breaks: Replay re-reads the live customs after the frozen inputs are built (`inputs with { CustomaryDays = await ResolvePieceCustomsAsync(...) }`).
- Frozen red list:
  - Unit: `Unit.Payroll.FlexCapExceptionFreezeTests.Replay_SendsTheFrozenException_NeverAsksTheReader_AndNeedsNone` (StatsTid.Tests.Unit/Payroll/FlexCapExceptionFreezeTests.cs:195) — observed locally
  - Unit: `Unit.Payroll.MembershipBoundaryFreezeTests.W0Manifest_WithoutTheWaveOneMembers_Replays_OnAServiceWithNeitherReader` (StatsTid.Tests.Unit/Payroll/MembershipBoundaryFreezeTests.cs:496) — observed locally
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "FROM_TIME without a time")` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:231) — observed locally
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "HOURS without hours")` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:231) — observed locally
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "a missing entry")` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:231) — observed locally
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "closure day with a paid mode")` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:231) — observed locally
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "paid day off without a paid mode")` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:231) — observed locally
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "two entries on one date")` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:231) — observed locally
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "unknown kind")` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:231) — observed locally
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "unknown paid mode")` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:231) — observed locally
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "unknown part")` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:231) — observed locally
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.Replay_OfAProofWithoutCustoms_SendsAnEmptyCustomsList_AndNoMembership` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:124) — observed locally
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.Replay_SendsTheFrozenValues_NotTheLiveOnes` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:94) — observed locally
  - Unit: `Unit.Payroll.PayrollFlexInputsRequestTests.ValidCustomsList_PassesTheCheck_AndIsSent` (StatsTid.Tests.Unit/Payroll/PayrollFlexInputsRequestTests.cs:258) — observed locally
  - Docker: `Regression.Payroll.ReplayAfterLiveEditsTests.ReplayOfARecordedMonth_AfterLiveEditsToCustomsMembershipAndOfficeHours_ReproducesIt` (StatsTid.Tests.Regression/Payroll/ReplayAfterLiveEditsTests.cs:79) — observed locally
- Unique red(s): `Replay_SendsTheFrozenException_NeverAsksTheReader_AndNeedsNone`, `W0Manifest_WithoutTheWaveOneMembers_Replays_OnAServiceWithNeitherReader`, `DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "FROM_TIME without a time")`, `DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "HOURS without hours")`, `DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "a missing entry")`, `DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "closure day with a paid mode")`, `DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "paid day off without a paid mode")`, `DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "two entries on one date")`, `DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "unknown kind")`, `DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "unknown paid mode")`, `DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(why: "unknown part")`, `Replay_OfAProofWithoutCustoms_SendsAnEmptyCustomsList_AndNoMembership`, `Replay_SendsTheFrozenValues_NotTheLiveOnes`, `ValidCustomsList_PassesTheCheck_AndIsSent`, `ReplayOfARecordedMonth_AfterLiveEditsToCustomsMembershipAndOfficeHours_ReproducesIt`
- Docker classes run: reused-DB `StaleMonthWalkTests, SchemeExitTests, SchemeExitPlacementTests, FlexLedgerRaceTests, ReplayAfterLiveEditsTests, FlexLedgerHostTests, FlexLedgerStaleChainHostTests, FlexLedgerStaleChainRaceTests, FlexReExportCompareTests, FlexLedgerReplayTests, MembershipCustomsRecheckTests, FlexCapExceptionRecheckTests`
- Sent to CI-M2: PLAN:411; CARRY; SL:6944, SL:6998

## M-42
- Patch: `.claude/plans/s150/ci-m2/M-42.patch`
- Rule it breaks: The EmployedIn skip is moved below the stretch compare, so a month with no employed day is compared instead of skipped.
- Frozen red list:
  - Unit: `Unit.Payroll.StaleMonthComparisonTests.NoEmployedDayMonth_IsSkipped_ItsSuccessorIsCompared` (StatsTid.Tests.Unit/Payroll/StaleMonthComparisonTests.cs:187) — observed locally
  - Docker: `Regression.Payroll.StaleMonthWalkTests.NoEmployedDayMonthWithMembershipChange_NotNamed_SuccessorCase4c` (StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs:483) — observed locally
- Unique red(s): `NoEmployedDayMonth_IsSkipped_ItsSuccessorIsCompared`, `NoEmployedDayMonthWithMembershipChange_NotNamed_SuccessorCase4c`
- Docker classes run: reused-DB `StaleMonthWalkTests, SchemeExitTests, SchemeExitPlacementTests, FlexLedgerRaceTests, ReplayAfterLiveEditsTests, FlexLedgerHostTests, FlexLedgerStaleChainHostTests, FlexLedgerStaleChainRaceTests, FlexReExportCompareTests, FlexLedgerReplayTests, MembershipCustomsRecheckTests, FlexCapExceptionRecheckTests`
- Sent to CI-M2: PLAN:418ff; CARRY

## 15011-T_L-5
- Patch: `.claude/plans/s150/ci-m2/15011-T_L-5.patch`
- Rule it breaks: The customary-day void route no longer takes the pay-inputs lock (`AcquireExclusiveAsync` deleted).
- Frozen red list:
  - non-Docker: `Regression.Concurrency.PayInputsLockCallSiteCensusTests.EveryPayInputsLockCallSite_HasADisposition` (StatsTid.Tests.Regression/Concurrency/PayInputsLockCensusTests.cs:1483) — observed locally
  - Docker: `Regression.Concurrency.PayInputsLockCensusTests.CustomaryDayVoid_WaitsFirst_HoldsNothingElse` (StatsTid.Tests.Regression/Concurrency/PayInputsLockCensusTests.cs:781) — observed locally
- Unique red(s): `EveryPayInputsLockCallSite_HasADisposition`, `CustomaryDayVoid_WaitsFirst_HoldsNothingElse`
- Docker classes run: fresh-DB `PayInputsLockCensusTests, CustomaryDayEmployeeLockRaceTests, CustomaryDayWorklistTests, CustomaryDayVoidTests, CustomaryDayOnRequestTests, CustomaryDayRederivationWorklistTests, CustomaryDaysTests`
- Sent to CI-M2: SL:3141

## 15011-T_L-6
- Patch: `.claude/plans/s150/ci-m2/15011-T_L-6.patch`
- Rule it breaks: The settled-year upsert line is deleted: a customs write lists no settled year.
- Frozen red list:
  - Docker: `Regression.Config.CustomaryDayVoidTests.VoidANotYetStartedCustom_InsideASettledYear_ListsTheSettledYear_OneTrigger` (StatsTid.Tests.Regression/Config/CustomaryDayVoidTests.cs:95) — observed locally
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.AgreementScopedCustom_ListsOnlyThatAgreementsEmployeesOfTheOrganisation` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:143) — observed locally
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.CreateWithdrawReinstate_EachWriteListsMarchAndTheSettledYear_OneTriggerEach` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:55) — observed locally
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:114) — observed locally
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.TwoSettledYearsOfDifferentTypes_AreAppendedInCanonicalOrder_AfterTheExportedMonth` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:201) — observed locally
  - Docker: `Worklist.CustomaryDaySettledYearReportTests.CustomOverABookingInASettledYear_LandsTheSkipReportThenTheDatePrediction_NeverMerged` (StatsTid.Tests.Regression/Worklist/CustomaryDayRederivationWorklistTests.cs:39) — **predicted, not observed**: by reading, partial run: L-6 deletes the settled-year upsert (:2317). TheEndDateItself :204, TheStartDateItself :237 and, beyond the review's list, CustomOutrankedByAnotherOnTheDay :129 fail `Assert.Equal(2, rows.Count)` in AssertMarchAndSettledYearAsync (:348). The :39 fact is red either way: with no settled-year row `Assert.Single` fails, with only the skip report's row `Assert.Equal(2, year.Triggers.Count)` (:59) does. The transfer fact :272 and the Ahead facts stay green (no settled year in them).
  - Docker: `Worklist.CustomaryDayWorklistNarrowingTests.TheEndDateItself_IsListed` (StatsTid.Tests.Regression/Worklist/CustomaryDayRederivationWorklistTests.cs:204) — **predicted, not observed** (same reason)
  - Docker: `Worklist.CustomaryDayWorklistNarrowingTests.TheStartDateItself_IsListed` (StatsTid.Tests.Regression/Worklist/CustomaryDayRederivationWorklistTests.cs:237) — **predicted, not observed** (same reason)
  - Docker: `Worklist.CustomaryDayWorklistNarrowingTests.CustomOutrankedByAnotherOnTheDay_ListsNoRowForThatEmployee_ButListsTheOneItWins` (StatsTid.Tests.Regression/Worklist/CustomaryDayRederivationWorklistTests.cs:129) — **predicted, not observed** (same reason)
- Unique red(s): **none** (every red is shared; see INTERACTIONS.md section 3)
- Docker classes run: reused-DB `ScheduledProfileChangeEndpointTests, SkemaSaveWorklistOrderTests, ProfileCloseHandOffTests, ProfileRecreateHandOffTests`; fresh-DB `HrBackdateWorklistRepositoryTests, PayInputsLockCensusTests, EmploymentWindowHandOffTests, ConfigPublishHandOffTests, BackdateWorklistEndpointTests, CustomaryDayWorklistTests, CustomaryDayVoidTests, CustomaryDayOnRequestTests, CustomaryDayRederivationWorklistTests, CustomaryDaysTests`
- Sent to CI-M2: SL:3141

## 15011-T_L-7
- Patch: `.claude/plans/s150/ci-m2/15011-T_L-7.patch`
- Rule it breaks: The trigger event id is a fresh `Guid.NewGuid()` instead of the write's own CustomaryDayChanged event id.
- Frozen red list:
  - Docker: `Regression.Config.CustomaryDayVoidTests.VoidANotYetStartedCustom_InsideASettledYear_ListsTheSettledYear_OneTrigger` (StatsTid.Tests.Regression/Config/CustomaryDayVoidTests.cs:95) — observed locally
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.AgreementScopedCustom_ListsOnlyThatAgreementsEmployeesOfTheOrganisation` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:143) — observed locally
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.BoundaryWeek_31March_IsPaidByApril_ListsAprilWithTheDayAsEffectiveFrom` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:173) — observed locally
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.CreateWithdrawReinstate_EachWriteListsMarchAndTheSettledYear_OneTriggerEach` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:55) — observed locally
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:114) — observed locally
  - Docker: `Worklist.CustomaryDayWorklistAheadTests.CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:297) — **predicted, not observed**: by reading, partial run: L-7 gives the trigger a fresh Guid (HrBackdateWorklistRepository.cs:2251), so every fact that asserts the trigger's event id goes red in the three customs classes it never ran: the Ahead :297 fact (AssertTrigger :309), the SettledYearReport :39 fact (:73, :78: both triggers), TheEndDateItself :204 and TheStartDateItself :237 (through AssertMarchAndSettledYearAsync, :356), the transfer fact :272 (AssertTrigger :304), and, beyond the review's list, CustomOutrankedByAnotherOnTheDay :129 (same helper). Not predicted: the Ahead :327 fact and DayBefore/DayOnePast (no trigger assertion).
  - Docker: `Worklist.CustomaryDaySettledYearReportTests.CustomOverABookingInASettledYear_LandsTheSkipReportThenTheDatePrediction_NeverMerged` (StatsTid.Tests.Regression/Worklist/CustomaryDayRederivationWorklistTests.cs:39) — **predicted, not observed** (same reason)
  - Docker: `Worklist.CustomaryDayWorklistNarrowingTests.TheEndDateItself_IsListed` (StatsTid.Tests.Regression/Worklist/CustomaryDayRederivationWorklistTests.cs:204) — **predicted, not observed** (same reason)
  - Docker: `Worklist.CustomaryDayWorklistNarrowingTests.TheStartDateItself_IsListed` (StatsTid.Tests.Regression/Worklist/CustomaryDayRederivationWorklistTests.cs:237) — **predicted, not observed** (same reason)
  - Docker: `Worklist.CustomaryDayWorklistNarrowingTests.TransferToAnotherOrganisationAndBack_BookingOnADayInTheOtherOrganisation_IsUntouched_TheOneStillInTheWritersIsRecounted` (StatsTid.Tests.Regression/Worklist/CustomaryDayRederivationWorklistTests.cs:272) — **predicted, not observed** (same reason)
  - Docker: `Worklist.CustomaryDayWorklistNarrowingTests.CustomOutrankedByAnotherOnTheDay_ListsNoRowForThatEmployee_ButListsTheOneItWins` (StatsTid.Tests.Regression/Worklist/CustomaryDayRederivationWorklistTests.cs:129) — **predicted, not observed** (same reason)
- Unique red(s): **none** (every red is shared; see INTERACTIONS.md section 3)
- Docker classes run: reused-DB `ScheduledProfileChangeEndpointTests, SkemaSaveWorklistOrderTests, ProfileCloseHandOffTests, ProfileRecreateHandOffTests`; fresh-DB `HrBackdateWorklistRepositoryTests, PayInputsLockCensusTests, EmploymentWindowHandOffTests, ConfigPublishHandOffTests, BackdateWorklistEndpointTests, CustomaryDayWorklistTests, CustomaryDayVoidTests, CustomaryDayOnRequestTests, CustomaryDayRederivationWorklistTests, CustomaryDaysTests`
- Sent to CI-M2: SL:3141

## 15011-T_L-8
- Patch: `.claude/plans/s150/ci-m2/15011-T_L-8.patch`
- Rule it breaks: A withdrawal reaches from the custom's own start (`unlocked.ValidFrom`) instead of its new end.
- Frozen red list:
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.WithdrawFromAfterTheDay_ReachesNoDay_ListsNothing` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:248) — observed locally
- Unique red(s): `WithdrawFromAfterTheDay_ReachesNoDay_ListsNothing`
- Docker classes run: fresh-DB `PayInputsLockCensusTests, CustomaryDayEmployeeLockRaceTests, CustomaryDayWorklistTests, CustomaryDayVoidTests, CustomaryDayOnRequestTests, CustomaryDayRederivationWorklistTests, CustomaryDaysTests`
- Sent to CI-M2: SL:3141

## 15011-T_L-9
- Patch: `.claude/plans/s150/ci-m2/15011-T_L-9.patch`
- Rule it breaks: `AND status = 'ACTIVE'` deleted in `FindOverlapAsync`: a voided custom still blocks its day.
- Frozen red list:
  - Docker: `Regression.Config.CustomaryDayVoidTests.AVoidedCustom_NoLongerBlocksItsDay` (StatsTid.Tests.Regression/Config/CustomaryDayVoidTests.cs:142) — observed locally
- Unique red(s): `AVoidedCustom_NoLongerBlocksItsDay`
- Docker classes run: fresh-DB `CustomaryDayWorklistTests, CustomaryDayVoidTests, CustomaryDayOnRequestTests, CustomaryDayRederivationWorklistTests, CustomaryDaysTests`
- Sent to CI-M2: SL:3141

## 15011-T_L-10
- Patch: `.claude/plans/s150/ci-m2/15011-T_L-10.patch`
- Rule it breaks: Reinstate's `IsRefusedPaidMode` refusal block deleted: an ON_REQUEST row can be reinstated.
- Frozen red list:
  - Docker: `Regression.Config.CustomaryDayOnRequestTests.OnRequestCustom_RefusedOnCreateAndUpdate` (StatsTid.Tests.Regression/Config/CustomaryDayOnRequestTests.cs:38) — observed locally
- Unique red(s): `OnRequestCustom_RefusedOnCreateAndUpdate`
- Docker classes run: fresh-DB `PayInputsLockCensusTests, CustomaryDayWorklistTests, CustomaryDayVoidTests, CustomaryDayOnRequestTests, CustomaryDayRederivationWorklistTests, CustomaryDaysTests`
- Sent to CI-M2: SL:3141

## 15011-T_L-11
- Patch: `.claude/plans/s150/ci-m2/15011-T_L-11.patch`
- Rule it breaks: The first examined day is the first day of the earliest exported month (the week-start clamp is dropped).
- Frozen red list:
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.BoundaryWeek_31March_IsPaidByApril_ListsAprilWithTheDayAsEffectiveFrom` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:173) — observed locally
- Unique red(s): **none** (every red is shared; see INTERACTIONS.md section 3)
- Expected greens worth reading: Predicted greens in the three customs classes (Ahead, Narrowing, SettledYearReport), none found by reading: L-11 only lowers the first examined day from the opening Monday to the 1st of the earliest exported month, and every day those classes use (10-12 March 2026, 2 January 2027, 11 March 2025 and 2026) lies after the 1st of its earliest exported month.
- Docker classes run: reused-DB `ScheduledProfileChangeEndpointTests, SkemaSaveWorklistOrderTests, ProfileCloseHandOffTests, ProfileRecreateHandOffTests`; fresh-DB `HrBackdateWorklistRepositoryTests, PayInputsLockCensusTests, EmploymentWindowHandOffTests, ConfigPublishHandOffTests, BackdateWorklistEndpointTests, CustomaryDayWorklistTests, CustomaryDayVoidTests, CustomaryDayOnRequestTests, CustomaryDayRederivationWorklistTests, CustomaryDaysTests`
- Sent to CI-M2: SL:3141

## 15011-T_L-12
- Patch: `.claude/plans/s150/ci-m2/15011-T_L-12.patch`
- Rule it breaks: The per-day month selection keeps only the day's own month (the month that settled its week is dropped).
- Frozen red list:
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.BoundaryWeek_31March_IsPaidByApril_ListsAprilWithTheDayAsEffectiveFrom` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:173) — observed locally
- Unique red(s): **none** (every red is shared; see INTERACTIONS.md section 3)
- Expected greens worth reading: Predicted greens in the three customs classes, none found by reading: L-12 keeps only the day's own month; each fact there uses a day whose week lies in its own month (10-12 March 2026; 11 March) or a Saturday 2 January 2027 whose own month is the one expected, so the same month is selected as without the mutation.
- Docker classes run: reused-DB `ScheduledProfileChangeEndpointTests, SkemaSaveWorklistOrderTests, ProfileCloseHandOffTests, ProfileRecreateHandOffTests`; fresh-DB `HrBackdateWorklistRepositoryTests, PayInputsLockCensusTests, EmploymentWindowHandOffTests, ConfigPublishHandOffTests, BackdateWorklistEndpointTests, CustomaryDayWorklistTests, CustomaryDayVoidTests, CustomaryDayOnRequestTests, CustomaryDayRederivationWorklistTests, CustomaryDaysTests`
- Sent to CI-M2: SL:3141

## 15011-T_L-24
- Patch: `.claude/plans/s150/ci-m2/15011-T_L-24.patch`
- Rule it breaks: The Skema save lists settled-year worklist rows in request order (the canonical `OrderBy` removed).
- Frozen red list:
  - Docker: `Regression.Skema.SkemaSaveWorklistOrderTests.SettledYearsOfTwoTypes_ListedInCanonicalOrder_NotInRequestOrder` (StatsTid.Tests.Regression/Skema/SkemaSaveWorklistOrderTests.cs:40) — observed locally
- Unique red(s): `SettledYearsOfTwoTypes_ListedInCanonicalOrder_NotInRequestOrder`
- Docker classes run: reused-DB `SkemaSaveWorklistOrderTests, SettledYearSkemaSaveTests`
- Sent to CI-M2: SL:3141

## 15011-T_L-25
- Patch: `.claude/plans/s150/ci-m2/15011-T_L-25.patch`
- Rule it breaks: The writer sorts its settled years descending (`OrderByDescending`).
- Frozen red list:
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.TwoSettledYearsOfDifferentTypes_AreAppendedInCanonicalOrder_AfterTheExportedMonth` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:201) — observed locally
- Unique red(s): **none** (every red is shared; see INTERACTIONS.md section 3)
- Expected greens worth reading: The supplementary run (r12, 22 facts: all 12 `EmploymentWindowHandOffTests`, Ahead, Narrowing, SettledYearReport) is all green: the three 53100 disk-full reds of the overnight run are dropped, not L-25's. Its one real red stays.
- Docker classes run: reused-DB `ScheduledProfileChangeEndpointTests, SkemaSaveWorklistOrderTests, ProfileCloseHandOffTests, ProfileRecreateHandOffTests`; fresh-DB `HrBackdateWorklistRepositoryTests, PayInputsLockCensusTests, EmploymentWindowHandOffTests, ConfigPublishHandOffTests, BackdateWorklistEndpointTests, CustomaryDayWorklistTests, CustomaryDayVoidTests, CustomaryDayOnRequestTests, CustomaryDayRederivationWorklistTests, CustomaryDaysTests`
- Sent to CI-M2: SL:3141

## 15011-T_L-26
- Patch: `.claude/plans/s150/ci-m2/15011-T_L-26.patch`
- Rule it breaks: The examined days are clipped at the end of the current month again (`FirstDayOfNextMonth(Today)`), so a custom day in a month exported ahead is never examined.
- Frozen red list:
  - Docker: `Regression.Worklist.CustomaryDayWorklistAheadTests.CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:327) — observed locally
  - Docker: `Regression.Worklist.CustomaryDayWorklistAheadTests.CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:297) — observed locally
- Unique red(s): **none** (every red is shared; see INTERACTIONS.md section 3)
- Docker classes run: reused-DB `ScheduledProfileChangeEndpointTests, SkemaSaveWorklistOrderTests, ProfileCloseHandOffTests, ProfileRecreateHandOffTests`; fresh-DB `HrBackdateWorklistRepositoryTests, PayInputsLockCensusTests, EmploymentWindowHandOffTests, ConfigPublishHandOffTests, BackdateWorklistEndpointTests, CustomaryDayWorklistTests, CustomaryDayVoidTests, CustomaryDayOnRequestTests, CustomaryDayRederivationWorklistTests, CustomaryDaysTests`
- Sent to CI-M2: SL:3141

## 15011-T_L-27
- Patch: `.claude/plans/s150/ci-m2/15011-T_L-27.patch`
- Rule it breaks: The examined-until bound is the latest exported month's START (exclusive end one month early).
- Frozen red list:
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.AgreementScopedCustom_ListsOnlyThatAgreementsEmployeesOfTheOrganisation` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:143) — observed locally
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.CreateWithdrawReinstate_EachWriteListsMarchAndTheSettledYear_OneTriggerEach` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:55) — observed locally
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:114) — observed locally
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.TwoSettledYearsOfDifferentTypes_AreAppendedInCanonicalOrder_AfterTheExportedMonth` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:201) — observed locally
  - Docker: `Regression.Worklist.CustomaryDaySettledYearReportTests.CustomOverABookingInASettledYear_LandsTheSkipReportThenTheDatePrediction_NeverMerged` (StatsTid.Tests.Regression/Worklist/CustomaryDayRederivationWorklistTests.cs:39) — observed locally
  - Docker: `Regression.Worklist.CustomaryDayWorklistAheadTests.CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:327) — observed locally
  - Docker: `Regression.Worklist.CustomaryDayWorklistAheadTests.CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:297) — observed locally
  - Docker: `Regression.Worklist.CustomaryDayWorklistNarrowingTests.CustomOutrankedByAnotherOnTheDay_ListsNoRowForThatEmployee_ButListsTheOneItWins` (StatsTid.Tests.Regression/Worklist/CustomaryDayRederivationWorklistTests.cs:129) — observed locally
  - Docker: `Regression.Worklist.CustomaryDayWorklistNarrowingTests.TheEndDateItself_IsListed` (StatsTid.Tests.Regression/Worklist/CustomaryDayRederivationWorklistTests.cs:204) — observed locally
  - Docker: `Regression.Worklist.CustomaryDayWorklistNarrowingTests.TheStartDateItself_IsListed` (StatsTid.Tests.Regression/Worklist/CustomaryDayRederivationWorklistTests.cs:237) — observed locally
- Unique red(s): `CustomOverABookingInASettledYear_LandsTheSkipReportThenTheDatePrediction_NeverMerged`, `CustomOutrankedByAnotherOnTheDay_ListsNoRowForThatEmployee_ButListsTheOneItWins`, `TheEndDateItself_IsListed`, `TheStartDateItself_IsListed`
- Docker classes run: reused-DB `ScheduledProfileChangeEndpointTests, SkemaSaveWorklistOrderTests, ProfileCloseHandOffTests, ProfileRecreateHandOffTests`; fresh-DB `HrBackdateWorklistRepositoryTests, PayInputsLockCensusTests, EmploymentWindowHandOffTests, ConfigPublishHandOffTests, BackdateWorklistEndpointTests, CustomaryDayWorklistTests, CustomaryDayVoidTests, CustomaryDayOnRequestTests, CustomaryDayRederivationWorklistTests, CustomaryDaysTests`
- Sent to CI-M2: SL:3141

## 15011-T_L-28
- Patch: `.claude/plans/s150/ci-m2/15011-T_L-28.patch`
- Rule it breaks: The open-ended branch of the month selection is clipped at today again (`FirstDayOfNextMonth(Today)` instead of the open end).
- Frozen red list:
  - Docker: `Regression.EmployeeProfile.ScheduledProfileChangeEndpointTests.PUT_FutureDated_InALaterMonth_ListsTheMonthExportedAhead_NotTheEarlierOne` (StatsTid.Tests.Regression/EmployeeProfile/ScheduledProfileChangeEndpointTests.cs:556) — observed locally
  - Docker: `Regression.Worklist.HrBackdateWorklistRepositoryTests.WriteForExportedMonths_OpenEnded_From2December_ListsJanuaryExportedAhead_NotNovember` (StatsTid.Tests.Regression/Worklist/HrBackdateWorklistRepositoryTests.cs:1265) — observed locally
  - Docker: `Regression.Worklist.HrBackdateWorklistRepositoryTests.WriteForExportedMonths_OpenEnded_From2November_ListsNovemberAndJanuary_NothingForTheUnexportedDecember` (StatsTid.Tests.Regression/Worklist/HrBackdateWorklistRepositoryTests.cs:1291) — observed locally
  - Docker: `Regression.Worklist.HrBackdateWorklistRepositoryTests.WriteForExportedMonths_OpenEnded_ListsTheNextMonthExportedAhead_WithTheCurrentOnes` (StatsTid.Tests.Regression/Worklist/HrBackdateWorklistRepositoryTests.cs:1239) — observed locally
  - Docker: `Regression.Worklist.HrBackdateWorklistRepositoryTests.WriteForExportedMonths_OpenEnded_SelectsEveryExportedMonthFromTheChangesMonth_EvenOneExportedAhead` (StatsTid.Tests.Regression/Worklist/HrBackdateWorklistRepositoryTests.cs:172) — observed locally
  - Docker: `Config.HrFactsReachTests.ChangeFromMay_ListsEveryLaterExportedMonth_AheadOfTheCalendarToo` (StatsTid.Tests.Regression/Config/HrFactsReachTests.cs:162) — **predicted, not observed**: by reading, class run only under M-16: L-28 clips the open-ended reach at `FirstDayOfNextMonth(Today)`; the HR-facts write calls `WriteForExportedMonthsAsync` with `toExclusive: null` (HrBackdateWorklistRepository.cs:2473), and with the clock at 30 June 2026 July (exported ahead) is dropped. :162 expects May, June, July and loses July; :184 loses its only row.
  - Docker: `Config.HrFactsReachTests.ChangeWhollyInTheFuture_ListsTheMonthExportedAhead` (StatsTid.Tests.Regression/Config/HrFactsReachTests.cs:184) — **predicted, not observed** (same reason)
- Unique red(s): `PUT_FutureDated_InALaterMonth_ListsTheMonthExportedAhead_NotTheEarlierOne`, `WriteForExportedMonths_OpenEnded_From2November_ListsNovemberAndJanuary_NothingForTheUnexportedDecember`, `WriteForExportedMonths_OpenEnded_ListsTheNextMonthExportedAhead_WithTheCurrentOnes`
- Docker classes run: reused-DB `ScheduledProfileChangeEndpointTests, SkemaSaveWorklistOrderTests, ProfileCloseHandOffTests, ProfileRecreateHandOffTests`; fresh-DB `HrBackdateWorklistRepositoryTests, PayInputsLockCensusTests, EmploymentWindowHandOffTests, ConfigPublishHandOffTests, BackdateWorklistEndpointTests, CustomaryDayWorklistTests, CustomaryDayVoidTests, CustomaryDayOnRequestTests, CustomaryDayRederivationWorklistTests, CustomaryDaysTests`
- Sent to CI-M2: SL:3141

## 15011-T_L-29
- Patch: `.claude/plans/s150/ci-m2/15011-T_L-29.patch`
- Rule it breaks: The examined-until bound is read from the EARLIEST export instead of the latest.
- Frozen red list:
  - Docker: `Regression.Worklist.CustomaryDayWorklistTests.RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:114) — observed locally
  - Docker: `Regression.Worklist.CustomaryDayWorklistAheadTests.CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:327) — observed locally
  - Docker: `Regression.Worklist.CustomaryDayWorklistAheadTests.CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:297) — observed locally
- Unique red(s): **none** (every red is shared; see INTERACTIONS.md section 3)
- Docker classes run: reused-DB `ScheduledProfileChangeEndpointTests, SkemaSaveWorklistOrderTests, ProfileCloseHandOffTests, ProfileRecreateHandOffTests`; fresh-DB `HrBackdateWorklistRepositoryTests, PayInputsLockCensusTests, EmploymentWindowHandOffTests, ConfigPublishHandOffTests, BackdateWorklistEndpointTests, CustomaryDayWorklistTests, CustomaryDayVoidTests, CustomaryDayOnRequestTests, CustomaryDayRederivationWorklistTests, CustomaryDaysTests`
- Sent to CI-M2: SL:3141

## 15011-T_L-30
- Patch: `.claude/plans/s150/ci-m2/15011-T_L-30.patch`
- Rule it breaks: The month selection's lower bound is the month of the day's week start, at the config-path site `SelectExportedMonthsAsync` (the original site). No longer on the customs path.
- Frozen red list:
  - Docker: `Regression.Worklist.BackdateWorklistEndpointTests.Resolve_ExportedMonth_TriggerOnFirstOfMonth_AsRecalculated_GlobalAdmin200_StampsEmptySet` (StatsTid.Tests.Regression/Worklist/BackdateWorklistEndpointTests.cs:386) — observed locally
  - Docker: `Regression.Worklist.HrBackdateWorklistRepositoryTests.WriteForExportedMonths_OpenEnded_From2December_ListsJanuaryExportedAhead_NotNovember` (StatsTid.Tests.Regression/Worklist/HrBackdateWorklistRepositoryTests.cs:1265) — observed locally
  - Docker: `Regression.Worklist.HrBackdateWorklistRepositoryTests.WriteForExportedMonths_OpenEnded_SelectsEveryExportedMonthFromTheChangesMonth_EvenOneExportedAhead` (StatsTid.Tests.Regression/Worklist/HrBackdateWorklistRepositoryTests.cs:172) — observed locally
- Unique red(s): `Resolve_ExportedMonth_TriggerOnFirstOfMonth_AsRecalculated_GlobalAdmin200_StampsEmptySet`
- Expected greens worth reading: The c3 fact `CustomaryDayWorklistAheadTests.CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn` stays GREEN under L-30 (observed in the supplementary r12 run, 10 of 10 green in the Ahead, Narrowing and SettledYearReport classes): the customs write calls `ExportedMonthsSelectedBy`, not `SelectExportedMonthsAsync`. R-D86: CI-M2 carries L-30 and L-30r, two live code paths.
- Docker classes run: reused-DB `ScheduledProfileChangeEndpointTests, SkemaSaveWorklistOrderTests, ProfileCloseHandOffTests, ProfileRecreateHandOffTests`; fresh-DB `HrBackdateWorklistRepositoryTests, PayInputsLockCensusTests, EmploymentWindowHandOffTests, ConfigPublishHandOffTests, BackdateWorklistEndpointTests, CustomaryDayWorklistTests, CustomaryDayVoidTests, CustomaryDayOnRequestTests, CustomaryDayRederivationWorklistTests, CustomaryDaysTests`
- Sent to CI-M2: SL:3141

## 15011-T_L-30r
- Patch: `.claude/plans/s150/ci-m2/15011-T_L-30r.patch`
- Rule it breaks: The same rule at the customs-path site `ExportedMonthsSelectedBy` (lower bound = month of the day's week start).
- Frozen red list:
  - Docker: `Regression.Worklist.CustomaryDayWorklistAheadTests.CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn` (StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:327) — observed locally
- Unique red(s): **none** (every red is shared; see INTERACTIONS.md section 3)
- Expected greens worth reading: R-D86: carried beside L-30 (different live path). Its own observed red is the c3 fact; the :297 list-January fact stays green (December not exported there).
- Docker classes run: reused-DB `ScheduledProfileChangeEndpointTests, SkemaSaveWorklistOrderTests, ProfileCloseHandOffTests, ProfileRecreateHandOffTests`; fresh-DB `HrBackdateWorklistRepositoryTests, PayInputsLockCensusTests, EmploymentWindowHandOffTests, ConfigPublishHandOffTests, BackdateWorklistEndpointTests, CustomaryDayWorklistTests, CustomaryDayVoidTests, CustomaryDayOnRequestTests, CustomaryDayRederivationWorklistTests, CustomaryDaysTests`
- Sent to CI-M2: SL:3141

## 15023-T_L-1
- Patch: `.claude/plans/s150/ci-m2/15023-T_L-1.patch`
- Rule it breaks: The send check's step 4b (`WithoutCustomCoveredDaysAsync`) is not called: no custom covers any day.
- Frozen red list:
  - Docker: `Regression.Approval.SendCheckCalendarTests.AgreementChange_EachDayUsesTheAgreementInForceOnIt_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:296) — observed locally
  - Docker: `Regression.Approval.SendCheckCalendarTests.CustomCoveredDay_CountsInTotalAndCovered_AndIsNotMissing` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:82) — observed locally
  - Docker: `Regression.Approval.SendCheckCalendarTests.December24_EmptyWithWholePaidGivenToAllCustom_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:101) — observed locally
  - Docker: `Regression.Approval.SendCheckCalendarTests.December24_WholeDayClosureDay_Covers_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:136) — observed locally
  - Docker: `Regression.Approval.SendCheckCalendarTests.EmployeeApprove_ByIdAdapter_December24WithCustom_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:442) — observed locally
  - Docker: `Regression.Approval.SendCheckCalendarTests.June5_EmptyWithWholePaidGivenToAllCustom_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:64) — observed locally
  - Docker: `Regression.Approval.SendCheckCalendarTests.June5_RecurringWholePaidGivenToAllCustom_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:334) — observed locally
  - Docker: `Regression.Approval.SendCheckCalendarTests.Transfer_EachDayUsesTheOrganisationInForceOnIt_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:256) — observed locally
  - Docker: `Regression.Approval.SendCheckClosureDayTests.HalfTimer_ScaledHoursCustomFillingTheDay_Covers_Sent` (StatsTid.Tests.Regression/Approval/SendCheckClosureDayTests.cs:202) — observed locally
  - Docker: `Regression.Approval.SendCheckClosureDayTests.PaidFromTimeCustom_AtTheWindowsStart_Covers_Sent` (StatsTid.Tests.Regression/Approval/SendCheckClosureDayTests.cs:149) — observed locally
  - Docker: `Regression.Approval.SendCheckClosureDayTests.PaidHoursCustom_FillingTheDay_Covers_Sent` (StatsTid.Tests.Regression/Approval/SendCheckClosureDayTests.cs:113) — observed locally
  - Docker: `Regression.Approval.SendCheckClosureDayTests.WholeDayClosureDay_OnTheOnlyEmptyWeekday_MonthIsSent` (StatsTid.Tests.Regression/Approval/SendCheckClosureDayTests.cs:47) — observed locally
  - Docker: `PayPin.DemoPayLinesPinTests.World20260115_December2025_EqualsGolden` (StatsTid.Tests.Regression/PayPin/DemoPayLinesPinTests.cs:44) — **predicted, not observed**: DemoPayLinesPinTests builds its own container (not shimmed); PIN-1 is red by design at d52c7d71, so the reading is the "demo load failed" assertion text (SL:4177).
  - Docker: `PayPin.DemoPayLinesPinTests.World20260715_June2026_EqualsGolden` (StatsTid.Tests.Regression/PayPin/DemoPayLinesPinTests.cs:48) — **predicted, not observed** (same reason)
- Unique red(s): `CustomCoveredDay_CountsInTotalAndCovered_AndIsNotMissing`, `December24_EmptyWithWholePaidGivenToAllCustom_Sent`, `December24_WholeDayClosureDay_Covers_Sent`, `EmployeeApprove_ByIdAdapter_December24WithCustom_Sent`, `June5_EmptyWithWholePaidGivenToAllCustom_Sent`, `HalfTimer_ScaledHoursCustomFillingTheDay_Covers_Sent`, `PaidFromTimeCustom_AtTheWindowsStart_Covers_Sent`, `PaidHoursCustom_FillingTheDay_Covers_Sent`, `WholeDayClosureDay_OnTheOnlyEmptyWeekday_MonthIsSent`
- Expected greens worth reading: SkemaDayAsPayCountsItTests stays green (54 facts of three classes: 12 red, all in the two SendCheck classes).
- Docker classes run: reused-DB `SendCheckCalendarTests, SendCheckClosureDayTests, SkemaDayAsPayCountsItTests`
- Sent to CI-M2: SL:4054, SL:4177-4179

## 15023-T_L-2
- Patch: `.claude/plans/s150/ci-m2/15023-T_L-2.patch`
- Rule it breaks: `CustomOfTheDay.ToPrecedenceInput` reads `IsVoided: false`: a voided custom is treated as live. (Edits a mapper the Skema screen and the consumption calculator share.)
- Frozen red list:
  - Docker: `Regression.Approval.SendCheckCalendarTests.December24_VoidedCustom_NotCovered` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:190) — observed locally
- Unique red(s): `December24_VoidedCustom_NotCovered`
- Expected greens worth reading: SkemaDayAsPayCountsItTests stays green although `ToPrecedenceInput` is shared; other consumers of the mapper (ConsumptionCalculator via QuotaUse, CustomaryDayRederivationTests) were not run.
- Docker classes run: reused-DB `SendCheckCalendarTests, SendCheckClosureDayTests, SkemaDayAsPayCountsItTests`
- Sent to CI-M2: SL:4054, SL:4177-4179

## 15023-T_L-3
- Patch: `.claude/plans/s150/ci-m2/15023-T_L-3.patch`
- Rule it breaks: The custom's organisation is the user's primary organisation, not the dated profile's.
- Frozen red list:
  - Docker: `Regression.Approval.SendCheckCalendarTests.Transfer_CustomsOnTheWrongSideOfTheTransfer_Refused` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:274) — observed locally
  - Docker: `Regression.Approval.SendCheckCalendarTests.Transfer_EachDayUsesTheOrganisationInForceOnIt_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:256) — observed locally
- Unique red(s): `Transfer_CustomsOnTheWrongSideOfTheTransfer_Refused`
- Docker classes run: reused-DB `SendCheckCalendarTests, SendCheckClosureDayTests`
- Sent to CI-M2: SL:4054, SL:4177-4179

## 15023-T_L-4
- Patch: `.claude/plans/s150/ci-m2/15023-T_L-4.patch`
- Rule it breaks: The `catch (EmployeeProfileNotFoundException)` is removed: a record gap is a server error, not a 422.
- Frozen red list:
  - Docker: `Regression.Approval.SendCheckCalendarTests.RecordGap_Refused422_NamingTheDay_NotAServerError` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:389) — observed locally
- Unique red(s): `RecordGap_Refused422_NamingTheDay_NotAServerError`
- Docker classes run: reused-DB `SendCheckCalendarTests, SendCheckClosureDayTests`
- Sent to CI-M2: SL:4054, SL:4177-4179

## 15023-T_L-5
- Patch: `.claude/plans/s150/ci-m2/15023-T_L-5.patch`
- Rule it breaks: The whole second PAID_DAY_OFF case is deleted and the first case drops its `Part: "WHOLE_DAY"` condition: every paid-day-off custom covers the day (also removes the planned-hours path).
- Frozen red list:
  - Docker: `Regression.Approval.SendCheckCalendarTests.December24_PartDayFromTime_NotCovered` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:149) — observed locally
  - Docker: `Regression.Approval.SendCheckCalendarTests.December24_PartDayHours_NotCovered` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:162) — observed locally
  - Docker: `Regression.Approval.SendCheckClosureDayTests.HalfTimer_ScaledHoursCustomNotFillingTheDay_Refused_NamingTheDay` (StatsTid.Tests.Regression/Approval/SendCheckClosureDayTests.cs:185) — observed locally
  - Docker: `Regression.Approval.SendCheckClosureDayTests.PaidFromTimeCustom_LeavingRoom_Refused_NamingTheDay` (StatsTid.Tests.Regression/Approval/SendCheckClosureDayTests.cs:166) — observed locally
  - Docker: `Regression.Approval.SendCheckClosureDayTests.PaidFromTimeCustom_OnAWeekdayWithNoWindow_Refused422_NeverA500` (StatsTid.Tests.Regression/Approval/SendCheckClosureDayTests.cs:222) — observed locally
  - Docker: `Regression.Approval.SendCheckClosureDayTests.PaidHoursCustom_LeavingRoom_Refused_NamingTheDay` (StatsTid.Tests.Regression/Approval/SendCheckClosureDayTests.cs:131) — observed locally
- Unique red(s): `December24_PartDayFromTime_NotCovered`, `December24_PartDayHours_NotCovered`, `HalfTimer_ScaledHoursCustomNotFillingTheDay_Refused_NamingTheDay`, `PaidFromTimeCustom_LeavingRoom_Refused_NamingTheDay`, `PaidFromTimeCustom_OnAWeekdayWithNoWindow_Refused422_NeverA500`, `PaidHoursCustom_LeavingRoom_Refused_NamingTheDay`
- Expected greens worth reading: `SendCheckClosureDayTests.PartDayClosure_FromTime_StillRefused_Naming0515` and `PartDayClosure_Hours_StillRefused_Naming0515` stay green (the census left this open).
- Docker classes run: reused-DB `SendCheckCalendarTests, SendCheckClosureDayTests`
- Sent to CI-M2: SL:4054, SL:4177-4179

## 15023-T_L-6
- Patch: `.claude/plans/s150/ci-m2/15023-T_L-6.patch`
- Rule it breaks: The month's agreement, not the dated profile's, is given to `CustomaryDayPrecedence.Select`.
- Frozen red list:
  - Docker: `Regression.Approval.SendCheckCalendarTests.AgreementChange_CustomsOnTheWrongSideOfTheChange_Refused` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:314) — observed locally
  - Docker: `Regression.Approval.SendCheckCalendarTests.AgreementChange_EachDayUsesTheAgreementInForceOnIt_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:296) — observed locally
- Unique red(s): `AgreementChange_CustomsOnTheWrongSideOfTheChange_Refused`
- Docker classes run: reused-DB `SendCheckCalendarTests, SendCheckClosureDayTests`
- Sent to CI-M2: SL:4054, SL:4177-4179

## 15023-T_L-7
- Patch: `.claude/plans/s150/ci-m2/15023-T_L-7.patch`
- Rule it breaks: `CustomOfTheDay.ToPrecedenceInput` reads `ValidTo: null`: a withdrawn custom stays live. (Shared mapper.)
- Frozen red list:
  - Docker: `Regression.Approval.SendCheckCalendarTests.December24_WithdrawnCustom_NotCovered` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:351) — observed locally
- Unique red(s): `December24_WithdrawnCustom_NotCovered`
- Expected greens worth reading: SkemaDayAsPayCountsItTests stays green (shared mapper).
- Docker classes run: reused-DB `SendCheckCalendarTests, SendCheckClosureDayTests, SkemaDayAsPayCountsItTests`
- Sent to CI-M2: SL:4054, SL:4177-4179

## 15023-T_L-8
- Patch: `.claude/plans/s150/ci-m2/15023-T_L-8.patch`
- Rule it breaks: `CustomOfTheDay.ToPrecedenceInput` reads `RecurringDay: null`: a recurring custom never matches. (Shared mapper.)
- Frozen red list:
  - Docker: `Regression.Approval.SendCheckCalendarTests.June5_RecurringWholePaidGivenToAllCustom_Sent` (StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs:334) — observed locally
  - Docker: `PayPin.DemoPayLinesPinTests.World20260115_December2025_EqualsGolden` (StatsTid.Tests.Regression/PayPin/DemoPayLinesPinTests.cs:44) — **predicted, not observed**: as L-1.
  - Docker: `PayPin.DemoPayLinesPinTests.World20260715_June2026_EqualsGolden` (StatsTid.Tests.Regression/PayPin/DemoPayLinesPinTests.cs:48) — **predicted, not observed** (same reason)
- Unique red(s): **none** (every red is shared; see INTERACTIONS.md section 3)
- Expected greens worth reading: SkemaDayAsPayCountsItTests stays green (shared mapper).
- Docker classes run: reused-DB `SendCheckCalendarTests, SendCheckClosureDayTests, SkemaDayAsPayCountsItTests`
- Sent to CI-M2: SL:4054, SL:4177-4179

## M-c2-1
- Patch: `.claude/plans/s150/ci-m2/M-c2-1.patch`
- Rule it breaks: The CHECK's not-null line (removed/daily-excess not null for a ledger record) is dropped, in both places in init.sql.
- Frozen red list:
  - Docker: `Regression.Migrations.HarnessDdlMatchesInitSqlTests.HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")` (StatsTid.Tests.Regression/Migrations/HarnessDdlMatchesInitSqlTests.cs:120) — observed locally
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.ForfeitedOrPaid_WithRemovedHoursZeroOrNull_RefusedByCheck(state: "FORFEITED", removed: null)` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:337) — observed locally
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.ForfeitedOrPaid_WithRemovedHoursZeroOrNull_RefusedByCheck(state: "PAID_1_1", removed: null)` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:337) — observed locally
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.LedgerRecord_WithNullRemovedOrDailyExcess_RefusedByCheck(which: "dailyExcess")` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:471) — observed locally
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.LedgerRecord_WithNullRemovedOrDailyExcess_RefusedByCheck(which: "removed")` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:471) — observed locally
- Unique red(s): `ForfeitedOrPaid_WithRemovedHoursZeroOrNull_RefusedByCheck(state: "FORFEITED", removed: null)`, `ForfeitedOrPaid_WithRemovedHoursZeroOrNull_RefusedByCheck(state: "PAID_1_1", removed: null)`, `LedgerRecord_WithNullRemovedOrDailyExcess_RefusedByCheck(which: "dailyExcess")`, `LedgerRecord_WithNullRemovedOrDailyExcess_RefusedByCheck(which: "removed")`
- Docker classes run: fresh-DB `PayrollExportRecordCheckTests, HarnessDdlMatchesInitSqlTests`
- Sent to CI-M2: SL:5360, SL:5412

## M-c2-2a
- Patch: `.claude/plans/s150/ci-m2/M-c2-2a.patch`
- Rule it breaks: The exit-date clause `BETWEEN month start AND month end` is replaced by `OR TRUE`, in both places.
- Frozen red list:
  - Docker: `Regression.Migrations.HarnessDdlMatchesInitSqlTests.HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")` (StatsTid.Tests.Regression/Migrations/HarnessDdlMatchesInitSqlTests.cs:120) — observed locally
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.ExitDate_OutsideTheRecordsMonth_RefusedByCheck(date: "2025-06-09")` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:489) — observed locally
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.ExitDate_OutsideTheRecordsMonth_RefusedByCheck(date: "2026-05-31")` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:489) — observed locally
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.ExitDate_OutsideTheRecordsMonth_RefusedByCheck(date: "2026-07-01")` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:489) — observed locally
- Unique red(s): `ExitDate_OutsideTheRecordsMonth_RefusedByCheck(date: "2025-06-09")`, `ExitDate_OutsideTheRecordsMonth_RefusedByCheck(date: "2026-05-31")`, `ExitDate_OutsideTheRecordsMonth_RefusedByCheck(date: "2026-07-01")`
- Docker classes run: fresh-DB `PayrollExportRecordCheckTests, HarnessDdlMatchesInitSqlTests`
- Sent to CI-M2: SL:5360, SL:5412

## M-c2-2b
- Patch: `.claude/plans/s150/ci-m2/M-c2-2b.patch`
- Rule it breaks: The OFF_SCHEME clause is cut back to opening = closing = 0 (no exit, removed or excluded-hours test), in both places.
- Frozen red list:
  - Docker: `Regression.Migrations.HarnessDdlMatchesInitSqlTests.HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")` (StatsTid.Tests.Regression/Migrations/HarnessDdlMatchesInitSqlTests.cs:120) — observed locally
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.OffScheme_WithAnExitOrRemovedOrExcludedHours_RefusedByCheck(what: "dailyExcess")` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:510) — observed locally
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.OffScheme_WithAnExitOrRemovedOrExcludedHours_RefusedByCheck(what: "exit")` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:510) — observed locally
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.OffScheme_WithAnExitOrRemovedOrExcludedHours_RefusedByCheck(what: "removed")` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:510) — observed locally
- Unique red(s): `OffScheme_WithAnExitOrRemovedOrExcludedHours_RefusedByCheck(what: "dailyExcess")`, `OffScheme_WithAnExitOrRemovedOrExcludedHours_RefusedByCheck(what: "exit")`, `OffScheme_WithAnExitOrRemovedOrExcludedHours_RefusedByCheck(what: "removed")`
- Docker classes run: fresh-DB `PayrollExportRecordCheckTests, HarnessDdlMatchesInitSqlTests`
- Sent to CI-M2: SL:5360, SL:5412

## M-c2-2c
- Patch: `.claude/plans/s150/ci-m2/M-c2-2c.patch`
- Rule it breaks: The breach clause (a month that ends in an exit) is removed, in both places.
- Frozen red list:
  - Docker: `Regression.Migrations.HarnessDdlMatchesInitSqlTests.HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")` (StatsTid.Tests.Regression/Migrations/HarnessDdlMatchesInitSqlTests.cs:120) — observed locally
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.Breach_WhenTheMonthEndsInAnExit_RefusedByCheck_ElseAccepted` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:531) — observed locally
- Unique red(s): `Breach_WhenTheMonthEndsInAnExit_RefusedByCheck_ElseAccepted`
- Docker classes run: fresh-DB `PayrollExportRecordCheckTests, HarnessDdlMatchesInitSqlTests`
- Sent to CI-M2: SL:5360, SL:5412

## M-c2-2d
- Patch: `.claude/plans/s150/ci-m2/M-c2-2d.patch`
- Rule it breaks: The stretches regex is replaced by `<> ''`, in both places.
- Frozen red list:
  - Docker: `Regression.Migrations.HarnessDdlMatchesInitSqlTests.HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")` (StatsTid.Tests.Regression/Migrations/HarnessDdlMatchesInitSqlTests.cs:120) — observed locally
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.Stretches_MustMatchTheFormat_NullAndMalformedRefused_WellFormedAccepted` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:555) — observed locally
- Unique red(s): **none** (every red is shared; see INTERACTIONS.md section 3)
- Docker classes run: fresh-DB `PayrollExportRecordCheckTests, HarnessDdlMatchesInitSqlTests`
- Sent to CI-M2: SL:5360, SL:5412

## M-c2-2d-null
- Patch: `.claude/plans/s150/ci-m2/M-c2-2d-null.patch`
- Rule it breaks: The `IS NOT NULL` before the stretches regex is dropped, in both places.
- Frozen red list:
  - Docker: `Regression.Migrations.HarnessDdlMatchesInitSqlTests.HarnessDdl_Copies_MatchInitSqlSchema(copy: "PayrollExportRecordsTestSchema")` (StatsTid.Tests.Regression/Migrations/HarnessDdlMatchesInitSqlTests.cs:120) — observed locally
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.LedgerRecord_WithoutStretches_RefusedByCheck(stretches: null)` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:273) — observed locally
  - Docker: `Regression.Migrations.PayrollExportRecordCheckTests.Stretches_MustMatchTheFormat_NullAndMalformedRefused_WellFormedAccepted` (StatsTid.Tests.Regression/Migrations/PayrollExportRecordCheckTests.cs:555) — observed locally
- Unique red(s): `LedgerRecord_WithoutStretches_RefusedByCheck(stretches: null)`
- Docker classes run: fresh-DB `PayrollExportRecordCheckTests, HarnessDdlMatchesInitSqlTests`
- Sent to CI-M2: SL:5360, SL:5412

## 15044-T_L-7
- Patch: `.claude/plans/s150/ci-m2/15044-T_L-7.patch`
- Rule it breaks: The ledger-start-before-timeline test is made unreachable (`s < DateOnly.MinValue`), so a ledger start before the timeline is a cut outside it (ArgumentException) instead of a ledger change.
- Frozen red list:
  - Unit: `Unit.Payroll.StaleMonthComparisonTests.Recheck_ALedgerStartBeforeTheTimeline_IsALedgerChange_NeverACutOutsideIt` (StatsTid.Tests.Unit/Payroll/StaleMonthComparisonTests.cs:384) — observed locally
  - Docker: `Regression.Payroll.FlexLedgerRaceTests.TwoFirstExports_EarlierMonthFirst_LaterGetsLedgerChanged_RetryChains` (StatsTid.Tests.Regression/Payroll/FlexLedgerRaceTests.cs:272) — observed locally
- Unique red(s): `Recheck_ALedgerStartBeforeTheTimeline_IsALedgerChange_NeverACutOutsideIt`, `TwoFirstExports_EarlierMonthFirst_LaterGetsLedgerChanged_RetryChains`
- Docker classes run: reused-DB `StaleMonthWalkTests, SchemeExitTests, SchemeExitPlacementTests, FlexLedgerRaceTests, ReplayAfterLiveEditsTests, FlexLedgerHostTests, FlexLedgerStaleChainHostTests, FlexLedgerStaleChainRaceTests, FlexReExportCompareTests, FlexLedgerReplayTests, MembershipCustomsRecheckTests, FlexCapExceptionRecheckTests`
- Sent to CI-M2: R-D85 item 1; SL:6043
