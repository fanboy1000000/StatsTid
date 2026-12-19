*Saved verbatim by the Orchestrator on 2026-12-03, from the `test-qa` agent's final message.*

TASK-15031-T-REPORT

TASK-15031-T is done on the branch `worktree-agent-ab4022b6771b4291a`, tip `2ae38201`, on top of `8151e7a6`. There are two commits, `e3af85f7` and `2ae38201`, and both end `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. I edited tests only and have not merged or pushed. Every local suite is green and every mutation turns the intended facts red. The Docker re-pins are CI-pending, and I could not run them.

## First action
- HEAD was `8151e7a6` and the tree was clean. The base is `a2c5b9a3`, which holds the merged TASK-15030 stack.
- `git log --oneline -3` showed `8151e7a6`, `a2c5b9a3` and `be158184`.

## Gate (tip `2ae38201`)
- **Build:** `dotnet build StatsTid.sln -m:2 --no-incremental` gave 0 errors and 146 warnings. The baseline is 146 and every test project compiles again.
- **Unit:** 2221 of 2221 pass. That is 2163 − 4 retired + 62 added.
  - The 62: identity theory 24 + premise check 1, `SchemeExitTests` 15, `FlexCapTests` 22.
  - The 4 retired: the `GetPayoutLineItem_*` facts.
- **DemoSeed:** 202 of 202 pass.
- **Regression `Category!=Docker`:** 213 of 213 pass. That is 205 + 8 (3 in `MonthlyCoreRouteTests`, one of them a Theory of 4 rows, plus the other 4 rows).
- **Lock census:** `PayInputsLockCallSiteCensusTests` passes, so the pay-inputs lock stays at 21 exclusive and 3 shared.
- **GOLDEN-CHECK and `git diff --stat 8151e7a6 HEAD -- src tools docker frontend`:** both print nothing.

## The facts
All are kind N, local, proven red by a mutation below, except fact 11, which is kind F. Fixtures and hand derivations are in `tests/StatsTid.Tests.Unit/Rules/FlexCases.cs`. Each fact's docstring carries its derivation, kind and red conditions. The identity is the product's own `closing = opening + delta − removed − forfeited + deficit`, with a null read as 0.

| Fact | Spec value and identity |
|---|---|
| `FlexStretchIdentityTests.TheIdentityHoldsOnEveryFixture` (24 fixtures; the class name is contract) | Also asserts each fixture's hand-worked delta, removed, forfeited, deficit and closing. `TheFixturesFiguresSatisfyTheSumThemselves` checks my hand figures against the sum with no engine call. |
| `SchemeExitTests.IntraMonthOffOn_ClosesPlus5` (name is contract) | One exit `LEFT_SCHEME` on 9 June at +10.00; closing +5.00; `NO_CAP_CONFIGURED`, and `WITHIN_CAP` with plus cap 37. 10 + 5 − 0 − 10 + 0 = 5. |
| `TwoExitsInOneMonth_…` | Exits (9 June, +10.00) and (24 June, +3.00); forfeited 13.00; closing 0. 10 + 3 − 0 − 13 + 0 = 0. |
| `NegativeBalanceAtTheExit_…` | Exit at −8.00; deficit 8.00; closing 0; breach null. −8 + 0 − 0 − 0 + 8 = 0. |
| `ALeaver_ClosesToZeroOnTheLastDay_KindLeaver` (opening +12 and −6; day after on or off) | `LEAVER` on 17 June, forfeited 12.00 or deficit 6.00, closing 0. |
| `LeaverAndSchemeLeaverTogether_IsLeaver` | Cutoff 30 June with the day after off: the kind is `LEAVER`. |
| `TheCutoffBound_NoDayAfterTheLeaversLastDayCounts` (R-D50) | Cutoff 17 June, an extra 9.00 h on the 18th, opening +12. Evaluated days end on the 17th; worked 13 × 7.40 = 96.20; one `LEAVER` exit forfeits 12.00; closing 0. Without the bound the closing is 21.00. |
| `Predicate_i_DayAfterOff_ExitsOnLastDay_ClosesZero`, `Predicate_ii_DayAfterOn_NoExit` | (i): `LEFT_SCHEME` on 30 June, forfeited 4.00, closing 0. (ii): no exit, the exit members null, closing +4.00. |
| `AnAbsentDayAfterValue_IsNoExit` | Null day-after value means no exit; closing +4.00. |
| `AMonthWhollyOffTheScheme_…` | `OFF_SCHEME`, removed 0, no exit, closing 0. |
| `AnEmptyMonth_HasNoCapState_…` | Cap state null; closing = opening = 7.00. |
| `WithNoExit_TheExitMembersAreNull_ButRemovedAndExcessAreZero` | Exit sums null with no exit; removed hours and daily excess exactly 0. |
| `TheLegacySingleCall_SendsNoCutoff_…` | Legacy flex call: opening 95 + 10 closes 105, no exit, no payout line. |
| `FlexCapTests.ThePlusCap_…` (4 rows) | Cap 37, action null or `FORFEIT`: `FORFEITED`, removed 3.00, closing 37.00. No cap: `NO_CAP_CONFIGURED`, closing 40.00. Cap 50: `WITHIN_CAP`, closing 40.00. |
| `PlusCapWithPay11_…` | `PAID_1_1`, removed 3.00, one `FLEX_PAYOUT` of 3.00 h at rate 1.0 dated 30 June, closing 37.00. 30 + 10 − 3 − 0 + 0 = 37. |
| `TwoPayingCapTests_GiveTwoLines_…` | Opening 50, cap 37, `PAY_1_1`; lines (9 June, 13.00) and (30 June, 3.00); forfeited 37; closing 37.00. 50 + 40 − 16 − 37 + 0 = 37. |
| `TheOrder_SettleCapTestExit_…` | Opening 50, cap 37: removed 13.00, then forfeited 37.00, closing 0; exit (9 June, `LEFT_SCHEME`, +37.00). 50 + 0 − 13 − 37 + 0 = 0. |
| `TheCapTestReadsItsOwnDaysConfiguration` | Two pieces with caps 50 then 37: removed 3.00, closing 37.00. The reverse: `WITHIN_CAP`, closing 40.00. At an exit the stretch's own last day's cap is read. |
| `TheCentralMaxFlexBalance_IsNotRead_…` (fact 11, kind F) | Central HK `MaxFlexBalance` 100 (asserted as the premise), opening +95, delta +10: closing 105.00, `NO_CAP_CONFIGURED`, no payout. |
| `TheMinusCapBreach_…` (3 rows) | Cap 10: breach 5.00. Cap 20: breach 0, not null. No cap: breach null. Closing −15.00 in all three. |
| `AnExit_RecordsItsNegativeBalanceAsDeficit_NeverAsABreach` | Deficit 18.00, closing 0, breach null. |
| `TheMinusCapBreach_IsNotSummedAcrossStretches` | Deficit 18.00, breach 5.00, closing −15.00. −18 − 15 − 0 − 0 + 18 = −15. |
| `TheDailyCreditCap_…` | On the scheme: excess 2.40, worked 165.40, delta +2.60, closing 2.60. Off the scheme: excess 0 (not null), worked 111.00, delta 0, closing 0. |
| `ABadFlexSetting_IsRefusedByName_AtTheCapTest` (4 rows: `WEEK`, `YEAR`, `PAYOUT`, `PAY_NEGATIVE`) | Each exact sentence. `ASettingIsReadAtACapTest_…`: a wholly-off month with a bad setting is not refused, and the admitted values pass. `ABadFlexSetting_IsRefusedOnTheLegacyNormAndOvertimeEntryPointsToo`: `OVERTIME_CALC` and `NORM_CHECK_37H` refuse the bad setting too (deviation 8's consequence). |
| `MonthlyCoreRouteTests` (Regression, in-process host; 3 facts, 8 cases) | 400 with `success` and `error` only, on the timeline route for all four sentences, and for `PAYOUT` on `evaluate-flex` and on the legacy `evaluate` route for `OVERTIME_CALC` and `NORM_CHECK_37H`. Also the JSON spelling: `exits[]` with `date`, `kind` and `balance`, the sums, `lastExit*`, and null members left out. |

The 1:1 action is `PAY_1_1`, with cap state `PAID_1_1`. `PAYOUT` is refused by name. The minus-cap rule is R-D46 ruling 2: the breach is read once at the month-end test, an exit records its deficit and never a breach, and null means not measured.

**The F fact on the base.** I ran fact 11 as a scratch test in a detached worktree at `a2c5b9a3`, then removed it. It failed with these figures:
- `NewBalance`: Expected 105,00, Actual 100,0.
- `ExcessForPayout`: Expected 0, Actual 5,00.
- `FlexPayout`: Expected null, Actual `{ Date = 30-06-2026, Hours = 5,00, Rate = 1,0, TimeType = "FLEX_PAYOUT" }`.

## Mutations
Each was run in a detached worktree at `e3af85f7`, over the whole Unit suite, then reverted with `git checkout -- .` and the worktree removed. Every patch is in `FlexBalanceRule.cs` unless named. None is a Docker mutation, and the Docker facts' expected reds are listed in the next section.

| Id | Change | Red | One assertion |
|---|---|---|---|
| **M-23** | line 211 `balance - exitForfeited + exitDeficit` becomes `- exitDeficit` | 8: the identity on `negative-at-exit`, `leaver--6`, `exit-is-not-a-breach` and `breach-not-summed`, plus 4 `SchemeExitTests` and `FlexCapTests` facts | `NegativeBalanceAtTheExit_…`: Expected 0, Actual −16,00 |
| **M-24** | line 179 gets `&& stretch != stretches[0]`, so the first stretch gets the month-end test and no exit | 15, including `IntraMonthOffOn_ClosesPlus5`, `TwoExits…` and the identity on `intra-month-off-on` | `IntraMonthOffOn_ClosesPlus5`: `Assert.Single()` fails, the exit list is empty. The identity fixture reads closing Expected 5, Actual 15,00, forfeited Expected 10, Actual 0. |
| **L-1** | forfeited sum not accumulated | 19 | `TwoExits…`: Expected 13,00, Actual 0 |
| **L-2** | cap test reads `days[0].Config` | 2: `TheCapTestReadsItsOwnDaysConfiguration` and `Core_Flex_CapInForceOnSettlementDay` | Expected ("FORFEITED", 3,00, 37,00), Actual ("WITHIN_CAP", 0, 40,00) |
| **L-3** | the `PAY_1_1` branch always forfeits | 3 | `PlusCapWithPay11_…`: `Assert.Single()` fails, no line |
| **L-4** | a within-cap breach reported null | 1 | minus cap 20: Expected 0, Actual null |
| **L-5** | daily cap ignored | 2 | Expected 2,40, Actual 0,00 |
| **L-6** | `LEFT_SCHEME` checked before `LEAVER` | 1 | Expected (30-06, "LEAVER", 4,00), Actual (30-06, "LEFT_SCHEME", 4,00) |
| **L-7** | `WeeklyTimelineCore.cs` cutoff bound removed (`day > cutoff`) | 1: `TheCutoffBound_…` | no exit is produced (the exit list is empty) |
| **L-8** | month-end exit dropped (`: false ? LeftScheme`) | 2 | `Predicate_i_…`: exit list empty |
| **L-9** | `RuleRegistry.LegacyTimeline` sends `periodEnd` as the cutoff | 1 | `FlexExit { 30-06-2026, LEAVER, 105,00 }` |
| **L-10** | exit before the cap test (`CapTest(0m, config)` at an exit) | 5 | `TheOrder_…`: Expected "FORFEITED", Actual "WITHIN_CAP" |
| **L-11** | breach measured at every cap test and summed | 2 | Expected 5,00, Actual 13,00 |
| **L-12** | the wholly-off state reported as `NO_CAP_CONFIGURED` | 2 | Expected "OFF_SCHEME", Actual "NO_CAP_CONFIGURED" |
| **L-13** | setting check removed from the cap test | 6 Unit, plus 7 route facts in `MonthlyCoreRouteTests` | the route's 400 becomes 200 |
| **L-14** | exit ignores the cutoff | 9 | `ALeaver_…`: the exit list is empty |

Two other mutations also bit:
- L-1 turns red the `Timeline_AnswersTheStretchSettlement_WithTheContractsJsonSpelling` fact: `exitForfeitedHours` is Expected 10,00, Actual 0.
- L-13 broke the build on its first attempt (a nullable dereference). I fixed the patch and re-ran it; the first run's output was stale.

## The census (the 22 compile errors and 9 failures)
- **Retired:**
  - The four `GetPayoutLineItem_*` facts (`FlexBalanceRuleTests.cs`). The helper is gone and the 1:1 line is pinned in `FlexCapTests`.
- **Re-pinned and renamed, all labelled `// S150 TASK-15031-T`:**
  - `ClampToMaxBalance` → `CentralMaxFlexBalance_IsNotRead_ClosesUnclamped`. By hand: 95 + 13 = 108.00.
  - `AutoPayoutExcess_FlaggedCorrectly` → `NoAutomaticPayout_AboveTheCentralCap_ClosesUnclamped`. By hand: 148 + 23 = 171.00.
  - `StoredSickDay_CreditCrossesTheHkCap_ExcessIsPaidOutAsFlexPayout` → `…CrossesTheLocalPlusCap_ExcessIsForfeited_NoPayout`. By hand: local cap 100, 98 + 5 − 3 = 100.00, no line.
  - `Core_Flex_CapInForceOnSettlementDay` kept its name. It is now on `FlexPlusCapHours`, with three legs: forfeit, within cap, and `PAY_1_1` with a line of 10.00 dated 30 September.
