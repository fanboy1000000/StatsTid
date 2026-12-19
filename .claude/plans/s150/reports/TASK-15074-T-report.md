TASK-15074-T-REPORT

Done and committed on `worktree-agent-aa799147c2417bacd` as `b5a89c1b` (parent `b20db8ce`), prefix `S150 TASK-15074-T:`, signed with my own harness line. Not merged. Unit, DemoSeed and Regression `Category!=Docker` are green. The smoke fact and the two new Docker facts are CI-pending. The nine `OrchestratorTaskReadAuthorizationTests` facts (the seven existing and the two new) pass on the local cluster.

## First action
- HEAD was `b20db8ce`, as R-D111 gave it.
- Local master is `66b9403a`; its commits since `a97bdab1` are records only.
- I did nothing to the branch (no merge, rebase, reset or fast-forward).

## Facts

**`OrchestratorScopeEnforcementTests.cs` (Unit, 29 facts at the base).**
- Added a private `RetiredTaskType` constant. It is the one place this class spells the retired type, and it appears nowhere else in the class.
- `MakeWeeklyCalculationRequest` was replaced by a `MakeRuleEvaluationRequest(string? employeeId)` that can omit the profile id.
- Re-pointed to rule-evaluation, same names and same assertions:
  - `EvaluateAccessAsync_EmployeeSelfScope_Allows` and `EvaluateAccessAsync_EmployeeCrossUser_Denies` (R).
  - `EvaluateAccessAsync_RejectsAllowListedTaskTypeMissingEmployeeId` (R). Its expected text, "Missing target employeeId", comes from the gate's contract.
  - `EvaluateAccessAsync_AllowDecisionIsTheCanonicalSingleton` (R).
- `IsAllowedExecuteTaskType_CoversAllowedAndRejectsOthers` now asserts the weekly type is false (F).
- `AllowedExecuteTaskTypes_IsTheSingleSourceOfTruth` now asserts exactly `["rule-evaluation"]` (F).
- **New:** `EvaluateAccessAsync_RejectsRetiredWeeklyCalculationTaskType_ByName_WithoutCallingScopeCheck` (F).
  - It asserts 403, scope call count 0, and the exact body `{"error":"Task type not allowed via /api/orchestrator/execute","taskType":"weekly-calculation","allowedTaskTypes":["rule-evaluation"]}`.
  - The expected body comes from the spec and the report. It is exact string equality, so the error text and `taskType` both count, not just the status.
  - Red on the parent: the type is allowed and the scope check runs.
- `ExtractEmployeeId_UnknownTaskType_ReturnsNullEmployeeId` became a theory with rows `unknown-task-type` and the retired type (F on the new row). The name is unchanged.
- `ExtractEmployeeId_RuleEvaluation_NullWhenNestedEmployeeIdEmptyOrNonString` gained a whitespace case. This keeps the whitespace guard the retired top-level facts pinned.
- Docstrings at `:27-28`, `:306` and `:638` are made true. The last two went with the retired facts.

**`OrchestratorReadAccessTests.cs` (Unit, 19 facts at the base).**
- Added a private `RetiredTaskType` constant. It is the one place this class spells the retired type, used only by the two facts whose subject is a stored task of the retired type.
- Re-pointed to rule-evaluation, names unchanged:
  - `EvaluateReadAccess_GlobalAdmin_Allows_WithoutCallingScopeCheck`
  - `EvaluateReadAccess_GlobalAdmin_Allows_EvenWhenSubjectUnresolvable`
  - `EvaluateReadAccess_NonAdmin_OutOfScope_Denies` (now asserts subject `USR42`)
  - `EvaluateReadAccess_NonAdmin_MalformedOrMissingSubject_Denies_FailClosed`, which gained a third row, a top-level-id-only input. Rule-evaluation reads `profile.employeeId`, so that row denies.
  - `EvaluateReadAccess_GlobalAdmin_MalformedInput_StillAllows`
  - `EvaluateReadAccess_NonAdmin_MalformedStoredInput_Denies_FailClosed`
