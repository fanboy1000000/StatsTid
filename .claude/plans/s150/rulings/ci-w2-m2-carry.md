# CI-W2 and CI-M2: what wave 2c hands them, by name

*Kept by the Orchestrator. Each W2c merge appends its reads here; CI-W2 and CI-M2 read every name below off the run.*

## From the TASK-15043 stack (merged `468929b0`; `docs/sprints/SPRINT-150.md`, "Read at CI-W2 by name")
- **CI-W2:**
  - TASK-15043-T's 27 new and re-pinned Docker facts, and those of its cycle 2 (`.claude/plans/s150/reports/TASK-15043-T-report.md`, `TASK-15043-T-c2-report.md`);
  - every R-D53 window class.
- **CI-M2:** M-29 (and M-41's Docker reading, if any, per the plan row).

## From the TASK-15044 stack (R-D62; R-5a-141)
- **CI-W2:**
  - **the 14 new `StaleMonthWalkTests` facts.** Ten fail on master `567cadb1` (F) and four hold there (R: `EmploymentDateCorrection_UnchangedMembership_RefusesNothing`, `RegimeOnlyEdit_RefusesNothing`, `NullToExplicitOn_RefusesNothing`, `NoEmployedDayMonthWithMembershipChange_NotNamed_SuccessorCase4c`);
  - **the 12 repaired Docker facts:**
    - `EmploymentWindowPayrollTests.TwoSpells_FlexDeltaCarriesThroughNotEmployedMiddleSegment`;
    - `FrozenInputsSlotTests.Replay_ProjectionRowAbsent_LoadsFrozenInputsFromEvent_Succeeds`;
    - the ten `ReplayFrozenInputsTests` facts through `CalculateSeptemberAsync`;
  - **deviation 3's Docker reach:** `FlexLedgerRaceTests.TwoFirstExports_EarlierMonthFirst_LaterGetsLedgerChanged_RetryChains`;
  - R-D48's 14 facts, unchanged (one renamed earlier: `Leaver_LastDayWed30Sep_…_SeptemberClosesAtZero_Forfeits480`).
- **CI-M2:**
  - **M-26:** the unique red is `InteriorOld_…MayNamesFebruary_ThenInOrder`; `Deep_…` also goes red;
  - **M-27:** `EmploymentDateCorrection_UnchangedMembership_RefusesNothing`;
  - **M-28:** `ChangeInsideLedgerStartMonth_NamesS`;
  - **M-42:** `NoEmployedDayMonthWithMembershipChange_NotNamed_SuccessorCase4c`;
  - **R-5a-141 item 6:** also run M-38 and read `RegimeOnlyEdit_RefusesNothing` and `NullToExplicitOn_RefusesNothing` red. This is an extra reading, not a uniqueness claim.
- **The mutation patches:** TASK-15044-T's report (`.claude/plans/s150/reports/TASK-15044-T-report.md`, "The mutations") gives each change at `588cc5a0`'s line numbers.

## From the TASK-15050 stack (W2d; merged `a435935f`; Step 5a R-5a-142 … R-5a-150)
- **CI-W2:**
  - **Every Docker fact the stack adds or re-pins, all run so far only on local PostgreSQL 16 clusters:**
    - `SkemaDayAsPayCountsItTests` (19: RQ-f's holiday and fully credited day, unpaid leave in the bound, a part-day custom, office hours, `days[]` and `creditedHours`, R-5a-142's pin `UnpaidLeaveBesideAKeptCareDay_AfterTheFractionIsRaised_Refused_MaxHoursZero`, and the four served-cap facts `MonthRead_DailyCreditCap…`);
    - `TeamOverviewAggregateTests` (28, with R-D65's `TeamOverview_ProfileReadFails_RowsKeepTheirOwnNorm_No500` and `TeamOverview_FractionReadFails_OnlyTheDayNoRecordCoversFallsBackToFullTime_13340`);
    - `S120SkemaSpecRuntimeTests` (the day row's seven keys);
    - `ScreenMonthNormTests`, `SkemaMonthRecordGapTests`, `YearOverviewTests` (R-D64's re-pins);
    - the bound and full-day-guard classes the pin run listed (`.claude/plans/s150/reports/TASK-15050-T-pin-report.md`).
  - **A watch item, not a pin:** `LeaverAccrualEndCapTests.Summary_LeaverVacationEarned_StopsAtLeaveMonth(2026, 2, "12.50")` (`:87`). It answered `NotFound` once under parallel load on a local cluster and passes alone (TASK-15050-T addendum). If it fails on CI, read it as a possible ordering flake first, and diagnose before re-running.
- **CI-M2:**
  - **M-34:** the day bound reads the § 7 nr. 2 day on a holiday, which must turn `PaidAbsenceOnHoliday_Refused` (RQ-f) red. Plan `:402`.
  - The stack's local mutations (15050-T/L-1 … L-21; 15052/L-1 … L-23, W-1 … W-4; M-31 … M-33) are recorded in the reports under `.claude/plans/s150/reports/TASK-15050*` and `TASK-15052*`. None is a CI-M2 item.

## From the TASK-15051 stack (W2d; merged `f97432fd`; Step 5a R-5a-151 … R-5a-153)
- **CI-W2:**
  - **Every Docker fact the stack adds or re-pins**, all run so far only on local PostgreSQL 16 clusters (the reports: `.claude/plans/s150/reports/TASK-15051-T-report.md`, `-fix-c1-report.md`, `-fix-c2-report.md`):
    - `Approval/SendCheckClosureDayTests` (11) and the renamed re-pin `SendCheckCalendarTests.December24_WholeDayClosureDay_Covers_Sent`;
    - `Config/CustomaryDayFromTimeValidationTests` (13) and the re-pin `CustomaryDaysTests.CreateWithdrawReinstate_EachAudited`;
    - `Payroll/CustomaryDayRederivationTests` (5, with R-5a-151's reinstate fact);
    - `Payroll/ReplayAfterLiveEditsTests` (4; R-5a-151 renamed `NonVacuity_ThePaidDayOffRecordedBeforeTheMonth_MovesTheClosingToMinus340`);
    - `Payroll/ClockTimeCustomRefusalTests.FromTimeCustom_OnAFridayWithNoOfficeHours_RefusesTheMonth_422_NothingWritten` (re-pinned, the custom seeded by SQL);
    - `Worklist/CustomaryDayRederivationWorklistTests.cs`: `CustomaryDaySettledYearReportTests` and `CustomaryDayWorklistNarrowingTests` (with R-5a-151's outranked-booking and transfer facts);
    - `Skema/CustomaryDayEmployeeLockRaceTests` (kind F; it can take up to 30 s);
    - `QuotaUseWriterCensusTests.CustomaryDayCreate_Rederives`;
    - the 17 existing customs hand-off facts (`CustomaryDayWorklistTests`, `CustomaryDayVoidTests`, `CustomaryDayOnRequestTests`), which must stay green unedited.
- **CI-M2:**
  - **M-39** (replay re-reads live customs instead of the frozen list; the patch is TASK-15051-T's `M39.patch`): **four expected reds** (R-5a-151 item 5):
    - the Docker headline fact `ReplayAfterLiveEditsTests.ReplayOfARecordedMonth_AfterLiveEditsToCustomsMembershipAndOfficeHours_ReproducesIt`, its unique Docker red (closing −3.40 against the recorded −10.80);
    - three Unit facts: `MembershipBoundaryFreezeTests.W0Manifest_WithoutTheWaveOneMembers_Replays_OnAServiceWithNeitherReader`, `PayrollFlexInputsRequestTests.Replay_SendsTheFrozenValues_NotTheLiveOnes`, and `PayrollFlexInputsRequestTests.Replay_OfAProofWithoutCustoms_SendsAnEmptyCustomsList_AndNoMembership`.
  - The stack's local mutations (`15051-T/L-1` … `L-12`) are recorded in the reports. None is a CI-M2 item.
