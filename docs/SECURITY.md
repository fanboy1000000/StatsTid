# StatsTid Security Reference

> JWT patterns, RBAC model, scope validation, and known gotchas for agent context.

> **Finding register:** the durable, cross-session list of security weaknesses — the revocation-residual
> map below plus the sprint-log holes, deployment-config class, and swept-unruled findings — is
> indexed in [docs/operations/security-finding-register.md](operations/security-finding-register.md)
> (SEC-series, "revisit not shield"). This doc remains the source of truth for the auth/RBAC/scope
> model; the register routes across all of it and carries the S129-sweep adjudications.

## Authentication

- **Algorithm**: JWT HMAC-SHA256, shared secret across all 5 API services via Docker environment variables
- **Token configuration**: `MapInboundClaims = false`, `NameClaimType = "sub"`, `RoleClaimType = "role"`
- **Dual-mode login (fail-closed default, SEC-020 / S130)**: `Auth:UseDatabase` selects DB-backed BCrypt
  verification (the **default = `true`**, fail-closed) vs the in-memory hardcoded dev credentials. The
  in-memory table is now an **explicit opt-in** (`Auth:UseDatabase=false`) — a missing/absent config can
  no longer serve the hardcoded `admin01/admin = GlobalAdmin`. (Was: default `false`, so an unset env
  var silently exposed the dev credentials — the SEC-020 fail-open, fixed S130.)
- **Reference**: [ADR-007](knowledge-base/decisions/ADR-007-jwt-auth-rbac-correlation-ids.md)

## Custom JWT Claims

All claim constants are defined in `src/SharedKernel/StatsTid.SharedKernel/Security/StatsTidClaims.cs`.

| Constant | Claim Name | Description |
|----------|------------|-------------|
| `EmployeeId` | `employee_id` | Unique employee identifier |
| `Role` | `role` | Primary role string (e.g. `GlobalAdmin`, `Employee`) |
| `AgreementCode` | `agreement_code` | Collective agreement code (e.g. `AC`, `HK`, `PROSA`) |
| `OrgId` | `org_id` | Primary organization unit ID |
| `Scopes` | `scopes` | JSON array of `RoleScope` objects (see below) |

## RBAC Model

### 5 Roles

Defined in `src/SharedKernel/StatsTid.SharedKernel/Security/StatsTidRoles.cs`.

| Role | Hierarchy Level | Description |
|------|:-:|-------------|
| `GlobalAdmin` | 1 | System-wide administration |
| `LocalAdmin` | 2 | Organization unit administration |
| `LocalHR` | 3 | HR functions within an organization unit |
| `LocalLeader` | 4 | Team/department leader |
| `Employee` | 5 | Standard employee |

**`GetHierarchyLevel(role)`** returns the numeric level (lower = higher privilege). Unknown roles return `int.MaxValue`.

**`IsAtLeast(actualRole, requiredRole)`** returns `true` when `GetHierarchyLevel(actualRole) <= GetHierarchyLevel(requiredRole)`. This is the canonical backend role comparison.

### Legacy Role Mappings

For backward compatibility with existing events and audit logs:

| Legacy Role | Maps to Level |
|-------------|:-:|
| `Admin` | 1 |
| `Manager` | 4 |
| `ReadOnly` | 6 |

These aliases remain in `StatsTidRoles` and will be removed once all consumers migrate.

### Frontend Role Check

Defined in `frontend/src/lib/roles.ts`:

- **`ROLE_LEVELS`**: `Record<string, number>` mapping role names to hierarchy levels (same values as backend)
- **`hasMinRole(userRole, minRole)`**: Returns `true` when `ROLE_LEVELS[userRole] <= ROLE_LEVELS[minRole]`. Returns `false` for `null` or unknown roles (defaults to 99 for unknown user roles, 0 for unknown min roles).
- **`RequireRole` guard component**: Wraps routes, renders `ForbiddenPage` if `hasMinRole` fails.

## Scope Validation

### RoleScope Structure

Defined in `src/SharedKernel/StatsTid.SharedKernel/Security/RoleScope.cs`:

```csharp
public sealed record RoleScope(string Role, string? OrgId, string ScopeType)
```

