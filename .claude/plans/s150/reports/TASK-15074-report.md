TASK-15074-REPORT

## In plain words

The Orchestrator service had a "weekly calculation" task. It called the rule engine five times for one employee and one week, using the agreement rules compiled into the code rather than the ones administrators publish (QUAL-262). Pay is now settled by the calendar month (ADR-043), and nothing in the product used that task, so it is retired:
- **The code is gone.** The pipeline class, its registration and the control loop's branch for it are deleted.
- **A caller who still asks for the task gets 403, and the answer names the task type.** The refusal comes from the existing allow-list check, which runs before the Orchestrator stores a task record. So a refused request leaves nothing behind.
- **No payslip moves.** Payroll never used this path.
- **Three things now fail in tests, as expected.** The weekly pipeline's own tests were deleted with it (4 facts, 5 cases). 13 Unit facts that pinned the old behaviour fail; I predicted all 13 by name before running. A smoke fact and one Docker fact will fail in CI. TASK-15074-T owns all of these.

Commit **`dc5a27d3`** on `worktree-agent-aa799147c2417bacd` (parent `a97bdab1`). Not merged.

## First action
- **HEAD at start:** `5b557e1e`, origin's last pushed master (the S150 harness finding). The branch had no commits of its own: HEAD is an ancestor of `a97bdab1`, and `git log a97bdab1..HEAD` was empty.
- **Fix:** `git reset --hard a97bdab1`. `bcdec0e3` is an ancestor of it; the gap between them is records only. No fetch, pull or rebase.

**Moved anchors** (brief at `11b47f84` → base `a97bdab1`; tip `dc5a27d3` where it matters):

| Brief | At base |
|---|---|
| `Program.cs:19` registration, `:45` remark | same lines (tip: registration gone, remark at `:44`) |
| `Program.cs:63-68` (the gate runs before the loop) | same (tip: `:62-69`) |
| `OrchestratorControlLoop.cs:12`, `:19`, `:25`, `:54-58`, `:101-127`, `:214` | same |
| `OutputValidator.cs:29`, `:47-51` | same |
| `OrchestratorScopeHelpers.cs:46-50`, `:28-45`, `:110`, `:65-81`, `:310`, `:161-172` | same (tip: refusal `:159-170`, allow-list `:48-51`) |
| `OrchestratorScopeHelpers.cs:174-176` | `:174-175` |
| `EvaluateReadAccessAsync :297-381` | doc `:297-322`, method `:323-351` (`:381` is the end of `TryReadStringValue`) |
| `WeeklyCalculationPipeline.cs:95` shortcut, `:89-94`, `:246`; forwarding `:52-56` | same |
| Register row's `WeeklyCalculationPipeline.cs:65` (`employmentCategory = "Standard"`) | `:67` |
| `TaskDispatcher.cs:85-86`, `OvertimeEndpoints.cs:122` | same |
| `CentralAgreementConfigs.cs:5-12` (`:10-11`), `ConfigResolutionService.cs:13-15` | same |
| `EvaluateAbsenceRequest.cs:16-19` (split phrase `:17-18`) | sentence `:17-20`, phrase `:18-19` |
| `AbsenceRule.cs:45-46` | sentence `:44-46` |
| `AbsenceRule.cs:75-78` | `:76-79` (phrase `:77-78`) |
| `AbsenceRule.cs:74-82` (the stored-hours function) | `:75-92` |
| `RuleRegistry.cs:378-380` | `:376-378` (phrase `:377-378`) |
| `RuleRegistry.cs:372-385` | summary `:369-385`, the neither-branch `:394-400` |
| `TimeEndpoints.cs:70-71`, `:73`; `RuleEngineHeaderForwardingHandler.cs:16-18`; RuleEngine `Program.cs:80` | same |
| `PeriodCalculationService.cs:5588-5625` (payroll sends both) | `:5150-5190`, call at `:4911`; `config` and `entries` are non-nullable parameters (`:5165-5167`) |

## What changed
- **Deleted** `src/Orchestrator/StatsTid.Orchestrator/Services/WeeklyCalculationPipeline.cs` (`:1-268`: the class, `WeeklyCalculationResult`, the `shortcut(QUAL-262)` at `:95` and the remark at `:89-94`).
- **`Program.cs`:** the registration at `:19` is gone. The remark at `:45`, now `:44`, is rewritten: `// /execute runs scoped per-user tasks: rule-evaluation, the one type on OrchestratorScopeHelpers.AllowedExecuteTaskTypes.`
- **`Services/OrchestratorControlLoop.cs`:**
  - removed: the field, the constructor parameter and its assignment; the branch at `:54-58`; `ExecuteWeeklyCalculation` (`:101-127`); and `ResolveAgent`'s weekly arm.
  - The step comments are renumbered: "4. Dispatch" becomes 3 and "5. Validate" becomes 4 (tip `:51`, `:66`).
