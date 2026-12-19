TASK-15060-T-REPORT

All five proofs are written and passing, with one exception: the two new spec-runtime facts are red until the REGEN, by design. No Docker fact has run on Docker; every one is CI-pending. I ran them on a throwaway local PostgreSQL 16 cluster on port 55656, in a detached probe worktree.

**First action.** `git log --oneline -3` showed `1ca3cb07` on top and the status was clean. Local master was not fast-forwarded: R-D75 fixes the base. I made seven commits (`099bad5f`, `db36f3bc`, `83992be5`, `071a9551`, `0b151dec`, `9060cb21`; the sixth is the label commit). I did not merge or push, and every commit is signed with my own model line, Sonnet 5.5.

## Facts (all Docker-gated and CI-pending unless marked)

Every Docker fact is F: at `bac5e7bb` no route or table exists, so each request answers 404 and the assertion fails.

| Fact | Facts | Where |
|---|---|---|
| 1 | `OwnBalance_IsRefused403_ForEveryRole_NothingWritten`, six rows: leader, LocalHR and GlobalAdmin, each on grant and revoke | `FlexCap/FlexCapExceptionTests.cs` |
| 1 | `OwnBalance_IsRefusedWithoutWaitingForTheLock`, grant and revoke: answers 403 while the test holds the pay-inputs lock | same |
| 2 | `StandIn_MayDecideForTheLeadersReports_ButNotOnTheLeadersOwnBalance` | same |
| 3 | `Employee_…`, `LocalLeaderInScopeWithoutAnEdge_…`, `LocalHrWhoseScopeDoesNotCoverThePerson_…`: each refused 403 on read, grant and revoke | same |
| 4 | `DesignatedApprover_…ViaTheManagerPath`, `LocalHrInScope_…ViaHrScope`, `BothArmsAdmit_…ManagerPath`, `Read_AdmitsExactlyWhomTheWritesAdmit_…` | same |
| 5 | `SecondGrantWhileActive_Is409`, `Revoke_WithAStaleIfMatch_Is412`, `Revoke_RefusalOrder_404Then409Then412_AndMissingIfMatchIs428`, `ARevokedException_Stays_…`, `Grant_ValidatesTheMonth_AndAcceptsTheBorders`, `DepartedPerson_TheManagerActsUntilDay5_HrFromDay6` | same |
| 7 | Five worklist facts: March; March and April; February; May lists nothing; revoke as a second trigger | same |
| 8 | `EachWrite_AppendsOneEvent_AndOneAuditRow_OfTheHrScope`, `EachWrite_ByTheDesignatedApprover_RecordsTheManagerPath_…` | same |
| 8 | Three Unit mapper facts, kind N, run locally: grant, revoke, and null tolerance | `tests/StatsTid.Tests.Unit/AuditMappers/FlexCapExceptionChangedAuditMapperTests.cs` |
| 6 | Four Docker facts: grant and revoke each wait first holding nothing else, and each takes the locks in order pay-inputs, tree, unit-org (read from `pg_locks`) | `Concurrency/PayInputsLockCensusTests.cs` |
| 10 | `Summary_Get200_ExceptionCapState_…` and `TeamOverview_RecordedRow_ExceptionCapState_…` | `S120BalanceSpecRuntimeTests.cs`, `S116ApprovalSpecRuntimeTests.cs` |
| Races | Six facts (below) | `FlexCap/FlexCapExceptionRaceTests.cs` |

The shared helpers are in `FlexCap/FlexCapExceptionWorld.cs`. TASK-15061-T adds its facts to the same `FlexCapExceptionTests` class.

**Expected values.** Each comes from the spec (ADR-043 D3 and D6, RES-003, W2e-6, -11, -12) and the pasted rulings. The self-refusal reason is the literal from R-D75. Years 1 to 9999 and the day-5 and day-6 grace come from the approve route's rule.

**Four-eyes and role floor.**
- Own balance, via a leader with an edge, a LocalHR in the person's organisation, and a GlobalAdmin: 403 with the one date-free reason. Nothing is written: exception rows, events, audit rows, worklist rows, users version, and no row or advisory lock left behind.
- Stand-in: 201 for the leader's report, 403 on the leader's own balance.
- Employee, a LocalLeader in scope without an edge, and a LocalHR of another organisation: 403 on read, grant and revoke, with date-free bodies.
- Approver: 201 then 200 (`MANAGER_PATH`). HR in scope: 201 and 200 (`HR_SCOPE`). When both arms admit, the recorded arm is `MANAGER_PATH`, on the row, the event and the audit details.
- Departed person (last day Wednesday 4 March 2026): the manager is admitted at day 5 (Monday 9 March) and refused at day 6 (Tuesday 10 March); HR is admitted at day 6.

