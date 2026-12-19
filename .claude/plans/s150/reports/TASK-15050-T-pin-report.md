*Saved verbatim by the Orchestrator on 2026-12-08, from the `test-qa` agent's final message (run on Opus, R-5a-138).*

## R-5a-142 fix check at `ad2ab6b5`

The fix works: the red pin from R-5a-142 is green at `ad2ab6b5`, all 154 facts in the 18 classes the fix touches pass on the local cluster, and the gate is green. No file was edited.

### The pin
- **Fact:** `SkemaDayAsPayCountsItTests.UnpaidLeaveBesideAKeptCareDay_AfterTheFractionIsRaised_Refused_MaxHoursZero` passes, reported as `Passed … [1 s]`.
- **What that covers:**
  - A whole care day of 3.70 h is saved at fraction 0.5.
  - The profile writer back-dates the fraction to 1.0 from 1 June.
  - Unpaid leave of 3.70 h on 11 June, a day with no care day, is accepted.
  - Unpaid leave of 3.70 h on 10 June, beside the kept care day, now gets 422 `paid-absence-day-bound` with `plannedHours` 7.40 and `maxHours` 0, and only the care day stays stored.
- **Membership:** `MonthRead_MembershipOffTenthToNineteenth_FlagsTheDays_FlexTotalPlus840` is also green.

### Classes run on a fresh local PostgreSQL 16 cluster (port 55650; stopped and deleted, probe worktree removed)
154 facts, all green:

| Area | Class | Facts |
|---|---|---|
| The new pin's class | `SkemaDayAsPayCountsItTests` | 15 |
| Day bound and full-day guard | `QuotaGateJudgedChangeTests` | 10 |
| | `PaidAbsenceDayBoundTests` | 5 |
| | `PaidAbsenceDayBoundRaceTests` | 2 |
| | `SkemaFullDayOnlyGuardTests` | 23 |
| | `FullDayOnlyMigrationTests` | 2 |
| | `SkemaCellClearBoundTests` (includes `MistakenCareDay_ClearThenWork_200_DayBack`) | 6 |
| | `SkemaMonthlyAccrualGuardTests` | 8 |
| | `ParkedSkemaSaveTests` | 4 |
| | `ChildSickIllnessChainTests` | 6 |
| | `ChildSickSaveTests` | 3 |
| | `Adr032ConsumptionPinTests` | 12 |
| Skema month read | `S120SkemaSpecRuntimeTests` | 4 |
| | `ScreenMonthNormTests` | 3 |
| | `SkemaMonthRecordGapTests` | 2 |
| | `SkemaRowPreferencesMonthGetTests` | 13 |
| | `SkemaSpecialHolidayRowTests` | 8 |
| Team overview | `TeamOverviewAggregateTests` | 28 |

### Mutation 15050-T/L-12
- **The change:** I removed only the new per-code allocation loop in `FindPaidAbsenceDayBoundBreachAsync` and kept the stored-hours check.
- **Run:** all of `SkemaDayAsPayCountsItTests` and `SkemaCellClearBoundTests`, 21 facts.
- **Result:** exactly one red, the R-5a-142 pin, with its old failure: `expected the day-bound 422, got 200: {"saved":1}`.
- **Revert:** afterwards the probe's `src` matched `ad2ab6b5` again. The main worktree's `git status` is clean, and its head is `ad2ab6b5`.

### Gate at `ad2ab6b5`
- **Build** (full rebuild, not incremental): 0 errors, 145 warnings.
- **Unit:** 2293/2293.
- **Regression `Category!=Docker`:** 220/220.
- **GOLDEN-CHECK:** prints nothing.

The run is also recorded in `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15050-T-report.md`.
