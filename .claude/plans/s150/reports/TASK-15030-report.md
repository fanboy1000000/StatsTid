*Saved verbatim by the Orchestrator on 2026-12-03, from the `rule-engine` agent's final message.*

TASK-15030-REPORT

Branch `worktree-agent-a0bace71e2038bdc9`, two commits on `10964ad6`: **`ae6127fd`** (the change) and **`eb7cfb7a`** (three remarks made exact, comment only). Not merged, not pushed. The same report is in `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15030-report.md`.

## Plain language first

- **The engine now judges a month as a month.** Before, it cut the month into Monday–Sunday weeks, paid overtime above 37 h and 40 h each week, and kept the same hours in flex too. Now:
  - the **norm** is 7.4 h for each working day of the calendar month at the person's fraction, and a public holiday on a weekday (søgnehelligdag) lowers it;
  - **every hour above the norm is flex**, hour for hour, for every agreement (HK, PROSA, AC and AC's research and teaching variants);
  - **no overtime, merarbejde or supplement line is produced any more.** Ordered hours earn nothing extra until stage 2 records who ordered what; that is a named interim limit.
- **A day of paid absence is credited what the day was worth, never more:** 0 on a holiday; at an institution with office hours, that weekday's window × the fraction; otherwise § 7 nr. 2. The pay line and the flex credit read the same figure, so payroll pays what flex credits.
- **A paid customary day given to everyone** is credited automatically, as the day's first claim on its hours. An on-request custom and a closure day credit nothing. On an empty closure day the norm still counts, so the employee sees the debit.
- **A day off the flex scheme** keeps its pay lines and adds nothing to flex.
- **The marker is `monthly-norm-v1`.** A month recorded under the weekly arithmetic is refused on replay by name, instead of being recomputed silently.
- **ADR-043's worked example now comes out right.** An HK full-timer in June 2025 who worked 154.00 h against a norm of 148.00 h closes **+6.00 h**, with no overtime line. Before, the engine said norm 155.40 h and flex −1.40 h, plus 6 h of weekly overtime.
- **Payroll does not send customs or membership yet** (R-D43: TASK-15043 does, in W2c). Until it does, payroll's unchanged request reads as "no customary day; everyone on the scheme".

## First action
- Worktree HEAD at start: **`5b557e1e`**, behind local master.
- `git merge --ff-only master` → **`10964ad6`**, which is later than `d4f4a50b` and holds all of W2a.

## What changed (new-side lines at `eb7cfb7a`)

Paths are under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a0bace71e2038bdc9\`.

| File | Change |
|---|---|
| `src\RuleEngine\StatsTid.RuleEngine.Api\Rules\WeeklyTimelineCore.cs` | The monthly core: new members (`:34-97`), class remark (`:116-166`), marker (`:206-220`), empty overtime row (`:229-242`), per-day flex (`:323-421`), fraction bound and customs in `Timeline.Create` (`:480-514`) |
| `src\RuleEngine\StatsTid.RuleEngine.Api\Rules\AbsenceRule.cs` | Day inputs, per-day allocation, the configured route's customs (`:36-54`, `:97-298`) |
| `src\RuleEngine\StatsTid.RuleEngine.Api\Rules\RuleRegistry.cs` | Membership and customs passed through (`:519-536`); absence route fraction bound and customs (`:372-408`); remarks |
| `src\RuleEngine\StatsTid.RuleEngine.Api\Rules\SupplementRule.cs` | No lines; `CalculateSupplements` deleted (`:6-47`) |
| `src\RuleEngine\StatsTid.RuleEngine.Api\Rules\OvertimeRule.cs` | `SettleWeek` deleted; `RuleId` and a true remark kept (whole file) |
| `src\RuleEngine\StatsTid.RuleEngine.Api\Contracts\EvaluateTimelineRequest.cs` | `CustomaryDays`; `TimelinePieceRequest.OnFlexScheme` |
| `src\RuleEngine\StatsTid.RuleEngine.Api\Contracts\EvaluateAbsenceRequest.cs` | `CustomaryDays` |
| `src\RuleEngine\StatsTid.RuleEngine.Api\Program.cs` | Absence route passes customs (`:70`); timeline route answers `AgreementConfigRefusedException` (`:130-135`); remarks |
| `src\SharedKernel\StatsTid.SharedKernel\Calendar\CustomaryDayHours.cs` | New file: R-D46's function, the one file R-D46 authorises |
| `src\SharedKernel\StatsTid.SharedKernel\Calendar\DayAllocation.cs` | `:36`, `:88`, comment only |
| `src\SharedKernel\StatsTid.SharedKernel\Models\TimelineEvaluationResponse.cs` | `:9`, `:13`, remarks only |
| `src\SharedKernel\StatsTid.SharedKernel\Models\AgreementRuleConfig.cs` | `:90-91`, comment only (R-D44) |

No test file and nothing under `docs/` was touched.

## The core as built

The core is rewritten in place. The class keeps the name `WeeklyTimelineCore`, because tests and `RuleRegistry` call `WeeklyTimelineCore.Evaluate` and `.EvaluationModel`. Its norm row is still S145's weekly report, which TASK-15073 replaces in W3. With the hint followed, every existing construction compiles: there are 0 compile errors in all test projects.

```csharp
// WeeklyTimelineCore.cs
public sealed record ResolvedPiece(DateOnly From, DateOnly To, decimal PartTimeFraction, AgreementRuleConfig Config)
{ public bool OnFlexScheme { get; init; } = true; }                                                     // :41
public sealed record TimelineCoreInput(string EmployeeId, DateOnly PeriodStart, DateOnly PeriodEnd, DateOnly? SettlementCutoff,
    IReadOnlyList<ResolvedPiece> Pieces, IReadOnlyList<TimeEntry> Entries, IReadOnlyList<AbsenceEntry> Absences,
    decimal PreviousFlexBalance, TimelineNormMode? ForcedNormMode = null, string NormRuleId = NormCheckRule.RuleId)
{ public IReadOnlyList<FrozenCustomaryDay>? CustomaryDays { get; init; } }                               // :67
public sealed record FlexDay(DateOnly Day, bool OnFlexScheme, decimal Norm, decimal Worked, decimal Credits, decimal Reduction); // :77
public sealed record TimelineCoreResult(CalculationResult Overtime, CalculationResult Norm, FlexBalanceResult Flex,
    CalculationLineItem? FlexPayout, IReadOnlyList<ClippedAbsence> ClippedAbsences, IReadOnlyList<FlexDay> FlexDays); // :91
public const string EvaluationModel = "monthly-norm-v1";                                                  // :220
public static TimelineCoreResult Evaluate(TimelineCoreInput input);                                       // :222

// AbsenceRule.cs
public static CalculationResult Evaluate(EmploymentProfile profile, IReadOnlyList<AbsenceEntry> absences, DateOnly periodStart,
    DateOnly periodEnd, AgreementRuleConfig config, IReadOnlyList<TimeEntry> entries,
    IReadOnlyList<FrozenCustomaryDay>? customaryDays = null);                                             // :109
internal readonly record struct DayInputs(decimal Planned, decimal Worked, decimal PartTimeFraction, decimal CustomHours); // :143
internal sealed record DayAllocated(IReadOnlyList<AllocatedAbsence> Rows, decimal CustomCredited);       // :149
internal static DayInputs DayInputsFor(DateOnly day, AgreementRuleConfig config, decimal partTimeFraction, decimal worked, FrozenCustomaryDay? custom); // :187
internal static IReadOnlyDictionary<DateOnly, FrozenCustomaryDay> CustomsByDate(IReadOnlyList<FrozenCustomaryDay>? customaryDays); // :248
internal static DayAllocated AllocateDay(IReadOnlyList<AbsenceEntry> dayAbsences, DayInputs inputs);    // :266
// AllocateByDay(absences, Func<DateOnly, DayInputs>) and AllocatedAbsence keep their signatures.

// RuleRegistry.cs
public CalculationResult EvaluateAbsenceRule(EmploymentProfile profile, IReadOnlyList<AbsenceEntry> absences, DateOnly periodStart,
    DateOnly periodEnd, AgreementRuleConfig? config, IReadOnlyList<TimeEntry>? entries,
    IReadOnlyList<FrozenCustomaryDay>? customaryDays = null);                                             // :385

// SharedKernel/Calendar/CustomaryDayHours.cs (new)
public static decimal CustomaryDayHours.ForDay(DateOnly day, string part, TimeOnly? partFromTime, decimal? partHours,
    decimal weeklyHours, decimal partTimeFraction, string? paidAbsenceCreditBasis, IReadOnlyList<OfficeHoursWindow>? officeHours); // :66
```
- **Removed:** `OvertimeRule.SettleWeek` and `SupplementRule.CalculateSupplements`.
- **Kept:** `OvertimeRule.RuleId`, `SupplementRule.Evaluate` (same signature, no lines) and `SupplementRule.CalculateOverlapHours` (tests call it).

**For TASK-15031:**
- `FlexDays` holds one entry per evaluated day in the period, in date order, on the scheme or off it.
- **Each day's figures:**
  - `Credits` = the custom's credited hours plus the allocated paid-absence hours;
  - `Reduction` = allocated unpaid leave;
  - `Norm` = `MonthNorm.ForDay`;
  - `Worked` = the day's entries, unrounded.
- A day's flex is `Worked + Credits − (Norm − Reduction)`.
- The one `MaxFlexBalance` read left is `WeeklyTimelineCore.cs:414`, where the core calls `Settle`.

**New request members (for TASK-15043), all optional:**

| Route | Member | Type | JSON | Null or absent means |
|---|---|---|---|---|
| evaluate-timeline | `EvaluateTimelineRequest.CustomaryDays` | `List<FrozenCustomaryDay>?` | `customaryDays` | no customary day |
| evaluate-timeline, per piece | `TimelinePieceRequest.OnFlexScheme` | `bool?` | `onFlexScheme` | on the scheme |
| evaluate-absence | `EvaluateAbsenceRequest.CustomaryDays` | `List<FrozenCustomaryDay>?` | `customaryDays` | no customary day |

- Each entry is the existing frozen record: `{date, kind, part, partFromTime?, partHours?, paidMode?}`. The record marks `date`, `kind` and `part` as required.
- There is one flat list per request. Payroll concatenates its runs' `FrozenConfigRun.CustomaryDays` and takes `onFlexScheme` from `FrozenPiece.OnFlexScheme`.

**Where the sums are formed:** `EvaluateFlex` (`WeeklyTimelineCore.cs:326-421`) makes one pass over the evaluated days in the period.
- **Norm:** `MonthNorm.ForDay(day, piece.Config.WeeklyNormHours, piece.PartTimeFraction)`, for every norm model, `ANNUAL_ACTIVITY` included.
- **Worked:** `timeline.HoursOn(day)`.
- **Credits and the reduction:** `AbsenceRule.AllocateDay(…, AbsenceRule.DayInputsFor(…))`, only on days that hold an absence or a custom.
- **Totals:** only on-scheme days are summed (`:397-403`). Then `FlexBalanceRule.Settle` runs on the period's last evaluated day, as today (`:407-414`). `FlexBalanceRule.cs` is not edited.

**What the legacy routes now run** (all on the same core):
- `OVERTIME_CALC`: the empty overtime row.
- `NORM_CHECK_*`: the unchanged norm row.
- `SUPPLEMENT_CALC`: no lines.
- `evaluate-flex`: flex for one piece, on the scheme, with no custom.
- The configured `evaluate-absence`: planned hours plus customs.

## Planned hours and where the inputs are read
- **Both readers are wired** through `AbsenceRule.DayInputsFor` (`AbsenceRule.cs:187-207`), which calls `PlannedHours.ForDay(day, config.WeeklyNormHours, fraction, basis, config.OfficeHours)`. The core's flex credit and `ABSENCE_CALC` both call it. The allocation order, its rounding, the clipped list and the 0-hour default are unchanged.
- **Timeline:** the basis, the windows and the weekly hours come only from the day's own `piece.Config`, and the fraction only from `piece.PartTimeFraction`. The custom is looked up by date in the request's list.
- **Absence route:** it has no piece. It reads the request's `Config` and `Profile.PartTimeFraction`, which payroll builds from the frozen piece and run.
- **The freeze is already in place**, so provisional item 14's default replays from the manifest alone.

## The custom
- **Which customs credit:** `AbsenceRule.CustomHours` (`:209-241`) decides by kind and paid mode.
  - Only a `PAID_DAY_OFF` with `GIVEN_TO_ALL` is credited.
  - `ON_REQUEST` gives 0 (cut 3, R7). M-43 bites at this line.
  - A `CLOSURE_DAY` gives 0 (RQ-h).
  - Any other pair is refused by name.
- **How much:** R-D46 Ruling 1, built in `CustomaryDayHours.ForDay`, labelled provisional item 15.
  1. A weekend day or a holiday is worth 0 first, and nothing is refused.
  2. `WHOLE_DAY` is the day's planned hours.
  3. `HOURS` is `round(hours × fraction, 2)`, half to even.
  4. `FROM_TIME` is the window minutes after the clock time, × fraction ÷ 60, rounded once. The window is read whatever the basis, and the time is clamped to the window. A working weekday with no window is refused by name.
- **The custom goes first:** it is passed as `DayAllocation.Allocate`'s `customCredit` (`AbsenceRule.cs:276`). Rows it displaces get no `ABSENCE_CALC` line and are named in `ClippedAbsences`. Its hours count in `AbsenceNormCredits` and `FlexDay.Credits`.

## Membership
- Each piece carries one value, applied to each of its days.
- An off-scheme day's norm, worked hours, credits and reduction stay out of the flex totals. They are still recorded in `FlexDays` with `OnFlexScheme = false`.
- Its `NORMAL_HOURS` and `ABSENCE_CALC` lines are unchanged. Its clipped rows are still named, because a row with no pay line must be named (REF:136).

## `OVERTIME_CALC`, `SUPPLEMENT_CALC`, the three rows, the marker
- `OVERTIME_CALC` answers `Success` with an empty `LineItems` for every agreement (`:234-240`). The threshold reads are gone.
- `SUPPLEMENT_CALC` answers success with no lines.
- The three rows keep their order (`Program.cs:144-158`).
- The marker stays where it was, `monthly-norm-v1` at `WeeklyTimelineCore.cs:220`, with a v1 paragraph (`:206-218`).

## The loader
- **Fraction:**
  - **Timeline route:** the existing check fires first (`RuleRegistry.cs:499-500`).
  - **The core** now applies the same check to every route that reaches it (`WeeklyTimelineCore.cs:484-485`), with the sentence "A piece's PartTimeFraction must be greater than 0 and at most 1."
    - On `evaluate` that sentence becomes the failed result's message.
    - On `evaluate-flex` the route answers with its existing fixed 400, "Flex balance evaluation failed".
  - **Absence route, configured path** (`RuleRegistry.cs:405-406`): "The profile's PartTimeFraction must be greater than 0 and at most 1."
- **Empty basis:** `"" → null` (`AbsenceRule.cs:194`). Any other value goes through, so `PlannedHours` refuses `"FOO"`.
- **Refusals from the day functions:** a narrow `catch (ArgumentException)` around each of the two calls rethrows `AgreementConfigRefusedException` with a fixed sentence. The timeline route gains a catch for it (`Program.cs:130-135`); the absence and flex routes already had one. All three answer 400, never 500.
- **The sentences:**
  1. "The agreement configuration's PaidAbsenceCreditBasis must be PARAGRAPH_7_NR_2, OFFICE_HOURS or none, and each office-hours window must start and end on whole minutes and end after it starts."
  2. "A customary day from a clock time needs a well-formed office-hours window on its weekday."
  3. "A customary day needs a part of WHOLE_DAY, FROM_TIME with a clock time on a whole minute, or HOURS with hours of at least 0."
  4. "A customary day needs Kind PAID_DAY_OFF with PaidMode GIVEN_TO_ALL or ON_REQUEST, or Kind CLOSURE_DAY."
  5. "CustomaryDays may not contain null or two entries for one day."
  6. "Customary days are read only with an agreement configuration and time entries."

## `IsHoliday` (measured, calendar unchanged)
- **Calls per employee-month (timeline):**
  - one per evaluated weekday;
  - plus one per day that holds an absence or a custom;
  - plus one or two per credited custom.
  - That gives **22** for a plain June 2026 and **27** with 2 absence days and 1 whole custom.
- **Method:** a Release scratch program, `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\perf15030\Program.cs`. It timed 5,000,000 `IsHoliday` calls, and took the best of 5 runs of 10,000 core evaluations.
- **Results:**

| | Plain month | Typical month |
|---|---|---|
| Core, per employee-month | 11.2 µs | 14.9 µs |
| Core, per 10,000 | 112 ms | 149 ms |
| `IsHoliday` share | about 45 %: ≈5.3 µs, ≈53 ms per 10,000 | about 45 %: ≈6.5 µs, ≈65 ms per 10,000 |
| `IsHoliday` garbage per 10,000 | about 140 MB | about 170 MB |

- **One call** costs **242 ns** and allocates **640 B**; a precomputed lookup costs 4.2 ns.
- **Verdict:** measurable. It is about half the core's time and most of its allocations, but small against one HTTP round trip per month. It is a candidate for the performance register.

## Censuses
- **Marker:** 25 lines in 16 files at base.
  - Under `src`, 2, both mine. After the change, only the v1 history paragraph remains (`WeeklyTimelineCore.cs:208`).
  - Under `tests`, 23 lines in 14 files, all TASK-15030-T's.
- **Thresholds:** 2 at base, **0** now.
- **`max_flex_balance` in the engine:** 7. Six are in `FlexBalanceRule.cs` (TASK-15031's), and exactly one read remains, `WeeklyTimelineCore.cs:414`.
- **Remarks outside my files:** 20 hits at base, 19 now.
  - **Mine, 1:** `AgreementRuleConfig.cs:90`, rewritten.
  - **Still true:**
    - `PlanInputs.cs:201` and `:269`: payroll does not send these until TASK-15043;
    - `PeriodCalculationService.cs:1587`: still accurate;
    - `AgreementConfigRepository.cs:734`, the `NormModel` half.
  - **Made false by this change, 15:**
    - `DailyNormCalculator.cs:35`, `:197`;
    - `AgreementConfigRepository.cs:734` (the `HasOvertime`/`HasMerarbejde` half);
    - `HrBackdateWorklistRepository.cs:64`, `:162`, `:1454`;
    - `PeriodCalculationService.cs:40`, `:701`, `:879`, `:1648`, `:5102`, `:5419`;
    - `WeeklyContext.cs:4`, `:20`;
    - `PlanInputs.cs:45`;
    - `SplitBehavior.cs:32`.
    - These are listed again under "Found, not fixed".

## Failing tests (for TASK-15030-T): every one explained
**Unit, 27 of 2114:**
- **Marker, 2:**
  - `EvaluationModelMarkerTests.Timeline_EvaluationModel_IsWeeklyTimelineV4`
  - `RestPeriodNotCheckedTests.ReplayMarker_IsWeeklyTimelineV4_RestCheckMovedNone`
- **Supplement lines, 8, all in `SupplementRuleTests`:**
  - `HK_EveningWork_ReturnsEveningSupplement`, `HK_HolidayWork_ReturnsHolidaySupplement`, `HK_NightWork_ReturnsNightSupplement`
  - `HK_SaturdayWork_ReturnsWeekendSupplement_AtSaturdayRate`, `HK_StoreBededag2023_UnderOK24Config_EarnsHolidaySupplement`, `HK_SundayWork_ReturnsWeekendSupplement_AtSundayRate`
  - `Holiday_TakesPrecedence_OverWeekend`, `PROSA_EveningWork_SameAsHK`
- **Overtime or merarbejde lines, 17:**
  - `OvertimeRuleTests`: `AC_ExcessHours_ProducesMerarbejde_NotOvertime`, `HK_38Hours_ProducesOvertime50Only`, `HK_42Hours_ProducesOvertime50_And_Overtime100`, `PartTime50_ProRatedThresholds`, `PROSA_Overtime_SameAsHK`
  - `WeeklyTimelineCoreTests`: `Core_ClosingWeek_SettledByOctober_Dated4Oct_SeptemberPaysNothing`, `Core_Leaver_LastDayTue29Sep_Pays120And200_Dated29Sep`, `Core_MidWeekFractionChange_Wed16Sep_Norm3280_Thr3547_HK267And453_AC720`, `Core_OkBoundaryWeek_SyntheticOk26_PerDayConfig_Norm3640_Overtime50_360`, `Core_OpeningWeekFractionChange_Tue1Sep_AC_Merarbejde860`, `Core_OpeningWeekFractionChange_Tue1Sep_Norm3140_Thr3396_HK256And604`, `Core_Starter_Thu3Sep_OpeningWeekNormOnlyEmployedDays_1480`, `Core_StatedTail_Week14To20At8h_PaysOvertime50_300_DatedSunday20Sep_Only`, `Core_TailCrossing_OctoberPays300_Dated4Oct`. Each fails at its first overtime assertion, so the later assertions in these facts have not run.
  - `LegacyDispatchOnCoreTests`: `Legacy_Evaluate_OvertimeCalc_NonAlignedSeptember_ClosingPartialWeekSettledOnPeriodEnd_Dated30Sep`, `Legacy_Evaluate_OvertimeCalc_NonAlignedSeptember_OpeningPartialWeekNorm2960`
  - `WeeklyPipelineOnCoreTests`: `Orchestrator_WeeklyPipeline_MondayToSundayCall_SameHours_DatedSunday`

**Regression `Category!=Docker`, 7 of 186:**
- `OkVersionRuntimeRegressionTests.PayrollRetroactive_OkTransitionDateSplitsPeriod`
- `RegressionTests`:
  - `AC_NeverProducesOvertime` (it asserts that a MERARBEJDE line exists)
  - `HK_ProducesOvertime_NotMerarbejde`
  - `PayrollChain_ACEmployee_ProducesMerarbejde_NoOvertime`
  - `PayrollChain_HKEmployee_ProducesOvertime_WithSupplements`
  - `PayrollChain_TraceabilityProof_EveryLineItemHasRuleId` ("got 2: NORM_CHECK_37H, ABSENCE_CALC")
  - `RetroactiveCorrection_UpdatesCalculation`

**Untouched by this change:**
- No local fact failed because of holidays, planned hours or the loader.
- `ScreenParityTests` and `DayAllocationCaseTableTests` stay green, unedited.
- The Docker facts are CI-pending, and PIN-1 is red by design.

## Measured
- **Spec values:** a scratch program checked 81 hand-worked values through the public entry points, and **all 81 pass**: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\check15030\Program.cs`. They cover:
  - June 2025: 148.00 / 154.00 / +6.00, no overtime line (the norm row still reads 155.40);
  - AC: no merarbejde; `SUPPLEMENT_CALC` and the legacy `OVERTIME_CALC` empty;
  - the custom first: a vacation on a whole custom clipped to 0 with no line; custom credit 4.40 with 3 h worked; 0 with +0.60 when 8 h worked;
  - every R-D46 value: 2.40/0.00; 1.85/−0.85; 1.62/−2.08; 4.00/−3.40; 2.00/−1.70; basis null 4.00; round once 1.83; clamp 8.00; from 16:00, 0/−7.40; no window refused; Good Friday and Saturday 0, not refused;
  - `ON_REQUEST`: 0 credited, the vacation 7.40 with its line;
  - closure day: −7.40;
  - planned hours: a sick day on 6 April 2026 → norm 0, credit 0, clipped, no line; an office-hours Monday 6.00 and −1.40; a half-timer 3.75;
  - off-scheme: +9.00 with 22 `NORMAL_HOURS` lines, and an off day's sick line of 7.40 that changes no flex figure;
  - AC_RESEARCH: closing 0.00;
  - every loader sentence;
  - June 2026: 162.80;
  - determinism: the same input gives the same output.
- **Build time:** 2 min for the first build, 1 min 15 s for the final no-incremental build.

## Brief contradictions
Every code claim I relied on held at `10964ad6`. Three precision notes:
1. **Contract 9** speaks of the request's "piece". The absence route has no piece: it reads the request's `Config` and `Profile.PartTimeFraction`, which payroll builds from the frozen piece.
2. **Contract 8** asks for each route's own sentence. `evaluate-flex` already answers every timeline-input refusal with its fixed "Flex balance evaluation failed", and I kept that.
3. **Contract 1.3** says "`OvertimeRule.cs` stays", and the file stays. ADR-043's retirement table retires `OvertimeRule.cs:33-95` (`SettleWeek`) in stage 1, so I removed that method (see Declared deviations, item 2).

## Declared deviations (dispatch rulings as built)
- **R-D43:** the new members are optional; payroll's send is TASK-15043's.
- **R-D44:** `AgreementRuleConfig.cs:90-91` is changed in comment only. It names the two settings read for pay, `OfficeHours` and `PaidAbsenceCreditBasis`.
- **R-D46:** the function is built as ruled, in one new Calendar file. `DayAllocation.cs:88` (and `:36`) are changed in comment only.
- **Other deviations:**
  1. **Customs are one flat list per request**, not one per piece (contract 3's hint). It is the same shape on both routes and is looked up by date, as entries and absences are.
  2. **`SettleWeek` is deleted.** Nothing calls it, ADR-043 retires it in stage 1, and stage 2's flat +50 % will not reuse the 37/40 tiers.
  3. **`CalculateSupplements` is deleted** (the brief allowed either). `CalculateOverlapHours` is kept, with its reason in the class remark.
  4. **The day-function refusals use `AgreementConfigRefusedException`**, because one helper serves both routes. The timeline route gains a catch, and the exception's remark is widened.
  5. **Validation added at the request boundary:** a null entry or two entries for one date, an unknown kind or mode, a part without its time or hours, and customs sent on the stored absence path. Each is refused by name.
  6. **The fraction bound is also in the core**, so every route that reaches `MonthNorm` or `PlannedHours` is covered.

## Not built / not checked
- **TASK-15031's.** Caps, forfeiture, exits, stretches and the off-scheme state are not built. Until then:
  - the month still clamps at `MaxFlexBalance` and may write `FLEX_PAYOUT`;
  - a period whose last evaluated day is off the scheme still settles on that day;
  - an all-off month closes at its opening balance, clamped.
- **TASK-15043's:** payroll sending customs and membership.
- **TASK-15073's:** the norm row still reports the norm without holidays, so in June 2025 it shows 155.40 against flex's 148.00.
- **TASK-15050's and TASK-15051's:** the screen, and RQ-f/RQ-g checks at save.
- **Not built by choice:**
  - no separate per-day "custom credited" figure;
  - no SharedKernel constants for the customs vocabulary;
  - no up-front validation of the basis, windows or customs: each is refused only on a day that reads it.
- **Not run:** the Docker suites; PIN-1; M-43 and the `L-n` mutations, which are TASK-15030-T's.

## Found, not fixed
1. **The screen and the payslip now disagree on a weekday søgnehelligdag.** The Skema screen's norm still subtracts no holiday; the payslip's flex now does. The remarks at `src\Backend\StatsTid.Backend.Api\Services\DailyNormCalculator.cs:35` and `:197` say they "agree to the cent", which is now false. TASK-15050 moves the screen.
2. **The old weekly-settlement machinery (F1) no longer has a reason in the engine.** The engine now reads no context day and settles no week. Payroll still runs the context-day reads, the prior-month approval wait, the mid-week refusal (QUAL-209) and the `PRIOR_MONTH_REOPENED` worklist rows. ADR-043 retires all of these in stage 1. Until then:
   - a `PRIOR_MONTH_REOPENED` row flags a dependency that no longer exists (it does not block);
   - the mid-week refusal still refuses months the monthly core could evaluate.
   - **Remarks made false, all under `src\`:**
     - `Integrations\StatsTid.Integrations.Payroll\Services\PeriodCalculationService.cs:40-43`, `:701`, `:879-882`, `:1648-1653`, `:5102`, `:5419`;
     - `Infrastructure\StatsTid.Infrastructure\HrBackdateWorklistRepository.cs:64`, `:162`, `:693`, `:717`, `:1454`;
     - `Integrations\StatsTid.Integrations.Payroll\Services\IPriorPeriodApprovalReader.cs:11`;
     - `Integrations\StatsTid.Integrations.Payroll\Services\RetroactiveCorrectionService.cs:645`, `:677`;
     - `Backend\StatsTid.Backend.Api\Endpoints\ApprovalEndpoints.cs:2158`;
     - `SharedKernel\StatsTid.SharedKernel\Calendar\WeeklyContext.cs:4-20` (TASK-15076's file);
     - `SharedKernel\StatsTid.SharedKernel\Segmentation\PlanInputs.cs:45`;
     - `SharedKernel\StatsTid.SharedKernel\Segmentation\SplitBehavior.cs:32`.
3. **`src\Infrastructure\StatsTid.Infrastructure\AgreementConfigRepository.cs:734`:** the Monday-only reason given for `HasOvertime` and `HasMerarbejde` is now false, because the engine reads neither.
4. **A clock-time custom on a weekday with no office-hours window will refuse the month** once TASK-15043 sends customs. The customs editor does not check windows (`src\Backend\StatsTid.Backend.Api\Endpoints\CustomaryDayEndpoints.cs:595-612`), and a later profile edit can remove a window. RQ-g's save check (TASK-15051) should cover both directions.
5. **`IsHoliday`'s per-call rebuild** is measurable (figures above).

## Shortcuts taken
- **`WeeklyTimelineCore.cs:232-233`.**
  - **Limit:** an hour a leader ordered or accepted counts as flex like any other, with no +50 % and no overtime account.
  - **Trigger:** stage 2 records decided hours (ADR-043 D3, D4, D8).
  - **Severity:** Medium.
  - Commented `shortcut(pending)`.
- **`AbsenceRule.cs:273-275`** (the call is at `:276`).
  - **Limit:** working on a paid custom earns no more than an ordinary day.
  - **Trigger:** the expert answers provisional item 15.
  - **Severity:** Low.
  - Commented `shortcut(pending)`.

## Gate results (tip `eb7cfb7a`; the suites ran on `ae6127fd`, and `eb7cfb7a` is comment only)
1. **Build:** no-incremental, `-m:2`, under the lock: **0 errors, 146 warnings**, against a baseline of 146. None is in RuleEngine or SharedKernel, and every test project compiles.
2. **DemoSeed:** 202/202.
3. **Unit:** 2087/2114. **Regression `Category!=Docker`:** 179/186. Both failure sets were identical across two runs and are all explained above. **Lock census:** 21 exclusive and 3 shared (`PayInputsLockCallSiteCensusTests` green, and recounted).
4. **GOLDEN-CHECK** prints nothing.
5. `git diff --stat 10964ad6 HEAD -- tests` prints nothing (`docs` likewise).
6. **Censuses:** classified above.

**Commits:** `ae6127fd` and `eb7cfb7a`. Each message starts `S150 TASK-15030` and ends `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`, the model this agent runs on. The working tree is clean.
