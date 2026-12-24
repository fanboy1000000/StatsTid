using System.Net.Http.Json;
using System.Text.Json;
using StatsTid.Auth;
using StatsTid.Backend.Api.Contracts;
using StatsTid.Backend.Api.Endpoints.Helpers;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.Infrastructure.Security;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Backend.Api.Endpoints;

public static class OvertimeEndpoints
{
    /// <summary>
    /// The 409 approve and reject answer when the pre-approval stopped being PENDING inside their
    /// transaction (QUAL-257): one sentence for both routes, date-free (ADR-040 D7).
    /// </summary>
    private const string PreApprovalNoLongerPendingError =
        "Pre-approval is no longer pending: another decision was recorded while this request was processed; nothing was applied";

    public static WebApplication MapOvertimeEndpoints(this WebApplication app)
    {
        // ── GET /api/overtime/{employeeId}/balance — Get overtime balance for employee/year ──
        app.MapGet("/api/overtime/{employeeId}/balance", async (
            string employeeId,
            int year,
            OvertimeBalanceRepository overtimeBalanceRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            if (actor.ActorRole == StatsTidRoles.Employee && employeeId != actor.ActorId)
                return Results.Json(new { error = "Access denied" }, statusCode: 403);

            if (actor.ActorRole != StatsTidRoles.Employee)
            {
                var (allowed, reason) = await scopeValidator.ValidateEmployeeAccessAsync(actor, employeeId, ct);
                if (!allowed)
                    return Results.Json(new { error = "Access denied", reason }, statusCode: 403);
            }

            var balance = await overtimeBalanceRepo.GetByEmployeeAndYearAsync(employeeId, year, ct);
            if (balance is null)
                return Results.NotFound(new { error = "Overtime balance not found" });

            // S120 / TASK-12000 — named record (BYTE-IDENTICAL wire JSON).
            return Results.Ok(new OvertimeBalanceResponse(
                BalanceId: balance.BalanceId,
                EmployeeId: balance.EmployeeId,
                AgreementCode: balance.AgreementCode,
                PeriodYear: balance.PeriodYear,
                Accumulated: balance.Accumulated,
                PaidOut: balance.PaidOut,
                AfspadseringUsed: balance.AfspadseringUsed,
                Remaining: balance.Remaining,
                CompensationModel: balance.CompensationModel,
                UpdatedAt: balance.UpdatedAt));
        }).RequireAuthorization("EmployeeOrAbove")
        .Produces<OvertimeBalanceResponse>(StatusCodes.Status200OK); // S120 / TASK-12000

        // ── GET /api/overtime/{employeeId}/governance — Check overtime governance via Rule Engine ──
        app.MapGet("/api/overtime/{employeeId}/governance", async (
            string employeeId,
            DateOnly periodStart,
            DateOnly periodEnd,
            decimal overtimeHours,
            bool? hasPreApproval,
            UserRepository userRepo,
            UserAgreementCodeRepository userAgreementCodeRepo,
            IHttpClientFactory httpClientFactory,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            if (actor.ActorRole == StatsTidRoles.Employee && employeeId != actor.ActorId)
                return Results.Json(new { error = "Access denied" }, statusCode: 403);

            if (actor.ActorRole != StatsTidRoles.Employee)
            {
                var (allowed, reason) = await scopeValidator.ValidateEmployeeAccessAsync(actor, employeeId, ct);
                if (!allowed)
                    return Results.Json(new { error = "Access denied", reason }, statusCode: 403);
            }

            var user = await userRepo.GetByIdAsync(employeeId, ct);
            if (user is null)
                return Results.NotFound(new { error = "Employee not found" });

            // S34 / TASK-3412 — ADR-023 D2 binding cutover for agreement_code on past-period
            // governance checks. Source the period-effective agreement_code from the dated
            // repository instead of the live `user.AgreementCode` cache: Rule Engine overtime
            // governance rules differ across AC / HK / PROSA, so a past-period governance
            // query must execute against the agreement that was in effect at periodStart, not
            // today's. ADR-023 D3 (Overtime governance = graceful-fallback HTTP consumer):
            // null dated lookup falls through to `user.AgreementCode` (defensive — shouldn't
            // happen post-backfill).
            var pastEffectiveAgreementCode = await userAgreementCodeRepo.GetByUserIdAtAsync(
                employeeId, periodStart, ct);
            var agreementCode = pastEffectiveAgreementCode ?? user.AgreementCode;

            // S73 / TASK-7300 (R1): the NAMED rule-engine client. The AD-HOC Authorization
            // forwarder that lived here (the one working site of the S73 incident) is
            // REPLACED by the central RuleEngineHeaderForwardingHandler — two coexisting
            // forwarding mechanisms are exactly the wiring drift that caused the incident.
            // Externally observable behavior is unchanged: the same bearer crosses the hop
            // (plus X-Correlation-Id, which the ad-hoc block never carried).
            var client = httpClientFactory.CreateClient(Http.RuleEngineClient.Name);
            var jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };

            // The engine reads no configuration of its own (ADR-043 D12), so this legacy route sends the
            // compiled one the engine used for it before: the profile's agreement and live OK version, no
            // position (R-8). A pair with no compiled entry sends none, and the engine's refusal answers the
            // 503 below, as the engine's failure did.
            // shortcut(QUAL-262): the overtime-governance warning uses the compiled agreement config, not the dated configured one, so a published or local overtime ceiling or pre-approval setting does not reach it (R-8); upgrade when the governance route retires or moves to the dated lookup (stage 2, S1-4)
            var config = StatsTid.SharedKernel.Config.CentralAgreementConfigs.TryGetConfig(agreementCode, user.OkVersion);

            var payload = new
            {
                profile = new
                {
                    employeeId,
                    agreementCode,
                    okVersion = user.OkVersion,
                    // Required by the engine's EmploymentProfile, so a profile without it does not bind (5a ruling
                    // T5). The users row's value: this route reads no dated profile.
                    employmentCategory = user.EmploymentCategory,
                },
                entries = Array.Empty<object>(),
                periodStart,
                periodEnd,
                overtimeHoursInPeriod = overtimeHours,
                hasPreApproval = hasPreApproval ?? false,
                config,
            };

            var response = await client.PostAsJsonAsync(
                "/api/rules/check-overtime-governance", payload, jsonOptions, ct);

            if (!response.IsSuccessStatusCode)
                return Results.Json(new { error = "Overtime governance check service unavailable" }, statusCode: 503);

            var result = await response.Content.ReadFromJsonAsync<ComplianceCheckResult>(jsonOptions, ct);

            // S120 / TASK-12000 — OWNER RULING #3 (dead-branch class; ONE ruling, TWO ops —
            // see the compliance/period sibling): a null here means a literal-null 2xx body
            // from the rule engine — proven defensive dead code (OvertimeGovernanceRule.Evaluate
            // returns a non-nullable ComplianceCheckResult). 502 upstream-invalid makes the
            // declared 200 STRUCTURALLY the full result.
            if (result is null)
                return Results.Json(new { error = "Invalid overtime governance response" }, statusCode: 502);

            return Results.Ok(result);
        }).RequireAuthorization("EmployeeOrAbove")
        // S120 / TASK-12000 — the NAMED SharedKernel model IS the wire shape (pass-through).
        .Produces<ComplianceCheckResult>(StatusCodes.Status200OK);

