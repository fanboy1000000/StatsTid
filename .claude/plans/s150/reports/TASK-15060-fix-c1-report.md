TASK-15060-FIX-C1-REPORT

**In brief.** The ruling's three production items are done in two commits on `s150-15060`. The build is clean and every local suite is green.
- **Item 1:** a caller whose sign-in token carries no person id is now refused first, before the self check, on all three flex-cap exception routes (read, grant, revoke). It gets 403 "Access denied" / "No actor identity", which is how the approval routes already answer a missing identity. The fallback that would have stored the decider as `"unknown"` is gone, so the record of who granted or revoked always names a real person.
- **Item 2:** the three allowed-value lists in the database table (status, decided via, revoked via) are now written as named table-level checks, the way `_month_range` already was, so the generated schema document will show them. The rules themselves are unchanged. On a local PostgreSQL 16, the old and new `init.sql` stored the same checks and accepted and refused exactly the same rows.
- **Item 3:** two comments now state exactly what the recorded authority means: `MANAGER_PATH` when the manager path held under the locks, else `HR_SCOPE`.

## Each item, file:line
**Item 1, `src/Backend/StatsTid.Backend.Api/Endpoints/FlexCapExceptionEndpoints.cs`:**
- `:66`: `NoIdentityReason = "No actor identity"`.
- `:86-87` (read), `:128-129` (grant), `:218-219` (revoke): `if (string.IsNullOrEmpty(actor.ActorId)) return Forbidden(NoIdentityReason);`, placed before `RefuseSelf`.
- `:176` and `:270`: `actor.ActorId` goes straight to `InsertAsync` / `RevokeAsync`; the `?? "unknown"` is removed.
- `:389`: `RecordAsync` gains a `string actorId` parameter. `:424` passes it to the worklist writer; the third `?? "unknown"` is removed.
- `:24-31`, `:71`, `:107-109`, `:197-199`, `:292-296`: the class summary, the route answer lists and the `RefuseSelf` summary now say the missing-id refusal comes first.

**Item 2, `docker/postgres/init.sql`:**
- `:1034-1040`: the inline CHECKs are taken off the column definitions.
- `:1044-1048`: they come back as table-level CHECKs with the same names and expressions. The new comment at `:1045` notes that a null `revoked_via` passes a CHECK, which is what an ACTIVE row needs.

