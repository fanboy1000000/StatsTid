*Saved verbatim by the Orchestrator on 2026-12-03, from the `test-qa` agent's final message (Step 5a cycle 2).*

TASK-15030-T-C2-REPORT

Two commits on top of `eccbcd5f`, same branch and worktree, tests only: `2c7db3d8` and the tip `11014bb6`. Not merged, not pushed. Both messages start `S150 TASK-15030-T (5a c2)` and end `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. A short copy of this report is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15030-T-c2-report.md`.

**The 14 Docker facts are re-pinned, Store Bededag 2023 is re-pinned, and the per-day configuration fact is added.** No Docker fact could be run here. All 14 are CI-pending and are listed below for CI-W2. The local gate is green, and mutation `15030-T/L-8` is red.

## The 14 Docker facts (all CI-pending)

Common to all: June, September or October months have no weekday holiday, opening is 0, and a month's flex is `Σ(hours − 7.40)` over its weekdays.
- I read the flex through `Recorder.Timeline.Single().FlexNewBalance()`. Where the old fact had no ledger seed, opening is 0 (as before).
- Where a fact's name described the weekly premise I renamed it (old → new below).
- **My derivations agree with both reviews on every figure.** One refinement, WP3: I read the Monday 31 August 0.60 h as August's.
- **QA1, QP1 and `TransferPayrollNormTests`:** the review figures only said "no lines", so I derived the surviving NORMAL_HOURS sums myself.

