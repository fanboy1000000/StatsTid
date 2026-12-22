reviewed-by-model: claude-fable-5-2
lens-model: claude-fable-5-2

The first line is the reviewer agent's mandatory self-check and the second is the brief's; both name the same Fable model, so the review proceeded.

**Coverage.** Static reading only; nothing was built or run, and I did not open `.claude/plans/review-2026-12/out/`.
- **Read in full:** `src/Auth/**` (except `PolicyDenialClassifier.cs`), `OrgScopeValidator.cs`, both audit middlewares, `AuthEndpoints.cs`, `AuditEndpoints.cs`, `docker/docker-compose.yml`, `AuthContext.tsx`, `jwt.ts`, and the Backend, Orchestrator and External `Program.cs`.
- **Read in part:** the Payroll host's authorisation, `frontend/src/lib/api.ts`, and the handlers named below.
- **Census by script:** all 178 route registrations for their policy, and every scope-check call site for its role floor.
- **Not read line by line:** the long handlers in `AdminEndpoints`, `ReportingLineEndpoints`, `SkemaEndpoints` and `ApprovalEndpoints` beyond their authorisation heads, and `docker-compose.demo.yml`.

I skipped `docs/ARCHITECTURE.md` and `SYSTEM_TARGET.md` from the brief's reading order.

### SECURITY-1: Stop an Employee-role scope from admitting access to other people's records
- **Priority:** P1
- **Kind:** defect
- **Severity:** HIGH. By the rubric's letter a guard that can be walked around is the top class; I hold it at HIGH because it needs a role combination only an administrator can create.
- **Invariant or trade-off touched:** Security & access control (the mixed-role scope-floor rule in `docs/SECURITY.md`); Domain correctness at the pay boundary (overtime decisions).
- **Why it matters, in plain words:** Everyone gets an "Employee" scope on their home organisation so they can reach their own data. For anyone who also holds a leader role somewhere else, the shared scope check treats that Employee scope as a grant over every colleague in the home organisation. A leader of organisation A who merely works in B can then read B colleagues' hours and absences and decide their overtime.
- **Concrete case:** User U holds `LOCAL_LEADER / ORG_ONLY @ STY01` and `EMPLOYEE / ORG_ONLY @ STY02`.
  - Login sorts assignments by rank, so the token carries role `LocalLeader` and both scopes; the `LeaderOrAbove` policy passes.
  - U calls `PUT /api/overtime/pre-approval/{id}/approve` for a STY02 colleague. The self-guard does not fire.
  - `CheckEmployeeAccessAsync` runs with `roleFloor: null`: U is not Employee-only, the leader scope does not cover STY02, the Employee scope does, so the check allows and the approval is written.
  - The same admission serves pre-approval create and reject, `POST /api/overtime/{employeeId}/compensate`, and the reads of time entries, absences, balances, compliance and the Skema month.
  - `/api/approval/pending`, `/api/approval/by-month` and `/api/overtime/pre-approvals` loop over every scope with no role test, so they list STY02's rows too.
  - A `GLOBAL`-scoped `EMPLOYEE` grant widens this to every organisation.
- **Where:**
  - `src/Infrastructure/StatsTid.Infrastructure/Security/OrgScopeValidator.cs:157-163`, `:201-223`, and `:425-464` (terminated-inclusive twin)
  - `src/Backend/StatsTid.Backend.Api/Endpoints/OvertimeEndpoints.cs:185-186`, `:442-443`, `:571-572`, `:684-685`, and the list loop at `:357`
  - `src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs:971`, `:1064`
  - `src/Backend/StatsTid.Backend.Api/Endpoints/TimeEndpoints.cs:31`, `:88`
  - `src/Backend/StatsTid.Backend.Api/Endpoints/SkemaEndpoints.cs:913-936` (the self-exemption that explains why the Employee scope exists)
  - `tests/StatsTid.Tests.Regression/Security/MixedRoleScopeLeakTests.cs:104` (pins the no-floor admission for a leader scope; I found no test with an Employee scope beside a higher one)
- **The change:**
  - In both validator cores, admit self through an explicit own-record branch for every role, keeping the departed-self clause.
  - For any other target, skip scopes whose role is `Employee` even when no floor is passed, so the default floor for another person is `LocalLeader`.
  - Apply the same skip in the three list loops.
  - Add regression pins: the token above gets 403 on the four overtime writes and the reads, and an empty list from the three list reads.
  - Correct the SECURITY.md sentence "Employee/Leader reads admit via any covering scope by design".
- **Size:** M
- **Register status:** NEW. SEC-006 and RES-002 cover which months a legitimate leader sees, not who counts as one.

