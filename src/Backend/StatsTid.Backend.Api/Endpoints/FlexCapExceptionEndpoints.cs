using System.Data;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Backend.Api.Contracts;
using StatsTid.Backend.Api.Endpoints.Helpers;
using StatsTid.Backend.Api.Validators;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.Infrastructure.Security;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Backend.Api.Endpoints;

/// <summary>
/// A manager's exception to the flex cap (ADR-043 D6; HRP-029): a dated decision, for one person and one calendar
/// month, that the month's month-end cap test removes nothing, so the hours above the institution's plus cap stand
/// instead of being forfeited or paid out (the default, "bortfalder som udgangspunkt"). A test just before an exit is
/// not changed (owner answer OQ-W2e-1 = (b)). Three routes: the read of a person's exceptions, the grant and the
/// revoke. A revoke never deletes: the row stays REVOKED, so the table is its own history.
///
/// <para><b>Who decides (ADR-043 D3 (b) and (d); RES-003).</b> Every route is <c>LeaderOrAbove</c>. First, a token
/// with no actor id is refused, 403 with the fixed reason <see cref="NoIdentityReason"/> (the approval routes' answer),
/// so <c>decided_by</c> and <c>revoked_by</c> always name a person and the self check below always has an id to compare
/// (R-5a-158). Then, before anything is read, nobody decides on their own balance: a request on the actor's own id
/// answers 403 with one fixed, date-free reason, for every role, GlobalAdmin included, with a WARNING log line (S150
/// W2e-11, the approve route's placement). Then the authority to approve the person's month, exactly as the approve
/// route decides it: the terminated-inclusive org-scope check at the LocalHR floor, else the combined predicate (the designated approver, a
/// stand-in or a unit leader) at today, never bare organisation scope. The read admits exactly whom the writes admit
/// (ADR-027 D13). A departed person inherits the approve route's rule unchanged: their manager until five days after the
/// last day, HR from the sixth. Every 403 is date-free (ADR-040 D7).</para>
///
/// <para><b>Each write is one transaction</b> at READ COMMITTED (PAT-015; ADR-018 D3, ADR-026 D2), inside
/// <see cref="TreeRootDriftRetry.RunAsync"/>, in this order (S150 W2e-6): (1) the pay-inputs lock exclusive, the first
/// statement (<see cref="PayInputsLock"/>); (2) the person's reporting-tree advisory, terminated-inclusive; (3) for an
/// actor the org-scope arm admitted, the organisation that lock found compared with the one the check authorised
/// (SEC-062; 409 on drift); (4) the person's <c>unit-org-</c> advisory; (5) the combined predicate evaluated once under
/// those locks, on the transaction: an actor the org-scope arm did not admit is refused on false, and its answer is the
/// recorded authority arm (<c>MANAGER_PATH</c> when it holds, else <c>HR_SCOPE</c>; W2e-12); (6) the exception row;
/// (7) the write, the <c>FlexCapExceptionChanged</c> outbox event on <c>flex-cap-exception-{employeeId}</c>, its
/// audit-projection row and the worklist rows; commit. Any failure keeps none of them. The order pay inputs, tree,
/// <c>unit-org-</c> is the user edit's. No <c>users</c> row lock. No <c>employee-</c> lock: an exception is not quota
/// allocation, so nothing is re-derived.</para>
///
/// <para><b>Payroll's recording and HR's worklist.</b> Because both writes take the pay-inputs lock, a write and
/// payroll's recording of a month take turns. A recording that committed first is listed on HR's worklist by the write: every month of the
/// person's already sent to payroll from the exception's month on, open-ended
/// (<see cref="HrBackdateWorklistRepository.WriteForFlexCapExceptionChangeAsync"/>), because the exception can change
/// the month's closing and every later month opens on it.</para>
/// </summary>
public static class FlexCapExceptionEndpoints
{
    private const string ReadRoute = "GET /api/flex-cap-exceptions/{employeeId}";
    private const string GrantRoute = "POST /api/flex-cap-exceptions/{employeeId}";
    private const string RevokeRoute = "POST /api/flex-cap-exceptions/{employeeId}/{exceptionId}/revoke";

    /// <summary>The one date-free reason every route answers a request on the actor's own id with (ADR-040 D7).</summary>
    private const string SelfReason =
        "A flex cap exception cannot be decided on one's own balance; another approver must decide it";

