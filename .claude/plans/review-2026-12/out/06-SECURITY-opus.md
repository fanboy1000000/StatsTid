lens-model: claude-opus-5-6

Scope: a static read of the auth, scope and token code, the role and user administration routes, the compose files and the frontend token handling. Nothing was run. Every P1 and P2 below was traced in the current code. SEC-036, SEC-025/030, the committed dev key and passwords, SEC-043 and SEC-075 stand as written and are not repeated.

### SECURITY-1: Re-check the administrator's current rights in the database before a role grant or a user creation
- **Priority:** P1
- **Kind:** defect
- **Severity:** HIGH
- **Invariant or trade-off touched:** Security & access control
- **Why it matters, in plain words:** Removing someone's admin role should end their power. A login token keeps working for up to 8 hours, and the project accepted that as a limited, temporary leftover. But within those hours the removed admin can hand out new roles, and those last forever. The accepted "8-hour" risk is really a permanent one.
- **Concrete case:**
  1. `admin01` logs in at 09:00. `admin02` revokes admin01's GLOBAL_ADMIN role at 09:05.
  2. At 09:06 admin01's old token calls `POST /api/admin/roles/grant` for itself: GLOBAL_ADMIN, scope GLOBAL, no org.
  3. The route trusts the token's scopes. The table's uniqueness rule does not stop the new row, because `org_id` is NULL.
  4. admin01 logs in again and is GlobalAdmin permanently.
  - If the account was deactivated instead, self-grant answers 404. The old token can still create a new user with a password of its choice and make that user GlobalAdmin.
- **Where:**
  - `src/Backend/StatsTid.Backend.Api/Endpoints/AdminEndpoints.cs:3500-3695` (grant; the only actor-state check is the departed-self guard), `:854-898` (create user), `:4239-4255` (`HasGlobalScope` reads the token only)
  - `docker/postgres/init.sql:769` (the UNIQUE rule)
  - `EmploymentDateEndpoints.cs` (end-date PUT) already blocks the same "reinstate yourself with an old token" trick, so the reasoning is accepted elsewhere.
- **The change:**
  - Add one helper that loads the actor's `users` row and live `role_assignments` inside the write transaction, locked against a concurrent revoke. It requires an active, not-departed actor whose live scope meets the floor.
  - Call it on role grant, role revoke, user create and the end-date PUT.
  - Pin with two tests: revoked admin with a live token gets 403 on grant; deactivated admin gets 403 on user create.
  - This leaves the wider token-lifetime question to the SSO work.
- **Size:** M
- **Register status:** KNOWN SEC-003, under-rated. The row and `docs/SECURITY.md` call the residual bounded by the token lifetime and "NON-corrupting". Neither holds on these routes.

### SECURITY-2: Stop an ordinary employee scope from counting as leader authority over that organisation
- **Priority:** P1
- **Kind:** defect
- **Severity:** HIGH
- **Invariant or trade-off touched:** Security & access control
- **Why it matters, in plain words:** A person can be a leader in one institution and an ordinary employee in another. The system checks "are you a leader anywhere?" and then "do you have any role in this institution?". Together those let the person act as a leader where they are only an employee. S76 fixed this for the HR and admin routes, but the leader routes were left out.
- **Concrete case:**
  1. Seed user `emp002` holds EMPLOYEE at STY02. An admin grants them LOCAL_LEADER at STY05.
  2. At next login the main role is LocalLeader, with both scopes in the token.
  3. `GET /api/absences/emp005` (a STY02 colleague) returns that person's full absence history, sick days included.
  4. `GET /api/overtime/pre-approvals` lists every STY02 request with names and reasons.
  5. `PUT /api/overtime/pre-approval/{id}/approve` lets them decide a STY02 colleague's request.
- **Where:**
  - `src/Infrastructure/StatsTid.Infrastructure/Security/OrgScopeValidator.cs` (the scope loops skip nothing when `roleFloor` is null)
  - `OvertimeEndpoints.cs:185`, `:442`, `:571`, `:684` (writes with `roleFloor: null`), `:344-398` (list over every scope)
  - `ApprovalEndpoints.cs:931-1105` (pending and by-month lists, same loop)
  - `TimeEndpoints.cs:31`, `:88`; `BalanceEndpoints.cs:73`, `:534`, `:720`; `ComplianceEndpoints.cs:93`, `:514`
- **The change:**
  - In both employee-access checks, when the target is not the actor, ignore scopes whose role is below LocalLeader.
  - Pass an explicit LocalLeader floor on the four overtime writes. Apply the same filter in the three list loops.
  - Add mixed-role cases to `MixedRoleScopeLeakTests` (it covers Admin+Leader and HR+Leader, not Leader+Employee).
  - Correct the `docs/SECURITY.md` sentence saying leader reads admit "via any covering scope by design".
