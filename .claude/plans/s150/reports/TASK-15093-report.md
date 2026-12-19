TASK-15093-REPORT

## In plain words

The rule engine had two ways to count absence hours.
- **The real one:** each absence is capped by what its day was worth, meaning the day's planned hours minus the hours worked (ADR-043 D2, the QUAL-284 fix).
- **An older one:** it paid each absence at the hours someone had stored, with no cap. Only the Orchestrator's weekly pipeline used it, and TASK-15074 removed that pipeline.

The owner ruled the older way removed (R-D92). It is gone:
- The engine's absence route now refuses a request that has no agreement configuration or no time entries. It uses the same fixed sentence its sibling routes already give for a missing configuration.
- The uncapped function and the two helper sums that used the same uncapped arithmetic are deleted (W3c-2).
- The engine now has one absence arithmetic. No payslip changes, because payroll always sends both inputs. The evaluation-model marker does not move.

## First action

- HEAD was **`5b557e1e`** (origin's last pushed master, the S150 harness finding), with no commits of its own on the branch. I ran `git reset --hard 16a628b5`. No fetch, pull or merge.
- **Tip:** `fb443b93` "S150 TASK-15093: one absence arithmetic (R-D92, R-D98)", on branch `worktree-agent-a5f2cc7a2dc45069f`. Not merged.
- **Re-anchoring, brief (`162d2c76`) → base (`16a628b5`):** no anchor in my files moved. TASK-15074 rewrote its remarks within the same line counts.
  - `AbsenceRule.cs`: `:18-19`, `:44-46`, `:75-92`, `:94-136`, `:269`, `:273-275`, `:327-342`, `:344-359` — all unchanged.
  - `RuleRegistry.cs`: `:15`, `:219`, `:369-384`, `:394-400`, `:404`, `:408`, `:594-603`, `:605-611`, `:612-620`, `:712-723` — all unchanged.
  - `Program.cs`: `:30-52`, `:54-78`, `:56-59`, `:72-75` — unchanged.
  - `EvaluateAbsenceRequest.cs`: `:13-21`, `:24-27`, `:30-36` — unchanged.
  - Payroll: `:4911-4913`, `:5162`, `:5165`, `:5167`, `:5175-5184`, `:5187` — unchanged.
  - Tests: `EngineConfigRequiredTests.cs:226-250`, `MonthlyCoreRouteTests.cs:242-259`, `MonthlyCoreTests.Customs.cs:455-468`, `RegressionTests.cs:299/315/351/365-404/479/488/517` — unchanged.
  - One small offset: R-D112 cites `RuleRegistry.cs:377-378`; at base TASK-15074's phrase spans `:376-378`.
  - `WeeklyCalculationPipeline.cs` (`:92`, `:135-141`, `:231`) was deleted by TASK-15074.

## What changed (base line ranges)

- **`src/RuleEngine/StatsTid.RuleEngine.Api/Rules/AbsenceRule.cs`**
  - `:18-19`: the sentence naming the sums is deleted, as W3c-2 says.
  - `:41-46`: the paragraph about the four-argument overload is rewritten.
  - `:75-92`: the four-argument `Evaluate` is deleted.
  - `:327-359`: `GetNormCreditHours` and `GetNormReductionHours` are deleted.
- **`.../Rules/RuleRegistry.cs`**
  - `:376-384`: the `EvaluateAbsenceRule` summary and its exception list are rewritten.
  - `:394-400`: the branch for "neither configuration nor entries" is deleted.
  - `:597-599`: the "one exception" clause is deleted.
  - `:716`: "customary days sent without a config" is deleted.
- **`.../Contracts/EvaluateAbsenceRequest.cs`**: remark lines only, `:17-20` and `:25-26`. Member types are unchanged, as W3c-8 says.
- **`.../Program.cs:57-58`**: comment lines only (W3c-3; the diff hunk is `-57,2 +57,2`).

## The refusal as built

The route answers **400** with `{ "success": false, "error": "<sentence>" }`. There is no problem type and no reason code.

| Input | Sentence |
|---|---|
| Neither member | "An agreement configuration is required." |
| Customary days only | "An agreement configuration is required." |
| Entries without a configuration | "An agreement configuration is required." (as before) |
| A configuration without entries | "The time entries are required with an agreement configuration." (as before) |

- The sentence "Customary days are read only with…" can no longer be produced.
- The parameters stay nullable, so the refusal is the route's fixed sentence and not a JSON binder error.

## The callers (at base)

- **The deleted overload:** one production caller, `RuleRegistry.cs:399`, which is deleted. Its test callers are the 17 lines the build showed no longer compile (listed below).
- **Three more `AbsenceRule.Evaluate(` calls in tests** were not in the brief's list: `DayAllocationCaseTableTests.cs:284`, `ScreenParityTests.cs:403` and `:453`. All three pass a configuration and entries, so they compile and pass unchanged.
- **The route:** its only production caller is payroll, at `PeriodCalculationService.cs:5187`.
  - `CallAbsenceRuleAsync` (`:5162`) takes `AgreementRuleConfig config` (`:5165`) and `IReadOnlyList<TimeEntry> entries` (`:5167`). Both are non-nullable, and nullable checking is on (`Directory.Build.props:14`).
  - Its one call, `:4911-4913`, passes the segment's configuration and entries, and the payload always writes both (`:5175-5184`).
- **Nothing else calls the route.** Searching `src frontend/src tools docker` finds no other caller.
  - The Backend calls `check-compliance`, `check-overtime-governance` and `validate-entitlement`.
  - The Orchestrator calls `/api/rules/evaluate` (`TaskDispatcher.cs:44`).
- **The engine is still consistent.** `EffectiveHours` is read only by `AllocateDay` (`AbsenceRule.cs:249`, tip). The flex core credits `row.Allocated` (`MonthlyTimelineCore.cs:376-386`). So both pay lines and flex use the one capped allocation.

## The sums

As W3c-2 ruled, both are deleted along with the sentence that named them. `git grep -n -E "GetNormCreditHours|GetNormReductionHours" -- src tests` prints nothing.

## The remarks changed

- **`AbsenceRule.cs:18-19`**
  - Before: "…the screen and the month norm use. It applies in `Evaluate`, `GetNormCreditHours`, `GetNormReductionHours` and the monthly core."
  - After: "…the screen and the month norm use."
- **`AbsenceRule.cs:41-46`**
  - Before: "…this rule's pay lines (the configured `Evaluate(…7)`), so payroll pays what flex credits. The four-argument `Evaluate(…4)` has no planned or worked hours and still pays stored hours; no StatsTid service sends the request that reaches it (QUAL-262)."
  - After: "…this rule's pay lines (`Evaluate(…7)`), so payroll pays what flex credits. That is the engine's one absence arithmetic: no absence is paid or credited at its stored hours without its day's bound, and the absence route refuses a request that carries no configuration or no time entries (`RuleRegistry.EvaluateAbsenceRule`; QUAL-284)."
- **`AbsenceRule.cs:76-79`**: the summary of the deleted overload goes with it.
- **`RuleRegistry.cs:376-384`**
  - Before: "…Payroll always sends a config and entries. With neither, the stored hours, one line per row, as before the allocation: no StatsTid service sends such a request (QUAL-262), and customary days are refused there, because nothing would read them. One of the two without the other is refused: … entries without a config cannot be bounded at all." The exception list read: "Only one of the two is sent, … customary days come without a config, …"
  - After: "…Both are required, and payroll always sends both: an absence is bounded by its day's planned hours minus the hours worked, so without a config there is no bound and the request is refused with `ProfileConfig`'s sentence, whatever else it carries; a config without entries is refused too, because it would bound a worked day as if empty. The engine has no stored-hours answer (QUAL-284). Both parameters stay nullable so the refusal is this method's fixed sentence." The exception list now reads: "The config or the entries are missing, the config is not the profile's own, the fraction is outside (0, 1], or a day's configured values cannot be read."
- **`RuleRegistry.cs:597-599`**: deleted "(the one exception: an evaluate-absence request with neither a config nor entries is answered at stored hours, which reads no configuration; EvaluateAbsenceRule)".
- **`RuleRegistry.cs:716`**: deleted "customary days sent without a config,".
- **`EvaluateAbsenceRequest.cs:17-20`**
  - Before: "Nullable, never `required`: a request with neither member is answered at stored hours (no StatsTid service sends one, QUAL-262); a request with one of the two is refused by the route with its fixed sentence, not by the JSON binder."
  - After: "Required, with `Entries`, yet nullable and never `required`: a request without it, or without the entries, is refused by the route with its fixed sentence, not by the JSON binder."
- **`EvaluateAbsenceRequest.cs:25-26`**
  - Before: "Sent with `Config`, or not at all; …"
  - After: "Required with `Config` and nullable for the same reason; …"
- **`Program.cs:57-58`**
  - Before: "…; with neither, stored hours; with one of the two, a fraction outside (0, 1], or a day's configured value that cannot be read, a fixed 400."
  - After: "…; a request missing either of the two, with a fraction outside (0, 1], or with a day's configured value that cannot be read gets a fixed 400."

## The censuses (true counts)

- **C1, `AbsenceRule\.Evaluate\(|EvaluateAbsenceRule|evaluate-absence -- src`**
  - Base: 15 hits. Category (a), my files: `RuleRegistry.cs:15`, `:374`, `:385`, `:399`, `:408`, `:597`, `:599`, `:607`, `:715` and `Program.cs:54`, `:63`. Category (b), unchanged payroll caller and remarks: `PeriodCalculationService.cs:349`, `:4885`, `:5150`, `:5187`.
  - Tip: 14 hits. `:399` is gone and `:597`/`:599` are gone. `AbsenceRule.cs:45` is new (a remark). No call of a four-argument overload remains.
- **C2, the tests**
  - Base: 25 hits. Of these, 17 were deleted (the list below). These remain:
    - (b) the three configured-overload calls above;
    - (b) the `AbsenceRuleTests.cs:227` docstring, deleted with its fact;
    - TASK-15093-T's: `EngineConfigRequiredTests.cs:227`, `EvaluateAbsenceAllocationRouteTests.cs:25`, `MonthlyCoreRouteTests.cs:258`, `MonthlyCoreTests.Customs.cs:467`.
  - Tip: 7 hits — those four, plus the three configured calls.
- **C3, remarks in `src/RuleEngine`**
  - Base: 13 hits. Ten were the absence path's remarks, all rewritten.
  - Tip: 4 hits, all true:
    - `AbsenceRule.cs:36` (the allocation starts from stored hours);
    - `:44` and `RuleRegistry.cs:380` (the new text);
    - `RuleRegistry.cs:424` (flex names rows credited below their stored hours).

## Test lines deleted under W3-2

These were deleted under W3c-4's boundary: only lines the build showed no longer compile, or whole facts whose only subject was a removed member. Line numbers are base `16a628b5`.

Marks follow earlier S150 reports: `[V]` = the removed member was what the fact varied, `[A]` = what it asserted, `[—]` = neither.

- **Build 1** (production change only) produced 17 errors, exactly the census lines: CS7036 on every four-argument `Evaluate` call, CS0117 on every sum call.
- **Build 2** (after deleting those lines) produced CS0103 at base `:315` and `:488`.

| file:line | fact | what it held | mark |
|---|---|---|---|
| `RegressionTests.cs:299` | `PayrollChain_ACEmployee_ProducesNoMerarbejde_NoOvertime` | `absenceResult = AbsenceRule.Evaluate(…4)` on an empty list | [A] |
| `RegressionTests.cs:315` | same | `Assert.Equal(AbsenceRule.RuleId, absenceResult.RuleId)` (CS0103 after `:299`) | [A] |
| `RegressionTests.cs:351` | `PayrollChain_HKEmployee_ProducesNoOvertimeAndNoSupplementLines` | the four-argument call; nothing read its result | [—] |
| `RegressionTests.cs:365-405` | whole fact `PayrollChain_AbsenceScenarios_AllNewTypesCorrect` (1 case) | HK; SPECIAL_HOLIDAY_ALLOWANCE Mon, CHILD_SICK_DAY_2 Tue, CHILD_SICK_DAY_3 Wed, each 7.4 h → 3 lines in that order, each 7.4 h, rate 1.0, `ABSENCE_CALC`; `GetNormCreditHours` = 22.2 | [A] |
| `RegressionTests.cs:479` | `PayrollChain_TraceabilityProof_EveryLineItemHasRuleId` | the four-argument call (one 7.4 h VACATION, Friday) | [A] |
| `RegressionTests.cs:488` | same | `absenceResult` in `allResults` (CS0103 after `:479`) | [A] |
| `AbsenceRuleTests.cs:41-57` | `Vacation_ProducesVacationTimeType` | AC/OK24, 7.4 h VACATION Mon 8 Apr 2024 → one line VACATION 7.4 | [A] |
| `AbsenceRuleTests.cs:58-72` | `ChildSick_ProducesCorrectTimeType` | 7.4 h CHILD_SICK_DAY → one line CHILD_SICK_DAY | [A] |
| `AbsenceRuleTests.cs:73-87` | `NormCreditHours_IncludesVacationAndCareDay` | VACATION 7.4 + CARE_DAY 7.4 → 14.8 | [A] |
| `AbsenceRuleTests.cs:88-102` | `NormCreditHours_ExcludesLeaveWithoutPay` | VACATION 7.4 + LEAVE_WITHOUT_PAY 7.4 → 7.4 | [A] |
| `AbsenceRuleTests.cs:103-116` | `NormReduction_FromLeaveWithoutPay` | LEAVE_WITHOUT_PAY 7.4 → reduction 7.4 | [A] |
| `AbsenceRuleTests.cs:117-132` | `PartTime_ProRatedAbsenceHours` | 0.5 part-timer, VACATION 0 h (the default) → 3.7 | [A] |
| `AbsenceRuleTests.cs:153-169` | `Evaluate_ChildSick2_ProducesCorrectTimeType` | CHILD_SICK_DAY_2 7.4 → line 7.4 | [A] |
| `AbsenceRuleTests.cs:170-186` | `Evaluate_ChildSick3_ProducesCorrectTimeType` | CHILD_SICK_DAY_3 7.4 → line 7.4 | [A] |
| `AbsenceRuleTests.cs:187-203` | `Evaluate_SpecialHolidayAllowance_ProducesCorrectTimeType` | SPECIAL_HOLIDAY_ALLOWANCE 7.4 → line 7.4 | [A] |
| `AbsenceRuleTests.cs:221-243` | `PartTime_NormCreditHours_StillSevenPointFourTimesFraction_Unchanged` | 0.5 part-timer, VACATION 0 h → credit 3.7 | [A] |
| `AbsenceRuleTests.cs:244-261` | `FullTime_NormCreditHours_Unchanged` | full-timer, VACATION 7.4 → credit 7.4 | [A] |
| `AbsenceClassificationTests.cs:165-217` | whole theory `AbsenceLine_ForEveryStoredCode_IsTheCodeItself_GoldenLine` (12 rows `:176-187`) | HK/OK26 full-timer, 7.4 h of each stored code on Mon 8 Jun 2026 → one line: the code, 7.4 h, rate 1.0, the date | [A] |

- **Cases deleted:** 23 Unit (11 + 12) and 1 Regression, matching the brief's forecast.
- **Kept because they still compile (W3c-4):**
  - `AbsenceRuleTests.cs:220`, the S66 section header (now `:77`, over nothing until the re-pins);
  - the helpers `CreateProfile` `:8-15`, `CreateAbsence` `:17-25` and `Monday` `:27`, now unused;
  - `AbsenceClassificationTests.cs:30` `Monday`, now unused in its class.
  - None of these adds a warning.

## The failing tests, for TASK-15093-T

1. **Unit, `MonthlyCoreTests.CustomaryDays_WithoutAConfigAndEntries_AreRefusedByName`** (`MonthlyCoreTests.Customs.cs:460-468`, assertion `:467`).
   - Expected "Customary days are read only…", got "An agreement configuration is required."
   - Cause: customary days without a configuration now reach `ProfileConfig`.
2. **Regression, `EngineConfigRequiredTests.EvaluateAbsence_RequestWithoutConfig_Still200`** (`:226-250`, assertion `:248`).
   - Expected OK, got BadRequest.
   - Cause: R-D92's refusal. This is the fact that reverses.
3. **Regression, `MonthlyCoreRouteTests.AbsenceRoute_CustomsWithoutConfigAndEntries_Is400`** (`:245-259`, via `AssertRefusal` `:517`).
   - Still 400; the sentence changes as in item 1.
4. **Regression, `RegressionTests.PayrollChain_TraceabilityProof_EveryLineItemHasRuleId`** (tip `:471`, base `:517`).
   - Expected `["ABSENCE_CALC","NORM_CHECK_37H"]`, got `["NORM_CHECK_37H"]`.
   - Cause: its absence result is deleted. Tip `:486` (`Assert.Contains(AbsenceRule.RuleId, …)`) would fail next.
5. **Docker and Smoke: none expected.**
   - Smoke's `PayrollCalcAuditSmokeTests` reaches the engine through payroll, which sends both members.
   - The payroll Regression facts use stub engines.

**Test remarks now false** (they compile, so they are TASK-15093-T's):
- `EngineConfigRequiredTests.cs:220-224`;
- `EvaluateAbsenceAllocationRouteTests.cs:24-26` ("A request carrying neither keeps today's answer…");
- `MonthlyCoreRouteTests.cs:242-243` and `MonthlyCoreTests.Customs.cs:456-458` ("the stored-hours absence path");
- `RegressionTests.cs` at tip `:295` ("Run all 5 pure rule functions"), `:411-414` ("trace to exactly two rules … ABSENCE_CALC"), `:431` ("Run all 5 rules"), `:469` ("the norm and absence rules only");
- `EmploymentWindowPayrollTests.cs:649` (the stub "Models the stored-hours AbsenceRule.Evaluate").

**For W3c-15's reflection fact:** `AbsenceRule`'s public static methods at my tip are exactly `DefaultHoursForZeroHourAbsence`, `EffectiveHours`, `Evaluate`, `GrantsNormCredit`, `ReducesNorm`.
- The one `Evaluate` takes `(EmploymentProfile, IReadOnlyList<AbsenceEntry>, DateOnly, DateOnly, AgreementRuleConfig, IReadOnlyList<TimeEntry>, IReadOnlyList<FrozenCustomaryDay>? = null)`.
- The parent has 8 such methods: two `Evaluate` plus the two sums.
- The reflection call needs `BindingFlags.DeclaredOnly`, or `object`'s static `Equals` and `ReferenceEquals` are included.

## Measured

| Check | Result | Baseline |
|---|---|---|
| `dotnet build StatsTid.sln -m:2 --no-incremental` | 0 errors, 145 warnings (CA2100 114) | 0 / 145 |
| Warnings in a changed file | none | — |
| Unit | 2458 (2481 − 23), 1 red | 2481 |
| DemoSeed | 203, green | 203 |
| Regression `Category!=Docker` | 219 (220 − 1), 3 reds | 220 |
| GOLDEN-CHECK | empty | — |
| Out-of-scope diff stat | empty | — |
| `src/RuleEngine` files changed | exactly four | — |
| Added lines under `tests` | none | — |
| Marker grep | empty | — |
| openapi / api-types / Goldens grep for the contract | empty | — |

**Searches at the tip:**
- RETIRE-CHECK prints only allow-list files: `LocalAgreementProfileMigrator.cs`, `EndExclusiveMigrationTests.cs`, `LegacyProfileSchema.cs`, `ProfileMigrationTests.cs`, `RoleConfigOverrideRetiredMemberTests.cs`, `CalculationResultRetiredMemberTests.cs`, and the two PreWaveOne JSON fixtures.
- The widened spelling check prints only the two PreWaveOne fixtures.
- BLOCK-CHECK is unchanged: only `BackdateWorklistS144SchemaTests.cs:66`.
- The W3c-14 search prints nothing in `src`. In `tests` it prints TASK-15093-T's two hits plus three unrelated hits (contradiction 1 below).

## Brief contradictions

1. **The W3c-14 search cannot print nothing.** `Still200` also matches three facts unrelated to this task:
   - `TimeEntryRouteRetiredTests.cs:64` `Post_Answers404Or405_GetStill200`
   - `TerminatedEmployeeAccessTests.cs:430` `YearOverview_ActiveTarget_LeaderInScope_Still200`
   - `SkemaRowPreferencesMonthGetTests.cs:433` `FullDayNorm_NoDatedProfile_NullAndStill200`

   The only way to silence them would be renaming those facts, which W3-2 forbids. A narrower pattern would work: `GetNormCreditHours|GetNormReductionHours|RequestWithoutConfig_Still200`.
2. **The census missed three test calls.** `DayAllocationCaseTableTests.cs:284` and `ScreenParityTests.cs:403`, `:453` call the configured overload and are unchanged.
3. **One mark.** The brief marks `RegressionTests.cs:351` `[A]` but also says nothing reads its result. I marked it `[—]`.
4. **C2's pattern misses one remark.** `EmploymentWindowPayrollTests.cs:649` names the removed function (listed above for TASK-15093-T).

## Declared deviations

- **Needs a ruling 2:** built as W3c-2 rules, both sums deleted. I deleted the sentence at `:18-19` outright, following the ruling's wording, rather than rewording it to "applies in `Evaluate` and the monthly core".
- **Needs a ruling 3:** built as W3c-3 grants: `Program.cs`, comment lines only.
- **Needs a ruling 4:** built as W3c-4 rules: only lines the build showed no longer compile, plus whole facts. Unused helpers were kept because they still compile. W3-2 would have allowed deleting them.
- **Contract 1:** built as proposed, through `ProfileConfig`'s existing refusal (W3c-8).

## Not built / not checked

- **Not built:** no test (by contract); no reason code or problem type (`ROADMAP.md:345`); no edits to `docs/**`, the registers, payroll or the Orchestrator.
- **Owed by the Orchestrator at this merge:** QUAL-262's note loses the absence path (W3c-13); QUAL-284's status may now say the engine keeps one absence arithmetic.
- **Considered, left alone:** payroll's remark at `PeriodCalculationService.cs:5157-5158` ("refuses … a request with only one of the two") is incomplete but still true.
- **Not run by me:** Docker and Smoke facts (none expected to change), vitest (frontend untouched), Step 5a.

## Found, not fixed

All three are low-severity, comment-only, and pre-existing or test-side.

- **`RuleRegistry.cs:45`** has a cref, `Evaluate(string, EmploymentProfile, IReadOnlyList{TimeEntry}, DateOnly, DateOnly)`, naming five parameters. The method has six (`AgreementRuleConfig? config`, base `:211-217`). It predates this task and is not compiler-checked (no XML doc file). Fix: add `, AgreementRuleConfig` to the cref. One line, rule-engine scope.
- **`ChildSickCallHomePayrollTests.cs:28`** cites `AbsenceRule.cs:66-80`, which was already stale. Fix: cite `AbsenceRule.Evaluate` by name. One line, tests.
- **`EmploymentWindowPayrollTests.cs:649`** has a stub remark naming the deleted function. Fix: one to three comment lines, TASK-15093-T.

## Shortcuts taken

None.

## Gate results

Green except the four expected reds listed above, all for TASK-15093-T. Commit `fb443b93`.

**Files:**
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a5f2cc7a2dc45069f\src\RuleEngine\StatsTid.RuleEngine.Api\Rules\AbsenceRule.cs`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a5f2cc7a2dc45069f\src\RuleEngine\StatsTid.RuleEngine.Api\Rules\RuleRegistry.cs`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a5f2cc7a2dc45069f\src\RuleEngine\StatsTid.RuleEngine.Api\Contracts\EvaluateAbsenceRequest.cs`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a5f2cc7a2dc45069f\src\RuleEngine\StatsTid.RuleEngine.Api\Program.cs`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a5f2cc7a2dc45069f\tests\StatsTid.Tests.Unit\AbsenceRuleTests.cs`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a5f2cc7a2dc45069f\tests\StatsTid.Tests.Unit\Rules\AbsenceClassificationTests.cs`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a5f2cc7a2dc45069f\tests\StatsTid.Tests.Regression\RegressionTests.cs`
- Scratch report: `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\t15093\report.md`
- Build and test logs: `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\t15093\` (`build-pre.log`, `build-mid.log`, `build-gate.log`, `unit.log`, `demoseed.log`, `regr.log`)