    /// <summary>The one date-free reason every route answers a token with no actor id with, before the self check: the
    /// approval routes' answer to a missing identity (<c>ApprovalEndpoints</c>, the team overview and the allocation
    /// breakdown), in this file's 403 shape.</summary>
    private const string NoIdentityReason = "No actor identity";

    public static WebApplication MapFlexCapExceptionEndpoints(this WebApplication app)
    {
        // GET /api/flex-cap-exceptions/{employeeId}?year=YYYY&month=M — the person's exceptions, ACTIVE and REVOKED,
        //   ordered by month; only one month's when year and month are both given.
        //   200 a bare array · 403 no actor id, self or not admitted · 400 a month half given or out of range.
        app.MapGet("/api/flex-cap-exceptions/{employeeId}", async (
            string employeeId,
            int? year,
            int? month,
            FlexCapExceptionRepository exceptionRepo,
            OrgScopeValidator scopeValidator,
            DesignatedApproverAuthorizer designatedAuthorizer,
            TimeProvider timeProvider,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            if (string.IsNullOrEmpty(actor.ActorId))
                return Forbidden(NoIdentityReason);
            if (RefuseSelf(loggerFactory, actor, employeeId, ReadRoute) is { } self)
                return self;

            // "Today", read once (PAT-028): the authority date.
            var today = CopenhagenBusinessDate.Today(timeProvider);
            var admission = await AdmitAsync(scopeValidator, designatedAuthorizer, actor, employeeId, today, ct);
            if (admission.Refusal is not null)
                return admission.Refusal;

            if (ValidateMonth(year, month, required: year is not null || month is not null) is { } invalid)
                return invalid;

            var rows = await exceptionRepo.GetForEmployeeAsync(employeeId, year, month, ct);
            return Results.Ok(rows.Select(ToResponse).ToList());
        }).RequireAuthorization("LeaderOrAbove")
        .Produces<IEnumerable<FlexCapExceptionResponse>>(StatusCodes.Status200OK); // a bare array

        // POST /api/flex-cap-exceptions/{employeeId} — grant an exception for one month. Body { year, month }. Any month,
        //   past, current or future; a month already sent to payroll, or a later one, goes on HR's worklist.
        //   201 the exception (ETag its version) · 403 no actor id, self or not admitted · 400 a month missing or out
        //   of range · 409 an ACTIVE exception exists for the month (named by exceptionId), or organisation drift
        //   (SEC-062).
        app.MapPost("/api/flex-cap-exceptions/{employeeId}", async (
            string employeeId,
            GrantFlexCapExceptionRequest request,
            FlexCapExceptionRepository exceptionRepo,
            ReportingLineRepository reportingLineRepo,
            DesignatedApproverAuthorizer designatedAuthorizer,
            OrgScopeValidator scopeValidator,
            HrBackdateWorklistRepository worklistRepo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<FlexCapExceptionChanged> auditMapper,
            AuditProjectionRepository auditRepo,
            TimeProvider timeProvider,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            if (string.IsNullOrEmpty(actor.ActorId))
                return Forbidden(NoIdentityReason);
            if (RefuseSelf(loggerFactory, actor, employeeId, GrantRoute) is { } self)
                return self;

            // "Today", read once (PAT-028): the authority date, before and under the locks, on every attempt.
            var today = CopenhagenBusinessDate.Today(timeProvider);

            // A drift of the person's tree root under its advisory rolls the attempt back and re-runs it whole.
            return await TreeRootDriftRetry.RunAsync(async () =>
            {
                var admission = await AdmitAsync(scopeValidator, designatedAuthorizer, actor, employeeId, today, ct);
                if (admission.Refusal is not null)
                    return admission.Refusal;

                if (ValidateMonth(request.Year, request.Month, required: true) is { } invalid)
                    return invalid;
                var year = request.Year!.Value;
                var month = request.Month!.Value;

                await using var conn = connectionFactory.Create();
                await conn.OpenAsync(ct);
                // READ COMMITTED, stated (PAT-015): the reads after the pay-inputs lock must see what the holder it
                // waited for committed, which a snapshot taken before the wait would hide.
                await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                try
                {
                    // (1) The pay-inputs lock exclusive, the first statement (Block C).
                    await PayInputsLock.AcquireExclusiveAsync(conn, tx, ct);

                    var held = await LockAndAuthoriseAsync(conn, tx, reportingLineRepo, designatedAuthorizer,
                        loggerFactory, actor, employeeId, admission, today, GrantRoute, ct);
                    if (held.Refusal is not null)
                        return held.Refusal;

                    // The month's ACTIVE exception, locked: at most one per person and month.
                    var existing = await exceptionRepo.LockActiveForMonthAsync(conn, tx, employeeId, year, month, ct);
                    if (existing is not null)
                    {
                        await tx.RollbackAsync(ct);
                        return Results.Json(new
                        {
                            error = "An active flex cap exception already exists for this month",
                            exceptionId = existing.ExceptionId,
                        }, statusCode: StatusCodes.Status409Conflict);
                    }

                    var written = await exceptionRepo.InsertAsync(
                        conn, tx, employeeId, year, month, actor.ActorId, held.Via, ct);
                    await RecordAsync(conn, tx, worklistRepo, outbox, auditMapper, auditRepo, actor, actor.ActorId,
                        held.EmployeeOrgId, "GRANTED", versionBefore: null, written, ct);
                    await tx.CommitAsync(ct);

                    context.Response.Headers.ETag = $"\"{written.Version}\"";
                    return Results.Json(ToResponse(written), statusCode: StatusCodes.Status201Created);
                }
                catch
                {
                    if (tx.Connection is not null)
                        await tx.RollbackAsync(ct);
                    throw;
                }
            });
        }).RequireAuthorization("LeaderOrAbove")
        .Produces<FlexCapExceptionResponse>(StatusCodes.Status201Created);

        // POST /api/flex-cap-exceptions/{employeeId}/{exceptionId}/revoke — revoke an ACTIVE exception. No body;
        //   If-Match: "<version>" (the grant's or the read's version). Whoever holds the authority today may revoke, not
        //   only the decider. The row stays, REVOKED.
        //   200 the exception (ETag its version) · 403 no actor id, self or not admitted · 428 precondition · 404 no
        //   exception of the person with this id · 409 already revoked, or organisation drift (SEC-062) · 412 stale
        //   If-Match.
        app.MapPost("/api/flex-cap-exceptions/{employeeId}/{exceptionId:guid}/revoke", async (
            string employeeId,
            Guid exceptionId,
            FlexCapExceptionRepository exceptionRepo,
            ReportingLineRepository reportingLineRepo,
            DesignatedApproverAuthorizer designatedAuthorizer,
            OrgScopeValidator scopeValidator,
            HrBackdateWorklistRepository worklistRepo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<FlexCapExceptionChanged> auditMapper,
            AuditProjectionRepository auditRepo,
            TimeProvider timeProvider,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            if (string.IsNullOrEmpty(actor.ActorId))
                return Forbidden(NoIdentityReason);
            if (RefuseSelf(loggerFactory, actor, employeeId, RevokeRoute) is { } self)
                return self;

            // "Today", read once (PAT-028): the authority date, before and under the locks, on every attempt.
            var today = CopenhagenBusinessDate.Today(timeProvider);

            return await TreeRootDriftRetry.RunAsync(async () =>
            {
                var admission = await AdmitAsync(scopeValidator, designatedAuthorizer, actor, employeeId, today, ct);
                if (admission.Refusal is not null)
                    return admission.Refusal;

                if (!EtagHeaderHelper.TryParseIfMatch(context.Request, out var expectedVersion, out var headerError))
                    return Results.Json(new { error = headerError }, statusCode: StatusCodes.Status428PreconditionRequired);

                await using var conn = connectionFactory.Create();
                await conn.OpenAsync(ct);
                // READ COMMITTED, stated (PAT-015), as the grant's.
                await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                try
                {
                    // (1) The pay-inputs lock exclusive, the first statement (Block C).
                    await PayInputsLock.AcquireExclusiveAsync(conn, tx, ct);

                    var held = await LockAndAuthoriseAsync(conn, tx, reportingLineRepo, designatedAuthorizer,
                        loggerFactory, actor, employeeId, admission, today, RevokeRoute, ct);
                    if (held.Refusal is not null)
                        return held.Refusal;

                    // The exception, locked; then, in this order: the person's (404), still ACTIVE (409), the token (412).
                    var row = await exceptionRepo.LockAsync(conn, tx, employeeId, exceptionId, ct);
                    IResult? refusal = null;
                    if (row is null)
                        refusal = Results.NotFound(new { error = "Flex cap exception not found" });
                    else if (row.Status != FlexCapExceptionRepository.Active)
                        refusal = Results.Conflict(new { error = "Flex cap exception is already revoked" });
                    else if (row.Version != expectedVersion)
                        refusal = Results.Json(new
                        {
                            error = "Concurrency precondition failed",
                            expectedVersion,
                            actualVersion = row.Version,
                        }, statusCode: StatusCodes.Status412PreconditionFailed);
                    if (refusal is not null)
                    {
                        await tx.RollbackAsync(ct);
                        return refusal;
                    }

                    var written = await exceptionRepo.RevokeAsync(
                        conn, tx, exceptionId, actor.ActorId, held.Via, ct);
                    await RecordAsync(conn, tx, worklistRepo, outbox, auditMapper, auditRepo, actor, actor.ActorId,
                        held.EmployeeOrgId, "REVOKED", versionBefore: row!.Version, written, ct);
                    await tx.CommitAsync(ct);

                    context.Response.Headers.ETag = $"\"{written.Version}\"";
                    return Results.Ok(ToResponse(written));
                }
                catch
                {
                    if (tx.Connection is not null)
                        await tx.RollbackAsync(ct);
                    throw;
                }
            });
        }).RequireAuthorization("LeaderOrAbove")
        .Produces<FlexCapExceptionResponse>(StatusCodes.Status200OK);

        return app;
    }

