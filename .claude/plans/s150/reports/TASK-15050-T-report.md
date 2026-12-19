*Saved verbatim by the Orchestrator on 2026-12-08, from the `test-qa` agent's final message (run on Opus, R-5a-138).*

TASK-15050-T-REPORT

**In plain words.** TASK-15050 made the Backend count a day the way payroll does. My tests check that the screens and the payslip now agree:
- **A May with two public holidays and a part-time change on the 18th:** 107.30 h on both sides.
- **An empty closure day:** -7.40 on both sides.
- **Ten days off the flex scheme:** +8.40 on both sides.
- **An academic on a 30 h week:** 6.00 h planned per day.
- **An office-hours half-timer:** 3.75 h planned; the norm stays 3.70.

They also check that the save refuses what pay would clip: paid absence on a public holiday, paid absence on a fully credited customary day, and unpaid leave beyond the day's room.

Everything I could run is green: Unit, DemoSeed and Regression `Category!=Docker` locally, and the Docker facts on a throwaway local PostgreSQL 16 cluster. Every new fact was shown red, either on master or under a named mutation.

**One STOP (Block D).** An existing Docker fact that TASK-15050 did not list turns red: `TeamOverviewAggregateTests.TeamOverview_ProfileReadFails_FallsBackToFullTime_No500`. I left it unchanged; the details and a proposed re-pin are under "Re-pins".

**Commits** on `worktree-agent-aa59245cabc2be51b`, on top of `f19b55ee`, not merged or pushed:
- `3dbd315d`: Unit facts and the shared table's rows.
- `5158274d`: the Docker class.
- `c60a41d2`: re-pins and comment fixes.

## First action
- `git log --oneline -3`: `f19b55ee` (TASK-15050), `800dbf99`, `78e8aecd`.
- Block A: local master is `d434f5e2`. Its commits since the branch base `800dbf99` touch only `.claude/plans/s150/**` and `docs/sprints/SPRINT-150.md`. The branch carries `f19b55ee`, so it cannot fast-forward; I stayed on the dispatch's base.

## Each fact

### Unit: `ScreenParityTests` (6 new)
| Brief # | Fact | Kind | Expected, from the spec | Red |
|---|---|---|---|---|
| 1 | `MayHolidaysAndFractionChange_DailyNorm_ZeroOnTheHolidays_Sums10730_EqualsPayroll` | F | Backend's per-day norm is 0 on 14 and 25 May; 10 × 7.40 + 9 × 3.70 = 107.30, equal to the engine's month norm | master: `Expected: 0 Actual: 7,40`, `74,00 vs 81,40`, `33,30 vs 37,00` |
| 1 | `MayHolidaysAndFractionChange_MonthFigure10730_EqualsPayroll` | N (`DatedRecord.PartTimeFraction`) | the screens' month figure, each day at its own fraction (W2d-3) = 107.30, equal to the engine | L-1: 70.30; L-2: 118.40 |
| 2 | `EmptyClosureDay_ScreenDifferenceMinus740_EqualsPayroll` | N (`CustomOfTheDay`) | Friday 15 May: custom credit 0, closure flag set, day difference -7.40, equal to payroll's flex for the day | L-3 |
| 3 | `IntraMonthMembership_ScreenFlexTotalPlus840_EqualsPayrollDelta` | R | 14 on-scheme weekdays × 0.60 = +8.40, equal to the engine's delta | holds on master |
| 5 | `AcademicDay_ConfiguredWeekly30_PlannedSixOnBothSides` | F | 30 / 5 = 6.00 on the Backend (divisor) and the engine; a 6.00 h vacation = 1.0000 day | master: `Expected: 6,00 Actual: 7,40`, `1,0000 vs 0,8108` |
| 7 | `OfficeHoursMonday_HalfTime_PlannedAndDivisor375_NormStays370` | F | 450 min × 0.5 / 60 = 3.75 on both sides, 1.0000 day; the norm stays 3.70 | master: `Expected: 3,75 Actual: 3,70` |

The "screen side" in C# is the Backend's served inputs for each day (its norm, planned hours and custom), combined by r3.1 P-3's rule: a day's difference is worked + credits − norm, and the flex total adds only days on the scheme.

### Docker: `SkemaDayAsPayCountsItTests` (14 new, CI-pending)
The fixture is the real Backend with its clock fixed at Thursday 31 December 2026, an HK full-timer, and one organisation per person. Customs, HR facts and office hours go through their real writers. Where a fact seeds by SQL, its docstring says why.

