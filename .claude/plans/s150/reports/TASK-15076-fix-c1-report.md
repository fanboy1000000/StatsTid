TASK-15076-FIX-C1-REPORT

**What this fixes.** Removing the duplicate "after the period end" check left one check standing between a time entry dated after the month and that month's worked hours, and no test covered it. A new test now fails if that check goes. Three comments are also made true. No result changes. The commit is `53f37841`, on top of `3421c6e4`, on branch `worktree-agent-a6aab46f7a23aa23f`; not merged.

**1. The entry-boundary fact:** `MonthlyTimelineCoreTests.Core_EntryAfterPeriodEnd_InACoveringPiece_IsNotCounted`, at `tests/StatsTid.Tests.Unit/Rules/MonthlyTimelineCoreTests.cs:564-602` (docstring `:564-579`, body `:580-602`).
- **Kind:** R, a regression pin; today's code already leaves the entry out.
- **The run:** September 2026, full-time HK, one piece from Monday 31 August to Sunday 4 October, no cutoff.
  - Hours: 7.40 every weekday from 31 August to 30 September, via `WeekdayHours(Aug31, Sep30, 7.40m)` as the September facts seed them (`:180`).
  - Plus one 7.40 h entry on Thursday 1 October; the fact first checks that 1 October is a Thursday.
- **Asserts:**
  - The run without the October entry has `ActualHoursTotal` 162.80 and 22 `NORMAL_HOURS` lines.
  - The run with it also has 162.80 (`:599`), and the same `NORMAL_HOURS` lines (date, hours, rate).
  - No line is dated in October (`:601`).
  - Hand derivation: September has 22 working days and no holiday, so 22 × 7.40 = 162.80. 31 August is before the period and 1 October after it.
- **No absence leg.** The docstring says why: flex reads absences only for the days `InPeriodDays` walks, so the mutation cannot change any figure through a late absence.
- **P1 is named** in the docstring as "15076/L-2, probe P1 of TASK-15076's report", and in the class's mutation list at `:38-39`.

**The P1 red** (`day <= _periodEnd &&` removed from `IsInPeriodAndEvaluated`, `MonthlyTimelineCore.cs:515`), observed twice: before the last docstring edits, and again on the committed tip `53f37841`.
```
Failed StatsTid.Tests.Unit.Rules.MonthlyTimelineCoreTests.Core_EntryAfterPeriodEnd_InACoveringPiece_IsNotCounted
Assert.Equal() Failure: Values differ
Expected: 162,80
Actual:   170,20
  at ...MonthlyTimelineCoreTests.cs:line 599
Failed!  - Failed: 1, Passed: 2526, Total: 2527
```
It is the only Unit fact P1 turns red. Each time I reverted with `git checkout -- src/RuleEngine/StatsTid.RuleEngine.Api/Rules/MonthlyTimelineCore.cs`, and `git status --short` printed nothing. I then rebuilt at the tip: Unit 2527 green.

**2. Remarks made true**
- **`MonthlyTimelineCoreTests.cs:515-517`.** It now says the endpoint *can* be sent such a piece: it takes each piece's config as given and checks only its agreement code and OK version (`RuleRegistry.EvaluateTimeline`, `IsOwnConfig`).
- **`DayNormTests.cs:11-12`.** It now says the month norm, flex and the hours a day of absence is credited need the per-day amount, and that no overtime code reads it. The code callers are `MonthNorm.cs:40`, `PlannedHours.cs:80` and `:85`, `AbsenceRule.cs:378`, `DailyNormCalculator.cs:311` and `BalanceEndpoints.cs:837`.
- **`DayNorm.cs:10-11`.** "Saturdays and Sundays carry 0 (applied by `<see cref="MonthNorm.ForDay"/>`)."
- **One addition the ruling did not list:** `MonthlyTimelineCoreTests.cs:38-39`, the class's mutation list, now names "15076/L-2 (an entry past `PeriodEnd` counted)" so the list stays complete. Comment line only.

**3. Scope corrected (Codex WARNING 2).** My first report said `:515` is now the only protection for entries and absences dated after `PeriodEnd`. That is right for entries only.
- **Entries:** read at `:319-322`, they meet `:515` alone. Without it, the norm row's worked hours and `NORMAL_HOURS` lines take the late entry.
- **Absences:** `:515` only decides which absences enter `absencesByDay` (`:355-358`). That dictionary is read only for the days of `InPeriodDays` (`:363`, `:370`), whose loop stops at `PeriodEnd` (`:527`). So a late absence is bounded a second time and changes no figure.

**Gate**

| Check | Result |
|---|---|
| `dotnet build StatsTid.sln -m:2 --no-incremental`, after the last edit | 0 errors, 145 warnings; CA2100 at 114. The one warning naming my files is the existing xUnit2030 at `MonthlyTimelineCoreTests.cs:544`, moved by inserted lines. |
| Unit | 2527/2527 green: 2526 plus `Core_EntryAfterPeriodEnd_InACoveringPiece_IsNotCounted` |
| DemoSeed | 203/203 |
| Regression `Category!=Docker` | 220/220 |
| GOLDEN-CHECK `git diff --stat 14ef8cc8 HEAD -- <the five paths>` | prints nothing |
| `git diff --stat 14ef8cc8 HEAD` | the six R-D99 files and nothing else |
| `git diff --stat 3421c6e4 HEAD` (this cycle) | `DayNorm.cs`, `DayNormTests.cs`, `MonthlyTimelineCoreTests.cs` |

The known flake did not appear.

**Not done, as the ruling says:**
- the threshold wording and the fact name in `DayNormTests` (`:24-26`, `:49`, `DayNorm_Fraction0811_Norm600_Threshold100_649`), which go to TASK-15072-T;
- the year-9999 overflow at `MonthlyTimelineCore.cs:527`, which becomes a ROADMAP note at the merge;
- the ADR-002 and ADR-043 updates, which are the Orchestrator's at the merge.

Nothing else was left undone.

**Shortcuts taken:** none.

Files changed this cycle:
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a6aab46f7a23aa23f\tests\StatsTid.Tests.Unit\Rules\MonthlyTimelineCoreTests.cs`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a6aab46f7a23aa23f\tests\StatsTid.Tests.Unit\Calendar\DayNormTests.cs`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a6aab46f7a23aa23f\src\SharedKernel\StatsTid.SharedKernel\Calendar\DayNorm.cs`

Probe logs:
- `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\t15076-c1-p1.log`
- `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\t15076-c1-p1-tip.log`
