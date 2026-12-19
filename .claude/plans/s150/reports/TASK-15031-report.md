*Saved verbatim by the Orchestrator on 2026-12-03, from the `rule-engine` agent's final message.*

TASK-15031-REPORT

The engine change is committed as `8151e7a6` on branch `worktree-agent-ab4022b6771b4291a`, which sits on `a2c5b9a3`. It is not merged or pushed. It touches source files only: no test file and nothing under `docs/`. The Unit and Regression test projects do not compile on this branch (22 errors, listed below), which the brief anticipates for removed or changed members. The full report is in `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15031-report.md`; this message carries the same content.

## In plain words (for the PM)

Until now the engine closed each month the old way. It worked out one figure at month end, cut it down to a central cap that no agreement actually sets (HK 100 h, PROSA 120 h, AC 150 h), and paid everything above the cap out automatically as `FLEX_PAYOUT`. The state agreements say otherwise (ADR-043 D6), so the engine now settles flex like this:

- **The month is settled in stretches.** A stretch is a run of days on the flex scheme. If HR takes someone off the scheme mid-month and later puts them back, the month has two stretches. The first is closed at 0 on the last day on the scheme, and the second starts again from 0.
- **An exit closes the balance to 0.** It happens when someone leaves the job (`LEAVER`) or is taken off the scheme (`LEFT_SCHEME`). A positive balance is forfeited and shown. A negative balance is recorded and shown to HR, and never deducted (provisional item 8).
- **Each institution's own plus cap decides.** Hours above it are forfeited and shown. If the institution has agreed to pay them 1:1 (the setting `PAY_1_1`), they become a `FLEX_PAYOUT` line instead. With no cap set, nothing is forfeited and the month says "no flex cap configured".
- **The minus cap never deducts.** It only records how far the balance went below it, read once at month end (R-D46).
- **The daily credit cap** limits how many worked hours count toward flex on one day (AU's "13 h per working day"). The hours above it are shown as excess.
- **One sum ties it together.** Closing = opening + the month's flex − hours removed above the cap − hours forfeited at exits + deficit at exits. It holds by construction. The brief's example works out: opening +10, off the scheme 10–19 June, then +5 h. The exit on the 9th forfeits 10, and the month closes at **+5**.
- **What was given up:** the automatic payout and the central cap are gone. A month with no local cap now closes without being cut down. That is the owner's ruling (RQ-j, ADR-043 D6), not a gap.

## First action
- The worktree started at `5b557e1e`, behind local master.
- `git merge --ff-only master` moved it to **`a2c5b9a3`**, which holds the merged TASK-15030 stack.

## What changed (line numbers at `8151e7a6`)

| File | Change |
|---|---|
| `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/FlexBalanceRule.cs` | Rewritten (lines 1–362). `Settle` (`:87-241`), `CapTest` (`:243-257`), `CheckFlexSettings` (`:259-279`) and `FlexBalanceResult` (`:288-362`). `GetPayoutLineItem` is removed. |
| `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/WeeklyTimelineCore.cs` | `OnFlexSchemeDayAfter` added (`:69-76`). The result's payout member becomes the list `FlexPayouts` (`:94-109`). Remarks updated (`:46-49`, `:149-153`, `:171-175`, `:229-233`). `EvaluateFlex` (`:340-413`) no longer reads `MaxFlexBalance` and calls `Settle` with each day's figures and configuration. |
| `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/RuleRegistry.cs` | The legacy single-period timeline sends no cutoff (`:363`, was `periodEnd`). The flex entry point returns a list of payout lines (`:413-473`). The day-after value is passed through (`:541`). Remarks updated (`:476-490`, `:702-704`). |
| `src/RuleEngine/StatsTid.RuleEngine.Api/Contracts/EvaluateTimelineRequest.cs` | Cutoff remark rewritten (`:12-21`); `OnFlexSchemeDayAfter` added (`:49-56`). |
| `src/RuleEngine/StatsTid.RuleEngine.Api/Program.cs` | Both flex routes updated (`:82-108`, `:113-156`); `ToFlexResponse` maps the new members (`:222-254`). |
| `src/SharedKernel/StatsTid.SharedKernel/Models/FlexEvaluationResponse.cs` | Nine optional members (`:56-105`) and a new record, `FlexExit` (`:108-123`). Remarks updated. |
| `src/SharedKernel/StatsTid.SharedKernel/Models/TimelineEvaluationResponse.cs` | Remark only (`:11-15`). |
| `src/SharedKernel/StatsTid.SharedKernel/Models/AgreementRuleConfig.cs` | `:91-93`, comment only (R-D44). TASK-15030's sentence is kept; "Nothing reads the seven flex settings for pay yet" is replaced. |

## The settlement as built

```csharp
public static (FlexBalanceResult Flex, IReadOnlyList<CalculationLineItem> Payouts) Settle(
    string employeeId, decimal openingBalance,
    IReadOnlyList<(FlexDay Day, AgreementRuleConfig Config)> days,
    DateOnly periodEnd, DateOnly? settlementCutoff, bool? onFlexSchemeDayAfter);
```

`days` are the evaluated days of the period, in date order, each with its piece's configuration.

**How stretches are formed:** a stretch is a maximal run of evaluated days on the scheme. An evaluated day off the scheme ends it. A day that no piece covers is not evaluated, so it neither ends nor breaks a stretch.

**The order at a stretch's end:**
1. **Settle.** The stretch's delta is added to the balance it carries in: the opening for the first stretch, 0 after an exit.
2. **Cap test.** Read from the configuration of the stretch's last day.
3. **Exit**, if any. The balance closes to 0: a positive balance is forfeited, a negative one becomes a deficit.

**How the exit is decided** (`:177-181`, checked in this order, so `LEAVER` wins):
1. The stretch's last day equals the settlement cutoff → `LEAVER`.
2. An evaluated day follows the stretch, which must be off the scheme → `LEFT_SCHEME`, dated the stretch's last day.
3. The stretch's last day is the period's last day and `onFlexSchemeDayAfter == false` → `LEFT_SCHEME`.
4. Otherwise there is no exit. Only the last stretch can end this way, and it gets the month-end cap test.

**An absent day-after value (null)** means no exit at the period's end; `true` does the same.

**A month with evaluated days but none on the scheme:** no cap test and no exit. The state is `OFF_SCHEME`, removed hours 0, daily excess 0, and the closing equals the opening.

**A month with no evaluated day at all** keeps today's empty result: closing = opening, delta 0, no line. Every new member is null and `Exits` is empty.

**OK-version awareness:** the cap test reads the configuration of its own day's piece, and each piece holds one OK version. A cap set differently on either side of 1 April therefore acts from its date. The daily cap reads each day's own configuration.

## The cap test as built
- **Plus cap.**
  - No `FlexPlusCapHours` → nothing removed, state `NO_CAP_CONFIGURED`.
  - Balance at or below the cap (every negative balance included) → `WITHIN_CAP`.
  - Balance above the cap → the excess of the whole balance is removed. The state is `PAID_1_1` when the above-cap action is `PAY_1_1`, otherwise `FORFEITED`.
  - The month's state is the outcome of its last cap test.
- **Removed hours** are summed over every cap test in the month.
- **The 1:1 action** (R-D46 ruling 3; cut 2 not taken). Null or `FORFEIT` forfeits; `PAY_1_1` pays. Each paying test adds one line: `FLEX_PAYOUT`, the removed hours, rate 1.0, dated that test's day.
- **The minus-cap breach** (R-D46 ruling 2). Measured only at the month-end test, as `max(0, −balance − FlexMinusCapHours)` with that day's minus cap.
  - Null when no month-end test ran or that day's configuration has no minus cap.
  - 0 when the balance was within the cap.
  - An exit's negative balance counts as deficit, never as breach.
- **The daily cap.** On a day on the scheme, worked hours count up to `FlexDailyCreditCapHours`, and the rest is excess. Only the hours entering the delta are capped; `FlexDay.Worked` stays as TASK-15030 built it.
- **Refusals.** Checked at every cap test, on that test's configuration. Each raises `AgreementConfigRefusedException`, answered 400 with a fixed sentence:
  1. "The agreement configuration's FlexSettlementPeriod must be MONTH or none."
  2. "The agreement configuration's FlexCapTestPeriod must be MONTH or none."
  3. "The agreement configuration's FlexAboveCapAction must be FORFEIT, PAY_1_1 or none."
  4. "The agreement configuration's FlexLeavingAction must be FORFEIT_POSITIVE_RECORD_NEGATIVE or none."

## The result members (for TASK-15040, TASK-15043 and TASK-15031-T)

These are on the engine's `FlexBalanceResult` and on `FlexEvaluationResponse`. On the response every new member is optional and left out of the JSON when null. JSON is camelCase.

| Member | Engine type | Response type | JSON | When it is null, or its value |
|---|---|---|---|---|
| `CapState` | `string?` | `string?` | `capState` | Null when no day was evaluated; otherwise one of the five states |
| `CapRemovedHours` | `decimal?` | `decimal?` | `capRemovedHours` | Null exactly when `CapState` is; otherwise ≥ 0 |
| `Exits` | `IReadOnlyList<FlexExit>`, empty when none | `List<FlexExit>?` | `exits` | Response: null when the month has no exit |
| `ExitForfeitedHours` | `decimal?` | `decimal?` | `exitForfeitedHours` | Null when no exit; otherwise ≥ 0 |
| `ExitDeficitHours` | `decimal?` | `decimal?` | `exitDeficitHours` | Null when no exit; otherwise ≥ 0 |
| `LastExitKind` | `string?` | `string?` | `lastExitKind` | Null when no exit; otherwise `LEAVER` or `LEFT_SCHEME` |
| `LastExitDate` | `DateOnly?` | `DateOnly?` | `lastExitDate` | Null when no exit |
| `MinusCapBreachHours` | `decimal?` | `decimal?` | `minusCapBreachHours` | Null when no month-end test ran or no minus cap that day; 0 within the cap |
| `DailyCapExcessHours` | `decimal?` | `decimal?` | `dailyCapExcessHours` | Null exactly when `CapState` is |

**`FlexExit`** is a record with three required members:
- `Date` (`DateOnly`, `date`);
- `Kind` (`string`, `kind`);
- `Balance` (`decimal`, `balance`), signed, after the stretch's cap test.

**What the existing members mean now:**
- **`ExcessForPayout`** is the hours paid 1:1 under `PAY_1_1`, summed over the month's paying cap tests: the hours of the `FLEX_PAYOUT` lines. It is 0 when there are none.
- **`NewBalance`** is the identity's closing and is never cut down to a cap.
- **`Delta`** is the on-scheme delta with the daily cap applied.
- **`LineItems`** holds the `FLEX_PAYOUT` lines.

**Other public changes:**
- `TimelineCoreResult`'s fourth member is now `IReadOnlyList<CalculationLineItem> FlexPayouts` (was `CalculationLineItem? FlexPayout`).
- `RuleRegistry.EvaluateFlexBalanceWithPayout` now returns `(Flex, Payouts list, Clipped)`.
- **The day-after input:**
  - `EvaluateTimelineRequest.OnFlexSchemeDayAfter` (`bool?`, JSON `onFlexSchemeDayAfter`; null or absent means no exit at the period's end);
  - `TimelineCoreInput.OnFlexSchemeDayAfter` (`bool?`, set at construction, not positional).
- **Constants on `FlexBalanceRule`:**
  - `RuleId` and `PayoutTimeType`;
  - the states `NoCapConfigured`, `WithinCap`, `Forfeited`, `PaidOneToOne`, `OffScheme`;
  - the exit kinds `Leaver`, `LeftScheme`;
  - the setting values `MonthPeriod`, `ForfeitAction`, `PayOneToOneAction`, `ForfeitPositiveRecordNegative`.
- `TimelineEvaluationResponse` needs nothing new: the `FLEX_BALANCE` row's `LineItems` carries the payout lines and `Flex` carries the rest.

## The identity
It is computed inside `Settle`'s loop (`:184`, `:188`, `:211`). The balance only ever moves by the stretch delta, the removed hours, the forfeited hours or the deficit, so the sum holds by construction. There is no runtime check; a scratch run asserted it on every fixture.

## Censuses
- **`max_?flex_?balance` in `src/RuleEngine`:** 7 hits at base, all mine, all removed. **It now prints nothing.**
- **`FLEX_PAYOUT` in `src/RuleEngine`:** 9 lines now.
  - 1 code line: `FlexBalanceRule.cs:66`, used only by the `PAY_1_1` branch.
  - 7 remarks describing the 1:1 action.
  - 1 unchanged: `WeeklyTimelineCore.cs:198`, the v2 marker's history.
- **Remarks outside the engine:** 22 hits (21 at base).
  - **2 mine:** the two SharedKernel remarks.
  - **14 still true:** the untracked-month rule that drops `FLEX_PAYOUT`, the time-type string, the export guard, and "pays out flex above the cap".
  - **6 made false by me**, each saying "the engine's clamped closing": `PayrollExportService.cs:1030`, `PeriodCalculationService.cs:142`, `:1185`, `:1533`, `:1920`, `RetroactiveCorrectionService.cs:832`.
  - **2 more made false, outside the brief's search pattern:** `FlexLedgerOpening.cs:132` (names the retired `GetPayoutLineItem`) and `PeriodCalculationService.cs:1845-1846`.

## Failing tests (TASK-15031-T's starting list)

**Compile errors, 22, from the two members the contract retires or reshapes:**
- **Unit, 18:**
  - `FlexBalanceRuleTests.cs:251`, `:272`, `:296`, `:318`: the four `GetPayoutLineItem_*` facts. They test the retired helper itself; retire them.
  - `AbsenceClassificationTests.cs:364-365`.
  - `MonthlyCoreTests.cs:192`.
  - `WeeklyTimelineCoreTests.cs:170`, `:247`, `:649`, `:673-677`, `:685`, `:717`, `:770`. Line `:170` is the shared helper `AssertNoOvertimeLinesAndNoFlexPayout`, used by 17 facts.
- **Regression, 4:** `RegressionTests.cs:430`, `:503`, `:506`, `:642`.

**Behaviour.** I measured this on a temporary, mechanical compile fix that I reverted and never committed: `.FlexPayout` became `.FlexPayouts.SingleOrDefault()`, and the old helper's expression replaced `GetPayoutLineItem`.

**Unit: 7 of 2163 fail.**
- `FlexBalanceRuleTests.OverNorm_PositiveDelta`, `UnderNorm_NegativeDelta` and `CarryoverPreviousBalance` now close at 0.00.
  - **Cause:** the class's helper (`FlexBalanceRuleTests.cs:44-52`) sets the cutoff to the period end. A cutoff now means "this person left on this day", so the `LEAVER` exit closes the balance.
  - **Re-pin:** a null cutoff, as `RuleRegistry.LegacyTimeline` now sends.
- `FlexBalanceRuleTests.ClampToMaxBalance` and `AutoPayoutExcess_FlaggedCorrectly` pin the central clamp and the automatic payout, both retired.
- `WeeklyTimelineCoreTests.Core_Flex_CapInForceOnSettlementDay` expected 100.00 and got 110.00: it pins the clamp at `MaxFlexBalance`. Re-pinned on `FlexPlusCapHours`, it would test that the cap test reads its own day's configuration.
- `SickCodeCreditThroughEngineTests.StoredSickDay_CreditCrossesTheHkCap_ExcessIsPaidOutAsFlexPayout`: the automatic payout is retired, and its helper also sends the period end as the cutoff.

**Regression `Category!=Docker`: 2 of 205 fail.** `RegressionTests.PayrollChain_FlexPayout_ProducesLineItem` and `RegressionTests.FlexPayout_ProducesFlexPayoutTimeType` close at 0.00 instead of 150: the AC clamp and payout are retired, and the helper sends the period end as the cutoff.

**Test helpers that still send the period end as the cutoff** (their flex is now a `LEAVER` exit, so some passing facts may pass for that reason):
- `FlexBalanceRuleTests.cs:44-52`;
- `AbsenceClassificationTests.cs:268-271`;
- `RegressionTests.cs:46-50`;
- `OkVersionRuntimeRegressionTests.cs:71-75` and `:88-90`;
- `NormCheckRuleTests.cs:58-62`;
- `OvertimeRuleTests.cs:43-47` and `:56-58`;
- `Sprint11Tests.cs:88-92`;
- `NormPeriodWeeksConstantTests.cs:52-56`.

**Docker facts expected to turn red (CI-pending):**
- `WeeklyPayrollTests` WP11 (the 5.00 payout at the 100 h cap).
- `FlexCapCrossingTests`.
- **WP4, `Leaver_LastDayWed30Sep_PaysNoOvertime_SeptemberFlexPlus480`** (`WeeklyPayrollTests.cs:380-397`). Its employment window ends 30 September, so the leaver's balance now closes at **0**, with 4.80 forfeited.
- Any other fact in TASK-15031-T's Docker census that asserts a cut-down closing or a `FLEX_PAYOUT` line.
- EE2 stays valid: it uses a stub engine and asserts only the cutoff payroll sends.

**Where to apply the mutations (in `FlexBalanceRule.cs`):**
- **M-23:** `:211`, `balance = balance - exitForfeited + exitDeficit`. Flipping the deficit's sign gives −16.00 on the negative-exit fixture.
- **M-24:** the exit decision at `:177-181`. Make the first stretch skip line `:179`, for example `&& stretch != stretches[0]`. In `IntraMonthOffOn_ClosesPlus5` the first stretch then gets the month-end test and no exit, so the month closes at 15.00 instead of 5.00. I have not run this.

## Measured
- **A scratch program checked 140 hand-worked values through the public entry points, and all 140 pass.** It is not a repo test: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\check15031\Program.cs`. It covers:
  - TASK-15031-T's facts 2–12, with the identity checked on every fixture;
  - every R-D46 fact-9 addition;
  - the four refusals;
  - the legacy flex route: 95 + 10 closes at 105, with no exit and no line;
  - two paying cap tests in one month: lines of 13.00 on 9 June and 3.00 on 30 June;
  - the R-D50 cutoff bound;
  - the empty month;
  - determinism: the same input gives byte-identical JSON;
  - the JSON spelling.
- **Build times:** engine 30 s, solution 1 min 27 s.
- **Not timed:** `Settle` itself. It adds one pass over at most 31 days beside the core's own per-day loop.

## Brief contradictions
1. Gate 1 names `FlexBalanceRule.Settle`'s signature as the likely test compile break. No test calls `Settle`. The breaks are `GetPayoutLineItem` and `TimelineCoreResult.FlexPayout`.
2. The `FLEX_PAYOUT` census says only the 1:1 action's line should remain. There is one code line, plus eight remark lines, classified above.
3. The brief's line numbers date from `e69e4012` and are about one line off at `a2c5b9a3`. For example, the empty result is at `WeeklyTimelineCore.cs:347-362`, not `:313-328`. The code claims themselves held.
4. The R-D50 reviews found no fact where the cutoff changes a figure. That is no longer true: the cutoff now decides the `LEAVER` exit, so WP4 observes it (closing 0 against +4.80).

## Declared deviations
1. **R-D43:** the day-after value is an optional engine input. Payroll starts sending it in TASK-15043.
2. **R-D44:** `AgreementRuleConfig.cs:91-93` changed in comment lines only.
3. **R-D46:** the 1:1 value is `PAY_1_1`, and the breach rule is built exactly as ruled.
4. **R-D50: I kept the core's cutoff bound.** The `LEAVER` exit reads the cutoff, and the bound guarantees that no day after a leaver's last day counts and that the stretch reaching it ends there.
   - **The fact that can fail, for TASK-15031-T:**
     - fixture: one piece on the scheme 1–30 June, cutoff 17 June, an extra 9.00 h on 18 June, opening +12;
     - expected: evaluated days end on the 17th, worked 96.20 h, one `LEAVER` exit on 17 June forfeiting 12.00, closing 0;
     - with the bound removed: no exit, and the month closes at 21.00.
   - I verified both outcomes in the scratch run. EE2 is not retired.
5. **`RuleRegistry.LegacyTimeline` now sends no cutoff.** Otherwise every call to the legacy flex route would read as a leaver and close at 0. Norm and overtime results are unchanged, because the piece already ends on the period's last day.
6. **`GetPayoutLineItem` is removed, and `FlexPayout` became `FlexPayouts`.** The contract retires the first, and R-D46 requires one line per paying cap test. Both break test compilation.
7. **An empty month's cap state is null, not `OFF_SCHEME`.** Nothing was evaluated, so membership is not known.
8. **The four settings are checked at each cap test, not up front.** This follows TASK-15030's "refused where read". Two consequences:
   - a bad setting on a piece that hosts no cap test is not refused;
   - because every route runs the flex settlement, a bad flex setting is now also refused (400) on the legacy norm and overtime routes.
9. **`FlexExit` lives in `FlexEvaluationResponse.cs`**, an authorised file, not a file of its own. The vocabulary constants live on `FlexBalanceRule`, not in SharedKernel.
10. **The exit sums are null when the month has no exit**, matching the record's rule that exit kind, date and both sums are all set or all null. Removed hours and daily excess are 0, not null, whenever a state is set.

## Not built / not checked
- **Not built:**
  - per-group caps;
  - suspension in peak periods;
  - the cap exception (W2e);
  - recording the new members (W2c);
  - periods other than `MONTH`, which are refused;
  - a runtime identity check;
  - an engine refusal of negative caps (the database CHECKs at `init.sql:871-873` keep each cap ≥ 0).
- **Months with two employment spells are not handled.** One request carries one cutoff, so a rehire inside the leaving month cannot exit its first spell. r3.1 S1-8 already records this as unreachable with single-spell storage.
- **Not run:** the Docker suites, the mutations M-23, M-24 and every `L-n` (TASK-15031-T's), and PIN-1 (red by design).

## Found, not fixed
1. **Eight payroll remarks are now false:** the "clamped closing" remarks at `PayrollExportService.cs:1030`, `PeriodCalculationService.cs:142`, `:1185`, `:1533`, `:1845-1846`, `:1920` and `RetroactiveCorrectionService.cs:832`, plus `FlexLedgerOpening.cs:132`, which names the retired `GetPayoutLineItem`.
2. **`FLEX_PAYOUT` is still described as "auto-payout"** in `docker/postgres/init.sql:260-262` and `:334-336` (wage-type descriptions) and in `docs/references/danish-agreements.md:294`.
3. **The day-after value must ship together with membership.** When TASK-15043 starts sending per-piece membership, it must also send `onFlexSchemeDayAfter`. Otherwise a month whose last day is on the scheme and whose next day is off does not exit. The next month then opens non-zero, and an all-off month would close non-zero as `OFF_SCHEME`, which W2c's CHECK refuses.

## Shortcuts taken
None new. The daily cap's per-day reading and the whole-balance rule are provisional defaults recorded in the ADR, not shortcuts. `QUAL-BF-018`, `-019` and `-020` are untouched.

## Cross-domain needs (declared, not edited)
- **TASK-15043 (payroll):** send the day-after value together with per-piece membership, record the nine new members, and fix the eight false remarks.
- **TASK-15040 (`init.sql`):** the CHECK admits `PAY_1_1`; `flex_minus_cap_breach_hours` is nullable; update the wage-type description.
- **TASK-15041:** the profile writer and validator admit `PAY_1_1`.

## Gate results (tip `8151e7a6`)
1. **Build:** 0 errors in every `src/` and `tools/` project, and 146 warnings against a baseline of 146; none is in RuleEngine or SharedKernel. The test projects have the 22 compile errors listed above.
2. **DemoSeed:** 202/202.
3. **Unit and Regression** do not compile on the branch. On the reverted adaptation, Unit was 2156/2163 and Regression `Category!=Docker` 203/205; every failure is named above. **Lock census:** `PayInputsLockCallSiteCensusTests` passed in that run and stays at **21 exclusive and 3 shared**; my change touches none of its sites.
4. **GOLDEN-CHECK** prints nothing.
5. `git diff --stat a2c5b9a3 HEAD -- tests` prints nothing, and the same for `docs`.
6. **Censuses:** classified above.

The commit message starts `S150 TASK-15031` and ends `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`, the model I run on. The working tree is clean.