- **Size:** M
- **Register status:** NEW (same class as S76 B1 and SEC-050, on routes those did not cover). Pay is not affected today: nothing in pay reads the pre-approval status.

### SECURITY-3: Make switching an account off reversible, and stop HR from switching off a higher-tier administrator
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Security & access control; usability
- **Why it matters, in plain words:** The register says a wrongly deactivated account can be switched back on by another administrator. I found no route that does this. An HR user can also deactivate anyone homed in their institution, including a system-wide administrator. A mistaken click is therefore permanent without a manual database fix.
- **Concrete case:** `hr01` (HR for STY01) removes `admin01` (GlobalAdmin, homed in STY01) through `POST /api/admin/reporting-lines/admin01/remove`. Afterwards:
  - the user edit answers 404, because it reads active users only;
  - setting or clearing the end date leaves the account off, because it was not switched off by the leaver job;
  - creating the user again answers 409.
- **Where:**
  - `ReportingLineEndpoints.cs:1356-1390` (scope check only, no tier check) and Step 5 of that handler (the deactivation)
  - `AdminEndpoints.cs:1632-1710`, `:2205`
  - `EmploymentEndDateLifecycleWriter.cs` (`ComputeEndDateLifecycle`, cases c and d); `UserRepository.cs:26-35`
- **The change:**
  - Add an audited reactivate action (LocalHR floor, not on oneself, `If-Match`).
  - On both deactivation paths, refuse with 403 when the target holds a live role above the actor's own tier in that scope.
  - Refuse to deactivate the last active GlobalAdmin.
- **Size:** M
- **Register status:** KNOWN-BUT-CHANGED SEC-067. Its "another administrator can reverse it" is wrong, and it covers only self-deactivation.

### SECURITY-4: Allow roles to be listed and revoked for a deactivated person
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Security & access control
- **Why it matters, in plain words:** When someone leaves, you want to strip their roles. The system cannot do that once the account is off: the attempt fails with a server error and is undone. If the end date is later corrected, the person returns with every old role intact.
- **Concrete case:**
  1. A LocalAdmin's end date passes and the leaver job switches them off on day 6.
  2. A GlobalAdmin calls `POST /api/admin/roles/revoke`. The handler reads the user with an active-only query, gets nothing, throws, rolls back and answers 500. The role list for that user answers 404.
  3. HR moves the end date forward. The account reactivates with LOCAL_ADMIN still live.
- **Where:**
  - `AdminEndpoints.cs`, revoke handler `:3699-3866` (the `affectedUser?.PrimaryOrgId ?? throw` lookup) and role list `:3460-3496`
  - `UserRepository.cs:99-107`
- **The change:**
  - Use the terminated-inclusive user read in both handlers.
  - Add a test that revokes a role from a deactivated user.
  - Separately, ask the owner whether deactivation should end the person's roles automatically. If not, show surviving roles when an account is reactivated.
- **Size:** S
- **Register status:** NEW

### SECURITY-5: Fix re-granting a role, and block duplicate global roles
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Security & access control; usability
- **Why it matters, in plain words:** A role that was once revoked or has expired can never be given back in the same institution; the attempt gives a server error. For system-wide roles the opposite happens: the same role can be granted twice, so revoking one copy leaves the person with full access.
- **Concrete case:**
  - (a) Grant LOCAL_LEADER at STY01, revoke it, grant it again. The revoked row still occupies the unique slot, so the insert fails and answers 500.
  - (b) Two admins each grant GLOBAL_ADMIN to the same person. Both succeed. One is revoked; the person is still GlobalAdmin.
- **Where:** `docker/postgres/init.sql:769` (`UNIQUE (user_id, role_id, org_id)` ignores `is_active` and treats NULLs as distinct); `AdminEndpoints.cs:3608-3622` (the insert; no 23505 handling on this route)
- **The change:**
  - Replace the constraint with a unique index on active rows only that treats NULL orgs as equal (PostgreSQL 16 supports `NULLS NOT DISTINCT`).
  - In the grant, close an expired-but-active row in the same transaction. Answer 409 when a live one exists.
  - Tests: grant, revoke, grant again; grant after expiry; duplicate global grant.
  - Reseed, do not migrate. Do this together with QUAL-280, which touches the same handlers.
- **Size:** S
- **Register status:** NEW (QUAL-161 covers the missing expiry signal only)