    /// <summary>
    /// Four-eyes, on every route right after the missing-id refusal (RES-003; ADR-043 D3 (b); S150 W2e-11): a request
    /// on the actor's own id is refused with 403 and <see cref="SelfReason"/>, for every role, GlobalAdmin included,
    /// before the scope check and before anything is read, with one WARNING log line naming the clause. It compares the
    /// caller's own id with the route's, so it reveals nothing. Null when the actor is someone else.
    /// </summary>
    private static IResult? RefuseSelf(ILoggerFactory loggerFactory, ActorContext actor, string employeeId, string route)
    {
        if (!ApprovalSelfGuard.IsSelf(actor, employeeId))
            return null;

        loggerFactory.CreateLogger("StatsTid.Backend.Api.Endpoints.FlexCapExceptionEndpoints.SelfChange").LogWarning(
            "Access denied ({Clause}): Actor={ActorId} Role={ActorRole} Route={Route} CorrelationId={CorrelationId}",
            AdminEndpoints.SelfChangeClauseName, actor.ActorId, actor.ActorRole, route, actor.CorrelationId);
        return Results.Json(new { error = "Access denied", reason = SelfReason }, statusCode: StatusCodes.Status403Forbidden);
    }

    /// <summary>The pre-transaction admission: <see cref="Refusal"/> set when the actor is not admitted;
    /// <see cref="OrgScopeAllowed"/> and <see cref="AuthorisedOrgId"/> are the org-scope arm's answer, which the locked
    /// steps reuse (the drift guard for that arm; the refusal of an actor it did not admit).</summary>
    private sealed record Admission(IResult? Refusal, bool OrgScopeAllowed, string? Reason, string? AuthorisedOrgId);

