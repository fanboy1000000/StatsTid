TASK-15093-T-REPORT

All five Orchestrator-named gate items are green. Unit 2500, DemoSeed 203, Regression `Category!=Docker` 224, 0 red. The commit is `5e4cc951` on `worktree-agent-a5f2cc7a2dc45069f`, not merged.

## First action
`git -C <worktree> log --oneline -3` printed `80a08bb5` (the Orchestrator's cref fix), `fb443b93` (TASK-15093) and `16a628b5` (the S150 records commit). Every anchor in my files matched TASK-15093's report, and none moved.

## AC-3.8, clause by clause

**Clause 1: the route refuses.** Both facts are in `EngineConfigRequiredTests.cs`.

- **`EvaluateAbsence_RequestWithoutConfig_Still200`** is renamed to **`EvaluateAbsence_RequestWithoutConfigOrEntries_Refused400FixedSentence`** (kind F).
  - Neither member answers 400 with exactly `error` and `success`, `success` false, and `error` S1.
  - A control with config and entries answers 200 with one line of 7.40. By hand: HK OK26, Wednesday 16 September 2026, planned 37.0/5 = 7.40, room 7.40.
  - Red on the parent: the route answers 200.
- **`EvaluateAbsence_RefusalMatrix_EachAnswer400FixedBody`** is a theory with three rows. Together with the fact above it covers all four combinations:

| Request carries | Answer | Kind |
|---|---|---|
| neither (the fact above) | 400, S1 | F |
| customary days alone | 400, S1 | F (the parent gave the old customs sentence) |
| entries without config | 400, S1 | R (kept behaviour) |
| config without entries | 400, "The time entries are required with an agreement configuration." | R (kept behaviour) |

- **Customs facts, both re-pinned on S1 (kind F).**
  - `MonthlyCoreRouteTests.AbsenceRoute_CustomsWithoutConfigAndEntries_Is400` keeps its name, because the name is still true.
  - `MonthlyCoreTests.CustomaryDays_WithoutAConfigAndEntries_AreRefusedByName` is renamed to `CustomaryDays_WithoutAConfigAndEntries_AreRefused`. "ByName" would now be false, since the refusal no longer names customary days.
  - Neither is retired as a duplicate of the reversal: each tests a different layer (route, registry), and each is red under L-7.
- The class headers and remarks at the four anchors are made true. The `M-1`, `M-5` and `M-2` ids in `EvaluateAbsenceAllocationRouteTests` are relabelled `15000-T/M-1`, `M-5` and `M-2`.
- `HalfSentRequest_IsRefused_400FixedSentence` is unchanged and green.

**Clause 3: re-pins, every value by hand.**

The configured `Evaluate` and the core already exist on the parent. So each re-pin is **kind R**: it passes on the parent and is proven red by mutation, not by reverting.

Derivations come from ADR-043 D2 and r3.1 P-1. Planned hours are 37.0 × fraction ÷ 5, which is 7.40 at fraction 1.0 and 3.70 at 0.5. Room is planned minus worked. A line is min(stored, room).

| Fact | Plain | Bound case |
|---|---|---|
| Vacation, ChildSick, ChildSick2, ChildSick3 and SpecialHolidayAllowance, AC OK24, Monday 8 April 2024 | 7.40 each, code, rate 1.0 | 3.00 h worked gives room 4.40, so every line is 4.40. One theory, 5 rows. |
| `Evaluate_StoredHoursBelowTheRoom_AreKept` (new) | 2.00 h stored on an empty day gives min(2.00, 7.40) = 2.00 | none |
| `PartTime_ProRatedAbsenceHours` (0.5, 0-hour vacation) | 3.70 | 1.00 worked gives room 2.70, so 2.70 |
| `AbsenceLine_ForEveryStoredCode_IsTheCodeItself_GoldenLine` (HK OK26, Monday 8 June 2026, 12 codes) | 7.40: a credit code gets min(7.4, 7.40); `CARE_DAY` and `SENIOR_DAY` take the whole room 7.40; `LEAVE_WITHOUT_PAY` gets at most 7.40 − 0 − 0 | new theory `…_WithHoursWorked_IsTheRoomLeft`: 12 rows, all 4.40 (7.40 − 3.00, in each of the three ways in W3c-15) |
| AC chain (`RegressionTests`) | no absences: rule id `ABSENCE_CALC`, no line | none |
| Traceability chain (`RegressionTests`) | Friday vacation with no entry that day: one `VACATION` line of 7.40; distinct rule ids are `ABSENCE_CALC` and `NORM_CHECK_37H` | none |
| `PayrollChain_AbsenceScenarios_AllNewTypesCorrect` (HK OK24, restored under its own name, Mon-Wed, 7.4 h each) | three lines of 7.40, rate 1.0, in order; credit 22.20 | `…_DayBoundCutsTheMondayRow` (new): 3.00 worked Monday gives 4.40, 7.40, 7.40 and credit 19.20 |

**The five sum facts** are re-pinned under their own names through `RuleRegistry.EvaluateFlexBalance`, reading `AbsenceNormCredits` and `NormHours`. The week of 8 April 2024 holds five working days: 5 × 7.40 = 37.00 for a full-timer, 5 × 3.70 = 18.50 for the part-timer.

| Fact | No work | With work |
|---|---|---|
| `NormCreditHours_IncludesVacationAndCareDay` | vacation Monday + care day Tuesday = 14.80 | 3.00 worked Monday: 4.40 + 7.40 = 11.80 |
| `NormCreditHours_ExcludesLeaveWithoutPay` | vacation Monday + unpaid leave Tuesday: credits 7.40, norm 37.00 − 7.40 = 29.60 | 3.00 worked Monday: credits 4.40, norm still 29.60 |
| `NormReduction_FromLeaveWithoutPay` | unpaid leave Monday: norm 29.60 | 3.00 worked: leave takes at most 7.40 − 3.00 − 0 = 4.40, norm 37.00 − 4.40 = 32.60 |
| `PartTime_NormCreditHours_StillSevenPointFourTimesFraction_Unchanged` | 0-hour vacation: credits 3.70, norm 18.50 | 1.00 worked: 3.70 − 1.00 = 2.70 |
| `FullTime_NormCreditHours_Unchanged` | 7.4 h vacation: credits 7.40 | 3.00 worked: 4.40 |

**Clause 2: one arithmetic.** `AbsenceRule_HasOneEvaluate_AndNoStoredHoursSum` (kind F, Unit) uses `BindingFlags.Public | Static | DeclaredOnly`.
- The public statics must equal `DefaultHoursForZeroHourAbsence`, `EffectiveHours`, `Evaluate`, `GrantsNormCredit` and `ReducesNorm`, the list from TASK-15093's report.
- There must be exactly one `Evaluate`, and its parameters must include `AgreementRuleConfig` and `IReadOnlyList<TimeEntry>`.
- Red on the parent: eight methods, with two `Evaluate` and the two sums.

**Standing guard.** `PayrollAbsenceRequestTests` (in `tests/StatsTid.Tests.Unit/Payroll/`) is untouched and green, 6 of 6. It is the proof that payroll's request always carries both members, so no payslip moves.

## W3c-4 table: deleted fact to what replaced it

| TASK-15093's deleted `[A]` fact | Now |
|---|---|
| `Vacation_ProducesVacationTimeType` | re-pinned, same name, plus a row in the bound theory |
| `ChildSick_ProducesCorrectTimeType` | re-pinned, same name, plus a row in the bound theory |
| `Evaluate_ChildSick2_ProducesCorrectTimeType` | re-pinned, same name, plus a row in the bound theory |
| `Evaluate_ChildSick3_ProducesCorrectTimeType` | re-pinned, same name, plus a row in the bound theory |
| `Evaluate_SpecialHolidayAllowance_ProducesCorrectTimeType` | re-pinned, same name, plus a row in the bound theory |
| `PartTime_ProRatedAbsenceHours` | re-pinned, same name; bound case in the same fact |
| `NormCreditHours_IncludesVacationAndCareDay` | re-pinned through the core, same name |
| `NormCreditHours_ExcludesLeaveWithoutPay` | re-pinned through the core, same name |
| `NormReduction_FromLeaveWithoutPay` | re-pinned through the core, same name |
| `PartTime_NormCreditHours_StillSevenPointFourTimesFraction_Unchanged` | re-pinned through the core, same name |
| `FullTime_NormCreditHours_Unchanged` | re-pinned through the core, same name |
| `AbsenceLine_ForEveryStoredCode_IsTheCodeItself_GoldenLine` (12 rows) | back, same name and rows, plus the 12-row bound theory |
| `PayrollChain_AbsenceScenarios_AllNewTypesCorrect` | back, same name, plus the new bound fact |
| AC chain `:299` and `:315` | restored in `PayrollChain_ACEmployee_ProducesNoMerarbejde_NoOvertime` |
| Traceability `:479` and `:488` | restored in `PayrollChain_TraceabilityProof_EveryLineItemHasRuleId` |
| HK chain `:351` | left deleted: no assertion read its result |

Nothing was retired. The "dozen" is 11 tests (22 cases), as ruled.

## Mutations (L-n)

Each was applied to `src` in the worktree, run on the Unit and Regression subsets, then reverted with `git checkout -- src`. None was committed, and `src` shows no diff at the tip.

| L | Change | Red |
|---|---|---|
| L-1 | `AllocateDay` passes worked = 0 | Unit 26: the 12 + 5 bound rows, `PartTime_ProRated`, five sum facts, 3 `MonthlyCoreTests`. Regression 1: `…DayBoundCutsTheMondayRow`. Sample: `PartTime_ProRatedAbsenceHours` expected 2.70, actual 3.70. |
| L-2 | `EffectiveHours` returns `absence.Hours`, so a 0-hour row stays 0 | `PartTime_ProRatedAbsenceHours` and `PartTime_NormCreditHours_…`. Sample: expected 3.70, actual 0. |
| L-3 | line time type fixed to "VACATION" | Unit 34: 11 rows of the golden theory, 11 of the bound theory, 4 `AbsenceRuleTests` facts, 4 `MonthlyCoreTests`. Regression 2: `AbsenceScenarios_AllNewTypesCorrect`, `ARowAllocatedZero_HasNoLine`. Sample: expected "SICK_DAY", actual "VACATION". |
| L-4 | pay line = `row.Stored` | Unit 20: 12 + 5 bound rows plus 3 `MonthlyCoreTests`. Regression 2: `…DayBoundCutsTheMondayRow`, `ConfigAndEntries_LineCarriesTheAllocatedHours`. Sample: expected 4.40, actual 7.4. |
| L-5 | core credit = `row.Stored` | Unit 9: the four credit sum facts and 5 `MonthlyCoreTests`. Regression 2: `…DayBoundCutsTheMondayRow`, `Timeline_NamesTheRowAllocatedZero_InClippedAbsences`. Sample: `NormCreditHours_ExcludesLeaveWithoutPay` expected 4.40, actual 7.4. |
| L-6 | a second public `Evaluate` | the reflection fact only. Sample: actual `[…, "Evaluate", "Evaluate", …]`. |
| L-7 | the neither-member stored-hours branch restored in `EvaluateAbsenceRule` | Unit: `CustomaryDays_…_AreRefused`. Regression 3: the reversed fact, the customs-alone matrix row, `AbsenceRoute_CustomsWithoutConfigAndEntries_Is400`. Sample: expected BadRequest, actual OK. |
| L-8 | row stored = `inputs.Planned` | `Evaluate_StoredHoursBelowTheRoom_AreKept` and 3 `MonthlyCoreTests`. |
| L-9 | core reduction = `row.Stored` | `NormReduction_FromLeaveWithoutPay`. Sample: expected 32.60, actual 29.60. |

Every re-pinned fact is red under at least one of these, and so is every added fact.

## Measured (counts as arithmetic)
- **Build:** 0 errors, 145 warnings on a `--no-incremental` build, the same as the baseline.
- **Unit:** 2458 + 11 restored facts + 12 restored golden rows + 7 added (5 bound-theory rows, `StoredBelowTheRoom`, the reflection fact) + 12 bound rows = **2500**. The 1 baseline red is now green.
- **DemoSeed:** 203.
- **Regression `Category!=Docker`:** 219 + 1 restored + 1 bound fact + 3 matrix rows = **224**. The renames are count-neutral, and the 3 baseline reds are green.
- **GOLDEN-CHECK** (`16a628b5..HEAD`): empty.
- **`git diff --stat 80a08bb5 -- src docker tools frontend docs`:** empty.

## Searches at the tip
- **Narrowed W3c-14** (`GetNormCreditHours|GetNormReductionHours|RequestWithoutConfig_Still200`, in `src` and `tests`): empty.
- **RETIRE-CHECK:** prints only the allow-list files (`LocalAgreementProfileMigrator`, `EndExclusiveMigrationTests`, `LegacyProfileSchema`, `ProfileMigrationTests`, the two retired-member test files, the two PreWaveOne JSON fixtures).
- **BLOCK-CHECK:** prints only `BackdateWorklistS144SchemaTests.cs:66`.
- **C1** (`AbsenceRule.Evaluate(` etc. in `tests`): 9 hits. All are the configured overload: 4 in `RegressionTests` (the AC and traceability chains plus the two new facts), 1 helper in `AbsenceRuleTests`, 1 in `AbsenceClassificationTests`, and the three unchanged ones (`DayAllocationCaseTableTests:284`, `ScreenParityTests:403` and `:453`). No sum calls remain.
- **C2** (route pins in `Hosting` and `Unit/Rules`): every hit is a route call or a remark that is true now. The three unrelated `Still200` facts keep their names.

## Test remarks made true
- `EngineConfigRequiredTests.cs`: the class header and the reversed fact's docstring, rewritten whole.
- `EvaluateAbsenceAllocationRouteTests.cs`: the header remark.
- `MonthlyCoreRouteTests.cs` and `MonthlyCoreTests.Customs.cs`: both docstrings.
- `RegressionTests.cs` `:295`, `:411-414`, `:431` and `:469`: true again once the absence legs came back.
- `EmploymentWindowPayrollTests.cs:649`: the stub remark.
- `ChildSickCallHomePayrollTests.cs:28`: now cites `AbsenceRule.Evaluate` by name.
- All unused helpers are used again, so none was deleted.

## Brief contradictions
- The brief calls the re-pins kind F. They are kind R, because the configured overload and the core exist on the parent and every plain and bound value passes there. I labelled them R, proven red by the L mutations.
- The brief's L-2, "a 0-hour row defaults at fraction 1.0", is an equivalent mutant. A 0-hour row read at fraction 1.0 gives 7.40, which the day bound caps to 3.70, the same as the correct value. I used "a 0-hour row is paid as 0" instead.

## Declared deviations
- Two renames, old to new:
  - `EvaluateAbsence_RequestWithoutConfig_Still200` → `EvaluateAbsence_RequestWithoutConfigOrEntries_Refused400FixedSentence`.
  - `CustomaryDays_WithoutAConfigAndEntries_AreRefusedByName` → `CustomaryDays_WithoutAConfigAndEntries_AreRefused`.
- Mutations ran in the worktree's `src` and were reverted, as R-D113 rules. They did not use a detached worktree.

## Not built / not checked
- Docker and Smoke are unrun and none was edited. Every fact I touched is non-Docker and was seen red and green locally.
- Vitest is untouched and unrun.
- I did not re-run the HK chain's `:351` absence call, for the reason in the table above.

## Found, not fixed
Nothing new. The TASK-15093 report's three items are closed: the cref is fixed by the Orchestrator, and `ChildSickCallHome…:28` and `EmploymentWindow…:649` are mine and done.

## Shortcuts taken
None.

Report scratch copy: `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\` holds the mutation logs (`mut-L<n>-unit.log` and `-reg.log`) and the gate logs (`t-*.log`).