### SECURITY-2: Make account deactivation reversible, and stop HR switching off a higher-ranked administrator
- **Priority:** P2
- **Kind:** defect
- **Severity:** HIGH
- **Invariant or trade-off touched:** Security & access control; Usability (no recovery path).
- **Why it matters, in plain words:** An HR user can switch off any account homed in their organisation, including a local or global administrator's. No route switches a manually deactivated account back on. The register says another administrator can reverse it; the code says otherwise.
- **Concrete case:** `hr02` (LocalHR @ STY04) sends `PUT /api/admin/users/{id}` with `isActive: false` for a GlobalAdmin homed in STY04. The handler checks only HR scope over the target's organisation, with no comparison of ranks. The account goes inactive and login is refused. A later PUT cannot reach it, because both the pre-read and the locked read filter on active users. The only reactivation in the tree fires for accounts the leaver job switched off. If that was the sole GlobalAdmin, recovery is a database edit.
- **Where:**
  - `src/Backend/StatsTid.Backend.Api/Endpoints/AdminEndpoints.cs:1687`, `:1707`, `:2203-2206`
  - `src/Backend/StatsTid.Backend.Api/Endpoints/ReportingLineEndpoints.cs:1388-1389`, `:1755-1756` (remove-person, same shape)
  - `src/Infrastructure/StatsTid.Infrastructure/EmploymentEndDateLifecycleWriter.cs:296-331`
  - `docs/operations/security-finding-register.md:234`
- **The change:**
  - Refuse deactivation when the target's highest active role outranks the actor's highest role over that organisation, as role grant already does at `AdminEndpoints.cs:3591-3595`.
  - Refuse deactivating the last active GlobalAdmin.
  - Add an audited reactivation route at a LocalAdmin floor, or have the owner rule deactivation deliberately one-way and record the manual recovery step.
  - Fix the SEC-067 sentence either way.
- **Size:** M
- **Register status:** NEW for the rank and irreversibility gaps. KNOWN SEC-067 is wrong where it says "another administrator can reverse it", and it covers only self-deactivation.

### SECURITY-3: Make "every route is authorised" a default, not a convention
- **Priority:** P2
- **Kind:** risk · test gap
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Security & access control; the enforcement layer.
- **Why it matters, in plain words:** Every one of today's 178 routes carries a policy, but only because each author remembered to add it. No host sets a fallback policy and no test lists the routes and checks. The next route that forgets the line is open to anyone.
- **Concrete case:** A developer adds `app.MapGet("/api/x/{employeeId}", …)` without `.RequireAuthorization(...)`. The build passes, the OpenAPI gate passes, and the route answers unauthenticated callers.
- **Where:**
  - `src/Auth/StatsTid.Auth/AuthorizationPolicies.cs:14-42` (no `FallbackPolicy`)
  - `src/Auth/StatsTid.Auth/JwtValidationSetup.cs:88`
  - `docs/SECURITY.md:261`
  - No test under `tests/` reads `EndpointDataSource`
- **The change:**
  - Set `FallbackPolicy = RequireAuthenticatedUser()` in `AddStatsTidPolicies`.
  - Mark `/health` (five hosts) and `/api/auth/login` `.AllowAnonymous()`.
  - Add one architecture test per host asserting every endpoint has authorisation metadata or sits on a two-entry anonymous allowlist.
- **Size:** S
- **Register status:** NEW

### SECURITY-4: Write the audit row even when the request ends in a server error
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability.
- **Why it matters, in plain words:** The request audit log is written after the handler returns. If the handler throws, the write is skipped, so the requests an investigator most wants to see leave no row.
- **Concrete case:** Any handler that throws, for example a `PostgresException` on a constraint. `await _next(context)` rethrows past the row-building block, no host has an exception handler, and `audit_log` gets nothing for that actor, path and correlation id. `docs/SECURITY.md:288` says the table "records all security-relevant operations".
- **Where:** `src/Infrastructure/StatsTid.Infrastructure/Security/AuditLoggingMiddleware.cs:38-63`
- **The change:** Wrap `_next` in try/catch: on an exception write the row with status 500 and `result = "failure"`, then rethrow. Pin it with a test host whose endpoint throws.
- **Size:** S
- **Register status:** NEW