    /// <summary>
    /// The authority to approve the person's month, as the approve route decides it before its transaction
    /// (ADR-043 D3 (d)): the terminated-inclusive org-scope check at the LocalHR floor, which also returns the
    /// organisation it authorised (SEC-062), else the combined predicate (the designated approver, a stand-in or a unit
    /// leader, including the departed person's manager grace) at <paramref name="today"/>, on its own connection. A
    /// refusal answers 403 with the org-scope check's date-free reason. Nothing is held when it returns.
    /// </summary>
    private static async Task<Admission> AdmitAsync(
        OrgScopeValidator scopeValidator, DesignatedApproverAuthorizer designatedAuthorizer, ActorContext actor,
        string employeeId, DateOnly today, CancellationToken ct)
    {
        var (orgScopeAllowed, reason, authorisedOrgId) =
            await scopeValidator.ValidateEmployeeAccessIncludingTerminatedWithOrgAsync(actor, employeeId, StatsTidRoles.LocalHR, ct);
        if (!orgScopeAllowed)
        {
            var holdsManagerPath = !string.IsNullOrEmpty(actor.ActorId)
                && await designatedAuthorizer.IsEffectiveApproverOrUnitLeaderAsync(actor.ActorId, employeeId, asOf: today, ct: ct);
            if (!holdsManagerPath)
                return new Admission(Forbidden(reason), false, reason, null);
        }
        return new Admission(null, orgScopeAllowed, reason, authorisedOrgId);
    }

