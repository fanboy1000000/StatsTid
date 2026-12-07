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
