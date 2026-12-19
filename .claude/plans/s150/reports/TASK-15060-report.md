TASK-15060-REPORT

**In brief.** A manager can now record a flex-cap exception: for one person and one month, the cap test at the end of that month should keep the hours above the cap instead of removing them (ADR-043 D6, HRP-029). This change adds:
- the database table for the decision;
- three API routes to read, grant and revoke it;
- the event and audit row every grant and revoke writes;
- the HR worklist entries for months that were already sent to payroll.

The payroll record's cap-state check (a database CHECK constraint) and the balance screens' served cap state both accept the sixth state, `EXCEPTION`. Pay does not act on an exception yet; that comes with TASK-15091 and TASK-15061 (the W2e-15 window).

The build is clean. The only red tests are the three the brief predicted, and they are TASK-15060-T's to fix. `init.sql` and the demo seed both apply cleanly on a throwaway local PostgreSQL 16. I also ran the built backend against that database and called every route to check each answer.

## First action
- **Worktree and branch.** `.claude/worktrees/w2e-15060`, branch `s150-15060`, HEAD `bac5e7bb`, nothing uncommitted.
- **Not fast-forwarded.** Local master is `dc88dc11`, two commits ahead, but they only touch `docs/sprints/SPRINT-150.md`. The dispatch fixes the base at `bac5e7bb` and the gate diffs against it, and no file under `src`, `tests`, `docker`, `frontend` or `tools` differs.
- **Commits on the branch:**
  - `d0883701`: `init.sql`
  - `30b5b890`: the served outcome (carry C-1)
  - `9d3454db`: the route file, repository, event, audit mapper and worklist kind
  - `54bee92d`: each route takes the pay-inputs lock itself
  - `1ca3cb07`: a comment fix