- **`Services/OutputValidator.cs`:** the weekly arm (`:29`) and `ValidateWeeklyCalculationOutput` (`:47-51`).
- **`Services/OrchestratorScopeHelpers.cs`:**
  - `"weekly-calculation"` is removed from `AllowedExecuteTaskTypes` (tip `:48-51`).
  - The list's summary gains contract 3's sentence (tip `:42-43`).
  - `ExtractEmployeeId` loses its weekly arm and its doc bullet, and gains "any other task type → null, which both gates treat as a refusal" (tip `:72-75`).
  - The remark in `EvaluateAccessAsync` (tip `:172-173`) and the doc of `EvaluateReadAccessAsync` (tip `:308-312`) are rewritten. The doc now says "a stored task of a retired type included".
- **Seven remarks outside the Orchestrator, comment lines only (W3-15).** Verified: no non-comment line changed outside `src/Orchestrator`.
- **Two test files deleted whole (W3-16):** `WeeklyCalculationPipelineFetchFailureTests.cs` and `WeeklyPipelineOnCoreTests.cs`.
- Totals: 14 files, +29 / −763.

## The refusal as built
- **Status:** 403.
- **Body:** `{"error":"Task type not allowed via /api/orchestrator/execute","taskType":"weekly-calculation","allowedTaskTypes":["rule-evaluation"]}`, built at `OrchestratorScopeHelpers.cs:159-170`.
- **Where it runs:** inside `EvaluateAccessAsync`, called at `Program.cs:62-67`. That is before `loop.ExecuteAsync` (`:69`), whose first act is the insert (`PersistTaskAsync`, `OrchestratorControlLoop.cs:41`). So nothing is stored.
- **Observed in Unit:** the failing facts show exactly this body (`{"error":"Task type not allowed via /api/"···`) and a scope-check call count of 0.

## The read path
- **GlobalAdmin:** gets 200 for a stored weekly-calculation task. The bypass is decided before any subject lookup (`:332`), so SEC-021's terminated-subject rule is unchanged.
- **Anyone else:** gets 404. The task's type is now unknown, so no subject can be resolved and the check fails closed without a scope lookup.
- **Net effect:** this narrows access and widens none. Under "reseed, don't migrate" no such task is stored (W3-21).

## QUAL-262
- **Closed:** the site at `WeeklyCalculationPipeline.cs:95` (the file is deleted).
- **Remaining sites:**
  - `src/Orchestrator/StatsTid.Orchestrator/Services/TaskDispatcher.cs:85`
  - `src/Backend/StatsTid.Backend.Api/Endpoints/OvertimeEndpoints.cs:122`
  - The remark cell `CentralAgreementConfigs.cs:5-12` now names two callers (`:10-11`).
- **Wording on the row to correct at the merge:** "Three old paths" and the `WeeklyCalculationPipeline.cs:65` history note (that file is gone).
- **Caller-less surfaces for the row's note (W3c-13):**
  - `/api/rules/evaluate-flex` (RuleEngine `Program.cs:80`);
  - `GET /api/absences/{employeeId}` (`TimeEndpoints.cs:73`);
  - the absence route's neither-config-nor-entries branch (`RuleRegistry.cs:394-400`), which is struck at TASK-15093's merge.
- **CI's docs job will not fail on the stale row.** I read `tools/check_docs.py:262-276`: the shortcut check only goes from code comment to register row. It does not check that a register row still has a comment in the code.

## The remarks (W3-15), before → after
1. **`CentralAgreementConfigs.cs:10-11`**
   - Before: "…the three legacy callers (the overtime-governance route, and the Orchestrator's weekly pipeline and its rule-evaluation dispatcher) send until they retire (R-8)."
   - After: "…the two legacy callers (the overtime-governance route and the Orchestrator's rule-evaluation dispatcher) send until they retire (R-8; QUAL-262)."
2. **`ConfigResolutionService.cs:13-15`**
   - Before: "…the overtime-governance route and the Orchestrator's weekly pipeline and rule-evaluation task, send the compiled configuration…"
   - After: "…the overtime-governance route and the Orchestrator's rule-evaluation task, send the compiled configuration…"