| Fact (old → new name) | Old assertion | New value | Derivation |
|---|---|---|---|
| **WP1** `WeeklyPayrollTests` `TwoMonths_ClosingWeek_SeptemberPaysNothing_OctoberPays300And180_Dated4Oct` → `…_ClosingWeek_PaysNoOvertime_SeptemberFlexPlus480_OctoberZero` | October OVERTIME_50 3.00 + OVERTIME_100 1.80 dated 4 Oct; export SLS_0210 3.00, SLS_0220 1.80 | no overtime line and no overtime export in either month; September flex **+4.80**, October **0.00**. The non-vacuity assertion (28 Sep entry at 9.00) is kept | September: 28–30 at 9.00 gives 3 × 1.60 = 4.80, and 31 Aug is a context day. October: 1–2 Oct at 7.40, everything else at norm. |
| **WP2** `…TailCrossing_OctoberPays300_Dated4Oct` → `…TailCrossing_PaysNoOvertime_SeptemberPlus180_OctoberPlus120` | October OVERTIME_50 3.00 dated 4 Oct | no overtime line; September **+1.80**, October **+1.20** | 28–30 Sep at 8.00 gives 3 × 0.60 = 1.80. 1–2 Oct at 8.00 gives 2 × 0.60 = 1.20. |
| **WP3** `…AugustToOctober_NoDuplicateNoGap_OvertimeEqualsWeeklyExcessOfSettledWeeks` → `…_EachSurplusHourLandsInOneMonthsFlex` | the three months' OVERTIME_50/100 lists and the sums 20.00 / 9.80 | all three overtime lists empty; August **+6.60**, September **+15.20**, October **+13.00**, sum **34.80**. The test derives each month from the seed itself (`SurplusOf`) and asserts the sum | August: 10–14 Aug 5 × 0.80 = 4.00, 24–28 Aug 5 × 0.40 = 2.00, Mon 31 Aug 0.60. September: 1–4 Sep 2.40, 14–18 Sep 8.00, 28–30 Sep 4.80. October: 12–16 Oct 5.00, 26–30 Oct 8.00. The 27–31 July week (+3.00) is July's. |
| **WP4** `Leaver_LastDayWed30Sep_SeptemberPaysClosingWeek_Dated30Sep` → `Leaver_LastDayWed30Sep_PaysNoOvertime_SeptemberFlexPlus480` | September OVERTIME_100 3.00 + OVERTIME_50 1.80 dated 30 Sep | September no line, flex **+4.80**; October still no line | 28–30 Sep at 9.00 gives 3 × 1.60. Every day to 30 Sep is employed. |
| **WP5** `OkBoundary_April2026_OvertimeDated5April_OK26Key_ContextCarries30And31March` → `OkBoundary_April2026_NoOvertime_Plus2400_OK26Key_ContextCarries30And31March` | OVERTIME_50 3.00 dated 5 Apr; export SLS_0210 3.00 | no overtime line or export; flex **+24.00**. The context-day and per-piece OK-version assertions are kept. The OK26-key half is re-homed (see below) | April has 22 weekdays. 2, 3 and 6 April are holidays, so norm is 19 × 7.40 = **140.60**. Worked is 1–3 Apr at 8.00 = 24.00 plus 19 × 7.40 = 140.60, so **164.60**. Delta +24.00. |
| **WP6** `…OpeningWeekFractionChange_Tue1Sep_OneSegmentMonth_Pays256And604_Dated6Sep` → `…_NoOvertime_FlexPlus800` | OVERTIME_100 6.04 + OVERTIME_50 2.56 | no line; flex **+8.00** | Norm 22 × 6.00 = 132.00 (7.40 × 0.811 = 6.0014). Worked 4 × 8 + 18 × 6 = 140.00. |
| **WP7** `…AC_Merarbejde860` → `…AC_NoMerarbejde_FlexPlus800` | MERARBEJDE 8.60 | no line; flex **+8.00** | The same month as WP6, for AC. |
| **WS1** `SplitMonthPayrollTests` `SplitWeek_FractionChangeWed16Sep_HK_Pays267And453_Dated20Sep` → `…_HK_PaysNoOvertime_FlexPlus720` | OVERTIME_50 2.67 + OVERTIME_100 4.53; export SLS_0210, SLS_0220 | no line, no export; the existing flex **+7.20** is kept | Norm 11 × 7.40 + 11 × 6.00 = 147.40. Worked 82.60 + 72.00 = 154.60. |
| **WS2** `…AC_Merarbejde720` → `…AC_NoMerarbejde_FlexPlus720` | MERARBEJDE 7.20 | no line; flex **+7.20** (new assertion) | The same month, for AC. |
| **QA1** `…AgreementChangeMon16Mar_HkOvertimeThenAcMerarbejde_MapsSls0210ThenSls0310` → `…_NoOvertime_FlexPlus600_EachPartMapsUnderItsOwnAgreementKey` | MERARBEJDE and OVERTIME_50 lines; export SLS_0310 and SLS_0210 | no such line or export; flex **+6.00**; NORMAL_HOURS export by wage type = `[(SLS_0110_QA1_AC, 91.80), (SLS_0110_QA1_HK, 77.00)]` | HK part (1–15 Mar): 5 × 8.00 + 5 × 7.40 = **77.00**. AC part (16–31 Mar): 5 × 8.00 + 7 × 7.40 = **91.80**. March has 22 weekdays and no holiday, so 22 × 7.40 + 10 × 0.60 − 162.80 = +6.00. |
| **QP1** `PositionChangeMon16Mar_MapsEachSegmentUnderItsOwnPositionWageTypes` (name kept) | MERARBEJDE 3.00 on 15 and 22 Mar; export `SLS_0310` and `SLS_0310_DEPTHEAD` by `PeriodStart` | no MERARBEJDE line or export; flex **+6.00**; NORMAL_HOURS = `[(SLS_0110_QP1_BASE, 77.00), (SLS_0110_QP1_DEPTHEAD, 91.80)]` | The same hours as QA1. The AC base NORMAL_HOURS row and a DEPARTMENT_HEAD row get distinct codes, as WP12 does. |
| **SplitMonthHostTests** `CalculateAndExport_September_…_PaysSplitWeek267And453_Dated20Sep_RealEngine` → `…_PaysNoOvertime_RealEngine` | overtime lines and export | `Assert.Empty` on both; the one export record, 22 NORMAL_HOURS dates, norm 147.40 and the manifest assertions are kept | Flex +7.20 is not readable through the host result, so it stays WS1's. |
| **PayrollHostRealEngineTests** `…October_…_ClosingWeekPaidDated4Oct_RealEngine` → `…October_HoursFromProjections_NoOvertime_WindowContractHolds_RealEngine` | OVERTIME_50 3.00 + OVERTIME_100 1.80; export SLS_0210 / SLS_0220 | `Assert.Empty` on both; 22 October NORMAL_HOURS lines and sum 162.80 kept | October's own days are all at norm, so its flex is 0.00. The closing days are September's. |
| **`TransferPayrollNormTests`** `PureTransferSplit_JuneLineTotalsEqualWithAndWithoutTheTransfer` (name kept) | `Assert.Contains("SLS_0210", totalsA.Keys)` | `DoesNotContain("SLS_0210")`; NORMAL_HOURS total **164.80** for both employees; equal totals per wage type (kept) | June 2026 has 22 weekdays and no holiday. 21 × 7.40 + 9.40 = 164.80. Flex is +2.00 for each (not read by the host). |