- **Re-pinned, name kept:**
  - `RegressionTests` "Regression 10" and "Regression 14" (`PayrollChain_FlexPayout_ProducesLineItem`, `FlexPayout_ProducesFlexPayoutTimeType`). They now use `PAY_1_1` with a local cap of 150. Opening 145 gives 3.00 h and 8.00 h.
  - The traceability fact now reads the core's payout lines.
- **`FlexPayout` → `FlexPayouts`:** the shared helper `AssertNoOvertimeLinesAndNoFlexPayout` and the other callers in `WeeklyTimelineCoreTests` and `MonthlyCoreTests:192`.
- **Fact 11 beside them:** `Core_Flex_95Plus10Minus8_ClosesAt97_NoPayout` is kind R, value unchanged, premise restated.
- **Cutoff helpers.** Nine files, 11 helper sites: `FlexBalanceRuleTests`, `AbsenceClassificationTests` (sends no cutoff, and takes an optional config), `RegressionTests`, `OkVersionRuntimeRegressionTests` (two), `NormCheckRuleTests`, `OvertimeRuleTests` (two), `Sprint11Tests` and `NormPeriodWeeksConstantTests`.
  - **Where the figure moved with its helper:**
    - `FlexBalanceRuleTests.OverNorm_PositiveDelta`, `UnderNorm_NegativeDelta` and `CarryoverPreviousBalance` closed 0.00 under the unintended `LEAVER` exit.
    - The sick-day fact in `AbsenceClassificationTests` closed 100.00 at a payout.
    - `RegressionTests` Regression 10 and 14 closed 0.00.
  - **Held coincidentally:** the `AbsenceClassificationTests` sick-code facts closed 0 either way; `NewBalance` 0 held only because opening 0 forfeits nothing.
  - **No flex figure asserted:** the norm and overtime helpers.
  - **On purpose:** the leaver fact `Core_Leaver_LastDayTue29Sep_…` sends its cutoff and now also asserts the `LEAVER` exit: 3.20 forfeited, closing 0.