3. **`EvaluateAbsenceRequest.cs:18-19`**
   - Before: "(only the Orchestrator's weekly pipeline sends one, QUAL-262)"
   - After: "(no StatsTid service sends one, QUAL-262)"
4. **`AbsenceRule.cs:45-46`**
   - Before: "…in production only the Orchestrator's weekly pipeline reaches it (QUAL-262)."
   - After: "…no StatsTid service sends the request that reaches it (QUAL-262)."
5. **`AbsenceRule.cs:77-78`**
   - Before: "Only the Orchestrator's weekly pipeline reaches it, through a request that carries no config and no entries (QUAL-262);"
   - After: "It answers a request that carries no config and no entries, which no StatsTid service sends (QUAL-262);"
6. **`RuleRegistry.cs:377-378`**
   - Before: "only the Orchestrator's weekly pipeline sends such a request, until it retires (QUAL-262), and customary days…"
   - After: "no StatsTid service sends such a request (QUAL-262), and customary days…"
7. **`TimeEndpoints.cs:70-71`**
   - Before: "The GET below remains the read surface (WeeklyCalculationPipeline consumes it)."
   - After: "The GET below remains the read surface; no screen or service calls it (QUAL-262)."
8. **`RuleEngineHeaderForwardingHandler.cs:17-18`** (the seventh file; `AbsenceRule.cs` holds two of the remarks)
   - Before: "(the `WeeklyCalculationPipeline.cs:47-51` Orchestrator precedent…)"
   - After: "(the Orchestrator's `TaskDispatcher.DispatchAsync` precedent…)". It forwards both headers at `TaskDispatcher.cs:50-53`.

