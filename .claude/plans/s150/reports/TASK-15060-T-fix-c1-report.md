TASK-15060-T-FIX-C1-REPORT

**The gate did not run to completion.** My gate script (`...\scratchpad\t15060t\gate.sh`: build, Unit, DemoSeed, Regression `Category!=Docker`) was stopped by Claude Code because the machine was critically low on memory (the instruction says do not restart on my own). It was stopped at the build step, about 14:35Z. No build or Unit/DemoSeed/Regression `Category!=Docker` result exists for the final tip, so the baselines 145 warnings / 2536 / 203 / 220 / lock census 23 and 3 are **not verified**. Please run the gate, or tell me to. The stale build lock it left (owner `TASK-15060-T build 14:33:27Z`) was mine and I removed it.

What I did check:
- First action: `git log` showed `e1bf60ee` on top and `git status` was clean.
- Final tip is `3d2627c2` (three commits on `e1bf60ee`, each signed Co-Authored-By Claude Sonnet 5.5). Nothing is merged or pushed.
- `git diff --stat e1bf60ee HEAD -- src docker tools frontend docs` printed nothing.
- GOLDEN-CHECK `git diff --stat bac5e7bb HEAD | grep golden` prints only `G1-events.golden | 2 ++`.
- Final `git status --short` is clean: the shim file is deleted, its exclude line is removed from `.git/info/exclude`, and the port-55656 cluster is stopped and deleted.
- Mutations were patch-and-restore: `src` is back to `e1bf60ee` and every mutation patch reverted.
- Disk: 4.5 GB free.

The Docker facts below ran on the local cluster (port 55656). Docker is not run, so all of them are **CI-pending**. Every new Docker fact is kind F by construction (no route exists at `bac5e7bb`), so no base run was needed. Unmutated run `c1b` of the filter `FlexCapException`: **58 of 58 passed**. That filter covers `FlexCapExceptionTests`, the race class, the four lock-census facts and the new spec-runtime class. `c1a`, the first run before my last test edits, had two reds, both fixed or explained:
- The Employee row of the read fact now gets the policy's empty body (fixed in the test).
- `FlexCapExceptionGrant_WaitsFirst_HoldsNothingElse` timed out while other agents loaded the machine. It passed in `c1b`.

## Items 4-12

All edits are under `tests/StatsTid.Tests.Regression/`. Mutation ids continue my `15060-T/L-n` series from L-20; the mutation "red" quoted is what the mutated run answered.