## What changed
- `docker/postgres/init.sql`:
  - lines 1021-1050: the new table `flex_cap_exceptions` and its index;
  - lines 4853-4860: the remark;
  - line 4937 (the table's CREATE) and line 5506 (the S146 segment): the cap-state list.
- `src/Backend/StatsTid.Backend.Api/Contracts/BalanceResponses.cs`:
  - lines 89-102: the `CapState` and `CapRemovedHours` remarks;
  - lines 121-123: the authority comment and `[AllowedValues]`.
- `src/Infrastructure/StatsTid.Infrastructure/FlexLedgerReadRepository.cs` lines 29-46: remarks only.
- `src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs`:
  - lines 147-153: the class summary;
  - lines 250-260: the new kind;
  - lines 272-273: `IsKnown`;
  - lines 559-560: the block arm;
  - lines 2475-2514: `WriteForFlexCapExceptionChangeAsync`.
- `src/SharedKernel/StatsTid.SharedKernel/Events/BackdateWorklistRowCreated.cs` lines 51, 62-63 and 90-91: remarks only.
- `src/Infrastructure/StatsTid.Infrastructure/EventSerializer.cs` line 237: one map line.
- `src/Backend/StatsTid.Backend.Api/Program.cs`:
  - line 157: the repository;
  - lines 455-456: the mapper and its `RegisteredAuditEventType`.
- `src/Backend/StatsTid.Backend.Api/ApiEndpoints.cs` line 38: one `Map…` line.
- New files:
  - `src/Backend/StatsTid.Backend.Api/Endpoints/FlexCapExceptionEndpoints.cs`
  - `src/Backend/StatsTid.Backend.Api/Contracts/FlexCapExceptionResponses.cs`
  - `src/Infrastructure/StatsTid.Infrastructure/FlexCapExceptionRepository.cs`
  - `src/SharedKernel/StatsTid.SharedKernel/Events/FlexCapExceptionChanged.cs`
  - `src/Backend/StatsTid.Backend.Api/AuditMappers/FlexCapExceptionChangedAuditMapper.cs`

## The record as built
- **The table `flex_cap_exceptions`:**
  - `exception_id` UUID primary key;
  - `employee_id` TEXT, foreign key to `users`;
  - `year` and `month` INT;
  - `status`, `ACTIVE` or `REVOKED` (`flex_cap_exceptions_status_check`);
  - `decided_by`, `decided_via` and `decided_at` (`decided_via` is `HR_SCOPE` or `MANAGER_PATH`, `_decided_via_check`);
  - `revoked_by`, `revoked_via` and `revoked_at` (`_revoked_via_check`);
  - `version` BIGINT, default 1.
- **Its other CHECKs:**
  - `flex_cap_exceptions_month_range`: year 1 to 9999, month 1 to 12;
  - `flex_cap_exceptions_revoke_paired`: an `ACTIVE` row has all three revoke columns null, a `REVOKED` row has all three set.
- **The index:** `idx_flex_cap_exceptions_active` on (`employee_id`, `year`, `month`) where `status = 'ACTIVE'`, so at most one active exception per person and month.
- **No `_audit` table (W2e-4).** No statement deletes a row; the only update is the revoke.
- **The payroll record's CHECK** (`payroll_export_records_balances_paired`): `EXCEPTION` is added to the cap-state list in both places. There is **no "removes nothing" clause** (R-D73 item 3, R-D74), so a record may carry `EXCEPTION` with removed hours above 0. The remark now lists six states, says what `EXCEPTION` means, and says it can carry removed hours from an earlier test just before an exit.

## The routes
All three require the `LeaderOrAbove` role. The self check's reason, word for word: `A flex cap exception cannot be decided on one's own balance; another approver must decide it`. It comes with one WARNING log line under category `StatsTid.Backend.Api.Endpoints.FlexCapExceptionEndpoints.SelfChange`, clause `self-change`.

**Authority checks, in order:**
1. **The role floor**, `LeaderOrAbove`, applied by the framework. An employee gets 403 here.
2. **The self check** (W2e-11): `ApprovalSelfGuard.IsSelf(actor, employeeId)`, before anything is read (`FlexCapExceptionEndpoints.cs:282`). It applies to every role, GlobalAdmin included.
3. **"Today"**, read once per handler (PAT-028).
4. **The admission** (`AdmitAsync`, `:305`):
   - first `ValidateEmployeeAccessIncludingTerminatedWithOrgAsync(actor, id, LocalHR)`, the org-scope arm;
   - if that refuses, `IsEffectiveApproverOrUnitLeaderAsync(actorId, id, asOf: today)` on its own connection: the designated approver, a stand-in or a unit leader. A departed person's manager grace is decided here too;
   - if both refuse: 403 with the org-scope check's own date-free reason.
5. **Writes only:** the locked steps described under "The transaction".

**The routes:**
- **GET `/api/flex-cap-exceptions/{employeeId}?year=&month=`**
  - Returns the person's exceptions, active and revoked, ordered by month. Year and month are both given or both left out.
  - Answers: 200 with a bare array; 403 for self or not admitted; 400 when only half a month is given (`REQUIRED`) or a value is out of range (`OUT_OF_RANGE`).
  - It admits exactly whom the writes admit (ADR-027 D13).
- **POST `/api/flex-cap-exceptions/{employeeId}`**, body `{ year, month }`
  - Answers: 201 with the exception and `ETag` = its version; 403; 400 (`REQUIRED` or `OUT_OF_RANGE`); 409 naming the existing `exceptionId` when an active one exists for that month; 409 on organisation drift (SEC-062).
  - Any month may be granted, past, current or future.
- **POST `/api/flex-cap-exceptions/{employeeId}/{exceptionId:guid}/revoke`**, no body, `If-Match` required
  - Under the lock the checks run in this order: 404 (the person has no such exception), 409 (already revoked), 412 (stale version). On success: 200 with the row and `ETag` = its new version.
  - Other answers: 403, 428 (no `If-Match`), 409 on drift.
  - Whoever holds the authority today may revoke, not only the person who granted.

## The transaction
- **Lock order, W2e-6 (b)**, run inside `TreeRootDriftRetry.RunAsync` at READ COMMITTED, stated:
  1. the pay-inputs lock, exclusive, the first statement, taken by each route itself (`:144`, `:227`);
  2. `AcquireTreeLockForEmployeeIncludingTerminatedAsync` (`:339`);
  3. the SEC-062 drift guard, only for an actor the org-scope arm admitted, via `OrganisationDriftGuard.RefuseAsync` (`:346`);
  4. `AcquireUnitOrgLockAsync` (`:349`);
  5. the combined predicate, evaluated once on the transaction (`:353`). An actor admitted only through the manager path is refused if it is now false. Its answer is recorded as the authority arm: `MANAGER_PATH` when it holds, else `HR_SCOPE` (W2e-12);
  6. the exception row `FOR UPDATE`;
  7. the write, the outbox event, the audit row and the worklist rows; then commit.
- **No `users` row lock.** No `employee-` lock either: an exception is not quota allocation, so nothing is re-derived. The endpoint file's summary says so.
- **Checked against Block C:**
  - All 26 pay-inputs lock sites take the lock as their transaction's first statement. I checked the heads of AdminEndpoints 1032, 1877 and 3058, AgreementConfigEndpoints, ConfigEndpoints, PositionOverrideEndpoints and SettlementReversalService.
  - The tree and `unit-org-` holders (ReportingLineEndpoints, UnitEndpoints, the approve, reject and reopen routes) never take the pay-inputs lock.
  - The order pay inputs, tree, `unit-org-` matches the user edit's.
  - **No inversion found. No STOP.**
- **R-5a-94's deadlock class: no.** My writer holds no `users` row `FOR UPDATE`. It touches the person's `users` row only as a foreign key, which takes the weak `FOR KEY SHARE` lock:
  - **First touch:** the grant's insert into `flex_cap_exceptions` (`FlexCapExceptionRepository.cs:99`), made before any worklist row. The revoke's update does not change the key, so it takes no such lock.
  - **Second touch:** each new worklist row's insert (`HrBackdateWorklistRepository.cs:1356`/`:1369`). Appending to an existing row does not touch the key.
  - **Why no cycle:**
    - The holders that lock the `users` row and then write worklist rows either take the pay-inputs lock first, so they take turns with mine (the users PUT with an organisation or agreement change, the HR-facts writer), or write settled-year rows only (the on-behalf Skema save, R-5a-85). My writer writes only exported-month rows.
    - A users PUT without such a change writes no worklist rows.
    - So my writer can wait behind one of them, but none of them waits on mine.

## The worklist hand-off
- **The kind:** `FLEX_CAP_EXCEPTION_CHANGE`, in `IsKnown`, with an explicit `RecalcBlockedByForTrigger` arm that returns null.
- **The reach:** every month of the person already sent to payroll, from the exception's month on, with no end: `WriteForExportedMonthsAsync(…, from: first day of the month, toExclusive: null)`. No settled holiday year.
- **The trigger:** its effective-from is the month's first day; its event is the write's own `FlexCapExceptionChanged`.
- **Grant and revoke both list.**

## The event, the audit row, the catalog row
- **The event:** `FlexCapExceptionChanged` on the stream `flex-cap-exception-{employeeId}`, carrying the row after the write. Members:
  - `EmployeeId`, `ExceptionId`, `Action` (`GRANTED` or `REVOKED`);
  - `Year`, `Month`, `Status`;
  - `DecidedBy`, `DecidedVia`, `DecidedAt`;
  - `RevokedBy`, `RevokedVia`, `RevokedAt` (all three nullable);
  - `VersionBefore` (nullable), `VersionAfter`.
- **The audit row:** written in the same transaction, targeting the person's organisation as the tree lock returned it.
- **Catalog row** for `docs/operations/audit-projection-catalog.md`:

| Event | Scope | Org resolution | Subject | Payload keys | Mapper kind |
|---|---|---|---|---|---|
| `FlexCapExceptionChanged` | TENANT_TARGETED | `employee → users.primary_org_id` as the in-transaction tree lock returned it, terminated-inclusive (context) | `employee_id` | `{employeeId, exceptionId, action, year, month, status, decidedBy, decidedVia, decidedAt, revokedBy?, revokedVia?, revokedAt?, versionBefore?, versionAfter}` | interface (`FlexCapExceptionChangedAuditMapper`; emitted by the flex-cap exception grant and revoke routes, inline row) |

## The served outcome
- `FlexOutcomeInfo.CapState`'s `[AllowedValues]` now has six states, `EXCEPTION` included.
- The authority comment now reads: "the CHECK … which admits these six states; EXCEPTION is the manager's exception's (ADR-043 D6)".
- **The remarks**, in both `BalanceResponses.cs` and `FlexLedgerReadRepository.cs`:
  - `EXCEPTION` is the month-end test of a month holding an exception: it would have removed hours above the plus cap and kept them;
  - removed hours can be above 0 under `EXCEPTION` too, from a test just before an exit (OQ-W2e-1 = (b)).

## The censuses
- **`PayInputsLock.Acquire`:** **23 exclusive and 3 shared**, plus 5 doc-comment hits (EmployeeConsumptionLock.cs:43, PayrollExportRecordRepository.cs:32 and :172, PeriodCalculationService.cs:1134 and :2328).
  - Mine (authorized): `FlexCapExceptionEndpoints.cs:144` and `:227`.
  - The other 24 are unchanged.
- **`WorklistTriggerKinds.|RecalcBlockedByForTrigger`:** 78 hits become 82.
  - Mine (authorized): `HrBackdateWorklistRepository.cs:258`, `:560`, `:2486` and `:2511`. `IsKnown` at `:273` uses the bare name, so the pattern does not match it.
  - The other 78 are unchanged: each caller names its own kind, and `BackdateWorklistEndpoints.cs:367` derives null for mine.
- **The five-state / `EXCEPTION` census:** 20 hits become 31.
  - Mine (16 lines): init.sql 4853, 4857, 4937, 5506; BalanceResponses 91, 98, 99, 122, 123; FlexLedgerReadRepository 32, 41, 43; HrBackdateWorklistRepository 260; BackdateWorklistRowCreated 51, 63, 91.
  - Unchanged and unrelated (the word "exception"): init.sql 422 and 589; the four `RAISE EXCEPTION` lines (4289, 4352, 5064, 5437); HrFollowUpApprovalResponses.cs:23; ComplianceEndpoints.cs:350; PeriodCalculationService.cs:4751.
  - TASK-15091's: FlexBalanceRule.cs:69 and :329, FlexEvaluationResponse.cs:58.
  - TASK-15061's: PayrollExportGenerated.cs:86, RetroactiveCorrectionRequested.cs:107, PeriodCalculationResult.cs:49.
  - These six still say five states. That is true until an engine emits `EXCEPTION`, so I did not edit them.
- **`ApprovalSelfGuard.IsSelf`:** 15 sites become 16. Mine is `FlexCapExceptionEndpoints.cs:284`, one helper serving all three routes.
- **Backend `Program.cs` mappers:** 179 matching lines become 181 (`:455` mapper, `:456` marker).
- **Tests the change can move:** 22 files. Their causes are in the next section; the rest are listed here.
  - Unchanged: FlexOutcomeSummaryTests, PayrollExportBalancesSchemaTests, FlexRecordingWorld, OkTransitionFlexChainTests, PayrollExportRecordTests, StaleMonthWalkTests, AuditProjectionBackfillIdempotencyTests, FlexLedgerSeed, FlexOutcomeAssert, StubFlexSettlement, BackdateWorklistEndpointTests, HrBackdateWorklistRepositoryTests, WorklistResidualBlockTests, PlanInputsStageOneMembersTests, S150FlexRecordMembersStoredReadTests, BackdateWorklistDerivationTests, BackdateWorklistResidualDerivationTests, WorklistTriggerKindsTests. None of them enumerates the state list or the kind list completely.
  - Moved: G1EventSerializerGoldenTests, PayInputsLockCensusTests, PayrollExportRecordCheckTests and PayrollExportRecordsTestSchema (below).

## The failing tests, for TASK-15060-T
**Seen red locally:**
1. Unit `G1EventSerializerGoldenTests.Serialize_of_the_fixed_instances_of_every_event_type_equals_their_literals`: "not in golden: FlexCapExceptionChanged / FlexCapExceptionChanged#nulls".
2. Unit `G1EventSerializerGoldenTests.The_golden_lines_are_exactly_two_for_every_key_of_the_event_type_map`: the new key.
3. Regression `PayInputsLockCallSiteCensusTests.EveryPayInputsLockCallSite_HasADisposition`: "FlexCapExceptionEndpoints.cs Exclusive x2 (table: 0)".

**Expected red in CI (Docker; not run here):**
4. `PayrollExportRecordCheckTests.ExceptionCapState_IsRefused_UntilTheExceptionWorkAddsIt`: `EXCEPTION` is now accepted (W2e-7; by R-D73 the removed-hours fact becomes "accepted").
5. `HarnessDdlMatchesInitSqlTests.HarnessDdl_Copies_MatchInitSqlSchema("PayrollExportRecordsTestSchema")`: the harness copy still lists five states (`PayrollExportRecordsTestSchema.cs:56`).

**CI gates** (not tests; they go red until the Orchestrator acts):
- `check_openapi_sync`, until the REGEN.
- `check_openapi_convention`, because the revoke has no request body (see the cross-domain needs below).

## Local PostgreSQL evidence
- **The cluster:** PostgreSQL 16, created with `initdb` in my scratchpad, port 55655.
- **Applied:**
  - `init.sql` with `ON_ERROR_STOP=1`: exit 0;
  - `99-demo-seed.sql`: exit 0;
  - `init.sql` run a second time: exit 0.
- **Payroll record, by hand:**
  - `EXCEPTION` with removed 0: accepted;
  - `EXCEPTION` with removed 3.00 and a `LEFT_SCHEME` exit: accepted (no clause);
  - `PAYOUT`: refused by `payroll_export_records_balances_paired`;
  - the stored CHECK definition holds `'EXCEPTION'` once.
- **`flex_cap_exceptions`, by hand:**
  - a grant is accepted;
  - a second active row for the same month is refused by `idx_flex_cap_exceptions_active`;
  - `REVOKED` without the revoke columns is refused by `_revoke_paired`;
  - a full revoke is accepted, and so is a new grant after it;
  - month 13 is refused by `_month_range`;
  - `ORG_SCOPE` is refused by `_decided_via_check`;
  - an unknown person is refused by the foreign key.
- **The repository's SQL**, run with typed prepared parameters as Npgsql sends them: as intended.
- The cluster was stopped and deleted.

## Measured
I ran the built backend DLL against that cluster on port 5199 and called the routes as five seeded users:
- **The users:**
  - `mgr03`, the designated approver of `emp001`;
  - `hr01`, LocalHR over `emp001`'s organisation;
  - `mgr01`, a leader in another organisation;
  - `admin01`, GlobalAdmin;
  - `emp001` itself.
- **Refusals:**
  - self: 403 with the reason above and the WARNING line, for both the leader and the GlobalAdmin;
  - the employee: 403 at the role policy;
  - the outsider: 403 "Actor scope does not cover target organization";
  - 400 `OUT_OF_RANGE` and 400 `REQUIRED`.
- **Grant:**
  - the manager's grant: 201, `ETag "1"`, `MANAGER_PATH`;
  - a second grant for the same month: 409 naming the id;
  - HR's grant: `HR_SCOPE`.
- **Read:** the full list; half a month gives 400.
- **Revoke:** 428, 412, 404, then 200 (version 2, `HR_SCOPE`), then 409.
- **What was written:**
  - 3 outbox events on `flex-cap-exception-emp001`;
  - 3 audit rows, TENANT_TARGETED, organisation STY01, subject `emp001`;
  - the June grant listed June and August but not April; the September grant listed nothing; the revoke appended to both rows;
  - HR's worklist GET shows the new kind with `recalcBlockedBy: null`.
- **The balance summary** served `capState: "EXCEPTION"`.
- **The OpenAPI spec**, generated into the scratchpad (docs untouched): three typed operations, and `FlexOutcomeInfo.capState` has six values.
- The backend was stopped afterwards.

## Brief contradictions
1. **The tree-lock helper has an allowlist.** W2e-6 and contract 6 point to `AcquireTreeLockForEmployeeIncludingTerminatedAsync` without saying that `ReportingLineRepository.cs:776-781` restricts it: "Allowlist-restricted (R9c). Exactly three callers, all in ApprovalEndpoints … Do not call it from anywhere else without an explicit allowlist ruling". I took W2e-6's explicit naming as that ruling. The remark is now false.
2. **The pay-inputs lock grep.** The brief's `git grep "PayInputsLock.Acquire"` also matches 5 doc-comment lines. The 21 / 3 (now 23 / 3) are counts of call sites.
3. **Where the approve route evaluates the predicate.** Contract 6(b) says the combined predicate is "evaluated under those locks". The approve route does that on a separate pooled connection (`ApprovalEndpoints.cs:563-565`). See deviation 1.

## Declared deviations
Each "follow the dispatch ruling" point, as built:
- W2e-3: the extra files are granted, each edited only at the lines named (`EventSerializer.cs` is one line with a trailing comment).
- W2e-4: no `_audit` table.
- Ruling 5: no CHECK clause (R-D73 item 3).
- W2e-6: (b), in the fixed order.
- W2e-7: the harness copy and the reversed fact are TASK-15060-T's.
- W2e-11: the self check runs first.
- W2e-12: `decided_via` and `revoked_via`, as columns and event members, CHECKed.
- W2e-2: the REGEN is the Orchestrator's, on this branch.

Departures:
1. **The predicate under the locks runs on my transaction.** I used the `(conn, tx)` overload of `IsEffectiveApproverOrUnitLeaderAsync` rather than the approve route's own-connection overload. It is the same decision function. The gain: the request does not need a second pooled connection while it holds the global exclusive lock.
2. **"Today" is read before the retry loop.** It is read once per handler, outside `TreeRootDriftRetry.RunAsync`. The approve route reads it inside its loop.
3. **Each route takes the pay-inputs lock itself** and then calls a shared helper that starts at the tree lock (the HR-facts shape). So the census counts two sites, not one.
4. **When both arms admit,** for example HR who is also the designated approver, the recorded arm is `MANAGER_PATH`. This follows the approve route's labelling.
5. **The revoke's refusal order** is 404, then 409, then 412.
6. **Year 1 to 9999** is checked by the route (`OUT_OF_RANGE`) and by a database CHECK. This is the date type's limit, not a business rule.
7. **The audit row's target organisation** is the one the tree lock returned; no extra read.
8. **Not fast-forwarded to `dc88dc11`** (records only; the dispatch fixes the base).

## Not built / not checked
- **Not built:** a bulk or date-range exception; a reason field; refusing an exception that cannot change anything (a month with no cap, or off the scheme); HR's own screen (TASK-15095); any screen (TASK-15062); pay reading the exception (TASK-15091 and TASK-15061).
- **Not run:**
  - Docker facts and CI;
  - the race facts (drift guard, a revoke racing the predicate) beyond reading the code;
  - check_docs, convention and sync gates (Python is not installed here).
- **KB entries.** ADR-007, ADR-009, ADR-035, RES-003, ADR-026 and ADR-018 arrived as placeholders, not pasted text. I followed the code precedents and the rulings pasted in the brief.
- **A self request with a broken body.** If the body is missing or malformed, the framework answers 400 before the self check runs. This is the same for every route that binds a body (for example the HR-facts PUT).

## Found, not fixed
These are stale or incomplete remarks outside my files:
- `ReportingLineRepository.cs:776-781`: "Exactly three callers". There are now four.
- `TreeRootDriftRetry.cs:10`: its list of callers is incomplete.
- `ApprovalSelfGuard.cs:18`: "applied at the three manager-decision endpoints" is incomplete.
- `FlexBalanceRule.cs:69`: "A manager's exception … is not built". This is TASK-15091's to rewrite.

## Shortcuts taken
None. No `shortcut(pending)` comment.

## Cross-domain needs (for the Orchestrator)
1. **`tools/openapi-bodyless-declared.txt`:** add `POST /api/flex-cap-exceptions/{employeeId}/{exceptionId}/revoke`, with the REGEN. The revoke takes no body; without the line the convention gate fails.
2. **REGEN** on this branch after TASK-15060-T.
3. **`docs/generated/db-schema.md`:** hand-sync the new table and the CHECK change.
4. **The catalog row** above.
5. **The three stale remarks** under "Found, not fixed", and recording the R9c allowlist extension.
6. **TASK-15062:**
   - add a Danish label for `FLEX_CAP_EXCEPTION_CHANGE` in `WorklistList.tsx`. The mapping at lines 109-110 shows no label for it today;
   - the `EXCEPTION` line in `BalanceSummary.tsx`.

## Gate results (HEAD `1ca3cb07`)
1. **Build** `dotnet build StatsTid.sln -m:2 --no-incremental`: exit 0, 0 errors, 145 warnings, the same as the baseline. None are in changed files.
2. **Tests:**
   - Unit: 2531 of 2533; the 2 G1 facts are red, as expected;
   - DemoSeed: 203 of 203;
   - Regression `Category!=Docker`: 219 of 220; the lock census fact is red, as expected;
   - lock census count: 23 exclusive, 3 shared.
3. **GOLDEN-CHECK** against `bac5e7bb`: prints nothing.
4. **Scope:** `git diff --stat bac5e7bb HEAD -- tests frontend docs tools` prints nothing. Under `docker/`, only `init.sql` changed.
5. **`init.sql` and the demo seed** on local PostgreSQL 16: both applied cleanly; the cluster is deleted.
6. **Disk:** 2.9 GB free at the end.

Progress log: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15060-report.md`. Probe outputs are in `C:\Users\b200895\AppData\Local\Temp\claude\s\266079993579\scratchpad\` (`probe15060.out`, `routeprobe.out`, `backend15060.log`).