None of the rewrites names TASK-15093, so each stays true if TASK-15093 slips. I wrote "no StatsTid service" rather than "no caller in the repository" because tests do send such requests (for example `EngineConfigRequiredTests`' `EvaluateAbsence_RequestWithoutConfig_Still200`).

## Failing tests, for TASK-15074-T

**Red now in Unit (13; each fails on the assertion I predicted):**

`OrchestratorScopeEnforcementTests`:

| Fact | Cause |
|---|---|
| `EvaluateAccessAsync_EmployeeSelfScope_Allows` | the weekly request is now refused (`Allowed` false) |
| `EvaluateAccessAsync_EmployeeCrossUser_Denies` | refused at the allow-list, so the scope check never runs (`CalledWith` null) |
| `EvaluateAccessAsync_RejectsAllowListedTaskTypeMissingEmployeeId` | the body says "Task type not allowed", not "Missing target employeeId" |
| `EvaluateAccessAsync_AllowDecisionIsTheCanonicalSingleton` | the decision is a 403 deny, not the Allow singleton |
| `IsAllowedExecuteTaskType_CoversAllowedAndRejectsOthers` | asserts the weekly type is allowed |
| `AllowedExecuteTaskTypes_IsTheSingleSourceOfTruth` | the list is now `["rule-evaluation"]` |
| `ExtractEmployeeId_WeeklyCalculation_ReadsTopLevelEmployeeId` | extraction returns null for the type |
| `ExtractEmployeeId_WeeklyCalculation_IgnoresUnrelatedNestedProfile` | same |
| `ExtractEmployeeId_WeeklyCalculation_HandlesNonStringTopLevelViaToString` | same |
| `EvaluateAccessAsync_WeeklyCalculation_RejectsTopLevelVsNestedMismatch_BeforeScopeCheck` | refused at the allow-list, not as a conflict |

`OrchestratorReadAccessTests`:

| Fact | Cause |
|---|---|
| `EvaluateReadAccess_NonAdmin_InScopeSubject_Allows_WeeklyCalculation` | the type is unknown, so access is denied |
| `EvaluateReadAccess_NonAdmin_OutOfScope_Denies` | still denied, but `CalledWith` is null (no scope check runs) |
| `Hydration_WeeklyCalculation_YieldsJsonElement_AndExtractFindsSubject` | extraction returns null for the type |

**Green but hollow now (they pass for the "unknown type" reason, not the rule they name):**
- `OrchestratorScopeEnforcementTests`:
  - `ExtractEmployeeId_WeeklyCalculation_NullWhenTopLevelMissing`
  - `ExtractEmployeeId_WeeklyCalculation_NullWhenTopLevelEmptyOrWhitespace`
  - `ExtractEmployeeId_WeeklyCalculation_RejectsTopLevelVsNestedMismatch`: the conflict rule ignores the task type, so this still tests something, but its name spells the retired type.
- `OrchestratorReadAccessTests`:
  - `EvaluateReadAccess_NonAdmin_MalformedOrMissingSubject_Denies_FailClosed` (2 cases)
  - `EvaluateReadAccess_NonAdmin_MalformedStoredInput_Denies_FailClosed`
  - The three GlobalAdmin facts still test the bypass, but use the retired type as their fixture.

**Red in CI (Docker / Smoke):**
- **Smoke `Orchestrator_WeeklyCalculationPath_ComposedStack`:** `ExecuteOrchestratorTaskAsync`'s 200 assertion fails with "got 403" and the body above.
- **`OrchestratorTaskReadAuthorizationTests`** (it seeds weekly tasks with a top-level `employeeId`, `:180-183`):
  - `InScopeLocalAdmin_Returns200` turns red (404).
  - `OutOfScopeLocalAdmin_Returns404` and `NonAdminInScope_TerminatedSubject_Returns404` stay green but hollow.
  - The GlobalAdmin facts, `NoToken` and `UnknownTaskId` are unchanged.

**A mutation note for the refusal fact.** If the mutation only puts `weekly-calculation` back on the allow-list, the request is still refused 403, but with "Missing target employeeId", because the extraction arm is also gone. To catch that mutation, the fact should assert the body's `error` text and `taskType`, not the status alone.

**Docstrings now false (the tests still pass):**
- `EngineConfigRequiredTests.cs:222`
- `TimeEntryRouteRetiredTests.cs:90`
- `PayrollAbsenceRequestTests.cs:16`
- `Adr032ConsumptionPinTests.cs:378`, `:381`, `:403`, `:410` (`:410` is an assertion message)
- `OrchestratorScopeEnforcementTests.cs:27-28`, `:306`, `:638`
- `SmokeTests.cs:385-386`

**Deleted (W3-16):**
- `WeeklyCalculationPipelineFetchFailureTests`:
  - `ExecuteAsync_WhenBackendFetchReturnsNonSuccess_SurfacesFailure_NotCompletedSuccess` (theory, 2 cases): QUAL-007, a failed Backend fetch was never stored as a completed calculation.
  - `ExecuteAsync_WhenAllFetchesSucceed_ReturnsCompletedSuccess`: the happy path.
  - `ExecuteAsync_WithDeserializedRequestParameters_ReadsTheNumbers`: QUAL-145 / T4, the task read numbers sent as JSON.
- `WeeklyPipelineOnCoreTests`:
  - `Orchestrator_WeeklyPipeline_MondayToSundayCall_PaysNoOvertimeLine`: the pipeline sent the compiled config and got no weekly overtime line.

## Censuses (classified)
- **C1** `weekly-calculation|WeeklyCalculation|weekly pipeline|weekly task -- src frontend/src`.
  - Before: 27 lines under `src/Orchestrator` (all authorized, all gone) and 7 lines in 6 files outside (all granted remarks, all rewritten).
  - After: **1 line**, `OrchestratorScopeHelpers.cs:42`. Class (b): it is the retirement record contract 3 asks for. Zero lines outside.
- **C2** tests: 7 files, plus docstrings in `EngineConfigRequiredTests`, `TimeEntryRouteRetiredTests` and `PayrollAbsenceRequestTests`. Two files deleted (W3-16); the rest are TASK-15074-T's, listed above.
- **C3** `shortcut(QUAL-262)`: 3 before, 2 after (`TaskDispatcher.cs:85`, `OvertimeEndpoints.cs:122`).
- **C4** `evaluate-flex|evaluate-absence -- src`:
  - Callers before: `PeriodCalculationService.cs:5187`, `WeeklyCalculationPipeline.cs:231` and `:246`.
  - Caller after: only `PeriodCalculationService.cs:5187`.
  - The other hits are the route definitions (`Program.cs:54`, `:80`) and remarks (`RuleRegistry.cs:597`, `:606-607`, `:715`; `PeriodCalculationService.cs:349`, `:4885`, `:5150`). They are unchanged and still true.

## Measured
- Build about 58 s, 0 errors.
- Diff: 14 files, +29 / −763.
- Unit total 2490 → 2485 (−5 deleted cases).

## Brief contradictions
1. **C1 count after the change.** The brief says nothing should remain under `src/Orchestrator`, but contract 3's own summary sentence spells `weekly-calculation`. I followed contract 3, so 1 line remains (`:42`).
2. **C1 count outside the Orchestrator.** The brief says 8 lines in 7 files. At the base it is 7 lines in 6 files, because TASK-15075 deleted `frontend/src/types.ts:26` (W3-19).
3. **Line anchors.** The minor moves are in the table above.
4. **The census pattern misses three remarks.** `NormCheckRule.cs:17`, `:27` and `RuleRegistry.cs:48` say "Orchestrator pipeline". See "Found, not fixed".

## Declared deviations
- **None from the spec.** The "follow the dispatch ruling" points were built as ruled:
  - **Contract 6 → W3-15:** the seven remarks, comment lines only.
  - **Contract 7 → W3-17, W3c-13 and R-D92:** no engine change and no QUAL row; the remarks say the absence path has no service caller.
  - **Contract 8 → W3-16:** the two files deleted whole.
- **Two small choices beyond the letter of the contract:**
  - The remark at `Program.cs:45` was rewritten rather than deleted, because it also says what `/execute` is for.
  - The control loop's step numbers were renumbered.

## Not built / not checked
- **Not run here (Docker/Smoke, CI only):** Smoke; `OrchestratorTaskReadAuthorizationTests`; and `TimeProviderRegistrationHostTests.Orchestrator_HostStarts_ValidatorResolves`, which is the proof that the host still builds its services without the pipeline.
- **No new tests from me.** The RED-first facts are TASK-15074-T's.
- **No 410 status and no dedicated message** (contract 3's reasoning: one gate, one answer shape).
- **Engine surfaces of contract 7 unchanged:** `evaluate-flex`, the absence neither-branch (TASK-15093 removes it), and `GET /api/absences`.
- **`tools/check_docs.py` not run** (CI only); I read the relevant check instead (see QUAL-262 above).

## Found, not fixed
1. **`GET /api/absences/{employeeId}` has no consumer** (`TimeEndpoints.cs:73`). After this change no screen or service calls it; only tests and the generated type files do. W3-17 keeps it, recorded on QUAL-262.
2. **`/api/rules/evaluate-flex` has no caller in `src`** (RuleEngine `Program.cs:80`). Same disposition as item 1.
3. **`docker/docker-compose.yml:77` `ServiceUrls__Backend` is now dead config.** Its only reader was `WeeklyCalculationPipeline.cs:29`. Fix: delete 1 line, in a file only the Orchestrator may edit. The correct behaviour is not in doubt, so this fits the owner's rule of 2026-12-19 (fix in-sprint by the Orchestrator's decision).
4. **Three remarks still name the "Orchestrator pipeline"** as a caller of `NORM_CHECK_37H`: `NormCheckRule.cs:17`, `:27` and `RuleRegistry.cs:48`. The only Orchestrator path left is the `rule-evaluation` task. Fix: 3 comment lines.
5. **Pre-existing, Low: the `external-integration` arms in the Orchestrator are unreachable.** They are `OrchestratorControlLoop.cs:177`, `OutputValidator.cs:29`, and `TaskDispatcher.cs:19` and `:45`. The control loop's only caller is `/execute` (`Program.cs:69`), which never allowed that type. About 10 lines, plus `TaskDispatcherTests.cs:50`, `:81`. Not caused by this task.

## Shortcuts taken
- None new.
- **Closed:** QUAL-262's pipeline site (`WeeklyCalculationPipeline.cs:95`). Close its register row and the comment in the same merge.

## Gate results
1. **Build** (`dotnet build StatsTid.sln -m:2`): exit 0, 0 errors, 145 warnings (baseline 145). Unique sites: CA2100 114 (the cap), CS0618 1, CS0108 1. No new warning.
2. **Unit:** 13 failed, 2472 passed, 2485 total. The 13 are the predicted set.
   - **Regression `Category!=Docker`:** 220/220.
   - **DemoSeed:** 203/203.
3. **GOLDEN-CHECK** against `a97bdab1` and against `bcdec0e3`: empty.
4. **Scope diffs:** `git diff --stat a97bdab1 HEAD -- frontend docs docker tools` is empty. Outside `src/Orchestrator`, only granted comment lines and the two granted deletions changed.
5. **Searches at the tip:**
   - **RETIRE-CHECK:** only the allow-list (entries 1, 2, 3, 4 and 6).
   - **BLOCK-CHECK:** only `BackdateWorklistS144SchemaTests.cs:66`.
   - **Widened spelling check:** only the two PreWaveOne fixtures.

The restart notes are in `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\task-15074\report.md` and `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\task-15074\REPORT-final.md`.