- **Replaced:** `EvaluateReadAccess_NonAdmin_InScopeSubject_Allows_WeeklyCalculation` became two facts:
  - `EvaluateReadAccess_NonAdmin_StoredTaskOfRetiredType_Denies_WithoutCallingScopeCheck` (F). Red on the parent: the weekly arm admits the in-scope subject and the scope check runs.
  - `EvaluateReadAccess_GlobalAdmin_StoredTaskOfRetiredType_StillAllows_WithoutCallingScopeCheck` (R).

**`OrchestratorTaskReadAuthorizationTests.cs` (Docker, 7 facts at the base).**
- The two seeded tasks are now rule-evaluation, with the same subjects in `profile.employeeId`. SEC-021's terminated-subject GlobalAdmin read is unchanged.
- **New:**
  - `StoredTaskOfRetiredType_InScopeLocalAdmin_Returns404` (F).
  - `StoredTaskOfRetiredType_GlobalAdmin_Returns200` (R).
  - Both read one seeded task of the retired type. The class names the type once, in the seed.
  - Neither is in the brief. I added them so the read-side effect is pinned end to end. Say if you want them out.

**Smoke:** `Orchestrator_WeeklyCalculationPath_ComposedStack` is now `Orchestrator_WeeklyCalculationTask_RefusedByName_ComposedStack` (F, **CI-pending**).
- It sends its own POST, because the helper asserts 200.
- It asserts 403, the exact `error` text, `taskType == "weekly-calculation"`, and `allowedTaskTypes == ["rule-evaluation"]`.
- Red argued: on the parent the pipeline answers 200 with a completed task.
- Smoke is still 10 facts (9 in `SmokeTests.cs` plus 1 in `PayrollCalcAuditSmokeTests.cs`).

**Docstrings made true (comment lines only):**
- `EngineConfigRequiredTests.cs:222`
- `TimeEntryRouteRetiredTests.cs:90`
- `PayrollAbsenceRequestTests.cs:16`
- `Adr032ConsumptionPinTests.cs:378`, `:381`, `:403`, and `:410` (an assertion message)
- `SmokeTests.cs:385-386`

## Renames, old → new
- `Orchestrator_WeeklyCalculationPath_ComposedStack` → `Orchestrator_WeeklyCalculationTask_RefusedByName_ComposedStack`.
- No other fact was renamed. The in-scope weekly read fact was replaced by the two new names above.

## Retired facts (with reasons)
The weekly arm of the subject extraction is gone, so the extraction facts' subject no longer exists.
- **Extraction facts (5):**
  - `ExtractEmployeeId_WeeklyCalculation_ReadsTopLevelEmployeeId`
  - `ExtractEmployeeId_WeeklyCalculation_IgnoresUnrelatedNestedProfile`
  - `ExtractEmployeeId_WeeklyCalculation_NullWhenTopLevelMissing`
  - `ExtractEmployeeId_WeeklyCalculation_HandlesNonStringTopLevelViaToString`
  - `ExtractEmployeeId_WeeklyCalculation_NullWhenTopLevelEmptyOrWhitespace`
  - The first two pinned the arm itself. The other three passed only because the type is now unknown. Whitespace is kept for the nested reader.
- **`ExtractEmployeeId_WeeklyCalculation_RejectsTopLevelVsNestedMismatch`:** the conflict rule is type-blind. It is still pinned by `ExtractEmployeeId_RuleEvaluation_RejectsTopLevelVsNestedMismatch`.
- **`EvaluateAccessAsync_WeeklyCalculation_RejectsTopLevelVsNestedMismatch_BeforeScopeCheck`:** its premise, a type-symmetry pin, is gone because the type is refused earlier. The rule-evaluation gate fact still pins the conflict short-circuit.
- **`Hydration_WeeklyCalculation_YieldsJsonElement_AndExtractFindsSubject`:** `Hydration_RuleEvaluation_NestedProfileIsJsonElementObject_AndExtractFindsSubject` pins the stronger requirement.

The four pipeline facts in the two test files that TASK-15074 deleted (`WeeklyCalculationPipelineFetchFailureTests`, `WeeklyPipelineOnCoreTests`) have nothing left to guard. Their subject, the pipeline class, is gone. QUAL-007's failed-fetch guard, QUAL-145's JSON numbers, and the compiled-config call all lived in that class. I confirmed both files are absent at the base.