        // ── POST /api/overtime/pre-approval — Create pre-approval request ──
        app.MapPost("/api/overtime/pre-approval", async (
            OvertimePreApprovalRequest request,
            OvertimePreApprovalRepository preApprovalRepo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<OvertimePreApprovalCreated> auditMapper,
            AuditProjectionRepository auditRepo,
            UserRepository userRepo,
            OrgScopeValidator scopeValidator,
            // SEC-062 — the organisation-drift guard's WARNING.
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // Leaders create pre-approvals for their employees — validate scope. SEC-077: for another
            // person it takes a leader scope over them; one's own request states no minimum. SEC-062:
            // the sibling also returns the organisation it authorised, which the organisation-drift
            // guard compares with the employee's locked row when the request is on another person's
            // behalf.
            var createFloor = string.Equals(request.EmployeeId, actor.ActorId, StringComparison.Ordinal)
                ? null
                : StatsTidRoles.LocalLeader;
            var (allowed, reason, authorisedOrgId) = await scopeValidator.ValidateEmployeeAccessWithOrgAsync(
                actor, request.EmployeeId, createFloor, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            if (request.PeriodStart > request.PeriodEnd)
                return Results.BadRequest(new { error = "periodStart must not be after periodEnd" });

            if (request.MaxHours <= 0)
                return Results.BadRequest(new { error = "maxHours must be greater than 0" });

            var approval = new OvertimePreApproval
            {
                Id = Guid.NewGuid(),
                EmployeeId = request.EmployeeId,
                PeriodStart = request.PeriodStart,
                PeriodEnd = request.PeriodEnd,
                MaxHours = request.MaxHours,
                Status = "PENDING",
                Reason = request.Reason,
            };

            // Atomic in-tx repo write + outbox enqueue (ADR-018 D3, Pattern C: the event is the
            // audit-of-record, and the ADR-026 audit-projection row below indexes it).
            // Replaces the prior post-commit eventStore.AppendAsync shape so a process crash
            // between the DB insert and event emission can no longer leave a created
            // pre-approval row without its corresponding OvertimePreApprovalCreated event.
            // The OutboxPublisher drains outbox_events to the canonical event store under its
            // own ReadCommitted transaction (ADR-018 D4) at-least-once.
            var evt = new OvertimePreApprovalCreated
            {
                EmployeeId = request.EmployeeId,
                PeriodStart = request.PeriodStart,
                PeriodEnd = request.PeriodEnd,
                MaxHours = request.MaxHours,
                Status = "PENDING",
                ActorId = actor.ActorId,
                ActorRole = actor.ActorRole,
                CorrelationId = Guid.NewGuid(),
            };
            await using (var conn = connectionFactory.Create())
            {
                await conn.OpenAsync(ct);
                await using var tx = await conn.BeginTransactionAsync(ct);
                try
                {
                    // SEC-062 — the organisation-drift guard, first in the transaction, for a request on
                    // another person's behalf (creating one's own request is exempt and takes no row
                    // lock). The scope check above read the employee on its own connection; the locked
                    // row must still be in the organisation it authorised (a null authorisation fails
                    // closed), or a transfer committed in between: roll back, 409, nothing written.
                    if (!string.Equals(actor.ActorId, request.EmployeeId, StringComparison.Ordinal))
                    {
                        var lockedEmployee = await userRepo.GetByIdWithVersionAsync(conn, tx, request.EmployeeId, ct);
                        if (lockedEmployee is null)
                        {
                            await tx.RollbackAsync(ct);
                            return Results.NotFound(new { error = "Employee not found" });
                        }
                        if (authorisedOrgId is null
                            || !string.Equals(lockedEmployee.Value.User.PrimaryOrgId, authorisedOrgId, StringComparison.Ordinal))
                            return await OrganisationDriftGuard.RefuseAsync(
                                tx, loggerFactory, actor, "POST /api/overtime/pre-approval", ct);
                    }

                    await preApprovalRepo.CreateAsync(conn, tx, approval, ct);
                    // S44 TASK-4413: capture outbox_id for audit_projection insert
                    // (ADR-026 D2 sync-in-tx — TENANT_TARGETED, resolve employee org).
                    var outboxId = await outbox.EnqueueAndReturnIdAsync(
                        conn, tx, $"overtime-preapproval-{approval.Id}", evt, ct);
                    var auditUser = await userRepo.GetByIdAsync(conn, tx, request.EmployeeId, ct);
                    var auditCtx = new AuditProjectionContext(
                        ActorId: actor.ActorId,
                        ActorPrimaryOrgId: actor.OrgId,
                        CorrelationId: actor.CorrelationId,
                        OccurredAt: new DateTimeOffset(evt.OccurredAt),
                        ResolvedTargetOrgId: auditUser?.PrimaryOrgId
                            ?? throw new InvalidOperationException(
                                $"Audit projection: employee {request.EmployeeId} not found or inactive."));
                    var auditRow = auditMapper.Map(evt, auditCtx);
                    await auditRepo.InsertAsync(conn, tx, evt.EventId, outboxId, evt.EventType, auditRow, auditCtx, ct);
                    await tx.CommitAsync(ct);
                }
                catch
                {
                    await tx.RollbackAsync(ct);
                    throw;
                }
            }

            // S116 / TASK-11600 — named record (BYTE-IDENTICAL wire JSON; a TRUE 201).
            return Results.Created($"/api/overtime/pre-approval/{approval.Id}", new OvertimePreApprovalCreatedResponse(
                Id: approval.Id,
                EmployeeId: approval.EmployeeId,
                PeriodStart: approval.PeriodStart,
                PeriodEnd: approval.PeriodEnd,
                MaxHours: approval.MaxHours,
                Status: approval.Status,
                Reason: approval.Reason));
        }).RequireAuthorization("LeaderOrAbove")
        .Produces<OvertimePreApprovalCreatedResponse>(StatusCodes.Status201Created); // S116 / TASK-11600

        // ── GET /api/overtime/{employeeId}/pre-approvals — List pre-approvals ──
        app.MapGet("/api/overtime/{employeeId}/pre-approvals", async (
            string employeeId,
            DateOnly? periodStart,
            DateOnly? periodEnd,
            OvertimePreApprovalRepository preApprovalRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            if (actor.ActorRole == StatsTidRoles.Employee && employeeId != actor.ActorId)
                return Results.Json(new { error = "Access denied" }, statusCode: 403);

            if (actor.ActorRole != StatsTidRoles.Employee)
            {
                var (allowed, reason) = await scopeValidator.ValidateEmployeeAccessAsync(actor, employeeId, ct);
                if (!allowed)
                    return Results.Json(new { error = "Access denied", reason }, statusCode: 403);
            }

            var approvals = await preApprovalRepo.GetByEmployeeAndPeriodAsync(
                employeeId,
                periodStart ?? new DateOnly(2000, 1, 1),
                periodEnd ?? new DateOnly(2100, 12, 31),
                ct);

            // S116 / TASK-11600 — named record (BYTE-IDENTICAL wire JSON; the 10-field
            // per-employee element — a SEPARATE record from the S116 admin-list's 11-field one).
            return Results.Ok(approvals.Select(a => new OvertimePreApprovalListItem(
                Id: a.Id,
                EmployeeId: a.EmployeeId,
                PeriodStart: a.PeriodStart,
                PeriodEnd: a.PeriodEnd,
                MaxHours: a.MaxHours,
                ApprovedBy: a.ApprovedBy,
                ApprovedAt: a.ApprovedAt,
                Status: a.Status,
                Reason: a.Reason,
                CreatedAt: a.CreatedAt)));
        }).RequireAuthorization("EmployeeOrAbove")
        .Produces<IEnumerable<OvertimePreApprovalListItem>>(StatusCodes.Status200OK); // S116 / TASK-11600 — a BARE ARRAY

        // ── GET /api/overtime/pre-approvals — S116 / TASK-11601: the scope-bounded ADMIN list ──
        //
        // The NEW admin enumeration the OvertimePreApprovalManagement page's list read points at
        // (the pre-S116 FE called this route while it did not exist — the L3 404 defect). ADMISSION
        // mirrors GET /api/approval/pending's scope-aggregate loop VERBATIM in structure: resolve
        // the actor's scopes (empty → 403), iterate — GLOBAL sees all, ORG_ONLY sees exactly its
        // org — and dedupe rows across scopes. The ORG DERIVATION lives in the repo's users JOIN
        // (overtime_pre_approvals has NO org column; users.primary_org_id is the only source), and
        // that join's is_active = TRUE predicate is the Step-0b CONVERGENT pin: a terminated
        // employee's rows must NOT appear (see == act — the approve/reject path is fail-closed for
        // inactive targets, so an unfiltered list would render always-403 Godkend/Afvis buttons).
        // ALL statuses are enumerable (not PENDING-only). Typed from birth (PAT-012 paved road):
        // the op NEVER enters the grandfather manifest.
        app.MapGet("/api/overtime/pre-approvals", async (
            OvertimePreApprovalRepository preApprovalRepo,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            if (actor.Scopes is null || actor.Scopes.Length == 0)
                return Results.Json(new { error = "Access denied", reason = "No scopes assigned" }, statusCode: 403);

            var allRows = new List<OvertimePreApprovalAdminRow>();
            var seenIds = new HashSet<Guid>();

            foreach (var scope in actor.Scopes)
            {
                // SEC-077: a role below leader lists nobody's request, a GLOBAL scope included.
                if (!StatsTidRoles.IsAtLeast(scope.Role, StatsTidRoles.LocalLeader))
                    continue;

                IReadOnlyList<OvertimePreApprovalAdminRow> scopeRows;

                if (scope.ScopeType == "GLOBAL")
                {
                    // GLOBAL scope: all pre-approvals (the null-org variant).
                    scopeRows = await preApprovalRepo.GetAllScopedWithEmployeeNamesAsync(null, ct);
                }
                else if (scope.ScopeType == "ORG_ONLY" && scope.OrgId is not null)
                {
                    // ORG_ONLY: exactly that org (S93/ADR-035: exact membership, no subtree).
                    scopeRows = await preApprovalRepo.GetAllScopedWithEmployeeNamesAsync(scope.OrgId, ct);
                }
                else
                {
                    continue;
                }

                // Deduplicate across scopes
                foreach (var row in scopeRows)
                {
                    if (seenIds.Add(row.Approval.Id))
                        allRows.Add(row);
                }
            }

            // The 11-field admin element = the 10-field per-employee core + the NON-NULL
            // employeeName from the admission join — a SEPARATE record (an optional shared member
            // would add employeeName: null to the existing per-employee wire).
            return Results.Ok(allRows.Select(r => new OvertimePreApprovalAdminListItem(
                Id: r.Approval.Id,
                EmployeeId: r.Approval.EmployeeId,
                PeriodStart: r.Approval.PeriodStart,
                PeriodEnd: r.Approval.PeriodEnd,
                MaxHours: r.Approval.MaxHours,
                ApprovedBy: r.Approval.ApprovedBy,
                ApprovedAt: r.Approval.ApprovedAt,
                Status: r.Approval.Status,
                Reason: r.Approval.Reason,
                CreatedAt: r.Approval.CreatedAt,
                EmployeeName: r.EmployeeName)));
        }).RequireAuthorization("LeaderOrAbove")
        .Produces<IEnumerable<OvertimePreApprovalAdminListItem>>(StatusCodes.Status200OK); // S116 / TASK-11601 — a BARE ARRAY

        // ── PUT /api/overtime/pre-approval/{id}/approve — Approve pre-approval ──
        app.MapPut("/api/overtime/pre-approval/{id}/approve", async (
            Guid id,
            OvertimeApprovalRequest? request,
            OvertimePreApprovalRepository preApprovalRepo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<OvertimePreApprovalApproved> auditMapper,
            AuditProjectionRepository auditRepo,
            UserRepository userRepo,
            OrgScopeValidator scopeValidator,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            var existing = await preApprovalRepo.GetByIdAsync(id, ct);
            if (existing is null)
                return Results.NotFound(new { error = "Pre-approval not found" });

            // ── S147 / SEC-056 (owner Q-A = (a)) — SEGREGATION OF DUTIES (self-decision guard) ─────────
            // Nobody approves an overtime pre-approval that names THEMSELVES (RES-003; the overtime
            // sibling of SEC-009). Placed right after the row load, BEFORE the scope check and BEFORE
            // the status check, so a self-request on a non-PENDING row still self-denies (403) rather
            // than leaking the row's state as a 400 (SEC-055's lesson). A structured WARNING log for
            // detection — NOT an audit row (a denied action is not a domain event). The reason is
            // date-free (ADR-040 D7).
            if (ApprovalSelfGuard.IsSelf(actor, existing.EmployeeId))
            {
                loggerFactory.CreateLogger(ApprovalSelfGuard.OvertimeLogCategory).LogWarning(
                    "SEC-056 self-decision denied: actor {ActorId} on own overtime pre-approval {PreApprovalId} (approve)",
                    actor.ActorId, id);
                return Results.Json(
                    new { error = "Access denied", reason = "self-decision on an overtime pre-approval is not permitted (segregation of duties)" },
                    statusCode: 403);
            }

            // Validate scope access to the employee. SEC-062: the sibling also returns the organisation
            // it authorised, which the organisation-drift guard compares with the employee's locked row.
            var (allowed, reason, authorisedOrgId) = await scopeValidator.ValidateEmployeeAccessWithOrgAsync(
                actor, existing.EmployeeId, StatsTidRoles.LocalLeader, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            if (existing.Status != "PENDING")
                return Results.BadRequest(new { error = $"Pre-approval is already {existing.Status}" });

            // Atomic in-tx status mutation + outbox enqueue (ADR-018 D3, Pattern C: the
            // OvertimePreApprovalApproved event itself carries actor metadata via DomainEventBase
            // per PAT-004 and is the audit-of-record for this state change, and the ADR-026
            // audit-projection row below indexes it).
            // Pre-S26 the status flipped silently with no event emitted; post-S26 the status
            // change + new-event emission ride a single tx so a process crash between the
            // UPDATE and event emission cannot leave the row in APPROVED state without its
            // corresponding event in the canonical event store.
            await using var conn = connectionFactory.Create();
            await conn.OpenAsync(ct);
            // ReadCommitted pinned (PAT-015): the QUAL-257 guard below depends on it. Under READ
            // COMMITTED a second decision waits on the employee's users row, then its UPDATE reads the
            // pre-approval row as committed, finds it no longer PENDING, changes 0 rows and answers the
            // clean 409. Under REPEATABLE READ or SERIALIZABLE the same UPDATE would raise a
            // serialization failure (a 500) instead. The default overload resolves to the same level.
            await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
            try
            {
                // SEC-062 — the organisation-drift guard, first in the transaction: the employee's row
                // locked, in the organisation the scope check authorised (a null authorisation fails
                // closed), or a transfer committed in between: roll back, 409, nothing written.
                var lockedEmployee = await userRepo.GetByIdWithVersionAsync(conn, tx, existing.EmployeeId, ct);
                if (lockedEmployee is null)
                {
                    await tx.RollbackAsync(ct);
                    return Results.NotFound(new { error = "Employee not found" });
                }
                if (authorisedOrgId is null
                    || !string.Equals(lockedEmployee.Value.User.PrimaryOrgId, authorisedOrgId, StringComparison.Ordinal))
                    return await OrganisationDriftGuard.RefuseAsync(
                        tx, loggerFactory, actor, "PUT /api/overtime/pre-approval/{id}/approve", ct);

                // QUAL-257 — the decision lands only on a PENDING row. The PENDING check above reads the
                // row before this transaction, so a decision committed since then is invisible to it.
                // Approve and reject both lock the employee's users row first, so a second decision on
                // the same pre-approval waits there until the first commits; at READ COMMITTED (the
                // level this transaction opens on) this UPDATE then reads the committed status, its
                // PENDING predicate changes no row, and the request rolls back with 409 before any event
                // or audit row. (Without that lock the predicate still holds: an UPDATE that waits on the
                // row re-checks its WHERE against the committed version.)
                if (!await preApprovalRepo.UpdateStatusAsync(conn, tx, id, "APPROVED", actor.ActorId, request?.Reason, ct))
                {
                    await tx.RollbackAsync(ct);
                    return Results.Conflict(new { error = PreApprovalNoLongerPendingError });
                }
                var @event = new OvertimePreApprovalApproved
                {
                    PreApprovalId = id,
                    EmployeeId = existing.EmployeeId,
                    ApprovedBy = actor.ActorId ?? "system",
                    Reason = request?.Reason,
                    ActorId = actor.ActorId,
                    ActorRole = actor.ActorRole,
                    CorrelationId = actor.CorrelationId,
                };
                // S44 TASK-4413: capture outbox_id for audit_projection insert
                // (ADR-026 D2 sync-in-tx — TENANT_TARGETED, resolve employee org).
                var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"overtime-preapproval-{id}", @event, ct);
                var auditUser = await userRepo.GetByIdAsync(conn, tx, existing.EmployeeId, ct);
                var auditCtx = new AuditProjectionContext(
                    ActorId: actor.ActorId,
                    ActorPrimaryOrgId: actor.OrgId,
                    CorrelationId: actor.CorrelationId,
                    OccurredAt: new DateTimeOffset(@event.OccurredAt),
                    ResolvedTargetOrgId: auditUser?.PrimaryOrgId
                            ?? throw new InvalidOperationException(
                                $"Audit projection: employee {existing?.EmployeeId ?? "unknown"} not found or inactive."));
                var auditRow = auditMapper.Map(@event, auditCtx);
                await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);
                await tx.CommitAsync(ct);
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }

            // S116 / TASK-11600 — named record (BYTE-IDENTICAL wire JSON; a SEPARATE sibling from
            // the reject record — the shapes differ by approvedBy).
            return Results.Ok(new OvertimePreApprovalApproveResponse(
                Id: id, Status: "APPROVED", ApprovedBy: actor.ActorId, Reason: request?.Reason));
        }).RequireAuthorization("LeaderOrAbove")
        .Produces<OvertimePreApprovalApproveResponse>(StatusCodes.Status200OK); // S116 / TASK-11600