- **Unchanged (c):**
  - `MonthAsWeekCharacterizationTests`: historical remarks only.
  - `MonthlyCoreTests` first half.
  - `WP1`–`WP3`, `WP5`–`WP10`, `WP12`.
  - `RE1`, `RE2`: stayers at norm, no payout.
  - `FlexLedger*Tests`, `FlexLedgerHostHarness`, `FlexLedgerReplayTests`, `PayrollExportBalancesSchemaTests`, the Leaver\* export tests: stub engine, so they test the record rather than the engine's clamp.
  - `ReplayFrozenInputsTests`: forward equals replay on both sides.
  - The sick-code and Skema payroll scenarios: stayers, balances far under any cap.
  - EE2 stays.

## Docker facts re-pinned, for CI-W2 (all CI-pending)

| New name | Old name | Hand-derived value |
|---|---|---|
| `WeeklyPayrollTests.Leaver_LastDayWed30Sep_PaysNoOvertime_SeptemberClosesAtZero_Forfeits480` (WP4) | `…_SeptemberFlexPlus480` | Window ends 30 September, so cutoff 30 September. Opening 0; delta 3 × 1.60 = +4.80; one `LEAVER` exit dated 2026-09-30 at +4.80; forfeited 4.80; deficit 0; closing 0. 0 + 4.80 − 0 − 4.80 + 0 = 0. Reads the exit members from the engine's `flex` block through the new `FlexJson()` helper. MD-52 (cutoff always null) turns it red (closing 4.80). |
| `WeeklyPayrollTests.Flex_TwoMonths_NoCentralCap_SeptemberCloses105_NoPayout_OctoberFed105` (WP11) | `…_SeptemberPaysOut500Dated30Sep_OctoberFed100_NoPayout` | Opening 95, delta +10, no local cap: 105.00 and no line. October is seeded with the recorded 105, at norm: 105.00, no line. |
| `FlexCapCrossingTests.Export_StoredSickDayCredit_CarriesTheBalanceOverTheOldCentralCap_NoPayout` | `…CrossesTheFlexCap_PaysTheExcessAsFlexPayout` | 98 + 5 = 103.00 on the response and on the record; no `FLEX_PAYOUT` line on either. |
| `FlexCapCrossingTests.Correction_StoredSickDayCredit_CarriesTheBalanceOverTheOldCentralCap_AddsNoFlexPayoutLine` | `…CrossesTheFlexCap_AddsTheFlexPayoutLine` | Before 95.60; after 103.00; the `FLEX_PAYOUT` correction lines are empty. |
| `PositionOverrideDeactivationPayrollTests.DeactivatedBeforeMonth_FlexClosingIsUnchanged_NoCapIsRead` | `…_StopsApplying` | Employees A and B both open at 160, June at norm: both close 160.00 with no line. |
| `SplitMonthPayrollTests.Flex_AcToDepartmentHeadMidMonth_ClosesAt190_NoCapRead` (FX2) | `…_Cap200Applies` | 170 + 20 = 190.00, no line. Value unchanged; the reason is that no cap exists. |
| `SplitMonthPayrollTests.Flex_SplitAfterWeek1_95Plus10Minus8_ClosesAt97_NoPayout` (FX1) | not renamed | Value 97.00 unchanged; only the docstring premise changed. |

