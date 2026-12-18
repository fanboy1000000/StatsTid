TASK-15076-REPORT

**Summary.** The old week-by-week settlement calendar (`WeeklyContext`, from owner ruling Q3 = F1, superseded by ADR-043) is deleted, with its 20 test cases. Nothing called it any more, and the grep gate confirmed that before I deleted it. R-D99 added two clean-ups:
- **`DayNorm.ForDay` is gone.** It gave a weekday public holiday (søgnehelligdag) a full day's norm, so a future caller could have brought back the bug TASK-15073 removed. `MonthNorm.ForDay`, which is holiday-aware, is now the only per-date norm.
- **The engine's redundant guard is gone.** `PieceIndexOn` no longer checks "day after the period end" itself, because both callers check it first.

No payslip figure, golden file or suite result changes, apart from the 22 retired test cases. Branch tip is `3421c6e4`, two commits on `14ef8cc8`, not merged.

**First action.** My worktree was at `5b557e1e` (the S149 close), behind local master. I fast-forwarded it to `14ef8cc8` with `git merge --ff-only`.

**The grep gate before** (`git grep -n "WeeklyContext\b" -- src tests` at `14ef8cc8`): 16 lines in exactly the two allowed files, so no STOP.
```
src/SharedKernel/StatsTid.SharedKernel/Calendar/WeeklyContext.cs:24:public static class WeeklyContext
tests/StatsTid.Tests.Unit/Calendar/WeeklyContextTests.cs:7,71,73,86,87,91,92,101,104,105,108,109,118,127,133,140
```
- RETIRE-CHECK's case-insensitive search (`git grep -n -i "weeklycontext" -- src frontend/src docker tools tests`) found 22 lines in the same two files: the 16 above plus `WeeklyContextTests.cs:37, :68, :79, :96, :113` (the class and method names).
- No project file lists the type (`git grep -n "WeeklyContext" -- '*.csproj' '*.sln' '*.props' '*.targets'` printed nothing).

**What changed**
1. `git rm` of `src/SharedKernel/StatsTid.SharedKernel/Calendar/WeeklyContext.cs` (112 lines) and `tests/StatsTid.Tests.Unit/Calendar/WeeklyContextTests.cs` (145 lines). The false remark at `WeeklyContext.cs:4-20` went with the file.
2. `DayNorm.cs`: `ForDay` is deleted. The remark on `ForWeekday` now points to `MonthNorm.ForDay`, "which gives 0 on a weekend and on a weekday søgnehelligdag (ADR-043 D1)". `ForWeekday` and `IsWeekday` stay.
3. `MonthlyTimelineCore.cs`: `if (day > _periodEnd) return -1;` is deleted, and a 5-line summary on `PieceIndexOn` says the period-end bound is the callers' job.
4. `DayNormTests.cs`: the retirements and edits listed below, plus the class docstring made true.
5. `MonthlyTimelineCoreTests.cs`: comment lines only, at `:38` and `:522-526`.

**The commands after**, all printing nothing (exit 1):
- `git grep -n "WeeklyContext\b" -- src tests`
- `git grep -n -i "weeklycontext" -- src frontend/src docker tools tests`

