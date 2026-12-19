TASK-15073-T-REPORT

The month norm is pinned and the multi-week id is gone from every test. Unit, DemoSeed and Regression `Category!=Docker` are green. My two Docker edits (WP9 and May 2026) were never run, so they are CI-pending.

**First action.** The worktree was `e104631f` on branch `worktree-agent-adf6034685b1a4c8b`. `git merge-base HEAD master` is `7040595c`. `git diff --stat 7040595c master -- src tests frontend docker tools` is empty. I did not merge or rebase. I committed `c1d9b426` and `c1cfc2dc` (red-conditions docstrings re-stated from the mutation runs), both signed `Co-Authored-By: Claude Sonnet 5.5`.

**Anchors that moved.** `NormPeriodWeeksConstantTests` is in `tests/StatsTid.Tests.Unit/Validation/`, not `Rules/`. I confirmed TASK-15073's 26 renamed lines changed in the identifier only (word-diff: 26 × `WeeklyTimelineCore` → `MonthlyTimelineCore`).

## Facts
All eight are in `NormCheckRuleTests` (`/tests/StatsTid.Tests.Unit/NormCheckRuleTests.cs`) and follow the brief's contract names. Expected values come from the spec, by hand.

| Fact | Expected value | Kind |
|---|---|---|
| `MonthNorm_Hk_April2026_FullTime_Is14060_HolidaysOut` (1a) | 19 × 7.40 = 140.60, actual 140.60, deviation 0.00, fulfilled; through the registry and on the core | F (base reads 162.80) |
| `MonthNorm_Hk_April2026_PartTimeHalf_Is7030` (1b) | 19 × 3.70 = 70.30 | F (base 81.40) |
| `MonthNorm_WeeklyAlias_April2026_Is14060` (1c) | 140.60, rule id `NORM_CHECK_WEEKLY` | F (base 162.80) |
| `MonthNorm_Hk_October2026_NoHoliday_Is16280` (1d) | 22 × 7.40 = 162.80 | R (green on base) |
| `MonthNorm_AnnualActivity_April2026_KeepsTheAnnualNorm_15813698` (1e) | 1924 × 30 ÷ 365 = 158.136986; the legacy id and HK forced to annual give the same | R (green on base) |
| `MonthNorm_EachDayUnderItsOwnPiecesModel_WeeklyThenAnnualFrom15April` (1f) | 7 × 7.40 + 1924 × 16 ÷ 365 = 51.80 + 84.339726 = 136.139726 | F (base 154.082192) |
| `MonthNorm_EqualsTheFlexDaysNorm_MidWeekFractionChange` (1g, W3-9) | 7 × 7.40 + 12 × 3.70 = 96.20; equals `FlexDays[].Norm` summed and `Flex.NormHours` | F (base 118.40) |
| `MonthNorm_PieceBeforeThePeriod_ChangesNoResult` (1h, W3-8) | A piece starting 23 March with 9.00 h entries gives the same norm 140.60, actual 141.20, deviation 0.60, flex delta 0.60 and `FlexDays` as the month without it | R for the equalities, F for the literals |

The F evidence for 1a–1c and 1f–1h is a run on `7040595c` with my files copied in and the core name sed-renamed. The brief called 1g F, and it reads 118.40 on that run. 1d, 1e and the Legacy and Sprint11 re-pins' R labels also held on the base.

## Mutations
They ran in a detached worktree at `c1d9b426`, since removed and pruned. None involved a compile error. The 15073-T mutation ids are task-local, as R-5a-29 rules.

| Id | Change | Red |
|---|---|---|
| M-35 | `monthNorm += DayNorm.ForDay(...)` in `MonthlyTimelineCore.EvaluateNorm` | 11 Unit facts: `MonthNorm_*` 1a, 1b, 1c, 1f, 1g, 1h, plus `FullWeek_37Hours_NormFulfilled`, `PartialWeek_BelowNorm_NotFulfilled`, `PartTime_50Percent_ReducedNorm`, `Evaluate_ResultIncludesAllNormMetadata`, and the Sprint11 fact. Example: 1a `Expected: 140,60  Actual: 162,80`. |
| 15073-T/L-1 | A day reads the first piece's `NormModel`, not its own | 1f only (`Expected: 136,139726  Actual: 140,60`) |
| 15073-T/L-2 | The forced weekly alias keeps the `DayNorm.ForDay` sum | 1c, plus the three holiday-week facts. 1c: `Expected: 140,60  Actual: 162,80`. |
| 15073-T/L-3 | `RuleRegistry` passes no forced mode to the two decomposed ids | 1e, `Legacy_NormCheckAnnual_OnWeeklyConfig_ForcesAnnualMode_TagsOwnId`, `Legacy_NormCheckWeekly_OnAnnualConfig_ForcesMonthNorm_TagsOwnId` |