Expected reds under the Docker-run mutation MD-52: WP4 only. I name no new Docker mutations. I checked every other real-engine Docker fact for an employment window ending in or at the end of the evaluated period. Only WP4 has one. The R-D48 files `PayrollHostRealEngineTests`, `SplitMonthHostTests`, `TransferPayrollNormTests` and the rest of `WeeklyPayrollTests` are stayers.

## Measured
- Warnings: 146 with `--no-incremental`. A normal incremental build prints 142 because it skips projects it does not rebuild.
- I did not time `Settle`.

## Brief contradictions
- **R-D51 says "four `GetPayoutLineItem_*` facts retire with the helper", and the brief says "the 22 compile errors":** both held.
- **The dispatch says the Docker census was R-D49's plus WP4:** I also had to re-pin `PositionOverrideDeactivationPayrollTests`, FX1 and FX2. They were not named in R-D49 or R-D51, but they asserted the retired position-override cap or its reasoning.
- **Report line numbers:** the compile-error line numbers in TASK-15031's report matched the code.
- **`AbsenceClassificationTests` cutoff-helper line numbers:** the brief says `:268-271` and the helper sits at `:268-275`. Immaterial.
- **Fact 5's "13 weekdays" and the day-after-also-off wording:** both held.

## Declared deviations (renames, old → new)
Test names that were contract were not renamed. The renames are listed in the census and the Docker table above. The four deleted `GetPayoutLineItem_*` facts are the only deletions.