| Item | Fact | Where | Mutation and red |
|---|---|---|---|
| 4 role floor | `Employee_IsRefused403_OnAllThreeRoutes`: an Employee-token caller who is LOCAL_LEADER in the database with the primary edge; asserts 403 with an empty body on read, grant and revoke. | `FlexCap/FlexCapExceptionTests.cs` (`Employee_IsRefused403_OnAllThreeRoutes`), `AssertRefusedOnAllThreeRoutesAsync` | L-20: remove the three `.RequireAuthorization("LeaderOrAbove")`. Red: the read answers 200. |
| 5 read self check | Added Leader, LocalHR and GlobalAdmin `read` rows to `OwnBalance_IsRefused403_ForEveryRole_NothingWritten`, expecting the self reason. | same file, the theory's `InlineData` rows | L-21: delete the read's self check. Red: LocalHR and GlobalAdmin read answer 200; the Leader read answers 403 with "Actor scope does not cover target organiz…". |
| 6 audit organisation | `EachWrite_AppendsOneEvent_AndOneAuditRow_OfTheHrScope` now acts as a LocalHR homed in STY02 with scope over both; asserts `TargetOrgId == STY01`; docstring corrected. | same file | L-22: `ResolvedTargetOrgId: actor.OrgId`. Red: actual `STY02`. |
| 7 body shape | `AssertForbiddenDateFree` asserts the body is exactly `error` ("Access denied") and `reason`, both strings, or, with `policyRefusal`, an empty body. | `FlexCap/FlexCapExceptionWorld.cs` (`AssertForbiddenDateFree`) | Not mutation-tested (see Not built). |
| 8 switched-off person | `SwitchedOffPerson_HrInScopeGrants201_ViaHrScope`: last day 4 Mar 2026, `is_active = FALSE`, LocalHR grants; 201 with `HR_SCOPE`, audit target STY01. | `FlexCap/FlexCapExceptionTests.cs` | L-23: swap to `AcquireTreeLockForEmployeeAsync`. Red: 500 "not found, inactive". |
| 9 look-alike id | `AnIdDifferingOnlyInCaseOrWhitespace_IsRefused403_NothingWritten`, 9 rows (upper, leading space, trailing space, each on read, grant, revoke). The actor is a real LocalHR; the exact id is the control (self reason); the look-alike gets 403 and nothing is written. | same file | No mutation (see below). |
| 10 no actor id | `AToken_WithNoActorId_IsRefused403_NothingWritten`, 3 rows. The harness can mint an empty-`sub` token (`ClientFor(host, "", LocalHR, STY01)`). Asserts 403 and the body exactly `{"error":"Access denied","reason":"No actor identity"}`, nothing written. | same file | L-24: remove the three checks. Red: read 200; grant and revoke 500 ("Worklist trigger requires an actor id"). |
| 11 matcher | New class `S150FlexCapExceptionSpecRuntimeTests`: grant (201), read (200), revoke (200) through `AssertOperationMatchesRuntimeAsync` against the committed spec, with value asserts. | `Contracts/S150FlexCapExceptionSpecRuntimeTests.cs` | L-25: each route answers an object with only `exceptionId`. Red on all 3: "schema lists 'decidedAt' as REQUIRED but the runtime response omits it". |
| 12 remarks | Census remark "21 and 3" is now "23 and 3". Class docstring says the mutations are L-3 to L-5 and L-7 to L-24. | `Concurrency/PayInputsLockCensusTests.cs:1425`; `FlexCap/FlexCapExceptionTests.cs:37-39` | none |

**Item 9, STOP rule.** All nine rows passed unmutated: a token id that differs from the route id only in case or whitespace is refused (403) on read, grant and revoke. No four-eyes hole. I ran no mutation for it, because the property being pinned ("a look-alike id is never resolved to the actor's own record") has no one-line production switch.

**Item 12, `15060-T/L-6`:** it never existed as a mutation. It was a second label of L-5 in a docstring, which my earlier edit script (`t15060t_ed10.mjs`) renamed to L-5. The earlier report's table (`TASK-15060-T-report.md`, line 69) therefore has L-5 and no L-6.

## Not built / not checked
- The gate (see top).
- Item 9 in the opposite direction (token id differs, route id is the real person) was not probed. It is not the four-eyes attack: such an id is no user. It would be admitted through the org-scope arm like any HR actor.
- Item 7 has no mutation of its own. The strict body-shape check only passes for the handler's `error`/`reason` bodies; I did not mutate a refusal to carry `employeeId`.
- L-20 to L-24 ran as one compound group and L-25 as another; reds are attributed by fact name. A mutation-only `CS8604` warning allowance was used for L-24 (removing the check makes the compiler flag a null argument); the real gate build has none.
- No separate "last day just inside the grace" fact for a switched-off person.

## Brief contradictions
- R-D79 says 403 on a missing id "before the self check": the code does this, so there is no contradiction. L-24's red answers differ from my first guess (500 not 201/200) because the worklist hand-off refuses an empty actor.

## Declared deviations
- The look-alike theory (item 9) is nine rows, not "one fact".
- The no-actor-id theory is three rows, one per route.
- Item 6's fact is changed in place, not duplicated.

## Found, not fixed (outside my files, Orchestrator's merge items)
- With the 403 check absent, an empty-id caller reaches the write and the worklist throws after the row change inside the transaction (a 500, rolled back). The check I pinned is what prevents it.
- `tools/check_endpoint_contracts.py` carries a per-route registry (see `:106`) that may want a key for the new spec-runtime class; I did not check.
- Stale remarks: `ReportingLineRepository.cs:776-781`, `TreeRootDriftRetry.cs:10`, `ApprovalSelfGuard.cs:18`; `FlexCapExceptionResponses.cs:13-15` and `FlexCapExceptionRepository.cs:19`, `:21`.

## Shortcuts taken
None.

Report progress log: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15060-T-fix-c1-report.md`. Worktree: `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2e-15060`.