### SECURITY-6: Write the audit row when a request crashes
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability
- **Why it matters, in plain words:** Every request is meant to leave a line in the audit log saying who did what and how it ended. If the request crashes with an unexpected error, no line is written. The attempts you would most want to investigate are the ones missing.
- **Concrete case:** Case (a) in SECURITY-5 answers 500. The exception passes straight through the audit middleware, so `audit_log` holds nothing about who tried to grant which role.
- **Where:** `src/Infrastructure/StatsTid.Infrastructure/Security/AuditLoggingMiddleware.cs` (`InvokeAsync`: `await _next(context)` sits outside any `try`). It is registered in the Backend and Payroll hosts. No host in `src` registers `UseExceptionHandler`.
- **The change:**
  - Wrap `_next` so that an exception writes a row with status 500, result `failure` and the exception type name only, then rethrows.
  - Record a client abort as its own result.
  - Add a test with a throwing endpoint for each of the two hosts.
- **Size:** S
- **Register status:** NEW (QUAL-067 is about a failed audit write, not a missing one)

### SECURITY-7: Decide what happens to a person's roles when they transfer to another institution
- **Priority:** P2
- **Kind:** risk
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Security & access control
- **Why it matters, in plain words:** Moving an HR employee to a new institution closes their manager lines and unit leadership. It does not touch their HR role at the old institution. They keep full access to their former colleagues' records, and nobody is told.
- **Concrete case:** An HR user with LOCAL_HR at STY02 is transferred to STY05. The role row at STY02 stays active with no end date. Next month they can still open and edit STY02 employees' profiles.
- **Where:** `AdminEndpoints.cs:1632-2924` (the transfer). The only statements in `src` that write `role_assignments` are the grant insert and the revoke update.
- **The change:**
  - Put one question to the owner: end old-institution roles on transfer, or keep them and make HR confirm?
  - A sensible default is to end the non-global roles at the old institution in the same transaction, with a REVOKED audit row and event each. An explicit "keep" option would cover shared staff.
  - Settle SEC-071 (may a role be granted across institutions?) at the same time.
- **Size:** M
- **Register status:** NEW (SEC-063 covers only who sees the transfer)

### SECURITY-8: Limit a leader's reads to their own people, and delete the two unused raw reads
- **Priority:** P2
- **Kind:** design improvement
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Security & access control (confidentiality)
- **Why it matters, in plain words:** Since S94 a leader can approve only their own reports. Reading was not narrowed the same way: any leader can read any employee in the whole institution. That includes absence types, so it shows who has been sick, which is health data under GDPR.
- **Concrete case:** `mgr01` leads one office in STY02. They call `GET /api/absences/{id}` for someone in a department they have nothing to do with. They get every absence ever recorded, with type and date, including months not yet submitted.
- **Where:**
  - `TimeEndpoints.cs:15-59`, `:73-111` (whole history, no month filter)
  - `BalanceEndpoints.cs:534`, `:720`; `ComplianceEndpoints.cs:514`; `OvertimeEndpoints.cs:43`, `:304`, `:810`
- **The change:**
  - Step 1 (S): delete `GET /api/absences/{employeeId}`, which has no caller in `src`. Check `GET /api/time-entries/{employeeId}` for callers and delete or month-gate it.
  - Step 2 (M, needs an owner ruling because `SYSTEM_TARGET.md:162` specifies org scope): require leader-tier reads to pass `IsEffectiveApproverOrUnitLeaderAsync`, as the team overview roster already does.
- **Size:** M
- **Register status:** KNOWN SEC-006 / RES-002, under-rated. Those rows ask whether the month was submitted, not whether the person is the leader's own. QUAL-262 already notes that the absence route has no caller.

### SECURITY-9: Make "login required" the default for every route
- **Priority:** P3
- **Kind:** risk
- **Severity:** LOW
- **Invariant or trade-off touched:** Security & access control; enforcement layer
- **Why it matters, in plain words:** Each route must remember to ask for a login. If a developer forgets one line, that route is open to anyone. I found no build check that would notice. Every route I listed does have its line today.
- **Concrete case:** (unproven as a live defect) A new route mapped without `.RequireAuthorization(...)` answers anonymous callers. Proof would be a test host with one such route.
- **Where:** `src/Auth/StatsTid.Auth/AuthorizationPolicies.cs` (no `FallbackPolicy`; none exists in `src` or `tests`)
- **The change:**
  - Set a fallback policy requiring an authenticated user in `AddStatsTidPolicies`, which all five hosts call.
  - Mark `/health` and the login route `AllowAnonymous`.
  - Add a test that walks the endpoint list and fails on any route with no named policy outside that short allow-list.