L-1 and L-2 differ from the brief's examples. I mutated something I could build in a few lines, because a governing-Sunday lookup no longer exists to mutate.

## Re-pins and retirements
All are labelled `// S150 TASK-15073-T:` with the reason in the docstring.

- **The four holiday-week facts.** Monday 1 April 2024 is 2. påskedag, so each week's norm is 29.60 (14.80 at fraction 0.5):
  - `FullWeek_37Hours_NormFulfilled`: norm 29.60, deviation +7.40.
  - `PartialWeek_BelowNorm_NotFulfilled`: deviation −7.40.
  - `PartTime_50Percent_ReducedNorm`: norm 14.80.
  - `Sprint11Tests`: 29.60. Renamed `NormCheckRule_WeeklyHours_UnchangedBehavior_Regression` → `NormCheckRule_WeeklyHours_ReportsTheMonthNorm_HolidayOut_Regression`, since the old name was false.
- **`Evaluate_ResultIncludesAllNormMetadata`:** norm 29.60 and deviation +10.40. Its norm-period assertions are removed.
- **Five multi-week facts retired** in `NormCheckRuleTests` (the 4-week 148.00 and 118.40 facts, the invalid-value fallback, the pass-through, the 4-week deviation). Their subject, the reported norm period, is gone. What they also showed survives in the part-time and below-norm facts.
- **BC-8's four files.**
  - `LegacyDispatchOnCoreTests`:
    - The weekly fact is re-pinned to `Legacy_NormCheckWeekly_OnAnnualConfig_ForcesMonthNorm_TagsOwnId`, old name `Legacy_NormCheckWeekly_OnFourWeekConfig_ForcesWeeklyMode_TagsOwnId`. It runs on AC_RESEARCH, forces 37.00 for WEEKLY and gives the annual 36.898630 for `NORM_CHECK_37H`.
    - The annual fact (`Legacy_NormCheckAnnual_OnWeeklyConfig_ForcesAnnualMode_TagsOwnId`) now reads 392.20 for the legacy id (53 weekdays × 7.40) where it read a norm period.
    - Both are kind R.
  - `NormPeriodWeeksConstantTests`:
    - The two theories (11 cases) and their helper are retired.
    - No re-pinned fact stays in the class, as W3-9 requires.
    - The configuration-side `ValidNormPeriodWeeks_IsExactlyTheDomainSet` stays, untouched, and belongs to TASK-15072-T.
  - `PlannerCellTests` and `PlannerPerfBudgetTests`: the sample Mergeable rule is now `NORM_CHECK_ANNUAL`.
- **Registry inventory:** 16, in `RuleRegistryClassificationTests` and `RuleRegistryStageBClassificationTests`.
- **`Core_WeekWithNormPeriodWeeksChange_SundayModeGoverns`:** retired, with its reason in a comment. Its surviving totals are pinned by 1d and 1f.
- **`Core_PiecesBeyondPeriodEnd_DoNotGovern`:** only the norm-period lines are dropped. I also removed the `NormPeriodWeeks` setting from its second piece, because it would stop compiling when TASK-15072 retires the member. The fact is green; I did not run its MU-41 mutation.
- **File rename:** `WeeklyTimelineCoreTests.cs` → `MonthlyTimelineCoreTests.cs`, class `WeeklyTimelineCoreTests` → `MonthlyTimelineCoreTests`. The six prose lines TASK-15073 left are fixed, and its class remark is rewritten. The file is also touched at `RegressionTests` `:31-39` and `:67-69`.
- **Docker, never run (CI-pending).**
  - **`PublishedOnlyInForcePayrollTests.May2026PaysPublishedVersion_NotTheDraft`:** 155.40 → 140.60. May 2026 holds Thursday 14 May and Monday 25 May as holidays, so 19 × 7.40. Its M-9 text is corrected to 7.40 + 18 × 6.40 = 122.60.
  - **The other six facts reading `NormTotal`:** green by hand-check. All are June 2026 (22 weekdays, no holiday) or March 2026, on one norm model:
    - `DatabaseOnlyAgreementPayrollTests`
    - `DatedConfigPayrollTests` ×2
    - `DatedLocalProfilePayrollTests`
    - `SameDayTieBreakPayrollTests`
    - `TransferPayrollNormTests`
  - **WP9, re-pinned** as `WindowContract_PositionChangeWed16Sep_EachPartUnderItsOwnPositionsConfig_NoExportLineChange` (kind R, not run). The fixture creates its own AC/OK26 SPECIALIST override with weekly norm 35.0 from Monday 31 August, by SQL. The position changes on Wednesday 16 September. The changed employee's norm is 11 × 7.40 + 11 × 7.00 = 158.40, the twin's is 162.80, and the difference is 4.40. The export lines stay identical.
    - **WP9 deviation, W3-9's first branch not taken:** the surviving fact that should turn red under "one config from the first piece" is WP5. I could not prove that with a mutation without Docker. So I took the fallback and kept WP9's own subject pinned.
    - **WP9 stale citation:** the `:611` citation is gone.