    /// <summary>
    /// Steps (2) to (5) of a write's transaction (S150 W2e-6), on <paramref name="conn"/>/<paramref name="tx"/>, after
    /// the route has taken step (1), the pay-inputs lock exclusive, as the transaction's first statement (each route
    /// takes it itself, at its own transaction head, so the lock census sees one call site per route): the person's
    /// reporting-tree advisory, terminated-inclusive (a drift throws <see cref="TreeRootDriftException"/>, which the
    /// caller's retry re-runs); for an actor the org-scope
    /// arm admitted, the organisation-drift guard (SEC-062; 409); the person's <c>unit-org-</c> advisory; the combined
    /// predicate evaluated once under those locks, on the transaction, refusing an actor the org-scope arm did not admit
    /// (403). Returns the person's organisation as the tree lock found it (the audit row's target) and the authority arm
    /// to record (W2e-12): <c>MANAGER_PATH</c> when the predicate holds, else <c>HR_SCOPE</c>, the approve route's
    /// precedence for its recorded method. On a refusal the transaction is rolled back.
    /// </summary>
    private static async Task<(IResult? Refusal, string EmployeeOrgId, string Via)> LockAndAuthoriseAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, ReportingLineRepository reportingLineRepo,
        DesignatedApproverAuthorizer designatedAuthorizer, ILoggerFactory loggerFactory, ActorContext actor,
        string employeeId, Admission admission, DateOnly today, string route, CancellationToken ct)
    {
        // (2) The person's reporting-tree advisory: a transfer or a reporting-line change of the person waits for us.
        var employeeOrgId = await reportingLineRepo.AcquireTreeLockForEmployeeIncludingTerminatedAsync(conn, tx, employeeId, ct);

        // (3) SEC-062, for an actor the org-scope arm admitted: the organisation under the tree lock must be the one the
        // check authorised (null fails closed). Before the unit-org- lock, so a refused request takes no unit lock.
        if (admission.OrgScopeAllowed
            && (admission.AuthorisedOrgId is null
                || !string.Equals(employeeOrgId, admission.AuthorisedOrgId, StringComparison.Ordinal)))
            return (await OrganisationDriftGuard.RefuseAsync(tx, loggerFactory, actor, route, ct), "", "");

        // (4) The unit-org- advisory: a unit-leader removal or member move in the person's organisation waits for us.
        await UnitRepository.AcquireUnitOrgLockAsync(conn, tx, employeeOrgId, ct);

        // (5) The combined predicate, once, under the held locks and on this transaction.
        var holdsManagerPath = !string.IsNullOrEmpty(actor.ActorId)
            && await designatedAuthorizer.IsEffectiveApproverOrUnitLeaderAsync(conn, tx, actor.ActorId, employeeId, today, ct);
        if (!admission.OrgScopeAllowed && !holdsManagerPath)
        {
            await tx.RollbackAsync(ct);
            return (Forbidden(admission.Reason), "", "");
        }

        return (null, employeeOrgId,
            holdsManagerPath ? FlexCapExceptionRepository.ViaManagerPath : FlexCapExceptionRepository.ViaHrScope);
    }

    /// <summary>
    /// The tail of every write, on its transaction after the row change: the <c>FlexCapExceptionChanged</c> outbox
    /// event on <c>flex-cap-exception-{employeeId}</c> with the row after the write, its audit-projection row targeting
    /// the person's organisation as the tree lock found it, and the worklist hand-off (every exported month from the
    /// exception's month on). <paramref name="actorId"/> is the actor's id, which the route has already refused to be
    /// missing, so the worklist names a person.
    /// </summary>
    private static async Task RecordAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, HrBackdateWorklistRepository worklistRepo, IOutboxEnqueue outbox,
        IAuditProjectionMapper<FlexCapExceptionChanged> auditMapper, AuditProjectionRepository auditRepo,
        ActorContext actor, string actorId, string employeeOrgId, string action, long? versionBefore,
        FlexCapExceptionRow written, CancellationToken ct)
    {
        var @event = new FlexCapExceptionChanged
        {
            EmployeeId = written.EmployeeId,
            ExceptionId = written.ExceptionId,
            Action = action,
            Year = written.Year,
            Month = written.Month,
            Status = written.Status,
            DecidedBy = written.DecidedBy,
            DecidedVia = written.DecidedVia,
            DecidedAt = written.DecidedAt,
            RevokedBy = written.RevokedBy,
            RevokedVia = written.RevokedVia,
            RevokedAt = written.RevokedAt,
            VersionBefore = versionBefore,
            VersionAfter = written.Version,
            ActorId = actor.ActorId,
            ActorRole = actor.ActorRole,
            CorrelationId = actor.CorrelationId,
        };
        var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"flex-cap-exception-{written.EmployeeId}", @event, ct);

        var auditCtx = new AuditProjectionContext(
            ActorId: actor.ActorId,
            ActorPrimaryOrgId: actor.OrgId,
            CorrelationId: actor.CorrelationId,
            OccurredAt: new DateTimeOffset(@event.OccurredAt),
            ResolvedTargetOrgId: employeeOrgId);
        var auditRow = auditMapper.Map(@event, auditCtx);
        await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);

        await worklistRepo.WriteForFlexCapExceptionChangeAsync(conn, tx, written.EmployeeId, written.Year, written.Month,
            @event.EventId, actorId, ct);
    }

    /// <summary>
    /// The month a request names, the house 400 with one error per field, or null when it stands: when
    /// <paramref name="required"/>, both halves are needed (<c>REQUIRED</c>); a month is 1 to 12 and a year 1 to 9999,
    /// the months the date type can name (<c>OUT_OF_RANGE</c>). No other limit: a past, current or future month may be
    /// named.
    /// </summary>
    private static IResult? ValidateMonth(int? year, int? month, bool required)
    {
        var errors = new List<FieldValidationError>();
        if (year is null)
        {
            if (required)
                errors.Add(new FieldValidationError(nameof(GrantFlexCapExceptionRequest.Year), "REQUIRED", null));
        }
        else if (year is < 1 or > 9999)
            errors.Add(new FieldValidationError(nameof(GrantFlexCapExceptionRequest.Year), "OUT_OF_RANGE", null));

        if (month is null)
        {
            if (required)
                errors.Add(new FieldValidationError(nameof(GrantFlexCapExceptionRequest.Month), "REQUIRED", null));
        }
        else if (month is < 1 or > 12)
            errors.Add(new FieldValidationError(nameof(GrantFlexCapExceptionRequest.Month), "OUT_OF_RANGE", null));

        return errors.Count == 0 ? null : Results.BadRequest(new
        {
            error = "Flex cap exception validation failed",
            fields = errors.Select(e => new { field = e.Field, code = e.Code, nearestValid = (string[]?)null }).ToArray(),
        });
    }

    private static IResult Forbidden(string? reason) =>
        Results.Json(new { error = "Access denied", reason }, statusCode: StatusCodes.Status403Forbidden);

    private static FlexCapExceptionResponse ToResponse(FlexCapExceptionRow row) => new(
        ExceptionId: row.ExceptionId,
        EmployeeId: row.EmployeeId,
        Year: row.Year,
        Month: row.Month,
        Status: row.Status,
        DecidedBy: row.DecidedBy,
        DecidedVia: row.DecidedVia,
        DecidedAt: row.DecidedAt,
        RevokedBy: row.RevokedBy,
        RevokedVia: row.RevokedVia,
        RevokedAt: row.RevokedAt,
        Version: row.Version);

    /// <summary>
    /// POST /api/flex-cap-exceptions/{employeeId} request body: the month the exception covers, <c>Year</c> (1 to 9999)
    /// and <c>Month</c> (1 to 12), both required.
    /// </summary>
    private sealed class GrantFlexCapExceptionRequest
    {
        public int? Year { get; init; }
        public int? Month { get; init; }
    }
}