## Mutations
Each was applied in a detached worktree at `b5a89c1b`. The worktree is removed and pruned.

| Id | Change | Facts red | One failure |
|---|---|---|---|
| `15074-T/L-1` | `weekly-calculation` put back on the allow-list only | `…RejectsRetiredWeeklyCalculationTaskType_ByName…`, `IsAllowedExecuteTaskType_CoversAllowedAndRejectsOthers`, `AllowedExecuteTaskTypes_IsTheSingleSourceOfTruth` | the refusal fact: Expected `{"error":"Task type not allowed via /api/…`, Actual `{"error":"Missing target employeeId in pa…`. The status is still 403, so only the exact body catches it. |
| `15074-T/L-2` | weekly arm of the extraction restored (`"weekly-calculation" => topLevel`) | `EvaluateReadAccess_NonAdmin_StoredTaskOfRetiredType_Denies…`, `ExtractEmployeeId_UnknownTaskType_ReturnsNullEmployeeId(taskType: "weekly-calculation")` | `Assert.False() Failure`, Expected False, Actual True |
| `15074-T/L-3` | GlobalAdmin bypass moved after the subject lookup | `EvaluateReadAccess_GlobalAdmin_StoredTaskOfRetiredType_StillAllows…`, `…GlobalAdmin_Allows_EvenWhenSubjectUnresolvable`, `…GlobalAdmin_MalformedInput_StillAllows` | `Assert.True() Failure`, Expected True, Actual False |

- **L-2 on the Docker class:** run on the local cluster, `StoredTaskOfRetiredType_InScopeLocalAdmin_Returns404` fails with Expected NotFound, Actual OK. This was an in-place `src` patch, reverted by `git checkout -- src`.
- **Parent run (F proof):** I copied my two Unit files onto `a97bdab1` in a detached worktree. Five facts failed there, and the worktree is removed:
  - `StoredTaskOfRetiredType_Denies`
  - the `weekly-calculation` row of the unknown-type theory
  - `AllowedExecuteTaskTypes_IsTheSingleSourceOfTruth`
  - `…RejectsRetiredWeeklyCalculationTaskType_ByName…`
  - `IsAllowedExecuteTaskType_CoversAllowedAndRejectsOthers`

## Local PostgreSQL
- **Cluster:** throwaway PostgreSQL 16.14 on port 55660. The owner's 5432 service was not touched.
- **Shim:** a temporary shim gave the class a fresh database per test on the cluster. It was never committed and was reverted with `git checkout -- tests`.
- **Run:** `OrchestratorTaskReadAuthorizationTests` passed 9/9, 0 failed.
- **Cleanup:** I dropped the 18 test databases, then stopped and deleted the cluster. `pg_isready` on 55660 answers "no response", and the data directory is gone.
- **Still CI-pending:** the Docker facts against `postgres:16-alpine` via Testcontainers, and the smoke fact.

## Measured
- **Build:** `dotnet build StatsTid.sln -m:2` exits 0 with 0 errors and 144 warnings (baseline 145, so no new warnings).
- **Unit:** 2481/2481 green.
  - Baseline 2485 had 13 red.
  - The count arithmetic is 2485 − 5 (Enforcement: −7 retired, +1 refusal fact, +1 theory row) + 1 (Read: −2 retired, +2 new, +1 theory row) = 2481.
- **Regression `Category!=Docker`:** 220/220. `TimeProviderRegistrationHostTests` is Docker-gated and was not run locally.
- **DemoSeed:** 203/203.
- **Smoke:** 10 facts by census (9 + 1), not run.
- **GOLDEN-CHECK:** nothing in the golden paths changed, and no file under `src docker tools frontend docs` differs from `b20db8ce`. Both diffs print nothing.