### SECURITY-5: Bring SEC-038 up to date and give the Orchestrator and External hosts an audit row
- **Priority:** P2
- **Kind:** doc drift · risk
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability.
- **Why it matters, in plain words:** The register still lists "authorisation denials leave no trace" as open, but the denial log and denial audit row are built. What remains open is narrower and not written down: two hosts write no request audit rows at all.
- **Concrete case:** A GlobalAdmin posts a payload to `/api/external/send`, which forwards it to the external system. No `audit_log` row is written, allowed or denied, because that host registers neither audit middleware. The same holds for `/api/orchestrator/execute`.
- **Where:**
  - `docs/operations/security-finding-register.md:170` (status "OPEN … remediation in S132")
  - `src/Auth/StatsTid.Auth/AuthorizationPolicies.cs:44-54`
  - `src/Backend/StatsTid.Backend.Api/Program.cs:658-660`
  - `src/Integrations/StatsTid.Integrations.Payroll/Program.cs:229-238`
  - `src/Integrations/StatsTid.Integrations.External/Program.cs:41-43`
  - `src/Orchestrator/StatsTid.Orchestrator/Program.cs:38-40`
- **The change:** Rewrite the SEC-038 row to "built for Backend and Payroll; residual: Orchestrator and External". Then register `AuditLogRepository` and both middlewares in those two hosts, or record an owner ruling that they are out of scope.
- **Size:** S
- **Register status:** KNOWN-BUT-CHANGED SEC-038 (status out of date; residual unrecorded).

### SECURITY-6: Validate the user id and username when a person is created
- **Priority:** P3
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability; Security & access control.
- **Why it matters, in plain words:** The user id is the identity every guard compares byte for byte, and it is free text an HR user types. Nothing stops an empty id or one that collides with the placeholder the code writes when it has no actor.
- **Concrete case:**
  - HR creates a user with `userId: "system"`. Role grants written with no actor id store `assigned_by = "system"` and audit `actor_id = "system"`, so that person's acts and actor-less writes become indistinguishable.
  - `userId: ""` is also accepted (`required` rejects only null), and every `IsSelf` guard is written to never match an empty id.
- **Where:**
  - `src/Backend/StatsTid.Backend.Api/Endpoints/AdminEndpoints.cs:894-900`, `:4323-4324`, `:3616`, `:3637`
  - `src/Backend/StatsTid.Backend.Api/Endpoints/Helpers/ApprovalSelfGuard.cs:55-57`
  - `docker/postgres/init.sql:447` (no CHECK)
- **The change:** Enforce a pattern at creation (non-empty, bounded length, a fixed character set, reserved prefix `system` refused) and add a matching CHECK on `users.user_id`.
- **Size:** S
- **Register status:** NEW. SEC-076 (e) mentions the empty-id pattern for one route only.

### SECURITY-7: Derive the login response's expiry from the token setting, and bound that setting
- **Priority:** P3
- **Kind:** defect
- **Severity:** LOW
- **Invariant or trade-off touched:** Security & access control (the SEC-003 lever); API contract truthfulness.
- **Why it matters, in plain words:** Token lifetime is configurable, and shortening it is the stated remedy for stale tokens. The login response reports "expires in 8 hours" regardless, and the setting accepts zero, negative or enormous values.
- **Concrete case:** With `Jwt__ExpirationMinutes=60` the token expires after 60 minutes while `LoginResponse.expiresAt` says 480. With `=0` every login returns a token that is already expired. With `=5256000` tokens live ten years.
- **Where:**
  - `src/Backend/StatsTid.Backend.Api/Endpoints/AuthEndpoints.cs:159`, `:196`
  - `src/Auth/StatsTid.Auth/JwtValidationSetup.cs:60`
  - `src/Auth/StatsTid.Auth/JwtTokenService.cs:50`
- **The change:** Have `GenerateToken` return the expiry it used and put that in the response. Fail at startup unless the setting is between 5 and 480.
- **Size:** S
- **Register status:** NEW

### SECURITY-8: Fix the frontend's reading of the token's scopes, or delete it
- **Priority:** P3
- **Kind:** defect (latent) · test gap
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Usability; test honesty.
- **Why it matters, in plain words:** The browser's scope list is always empty against a real token. Nothing reads it today, but the first screen that gates on it will show nothing to everyone.
- **Concrete case:** The server writes `scopes` as a JSON array with `Role`, `OrgId`, `ScopeType` keys. `parseScopes` expects a string and calls `JSON.parse` on the array, which throws and returns `[]`. Even when parsed, the type expects `role`, `orgId`, `scopeType`. The tests feed the string `'[]'`, a shape the server never sends. Traced by reading, not run.
- **Where:**
  - `frontend/src/lib/jwt.ts:6`, `:11-15`, `:37-45`
  - `frontend/src/contexts/AuthContext.tsx:76`, `:121`
  - `src/Auth/StatsTid.Auth/JwtTokenService.cs:42-43`
  - `frontend/src/lib/__tests__/jwt.test.ts:36-40`
- **The change:** Accept an array or a string, map the server's key names, and test with a payload shaped like a real token. Or remove `scopes` from `AuthState`.
- **Size:** S
- **Register status:** NEW. SEC-030 is about tampering, not about the value being wrong.