WP11 (`:586`) and RP-B1 (`:396`) are left alone. I re-read WP11's September at norm: no weekday holiday, so its +10 delta, 5.00 payout and balance 100 still hold. It turns red at TASK-15031.

**The OK26-key half of WP5, and the one assumption in QA1/QP1.**
- WP5: no April line can carry "an overtime line maps under the OK26 key". I pinned what can be pinned. The OK24 NORMAL_HOURS mapping is given a distinct code `SLS_0110_OK24`, and every April NORMAL_HOURS export line must carry `SLS_0110`. This is weaker than the old line: all April days are OK26 anyway.
- QA1/QP1: I asserted NORMAL_HOURS sums per wage type, not per `PeriodStart`. This does not depend on how the export stamps a segment's period. If a CI run shows NORMAL_HOURS sums that differ, the cause is the export grouping, not the monthly core.
- QA1/QP1 mappings: `init.sql` seeds HK and AC NORMAL_HOURS with the same code, so the facts upsert distinct ones through a new `UpsertMappingAsync`. Each fact has its own container, so the upsert does not leak.

## Other items

**Store Bededag 2023** (item 2) is re-pinned instead of retired, renamed `HK_StoreBededag2023_UnderOK24Config_NoSupplementLine_NormZero_Flex740`.
- No supplement line, norm 0, worked 7.40, delta **+7.40**.
- It runs the core directly with one piece on 5 May 2023 (Easter 9 April + 26).
- Local, and green. It adds 1 to Unit.

**The per-day configuration fact** (item 3), `MonthlyCoreTests.EachDayReadsItsOwnPiecesWeeklyHours_37Then35FromTheFifteenth` (kind R):
- HK OK26, June 2026, 37 h for 1–14 June and 35 h from 15 June, with a sick day stored at 7.4 on 10 June and 17 June.
- Norm 10 × 7.40 + 12 × 7.00 = **158.00**. Credits 7.40 and 7.00, total 14.40. Clipped list is the 17 June sick day (7.4 → 7.00). Delta −143.60.
- The retirement note at `WeeklyTimelineCoreTests.cs` (the OK-boundary tombstone) now says "a month lies inside one OK version" holds for OK versions only, and points to this fact.

**The stage-1 sentence** (item 4) is added to the worked example's docstring: +6.00 is the stage-1 figure; stage 2 moves the month's flex to 0.00 and puts the 6 h in the overtime account (ADR-043 `:69-75`).