**The census.** The new row is `FlexCapExceptionEndpoints.cs`, Exclusive, 2, `EXCLUDED: a cap exception is not allocation`, labelled `// S150 W2e-6, R-D75`. The totals read 23 exclusive and 3 shared. That is derived from TASK-15060's two write routes, and the read route takes no lock.

**G1 diff.** `git diff --stat bac5e7bb HEAD` shows `G1-events.golden | 2 ++`, 2 insertions and 0 deletions. The added lines are `FlexCapExceptionChanged` and `FlexCapExceptionChanged#nulls`. I re-captured by deleting the data file, running the fact and copying the capture unedited.

## Race facts

All six are F, and an HTTP interleaving can force every one. The facts hold the pay-inputs lock, observe the request waiting on it in `pg_locks`, change the world, then release.
1. Grant when the approver's authority ends while it waits: 403, nothing written.
2. Revoke when the authority ends: 403, the exception stays ACTIVE.
3. Grant when the person moves organisation: 409 with the one-member SEC-062 body.
4. Revoke when the person moves organisation: 409, the exception stays ACTIVE.
5. Two grants at once: {201, 409}, one row, one event.
6. Two revokes at once: {200, 409}.

Not built: a fact that "today" is read once per handler, before the retry loop. Nothing over HTTP can force a clock change between attempts. The day-5 and day-6 hosts only pin that the authority date is the injected Copenhagen day.

## The probe (fact 10)

In probe copy `p15060t` only, never committed, I ran `dotnet run --project src/Backend/StatsTid.Backend.Api -- --openapi`, which wrote a regenerated `docs/api/openapi.json`. Both new facts and a probe-only fact (`capState` replaced with `BOGUS`) passed 3 of 3. The matcher refused the bogus state and the message named `BOGUS`. The probe edits were reverted.

Against the committed spec, both facts are red, as designed: "runtime value EXCEPTION is NOT in the schema's enum set […five states]". They go green with the REGEN.

## Mutations (task-local, local cluster, compound groups)

I did not name any plan mutation. These are `15060-T/L-n` ids, and each was run in the detached worktree and reverted.

| id | Change | Reds |
|---|---|---|
| L-1 | mapper drops `decidedVia` | Unit: Grant, Revoke (2 red) |
| L-2 | mapper files the row under the actor's organisation | Unit: all 3 |
| L-3 | revoke self guard dropped | own-balance revoke rows ×3, and revoke without waiting |
| L-4 | grant self guard dropped | own-balance LocalHR and GlobalAdmin grant rows, and grant without waiting |
| L-5 | self guard moved after the pay-inputs lock | both without-waiting rows, plus the Leader grant and revoke rows |
| L-7 | `mv.absent_approver_id <> e.user_id` deleted from the authority SQL | the stand-in fact |
| L-8 | org-scope floor lowered to LocalLeader | the three role-floor facts on read, and the read fact |
| L-9 | arms swapped | `DesignatedApprover`, `LocalHrInScope`, `EachWrite…` ×2, `BothArmsAdmit`, `ARevoked…`, `Departed…`, `StandIn` |
| L-10 | HR scope recorded whenever the org-scope arm admits | `BothArmsAdmit` |
| L-11 | read skips the authority check | read fact, `LocalHrWhoseScope…`, `LocalLeaderInScope…` |
| L-12 | token judged before status | stale second revoke answers 412 |
| L-13 | worklist reach cut at the exception month's start | four worklist facts red |
| L-14 | worklist lower bound dropped | `Grant_ForMay…` |
| L-15 | in-lock predicate skipped | both authority-loss races |
| L-16 | drift compare deleted | both organisation-move races |
| L-17 | existing-ACTIVE check dropped | `SecondGrant` (500), `TwoGrantsAtOnce` |
| L-18 | revoke status check removed | `Revoke_RefusalOrder…`, `TwoRevokesAtOnce` |
| L-19 | pay-inputs lock moved after the tree lock | `WaitsFirst` ×2, `TakesPayInputs_ThenTree_ThenUnitOrg` ×2, the race and two-at-once facts, `Grant_ForMay…` (L-19 ran together with L-14) |

L-13 as first planned (reach bounded to the exception month with `AddMonths(1)`) did not turn the worklist facts red. The repository extends a bounded upper limit to the settling week, so April stayed in. I changed the mutation to `toExclusive: from`.

## Local PostgreSQL evidence

- Cluster `t15060t` on port 55656, own data folder. `init.sql` applied with exit 0 to a check database. I never ran the three port-5432 classes. The cluster was stopped and deleted, and the probe worktree removed and pruned.
- Run r1: 39 of 39 green (`FlexCapException*` plus the four census Docker facts).
- Run r2: 85 of 87 green. The two reds are the spec-runtime facts. The `PayrollExportRecordCheckTests`, `HarnessDdlMatchesInitSqlTests`, and the other S120 and S116 facts were green.