- **Size:** S
- **Register status:** NEW

### SECURITY-10: Record a role's end date in the audit trail, and stop tokens outliving it
- **Priority:** P3
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability; Security & access control
- **Why it matters, in plain words:** The product specification says every role assignment must be auditable, including its expiration. The end date is saved on the role itself but left out of all three audit records. A role that ends at noon also keeps working until the token runs out.
- **Concrete case:** An admin grants LOCAL_HR until 31 December. The audit table, the event and the audit screen's row show who, what and where, but no end date. If the role row is later changed, the original end date cannot be proved. A grant with an end date in the past is also accepted and answers 201.
- **Where:** `AdminEndpoints.cs` (grant: the `grantDetails` object and the `RoleAssignmentGranted` event); `src/SharedKernel/StatsTid.SharedKernel/Events/RoleAssignmentGranted.cs`; `AuditMappers/RoleAssignmentGrantedAuditMapper.cs`; `AuthEndpoints.cs` (fixed 480-minute expiry); `SYSTEM_TARGET.md:155`
- **The change:**
  - Add a nullable `ExpiresAt` to the event, the mapper and the details.
  - Refuse a past date with 400.
  - At login, cap the token's expiry at the earliest role end date, and return that same value as `ExpiresAt`.
- **Size:** S
- **Register status:** NEW (the token part is a cheap slice of SEC-003)

### SECURITY-11: Slow down repeated failed logins
- **Priority:** P3
- **Kind:** risk
- **Severity:** LOW
- **Invariant or trade-off touched:** Security & access control
- **Why it matters, in plain words:** Someone can try passwords against an account as fast as the server answers. Failures are logged, but nothing slows or stops them. Statens SSO will replace this login, so this matters only if local login survives.
- **Concrete case:** A script posts 10,000 passwords for `admin01` to `/api/auth/login`. Every attempt runs the password check and gets a normal 401.
- **Where:** `src/Backend/StatsTid.Backend.Api/Endpoints/AuthEndpoints.cs:16-75`; no rate limiter is registered in `Program.cs`
- **The change:** Register it now and decide it with the authentication ADR. If local login stays, add ASP.NET Core's built-in rate limiter on this route only, keyed on username and IP. Make the limit configurable so tests and the demo loader are unaffected.
- **Size:** S
- **Register status:** NEW (SEC-043 and SEC-075 are its neighbours)

### SECURITY-12: Bind the development stack's ports to the local machine only
- **Priority:** P3
- **Kind:** risk
- **Severity:** LOW
- **Invariant or trade-off touched:** Security & access control
- **Why it matters, in plain words:** The dev setup uses a password and signing key that are public in the repository. That is an accepted choice for a stack only you can reach. As written, Docker also offers the ports to other machines on the same network.
- **Concrete case:** `docker compose up` publishes `5432:5432` on all interfaces. If the host firewall allows it, a machine on the same network can connect with the published password and change any row.
- **Where:** `docker/docker-compose.yml` (all eight `ports:` entries, 5432 and 5100–5700)
- **The change:** Prefix each mapping with `127.0.0.1:`. Local use and CI on the same host are unaffected. Check first whether the owner's other-machine test runs need remote access.
- **Size:** S
- **Register status:** NEW as a mitigation for SEC-015, SEC-016 and SEC-018, whose rows do not mention network reach

### SECURITY-13: Close the five register rows that still say OPEN for work already done
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability of the project's own security posture
- **Why it matters, in plain words:** The register decides what to fix next. Five rows, two of them rated High, read as open although the fixes shipped in S132 and S134. A reader would plan work that is finished or misjudge the real risk.
- **Concrete case:** The SEC-040 row says failed logins leave no log line, while `AuthEndpoints.cs` logs each one with a reason and IP. The SEC-038 row says denials leave no trace, while `DenialLoggingAuthorizationResultHandler` logs them in every host.
- **Where:** `docs/operations/security-finding-register.md:170-174` (SEC-038 to SEC-042), against its own header at `:11-19`
- **The change:**
  - Set each status to FIXED with its sprint and task.
  - For SEC-038, record what remains: denial audit rows are written only in the Backend host, while the other hosts log only. Decide whether Payroll should also write them.
- **Size:** S
- **Register status:** KNOWN-BUT-CHANGED SEC-038, SEC-039, SEC-040, SEC-041, SEC-042

slice-summary: 13 suggestions (P1 2, P2 6, P3 5); the one thing to do first: Re-check the administrator's current rights in the database before a role grant or a user creation