I added `FlexCases.cs` as a shared fixture file. I added `FlexCapTests` as the home for the cap facts the brief called "beside them".

## Not built / not checked
- **Docker facts:** the six re-pinned facts above are CI-pending. Not run here, because Docker does not work on this machine.
- **`flex_cap_state` and the other recorded members:** nothing asserts what payroll records of them. That is W2c (TASK-15043 and 15040).
- **Payroll sending membership, the day-after value and the customs:** unchanged and not pinned. That is R-D43, TASK-15043.
- **AC-C1k's discriminating result:** after the re-pin it is no longer discriminating. The seeded override's only pay-relevant member was the retired flex cap, so a deactivation no longer moves any pay line. A new discriminating member is needed, which is the Orchestrator's to route.
- **The `UNTRACKED` payout-drop rule:** pinned nothing new, as instructed.
- **`init.sql` "auto-payout" descriptions and the false payroll remarks:** I did not touch them, as instructed.

## Found, not fixed
- **Stale `MaxFlexBalance` comments in Docker tests that I left alone:** the remarks in `FlexLedgerHostTests.cs:148` and `:768` still say "cap, 100 h, paying 6.5 h out". They describe stub-engine output, so they are not false for the test, but a reader may misread them.
- **Docstrings still citing the retired mechanism in unchanged-value Docker facts:** `FlexCapCrossingTests` and `SplitMonthPayrollTests` FX1 and FX2 now carry an S150 paragraph saying so; the older paragraphs were left in place.

## Shortcuts taken
None.

## Files touched (all under `tests/`)
- **New:** `tests/StatsTid.Tests.Unit/Rules/FlexCases.cs`, `FlexStretchIdentityTests.cs`, `SchemeExitTests.cs`, `FlexCapTests.cs`.
- **Edited, Unit:** `FlexBalanceRuleTests.cs`, `Rules/AbsenceClassificationTests.cs`, `Rules/MonthlyCoreTests.cs`, `Rules/WeeklyTimelineCoreTests.cs`, `NormCheckRuleTests.cs`, `OvertimeRuleTests.cs`, `Sprint11Tests.cs`, `Validation/NormPeriodWeeksConstantTests.cs`.
- **Edited, Regression:** `RegressionTests.cs`, `OkVersionRuntimeRegressionTests.cs`, `Hosting/MonthlyCoreRouteTests.cs`, `Payroll/WeeklyPayrollTests.cs`, `FlexCapCrossingTests.cs`, `PositionOverrideDeactivationPayrollTests.cs`, `SplitMonthPayrollTests.cs`.

Worktree: `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-ab4022b6771b4291a`. A short summary file is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15031-T-report.md`.
