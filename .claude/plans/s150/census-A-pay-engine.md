# S150 census A — the pay engine stage 1 changes (trace agent, 2026-11-30, verbatim)

# S150 stage 1: pay-engine census (read-only, nothing edited)

## Plain-language summary

- **Today.** Payroll makes one call to the Rule Engine per employee-month. It judges overtime week by week (Monday to Sunday), checks the norm over the month, and settles flex once at month end. Flex above a central cap is paid out automatically as `FLEX_PAYOUT`.
- **Paid absence.** The engine credits the hours stored on the absence row. It does not compare them with the day's current norm. The only bound is a save-time check in Skema.
- **The QUAL-284 gap.** If a norm is changed backwards in time, absence already stored can exceed the new day norm. The engine then credits flex nobody earned.
- **Quota consumption is not in the engine.** It is computed in the Backend at save time (`ConsumptionCalculator`, stored per absence as `feriedage`), and re-computed only when a profile changes. Payroll never reads it. So "clip the credit and clip the consumption" crosses two services.
- **What stage 1 replaces.** The monthly norm, flex by default, and no weekly overtime. It also brings forfeiture above local caps, a leaver's settlement, the holiday split, `SUPPLEMENT_CALC` returning no lines, and the new marker `monthly-norm-v1`. F1's settlement-by-Sunday machinery goes.
- **Biggest risks.**
  - The pay-side "worked" figure differs from the save-side one (see §1).
  - Every HK and PROSA golden moves at once, so there is no unchanged control.
  - The demo generator cannot produce W2's three wanted cases without a generator change that reshuffles every seed.
  - Retiring F1 touches payroll, the worklist, the correction service and the Skema reader.

## 1. QUAL-284 today