**Assertions removed (fact 3).** The `NormPeriodWeeks` reads on the result:
- three legs of the Sunday-mode fact (4, 1, 4);
- `Core_PiecesBeyondPeriodEnd_DoNotGovern`: the reference read (1) and the loop read (1);
- `Core_AnnualActivity_DaysOver365PerPiece`: two null checks;
- `Legacy_NormCheckWeekly…`: three, plus the retired id's whole block;
- `Legacy_NormCheckAnnual…`: two;
- the retired five (7 assertions);
- `Evaluate_ResultIncludesAllNormMetadata`: two;
- WP9: two.

## Measured
- Build `-m:2`: 0 errors, 145 warnings (baseline 145).
- Unit: 2567 of 2567. That is TASK-15073's 2576, minus 5 retired norm-period facts, minus 11 retired theory cases, minus 1 retired Sunday-mode fact, plus 8 new `MonthNorm_*`.
- DemoSeed: 203 of 203.
- Regression `Category!=Docker`: 220 of 220.
- Gate 3 (goldens): empty.
- Gate 4 (`git diff --stat e104631f HEAD -- src docker tools frontend docs`): empty.
- Gate 5 (`git grep -i -E "NORM_CHECK_MULTIWEEK|EffectiveNormPeriodWeeks" -- src tests`): empty.
- The static pay-inputs lock census (23 exclusive, 3 shared) is unchanged and untouched; it is a Docker class, so I did not run it locally.

## Brief contradictions
- The census-4 command lists no `NormTotal` helper readers; TASK-15073 found them first, and I classified them (above).
- The census command `git grep -n "WeeklyTimelineCore" -- tests` no longer matches anything: the six lines were mine, now fixed.
- The brief's "each pin names a type" labels: the facts that call only the registry (1a–1e) are F or R on the unrenamed base. Those that name `MonthlyTimelineCore` (1f–1h) are F on the base with the identifier renamed back, and also proved by mutation.

## Declared deviations
- WP9 took the fallback branch, as described under Docker.
- `RegressionTests.cs` has a "no expected value below changes" remark. I added "the week of 8 April 2024 holds no public holiday" to keep it true.

## Not built / not checked
- `ScreenParityTests` r3.1 S1-2 widening (a holiday month and a mid-month fraction change) is not built. The brief did not ask for it, and it names TASK-15076 and TASK-15070.
- WP5's red under the first-piece mutation is argued, not run.
- Every Docker fact is CI-pending. No local PostgreSQL run was made.
- `tools/check_docs.py` was not run (no Python).
- I did not edit the "weekly core" prose elsewhere in `RegressionTests` beyond the helper remark, or other history docstrings, to keep the diff small.

## Found, not fixed
- `DayNorm.ForDay` is the weekday sum I used as M-35's mutation; TASK-15073 already reports it has no production caller (carried to TASK-15076).
- The leftover `NormPeriodWeeks = normPeriodWeeks` initialiser at `NormCheckRuleTests.cs:64` (`CreateConfigWithNormWeeks`) is TASK-15072-T's to remove; the `norm_period_weeks` SQL in `Qual284PayrollFixture.cs:67,78` is also config-side.

## Shortcuts taken
None.

Files are under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-adf6034685b1a4c8b\tests\`. The main ones are `StatsTid.Tests.Unit\NormCheckRuleTests.cs`, `StatsTid.Tests.Unit\Rules\MonthlyTimelineCoreTests.cs` and `StatsTid.Tests.Regression\Payroll\WeeklyPayrollTests.cs`.