**R-D99's censuses, before and after**
- **`git grep -n -E "DayNorm\.ForDay|cref=\"ForDay\"" -- src tests`**
  - Before, 14 lines:
    - `DayNorm.cs:42`;
    - `MonthNorm.cs:22`, `:43` (these are `MonthNorm`'s own `ForDay`);
    - `DayNormTests.cs:51, 52, 56, 57, 102, 103, 108, 109, 119, 120`;
    - `ScreenParityTests.cs:203`.
  - After, 3 lines: `MonthNorm.cs:22` and `:43` (expected, `MonthNorm`'s own), and `ScreenParityTests.cs:203`. That last one says "On master `800dbf99` the per-day norm gave…", which is past tense and true as history, so I left it (R-D99 item 3).
- **`git grep -n "PieceIndexOn" -- src`**
  - Before: `MonthlyTimelineCore.cs:515`, `:529`, and the definition at `:536`.
  - After: `:515`, `:529`, and the definition at `:541` (the new summary sits at `:536-540`).

**`PieceIndexOn`'s callers and the bound that stops each at `PeriodEnd`.** The method is private to the nested `Timeline` class and has only these two callers. Neither can pass a day after `PeriodEnd`, so I deleted the guard.
- **`MonthlyTimelineCore.cs:515`, `IsInPeriodAndEvaluated`:** `day >= _periodStart && day <= _periodEnd && PieceIndexOn(day) >= 0`. The `&&` stops before `PieceIndexOn` is called for any day after `PeriodEnd`. This method is reached from `:319` (entries, in the norm row) and `:356` (absences, in flex).
- **`MonthlyTimelineCore.cs:529`, `InPeriodDays`:** the call sits inside `for (var day = _periodStart; day <= _periodEnd; …)` at `:527`. This method is reached from `Evaluate` at `:270`.
- The cutoff check at `:543` stays; `SchemeExitTests.cs:167` pins it.

**`DayNormTests`, each fact and why**

| Fact | What happened | Reason |
|---|---|---|
| `DayNorm_Weekend_Zero` | retired whole | `DayNorm.ForDay` is deleted (R-D99), and it was the fact's only subject. The per-date norm is now `MonthNorm.ForDay`. I confirmed that `MonthNormTests.ForDay_HolidayAndWeekendAreZero_OrdinaryWeekdayIsTheDayNorm` (`MonthNormTests.cs:82-87`) asserts Skærtorsdag 2 April 2026 = 0, Saturday 6 June = 0 and an ordinary weekday 5 June = 7.40, as the reason says. Sunday = 0 is pinned by month totals such as June 2026 = 22 × 7.40 = 162.80. No re-pin was needed. |
| `DayNorm_PublicHolidayWeekday_StillCarriesTheNorm` | retired whole | Same reason. The rule it pinned ("a holiday keeps the norm") is the one ADR-043 D1 replaced. |
| `DayNorm_Fraction0811_Norm600_Threshold100_649` | edited: `:50-59` deleted | Its subject, `ForWeekday`'s 6.00 and 6.49 at `:45-46`, is unchanged. The deleted lines were the `ForDay` checks and the two week sums built on `ForDay` (see Brief contradictions 1). |
| `Monday` field (`:38-39`) | deleted | Nothing used it after the edits above; W3-2's limits allow a helper to go when nothing else uses it. |
| `DayNorm_FullTimeAndHalfTime_ExactFigures`, `DayNorm_HalfToEven_AtMidpoint` | unchanged | — |

No expected value changed. The class docstring now says the file pins the weekday amount only. It points to `MonthNormTests` for the per-date norm, and says MU-15 has no subject left in this file.

**Measured.** Unit is 2548 at `14ef8cc8` (I ran it on a detached checkout) and 2526 at the tip, a difference of 22:
- `WeeklyContextTests`, 20 cases: `WeeklyContext_MidWeekAgreementChange_Matrix` (17 rows), `WeeklyContext_WeekStartAndEnd_AreMondayAndSunday`, `WeeklyContext_SettlementDay_IsTheSunday_OrTheCutoffWhenItFallsInsideTheWeek`, `WeeklyContext_SettledWeeks_AreTheWeeksWhoseSettlementDayLiesInThePeriod`;
- `DayNorm_Weekend_Zero` and `DayNorm_PublicHolidayWeekday_StillCarriesTheNorm`.

No re-pin was added.

**Brief contradictions**
1. **R-D99 item 1 says "delete the lines that call `ForDay` (`:50-57`)".** But `:58-59` assert the two variables declared at `:56-57`, so I deleted `:50-59`.
   - The assertions lost are the week sums 30.00 and 32.45.
   - The underlying rule (round each day, then add the days up) is still pinned for the norm by `MonthNormTests.June2026_MidMonthFractionChange`: 12 × 6.00 = 72.00 at 0.811, where computing once would give 72.0168.
   - The 32.45 figure was a week of the 100 % overtime threshold, which TASK-15072 retires.
2. **R-D99 item 2 says "Make `MonthlyTimelineCoreTests.cs:524-531` true".** The remarks about the guard and MU-41 are actually at `:38` (the class's mutation list) and `:522-526`. Lines `:527-529` are TASK-15073-T's re-pin note, and `:530-531` are `</summary>` and `[Fact]`. I edited `:38` and `:522-526`, comment lines only.
3. **R-D99 item 2 says "the property is pinned by `Core_PiecesBeyondPeriodEnd_DoNotGovern` through its leg 2".** That holds for days: L-6 turns leg 2 red, and my probe 15076/L-1 (the `InPeriodDays` loop run 4 days past `PeriodEnd`) turns leg 1 red with `Expected: 162,80 Actual: 183,88493…`, observed. It does not hold for entries and absences dated after `PeriodEnd`. The fact's entries end on 30 September. With `day <= _periodEnd` removed from `:515` (probe P1), Unit stays 2526/2526 and Regression non-Docker 220/220. See Found, not fixed 1.
4. **The old `DayNormTests` docstring was false.** It said the 0.811 fact "fails under any of those two edits to the rounding call". In fact MU-14 leaves it green (observed: 4 midpoint rows red, the 0.811 fact green). Removing the rounding does turn it red (observed: `Expected: 6,00 Actual: 6,0014`). The docstring now says both.
5. **Gate 5 of the original brief ("lists the two deleted files and nothing else") is superseded by R-D99.** `git diff --stat 14ef8cc8 HEAD` lists the six authorized files and nothing else.

**Declared deviations**
- **`PieceIndexOn` summary.** I added a 5-line doc comment on the method (`MonthlyTimelineCore.cs:536-540`), inside R-D99's grant for "the guard". It records that the period-end bound now lives in the callers, which a reader would otherwise have to rediscover.
- **Lines edited in `MonthlyTimelineCoreTests.cs`:** `:38` and `:522-526` rather than `:524-531` (contradiction 2). Comment lines only.
- **Second commit.** `3421c6e4` is a comment-only commit. Probe 15076/L-1 made the sentence I had first written ("leg 1 has no observed red") false, so I corrected it.
- **How the probes ran.** They ran in my own worktree after the first commit, and each was undone with `git checkout -- <file>` and confirmed clean with `git status`, never by copying a backup back. They were evidence for docstring red conditions, not RED proofs for new (N) facts, so I used no detached worktree.

**Not built / not checked**
- **No fact for entries or absences after `PeriodEnd`.** `MonthlyTimelineCoreTests.cs` is comment-only for me. This is a cross-domain need: proposed fact below.
- **Docker suites were not run** (no Docker on this machine). My diff touches no SQL, lock, endpoint or event.
- **`DayNorm.cs:8-10`** ("Saturdays and Sundays carry 0") and **`:26-27`** are left as they were. I judged them still true as a statement of the rule, which `IsWeekday` and `MonthNorm.ForDay` apply.

**Found, not fixed**
1. **`MonthlyTimelineCore.cs:515`: the one remaining period-end bound for entries and absences is not pinned by any test.**
   - Today's behaviour is correct, because the bound is still there. But no test would fail if someone removed it: probe P1 is green in Unit and Regression non-Docker.
   - Proposed fact (test-qa, or a grant on `MonthlyTimelineCoreTests.cs`): September 2026; one piece from 31 August to 4 October; no cutoff; an entry on Thursday 1 October and a paid absence on Friday 2 October. The norm lines, actual hours, flex days and clipped list must equal the same run without those two rows. It should be red under P1.
   - Severity: Low–Medium.
2. **`DayNormTests.cs:23` and `:48`, and the fact name `DayNorm_Fraction0811_Norm600_Threshold100_649`, describe overtime thresholds that TASK-15072 retires.**
   - The thresholds still exist at master (`AgreementConfigEntity.cs:19-20` and others).
   - RETIRE-CHECK's `overtime_?threshold` matches none of these spellings, and `DayNormTests` is not on TASK-15072's file list. This is a carry for TASK-15072/-T or the Orchestrator.
   - Test names are contract, so a rename needs a ruling.
3. **`MonthlyTimelineCore.cs:527`: `InPeriodDays`' `day = day.AddDays(1)` would throw if `PeriodEnd` is `DateOnly.MaxValue` (31 December 9999).**
   - This is the defect class `MonthNorm.ForDays` already fixed (15021-T/L-6).
   - `RuleRegistry.EvaluateTimeline` (`:490-560`) shows no upper bound on `PeriodEnd`. Not verified by a run. Low.
4. **`DayNormTests.cs:11`** says "Overtime, norm and flex all need to know…". Since ADR-043 stage 1, overtime decides no hours. A comment only; Low.

**Shortcuts taken.** None.

**Gate results**

| Check | Result |
|---|---|
| Grep gate | before: the two files only; after: nothing |
| `dotnet build StatsTid.sln -m:2 --no-incremental` | 0 errors, 145 warnings (baseline 145); CA2100 114 (the cap) |
| Unit | 2526/2526 green (base 2548) |
| DemoSeed | 203/203 green |
| Regression `Category!=Docker` | 220/220 green |
| Static pay-inputs lock census (`PayInputsLockCallSiteCensusTests`' counting rule) | 23 exclusive / 3 shared, unchanged |
| GOLDEN-CHECK | prints nothing |
| `git diff --stat 14ef8cc8 HEAD` | 6 files, +25 / −327 |

The known flake did not appear.

Commits on branch `worktree-agent-a6aab46f7a23aa23f`: `2c537fba`, `3421c6e4`. Not merged.

Files:
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a6aab46f7a23aa23f\src\SharedKernel\StatsTid.SharedKernel\Calendar\DayNorm.cs`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a6aab46f7a23aa23f\src\RuleEngine\StatsTid.RuleEngine.Api\Rules\MonthlyTimelineCore.cs`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a6aab46f7a23aa23f\tests\StatsTid.Tests.Unit\Calendar\DayNormTests.cs`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a6aab46f7a23aa23f\tests\StatsTid.Tests.Unit\Rules\MonthlyTimelineCoreTests.cs`
- Run logs: `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\t15076-build3.log`, `t15076-unit2.log`, `t15076-unit-base.log`, `t15076-p1.log`, `t15076-p2.log`, `t15076-p3.log`, `t15076-p3b.log` (all in that scratchpad folder)