        // ── PUT /api/overtime/pre-approval/{id}/reject — Reject pre-approval ──
        app.MapPut("/api/overtime/pre-approval/{id}/reject", async (
            Guid id,
            OvertimeApprovalRequest? request,
            OvertimePreApprovalRepository preApprovalRepo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<OvertimePreApprovalRejected> auditMapper,
            AuditProjectionRepository auditRepo,
            UserRepository userRepo,
            OrgScopeValidator scopeValidator,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            var existing = await preApprovalRepo.GetByIdAsync(id, ct);
            if (existing is null)
                return Results.NotFound(new { error = "Pre-approval not found" });

            // ── S147 / SEC-056 — SEGREGATION OF DUTIES (self-decision guard) ──────────────────────────
            // Reject is a decision too: nobody rejects an overtime pre-approval that names THEMSELVES.
            // Same early placement as approve (after the load, BEFORE the scope and status checks) so a
            // self-request on a non-PENDING row self-denies (403), never a state-leaking 400. WARNING
            // log, no audit row; date-free reason.
            if (ApprovalSelfGuard.IsSelf(actor, existing.EmployeeId))
            {
                loggerFactory.CreateLogger(ApprovalSelfGuard.OvertimeLogCategory).LogWarning(
                    "SEC-056 self-decision denied: actor {ActorId} on own overtime pre-approval {PreApprovalId} (reject)",
                    actor.ActorId, id);
                return Results.Json(
                    new { error = "Access denied", reason = "self-decision on an overtime pre-approval is not permitted (segregation of duties)" },
                    statusCode: 403);
            }

            // SEC-062: the sibling also returns the organisation it authorised (as on approve).
            var (allowed, reason, authorisedOrgId) = await scopeValidator.ValidateEmployeeAccessWithOrgAsync(
                actor, existing.EmployeeId, StatsTidRoles.LocalLeader, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            if (existing.Status != "PENDING")
                return Results.BadRequest(new { error = $"Pre-approval is already {existing.Status}" });

            // Atomic in-tx status mutation + outbox enqueue (ADR-018 D3, Pattern C). See
            // approve handler above for rationale; symmetric shape with the rejection event.
            await using var conn = connectionFactory.Create();
            await conn.OpenAsync(ct);
            // ReadCommitted pinned (PAT-015): the QUAL-257 guard below depends on it, as on approve.
            // Under READ COMMITTED a second decision waits on the employee's users row, then its UPDATE
            // reads the pre-approval row as committed, finds it no longer PENDING, changes 0 rows and
            // answers the clean 409; under REPEATABLE READ or SERIALIZABLE the same UPDATE would raise a
            // serialization failure (a 500) instead. The default overload resolves to the same level.
            await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
            try
            {
                // SEC-062 — the organisation-drift guard, first in the transaction (as on approve).
                var lockedEmployee = await userRepo.GetByIdWithVersionAsync(conn, tx, existing.EmployeeId, ct);
                if (lockedEmployee is null)
                {
                    await tx.RollbackAsync(ct);
                    return Results.NotFound(new { error = "Employee not found" });
                }
                if (authorisedOrgId is null
                    || !string.Equals(lockedEmployee.Value.User.PrimaryOrgId, authorisedOrgId, StringComparison.Ordinal))
                    return await OrganisationDriftGuard.RefuseAsync(
                        tx, loggerFactory, actor, "PUT /api/overtime/pre-approval/{id}/reject", ct);

                // QUAL-257 — the decision lands only on a PENDING row, as on approve: a concurrent
                // decision waits at the users-row lock above until the first commits, then this UPDATE
                // reads the committed status (READ COMMITTED), changes no row, and the request rolls
                // back with 409 before any event or audit row.
                if (!await preApprovalRepo.UpdateStatusAsync(conn, tx, id, "REJECTED", actor.ActorId, request?.Reason, ct))
                {
                    await tx.RollbackAsync(ct);
                    return Results.Conflict(new { error = PreApprovalNoLongerPendingError });
                }
                var @event = new OvertimePreApprovalRejected
                {
                    PreApprovalId = id,
                    EmployeeId = existing.EmployeeId,
                    RejectedBy = actor.ActorId ?? "system",
                    Reason = request?.Reason,
                    ActorId = actor.ActorId,
                    ActorRole = actor.ActorRole,
                    CorrelationId = actor.CorrelationId,
                };
                // S44 TASK-4413: capture outbox_id for audit_projection insert
                // (ADR-026 D2 sync-in-tx — TENANT_TARGETED, resolve employee org).
                var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"overtime-preapproval-{id}", @event, ct);
                var auditUser = await userRepo.GetByIdAsync(conn, tx, existing.EmployeeId, ct);
                var auditCtx = new AuditProjectionContext(
                    ActorId: actor.ActorId,
                    ActorPrimaryOrgId: actor.OrgId,
                    CorrelationId: actor.CorrelationId,
                    OccurredAt: new DateTimeOffset(@event.OccurredAt),
                    ResolvedTargetOrgId: auditUser?.PrimaryOrgId
                            ?? throw new InvalidOperationException(
                                $"Audit projection: employee {existing?.EmployeeId ?? "unknown"} not found or inactive."));
                var auditRow = auditMapper.Map(@event, auditCtx);
                await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);
                await tx.CommitAsync(ct);
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }

            // S116 / TASK-11600 — named record (BYTE-IDENTICAL wire JSON).
            return Results.Ok(new OvertimePreApprovalRejectResponse(
                Id: id, Status: "REJECTED", Reason: request?.Reason));
        }).RequireAuthorization("LeaderOrAbove")
        .Produces<OvertimePreApprovalRejectResponse>(StatusCodes.Status200OK); // S116 / TASK-11600

        // ── POST /api/overtime/{employeeId}/compensate — Apply compensation (payout or afspadsering) ──
        app.MapPost("/api/overtime/{employeeId}/compensate", async (
            string employeeId,
            OvertimeCompensateRequest request,
            OvertimeBalanceRepository overtimeBalanceRepo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            OrgScopeValidator scopeValidator,
            // SEC-062 — the organisation-drift guard's locked read of the employee's row.
            UserRepository userRepo,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // ── S147 / SEC-056 — SEGREGATION OF DUTIES (self-decision guard) ──────────────────────────
            // Nobody pays out or converts their OWN overtime. At the top of the handler, BEFORE the
            // scope check and every validation, so a self-request is refused (403) whatever its body.
            // Defence in depth until the overtime ledger replaces this route (ADR-043 D8, stage 2): no production write feeds
            // the balance today, so compensate cannot reach its update — the guard closes the path
            // before anything can. WARNING log, no audit row; date-free reason.
            if (ApprovalSelfGuard.IsSelf(actor, employeeId))
            {
                loggerFactory.CreateLogger(ApprovalSelfGuard.OvertimeLogCategory).LogWarning(
                    "SEC-056 self-decision denied: actor {ActorId} on own overtime balance {PeriodYear} (compensate)",
                    actor.ActorId, request.PeriodYear);
                return Results.Json(
                    new { error = "Access denied", reason = "self-decision on overtime compensation is not permitted (segregation of duties)" },
                    statusCode: 403);
            }

            // SEC-062: the sibling also returns the organisation it authorised, which the
            // organisation-drift guard compares with the employee's locked row.
            var (allowed, reason, authorisedOrgId) = await scopeValidator.ValidateEmployeeAccessWithOrgAsync(
                actor, employeeId, StatsTidRoles.LocalLeader, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            if (request.Hours <= 0)
                return Results.BadRequest(new { error = "hours must be greater than 0" });

            if (request.CompensationType is not ("PAYOUT" or "AFSPADSERING"))
                return Results.BadRequest(new { error = "compensationType must be PAYOUT or AFSPADSERING" });

            // Check balance exists
            var balance = await overtimeBalanceRepo.GetByEmployeeAndYearAsync(employeeId, request.PeriodYear, ct);
            if (balance is null)
                return Results.NotFound(new { error = "Overtime balance not found for the given period year" });

            // Check sufficient remaining hours
            if (request.Hours > balance.Remaining)
                return Results.BadRequest(new { error = $"Insufficient remaining hours. Available: {balance.Remaining}" });

            // Atomic in-tx balance adjustment + outbox enqueue (ADR-018 D3, Pattern C — no
            // audit row): the event is enqueued only when the guarded UPDATE changed the row, in
            // the same transaction, so the balance and OvertimeCompensationApplied commit or roll
            // back together. The UPDATE's WHERE refuses when the remaining hours no longer cover
            // the request — a concurrent compensation committed after the pre-check above (READ
            // COMMITTED re-checks the WHERE against the committed row). Then the handler rolls back
            // and answers 409, recording no event for hours that were not settled (QUAL-239).
            // The OutboxPublisher drains outbox_events to the canonical event store under its
            // own ReadCommitted transaction (ADR-018 D4) at-least-once.
            var evt = new OvertimeCompensationApplied
            {
                EmployeeId = employeeId,
                PeriodYear = request.PeriodYear,
                Hours = request.Hours,
                ConvertedHours = request.Hours,
                CompensationType = request.CompensationType,
                OvertimeType = "OVERTIME",
                ActorId = actor.ActorId,
                ActorRole = actor.ActorRole,
                CorrelationId = Guid.NewGuid(),
            };
            await using (var conn = connectionFactory.Create())
            {
                await conn.OpenAsync(ct);
                await using var tx = await conn.BeginTransactionAsync(ct);
                try
                {
                    // SEC-062 — the organisation-drift guard, first in the transaction, before the
                    // guarded balance updates and their 409: the employee's row locked, in the
                    // organisation the scope check authorised (a null authorisation fails closed), or a
                    // transfer committed in between: roll back, 409, nothing written.
                    var lockedEmployee = await userRepo.GetByIdWithVersionAsync(conn, tx, employeeId, ct);
                    if (lockedEmployee is null)
                    {
                        await tx.RollbackAsync(ct);
                        return Results.NotFound(new { error = "Employee not found" });
                    }
                    if (authorisedOrgId is null
                        || !string.Equals(lockedEmployee.Value.User.PrimaryOrgId, authorisedOrgId, StringComparison.Ordinal))
                        return await OrganisationDriftGuard.RefuseAsync(
                            tx, loggerFactory, actor, "POST /api/overtime/{employeeId}/compensate", ct);

                    bool updated;
                    if (request.CompensationType == "PAYOUT")
                    {
                        updated = (await overtimeBalanceRepo.AdjustPaidOutAsync(
                            conn, tx, employeeId, request.PeriodYear, request.Hours, ct)).Success;
                    }
                    else
                    {
                        updated = (await overtimeBalanceRepo.AdjustAfspadseringAsync(
                            conn, tx, employeeId, request.PeriodYear, request.Hours, ct)).Success;
                    }

                    if (!updated)
                    {
                        await tx.RollbackAsync(ct);
                        return Results.Conflict(new { error = "Insufficient remaining hours: the overtime balance changed while this request was processed; nothing was applied" });
                    }

                    await outbox.EnqueueAsync(
                        conn,
                        tx,
                        $"overtime-balance-{employeeId}-{request.PeriodYear}",
                        evt,
                        ct);
                    await tx.CommitAsync(ct);
                }
                catch
                {
                    await tx.RollbackAsync(ct);
                    throw;
                }
            }

            // S120 / TASK-12000 — named record (BYTE-IDENTICAL wire JSON; the 5-member echo,
            // both compensation branches shape-uniform). Response-shaping ONLY — the in-tx
            // event/outbox construction above is byte-untouched (P6 fence).
            return Results.Ok(new OvertimeCompensateResponse(
                EmployeeId: employeeId,
                PeriodYear: request.PeriodYear,
                Hours: request.Hours,
                CompensationType: request.CompensationType,
                Applied: true));
        }).RequireAuthorization("LeaderOrAbove")
        .Produces<OvertimeCompensateResponse>(StatusCodes.Status200OK); // S120 / TASK-12000

        // ── GET /api/overtime/{employeeId}/compensation-choice — Get employee's compensation choice ──
        app.MapGet("/api/overtime/{employeeId}/compensation-choice", async (
            string employeeId,
            int periodYear,
            OvertimeBalanceRepository overtimeBalanceRepo,
            ConfigResolutionService configService,
            UserRepository userRepo,
            UserAgreementCodeRepository userAgreementCodeRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            if (actor.ActorRole == StatsTidRoles.Employee && employeeId != actor.ActorId)
                return Results.Json(new { error = "Access denied" }, statusCode: 403);

            if (actor.ActorRole != StatsTidRoles.Employee)
            {
                var (allowed, reason) = await scopeValidator.ValidateEmployeeAccessAsync(actor, employeeId, ct);
                if (!allowed)
                    return Results.Json(new { error = "Access denied", reason }, statusCode: 403);
            }

            var balance = await overtimeBalanceRepo.GetByEmployeeAndYearAsync(employeeId, periodYear, ct);

            if (balance is not null)
            {
                // S120 / TASK-12000 — ONE record for both branches (same 4 keys, value-differing
                // `source` — NOT polymorphic). BYTE-IDENTICAL wire JSON.
                return Results.Ok(new CompensationChoiceResponse(
                    EmployeeId: employeeId,
                    PeriodYear: periodYear,
                    CompensationModel: balance.CompensationModel,
                    Source: "balance"));
            }

            // No balance row for the year: the default model of the agreement configuration in force
            // on 1 January of the period year.
            var user = await userRepo.GetByIdAsync(employeeId, ct);
            if (user is null)
                return Results.NotFound(new { error = "Employee not found" });

            // S34 / TASK-3412 — ADR-023 D2 binding cutover for agreement_code on past-period
            // compensation-model fallback selection. AC vs HK vs PROSA compensation rules
            // differ; sourcing the agreement that was in effect at the START of the period
            // year (Jan 1) ensures past-year queries return the correct DefaultCompensationModel
            // for that year's agreement. ADR-023 D3 graceful fallback to live cache if dated
            // lookup is null.
            var periodYearStart = new DateOnly(periodYear, 1, 1);
            var pastEffectiveAgreementCode = await userAgreementCodeRepo.GetByUserIdAtAsync(
                employeeId, periodYearStart, ct);
            var agreementCode = pastEffectiveAgreementCode ?? user.AgreementCode;

            // The central configuration in force on 1 January, asked with that day's own OK version
            // (ADR-040 D4, ADR-043 D12): no override or profile column changes the compensation model.
            // Fail-closed (P-13): a refusal leaves the handler for the Backend's one mapping.
            var config = await configService.ResolveCentralAsync(
                agreementCode, StatsTid.SharedKernel.Calendar.OkVersionResolver.ResolveVersion(periodYearStart),
                periodYearStart, ct);

            return Results.Ok(new CompensationChoiceResponse(
                EmployeeId: employeeId,
                PeriodYear: periodYear,
                CompensationModel: config.DefaultCompensationModel,
                Source: "config_default"));
        }).RequireAuthorization("EmployeeOrAbove")
        .Produces<CompensationChoiceResponse>(StatusCodes.Status200OK); // S120 / TASK-12000

        // ── PUT /api/overtime/{employeeId}/compensation-choice — Set compensation choice ──
        app.MapPut("/api/overtime/{employeeId}/compensation-choice", async (
            string employeeId,
            CompensationChoiceRequest request,
            OvertimeBalanceRepository overtimeBalanceRepo,
            ConfigResolutionService configService,
            UserRepository userRepo,
            UserAgreementCodeRepository userAgreementCodeRepo,
            OrgScopeValidator scopeValidator,
            // S147 / TASK-14710 (QUAL-230 T5a point 3; R-22) — the departed-subject write floor's
            // date seam (read once below, PAT-028) and its refusal log.
            TimeProvider timeProvider,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // Only own data
            if (employeeId != actor.ActorId)
                return Results.Json(new { error = "Access denied", reason = "Employees can only set their own compensation choice" }, statusCode: 403);

            if (request.CompensationModel is not ("AFSPADSERING" or "UDBETALING"))
                return Results.BadRequest(new { error = "compensationModel must be AFSPADSERING or UDBETALING" });

            // Check if employee compensation choice is allowed
            var user = await userRepo.GetByIdAsync(employeeId, ct);
            if (user is null)
                return Results.NotFound(new { error = "Employee not found" });

            // S147 / TASK-14710 (QUAL-230 T5a point 3; R-22; OQ-2) — the departed-subject write floor,
            // after the self check and the subject read. This PUT sets the year's payout-or-time-off
            // model on overtime_balances, which matters for pay, and it is self-only, so the floor
            // reduces to "has the actor left?": from the day after their last working day a leaver's
            // still-valid token cannot change it, whatever their role. The subject read above stays
            // active-only: no HR path needs this route, the leaver is still active during the grace
            // (D+1 .. D+5), and after D+6 no leaver token can exist. `today` is the handler's single
            // business-date read.
            var today = StatsTid.SharedKernel.Calendar.CopenhagenBusinessDate.Today(timeProvider);
            var floorClause = DepartedSubjectWriteFloor.RefusingClause(user, actor, today);
            if (floorClause is not null)
                return DepartedSubjectWriteFloor.Refusal(
                    loggerFactory, actor, user.UserId, floorClause, "PUT /api/overtime/{employeeId}/compensation-choice");

            // S34 / TASK-3412 — ADR-023 D2 binding cutover for agreement_code on past-period
            // compensation-choice config rule evaluation + new balance row creation. The
            // "EmployeeCompensationChoice enabled?" rule may differ across AC/HK/PROSA, and
            // a balance row persisted for a past period must record the agreement that was
            // effective at the START of that year (Jan 1) — not today's. ADR-023 D3 graceful
            // fallback to live cache when dated lookup returns null.
            var periodYearStart = new DateOnly(request.PeriodYear, 1, 1);
            var pastEffectiveAgreementCode = await userAgreementCodeRepo.GetByUserIdAtAsync(
                employeeId, periodYearStart, ct);
            var agreementCode = pastEffectiveAgreementCode ?? user.AgreementCode;

            // The central configuration in force on 1 January, asked with that day's own OK version
            // (ADR-040 D4, ADR-043 D12), read before the upsert: a refusal leaves the handler for the
            // Backend's one mapping with nothing written (P-13).
            var config = await configService.ResolveCentralAsync(
                agreementCode, StatsTid.SharedKernel.Calendar.OkVersionResolver.ResolveVersion(periodYearStart),
                periodYearStart, ct);
            if (!config.EmployeeCompensationChoice)
                return Results.BadRequest(new { error = "Employee compensation choice is not enabled for this agreement" });

            // Upsert the balance record with the new compensation model
            var balance = await overtimeBalanceRepo.GetByEmployeeAndYearAsync(employeeId, request.PeriodYear, ct);
            if (balance is null)
            {
                // Create a new balance record with zero values
                var newBalance = new OvertimeBalance
                {
                    BalanceId = Guid.NewGuid(),
                    EmployeeId = employeeId,
                    AgreementCode = agreementCode,
                    PeriodYear = request.PeriodYear,
                    Accumulated = 0m,
                    PaidOut = 0m,
                    AfspadseringUsed = 0m,
                    CompensationModel = request.CompensationModel,
                    UpdatedAt = DateTime.UtcNow,
                };
                await overtimeBalanceRepo.UpsertAsync(newBalance, ct);
            }
            else
            {
                var updated = new OvertimeBalance
                {
                    BalanceId = balance.BalanceId,
                    EmployeeId = balance.EmployeeId,
                    AgreementCode = balance.AgreementCode,
                    PeriodYear = balance.PeriodYear,
                    Accumulated = balance.Accumulated,
                    PaidOut = balance.PaidOut,
                    AfspadseringUsed = balance.AfspadseringUsed,
                    CompensationModel = request.CompensationModel,
                    UpdatedAt = DateTime.UtcNow,
                };
                await overtimeBalanceRepo.UpsertAsync(updated, ct);
            }

            // S120 / TASK-12000 — named record (BYTE-IDENTICAL wire JSON; the 3-member echo).
            return Results.Ok(new CompensationChoiceUpdateResponse(
                EmployeeId: employeeId,
                PeriodYear: request.PeriodYear,
                CompensationModel: request.CompensationModel));
        }).RequireAuthorization("EmployeeOrAbove")
        .Produces<CompensationChoiceUpdateResponse>(StatusCodes.Status200OK); // S120 / TASK-12000

        return app;
    }

    // ── Request DTOs ──

    public record OvertimePreApprovalRequest(
        string EmployeeId,
        DateOnly PeriodStart,
        DateOnly PeriodEnd,
        decimal MaxHours,
        string? Reason);

    public record OvertimeApprovalRequest(string? Reason);

    public record OvertimeCompensateRequest(
        int PeriodYear,
        decimal Hours,
        string CompensationType);

    public record CompensationChoiceRequest(
        int PeriodYear,
        string CompensationModel);
}