On master `800dbf99` all 14 are red.

- **Fact 8: `PaidAbsenceOnHoliday_Refused`** (F; M-34's fact)
  - Expected: `SICK_DAY` 7.40 h on Thursday 14 May answers 422 `paid-absence-day-bound`, with plannedHours 0 and maxHours 0.
  - Master: `expected the day-bound 422, got 200`.
- **Fact 9: `PaidAbsenceOnFullyCreditedDay_Refused`** (F)
  - Expected: with a whole paid custom on Thursday 24 December, a 7.40 h sick day answers 422, customaryDayCredit 7.40, maxHours 0.
  - Master: 200.
- **Fact 10: `UnpaidLeaveBeyondTheRoom_Refused`** (F)
  - Expected: with 4.00 h worked, `LEAVE_WITHOUT_PAY` 3.70 is refused (maxHours 3.40) and 3.40 is accepted.
  - Master: 200.
- **Fact 11: `PartDayCustom_SharesTheRoom_Sick370Accepted_Sick400Refused`** (F)
  - Expected: with an `HOURS` custom of 3.70 on Monday 1 June, a 4.00 h sick day is refused (customaryDayCredit 3.70, maxHours 3.70) and 3.70 is accepted.
  - Master: 200.
- **Fact 7: `OfficeHoursMonday_PlannedAndBoundRead375_NormStays370`** (F, plus N for `days`)
  - Expected: Monday 18 May serves planned hours 3.75, `consumptionBasis` 3.75 and `dailyNorm` 3.70.
  - With 1.00 h worked, a 2.76 h sick day is refused (maxHours 2.75) and 2.75 is accepted.
- **Fact 12, the holidays and the shape:** `MonthRead_WeekdayHolidays_PlannedNormAndBasisZero_BasisEqualsPlannedEveryDay_NoEmploymentDate` (N, with F parts)
  - Planned hours, `dailyNorm` and `consumptionBasis` are 0 on 14 and 25 May.
  - `consumptionBasis` equals `days[].plannedHours` on every day.
  - Each `days` row has exactly six members, and no employment date appears in them.
- **Fact 12, the closure flag:** `MonthRead_ClosureDay_IsFlagged_NothingCredited_TheNormCounts` (N): `closureDay` true on 15 May only.
- **Fact 12, the custom unclipped:** `MonthRead_WholePaidCustomWithThreeHoursTyped_ServesItsHoursUnclipped740` (N): the custom's hours are served as 7.40, not 4.40.
- **Fact 12, membership (and fact 3's served half):** `MonthRead_MembershipOffTenthToNineteenth_FlagsTheDays_FlexTotalPlus840` (N): off the scheme on exactly 10-19 June, and the served flagged total is +8.40.
- **Fact 12, credited hours:** `MonthRead_SavedVacationOnADayNowPlanned700_ServedCredited700` (N): `creditedHours` 7.00 on a 7.40 h vacation after the fraction becomes 0.946.
- **Fact 12, the clock-time custom:** `MonthRead_FromTimeCustomWithNoWindow_ServedMarkedHoursNull_AndTheSaveCountsItZero` (N)
  - The read answers 200 with the day marked and its hours null.
  - A 7.40 h sick day that day is accepted (W2d-4).
- **R-D64, the refusal body:** `WholePaidCustomWithThreeHoursWorked_AnyAbsenceRefused_TheBodyNamesTheCustomCredit440` (F): customaryDayCredit 4.40, maxHours 0.
- **R-D64, the child's-sick chain:** `ChildSickSpell_AcrossAWholePaidCustom_Accepted_TheCustomDayIsUsedUp` (F)
  - Expected: day 1 on Tuesday 9 June and day 3 on Thursday 11 June are accepted across a whole custom on the 10th.
  - Master: 422 `child-sick-chain`.
- **R-D64, ruling T8's nuance:** `MonthRead_RecordGapOnAWeekdayHoliday_Served200_TheHolidayZero` (F)
  - Expected: a record gap on 14 May still gives 200.
  - Master: 500 `EmployeeProfileNotFoundException`.

**Fact 6 (R-5a-33).** These stay unedited and green on the cluster:
- `QuotaGateJudgedChangeTests.DayBound_WorkThreePointSevenZeroSix_VacationThreePointSixNineFour_Refused_WritesNothing`
- `QuotaGateJudgedChangeTests.DayBound_WorkThreePointSevenZeroFour_VacationThreePointSeven_Accepted_RecordsHalfADay`
- `QuotaGateJudgedChangeTests.DayBound_VacationFittingTheRoundedRoom_NearTheCap_Accepted_OnBothHosts`
- `PaidAbsenceDayBoundRoomTests.WhenPaidHoursFitTheBoundsRoom_TheAllocationGivesStoredHours`

## The table rows added (15 → 21; none on a rounding midpoint)
| Id | Expected |
|---|---|
| `whole-day-custom-3h-typed` | credited 4.4, difference 0 |
| `custom-3.7-with-5h-typed` | credited 2.4, difference 0 |
| `whole-day-custom-work-cleared` | credited 7.4, difference 0 |
| `closure-day-empty` | credited 0, difference −7.4 |
| `off-scheme-day-8h-on-7.4` | difference +0.6, `onFlexScheme` false |
| `vacation-under-whole-day-custom` | vacation allocated 0, use 0, credited 7.4 |

The `customHours` gloss now reads as C3-R3 asks: "the customary day's own hours, before the day's room clips it".

**How the two C# lanes read them.**
- **Engine lane** (`DayAllocationCaseTableTests`):
  - A row's custom goes to the allocation, the core and the absence route as a frozen `HOURS` paid custom; `closure` goes as a `CLOSURE_DAY`; the lane ignores `onFlexScheme`.
  - A new non-vacuity fact checks the six rows and their W2d inputs.
  - Kind R on this lane. I re-made W2c's mutations to confirm the rows can fail: 15030-T/L-7 turns the four custom rows red, and 15030-T/L-4 the closure row.
- **Backend lane** (`QuotaUseCaseTableTests`): it passes `customHours` to `DeriveDay`. Kind N, proved by L-4.

**Ids TASK-15052 must add:** `whole-day-custom-3h-typed`, `custom-3.7-with-5h-typed`, `whole-day-custom-work-cleared`, `closure-day-empty`, `off-scheme-day-8h-on-7.4`, `vacation-under-whole-day-custom`. Until then `dayAllocationParity.test.ts:87-92` and `:122-124` are red by design.

## The mutations
Each ran alone in a detached probe worktree at my tip (`c60a41d2`, same `src` as `f19b55ee`), then was reverted. The probe is now removed.

**M-34** (CI-M2), in `FindPaidAbsenceDayBoundBreachAsync`, inserted after `var plannedHours = RoundBasis(basis.Planned)!.Value;`:
```csharp
// M-34: the day bound reads the § 7 nr. 2 day on a weekday søgnehelligdag.
if (plannedHours == 0m && date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)
    && await profileResolver.GetByEmployeeIdAtAsync(employeeId, date, ct) is { } m34Profile)
    plannedHours = StatsTid.SharedKernel.Calendar.DayNorm.ForWeekday(37.0m, m34Profile.PartTimeFraction);
```
- **Expected red, in any suite:** `PaidAbsenceOnHoliday_Refused`. It is also M-34's unique red.
- **Run on the cluster:** 85 facts across 10 bound-related classes gave exactly one red: `expected the day-bound 422, got 200`.

**Task-local mutations.** Each produced exactly its one red:

| Id | What it breaks | Red fact | Failure |
|---|---|---|---|
| 15050-T/L-1 | month figure at the month-end fraction | `MayHolidaysAndFractionChange_MonthFigure10730_EqualsPayroll` | `Expected 107,30 Actual 70,30` |
| 15050-T/L-2 | month figure gives holidays a norm | same fact | `Actual 118,40` |
| 15050-T/L-3 | closure day credited like a paid day | `EmptyClosureDay_ScreenDifferenceMinus740_EqualsPayroll` | `Expected True Actual False` |
| 15050-T/L-4 | the derivation passes no custom | `QuotaUseCaseTableTests` row `vacation-under-whole-day-custom` | `Expected [0] Actual [1]` |
| 15050-T/L-5 | served planned hours = the norm share | `OfficeHoursMonday_PlannedAndBoundRead375_NormStays370` | `3,75 vs 3,70` |
| 15050-T/L-6 | closure flag never served | `MonthRead_ClosureDay_IsFlagged_NothingCredited_TheNormCounts` | `Expected True Actual False` |
| 15050-T/L-7 | custom's hours served clipped | `MonthRead_WholePaidCustomWithThreeHoursTyped_ServesItsHoursUnclipped740` | `7,40 vs 4,40` |
| 15050-T/L-8 | every day served on the scheme | `MonthRead_MembershipOffTenthToNineteenth_FlagsTheDays_FlexTotalPlus840` | `Expected 8,40 Actual 13,2000` |
| 15050-T/L-9 | stored hours served as credited | `MonthRead_SavedVacationOnADayNowPlanned700_ServedCredited700` | `7,00 vs 7,4000` |
| 15050-T/L-10 | unknown custom's hours served as 0 | `MonthRead_FromTimeCustomWithNoWindow_ServedMarkedHoursNull_AndTheSaveCountsItZero` | `Expected Null Actual Number` |

## Re-pins
Each is labelled `// S150 R-D64:`, derived from the spec, red at `f19b55ee` in its old form and green at my tip.

| Fact | Old value | New value | Cause |
|---|---|---|---|
| `ScreenMonthNormTests`, renamed `FractionChange16March2026_Shows81Point40` → `FractionChange16March2026_Shows118Point40` | 81.40 | 10 × 7.40 + 12 × 3.70 = 118.40 | W2d-3 |
| `LeaverAccrualEndCapTests.Summary_NormHours_UseTheOkVersionOfTheMonthRead_NotTheLiveUsersColumn` | 162.80 (April) | 140.60, 19 working days | three weekday holidays |
| `YearOverviewTests.OkVersionStraddle_2026Cutover_…` | — | January 126.00, May 133.00; the per-day cross-check now divides by working days | holidays on each side |
| `YearOverviewTests`, renamed `AnnualActivity_AcademicProfile_NormHoursNullAllMonths` → `AnnualActivity_AcademicProfile_NormHoursEveryMonth_AsPayCountsThem` | null every month | the twelve 2025 figures (162.80 … 155.40) | W2d-2 |
| `S120SkemaSpecRuntimeTests.Month_Get200_FullCompositeTree_ApprovalNullBranch` | 18 keys | 19 keys, plus the `days` rows' shape | new `days` member |
| `DatedRecordTimelineParityTests.EveryDay_OnEqualsTheResolver_OverlapAndThreeGapKinds` | fraction not compared | fraction compared | `DatedRecord.PartTimeFraction` |
| `SkemaMonthlyAccrualGuardTests.ImmediateCareDay_BeyondQuota_Rejected422` (green for the wrong reason) | one 22.2 h row on Easter Monday | three 7.4 h care days on Tuesday 7 to Thursday 9 April; asserts `Entitlement quota exceeded`, `CARE_DAY`, requested 3, remaining 2 | R-D64 |
| Smoke picker | `AddWeekdays` | `AddWorkingDays` (`DanishCalendar`) | holidays plan 0 |

The smoke picker was checked with a throwaway probe test over every year of its window (2100–8999): the vacation, care and entry days are always distinct working days in January.

**STOP, not re-pinned: `TeamOverview_ProfileReadFails_FallsBackToFullTime_No500`.**
- At my tip it fails with `Expected 162,80 Actual 132,00`; on master it is green.
- **Why:** under W2d-3 each day's fraction now comes from the dated record. The throwing fraction reader's fallback to 1.0 therefore reaches only days that no record covers.
- **Proposed re-pin, from the spec, for you to rule:** 132.00 for the 0.811 row and 162.80 for the full-timer. The fact's 200 and no-row-dropped halves stay as they are.

**Stale comments rewritten (comment lines only):** `TeamOverviewAggregateTests:536-538`, `Adr032ConsumptionPinTests:196-198` and `:439-440`, `SkemaFullDayOnlyGuardTests:29` and `:187`, `PartTimeNormExpectedTests:21`, `ScreenMonthNormTests:100`.

## Local PostgreSQL evidence
The cluster ran on port 55650 and is now stopped and deleted.
- **My 14 facts at the tip:** 14/14 green.
- **The six listed reds at `f19b55ee`:** all red as listed.
- **Wide run at the tip (12 classes, 140 facts):** 138 green; the two reds were the STOP fact and one leaver theory case that answered 404 once and passed when re-run alone.
- **Master runs:** every F fact red. The accrual-guard re-pin is green there (it is an R pin), and so is the STOP fact.
- **Targeted sweep of 16 more classes at the tip:** 66/66 green.
- **The 5432 classes:** none of them was in any filter.
- **W2d-18:** 0 quota absence rows on a søgnehelligdag. The committed `99-demo-seed.sql` holds no absence rows at all (it has 3,370 users); absences come from the DemoSeed loader after boot, which I did not run.

## Measured
- Unit: 8 s. DemoSeed: 4 s. Regression non-Docker: 12 s.
- Wide cluster run: 38 min. M-34 run: 19 min. Sweep: 22 min.
- Each Docker mutation: about 5 min, build included.

## Brief contradictions
1. **TASK-15050's census claim** that all other tests stay green: the STOP fact is red at `f19b55ee`. The cause is `ApprovalEndpoints.cs:1355-1376`, which TASK-15050 itself listed under "Found, not fixed".
2. **Fact 4** says `DayAllocationCaseTableTests` already passes `customHours`. That holds only for the `Allocate` call. At `f19b55ee` the class asserted `CustomCredited == 0` (`:117`), and the core and absence route got no custom (`:138`, `:159`). I wired both in.
3. **Fact 5** names `AbsenceRule.DayInputsFor` as the engine side. It is `internal` with no test access (`AbsenceRule.cs:187`), so I read the engine's planned day through `AbsenceRule.Evaluate`, which calls it.
4. **Fact 1's red condition** quotes the month figure's master value (77.70). The per-day half reads 118.40 on master, because the per-day path already used each day's fraction there. No spec value changes.

## Declared deviations
- **Fact 1 is two facts:** an F fact on the per-day norm and an N fact on the month figure.
- **Fact 3 is R in Unit;** its served half is the N Docker fact on membership.
- **Fact 7 also gets a Docker fact** for the served figure and the bound.
- **Two renames:** listed above.
- **Accrual-guard re-pin:** three rows instead of one.
- **S120:** also pins the shape of the `days` rows.
- **Smoke:** the helper is renamed and its second caller follows.
- **Docker clock:** the host's clock is fixed at 31 December 2026.
- **SQL seeds:** each is reasoned in its fact's docstring.

## Not built / not checked
- **Every Docker fact is CI-pending:** the 14 new ones, the 7 re-pins and the classes where I changed only comments. The Smoke change runs only in CI.
- **Not run by me:** vitest, the e2e test, the OpenAPI drift tools and the REGEN.
- **The S120 spec-matcher half:** it passed against a committed spec that has no `days` yet, so until the REGEN only its key-set assertion binds.
- **`DeriveUseAsync` resolving the custom inside a re-deriving writer:** not pinned end to end, because no writer at this tip can bring that state about. That fact belongs to TASK-15051-T.
- **The full Docker suite** was not run locally.

## Found, not fixed
- The STOP fact above.
- **A possible flake:** the leaver theory's February case answered 404 once under parallel load on the local cluster; cause not traced.
- **The plan's M-12** ("the screens use each day's own fraction", carried by CI-M0) is now production behaviour, so it can no longer be proved red. It should come off the M-list.

## Shortcuts taken
None.

## Gate results
1. `dotnet build StatsTid.sln -m:2`: 0 errors, 145 warnings (baseline 145).
2. Tests:
   - Unit 2293/2293 = 2259 + 34 (`ScreenParityTests` +6, `DayAllocationCaseTableTests` +19, `QuotaUseCaseTableTests` +9; none removed).
   - DemoSeed 203/203.
   - Regression `Category!=Docker` 220/220.
   - The lock census test is green at 21 exclusive / 3 shared.
3. The browser's parity test is red by design; its ids are listed above.
4. GOLDEN-CHECK prints nothing.
5. `git diff --stat f19b55ee HEAD -- src docker tools frontend docs` prints nothing; all 16 changed files are under `tests/`.

Files are in `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-aa59245cabc2be51b\tests\`:
- `StatsTid.Tests.Unit\Rules\ScreenParityTests.cs`
- `StatsTid.Tests.Unit\TestData\day-allocation-cases.json`
- `StatsTid.Tests.Regression\Skema\SkemaDayAsPayCountsItTests.cs`

Working files are in `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\`:
- `TASK-15050-T-report.md`
- `TASK-15050-T-progress-log.md`
- `TASK-15050-T-mutations.md`