## Census: `git grep -n -i -E "weekly-calculation|WeeklyCalculation|weekly pipeline" -- tests`
- **Before:** 57 lines in 8 files:
  - `OrchestratorScopeEnforcementTests` (32)
  - `OrchestratorReadAccessTests` (10)
  - `SmokeTests` (4)
  - `OrchestratorTaskReadAuthorizationTests` (4)
  - `Adr032ConsumptionPinTests` (4)
  - `EngineConfigRequiredTests` (1)
  - `TimeEntryRouteRetiredTests` (1)
  - `PayrollAbsenceRequestTests` (1)
- **After:** 13 lines, all intentional, labelled and classified:
  - `OrchestratorScopeEnforcementTests:40,182,184,191`: the one constant plus the refusal fact's name and docstring, class (b).
  - `OrchestratorReadAccessTests:81,174`: the constant plus the read-side-effect docstring, class (b).
  - `OrchestratorTaskReadAuthorizationTests:188`: the one seed of a stored retired-type task, class (b).
  - `SmokeTests:385,386,388,395,410,419`: the refusal fact, class (b).
  - No hits remain in `EngineConfigRequiredTests`, `TimeEntryRouteRetiredTests`, `Adr032ConsumptionPinTests` or `PayrollAbsenceRequestTests`.

## Searches at the tip
- **RETIRE-CHECK:** prints only the allow-list files (compiled-config remark, `LegacyProfileSchema`, `ProfileMigrationTests`, `RoleConfigOverrideRetiredMemberTests`, `CalculationResultRetiredMemberTests`, `EndExclusiveMigrationTests`, the two PreWaveOne fixtures). None of my files appear.
- **Widened spelling check:** only the two PreWaveOne fixtures.
- **BLOCK-CHECK:** only `BackdateWorklistS144SchemaTests.cs:66`, unchanged.

## Brief contradictions
- The brief says 10 files in the census and 4 hits in `SmokeTests`. At the base there are 8 files in `tests` (57 lines). The two deleted pipeline test files no longer match, and `WeeklyPipelineOnCoreTests` was among the 10 only by name. I went by the code.
- The brief says the Docker class holds "7 facts"; it does. It now holds 9.

## Declared deviations
- Two Docker facts and one theory row were added beyond the letter of the brief, for the read-side effect (labelled `S150 TASK-15074-T`).
- In `ExtractEmployeeId_UnknownTaskType_ReturnsNullEmployeeId`, the fact became a theory, so its parameter list changed and its name did not.

## Not built / not checked
- **CI-pending, for CI-W3:** `Orchestrator_WeeklyCalculationTask_RefusedByName_ComposedStack`, `StoredTaskOfRetiredType_InScopeLocalAdmin_Returns404` and `StoredTaskOfRetiredType_GlobalAdmin_Returns200`.
- **Not run locally:** `TimeProviderRegistrationHostTests.Orchestrator_HostStarts_ValidatorResolves`, which proves the host still starts without the pipeline. It is Docker-gated and unchanged.
- **No Docker-side mutation run.** The only mutation I ran on the Docker class was L-2, on the local cluster.

## Found, not fixed
Nothing new. TASK-15074's report already lists the unreachable `external-integration` arms.

## Shortcuts taken
None.

## Gate results
1. Build is 0 errors, 144 warnings.
2. Unit 2481 green, Regression `Category!=Docker` 220 green, DemoSeed 203 green.
3. GOLDEN-CHECK is empty.
4. No change under `src docker tools frontend docs` since TASK-15074's tip.
5. Smoke holds 10 facts.

Files are under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-aa799147c2417bacd\tests\`:
- `StatsTid.Tests.Unit\Orchestrator\OrchestratorScopeEnforcementTests.cs`
- `StatsTid.Tests.Unit\Orchestrator\OrchestratorReadAccessTests.cs`
- `StatsTid.Tests.Regression\Security\OrchestratorTaskReadAuthorizationTests.cs`
- `StatsTid.Tests.Smoke\SmokeTests.cs`
- `StatsTid.Tests.Regression\Hosting\EngineConfigRequiredTests.cs`
- `StatsTid.Tests.Regression\Hosting\TimeEntryRouteRetiredTests.cs`
- `StatsTid.Tests.Regression\Skema\Adr032ConsumptionPinTests.cs`
- `StatsTid.Tests.Unit\Payroll\PayrollAbsenceRequestTests.cs`