### SECURITY-9: Publish the compose stack's ports on the loopback address only
- **Priority:** P3
- **Kind:** risk
- **Severity:** LOW
- **Invariant or trade-off touched:** Security & access control (deferred-hardening class; cheap now).
- **Why it matters, in plain words:** Compose publishes PostgreSQL, all five services and both mocks on every network interface of the host. The database password and signing key are committed, so anyone on the same network can reach a running stack.
- **Concrete case:** `docker compose up` on a networked machine; a colleague connects to `<host>:5432` as `statstid` / `statstid_dev`.
- **Where:** `docker/docker-compose.yml:15-16`, `:31-32`, `:54-55`, `:70-71`, `:94-95`, `:119-120`, `:141-142`, `:154-155`
- **The change:** Prefix every published port with `127.0.0.1:`; drop the mappings for the mocks and the rule engine if nothing on the host calls them.
- **Size:** S
- **Register status:** NEW. SEC-016 and SEC-018 cover the password and the mocks, not the binding.

### SECURITY-10: Refuse the committed signing key, and a too-short key, outside Development
- **Priority:** P3
- **Kind:** risk
- **Severity:** LOW
- **Invariant or trade-off touched:** Security & access control.
- **Why it matters, in plain words:** The startup guard stops a production host with no key. It does not stop one configured with the key printed in this repository, which is what the compose file supplies. A too-short key is likely caught only at the first login.
- **Concrete case:** A deployment starts from the compose file with no `ASPNETCORE_ENVIRONMENT`; the host runs in Production mode and accepts the public literal, so anyone can mint a GlobalAdmin token. (unproven for the short-key half: I did not run the IdentityModel version to see where it throws.)
- **Where:** `src/Auth/StatsTid.Auth/JwtValidationSetup.cs:18`, `:35-53`; `docker/docker-compose.yml:4`
- **The change:** Throw outside Development if the key equals `DevFallbackSigningKey` or is under 32 bytes; set `ASPNETCORE_ENVIRONMENT: Development` on the compose services so the dev stack keeps working.
- **Size:** S
- **Register status:** KNOWN SEC-015, under-rated: "MITIGATED" covers the missing-key case only.

### SECURITY-11: Remove two stale passages from docs/SECURITY.md
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Security & access control (the stated model).
- **Why it matters, in plain words:** The security reference describes one risk as accepted that the register closed as non-existent, and it pins rules to line numbers that have moved.
- **Concrete case:**
  - `docs/SECURITY.md:177` presents the "secondary-principal lateral binding" as an accepted characteristic with a follow-up, in terms of sub-organisations and `ORG_AND_DESCENDANTS`. Line 86 of the same file says those were removed, and SEC-004 is closed as "premise retired".
  - `docs/SECURITY.md:120` cites the departed-self clause at `OrgScopeValidator.cs:151` and `:339`; it is at `:182` and `:391`. The past-grace rule cited at `:349-350` is at `:401-402`.
- **Where:** `docs/SECURITY.md:120`, `:141`, `:169`, `:177`; `src/Infrastructure/StatsTid.Infrastructure/Security/OrgScopeValidator.cs:182`, `:391`, `:401-402`, `:437`
- **The change:** Mark the S91 paragraph historical with a pointer to SEC-004's closure. Replace line numbers with symbol names (`IsDepartedSelf`, `IsPastGraceByDate`).
- **Size:** S
- **Register status:** NEW. ROADMAP.md:1034 notes line numbers will move after this review; it does not list these stale ones.

### SECURITY-12: Register the missing login throttle beside the other local-login residuals
- **Priority:** P3
- **Kind:** risk (deferred-hardening class; noted, not re-litigated)
- **Severity:** LOW
- **Invariant or trade-off touched:** Security & access control.
- **Why it matters, in plain words:** Login accepts unlimited attempts. The register tracks the timing oracle, the logging gap and the missing password policy, but not this.
- **Concrete case:** A script posts 10,000 passwords for one username to `/api/auth/login`; each is verified, each logs a warning, none is slowed or locked.
- **Where:** `src/Backend/StatsTid.Backend.Api/Endpoints/AuthEndpoints.cs:16-98`; no `AddRateLimiter` in any host
- **The change:** Add a SEC row tied to SEC-020's "does local login survive SSO" decision. If it survives, add a per-IP and per-username fixed-window limiter on the login route.
- **Size:** S to register; S to build
- **Register status:** NEW

slice-summary: 12 suggestions (P1 1, P2 4, P3 7); the one thing to do first: Stop an Employee-role scope from admitting access to other people's records