**Item 3, comments only:**
- `docker/postgres/init.sql:1025-1028`.
- `src/SharedKernel/StatsTid.SharedKernel/Events/FlexCapExceptionChanged.cs:29-32`.
- Both now read: `MANAGER_PATH` when the combined predicate held under the locks, else `HR_SCOPE`; an actor both arms admit is recorded `MANAGER_PATH` (the approve route's precedence).

## The missing-id refusal and its precedent
- **The exact answer:** HTTP 403, body `{"error":"Access denied","reason":"No actor identity"}`. It is fixed and contains no date. It does not write a log line; the precedent doesn't either.
- **The precedent:** `ApprovalEndpoints.cs:1143-1144` (GET `/api/approval/team-overview`) and `:1593-1594` (GET `/api/approval/{employeeId}/allocation-breakdown`). They use the same check and return the same body.
- **The alternative house answer** is 401 `{"error":"Actor identity required"}`, used at six sites in `ReportingLineEndpoints` (for example `:2528-2529`).
- **Why 403:** I chose the approval-domain answer because this writer's authority is the approve route's. It also keeps the `{error, reason}` shape every other 403 in this file already uses, which TASK-15060-T's item 7 body-shape check expects.

## Local-cluster evidence
- **The cluster:** PostgreSQL 16, created with `initdb` under the scratchpad, port 55655. It held two databases: `base_db`, built from `bdd79c33`'s `init.sql`, and `new_db`, built from the edited one.
- **Applied, on each database:** `init.sql` with `ON_ERROR_STOP=1` (exit 0), then `99-demo-seed.sql` (exit 0), then `init.sql` a second time (exit 0).
- **The probe:** the earlier 13 rows by hand plus seven new ones. The outputs from the two databases are **identical** once ids and timestamps are masked. The new rows:
  - 14: a revoke with `revoked_via = 'ORG_SCOPE'` is refused by `flex_cap_exceptions_revoked_via_check`.
  - 15: a REVOKED row with `MANAGER_PATH` is accepted.
  - 16: `decided_via = 'manager_path'` is refused by `_decided_via_check`.
  - 17: `status = 'PENDING'` is refused by `_revoke_paired`. PostgreSQL runs CHECKs in name order, and that one sorts first; the same happens on the base.
  - 18: the same row, with `_revoke_paired` dropped inside a transaction that is rolled back, is refused by `_status_check`.
  - 19: `pg_constraint` lists the same five CHECKs, with the same definitions and the same column numbers.
  - 20: the rows that remain are as expected.
- **Afterwards:** the server stopped. Its shutdown was slow under the build's load (a 38-second checkpoint), so `pg_ctl`'s first wait timed out, but the log shows "database system is shut down". The data directory is deleted and port 55655 is free.
- **Schema document preview:** I ran the generator on a scratch copy; the real `docs/` was not touched. The `status` default cell loses its `CONSTRAINT …` text, and all three CHECKs appear under "Table constraints". `generate_db_schema.py --check` on the worktree now says STALE, as expected until the Orchestrator regenerates.
- **Evidence files:** `C:\Users\b200895\AppData\Local\Temp\claude\s\266079993579\scratchpad\c1pg\new_db-probe.out` and `C:\Users\b200895\AppData\Local\Temp\claude\s\266079993579\scratchpad\c1pg\base_db-probe.out`.

## Tests my change turns red
- **None locally.**
- **Docker-gated facts:** I read the test fixture rather than running them. Every flex-cap client in the test world (`FlexCapExceptionWorld.cs:91-99`) is given a token with an `employeeId`, so none should take the new refusal. This still needs CI to confirm.
- **TASK-15060-T, item 10:** the new answer to pin is 403 `{"error":"Access denied","reason":"No actor identity"}`.
- **CI gate, not a test:** `check_docs` (schema sync) is red until the Orchestrator regenerates `docs/generated/db-schema.md`.

## Gate
- **Build:** `dotnet build StatsTid.sln -m:2 --no-incremental`: 0 errors, 145 warnings, none in a changed file.
  - The first lock attempt waited behind TASK-15062's full `npx vitest run`, which held the lock from 12:27Z to about 12:58Z. Its process was alive, so I did not touch the lock; I retried until I got it.
- **Tests:** Unit 2536 of 2536; DemoSeed 203 of 203; Regression `Category!=Docker` 220 of 220.
- **GOLDEN-CHECK against `bac5e7bb`:** prints only `G1-events.golden | 2 ++`.
- **Scope check:** `git diff --stat bdd79c33 HEAD -- tests frontend docs tools` prints nothing.
- **Disk:** 4.5 GB free at the end.

## Commits
- `df87a125`: item 1.
- `ed651edd`: items 2 and 3.
- Nothing is uncommitted, and nothing is pushed.

## Brief contradictions
1. **The precedent pointer.** The brief says to follow "the approve route or the HR-facts routes". Neither refuses a missing id; both fall back to `"unknown"` (`ApprovalEndpoints.cs:649`, `EmployeeHrFactsEndpoints.cs:573` and `:606`). The real precedent is the approval team-overview and allocation-breakdown routes named above.
2. **The remark's line number.** The ruling puts the `init.sql` remark at `:1013-1014`; at `bdd79c33` it was at `:1025-1026`.

## Declared deviations
- **Comment edits beyond the two named remarks.** I also updated comments inside `FlexCapExceptionEndpoints.cs` (the class summary, the three route answer lists, the `RefuseSelf` summary), because item 1 made them false. These are in an authorized file.
- **A new comment in `init.sql`** (`:1044-1045`) explains why the CHECKs sit at table level.

## Found, not fixed (outside my authorized files)
Two other comments describe the recorded authority with the same loose "admitted" wording that item 3 corrected:
- `src/Backend/StatsTid.Backend.Api/Contracts/FlexCapExceptionResponses.cs:13-15` ("say which authority admitted the actor").
- `src/Infrastructure/StatsTid.Infrastructure/FlexCapExceptionRepository.cs:19` and `:21` (the `ViaHrScope` / `ViaManagerPath` remarks).

## Not built / not checked
- **No log line for the missing-id refusal.** The precedent has none.
- **The older empty-id guards stay.** `!string.IsNullOrEmpty(actor.ActorId) &&` at `:328` and `:367` can no longer be false, but they keep the compiler's null checking working in those helper methods.
- **Not run here:** the Docker facts, and the Python gates other than the schema `--check`.

## Shortcuts taken
None.

Progress log: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15060-fix-c1-report.md`.