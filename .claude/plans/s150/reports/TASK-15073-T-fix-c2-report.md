TASK-15073-T-FIX-C2-REPORT

The fix commit is `cdbf9da0`, on top of `f5c23ac6`. It touches three files under `tests/` only, and no `src`, `docker`, `tools`, `frontend` or `docs` file changed. The shim is not in the commit.

**1. Accepted norm ids: built, observed red.**
- `NormIds_AreExactlyTheThree_AndAnyOtherIdIsNotFound` now asserts the three-id set over `GetAvailableRules("OK26")`, the accepted set. It still asserts it over `GetAll()` (the classification table) as well. The docstring is corrected.
- New mutation L-5b adds `NORM_CHECK_EXTRA` to the accepted list with a dispatch arm and no classification. Only this fact goes red; the inventory facts stay green. Assertion text:
  - `Expected: ["NORM_CHECK_37H","NORM_CHECK_ANNUAL","NORM_CHECK_WEEKLY"]`
  - `Actual: ["NORM_CHECK_37H","NORM_CHECK_ANNUAL","NORM_CHECK_EXTRA","NORM_CHECK_WEEKLY"]`
- L-5 from cycle 1 (a fourth id registered with a classification) still turns the classification leg and the inventory facts red.

**2. WP9 per-segment lines: built, observed green and red.**
- WP9 now also asserts the changed employee's own lines by segment. 1–15 September and 16–30 September each hold 11 `NORMAL_HOURS` lines on `SLS_0110`, 7.40 h and 7.40 amount each. Each part totals 81.40 h and 81.40 amount at rate 1.0. Every exported line is 7.40 h. The totals comparison with the twin stays.
- **Local cluster:** green at the tip. The amount matched my hand derivation, so I did not adopt a value from the code.
- **Red under a one-day shift of the segment boundary.** The mutation, made in a detached worktree, reads the profile change dates one day late in `PeriodCalculationService`. Observed assertion texts:
  - `Expected: 158,40  Actual: 158,80`.
  - `Expected: 4,40  Actual: 4,00`.
  - The lines assertion:
    - `Expected: [(01-09, 15-09, "NORMAL_HOURS", "SLS_0110", 11, 81,40, 81,40), (16-09, 30-09, …, 11, 81,40, 81,40)]`
    - `Actual: [(01-09, 16-09, …, 12, 88,8000, 88,80000), (17-09, 30-09, …, 10, 74,0000, 74,00000)]`
  - The norm assertions go red under this shift too, so the lines assertion is not uniquely discriminating here. It is the one that sees an hour on the wrong part when the norm total happens to agree.

**3. Remarks: fixed.**
- `MonthlyTimelineCoreTests.cs`, around the leg-2 docstring: L-6 is made at `Timeline.Create`, where the end date handed to the timeline becomes the cutoff when the cutoff is later. It says widening only the day loop stays green while the guard holds. It says leg 1 has no observed red of its own, because the only mutation tried for it (removing the guard) is green.
- `WeeklyPayrollTests.cs:46`: "never locally green" is replaced by "CI-verified (WP9 was also run locally on a throwaway PostgreSQL 16 cluster; CI is the run of record)".

**4. All 12 `WeeklyPayrollTests` facts, run locally.**
The first run was 11 passed and 1 failed. The failing fact, `Flex_TwoMonths_NoCentralCap_…`, failed only because the shim removes `_container` (a `NullReferenceException` at `:762`). I extended the local shim, never committed, to hand that fact a connection string; it then passed. So all 12 are green locally.
1. `TwoMonths_ClosingWeek_PaysNoOvertime_SeptemberFlexPlus480_OctoberZero`: passed.
2. `TwoMonths_TailCrossing_PaysNoOvertime_SeptemberPlus180_OctoberPlus120`: passed.
3. `AugustToOctober_NoDuplicateNoGap_EachSurplusHourLandsInOneMonthsFlex`: passed.
4. `Leaver_LastDayWed30Sep_PaysNoOvertime_SeptemberClosesAtZero_Forfeits480`: passed.
5. `OkBoundary_April2026_NoOvertime_Plus2400_OK26Key_ContextCarries30And31March` (WP5): passed.
6. `OpeningWeekFractionChange_Tue1Sep_OneSegmentMonth_NoOvertime_FlexPlus800`: passed.
7. `OpeningWeekFractionChange_Tue1Sep_AC_NoMerarbejde_FlexPlus800`: passed.
8. `WindowContract_September_NormTotal16280_NoNormalHoursFor31Aug`: passed.
9. `WindowContract_PositionChangeWed16Sep_EachPartUnderItsOwnPositionsConfig_NoExportLineChange` (WP9): passed.
10. `WindowContract_AcResearch_AnnualTotalKept`: passed.
11. `Flex_TwoMonths_NoCentralCap_SeptemberCloses105_NoPayout_OctoberFed105`: passed, after the shim extension.
12. `DatedKey_StaleBodyPosition_MapsWithDatedRecordPosition`: passed.

**Counts.**
- Build: 0 errors, 144 warnings.
- Unit: 2569 of 2569. No facts were added or removed this cycle, so it equals cycle 1's 2569.
- DemoSeed: 203 of 203.
- Regression `Category!=Docker`: 220 of 220.
- Cluster: PostgreSQL 16 on port 55660, `init.sql` applied (exit 0), fresh mode. Only `WeeklyPayrollTests` ran there. No class that hard-codes 5432 was included.
- Cleanup: the first `pg_ctl stop` failed, so I stopped it with `-m immediate`. The cluster is stopped and its data directory deleted, and nothing listens on 55660. The probe worktree is removed and pruned.
