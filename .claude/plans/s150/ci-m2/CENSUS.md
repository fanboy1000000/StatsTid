# CI-M2 census (read-only). Master working tree = d52c7d71. Nothing written to the repo.

Abbreviations. SL = docs/sprints/SPRINT-150.md. PLAN = .claude/plans/PLAN-s150.md. CARRY = .claude/plans/s150/rulings/ci-w2-m2-carry.md. R = .claude/plans/s150/reports/. W1 = .claude/plans/s150/mutations-w1/. W2A = .claude/plans/s150/mutations-w2a/. SP17 = C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad (an earlier session's scratchpad, still on disk).
"apply --check" = `git -C <repo> apply --check <patch>` against the current master working tree (writes nothing). OK-offsetN means it applies with a line offset.
Test file:line were grepped at master under tests/. D = Docker fact (CI only). U = Unit fact. R-nD = Regression non-Docker.
CI-W2's repeat green sha does not exist yet (SL:152). Every patch must be re-made on it (SL:152, SL:4179). "Made at" = the sha the author proved it at.

## 0. What CI-M2 must carry (summary)

A. Explicit (PLAN table :380-425, PLAN:1107, Handoff SL:152, CARRY): M-16, M-19, M-25, M-26, M-27, M-28, M-29, M-30, M-34, M-39, M-42, plus M-38 as an extra reading (CARRY "R-5a-141 item 6"; SL:152, SL:6083, SL:7860).
B. Sent to CI-M2 by the sprint log but NOT named in the Handoff (SL:152) or CARRY (see 4(b)):
   - 15011-T L-5..L-12 and L-24..L-30 (15 task-local Docker mutations) at 86d8d7e6 (SL:3141);
   - 15023-T L-1..L-8 (8 patches; SL:4054, SL:4177-4179; W2A/EXPECTED.md title "Docker, CI-M2");
   - M-25's cycle-2 clause mutations M-c2-1, 2a, 2b, 2c, 2d, 2d-null (SL:5412; SL:5360 "Fable c2 NOTE 1 ... settled at CI-M2 by name"; R/TASK-15040-T-c2-report.md:38-57).
C. Ambiguous: 15044-T L-1..L-8 (SL:6043 "CI-M2 is the run of record" for the eight local probes; CARRY lists only M-26/27/28/42 and M-38 for that stack). Only L-7 has a Docker red.
D. Out (proved locally): section 4(a).

## 1. Plan-id mutations (group A)

### M-16 (15012-T)
- Breaks: `BackdateWorklistDerivation.HrFactsReachStart` returns `day` instead of `day.AddDays(-1)` (HrBackdateWorklistRepository.cs ~:1061).
- Patch: W1/plan-M-16.by-15012-T.at-ca0604f5.patch. Made at ca0604f5. apply --check: OK.
- Frozen reds. PLAN:385 names "the in-place-update and void kinds of HrFactsReachTests": D `HrFactsReachTests.InPlaceUpdate_UndoOffFrom1June_ListsMay` (Config/HrFactsReachTests.cs:98), `HrFactsReachTests.Void_ScheduledOffFrom1July_ListsJune` (:120).
- The report (R/TASK-15012-T-report.md:58) says by reasoning (not observed) that all five kind facts go red: also `Create_OffFrom1June_ListsMay` (:61), `Supersede_OnThenOffFrom1June_ListsMay` (:78), `Replace_OffFrom1JulyBecomesOffFrom15July_ListsJune` (:140). "Both R-D26 facts also red": names not given (unconfirmed).
- U observed: 8 red / 5 green in Unit/Worklist/HrFactsReachStartTests.cs. Docstrings name Create_OffFrom1June_StartsOnSunday31May (:46), Supersede_OnThenOffFrom1June_StartsOnSunday31May (:72), InPlaceUpdate_UndoOffFrom1June_StartsOnSunday31May (:87), Void_ScheduledOffFrom1July_StartsOnTuesday30June (:102), Void_OnlyRowOffFrom1July_StartsOnTuesday30June (:116), Replace_OffFrom1JulyBecomesOffFrom15July_StartsOnTuesday30June (:130), FirstDifferingDayWins_NotTheLastBoundary (:172). The eighth is unconfirmed.
- Interactions: no other CI-M2 item touches HrFactsReachStart (R report :58). Same method as 15012-T L-1..L-4 (out of CI-M2).
- Sent to CI-M2: PLAN:385, SL:3141, SL:7860.

### M-19 (15013-T)
- Breaks: `EnsurePayInputsUnchanged` compares `ConfigRuns` with `CustomaryDays = null` (PeriodCalculationService.cs, now line 2473).
- Patch: W1/plan-M-19.by-15013-T.at-31f83eac.patch (also W1/mut-M-19.patch). Made at 31f83eac. apply --check: OK-offset218.
- Frozen reds: D `MembershipCustomsRecheckTests.CustomEdit_TripsTheRecheck` (Concurrency/MembershipCustomsRecheckTests.cs:105). Locally also red, U: `MembershipRecheckTests.CustomAddedAfterTheCalculation_Refused` (Unit/Payroll/MembershipRecheckTests.cs:73), `MembershipRecheckTests.CustomPaidModeEditedAfterTheCalculation_Refused` (:97). "Nothing else red" (R/TASK-15013-T-report.md:~91).
- Interactions: PeriodCalculationService.cs is shared with M-27, M-38, M-39 (different methods). SL:1666: TASK-15043 and TASK-15061 edit the file near the recheck, so the patch "may need re-making"; it still applies (offset 218) but the recheck now also carries TASK-15061's flex-cap-exception comparison, so semantic equivalence of the one-line context is unconfirmed.
- Sent to CI-M2: PLAN:413 area, SL:2307, SL:2432, SL:3141.

### M-25 (15040-T)
- Breaks: the CHECK `payroll_export_records_balances_paired` loses its LEAVER-closing clause `AND (flex_exit_kind IS DISTINCT FROM 'LEAVER' OR closing_balance = 0)` in BOTH places in docker/postgres/init.sql (CREATE :4953, segment :5522).
- Patch: none, must be made from R/TASK-15040-T-report.md:90-93. init.sql is CRLF (R c2-report:64). Made at 9a01175e (proved on a throwaway PG cluster: 55 of 56 rows pass, the failing row is the fact).
- Frozen red (unique): D `PayrollExportRecordCheckTests.LeaverWithNonZeroClosing_RefusedByCheck` (Migrations/PayrollExportRecordCheckTests.cs:196).
- HIDDEN EXTRA RED (unconfirmed, by reading): `HarnessDdlMatchesInitSqlTests.HarnessDdl_Copies_MatchInitSqlSchema("PayrollExportRecordsTestSchema")` (Migrations/HarnessDdlMatchesInitSqlTests.cs:120) compares pg_get_constraintdef of the harness copy (tests/StatsTid.Tests.Regression/Payroll/PayrollExportRecordsTestSchema.cs:62,65,74 still has the clause) with a database built from init.sql. A mutated init.sql should turn that row red under M-25 and under every M-c2 mutation. It is in no frozen list. `PayrollExportRecordCheckInitSqlTextTests.The_paired_CHECK_reads_the_same_in_the_CREATE_and_in_the_segment` (class at :597, non-Docker) stays green only if both places are mutated identically.
- Sent to CI-M2: PLAN:386, SL:5236, SL:5412.

### M-26 (15044-T)
- Breaks: stale-month walk compares stretches for P only: `if (membershipTimeline is not null && x == p)` (src/Integrations/StatsTid.Integrations.Payroll/Services/FlexLedgerOpening.cs, now :335; report said :331).
- Patch: none in the repo. Executable form: perl SP17/t44t-mut.pl, id `M-26` (single exact-string edit; its from-string `if (membershipTimeline is not null)` still matches once at master). Description R/TASK-15044-T-report.md:122. Made at 588cc5a0 (probe at the 15044-T tip).
- Frozen red (unique): D `StaleMonthWalkTests.InteriorOld_FebruaryMarchAprilAtPlus30_OffTenthToNineteenthFebruary_MayNamesFebruary_ThenInOrder` (Payroll/StaleMonthWalkTests.cs:253). Also red (observed, SP17/t44t-Mruns.summary): D `Deep_MarchAndAprilExported_OffFromFirstMarch_MayNamesFebruaryThenMarchThenApril` (:179), `LateUndo_MayWithTheExit_JuneAndJulyExported_OnSavedAtFirstJune_AugustNamesMay` (:214); U `StaleMonthComparisonTests.EarliestDifferenceWins_TwoMonthsDiffer_TheEarlierIsNamed` (Unit/Payroll/StaleMonthComparisonTests.cs:207). R-nD 220/220 green.
- Interactions: LateUndo also red under M-28; Deep also red under M-29 "at a later step" (R/TASK-15044-T-report.md:126).
- Sent: PLAN:387; CARRY (TASK-15044 stack); SL:6038-6043.

### M-27 (15044-T)
- Breaks: admission's membership timeline built with employment dates (`BuildMembershipTimeline(histories.HrFacts.Concat(off row from window start to each hire) ...)`, PeriodCalculationService.cs; the original line occurs once at master).
- Patch: none in repo. SP17/t44t-mut.pl id `M-27`. Made at 588cc5a0.
- Frozen red (unique): D `StaleMonthWalkTests.EmploymentDateCorrection_UnchangedMembership_RefusesNothing` (:297; "expected 200, got 409"). Also red (observed): D `HireOnTwentiethFebruary_OffTenthToFourteenth_MarchRefusesNothing_ALaterChangeNamesFebruary_ItsCorrectionClears` (:357). U and R-nD: none.
- Interactions: HireOnTwentieth also red under M-28. PeriodCalculationService.cs shared with M-19, M-38, M-39.
- Sent: PLAN:388; CARRY.

### M-28 (15044-T)
- Breaks: ledger-start month S left out: `for (var x = s.AddMonths(1); ...)` (FlexLedgerOpening.cs:313).
- Patch: none in repo. SP17/t44t-mut.pl id `M-28`. Made at 588cc5a0.
- Frozen red (unique): D `StaleMonthWalkTests.ChangeInsideLedgerStartMonth_NamesS` (:327). Also red (observed): D Undo_JuneNamesMay (:100), Simple_FebruaryExported_OffFromFirstMarch_MarchNamesFebruary (:146), LateUndo_... (:214), HireOnTwentiethFebruary_... (:357), MidMonthLeaver_ALaterChangeToItsRecordedMonth_IsNamed_ItsCorrectionClears (:393), OffSchemeMonthChainedFromANonZeroClosing_JulyNamesJune_NothingWritten (:519), ReExportOfARecordedMonth_WithAStaleEarlierMonth_RefusedStale_NeverTheSameHashNoOp (:554). U: StaleMonthComparisonTests.SIncluded_ADifferenceOnlyInTheLedgerStartMonth_NamesS_MBeingSPlusOne (:141), CorrectionRecheck_ComparesTheStretches_AStaleEarlierMonthIsALedgerChange (:352), Admission_BuildsTheTimelineFromTheRowsItHolds_OneMembershipRead_TheTimelineTheMonthFreezes (:290).
- Interactions: overlaps M-26 (LateUndo) and M-27 (HireOnTwentieth). Same function as M-26 and M-42.
- Sent: PLAN:389; CARRY.

### M-29 (15043-T)
- Breaks: a wholly off month written as a raw record: balances null for OFF_SCHEME (PayrollExportService.cs, `var balances = flex is not null && !flex.IsUntracked ? new RecordedBalances(...)`, now ~:373; report said :372).
- Patch: none; must be made from R/TASK-15043-T-report.md:127,130. No script found; the exact edit text is not recorded. Made at d8685eae (local cluster).
- Frozen red (unique): D `SchemeExitTests.OffMonth_OffSchemeZeroZero_RejoinChains` (Payroll/SchemeExitTests.cs:275; August's export answers 409 payroll-prior-month-not-recorded). Also red: D `SchemeExitTests.OffFromTheFirstMonth_LedgerStartZeroToZero_OffScheme` (:243), `SchemeExitTests.OnOffOn_AcrossMonths_ExitInJune_JulyOffSchemeZero_AugustChainsZero_CorrectionOfJulyKeepsAllThree` (:151), `SchemeExitPlacementTests.ForwardDated_OffFromThe1stOfJuly_JunesCalculationWritesTheExit_JulyIsOffScheme` (Payroll/SchemeExitPlacementTests.cs:62).
- Interactions: M-26's Deep_ fact "would be reddened by M-29 at a later step" (R/TASK-15044-T-report.md:126).
- Sent: PLAN:390; CARRY; SL:5820, SL:5971.

### M-30 (15041-T)
- Breaks: migrator stops recognising the retired cap key by name: delete `|| string.Equals(configKey, RetiredFlexCapKey, StringComparison.Ordinal)` (src/Infrastructure/StatsTid.Infrastructure/LocalAgreementProfileMigrator.cs:330-331).
- Patch: none in repo. Executable form: node SP17/mutate.js id `M-30` (regex on that line). Made at the 15041-T tip (probe; sha not stated).
- Frozen reds (unique, R9): D `ProfileMigrationTests.RetiredFlexCapKey_IsDroppedByNameAndCounted_AlongsideALiveKey` (Config/ProfileMigrationTests.cs:255; "Expected 1 / Actual 0" on RowsDroppedInformational), `ProfileMigrationTests.RetiredFlexCapKey_AsTheOnlyKey_CreatesNoProfileRow` (:294; "Expected 2 / Actual 0"). The other 7 stay green (R/TASK-15041-T-report.md:153-161).
- Sent: PLAN:391; SL:5739.

### M-34 (15050-T)
- Breaks: day bound reads the § 7 nr. 2 day on a weekday holiday. Insert after `var plannedHours = RoundBasis(basis.Planned)!.Value;` in `FindPaidAbsenceDayBoundBreachAsync` (src/Backend/StatsTid.Backend.Api/Endpoints/SkemaEndpoints.cs, now :2331): `if (plannedHours == 0m && date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && await profileResolver.GetByEmployeeIdAtAsync(employeeId, date, ct) is { } m34Profile) plannedHours = StatsTid.SharedKernel.Calendar.DayNorm.ForWeekday(37.0m, m34Profile.PartTimeFraction);`
- Patch: none in repo (log only: SP17/t50t-mut-M-34.log). Snippet in R/TASK-15050-T-report.md:110-116. Made at c60a41d2 (before R-5a-142 / ad2ab6b5).
- Frozen red (unique): D `SkemaDayAsPayCountsItTests.PaidAbsenceOnHoliday_Refused` (Skema/SkemaDayAsPayCountsItTests.cs:136). 85 facts across 10 classes gave exactly this one red ("expected the day-bound 422, got 200").
- RISK (unconfirmed): after R-5a-142 (commit ad2ab6b5) the function has a second check ("the day as pay allocates it", SkemaEndpoints.cs just after :2331) that may still refuse a sick day on a holiday, which would mask M-34. No later report re-runs M-34. Re-prove before freezing.
- Sent: PLAN:402; CARRY (TASK-15050 stack); SL:6304.

### M-39 (15051-T)
- Breaks: replay re-reads live customs: after `var inputs = FrozenEvaluationInputs(plan, frozen);` add `inputs = inputs with { CustomaryDays = await ResolvePieceCustomsAsync(frozen.Pieces, ct) };` (PeriodCalculationService.cs ~:3593, ReplayAsync).
- Patch: SP17/t15051/M39.patch (NOT in the repo; copy it before the scratchpad is cleaned). Made at the 15051-T pass-1 tip (file blob df0f2d55; no named sha). apply --check: OK (no offset).
- Frozen reds (R-5a-151 item 5; SL:6998; CARRY): D (unique) `ReplayAfterLiveEditsTests.ReplayOfARecordedMonth_AfterLiveEditsToCustomsMembershipAndOfficeHours_ReproducesIt` (Payroll/ReplayAfterLiveEditsTests.cs:79; closing -3.40 against recorded -10.80). U: `MembershipBoundaryFreezeTests.W0Manifest_WithoutTheWaveOneMembers_Replays_OnAServiceWithNeitherReader` (Unit/Payroll/MembershipBoundaryFreezeTests.cs:496), `PayrollFlexInputsRequestTests.Replay_SendsTheFrozenValues_NotTheLiveOnes` (Unit/Payroll/PayrollFlexInputsRequestTests.cs:94), `PayrollFlexInputsRequestTests.Replay_OfAProofWithoutCustoms_SendsAnEmptyCustomsList_AndNoMembership` (:124). The Docker run: 30 replay facts across 6 classes, 1 red.
- Interactions: the three Unit reds show in CI's Unit job, not the Docker job. The fix-c1 report did not re-run M-39 (R/TASK-15051-T-fix-c1-report.md:67).
- Sent: PLAN:411; CARRY; SL:6944, SL:6998.

### M-42 (15044-T)
- Breaks: the EmployedIn skip moved below the stretch compare (FlexLedgerOpening.cs :318 block).
- Patch: none in repo. SP17/t44t-mut.pl id `M-42`. Made at 588cc5a0.
- Frozen red (unique): D `StaleMonthWalkTests.NoEmployedDayMonthWithMembershipChange_NotNamed_SuccessorCase4c` (:483; "Expected 2026-03, Actual 2026-02"); U `StaleMonthComparisonTests.NoEmployedDayMonth_IsSkipped_ItsSuccessorIsCompared` (:187).
- Interactions: same function as M-26 and M-28.
- Sent: PLAN:418ff; CARRY.

### M-38 (15013-T), extra reading only
- Breaks: frozen timeline makes one run per HR-facts row: `if (onFlexScheme != timeline[^1].OnFlexScheme || rows.Any(r => r.EffectiveFrom == day))` (PeriodCalculationService.cs, now ~:2279).
- Patch: W1/mut-M-38.patch. Made at the 15013-T tip (index 13c2596b). apply --check: OK-offset215.
- Not a uniqueness claim (CARRY; SL:6083). Read red: D `StaleMonthWalkTests.RegimeOnlyEdit_RefusesNothing` (:425), `StaleMonthWalkTests.NullToExplicitOn_RefusesNothing` (:449). No executed red exists for these (SL:6083 NOTE 6).
- Known U reds (R/TASK-15013-T-report.md:68): `MembershipTimelineTests.FrozenTimeline_RegimeOnlyRow_OneRun` (Unit/Payroll/MembershipTimelineTests.cs:213), `FrozenTimeline_NullToExplicitOn_OneRun` (:240), `MembershipBoundaryFreezeTests.RegimeOnlyRow_AndNullToExplicitOnRow_AddNoBoundary` (:93), `MembershipBoundaryFreezeTests.MembershipChange_CutsTheMonth_AtTheChangeDay_AsAnEmployeeProfileChange` (:54).
- Interactions: the patch changes the frozen timeline that M-26/27/28/42's facts and M-19's recheck run through, so it can add reds to those facts. Keep it out of any run that carries them unless every extra is accepted. No Docker red has been observed under it.
- Sent: CARRY; SL:6083, SL:152, SL:7860.

## 2. Task-local Docker mutations that SL sends to CI-M2 (group B)

### 2.1 15011-T/L-5..L-12, L-24..L-30 (SL:3141, "at 86d8d7e6")
Patch dir W1/, files task-local-15011-T_L-<n>.at-86d8d7e6.patch. Reports: R/TASK-15011-T-report.md:132-154, -c2-report.md:48-60, 99-101, 120-170, 225-292, -c3-report.md:15-113 (c3 regenerated L-6, L-7, L-11, L-12 and says all apply at its tip, c3-report:57-80). Reds are predicted from code, not observed (c2-report: "predicted"; report :127 "not run").
apply --check at master: OK for L-6, L-9, L-10, L-24, L-30. FAIL (source moved, must be re-made): L-5 (CustomaryDayEndpoints.cs:413), L-7 (HrBackdateWorklistRepository.cs:2104), L-8 (CustomaryDayEndpoints.cs:250), L-11 (:2119), L-12 (:2126), L-25 (:2140), L-26 (:2124), L-27 (:2120), L-28 (:1356), L-29 (:2422). Probable cause: later commits cc602a52, bc450a65, 9d3454db.

- L-5: void route's `AcquireExclusiveAsync` deleted. File CustomaryDayEndpoints.cs. FAIL. Reds: D `PayInputsLockCensusTests.CustomaryDayVoid_WaitsFirst_HoldsNothingElse` (Concurrency/PayInputsLockCensusTests.cs:781); R-nD `PayInputsLockCallSiteCensusTests.EveryPayInputsLockCallSite_HasADisposition` (:1483; the "Exclusive x3 (table: 4)" text predates later census changes, unconfirmed). Notes: none.
- L-6: settled-year upsert line `ids.AddRange(await UpsertAndEmitSettledYearsAsync(...))` deleted. File HrBackdateWorklistRepository.cs. OK. Reds: D `CustomaryDayWorklistTests.CreateWithdrawReinstate_EachWriteListsMarchAndTheSettledYear_OneTriggerEach` (Worklist/CustomaryDayWorklistTests.cs:55), `RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow` (:114), `AgreementScopedCustom_ListsOnlyThatAgreementsEmployeesOfTheOrganisation` (:143), `CustomaryDayVoidTests.VoidANotYetStartedCustom_InsideASettledYear_ListsTheSettledYear_OneTrigger` (Config/CustomaryDayVoidTests.cs:95). No unique red. Same four facts as L-7: separate runs (R-5a-76, c2-report:99-101).
- L-7: trigger event id replaced by `Guid.NewGuid()`. Same file. FAIL. Reds: the same four facts (event-id assertion). Separate run from L-6; row-count assertion under L-6 fails first and hides L-7.
- L-8: withdraw reach starts at `current.ValidFrom`. CustomaryDayEndpoints.cs. FAIL. Red: D `CustomaryDayWorklistTests.WithdrawFromAfterTheDay_ReachesNoDay_ListsNothing` (:248) only.
- L-9: `AND status = 'ACTIVE'` deleted in `FindOverlapAsync`. CustomaryDayRepository.cs. OK. Red: D `CustomaryDayVoidTests.AVoidedCustom_NoLongerBlocksItsDay` (:142).
- L-10: reinstate's `IsRefusedPaidMode` block deleted. CustomaryDayEndpoints.cs. OK. Red: D `CustomaryDayOnRequestTests.OnRequestCustom_RefusedOnCreateAndUpdate` (Config/CustomaryDayOnRequestTests.cs:38), arm 2 only.
- L-11: `var firstExamined = exported.EarliestMonthStart;` (drops the week-start clamp). HrBackdateWorklistRepository.cs. FAIL. Red: D `CustomaryDayWorklistTests.BoundaryWeek_31March_IsPaidByApril_ListsAprilWithTheDayAsEffectiveFrom` (:173) only. Shares its only red with L-12: separate runs (c2-report:53).
- L-12: `SelectExportedMonthsAsync(...)` filtered `.Where(e => e.Year == day.Year && e.Month == day.Month)`. Same file. FAIL. Red: the same fact (:173). Separate from L-11.
- L-24: sort removed in the Skema settled-year loop (`foreach (... in settledReports)`; SkemaEndpoints.cs:3568-3569 at the time). OK. Red: D `SkemaSaveWorklistOrderTests.SettledYearsOfTwoTypes_ListedInCanonicalOrder_NotInRequestOrder` (Skema/SkemaSaveWorklistOrderTests.cs:40) only. Same file as M-34 (different method).
- L-25: `OrderBy` becomes `OrderByDescending` on the settled-year order. HrBackdateWorklistRepository.cs. FAIL. Red: D `CustomaryDayWorklistTests.TwoSettledYearsOfDifferentTypes_AreAppendedInCanonicalOrder_AfterTheExportedMonth` (:201) only. Not with L-6/L-7.
- L-26: customs loop clipped at today again (`Earlier(toExclusive, FirstDayOfNextMonth(today))`). Same file. FAIL. Red: D `CustomaryDayWorklistTests.CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary` (:297) only. No unique red; shares it with L-27 and L-29: three separate runs (c2-report:284).
- L-27: `var examinedUntil = exported.LatestMonthStart;`. Same file. FAIL. Reds: the L-26 fact (:297) plus CreateWithdrawReinstate_... (:55), RecurringCustom_... (:114), AgreementScopedCustom_... (:143), TwoSettledYearsOfDifferentTypes_... (:201). Has unique reds.
- L-28: open-ended branch clipped at today again (`hi = FirstDayOfNextMonth(CopenhagenBusinessDate.Today(_timeProvider))`; the selection method loses `static`). Same file. FAIL. Reds: D `HrBackdateWorklistRepositoryTests.WriteForExportedMonths_OpenEnded_SelectsEveryExportedMonthFromTheChangesMonth_EvenOneExportedAhead` (Worklist/HrBackdateWorklistRepositoryTests.cs:172), `..._OpenEnded_ListsTheNextMonthExportedAhead_WithTheCurrentOnes` (:1239), `..._OpenEnded_From2December_ListsJanuaryExportedAhead_NotNovember` (:1265), `..._OpenEnded_From2November_ListsNovemberAndJanuary_NothingForTheUnexportedDecember` (:1291), `ScheduledProfileChangeEndpointTests.PUT_FutureDated_InALaterMonth_ListsTheMonthExportedAhead_NotTheEarlierOne` (EmployeeProfile/ScheduledProfileChangeEndpointTests.cs:556). Unique.
- L-29: span read returns the earliest month as the latest (`GetFieldValue<DateOnly>(0)` twice). Same file. FAIL. Reds: the L-26 fact (:297) plus `RecurringCustom_...` (:114). Separate from L-26 and L-27.
- L-30: `lo` taken from the day's week-start month in the per-day selection. Same file. OK. Reds (c3-report:35-47): `WriteForExportedMonths_OpenEnded_From2December_...NotNovember` (:1265), `WriteForExportedMonths_OpenEnded_SelectsEveryExportedMonthFromTheChangesMonth_...` (:172), `CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn` (:327). No unique red (c2's "unique kind-R red" was corrected in c3). Own run.
- The c3 re-seeded fact (:327) is "CI-pending, never run"; expected red also under L-26, L-27, L-29, L-30 (c3-report:112).

### 2.2 15023-T/L-1..L-8 (SL:4054 says L-1..L-5; the patches and EXPECTED.md cover L-1..L-8; SL:4177-4179)
Patches W2A/15023-T_L-<n>.patch, all edit src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs only. Made at 86109beb (TASK-15023 tip), valid at d772d977 (EXPECTED.md:3; SL:4170). EXPECTED.md corrected at 63eaa138 (SL:4177). Facts are in Approval/SendCheckCalendarTests.cs. apply --check at master: OK only L-4; FAIL L-1, L-2, L-3, L-5, L-6, L-7, L-8 (ApprovalEndpoints.cs later edited by ad2ab6b5, cc602a52, 83b94355). SL:4179 orders every patch re-made on CI-W2's green sha.

- L-1: step 4b (`WithoutGivenToAllDaysOffAsync`) call commented out. Frozen reds (EXPECTED.md), seven D: June5_EmptyWithWholePaidGivenToAllCustom_Sent (:64), CustomCoveredDay_CountsInTotalAndCovered_AndIsNotMissing (:82), December24_EmptyWithWholePaidGivenToAllCustom_Sent (:101; unique), Transfer_EachDayUsesTheOrganisationInForceOnIt_Sent (:256), AgreementChange_EachDayUsesTheAgreementInForceOnIt_Sent (:296), June5_RecurringWholePaidGivenToAllCustom_Sent (:334), EmployeeApprove_ByIdAdapter_December24WithCustom_Sent (:442). Plus named reds `PayPin.DemoPayLinesPinTests.World20260115_December2025_EqualsGolden` (PayPin/DemoPayLinesPinTests.cs:44) and `World20260715_June2026_EqualsGolden` (:48), read by the "demo load failed" assertion text (PIN-1 is red by design at CI-W2). RUNS ALONE; masks L-2..L-8. STALE at master (unconfirmed): TASK-15051 added `SendCheckClosureDayTests` (Approval/SendCheckClosureDayTests.cs: WholeDayClosureDay_OnTheOnlyEmptyWeekday_MonthIsSent :47, PaidHoursCustom_FillingTheDay_Covers_Sent :113, PaidFromTimeCustom_AtTheWindowsStart_Covers_Sent :149, HalfTimer_ScaledHoursCustomFillingTheDay_Covers_Sent :202) and renamed `December24_ClosureDay_NotCovered` to `December24_WholeDayClosureDay_Covers_Sent` (SendCheckCalendarTests.cs:136, now answers 200). Several of these should also go red under L-1; the frozen list predates them.
- L-2: `IsVoided: false` in `ToPrecedenceInput`. Red: December24_VoidedCustom_NotCovered (:190) only. Does not stack with L-7 (ApprovalEndpoints.cs:2295 at the time).
- L-3: custom's organisation is `user.PrimaryOrgId`, not the dated profile's. Reds: Transfer_EachDayUsesTheOrganisationInForceOnIt_Sent (:256), Transfer_CustomsOnTheWrongSideOfTheTransfer_Refused (:274; unique). Does not stack with L-6 (:2233) or L-4 (:2243).
- L-4: `catch (EmployeeProfileNotFoundException)` removed. Red: RecordGap_Refused422_NamingTheDay_NotAServerError (:389) only (500 instead of 422). The only patch that applies cleanly at master.
- L-5: `Part: "WHOLE_DAY"` condition dropped. Reds: December24_PartDayFromTime_NotCovered (:149), December24_PartDayHours_NotCovered (:162). Does not stack with L-6 (:2274). At master TASK-15051 also pins part-day closures (SendCheckClosureDayTests.PartDayClosure_FromTime_StillRefused_Naming0515 :80, PartDayClosure_Hours_StillRefused_Naming0515 :93, red under 15051-T/L-5, a different edit); whether 15023's L-5 also reddens them is unconfirmed.
- L-6: agreement given to `CustomaryDayPrecedence.Select` is the month-start agreement. Reds: AgreementChange_EachDayUsesTheAgreementInForceOnIt_Sent (:296), AgreementChange_CustomsOnTheWrongSideOfTheChange_Refused (:314; unique). Does not stack with L-5 or L-3.
- L-7: `ValidTo: null` in `ToPrecedenceInput`. Red: December24_WithdrawnCustom_NotCovered (:351) only.
- L-8: `RecurringDay: null` in `ToPrecedenceInput`. Reds: June5_RecurringWholePaidGivenToAllCustom_Sent (:334) plus both PIN-1 facts (:44, :48). Shares PIN-1 reds with L-1: runs apart from L-1 (SL:4177).
- EXPECTED.md stacking: pairs that stack L-7+L-8, L-4+L-6, L-2+L-8, L-3+L-5, L-4+L-5, L-2+L-5. Conflicts: L-5/L-6, L-2/L-7, L-3/L-6, L-3/L-4.
- All fact names above exist at master (SendCheckCalendarTests.cs lines as cited).

### 2.3 M-25's cycle-2 clause mutations (SL:5412, SL:5360; R/TASK-15040-T-c2-report.md:38-57)
No patches. Proved as SQL harness rows on a throwaway PG cluster from a detached worktree at 71aa7244. Each edits init.sql in both places (CREATE :4935-4975, segment :5503-5535); CRLF needs `\r?\n`. Facts are in Migrations/PayrollExportRecordCheckTests.cs (Docker, full init.sql via `ApplyFullSchemaAsync`).
- M-c2-1 (the not-null line dropped): `LedgerRecord_WithNullRemovedOrDailyExcess_RefusedByCheck` (:471) and `ForfeitedOrPaid_WithRemovedHoursZeroOrNull_RefusedByCheck` (:337; the two null-removed rows, a second consumer of the clause).
- M-c2-2a (`BETWEEN` replaced by `OR TRUE`): `ExitDate_OutsideTheRecordsMonth_RefusedByCheck` (:489), all 6 refused rows.
- M-c2-2b (OFF_SCHEME clause cut back to opening = closing = 0): `OffScheme_WithAnExitOrRemovedOrExcludedHours_RefusedByCheck` (:510), all 3 rows.
- M-c2-2c (breach clause removed): `Breach_WhenTheMonthEndsInAnExit_RefusedByCheck_ElseAccepted` (:531): LEAVER breach 0, LEAVER breach 1.50, last-day LEFT_SCHEME breach 0.
- M-c2-2d (regex replaced by `<> ''`): `Stretches_MustMatchTheFormat_NullAndMalformedRefused_WellFormedAccepted` (:555), 11 shape rows.
- M-c2-2d-null (`IS NOT NULL` before the regex dropped): the same Stretches_MustMatchTheFormat_... fact (null row) and `LedgerRecord_WithoutStretches_RefusedByCheck` (:273, null row).
- Why at CI-M2: the first runs of 2b, 2c, 2d-null reused databases the no-op runs had created (R c2-report:64); SL:5360 (Fable c2 NOTE 1) wants that settled by name.
- Interaction: M-25 and the M-c2 set edit different lines of the same CHECK in the same two places. All share the unconfirmed HarnessDdl drift red noted under M-25.

## 3. Source files each patch touches (for the partition)

- src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs: M-16 (BackdateWorklistDerivation.HrFactsReachStart ~:1061); 15011-T L-6, L-7 (writer), L-11, L-12 (selection), L-25, L-26, L-27, L-29 (examined-days bound), L-28 (:1356 area), L-30.
- src/Backend/StatsTid.Backend.Api/Endpoints/CustomaryDayEndpoints.cs: 15011-T L-5, L-8, L-10.
- src/Infrastructure/StatsTid.Infrastructure/CustomaryDayRepository.cs: 15011-T L-9.
- src/Backend/StatsTid.Backend.Api/Endpoints/SkemaEndpoints.cs: 15011-T L-24 (~:3568); M-34 (:2331).
- src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs: 15023-T L-1..L-8.
- src/Integrations/StatsTid.Integrations.Payroll/Services/PeriodCalculationService.cs: M-19 (:2473), M-38 (~:2279), M-27 (BuildMembershipTimeline call), M-39 (~:3593).
- src/Integrations/StatsTid.Integrations.Payroll/Services/FlexLedgerOpening.cs: M-26 (:335), M-28 (:313), M-42 (:318).
- src/Integrations/StatsTid.Integrations.Payroll/Services/PayrollExportService.cs: M-29 (~:373).
- src/Infrastructure/StatsTid.Infrastructure/LocalAgreementProfileMigrator.cs: M-30 (:330-331).
- docker/postgres/init.sql: M-25 (:4953, :5522); M-c2-1, 2a, 2b, 2c, 2d, 2d-null (CHECK body :4935-4975 and :5503-5535).

Overlapping reds (so "unique" can fail if run together): M-26 and M-28 share LateUndo_...; M-27 and M-28 share HireOnTwentiethFebruary_...; M-29 may add M-26's Deep_; M-38 changes the frozen timeline that M-19 and M-26/27/28/42 run through; 15011-T pairs L-6/L-7, L-11/L-12, L-26/L-27/L-29, L-28/L-30 share reds (own runs, per the reports); 15023-T L-1 and L-8 share PIN-1; every init.sql mutation shares the (unconfirmed) HarnessDdl drift row. M-26, M-28, M-42 edit the same function on different lines, so they stack textually.

## 4. Lists

### (a) Explicitly OUT of CI-M2 (proved locally)
- 15013-T L-3 (Docker copy W1/task-local-15013-T_L-3.at-31f83eac.patch, applies OK at master): R-5a-84, "stays out of CI-M2, proved locally by its five unit reds" (SL:2397, SL:2432, SL:2447; R/TASK-15013-T-c2-report.md:26). Only M-19 goes to CI-M2 from 15013-T. (Its other L-1..L-14, M-20, M-7: local.)
- 15012-T L-1..L-4: Unit facts, "Task-local, Unit, observed" (R/TASK-15012-T-report.md:61-66; c2-report:31-32). SL:3141 sends only M-16 from 15012-T. Patches W1/task-local-15012-T_L-1..3.at-ca0604f5 and L-4.at-1224610f all apply OK.
- 15011-T L-1..L-4, L-13..L-23: Unit, local.
- 15040-T L-1..L-4: non-Docker/Unit, local (R/TASK-15040-T-report.md:99-104).
- 15041-T L-1..L-5: local (R/TASK-15041-T-report.md:227).
- 15043-T M-41 and L-1..L-12: local (PLAN M-41 row "local"; SL:5820). CARRY: "M-41's Docker reading, if any, per the plan row"; no Docker red recorded.
- 15050-T L-1..L-10 (and 15052 L-1..L-23, W-1..W-4, M-31..M-33), 15051-T L-1..L-12, 15054's mutations: CARRY "None is a CI-M2 item". W2e (15060-T, 15061-T, 15091-T, 15062, 15095): CARRY and PLAN:420 "no CI mutation item".
- CI-M0 items (M-8..M-13, M-36, M-37, M-40, M-45, M-47) and the PLAN's "local" ids.

### (b) Contradictions between sources
1. Handoff SL:152, CARRY and PLAN:1107 list only plan ids (+ M-38). But SL:3141 sends 15011-T L-5..L-12, L-24..L-30; SL:4054/4177-4179 and W2A/EXPECTED.md send 15023-T L-1..L-8; SL:5412 sends M-25's six cycle-2 clause mutations. CARRY has no CI-M2 entry for the 15011, 15012, 15013, 15023 or 15040 stacks (it starts at the TASK-15043 stack).
2. SL:4054 says 15023-T "L-1 to L-5" for CI-M2; the patches and EXPECTED.md hold L-1..L-8 and SL:4177 treats L-8 as a CI-M2 item (PIN-1).
3. SL:6043 says CI-M2 is the run of record for 15044-T's eight local probes L-1..L-8; CARRY (same stack) lists only M-26/27/28/42 and M-38. L-1..L-6 and L-8 are Unit-only; only L-7 has a Docker red (`FlexLedgerRaceTests.TwoFirstExports_EarlierMonthFirst_LaterGetsLedgerChanged_RetryChains`, Payroll/FlexLedgerRaceTests.cs:272, plus U `StaleMonthComparisonTests.Recheck_ALedgerStartBeforeTheTimeline_IsALedgerChange_NeverACutOutsideIt` :384).
4. PLAN's M-38 row says "local" and the post-table sentence says it left CI-M2 at draft 3; SL:6083, SL:152, CARRY re-add it as an extra reading (R-5a-141 item 6). Its two Docker facts have "no mutation claim" and "no executed red" (SL:6083 NOTE 6).
5. M-16: the plan names two Docker kinds (in-place update, void); the report claims all five kind facts go red (by reasoning only).
6. M-25: no source lists the HarnessDdl drift row, which should go red under any init.sql CHECK mutation.
7. PLAN:413 "unchanged since W1" for the M-19 code is stale (SL:1666); the patch still applies (offset 218).
8. W2A/EXPECTED.md frozen lists predate TASK-15051's rewrite of the send check's coverage test and its new `SendCheckClosureDayTests`; at master the lists are likely incomplete (L-1, possibly L-5).
9. M-34's red was measured at c60a41d2, before R-5a-142's second bound check, and never re-run.
10. M-29 has no recorded edit text (only "balances null for OFF_SCHEME").

### (c) Patch inventory on disk (for re-making)
In the repo working tree under .claude/plans/s150/: W1/ (the 15011-T task-local-*.at-86d8d7e6 set, plan-M-16, plan-M-19, task-local-15012-T_L-*, task-local-15013-T_L-3, mut-M-19, mut-M-38) and W2A/ (15023-T_L-1..8 + EXPECTED.md).
Only in SP17: t15051/M39.patch (also L1..L9 and fixc1-*.patch for 15051-T), t44t-mut.pl (M-26/27/28/42 and 15044-T L-1..L-8 as executable edits), mutate.js (M-30), t50t-mut-M-34.log. No file anywhere for M-25, M-c2-*, M-29; M-34 has only the snippet in the report.
