*Saved verbatim by the Orchestrator on 2026-12-02, from the `test-qa` agent's final message.*

TASK-15021-T-REPORT

The Unit and Regression projects compile again, and all gates are green on commit `00d2c0d2`. I wrote the report file to the scratchpad path only as far as this message; this message is the full report.

## First action
- HEAD was `e08b357d` and the tree was clean.
- The 14 `CS0103` errors on `DanishPublicHolidays` are resolved.

## Facts added (all local Unit, kind N unless stated)
All values are derived by hand in docstrings. Branch `worktree-agent-aaf94b7389f98691d` (the Orchestrator's `s150-15021`) now has tip `00d2c0d2`.

**`Calendar/MonthNormTests.cs`** (9 facts; AC-2.1):
- `June2026` = 162.80 (22 × 7.40). M-21's red.
- `June2025` = 148.00 (21 weekdays − 9 June = 20 × 7.40).
- `March2026` = 162.80.
- `April2026` = 140.60 (19 × 7.40; 2, 3 and 6 April out).
- `December2027` = 170.20 (23 × 7.40; 25 and 26 December fall on the weekend). M-22's red.
- `June2026_PartTimeHalf` = 81.40 (22 × 3.70).
- `June2026_MidMonthFractionChange` = 146.00 (10 × 7.40 + 12 × 6.00; fraction 0.811 gives 6.00 a day).
- `ForDay_HolidayAndWeekendAreZero_OrdinaryWeekdayIsTheDayNorm`.
- `ForDays_EndBeforeStart_IsZero`.

**`Calendar/DanishCalendarTests.cs`** (25 test cases: 11 plain, 4 + 7 + 5 theory rows, 14 methods):
- The ten holiday dates as literals for 2024, 2025, 2026 and 2027, each by hand from Easter and the offsets. The same facts prove there are exactly ten in each year.
- Not holidays: 5 June (2024, 2025, 2026), 24 and 31 December, 1 May.
- Friday 5 June 2026 is a working day; Skærtorsdag 2026 is a holiday and not a working day.
- The supplement windows: 12:00 on 5 June, 14:00 on 24 December, none on other dates.
- Easter for 2023 to 2027.

**`Calendar/PlannedHoursTests.cs`** (13 test cases, all R-D36 and R-D38 values):
- Scaling: 3.75, 7.50, 4.00, 8.00, 2.50, 5.00; 08:00–15:24 gives 7.40 at 1.0 and 6.00 at 0.811.
- Rounding: 3.83 (rounded once) and 4.06 (half to even).
- No window: Friday 7.40, 3.70 and 6.00; `OfficeHours` null gives 7.40.
- The switch: basis null and `PARAGRAPH_7_NR_2` both give 7.40, not 8.00.
- Order: Skærtorsdag with a window gives 0; Saturday gives 0.
- Friday 5 June 2026 gives 7.40.
- Unknown basis on Monday 8 June refuses (`paidAbsenceCreditBasis`, value named); on Saturday 6 June it gives 0.
- An inverted window and a 08:00:30 window each refuse (`officeHours`, weekday named).

**`SupplementRuleTests.cs`** (2 new, kind F; existing holiday facts unedited):
- `HK_Friday5June2026_Grundlovsdag_EarnsNoHolidaySupplement`
- `HK_StoreBededag2023_UnderOK24Config_EarnsHolidaySupplement`. I added this one; it is not in the brief. It is a case the change reaches.

## Moved cases
Each label reads `// S150 ADR-043 D9:`.

| Old case | Now |
|---|---|
| Easter 2024, 2025, 2026 | Kept, as one theory (also 2023, 2027) |
| `Juledag_IsHoliday` | Kept |
| `Weekend_IsCorrectlyIdentified` | Re-pointed at `IsWorkingDay`, because the calendar has no `IsWeekend` |
| `CountWorkingDays_FullWeek_Returns5` | Re-pointed: counts `IsWorkingDay` over a week, because the calendar has no count member |
| `GetHolidays_OK24_Has11Holidays` | Changed to 10 (`Holidays2024_AreTen_NotEleven`) |
| `GetHolidays_OK21_Has12Holidays_IncludesStoreBededag` | Changed to 2023 holds 11, 5 May among them |
| `StoreBededag_RemovedUnderOK24` | Changed to 26 April 2024 is not a holiday |
| `StoreBededag_PresentBeforeOK24` | Retired |

`DanishPublicHolidaysTests.cs` is deleted; it had 10 facts.

## The F fact on master (`0bfad439`, only the new `SupplementRuleTests.cs` copied in)
```
Failed HK_Friday5June2026_Grundlovsdag_EarnsNoHolidaySupplement
 Assert.Empty() Failure: Collection was not empty
 Collection: [CalculationLineItem { Date = 05-06-2026, Hours = 7,4, Rate = 2,0, TimeType = "HOLIDAY_SUPPLEMENT" }]
Failed HK_StoreBededag2023_UnderOK24Config_EarnsHolidaySupplement
 Assert.Single() Failure: The collection was empty
```

## Mutations
Detached worktree at `00d2c0d2`, reverted with `git checkout -- .`, worktree removed and pruned. Each ran the four affected test classes (59 cases). None is a Docker mutation.

| Id | Change | Red | One failure |
|---|---|---|---|
| M-21 | `HolidaysIn` adds 5 June "Grundlovsdag" | 17 of 59: `June2026`, `June2025`, `June2026_PartTimeHalf`, `June2026_MidMonthFractionChange`, `ForDay_HolidayAndWeekend…`, the four `HolidaysIn_AreExactlyTheTen…` rows, the three 5 June "not holiday" rows, `Friday5June2026_IsAWorkingDay`, `Holidays2024_AreTen`, `Holidays2023_AreEleven`, and more | `June2026`: Expected 162,80, Actual 155,4 |
| M-22 | `ForDays` also subtracts a weekend holiday's day norm | `December2027`, `April2026` (Easter Sunday), `June2025` (Pinsedag, 8 June) | `December2027`: Expected 170,20, Actual 155,4 |
| 15021-T/L-1 | window not scaled by the fraction | 4 facts: `OfficeHours_WindowScalesByFraction`, `…RoundsOnce…`, `…RoundsHalfToEven`, `…Window0800to1524…` | `WindowScalesByFraction`: Expected 3,75, Actual 7,5 |
| L-2 | a missing window gives 0 | `OfficeHours_NullWindows_Is7_40…`, `OfficeHours_WeekdayWithNoWindow…` | Expected 7,40, Actual 0 |
| L-3 | the window is read whenever set | both `Basis_IsTheSwitch…` rows (null and `PARAGRAPH_7_NR_2`) | Expected 7,40, Actual 8,0 |
| L-4 | a holiday gives § 7 nr. 2 | `HolidayAndWeekend_AreZero_BeforeWindowAndBasis` | Expected 0, Actual 8,0 |

L-1 to L-4 are the three mutations named in R-D36 plus the planner's own "a holiday gives § 7 nr. 2". The first L-2 attempt passed because my `sed` did not match; I fixed the pattern and re-ran it, and the table shows the real run.

## Re-pinned values
- `Adr032RevaluationTests.cs:282` is a compile fix only: `DanishCalendar.IsWorkingDay(day)`, labelled `// S150 ADR-043 D9`. No value moved.
- `DayNormTests.cs:117`: the citation now points at `DanishCalendar.HolidaysIn`. The fact is unedited and green.

## Census
`git grep -n "DanishPublicHolidays" -- src tests tools docker frontend/src` prints nothing. Before I reworded three docstrings it had 4 hits, all prose.

## Gate results (all in the foreground, `-m:2`, through the lock wrapper)
- **Build:** 0 errors, 146 warnings against 146.
- **Unit:** 2106 passed, 0 failed. That is 2067 − 10 + 49 added. The 49 are 25 + 9 + 13 + 2 test cases, counting each theory row.
- **DemoSeed:** 180 passed.
- **Regression `Category!=Docker`:** 186 passed. I did not separately read out the pay-inputs lock census (21 exclusive, 3 shared), but the suite that holds it is green.
- **GOLDEN-CHECK and `git diff --stat e08b357d HEAD -- src tools docker frontend`:** both print nothing.
- DemoSeed and Regression ran before I amended the commit twice for comment-only rewording. After the amends I re-ran only build and Unit.
- **Commit:** `00d2c0d2` ends with the Sonnet 5.5 Co-Authored-By line. I did not merge or push, and did not edit `docs/`.

## Brief contradictions
- The brief says the build gate has "TASK-15021's two compile errors". There were 14 `CS0103` hits, as R-D38 says.
- DanishCalendarTests: 25 test cases, not a round number the brief gave. No spec value was contradicted.

## Declared deviations
None of the contract test names was renamed.

## Not built / not checked
- The Docker facts: there are none in this task.
- Adr032's loop (`:282`) runs only under Docker; it is CI-pending.
- Nothing tests `ForDay`'s per-day mid-month change beyond the two-run sum.

## Found, not fixed
- The mutation worktree at the master base could not be removed with `git worktree remove` (filename too long); I removed the directory by hand and pruned it.
- The Orchestrator's earlier notes are unchanged: the generator's `DanishHolidays.cs` still lists Grundlovsdag (TASK-15022's), and the send check reads the old table (TASK-15023's).

## Shortcuts taken
None.

## Files
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-aaf94b7389f98691d\tests\StatsTid.Tests.Unit\Calendar\MonthNormTests.cs`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-aaf94b7389f98691d\tests\StatsTid.Tests.Unit\Calendar\DanishCalendarTests.cs`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-aaf94b7389f98691d\tests\StatsTid.Tests.Unit\Calendar\PlannedHoursTests.cs`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-aaf94b7389f98691d\tests\StatsTid.Tests.Unit\SupplementRuleTests.cs`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-aaf94b7389f98691d\tests\StatsTid.Tests.Unit\Calendar\DayNormTests.cs`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-aaf94b7389f98691d\tests\StatsTid.Tests.Regression\EmployeeProfile\Adr032RevaluationTests.cs`