| Field | Values | Description |
|-------|--------|-------------|
| `Role` | Any `StatsTidRoles` constant | The role granted in this scope |
| `OrgId` | Organization ID or `null` | The org unit this scope applies to (`null` for GLOBAL) |
| `ScopeType` | `GLOBAL`, `ORG_ONLY` | Breadth of the scope. **S93/ADR-035 slice 2: `ORG_AND_DESCENDANTS` REMOVED** — role-scope coverage is now EXACT Organisation-set membership (the union of a user's `ORG_ONLY` rows; no subtree inheritance). A non-GLOBAL (`ORG_ONLY`) grant's `OrgId` must be an `ORGANISATION` (a MAO is rejected at grant — OQ1). |

Embedded in JWT as the `scopes` claim. Reference: [ADR-009](knowledge-base/decisions/ADR-009-scope-embedded-jwt.md), [ADR-035](knowledge-base/decisions/ADR-035-flat-authority-model.md) (flat role-scope).

### ActorContext Extraction

Defined in `src/Auth/StatsTid.Auth/ActorContext.cs` (moved from `src/Infrastructure/StatsTid.Infrastructure/Security/` in commit b4fc670; see ARCHITECTURE.md "Auth" section).

```csharp
public sealed record ActorContext(
    string? ActorId, string? ActorRole, Guid CorrelationId,
    string? OrgId = null, RoleScope[]? Scopes = null);
```

Extraction logic (`GetActorContext` extension on `HttpContext`):

1. **ActorId**: Reads from `sub`, then `ClaimTypes.NameIdentifier`, then `employee_id` (fallback chain).
2. **ActorRole**: Reads from `role` claim.
3. **OrgId**: Reads from `org_id` claim.
4. **CorrelationId**: Reads from `HttpContext.Items` (set by `CorrelationIdMiddleware`), falls back to `Guid.NewGuid()`.
5. **Scopes**: Uses `FindAll(StatsTidClaims.Scopes)` (NOT `FindFirst`) to collect all scope claims. Parses both JSON arrays `[{...}]` and individual JSON objects `{...}` because JWT bearer middleware splits `JsonArray` claims into separate claim entries.

### OrgScopeValidator

Defined in `src/Infrastructure/StatsTid.Infrastructure/Security/OrgScopeValidator.cs`.

Service-layer enforcement called explicitly from API endpoints. Validates that the actor's `RoleScope` entries grant access to the target employee's organization unit. **S93/ADR-035 slice 2:** access is now **exact Organisation-set membership** — `CoversOrg` is GLOBAL + exact-path-equality (the `ORG_AND_DESCENDANTS` prefix branch is removed), and `GetAccessibleOrgsAsync` returns the assigned set with NO `GetDescendantsAsync` subtree expansion. The materialized path (`/MIN01/STY02/`) + `text_pattern_ops` index + `GetDescendantsAsync` are now **dormant for authority** (formal retirement with the tree machinery in S95). References: [ADR-035](knowledge-base/decisions/ADR-035-flat-authority-model.md), [ADR-008](knowledge-base/decisions/ADR-008-materialized-path-org-hierarchy.md).

**The departed-self clause (S147, QUAL-230 T5a; owner OQ-2 and Q-C = (b)).** A person who has left cannot act on their own record with a login that is still valid, whatever their role. "Left" means deactivated, or past the last working day in Copenhagen; the last day itself still counts as employed. The rule is one predicate, `DepartedSubject` (`src/SharedKernel/StatsTid.SharedKernel/Security/DepartedSubject.cs`):
- `IsDeparted` tests whether the person has left.
- `IsSelf` compares ids Ordinal; an empty or null id never matches.
- `DenyReason` holds no date and no id (ADR-040 D7).

**Where the predicate runs:**
- In the identity arm of both validator overloads (`OrgScopeValidator.CheckEmployeeAccessAsync` and `CheckEmployeeAccessIncludingTerminatedAsync`). On the leader-inclusive overload it runs *before* the HR gate, so an HR-tier leaver gets this reason and not the HR one. The validator reads the date from the injected `TimeProvider` (`CopenhagenBusinessDate.Today`), at most once per call. *(S147 Step 7a, TASK-14725: it reads it for two clauses, this departed-self clause and the rule that treats a subject past the manager grace by date as switched off (see "HR only from day 6" below). So it now reads the date for every subject with a recorded end date. A request that straddles Copenhagen midnight can see two dates, the PAT-028 residual in ADR-040's amendment; the outcome then equals a request wholly on one of the two days.)*
- Through that check it covers the 32 write routes that use the shared check, in three hosts.
- Twelve inline guards cover the write routes the validator does not reach, plus a derived guard on `/remove`. A thirteenth stood on `POST /api/payroll/recalculate` until S153; the own-month rule there is wider (it also refuses people still employed) and replaced it. The census below keeps the thirteen it counted.
- **The S147 census (TASK-14703; Step 0b P-1, the subject-key rule).** A write route is guarded when the departed person's own id is the *subject key* of a row it inserts, updates or closes: `users.user_id`, `role_assignments.user_id`, `unit_leaders.user_id`, `reporting_lines.employee_id` or `manager_vikar.absent_approver_id`. An id that only *holds* authority over someone else (a manager, an acting manager, a stand-in, `/remove`'s replacement) is left to TASK-14712's acting-user rule, which makes a departed holder inert from day 1. Of the 84 write routes in the three hosts:
  - **32** reach the employee through the shared check;
  - **19** are guarded another way: 13 inline guards, 2 by the self-service floor below (row-preferences, compensation-choice), and 4 by retirement;
  - **33** are classified out: 31 with no employee subject, 1 that cannot address an existing person, and the anonymous login.

  Of the four retirements, TASK-14710 retired the two project selection routes (`POST`/`DELETE /api/projects/{orgId}/select/{projectId}`). The other two are the raw Payroll `/export` and `/export-period`, which TASK-14716 retired (SEC-054; merged `169e9980`, its Docker facts CI-verified at CI-W4b, run `41825042200`). Until that merge they were `GlobalAdminOnly` routes with no departed-self check, so 17 of the 19 were closed; now all 19 are. The census's counts stay as taken; the live inventory is four routes smaller, 80 write routes in the three hosts (84 − 4 = 32 + 15 + 33; by the census command at `94bd32be`: Backend 76, Payroll 3, Orchestrator 1). The owner kept this door-by-door design rather than one check at each service's front door (Q-C = (b)).
- **The self-service write floor (TASK-14710; `Endpoints/Helpers/DepartedSubjectWriteFloor.cs`).** It covers the own-record writes that never consult the validator's identity clause: those an Employee-role token reaches through its own-data branch, and, since S155, the reopening of one's own month in every role. It refuses when the subject has left AND (the actor is the subject OR the actor is below LocalHR). It runs at seven sites:
  - Skema save, advisory and in-lock;
  - time entry, advisory and in-lock;
  - send / employee-approve;
  - the reopening of one's own month, in every role;
  - row-preferences;
  - compensation-choice.

  One message per clause. The departed-self clause answers with `DepartedSubject.DenyReason`, the same as the validator. A below-LocalHR actor on another departed subject gets ADR-040 D3's "Writes for a deactivated employee require LocalHR or above". When both apply, the self message wins. The log names the clause.

**Scope and consequences:**
- Acting on *other* people stays governed by the existing rules, SEC-003's accepted residual. A departed person's edge-based approver authority ends on day 1 (TASK-14712). Their org-scope authority during the grace is SEC-057. A stand-in appointed before the manager left keeps approving until its end date, or until HR revokes it or removes the manager (owner Q-B = (c)); a stand-in who has herself left grants nothing, and the month goes back to the manager she covered (`ReportingLineRepository.ResolveDesignatedApproverAsync`).
- **HR only from day 6 (TASK-14713, QUAL-230 T5b).** From day 6, decided by date (S147 Step 7a, TASK-14725: whether or not Step A has switched the leaver off yet; Step A's switch-off stays as a second guard), five surfaces admit the leaver through the terminated-inclusive validator (`ValidateEmployeeAccessIncludingTerminatedAsync`), which treats a subject past the grace by date as switched off (`OrgScopeValidator.IsPastGraceByDate`):
  - approve, reject and the reopening of another person's month, at the LocalHR floor;
  - the Skema month view, HR tier only (the person's own read still answers 404);
  - payroll `/calculate-and-export`, at the LocalAdmin floor.

  The manager's own edge and any leader-scope token are refused, from Copenhagen midnight on day 6 by date. The shared approver predicate refuses every manager path (edge, acting manager, stand-in, unit leader; `DesignatedApproverAuthorizer.IsEffectiveApproverOrUnitLeaderAsync`), and the validator admits only a LocalHR-or-above scope (S147 Step 7a, SEC-058: fixed in code, and CLOSED on 2026-11-05, when C-2 on the final candidate, run `42036154930`, ran its Docker pins green). HR keeps every route it uses to finish the month; on the active-only routes HR gets from day 6 the answer it gets after the switch-off, "Target employee not found". On every one of these surfaces an **employed-month bound runs after the gate**. A month without one employed day gets a date-free 422 (`month_outside_employment_period`), so a refused actor sees the same refusal for every month and no date leaks. Approve, reject and reopen lock through a terminated-inclusive tree-lock overload that takes the same key as the shared helper, and they audit against the subject's own organisation. *(S147 Step 7a cycle 2, TASK-14725 fix-ups 2 and 3: the decision records its approval method from the same in-lock answer of the shared approver predicate that decides a manager's admission. A manager or unit-leader label is recorded only when that predicate admits; otherwise `ORG_SCOPE_FALLBACK`. So an HR actor who also holds a manager position records `ORG_SCOPE_FALLBACK` from day 6, after the switch-off, and for a person switched off by hand. **Reading the logs:** the predicate's `manager-grace-ended` line names a refused manager path, not the request's outcome. An HR actor who also holds that path is admitted through HR scope, so the line can sit beside a 200.)* A below-HR actor on a switched-off subject now reads "Terminated-employee access requires LocalHR or above", as S138's send does. That reveals the person has left, but not when.
- Reads through the shared validator are refused for a departed self too. This is intended, and neither refusal below is a regression:
  - Payroll `calculate-and-export` is refused for a departed self.
  - Orchestrator `/execute` is refused for a departed self holding a non-Employee role. An Employee-only leaver's token still reaches `/execute` through the own-data branch. That is acceptable: it computes, and changes nothing on the person's own record.
- An actor whose only role is Employee is answered by the own-data branch first, so the identity clause is not reached. The self-service write floor covers that case.
- The Payroll and Orchestrator hosts register `TimeProvider.System` from S147. Their test hosts must override it with a fixed provider (PAT-008).

**The active-but-departed window (recorded 2026-10-30, TASK-14719 review NOTE 5; updated after TASK-14710).** A leaver is switched to inactive only by the leaver job (`SettlementCloseService`, polling every 5 minutes, and once at host start).
- **From TASK-14710 the switch-off fires on day 6** (`ManagerGraceCalendarDays = 5`). So from Copenhagen midnight after the last working day until then, the person is still `is_active` but already departed. That is D+1 to D+5 by design (the manager's grace), plus any poll lag. *(Since S147 Step 7a (TASK-14725), the poll lag matters only for the leaver's own exposure, below. The manager's authority and every leader-tier org-scope check end at day 6 by date, whatever the flag says (SEC-058).)*
- **Login is refused from day 1** under database auth: the end date has passed, so the same generic 401 as a wrong password, logged `employment_ended`.
- **The remaining exposure** is a token minted on the last working day, valid for at most its 480-minute lifetime (SEC-003).
- **What that token can do on the person's own record:**
  - writes are refused by the identity clause and the self-service write floor;
  - reads through the shared validator are refused;
  - an Employee-only token's own-data reads are allowed (K-13).
- **The controls on the person's own record** are the identity clause, the floor and the login refusal together. That is why each tests the end date and not only the active flag.

**When adding a write route keyed on the caller's own id:** route it through the shared validator, or add the inline guard before the route's first write. If an Employee-role token can reach it through the own-data branch, also call `DepartedSubjectWriteFloor`.

### The mixed-role scope-floor invariant (S76 / B1)

**CRITICAL invariant:** an ADMIN scope-admission check must floor *per scope* by role — admission may only be granted by a scope whose `Role` meets the endpoint's policy floor. The original `OrgScopeValidator` methods (`ValidateOrgAccessAsync`, `ValidateEmployeeAccessAsync`, `GetAccessibleOrgsAsync`, `ValidateEmployeeAccessIncludingTerminatedAsync`) and `HasGlobalScope` admitted via ANY covering scope **regardless of that scope's role**. A mixed-role actor (e.g. `LocalAdmin@STY-A` who also holds a non-admin scope in STY-B) therefore passed an admin gate for STY-B via the *non-admin* scope → a cross-styrelse data/write leak.

**The rule:** every admin (LocalAdminOrAbove / HROrAbove / GlobalAdmin) read or write must route through a role-FLOORED scope check, at the floor matching its `RequireAuthorization` policy (LocalAdminOrAbove → `LocalAdmin`; HROrAbove → `LocalHR`; GlobalAdmin gates require a GLOBAL scope at `GlobalAdmin`). The floored variants take a `roleFloor` and skip scopes below it (`!IsAtLeast(scope.Role, roleFloor) → continue`). The no-floor overloads remain for non-admin callers, but since S152 (SEC-077, TASK-15211) "no floor" means LocalLeader for another person's record: an Employee scope gives access to nobody else, a global one included. A person reaches their own record because it is theirs, never through a scope, and never where the route states a floor. Reads about an organisation, not a person (its configuration, absence types and projects), still accept an Employee scope on purpose. **Exception, deliberately null-floored:** the leader year-overview reads (`BalanceEndpoints`) — a Leader-in-scope SHOULD see their active report's overview (ADR-027 R9c). *(A leaver past the grace is not an active report. From day 6 by date the validator treats them as switched off, and a switched-off target is admitted only through a LocalHR-or-above scope (`OrgScopeValidator`, the `terminatedTarget` check in the terminated-inclusive core), so a leader no longer sees a leaver's year overview; HR still does. S147 Step 7a, TASK-14725.)*

**Lesson:** a scoped/structural review trace cannot enumerate every scope-admission caller — only an external whole-codebase trace found the full set (config/project/global/audit/settlement/end-date writes across 3 review cycles). When changing a scope-admission surface, sweep EVERY caller, not just the diff ([[review-lens-complementarity]]).

### Medarbejder-administration opened to LocalHR + the secondary-principal binding (S91)

**The rule today (ADR-035, S93 to S95):** HR reaches exactly the organisations it holds a role in, never the ones below, and the manager or stand-in it names must belong to the employee's own organisation (`ValidateSameOrganisationAsync`). The two paragraphs below are **history**: access by tree ("org subtree", "styrelse tree"), tree enforcement and the follow-up at the end went with S93 to S95. *(Marked S158, 2026-12-24, TASK-15805.)*

**Decision (owner-approved, S91):** the "Medarbejder administration" reporting-line tree page and its ~12 backend endpoints were lowered from LocalAdmin → LocalHR (policy `LocalAdminOrAbove` → `HROrAbove`, in-handler floor `StatsTidRoles.LocalAdmin` → `StatsTidRoles.LocalHR`) so HR keeps employee management after the old `UserManagement` ("Medarbejdere", LocalHR) page was removed. A LocalHR actor can now reassign approvers, manage vikariering, delete employees (with reassignment), and set tree enforcement — **bounded to their own org subtree** (the per-scope floor invariant above is preserved on every lowered endpoint; cross-styrelse stays blocked; the cross-org `PUT admin/users/{userId}` transfer floors BOTH old + new org).

**Accepted characteristic (S91 Step-7a, Codex P1 ×4 — owner-accepted, documented, follow-up tracked):** the lowered tree-WRITE endpoints floor-check the PRIMARY target (the employee's org) but bind the SECONDARY principal (the assigned manager / create-approver / replacement-approver / vikar) only via `ValidateSameTreeAsync` (structural same-MINISTRY/STYRELSE tree), NOT a floored scope check against the actor's subtree. So a LocalHR scoped to a SUB-org can name a secondary principal in a SIBLING sub-org of the SAME styrelse (an intra-styrelse lateral assignment) — outside their own subtree but inside the styrelse. This is the **pre-existing LocalAdmin model** (unchanged code; S91 only admits HR to it). It is accepted because containment stays intra-styrelse and a naive tightening would break legitimate UP-TREE manager assignment (a manager is an ancestor, outside an `ORG_AND_DESCENDANTS` sub-org scope). **FOLLOW-UP:** a dedicated sprint to scope-check the secondary principal for BOTH tiers with an "ancestors + own-subtree, not lateral siblings" rule.

### Segregation of duties: who may sign what (S130, S147)

**Why.** A month passes payroll on two signatures: the employee's, given when the month is sent (or by HR on the employee's behalf), and the approver's. Segregation of duties means those two signatures come from two different people, and nobody decides their own case. Both state tenders analysed in 2026-10 require it (EM A1 (e), VD 35).

**The rules, as built:**
1. **Nobody approves or rejects their own month, or reopens it once approved** (SEC-009, S130). One's own month that is only *sent* can be taken back, in every role and without an approver (S155 TASK-15504): whose month it is decides the path, not the role. The Employee role never reopens another person's month. `ApprovalSelfGuard` checks this in the approve, reject and reopen handlers of `ApprovalEndpoints.cs`, and the choke point sits in `IsEffectiveApproverOrUnitLeaderAsync`.
2. **Whoever sent a month can neither approve nor reject it** (SEC-053, S147; owner OQ-1 = (a): strict, no exception). The sender is `employee_approved_by`, or `submitted_by` on a legacy row (`ApprovalSenderGuard.SenderOf`). The rule is checked three times:
   - at the door, as a 403 with a structured WARNING (`ApprovalSenderGuard.IsSender`, called by the approve and reject routes in `ApprovalEndpoints.cs` and again on their conflict paths);
   - inside the transaction that writes the decision, as a predicate on the conditional UPDATE (`ApprovalPeriodRepository.TryUpdateStatusConditionalAsync`, `COALESCE(employee_approved_by, submitted_by) IS DISTINCT FROM @actorId`), so a race cannot slip past the door check;
   - at payroll, where an approval turns into money (`PayrollFourEyesException.FailedClause`, called inside the B2 re-assert `PayrollExportService.AssertPeriodApprovedForUpdateAsync`; a null sender passes).

   **Reopen is not guarded**, because it signs nothing and clears both stamps. The demo loader approves as a second identity.
3. **A leader cannot decide their own overtime** (SEC-056; owner Q-A = (a); S147 TASK-14705, merged `b2a65fb8`). A leader can neither approve nor reject an overtime pre-approval that names themselves, and cannot compensate their own overtime balance (the approve, reject and compensate routes in `OvertimeEndpoints.cs`, through `ApprovalSelfGuard.IsSelf`). The refusal is a 403 with a date-free reason and a WARNING under its own log category. It is checked before the scope check and the status check, so it also answers first for a departed leader (the Orchestrator's ruling (a)), and it does not reveal a row's state. *Creating* a pre-approval that names oneself stays allowed: a request is not a decision, and someone else decides it.
4. **Nobody decides a flex-cap exception on their own balance** (S150 W2e-11; ADR-043 D6, HRP-029; TASK-15060, merged `d290595e`). A manager's exception lets one person keep the flex hours above the cap at one month's end, so it is a decision about that person's pay. The grant, the revoke and the read (`/api/flex-cap-exceptions/{employeeId}`, `FlexCapExceptionEndpoints.cs`) refuse one's own balance through `ApprovalSelfGuard.IsSelf`, for every role, as the first check after a token with no actor id is refused (403 "No actor identity"). The refusal is a 403 with one fixed, date-free reason, and nothing is written. The decider's authority (the manager path, or HR scope) is re-checked under the pay-inputs and tree locks, so a stand-in revoked a moment earlier cannot decide; a look-alike id differing only in case or whitespace is refused, because the guard, the scope check and `users.user_id` all compare byte for byte (R-5a-162).
5. **Nobody corrects their own paid month** (owner OQ-2 = B, S153; TASK-15313, TASK-15320, TASK-15321). Another GlobalAdmin must. `POST /api/payroll/recalculate` refuses before it reads anything, also when the person is still employed, and HR's work list refuses to record one's own exported month as `RECALCULATED` or `HANDLED_MANUALLY`. A sign-in without an id is refused too, because it cannot be told apart from the employee. Both take the sentence and the log clause `own-month-correction` from `OwnMonthCorrection`, answer 403 and write nothing.
6. **Nobody handles their own vacation settlement** (SEC-065, S155 TASK-15503). A second person must. Five doors refuse it for every role: the decision on a settlement under review, the written transfer agreement (create and change), the reconciliation of a payout, the payout request after leaving, and the reversal. The order is access, own settlement, then the request's content and version. The answer is a 403 with one fixed sentence, no date and no amount, and one WARNING under `own-settlement`; the reversal service refuses it as well. A body the framework cannot read gets the framework's 400 before any of this, as on every route: it reads nothing and says nothing about a person.

**Outside these rules (recorded, not hidden):**
- **No longer outside (S147):** the raw GlobalAdmin exports (`/api/payroll/export`, `/export-period`), which skipped the approval check, were retired by TASK-14716 (SEC-054, CLOSED). `ExportAsync` now refuses an export that names no approval period (`PayrollExportService.ExportAsync`), so rule 2's payroll checkpoint runs on every export made since TASK-14716, on the exported employee's own whole-month approval (`AssertPeriodApprovedForUpdateAsync`). A correction is not an export: it takes its own path (the next bullet) and needs only an existing export record (`RetroactiveCorrectionService.RecalculateAsync`), so a record the raw routes wrote before S147, with no approved month behind it, can still be corrected until the database is reseeded. A second caller of `ExportAsync` must not copy its conflict exception's message into a response: the period-identity message names the approval's employee and dates (R-G6). `/calculate-and-export` copies it (where it catches `PayrollExportConflictException`), but that message cannot occur there, because the route reads the approval by the request's own employee and whole month (`GetByEmployeeAndPeriodAsync`).
- A correction has no approval step: one GlobalAdmin can correct another person's paid month alone (SEC-054's residual). Rule 5 is the limit on it.
- A person may still *dismiss* their own month from HR's work list. No ruling covers it.
- Acting on someone else's record is governed by the scope rules above.

### A manager sees nothing of an unsent month (S124, S128; the month edge, S148)

**Why.** The owner ruled on 2026-07-30 that a manager cannot see anything about an employee's month before that month is submitted. A visibility rule is only real at every read that can serve the month's content, so the reads that serve it are gated one by one. [RES-002](knowledge-base/resolutions/RES-002-manager-draft-visibility-enforced-at-surface-only.md) is the census and the record of what is still open.

**As built:**
1. **The tier model (S128, owner ruling R1).** The employee and HR-or-above read everything in their scope. A leader-tier read is gated by `ApprovalVisibility.IsSubmittedToManager`, which admits `SUBMITTED`, `EMPLOYEE_APPROVED` and `APPROVED` only (`REJECTED` left the set in S127, so a rejected, editable month is withheld too). The month-keyed reads answer a withheld month with 403 (`ApprovalReadTier.MonthNotSubmittedForbidden`).
2. **The month edge (S148, SEC-059 FIXED).** The 11-hour rest check judges a work end on the 1st on the 24 hours before it, so it reads the previous month's last two days ([ADR-044](knowledge-base/decisions/ADR-044-rest-period-model.md) D3). A leader-tier read uses those days only when that month is submitted (`previousMonthWithheld` in `ComplianceEndpoints.cs`), and the Skema month view serves its neighbouring boundary days to a leader only when their own month is submitted (`servePrevBoundary` and `serveNextBoundary` in `SkemaEndpoints.cs`). While the previous month is withheld, the leader's answer lists the 1st as "not checked" if the day before was an employed day and the 1st has a clock interval (`listMonthStartAsNotChecked`), so it never looks falsely compliant, and the marker reveals nothing of the unsent month. Nothing is stored, so the full finding appears at the first read after both months are sent.

**Still open:** RES-002's remainder (month-less reads that serve the same data), and SEC-059's two residuals: a leader's time-entry read still starts two days before the month, and on a withheld read a night shift begun before the month is read from 00:00 on the 1st.

### Flat approval authority (S94 / ADR-035 slice 3)

**The approval predicate is now `CanApprove(actor, emp) = IsEffectiveDesignatedApprover (edge) OR HasHrAdminScopeOverEmpOrg(actor, emp)`.** The unfloored leader-by-org-scope approval branch is RETIRED: approve / reject / the reopen LEADER arm gate the org-scope fallback through `ValidateEmployeeAccessAsync(actor, period.EmployeeId, StatsTidRoles.LocalHR, ct)` — HR/Admin (LocalHR/LocalAdmin/Global) scope over the employee's CURRENT Organisation. A non-designated in-scope **LEADER can no longer approve** (must hold the reporting edge); HR/Admin is the pure-OR fallback; an **orphan** employee (no manager edge) is approved by in-scope HR/Admin. The S78 in-lock edge re-eval is preserved (it keys on the now-floored `orgScopeAllowed`).

**REQUIRED-mode enforcement is RETIRED (ADR-027 D11 retired).** The `reporting_line_tree_settings` table + the GET/PUT `/settings` admin endpoints + the FE PREFERRED↔REQUIRED toggle + the 428 `ORG_SCOPE_FALLBACK` confirm gate + `confirmFallback` + `explicit_fallback_confirmation` (column/model/events) are all deleted. `approval_method` + `designated_approver_id` are RETAINED for audit (`ORG_SCOPE_FALLBACK` remains a valid classification). **NOTE:** the S91 ("set tree enforcement") and S78 ("re-classifies the REQUIRED-mode `confirmFallback` gate") text below is HISTORICAL — that enforcement gate was retired in S94; the in-lock edge re-eval discipline itself stays. The same-tree / `tree_root` machinery (referenced below) was RETIRED in **S95**: post-S92 `tree_root == primary_org` (the walk always returns the user's own org), so `ResolveTreeRootOrgIdAsync` was deleted, `ValidateSameTreeAsync` → `ValidateSameOrganisationAsync` (direct `primary_org` equality), and the in-lock advisory now derives its key from `primary_org` directly — the **lock DOMAIN is unchanged (the Organisation)**, so every serialization guarantee below is preserved (the advisory prefix string + the denormalized-Organisation columns are kept; the per-subject lock-matrix premise was superseded). A new Organisation-home guard (user create/transfer reject a non-`ORGANISATION` `primary_org`) makes the invariant by-construction. **The flat-authority reform (S92–S95) is COMPLETE.** **S96 cosmetic rename:** the advisory prefix is now `reporting-org-` and the denormalized columns are `organisation_id` (`TreeRootOrgId` model/event fields → `OrganisationId`) — no behaviour change. S96 also restored the inactive-org-home `is_active` fail-closed in `ValidateSameOrganisationAsync`/`DeriveEmployeeTreeRootInTxAsync` (repository-level defense-in-depth; the assign endpoint already 403'd via the org-scope gate's pre-existing `is_active` filter).

**S97 Enhed = ZERO authority (ADR-036).** **[QUAL-011: PARTIALLY SUPERSEDED by ADR-038 (S102–S105) — see the ADR-038 authority note after the S110 paragraph below. The `enheder`/`user_enheder` tables named here were REPLACED by `units`/`unit_leaders`; the SCOPE-path claim still holds, but a secondary/peer unit-leader is now an APPROVAL exception per D4/S105.]** The structured `enheder`/`user_enheder` metadata is PURE DISPLAY — it appears in NO authority path (`OrgScopeValidator`, `RoleScope.CoversOrg`, `DesignatedApproverAuthorizer.CanApprove`/`IsEffectiveDesignatedApprover`, `ValidateEmployeeAccessAsync`). A shared enhed grants no cross-user visibility/approval/scope; the roster/search enhed aggregation + the `?enhedId` filter sit INSIDE the users-first `accessibleOrgs` bound (keyed by `enhed_id`, not name) → no cross-org leak via a same-name enhed. Every enhed endpoint is `ValidateOrgAccessAsync(LocalHR)`-floored over the correct Organisation (org-scope-contained; the managed-list's selectable orgs = `GetAccessibleOrgsAsync(actor, LocalHR)`). Set-tags re-floors against the `FOR UPDATE`-locked org (the transfer-TOCTOU, Step-7a BLOCKER); the same-Organisation tag invariant is command-layer-enforced (a transfer CLEARS tags in-tx). Pinned by RED tests (cross-org tag reject + shared-enhed-no-CanApprove + the out-of-scope-HR 403 + the scope-leak).

**S100 — the Enhed HIERARCHY is STILL zero authority (ADR-036 S100 amendment).** Enhed gained a `parent_enhed_id` tree (within each Organisation) + a derived level, but the invariant is UNCHANGED and both-lens-verified clean BY CONSTRUCTION: `parent_enhed_id` enters NO authority path. A shared ANCESTOR/DESCENDANT enhed grants NOTHING — pinned by a RED test (today `S105UnitLeaderApprovalTests.Boundedness_GrandparentParentSiblingLeader_DeniedApprove_DirectLeaderAllowed`, for the units that replaced enheder: the leader of a unit above or beside is refused, only the unit's own leader is admitted; for the scope check see `UnitAuthorityAbsenceTests` below). The tree-mutating endpoints (create-child / the new `PUT …/move` / delete) stay `ValidateOrgAccessAsync(LocalHR)`-floored + serialize on a per-Organisation advisory lock `pg_advisory_xact_lock(hashtext('enhed-org-' || organisation_id))` (distinct from the S95 `reporting-org-`; the cycle CTE runs under the held lock). The move is `If-Match`-versioned; `organisation_id` is immutable on move. Delete re-parents children up via per-child `EnhedMoved` events (the `user_enheder` rows stay — S97 projection-filter unchanged).

**S98 org-structure lifecycle (ADR-037).** The NEW consequential structural ops — org **soft-delete** (`DELETE /api/admin/organizations/{id}`) + **move** (`PUT …/{id}/move`) — are **GlobalAdmin-floored** (`HasGlobalScope`, the same gate as MAO-create; a LocalAdmin/LocalHR hits the in-handler 403); the existing Organisation create/rename stay LocalAdmin+. The aggregated tree (`GET …/tree`) is visibility-bounded via `GetAccessibleOrgsAsync` (the global aggregates are filtered in the C# forest assembly — no cross-org count/enhed leak; a stale `ORG_ONLY@MAO` token → empty forest, fail-closed). **The soft-delete enforcement point for the home guards is `OrganizationRepository.GetByIdAsync`'s `is_active=TRUE` filter** — a soft-deleted org returns null → create/transfer reject it (no separate guard; observed as a 403 from the org-scope gate, which resolves via the same filtered read ahead of the home-guard's 400). The soft-delete + move serialize via in-tx `SELECT … FOR UPDATE` (no `version` column → no If-Match; GlobalAdmin low-contention). **Residuals (GlobalAdmin-initiated, sub-second, recoverable):** the create/transfer-vs-delete window (a user read active pre-commit, inserted post-delete-commit) — accepted+documented; the move-vs-delete-of-new-parent race — CLOSED (the new parent MAO is locked in-tx). **Invariant dependency:** the org-move's no-cascade path-rewrite assumes Organisations are LEAVES (enforced by the create/move gates, NOT a DB constraint); a future org-nesting change MUST grow a `materialized_path` cascade in `ReparentAsync`.

**S110 — the MAO-delete-vs-child-orgs guard + the create-side TOCTOU close.** The S98 MAO soft-delete was blocked only on active USERS in the subtree, not on active child Organisations → an empty MAO with active child orgs could be deleted, orphaning them under an inactive MAO. **The delete now also blocks (422) on active child Organisations** (`OrganizationRepository.CountActiveChildOrganisationsAsync` — the `materialized_path LIKE … is_active=TRUE` subtree form, under the existing in-tx `FOR UPDATE`; 2-level model → "direct child" == "subtree" today, pinned). **And the create/transfer-vs-delete residual above is now CLOSED for the MAO-child case:** the org-CREATE-under-MAO path takes an in-tx `FOR SHARE` lock on the parent MAO + re-reads `is_active` before the INSERT (`LockActiveByIdForShareAsync`) → `FOR SHARE` conflicts with the delete's `FOR UPDATE`, so create-vs-delete serialize, and a create that loses the race 422s on the inactive re-read (the FK's `FOR KEY SHARE` proved existence, not activeness — this is the symmetric guard it couldn't provide). Org-MOVE already locks+rechecks the target MAO's `is_active`. Pinned by `S110MaoDeleteGuardTests` (incl. a `pg_blocking_pids` concurrency barrier proving the create-after-count ordering cannot commit an active org under a soft-deleted MAO).

**S102–S105 — the Enhedsspor org-model rework (ADR-038) — the AS-BUILT unit-authority model (QUAL-011).**
ADR-038 (S102 design; S103/S104 backend; S105 the approval paths) **replaced** the S97/S100 `enheder`/`user_enheder`
display metadata with a typed 7-level `units` hierarchy + explicit `unit_leaders` + `users.unit_id` (the old tables
are gone). The authority split is now two-part, and it is NOT "units have zero authority" as the S97/S100 paragraphs
above stated:
- **SCOPE path stays unit-free (ADR-038 D5 — the LOCKED Organisation scope boundary).** `OrgScopeValidator`,
  `RoleScope.CoversOrg`, and `ValidateEmployeeAccessAsync` do NOT read `unit_id`/`unit_leaders` — a shared unit
  (ancestor/descendant/sibling) grants NO cross-user visibility or scope. This is pinned BY CONSTRUCTION by
  `tests/StatsTid.Tests.Unit/ArchitectureConstraints/UnitAuthorityAbsenceTests.cs` (which DOES exist — widened in
  S104 to `UnitId`/`UnitLeaders`; the finding's "pinned to a test that no longer exists" was inaccurate on this point).
- **APPROVAL path admits the unit-leader exception (ADR-038 D4 — wired in S105).** A **secondary/peer** unit-leader
  is a legitimate approver — `DesignatedApproverAuthorizer.IsUnitLeaderApproverAsync`, documented in the code
  as "the FIRST time `unit_leaders` legitimately enters authority." It is an exception scoped by the same Organisation
  boundary (a leader of a PARENT/GRANDPARENT/SIBLING unit holds no `unit_leaders` row for the employee's own unit, so
  the walk does not widen). So the current model = primary designated-edge leader **OR** secondary unit-leader
  (D4 exception) **OR** same-Organisation vikar **OR** HR/Admin org-scope — all within the D5 Organisation boundary.

### In-lock authorization serialization + the revocation-residual map (S78 / ADR-027 D18)

The approve/reject/reopen endpoints originally checked authorization (org-scope + the designated-edge resolver) on a **separate committed connection BEFORE** the write tx — a check-then-act TOCTOU: a revocation in the sub-second window before commit was not caught. S78 hardened this:

**The pattern (share-the-revoker-lock + in-tx re-evaluation).** True serialization of an authorization re-check against a concurrent revocation requires the action path to **hold the same lock the revoker holds**. The reporting-line write mutators serialize on the `reporting-org-{organisationId}` xact advisory (renamed from `reporting-tree-{treeRoot}` in S96; same domain = the Organisation); so the approve path acquires THAT advisory first, then re-evaluates the designated-edge authorization (+ re-classifies the REQUIRED-mode `confirmFallback` gate) STRICTLY under it. Because the action tx holds the advisory, a concurrent key-sharing revoke BLOCKS before its commit → the in-tx re-read (even on its own connection) observes the frozen committed state. A revoke committed *after* the pre-tx check but caught by the in-tx re-eval → 403.

**The drift-guard (the tree-key is derived from mutable membership).** The `reporting-tree` key derives from the employee's current `primary_org_id` (mutable). A shared **drift-guarded acquire** derives → acquires the advisory → re-derives under the lock; on drift (a transfer committed mid-acquire) it **rolls back + retries the whole request** on a fresh READ COMMITTED tx (≤3 → a pinned 409). A mid-tx release is impossible (`pg_advisory_xact_lock` is xact-scoped); session locks were rejected (explicit-unlock/cancellation/pooling failure modes). This is applied to EVERY employee-current-root tree mutator + the live transfer endpoint, so all concurrent pairs hold the same current key.

**The org-scope half is NOT DB-lockable.** `OrgScopeValidator` reads the actor's scopes from the **JWT `scopes` claim**, not the DB — so a scope "revocation" mutates nothing a DB lock can serialize (the grant lives in the bearer token until expiry). Only the designated-EDGE half is DB-row-based + serializable.

**The NAMED revocation-residual map — the S83 "full edge-auth pass" closed the tractable subset (ADR-027 D19); the rest are owner-accepted, all NON-corrupting:**
- ~~the **self-service `DELETE /delegate`**~~ **CLOSED (S83 R1).** Now runs `ReadCommitted` under the shared drift-guarded `AcquireRevokeTreeLocksAsync` (a pre-lock persisted-root probe + the same conditional dual-key as the admin revoke); it no longer fails to share the key.
- ~~the **admin-vikar-REVOKE post-transfer key-mismatch**~~ **CLOSED (S83 R2), modulo one named corner.** The revoke now ALSO acquires the subject's employee-current-root advisory (id-sorted, drift-guarded) when the subject is active, so it serializes against a concurrent transfer into a new tree. The persisted `manager_vikar.tree_root_org_id` remains the authoritative revoke-authority + lock anchor (revoke-safety preserved). **Named residual:** when the manager is *inactive*, the current root is not derivable (the derive filters `is_active=TRUE`), so the revoke falls back to persisted-only — non-corrupting (the only current≠persisted divergence is a transfer, which requires an *active* employee, so the inactive-during-transfer corner is near-impossible, and the revoke only ENDS an edge).
- **role-assignment deactivation** — owner-ACCEPTED as a non-corrupting policy (S83 R3, NOT closed). A real non-serialized window exists: the approve/reject in-lock re-check reads role state on its own connection with no RBAC lock (`DesignatedApproverAuthorizer.RoleFloorAsync`) and role-revoke takes no advisory (`POST /api/admin/roles/revoke` in `AdminEndpoints.cs`), so a role-revoke can commit between the re-check and the approval commit. Deliberately NOT dragged into the per-employee tree lock — RBAC scope is a separate bounded context from the reporting edge (P1). Blast radius is a stale-authority approval, reversible via operator `reopen` (operator-initiated, not auto-healed), fully audit-traceable. The deactivation arm (`users.is_active=FALSE`) IS covered: the in-lock `active+LeaderOrAbove` predicate fails closed (pinned by test, S83/TASK-8303).
- **user deactivation** (`users.is_active`) — owner-ACCEPTED platform residual. Written by 3 paths across two lock domains: `POST /api/admin/reporting-lines/{employeeId}/remove` (tree-lock domain) + `UserRepository.SetEmploymentEndDateIncludingTerminatedAsync` (employee-lock domain) + `SettlementCloseService.ApplyDueDeactivationFlipsAsync` (background Step-A flip, employee-lock domain). Fully serializing them would require tree-locking a background service across lock domains — a platform-scope effort (this enumerated count supersedes the S78 "~4 paths" estimate).
- the **JWT-scope revocation** (token-lifetime) — owner-ACCEPTED platform residual. Scopes are minted into the JWT at login (`JwtSettings.ExpirationMinutes`, 480, so 8 hours) with no runtime invalidation; a true fix needs a short token TTL / a revocation list — a platform feature.

S83 closed R1 + R2 (modulo the inactive-manager corner) and ruled R3 accepted; R4/R5 stay named platform residuals. Per the owner ruling (OQ-3), this lifts Reporting-Line & Approval Routing to a **tightened A−** (a justified, named residual map) — NOT a flat A while accepted (not closed) residuals stand (the S77 over-claim guard).

## Authorization Patterns

- **Closed unless opened (S155, SEC-081).** Login is the default in all five services: a route that names no rule refuses an anonymous caller with 401 and a WARNING under the policy `(unnamed-authorize)`. The default is the fallback policy set in `AddStatsTidPolicies` (`LoginDefaultRequirement`, `LoginDefaultHandler`). It lets three harmless requests through, so that they answer as before: an unknown address (404), a wrong method (405) and a wrong content type (415), because none of them runs our code.
- **Six routes are open, each with `.AllowAnonymous()`:** `POST /api/auth/login` and `GET /health` in the five services. That mark is the only way to open a route. `RouteAccessRuleTests` lists the routes of every service and fails on a seventh open one, or on one with no rule.
- **Known limit:** middleware that answers a request by itself, without a route, is outside any policy. None does so today.
- Every other endpoint MUST chain `.RequireAuthorization()` with one of the defined policies. The default is a safety net, not a rule about who may do what:
  - `"Authenticated"` -- any valid JWT
  - `"EmployeeOrAbove"` -- Employee (level 5) or higher
  - `"LeaderOrAbove"` -- Leader (level 4) or higher
  - `"HROrAbove"` -- HR (level 3) or higher
  - `"LocalAdminOrAbove"` -- LocalAdmin (level 2) or higher
  - `"GlobalAdminOnly"` -- GlobalAdmin (level 1) only
- Scope-embedded JWT enables stateless authorization without DB lookups for role checks ([ADR-009](knowledge-base/decisions/ADR-009-scope-embedded-jwt.md))
- Org hierarchy uses materialized path `/MIN01/STY02/` with `text_pattern_ops` index ([ADR-008](knowledge-base/decisions/ADR-008-materialized-path-org-hierarchy.md))
- `OrgScopeValidator` provides the second layer: even with a valid role, access is denied if the actor's scopes do not cover the target org unit. **Authority is exact-org-set membership (ADR-035 flat model); materialized-path prefix/subtree matching is dormant for authorization** (the path above is retained for hierarchy display/navigation).

## Known Gotchas

### FAIL-001: JWT Claim Remapping

ASP.NET Core's JWT bearer middleware (8 and later; unchanged on 10) maps standard claims by default (e.g. `sub` becomes `ClaimTypes.NameIdentifier`). This silently breaks lookups for custom claim names. **Fix**: Set `MapInboundClaims = false` on `JwtBearerOptions`. Since IdentityModel 8 (S149), the identity it builds is a `CaseSensitiveClaimsIdentity`: claim names match case-sensitively, so look a claim up by its exact name (every lookup in `src` does). Reference: [FAIL-001](knowledge-base/failures/FAIL-001-jwt-claim-remapping-dotnet8.md).

### FindFirst vs FindAll on Array Claims

**CRITICAL**: Microsoft JWT bearer middleware splits `JsonClaimValueTypes.JsonArray` values into individual claims with the same claim type. Calling `FindFirst("scopes")` returns only ONE `RoleScope` object, not the full array. You MUST use `FindAll("scopes")` and parse each claim value separately (handling both `[{...}]` array and `{...}` object formats). This caused HTTP 403 bugs where users with multiple scopes appeared to have only one.

### Anonymous Type Serialization

NEVER serialize `RoleScope` via anonymous types (e.g. `new { role = ..., orgId = ..., scopeType = ... }`). Anonymous types produce camelCase properties by default, but `RoleScope` deserialization expects PascalCase (`Role`, `OrgId`, `ScopeType`). This mismatch causes silent deserialization failures and empty scopes. Always use the typed `RoleScope` record. Lesson from Sprint 6.

## Audit Trail

- **Append-only `audit_log` table** in PostgreSQL: records all security-relevant operations
- **Access log (`audit_log`)**: Backend, Payroll, Orchestrator and External write one line per request. Two kinds of request leave none: health checks, and a read refused by an access rule before it reaches the route (403), which is only in the service's own log. The Rule Engine writes none. A request that crashes leaves a `failure` line with the status the caller got and only the error's type name, never its text. A request the client gave up leaves a `cancelled` line, without a status if no answer had started. An address that matches no route leaves a line too, also without a login. A failed log write never changes the caller's answer
- **Domain event tracking**: All domain events extend `DomainEventBase` with `ActorId`, `ActorRole`, `CorrelationId` (nullable, backward compatible). Reference: [PAT-004](knowledge-base/patterns/PAT-004-domain-events-extend-base-with-actor-tracking.md)
- **Role assignment audit**: `role_assignment_audit` table tracks all role grant/revoke operations with actor context
- **Correlation IDs**: Every HTTP request gets a `CorrelationId` (from header or auto-generated), threaded through all events and logs for end-to-end traceability
