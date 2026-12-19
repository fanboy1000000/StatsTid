*Saved verbatim by the Orchestrator on 2026-12-03, from the `test-qa` agent's final message (Step 5a cycle 3).*

TASK-15030-T-C3-REPORT

One commit on top of `11014bb6`: `01c6c086`, same branch and worktree, tests only. Not merged, not pushed. The message starts `S150 TASK-15030-T (5a c3)` and ends `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. The edits are comments plus one row-count assertion. No fact was added or removed, and the gate is unchanged. A short copy of this report is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15030-T-c3-report.md`.

## 1. The red-condition paragraphs now say which S145 mutations still reach each fact

The old claims are kept and marked `(S145; no longer reached since S150 TASK-15030)`. Each paragraph says the MD-n are S145's and not in S150's CI-M runs.

The reason a mutation stops reaching a fact is the same everywhere: the engine reads no context day and settles no week. Each month's flex is built from that month's own days only.

| Fact | Still reaches it | No longer reaches it, and why |
|---|---|---|
| **WP1** | none | **MD-20:** 28–30 September are September days, and a context day in no October figure. October's lines (none) and flex (0.00) are the same with or without them. **MD-43:** a stayer's cutoff is 30 September, the period end, so it bounds nothing. |
| **WP2** | none (the paragraph says what it does catch: a month dropping or double-counting its own days, through +1.80 and +1.20) | **MD-20** and **MD-43**, for the same two reasons. |
| **WP3** | none (it still catches a month reading another month's day, through the three figures and the 34.80 sum) | **MD-20:** 27–31 July is July's and 28–30 September is September's. **MD-43:** no month settles a week. |
| **WP4** | none of MD-52 | **MD-52:** the leaver's window ends on the period's last day, so the cutoff equals the period end. A stayer gets the same +4.80. **MD-43:** unchanged, it never reached this fact. |
| **WP5** | **MD-20**, now through `Assert.Contains(Mar30, entryDates)` and `Assert.Contains(Mar31, entryDates)`, because the request's entries lack 30 and 31 March. The MD-39 shape (one config for the whole timeline) still trips the config assertions. | S145's "the week holds 24.00 h and the overtime assertion trips": no week, no overtime line, and the context days count in no April figure. |
| **WP6** | **MD-41** (first piece's fraction for every piece), through the flex assertion. The 31 August context piece is at 1.0, so every September day would be normed at 7.40: norm 162.80, flex −22.80 instead of +8.00. | **MD-20:** 31 August is evaluated in no September figure, so neither flex nor the (absent) lines change. |
| **WP7** | the same as WP6: **MD-41** through the +8.00 flex assertion | **MD-20**, as WP6. |
| **October host fact** (`PayrollHostRealEngineTests`) | **MD-42** (`PeriodStart = Pieces[0].From`), through the 22-line and dated-in-October assertions. **MD-21** still reaches it (500 at the host). | **MD-20:** the engine settles no week, and October's lines and flex do not depend on 28–30 September. Also corrected item (0), the master claim: it now says the 22-line assertions trip, because the "no overtime" assertions hold either way. |

## 2. The leaver's cutoff

**The answer: one fact observes payroll's derived cutoff, but none observes it changing a figure.**
- **Which fact observes it:** `EmploymentEdgesTimelineTests.EmploymentEdges_LeaverTue29Sep_SeptemberSettlesWeek_OctoberEvaluatesNothing` (EE2, Docker, stub engine).
  - It asserts that the September request carries `SettlementCutoff` 2026-09-29, and so does every October request.
  - It also asserts the covered days are exactly 31 August to 29 September.
  - MD-52 trips it, and S150 TASK-15030 did not touch it. WP4's paragraph now names it.
- **Why I built no new fact:**
  - The core only evaluates a day a piece covers. `PieceIndexOn` returns −1 for a day outside every piece, and for a day after the cutoff or after the period end, at `WeeklyTimelineCore.cs:567-570`.
  - Payroll's pieces already end on the last employed day. EE1 and EE2 assert the covered days for a starter and for a leaver on 29 September.
  - So for payroll's own requests the cutoff is a second bound on the same days. A mid-month leaver therefore gets the same flex with or without it: the norm is already limited to the employed days by the pieces.
  - A hand-derived Docker fact would be green under MD-52. It could never fail on the cutoff, which the brief forbids.
- **What it means for the cutoff:** end to end, the cutoff is pinned at the request (EE2), not at a result. The core-level cutoff fact in `WeeklyTimelineCoreTests`, with the cutoff set to 30 September, is the only place it acts on its own.
  - *Orchestrator's correction (R-5a-129, Codex c3 WARNING):* the sentence above is wrong. No core fact observes the cutoff acting on its own: `WeeklyTimelineCoreTests.cs:576` supplies null or 4 October, and the leaver fact at `:317` ends the cutoff and the piece on the same day. Removing the core's cutoff check would turn no fact red. Carried to TASK-15031 as R-D50.
- **Carry to TASK-15031's exit work:** the cutoff is redundant with the pieces under the monthly core. Whether to keep deriving it, or to let the pieces alone bound the evaluated days, is a TASK-15031 question, and it is where the exit day would have to be read.

**Found, not fixed (EE2's own docstring):** `EmploymentEdgesTimelineTests.cs:27-29` still says the cutoff is "what lets the engine settle the leaver's last week" and that "the engine settles the week there". That is the weekly premise and is now false. I did not edit it: EE2's assertions still hold, and the ruling lists only the seven WP/host paragraphs. It is a one-sentence follow-up for whoever next edits that file.

## 3. WP5 premise

`WeeklyPayrollTests.ExecuteAsync` now returns the affected row count (`Task<int>`). The `UPDATE wage_type_mappings SET wage_type = 'SLS_0110_OK24' …` is wrapped in `Assert.Equal(1, await ExecuteAsync(…))`. If a seed change removes or re-keys the OK24 NORMAL_HOURS row, WP5 now fails instead of going vacuous. The other `ExecuteAsync` callers ignore the return value and compile unchanged.

## 4. Gate (tip `01c6c086`, under the lock wrapper, foreground, `-m:2`)
- **Build:** `--no-incremental`, 0 errors, 146 warnings.
- **Unit:** 2163/2163.
- **DemoSeed:** 202/202.
- **Regression `Category!=Docker`:** 205/205, lock census 21 / 3 green.
- **GOLDEN-CHECK:** prints nothing.
- **`git diff --stat eb7cfb7a HEAD -- src tools docker frontend`:** prints nothing.
- **Working tree:** clean.

## Not built / not checked
- No Docker fact was run, so the WP5 row-count assertion is CI-pending like the rest of the Docker facts.
- No new mutation run: the change adds no behaviour. The L-8 red from cycle 2 stands.

## Shortcuts taken
- None.

Files, all under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a0bace71e2038bdc9\tests\StatsTid.Tests.Regression\Payroll\`: `WeeklyPayrollTests.cs`, `PayrollHostRealEngineTests.cs`.