## Mutation 15030-T/L-8
- **Change:** in `WeeklyTimelineCore.cs`, every day reads the first in-period piece's weekly hours: `MonthNorm.ForDay(day, inPeriodDays[0].Piece.Config.WeeklyNormHours, …)` (`:360`) and `AbsenceRule.DayInputsFor(day, inPeriodDays[0].Piece.Config, …)` (`:373`). Applied in a detached worktree at the tip `11014bb6`, which was then removed and pruned; the worktree was clean afterwards. The full Unit suite was run.
- **Red:** only `EachDayReadsItsOwnPiecesWeeklyHours_37Then35FromTheFifteenth`, with `Expected: 158,00 Actual: 162,80`, then `Expected: 7,00 Actual: 7,4` (the second sick day credited the first piece's 7.40, and the clipped list empty). Unit: 1 failed, 2162 passed.
- My first version of the fact put `Assert.Single(clipped)` before `Assert.Multiple`, which hid the norm figure from the red. I moved the clip check inside `Multiple` in the tip commit and re-ran L-8 on that tip.

## Gate (tip `11014bb6`, under the lock wrapper, foreground, `-m:2`)
- **Build:** `--no-incremental`, **0 errors, 146 warnings**. A first build gave 147. The extra warning was my `Assert.NotEmpty(Where(...))` in WP5 (xUnit2030); I changed it to `Assert.Contains`.
- **Unit:** **2163/2163**. That is 2161 + 1 (Store Bededag re-pin, replacing a comment) + 1 (the per-day configuration fact).
- **DemoSeed:** 202/202.
- **Regression `Category!=Docker`:** 205/205, unchanged.
- **Lock census:** 21 exclusive and 3 shared, green inside that Regression run.
- **GOLDEN-CHECK:** prints nothing.
- **`git diff --stat eb7cfb7a HEAD -- src tools docker frontend`:** prints nothing.

## For CI-W2's read-off: the 14 Docker facts by their new names
- `WeeklyPayrollTests`:
  - `TwoMonths_ClosingWeek_PaysNoOvertime_SeptemberFlexPlus480_OctoberZero`
  - `TwoMonths_TailCrossing_PaysNoOvertime_SeptemberPlus180_OctoberPlus120`
  - `AugustToOctober_NoDuplicateNoGap_EachSurplusHourLandsInOneMonthsFlex`
  - `Leaver_LastDayWed30Sep_PaysNoOvertime_SeptemberFlexPlus480`
  - `OkBoundary_April2026_NoOvertime_Plus2400_OK26Key_ContextCarries30And31March`
  - `OpeningWeekFractionChange_Tue1Sep_OneSegmentMonth_NoOvertime_FlexPlus800`
  - `OpeningWeekFractionChange_Tue1Sep_AC_NoMerarbejde_FlexPlus800`
- `SplitMonthPayrollTests`:
  - `SplitWeek_FractionChangeWed16Sep_HK_PaysNoOvertime_FlexPlus720`
  - `SplitWeek_FractionChangeWed16Sep_AC_NoMerarbejde_FlexPlus720`
  - `AgreementChangeMon16Mar_NoOvertime_FlexPlus600_EachPartMapsUnderItsOwnAgreementKey`
  - `PositionChangeMon16Mar_MapsEachSegmentUnderItsOwnPositionWageTypes`
- `SplitMonthHostTests.CalculateAndExport_September_FractionChangeWed16Sep_PaysNoOvertime_RealEngine`
- `PayrollHostRealEngineTests.CalculateAndExport_October_HoursFromProjections_NoOvertime_WindowContractHolds_RealEngine`
- `TransferPayrollNormTests.PureTransferSplit_JuneLineTotalsEqualWithAndWithoutTheTransfer`

## Brief contradictions
None on required values; no claim in the ruling or the reviews disagreed with my derivations.

## Not built / not checked
- No Docker fact was run, so every re-pin above is read-only evidence.
- Not mine, as listed in the ruling: the docs, the `SupplementRule.cs` comment line, the W3 remarks, and the TASK-15043 and TASK-15031-T carries.

## Found, not fixed
- `PayrollHostRealEngineTests.cs:241` (the AC at-norm fact) trips an existing xUnit2029 analyzer warning (`Assert.Empty` on a filtered list). It is in the 146 baseline, not caused by this change.

## Shortcuts taken
- None.

Files, all under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a0bace71e2038bdc9\tests\`: `StatsTid.Tests.Regression\Payroll\WeeklyPayrollTests.cs`, `SplitMonthPayrollTests.cs`, `SplitMonthHostTests.cs`, `PayrollHostRealEngineTests.cs`, `TransferPayrollNormTests.cs`, and `StatsTid.Tests.Unit\Rules\MonthlyCoreTests.cs`, `WeeklyTimelineCoreTests.cs`, `StatsTid.Tests.Unit\SupplementRuleTests.cs`.