## Re-pins (fact 12) and item 11

| Red from TASK-15060's list | Cause | After |
|---|---|---|
| Unit G1 serialize fact | new key `FlexCapExceptionChanged` | green after the 2-line re-capture |
| Unit G1 coverage fact | same key | green |
| `EveryPayInputsLockCallSite_HasADisposition` | `FlexCapExceptionEndpoints.cs` ×2 | new row, 23 and 3, green |
| `PayrollExportRecordCheckTests.ExceptionCapState_…` | CHECK now admits `EXCEPTION` | reversed (R-D53 Ruling 1, W2e-7, R-D73) |
| `HarnessDdlMatchesInitSqlTests` | harness copy listed five states | `PayrollExportRecordsTestSchema.cs:56` now lists six |

No other red appeared.

## Declared deviations

- **Rename:** `ExceptionCapState_IsRefused_UntilTheExceptionWorkAddsIt` is now `ExceptionCapState_IsAccepted`.
- **Added:** `ExceptionCapState_WithRemovedHoursAboveZero_IsAccepted`. No `…_WithRemovedHours_RefusedByCheck` fact exists (R-D73 item 3).
- **Bounded runs:** the facts judging waiting requests use a 30-second bound per request.

## Brief contradictions

- **Mutation ids:** the brief pointed at plan mutations, but the plan has none for W2e, so I used `15060-T/L-n`.
- **L-13:** the brief's example "reach bounded to the exception month" cannot be expressed as an upper bound (see above).
- **Fact 1 "no row lock left behind":** a finished request can only prove this by `FOR UPDATE NOWAIT` and a free pay-inputs lock. The facts that the self refusal never waits for the held lock cover the rest.
- **TASK-15060's report:** it says the manager path was checked on separate connections in the approve route; I only pinned the as-built behaviour.

## Not built or not checked

- Every Docker fact above is CI-pending until a CI run shows it green.
- The spec-runtime facts are red on this branch until the REGEN; the post-REGEN green is proved only in the probe.
- No separate fact that "today" is read once per handler.
- Python gates (`check_docs`, the OpenAPI convention and sync) are not run here.
- The compound mutation groups attribute reds by fact name, not one mutation per run.

## Found, not fixed

- The stale remarks TASK-15060 reported (`ReportingLineRepository.cs:776-781`, `TreeRootDriftRetry.cs:10`, `ApprovalSelfGuard.cs:18`) are the Orchestrator's merge items. So are `tools/openapi-bodyless-declared.txt` (the revoke route) and `docs/generated/db-schema.md`.
- Year 9999, month 12 grants correctly (201), but a bounded worklist reach computed with `from.AddMonths(1)` throws for that month. That is not production code, only an artefact of my mutation.

## Shortcuts taken

None.

## Gate results (HEAD `9060cb21`)

1. `dotnet build StatsTid.sln -m:2 --no-incremental`: 0 errors, 145 warnings (baseline 145).
2. Unit 2536 of 2536 (baseline 2533 plus 3 mapper facts). DemoSeed 203 of 203. Regression `Category!=Docker` 220 of 220, with the census at 23 exclusive and 3 shared. The new Docker facts do not count toward 220: they are Docker-trait.
3. GOLDEN-CHECK against `bac5e7bb`: prints only `G1-events.golden | 2 ++`.
4. `git diff --stat 1ca3cb07 HEAD -- src docker tools frontend docs` prints nothing.
5. Disk: 2.9 GB free at the end; the lowest value I saw was 2.4 GB.

**Docker facts for the checkpoint run, by name:**
- **FlexCap classes:** every fact in `FlexCapExceptionTests` and `FlexCapExceptionRaceTests`.
- **Four census facts:**
  - `FlexCapExceptionGrant_WaitsFirst_HoldsNothingElse`
  - `FlexCapExceptionRevoke_WaitsFirst_HoldsNothingElse`
  - `FlexCapExceptionGrant_TakesPayInputs_ThenTree_ThenUnitOrg`
  - `FlexCapExceptionRevoke_TakesPayInputs_ThenTree_ThenUnitOrg`
- **Two spec-runtime facts** (red until the REGEN):
  - `Summary_Get200_ExceptionCapState_FlexOutcomePopulatedThroughTheMatcher`
  - `TeamOverview_RecordedRow_ExceptionCapState_FlexOutcomeThroughTheMatcher`
- **Two CHECK facts:**
  - `ExceptionCapState_IsAccepted`
  - `ExceptionCapState_WithRemovedHoursAboveZero_IsAccepted`

Report progress log: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15060-T-report.md`. Worktree: `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2e-15060`.