**The save-time bound.**
- `FindPaidAbsenceDayBoundBreachAsync` is at `SkemaEndpoints.cs:2067-2136` (the register's `:2065` is the comment). It runs twice: advisory, then under the per-employee lock.
- For each touched date it checks that credit-class paid absence is ≤ `max(0, planned − worked)` (`:2121-2123`).
- Planned is `RoundBasis(FullDayHoursAsync(...))` (`:2115-2121`). A null basis, meaning no dated profile, skips the check (`:2118`).
- Worked is `WorkedHoursOnDay`, the larger of entry hours and interval hours (`:2110`, and `:2204` per the ADR note).

**The engine credit.**
- The loop is `WeeklyTimelineCore.cs:331-342` (the register's `312-342` also spans the norm sum).
- It calls `AbsenceRule.GrantsNormCredit` and then `AbsenceRule.EffectiveHours`, which returns the stored `Hours` when &gt; 0 (`AbsenceRule.cs:146-152`). Only a 0-hour row defaults to the planned day (`:139-140`).
- The credit is summed over in-period evaluated days and passed to `FlexBalanceRule.Settle` (`:344-352`).
- The norm comes from `DayNorm.ForDay(day, piece.Config.WeeklyNormHours, fraction)` (`:317-322`). The engine has no per-day "planned" figure of its own.

**Where quota consumption is computed.**
- `ConsumptionCalculator.ComputeAsync` and `FullDayHoursAsync` are at `ConsumptionCalculator.cs:87,169`. They divide hours by the day norm, rounded to 4 decimals (`:218-223`).
- The result is stored per row in `absences_projection.feriedage` (`init.sql:2139`; `AbsenceProjectionRepository.cs:105,120`).
- The balance is moved at save time. The quota guard is at `SkemaEndpoints.cs:~1990-2016`.
- The only revaluation is on a profile change: `EmployeeProfileEndpoints.cs:1102-1129`, with `EntitlementBalanceRepository.ApplyRevaluationAsync` at `:233`.
- I found no revaluation call in `AgreementConfigEndpoints.cs` or `ConfigEndpoints.cs`, the two dated-config writers named in QUAL-284.
- Payroll does not read `feriedage` (`ProjectionHoursReader.cs:112`, `HoursDigest.cs:62`).
- The types that consume a quota are `VACATION`, `CARE_DAY`, `SENIOR_DAY` and `SPECIAL_HOLIDAY` (`EntitlementMapping.cs:59-72`).

**What "credit = min(stored, planned − worked), consumption clipped" would touch.**
- The core credit loop. It needs per-day worked, which `timeline.HoursOn` has (`:445`), and per-day planned.
- A way to resolve the consumption side. The Backend would have to revalue `feriedage` when a dated config is published (not done today), or the month would be refused.
- The pay line itself. The `ABSENCE_CALC` export line carries the stored hours (`AbsenceRule.cs:66-80`; golden `…|ABSENCE_CALC|VACATION|7.4|7.4`). Clipping only the flex credit would leave the absence pay line unclipped. The ADR does not say which is intended.
- The save-side bound, which would then be partly redundant.

**Divergence risk.** The save counts `max(entry hours, interval hours)` as worked. Payroll's reader has only `TimeEntryProjectionRepository` and `AbsenceProjectionRepository` (`ProjectionHoursReader.cs:48-49`). An engine clip on entry hours would not equal the save-time bound on days where only intervals exist.

**Tests that pin the current behaviour.**
- Unit: `WeeklyTimelineCoreTests.cs` (758 lines), `FlexBalanceRuleTests.cs`, `AbsenceRuleTests.cs`, `AbsenceClassificationTests.cs`, `ScreenParityTests.cs`, `EvaluationModelMarkerTests.cs`.
- Regression: `Payroll/SickCodeVocabularyPayrollTests.cs`, the five `Skema/*` files that reference the day bound, and `Skema/SkemaSpecialHolidayRowTests.cs`.
- `weekly-timeline-v` appears in about 14 test files, including `ReplayFrozenInputsTests`, `S145`/`S146ShapeRoundTripTests`, `FrozenConfigRoundTripTests` and `PlanInputsRequiredMembersTests`.

## 2. The weekly core today

**Shape.**
- `WeeklyTimelineCore.Evaluate` (`:156-167`) builds a `Timeline`, then runs `EvaluateOvertime`, `EvaluateNorm` and `EvaluateFlex`.
- Input is `TimelineCoreInput` (`:41-51`): pieces, entries, absences, opening flex, cutoff.

**Overtime.**
- It judges per settled Monday–Sunday week (`:176-204`), with the week's regime taken from its latest evaluated day (`:191`, `:467-484`).
- It delegates to `OvertimeRule.SettleWeek` (`OvertimeRule.cs:33-95`). AC gets `MERARBEJDE` at 1.0, HK/PROSA get `OVERTIME_50` and `OVERTIME_100`.

**Norm.**
- The norm is a per-day sum over `[PeriodStart, PeriodEnd]` (`:218-259`). The mode is `ANNUAL_ACTIVITY` or `MultiWeek`, chosen by `NormModel` (`:266-274`).
- `NormPeriodWeeks` is reported at `:276-290`; the legal values are `{1,2,4,8,12}` (`AgreementRuleConfig.cs:13`).
- Holidays do not reduce the norm (`DayNorm.cs:28`).

**Flex.**
- It settles once at month end (`:295-355`) through `FlexBalanceRule.Settle` (`:30-62`).
- The cap is `settlement.Piece.Config.MaxFlexBalance` (`:352`).
- A raw balance above the cap clamps and yields `ExcessForPayout`, which becomes a `FLEX_PAYOUT` line (`:45-60`, `:68-82`).
- The opening balance comes from the S146 ledger (`FlexLedgerOpening.cs`, `PeriodCalculationService.cs:1002`), and the closing is recorded (`:1666-1678`).

**Central cap read.**
- `ConfigResolutionService.cs:206-219` applies the local override to `maxFlexBalance`. The result is written at `:246`; lines 237-239 are in the override block just before.
- `AgreementRuleConfig.MaxFlexBalance` is a non-nullable `decimal` (`AgreementRuleConfig.cs:20`).
- `agreement_configs.max_flex_balance` is `NOT NULL` (`init.sql:1507`).
- D6's "central caps null" therefore needs a schema, model, validator (`AgreementConfigEndpoints.cs:968-969`), editor and seed change.

**Marker and replay.**
- `EvaluationModel = "weekly-timeline-v3"` is at `WeeklyTimelineCore.cs:154`.
- It is returned from `RuleRegistry.EvaluateTimeline` (`:445-493`) and frozen into `PlanInputs.EvaluationModel` (`PeriodCalculationService.cs:1752,1808`).
- A manifest with no timeline call records `no-engine-call` (`:282`).
- Replay refuses on a mismatch in `EnsureEvaluationModelUnchanged` (`:3379-3390`).
- The marker is a hard-coded string in about 14 test files.

**Callers.**
- Payroll's per-plan lane calls `CallTimelineAsync` (`PeriodCalculationService.cs:1503-1505`, `:5071`). It posts to `/api/rules/evaluate-timeline`.
- Legacy single-period routes go through `LegacyTimeline` (`RuleRegistry.cs:346-366`) and the `NORM_CHECK_*` aliases (`:268-287`).
- The Orchestrator pipeline calls `NORM_CHECK_37H`, `SUPPLEMENT_CALC` and `OVERTIME_CALC` (`WeeklyCalculationPipeline.cs:99,111,123`).

**Where a monthly core plugs in.** The natural seam is the timeline call: the same input record, a replaced `Evaluate`. `RuleRegistry.EvaluateTimeline` (`:482-492`) and the three TimelineAware registrations (`:91-93`) are the touch points. The single-plan merge arm and `TimelineReplyDefect`'s rule-id check (`:5206`) assume the three result ids stay (`:1642-1653`).

## 3. F1 settlement machinery

What exists:
- `WeeklyContext` (`WeeklyContext.cs:24-86+`) provides `WeekStart`, `WeekEnd`, `SettlementDay`, `SettledWeeks` and `MidWeekAgreementChange`.
- The core uses them for overtime (`WeeklyTimelineCore.cs:176`) and the settlement day (`:203`).
- Payroll uses them in these places:
  - `SettlementCutoffFrom` (`PeriodCalculationService.cs:4351`).
  - The mid-week agreement-change refusal (`:4428-4450`, reason `agreement-change-mid-week`).
  - `HoursReadStart` and the context-day pieces (`:3753`, `:3890`, `:3948`, `:4004`).
  - The prior-month approval check, `PriorMonthRequiringApproval` and `EnsurePriorMonthApprovedAsync` (`:4476-4513`).
- `RetroactiveCorrectionService.cs:674` names the next month to recalculate (QUAL-213).
- The worklist uses the same predicate (`HrBackdateWorklistRepository.cs:333,431,572,593`).
- `EmploymentDateEndpoints.cs:1001` uses `WeekStart`.

QUAL-209, 210, 212 and 213 are register rows 466-470 and all live on this machinery. Stage 1's calendar-month norm removes the need for the week-settlement day, the context days and the mid-week refusal. Retiring them touches five or more files outside the engine, plus the `agreement-change-mid-week` tests (6 files) and the worklist and `WeeklyContext` tests (5 files).

## 4. `SUPPLEMENT_CALC`

- `SupplementRule.Evaluate` (`SupplementRule.cs:15-44`) emits holiday, weekend, evening and night lines for entries that have start and end times.
- It reads `DanishPublicHolidays.IsPublicHoliday` (`:56`).
- It is dispatched in the per-segment lane, `PeriodCalculationService.cs:4761`, and in `EvaluatedRuleIds` (`:2495`). It is also registered `SegmentSafe` (`RuleRegistry.cs:73`) and listed as a pipeline step (`WeeklyCalculationPipeline.cs:111`).
- The consumers are the wage-type mapping rows (`init.sql:181-183,200-202`, supplement SLS codes at `:228-235,298+`).
- "Returning no lines" is a one-point change in `Evaluate`. That makes the supplement tests (about 12 files) and any golden with supplement lines move. The two PIN goldens hold none.

## 5. Leaver's settlement and flex forfeiture

- **Leaver.** The only leaver logic I found is the settlement cutoff, i.e. the last employed day (`SettlementCutoffFrom`, `:4351-4365`), which ends the closing week early. There is no flex settlement at leaving.
- **Existing "settlement" code.** `TerminationSettled` and `VacationSettlementService` are vacation, not flex. A grep for "flex" in `VacationSettlementService`, `TerminationPayoutRequestEndpoints` and `EmploymentDateEndpoints` found nothing.
- **Forfeiture.** There is no flex forfeiture. `FlexBalanceRule.Settle` only clamps and pays out. The ledger records an opening, a closing and a provenance (`LEDGER_START`, `CHAINED`, `REHIRE`, `UNTRACKED`), and drops `FLEX_PAYOUT` for UNTRACKED months (`PeriodCalculationService.cs:1659-1664`). Any forfeiture record needs a new home in the result and the export record.

## 6. Holiday calendars

- **`DanishPublicHolidays.cs:36-62`.** It is keyed by OK version, includes Grundlovsdag, and gives Store Bededag only before OK24. The only reader found in `src` is `SupplementRule.cs:56`.
- **`danish_public_holidays` table** (`init.sql:165-170`, rows from `:358-400`, Grundlovsdag at `:373,386,403`). The only reader is `ApprovalEndpoints.cs:2507`, the send-month check.
- **`DemoSeed/Generation/DanishHolidays.cs:55-69`.** It is a third list, also with Grundlovsdag, and feeds `IsExpectedWorkday` (`AllocatedMonthBuilder.cs:86`).
- **The engine norm ignores holidays** (`DayNorm.cs:28`), as does the Skema month norm (`DailyNormCalculator.cs:366-420`).
- **What D9 needs.**
  - Split the list into norm-lowering holidays, timed supplement windows and customary days. Grundlovsdag and the other non-holidays move out of the norm-lowering list.
  - Key it by date, not by OK version.
  - Make one authority across the three lists.
  - Land the split before the norm subtracts holidays. Otherwise June 2026 falls from 162.80 to 155.40 (ADR `:459-494`).
  - The send-month check and the demo's expected-workday set would both change.

## 7. PIN-1

**Mechanics.**
- Two worlds: `PinnedWorld.December2025` (reference 2026-01-15, seed 47) and `PinnedWorld.June2026` (2026-07-15, seed 45), in `PinnedWorlds.cs:19-24`.
- `DemoPayLinesPinTests.cs` has two Docker facts. Each builds the demo world, loads it through the Skema and approval calls, calculates every APPROVED month through payroll with the real engine, and canonicalises the result.
- The golden is compared byte for byte. Absent goldens fail with `golden capture` and the text, to be committed unchanged (`DemoWorldPayRun.cs:184-196`). It never writes the file itself.
- Seeds are "the first in 43..142 with at least three APPROVED months" (`DemoPinSeedSelectionTests.cs`, local, non-Docker). Re-pinning at 47 and 45 is consistent with that test.
- Six employee-months in all: `0001`, `0003`, `0016` in December 2025, and `0018`, `0023`, `0028` in June 2026.

**Golden content.**
- World 45 (86 lines): `OVERTIME_50` 0.3, `MERARBEJDE` 0.3, two `CARE_DAY` lines (`0018`, `0028`) and one `VACATION` line (`0023`).
- World 47 (84 lines): `CARE_DAY` ×1 and `VACATION` ×4 (`0003` once, `0016` three times). No overtime line.
- The rest are `NORMAL_HOURS`.
- Every record has `opening=0 … provenance=LEDGER_START` and a negative closing (-0.9 to -17.2).
- There are no `FLEX_PAYOUT` lines and no `SICK_DAY`.

**W2's three wanted cases against the generator.**
- **Sick day.** The generator draws `SICK_DAY` one time in three (`DemoGenerator.cs:572-577`), but neither pinned seed produced one. Getting one means changing the selection rule, adding a world, or using a hand-built fixture.
- **Flex payout or forfeiture.** Closings are negative because the day shapes work less than 7.4 h on most days (the golden `NORMAL_HOURS` lines run 2.6 to 8). A surplus above the 37 h demo cap in one month is unreachable (inference from the line values; I did not read `DayShapes`).
- **A second month with a carried balance.** `GenerateActivity` produces one activity month per user (`DemoGenerator.cs:546-612`). Reaching a carry needs a generator change. Adding rng draws would shift every seed and `DemoPinSeedSelectionTests`.

## Brief contradictions

- **Sick days are not "immune" to QUAL-284.** The register says sick days are credited at planned hours since S147 and are immune. The code credits stored hours (`AbsenceRule.cs:146-152`); only a 0-hour row defaults to planned (`:139-140`). `AbsenceRule.cs:20-33` and `AbsenceClassification` also say "the stored hours, which the Skema save caps". A backdated norm change therefore breaks a sick day the same way as vacation.
- **Line numbers are loose.**
  - Register `WeeklyTimelineCore.cs:312-342`: the credit loop is `331-342`.
  - ADR "flex `:295-335`": the method runs `295-355`.
  - Register `SkemaEndpoints.cs:2065`: the function starts at `:2067`.
  - ADR `ConfigResolutionService.cs:237-239`: the cap var is built at `206-219` and written at `:246`.
- **Brief says the evaluation-model marker is `weekly-timeline-v3`.** Confirmed at `WeeklyTimelineCore.cs:154`.

## Open questions for the refinement

1. Does the engine clip the `ABSENCE_CALC` export line, or only the flex credit? Today the line carries stored hours, so clipping only the flex credit leaves pay and flex inconsistent.
2. The consumption side: revalue `feriedage` when a dated config is published (not done today), or refuse the month, as ADR `:172` allows?
3. The engine's worked hours come from entries only, while the save uses max(entries, intervals). Does the clip use the engine's figure, or does stage 1 first widen the payroll input?
4. How do `AC_RESEARCH` and `AC_TEACHING` (`ANNUAL_ACTIVITY`) settle flex? The ADR calls it a design gap.
5. Is a nullable central `MaxFlexBalance` and "no cap configured" a SharedKernel and init.sql change, and does the legacy column need reseeding?
6. Does HRP-024 ("approve the previous month first") survive once weeks no longer span months?
7. W2's three cases: which of them need a generator change that reshuffles all seeds, versus separate hand-built fixtures?

## Size signal

- **Engine.** A new monthly core, or a rewritten `WeeklyTimelineCore` (505 lines today), plus `OvertimeRule`, `FlexBalanceRule`, `AbsenceRule`, `SupplementRule` and `RuleRegistry`. About 6 files.
- **SharedKernel and calendar.** `DanishPublicHolidays`, `DayNorm`, `WeeklyContext` (retire), `AgreementRuleConfig` (nullable cap, remove `NormPeriodWeeks` values), `PlanInputs` and `TimelineEvaluationResponse`. About 6 files.
- **Payroll.** `PeriodCalculationService` (5,317 lines; settlement cutoff, context days, prior-month check, mid-week refusal, forfeiture record), `FlexLedgerOpening`, `RetroactiveCorrectionService`, `PayrollExportService`. About 4 files.
- **Backend and infrastructure.**
  - Config resolution and writers for the null caps.
  - `ConsumptionCalculator` and the revaluation path.
  - The send-month holiday source.
  - `SkemaEndpoints` bound against the planned-hours figure.
  - The worklist repository.
  - `DailyNormCalculator` month norm, which must match the engine (`ScreenParityTests`).
  - About 10 files.
- **Data.** `init.sql`, the DemoSeed holiday list and generator.
- **Tests.** About 40 or more existing test files touch the engine arithmetic or the marker (the 14 marker files, plus overtime, flex and supplement tests). Two goldens are re-captured and PIN-1 is widened, and QUAL-284 needs new Docker facts.

This is one large sprint at the very least, and QUAL-284 first plus a full re-pin makes it the heaviest since S145. The F1 retirement and the monthly core are independent enough to separate into waves if the Orchestrator wants a staging cut.

Key paths, all under `C:\Users\b200895\source\repos\StatsTid`:
- `src\RuleEngine\StatsTid.RuleEngine.Api\Rules\WeeklyTimelineCore.cs`
- `src\RuleEngine\StatsTid.RuleEngine.Api\Rules\RuleRegistry.cs`
- `src\Integrations\StatsTid.Integrations.Payroll\Services\PeriodCalculationService.cs`
- `src\Backend\StatsTid.Backend.Api\Endpoints\SkemaEndpoints.cs`
- `src\Backend\StatsTid.Backend.Api\Services\ConsumptionCalculator.cs`
- `tests\StatsTid.Tests.Regression\PayPin\`
