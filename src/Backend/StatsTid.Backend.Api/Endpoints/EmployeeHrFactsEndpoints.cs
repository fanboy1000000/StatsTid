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
/// The two facts HR records about a person (ADR-043 D4; HRP-025, HRP-026): the overtime regime (who
/// earns overtime, a merarbejde claim or nothing) and whether the person is on the flex scheme. Read
/// as of a day, and written as a dated row from any day, past or future, but the date type's last
/// (P-10; R-5a-96): a known future change is recorded ahead as a scheduled row, which HR can void or
/// replace until it starts (P-14).
///
/// <para><b>Access.</b> Every route is <c>HROrAbove</c> and checks the person through the org-scope
/// validator's employee check at the LocalHR floor (FAIL-001: a scope below HR covering the person's
/// organisation never admits; docs/SECURITY.md). That check also refuses a departed person acting on
/// their own record and treats a person past the leaver grace as gone. A person may read their own
/// facts; nobody writes them: the regime decides the person's own pay, so every write refuses a self
/// actor with 403, every role, GlobalAdmin included, and a second administrator makes the change
/// (RES-003, through the shared predicate of <see cref="ApprovalSelfGuard"/>).</para>
///
/// <para><b>The writes.</b> The PUT records the facts from a date: on the open row's start it updates
/// that row, after it it ends that row and opens a new one, before it it is refused, because history
/// before the open row is not rewritten (BEFORE_CURRENT_ROW; when the open row is a scheduled one, the
/// refusal names it, BEFORE_SCHEDULED_ROW, and HR voids or replaces it first). The void cancels the open
/// row while it has not started: the row stays, VOIDED, with its dates and values, and the row before it
/// is open again. The replace cancels it and records a substitute in one write, dated after the start
/// of the row before it. Every write moves the person's version, the one concurrency token (ADR-019):
/// it is the open row's, and a create after every row was voided continues from the highest version
/// any row carried.</para>
///
/// <para><b>Each write is one transaction</b> at READ COMMITTED (PAT-015; ADR-018 D3, ADR-026 D2): the
/// pay-inputs lock exclusive as its first statement (<see cref="PayInputsLock"/>), the person's
/// <c>users</c> row locked, its organisation compared with the one the scope check authorised (SEC-062;
/// 409 when a transfer committed in between), the person's ACTIVE facts rows locked, then the write, its
/// <c>employee_hr_facts_audit</c> row, the <c>EmployeeHrFactsChanged</c> outbox event on the stream
/// <c>employee-hr-facts-{employeeId}</c>, the audit-projection row and the person's worklist rows;
/// commit. Any failure keeps none of them. Lock order: pay inputs, the users row, the facts rows. No
/// <c>employee-</c> lock: membership is not quota allocation, so nothing is re-derived.</para>
///
/// <para><b>What pay reads.</b> Payroll reads each person's flex-scheme membership, read-only: a change
/// of the resolved membership cuts the payroll month, is frozen into the month's proof and is compared
/// by the pay-inputs recheck. The overtime regime is not read by pay yet. The facts live in their own
/// table so that a regime edit is not a month boundary; only a change of the resolved membership is.
/// Because every write takes the pay-inputs lock, a write and payroll's recording of a month take
/// turns. A recording that committed first is listed on HR's worklist by the write: every month already
/// sent to payroll from one day before the earliest day whose resolved membership the write changed,
/// open-ended (<see cref="HrBackdateWorklistRepository.WriteForHrFactsChangeAsync"/>, R2). So a
/// membership change dated into a month already exported is flagged to HR, never silent. A write that
/// committed first is found by the recording's recheck.</para>
/// </summary>
public static class EmployeeHrFactsEndpoints
{
    private const string PutRoute = "PUT /api/admin/employees/{employeeId}/hr-facts";
    private const string VoidRoute = "POST /api/admin/employees/{employeeId}/hr-facts/{factsId}/void";
    private const string ReplaceRoute = "POST /api/admin/employees/{employeeId}/hr-facts/{factsId}/replace";

    /// <summary>The one date-free reason the writes answer a self request with (ADR-040 D7).</summary>
    private const string SelfHrFactsReason =
        "Own HR facts cannot be modified; a second administrator must perform this change";

    public static WebApplication MapEmployeeHrFactsEndpoints(this WebApplication app)
    {
        // GET /api/admin/employees/{employeeId}/hr-facts?asOf=YYYY-MM-DD — the facts as of a day
        // (default the Copenhagen today) and the open row's id, start and version (the ETag) when one is
        // open. The open row may be scheduled (starting after today): its version is still the token, its
        // start the earliest date a save may take, and its id the one void and replace name.
        app.MapGet("/api/admin/employees/{employeeId}/hr-facts", async (
            string employeeId,
            DateOnly? asOf,
            EmployeeHrFactsRepository factsRepo,
            EmployeeHrFactsResolver resolver,
            OrgScopeValidator scopeValidator,
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            var (allowed, reason) = await scopeValidator.ValidateEmployeeAccessAsync(actor, employeeId, StatsTidRoles.LocalHR, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            var day = asOf ?? CopenhagenBusinessDate.Today(timeProvider);

            // The open row first, then the day's facts: a write landing between the two reads leaves the
            // ETag stale, which the next write answers with 412, never a fresh ETag over stale values.
            var live = await factsRepo.GetLiveAsync(employeeId, ct);
            var facts = await resolver.ResolveAsync(employeeId, day, ct);

            if (live is not null)
                context.Response.Headers.ETag = $"\"{live.Version}\"";
            return Results.Ok(new EmployeeHrFactsResponse(
                EmployeeId: employeeId,
                AsOf: day,
                AgreementCode: facts.AgreementCode,
                AllowedOvertimeRegimes: facts.AllowedOvertimeRegimes,
                OvertimeRegime: facts.OvertimeRegime,
                OnFlexScheme: facts.OnFlexScheme,
                EffectiveFrom: facts.EffectiveFrom,
                LiveVersion: live?.Version,
                LiveEffectiveFrom: live?.EffectiveFrom,
                LiveFactsId: live?.FactsId));
        }).RequireAuthorization("HROrAbove")
        .Produces<EmployeeHrFactsResponse>(StatusCodes.Status200OK);

        // PUT /api/admin/employees/{employeeId}/hr-facts — record the two facts from a date, past or future.
        //   If-None-Match: * creates the first row; If-Match: "<version>" changes the open row.
        //   A date equal to the open row's start updates it in place (UPDATED); a later date ends it and
        //   opens a new row (SUPERSEDED); values equal to the open row's write nothing.
        //   403 scope or self · 428 precondition · 400 value, the date type's last day (DATE_OUT_OF_RANGE), or a
        //   date before the open row's start (BEFORE_CURRENT_ROW; BEFORE_SCHEDULED_ROW, naming the scheduled row) ·
        //   404 person gone under the lock · 409 organisation drift (SEC-062) or If-None-Match: * on an existing
        //   row · 412 stale If-Match.
        app.MapPut("/api/admin/employees/{employeeId}/hr-facts", async (
            string employeeId,
            SaveHrFactsRequest request,
            EmployeeHrFactsRepository factsRepo,
            UserAgreementCodeRepository agreementCodeRepo,
            UserRepository userRepo,
            HrBackdateWorklistRepository worklistRepo,
            DbConnectionFactory connectionFactory,
            OrgScopeValidator scopeValidator,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<EmployeeHrFactsChanged> auditMapper,
            AuditProjectionRepository auditRepo,
            TimeProvider timeProvider,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // (1) Scope and (2) self, first.
            var (refusal, authorisedOrgId) = await AdmitAsync(scopeValidator, loggerFactory, actor, employeeId, PutRoute, ct);
            if (refusal is not null)
                return refusal;

            // (3) The precondition: If-None-Match: * (no open row) or If-Match: "<version>"; 428 otherwise.
            if (!EtagHeaderHelper.TryParseIfMatchOrIfNoneMatchStar(context.Request, out var expectedVersion, out var headerError))
                return Results.Json(new { error = headerError }, statusCode: 428);

            // (4) The date: omitted means today, read once (PAT-028); any day, past or future (P-10), but the date
            // type's last. Where it may fall against the open row is decided under the lock. (5) The values.
            var today = CopenhagenBusinessDate.Today(timeProvider);
            var effectiveFrom = request.EffectiveFrom ?? today;
            if (await ValidateDateAndValuesAsync(request, employeeId, effectiveFrom, agreementCodeRepo, ct) is { } invalid)
                return invalid;

            var regimeToSave = request.OvertimeRegime;
            var flexToSave = request.OnFlexScheme;

            await using var conn = connectionFactory.Create();
            await conn.OpenAsync(ct);
            // READ COMMITTED, stated (PAT-015): the reads after the pay-inputs lock must see what the holder it
            // waited for committed, which a snapshot taken before the wait would hide.
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            try
            {
                // The pay-inputs lock exclusive, the first statement (Block C).
                await PayInputsLock.AcquireExclusiveAsync(conn, tx, ct);

                var (lockRefusal, employeeOrgId, timeline) = await LockPersonAsync(
                    conn, tx, userRepo, factsRepo, loggerFactory, actor, employeeId, authorisedOrgId, PutRoute, ct);
                if (lockRefusal is not null)
                    return lockRefusal;
                var live = OpenRow(timeline);

                string action;
                EmployeeHrFactsRow written;
                Guid? precedingFactsId = null;
                if (live is null)
                {
                    if (expectedVersion is not null)
                    {
                        await tx.RollbackAsync(ct);
                        return ConcurrencyFailed(expectedVersion, actualVersion: null);
                    }
                    // The aggregate's next version, so a token issued for a voided row never matches this row.
                    var version = await factsRepo.ReadHighestVersionAsync(conn, tx, employeeId, ct) + 1;
                    written = await factsRepo.InsertAsync(conn, tx, employeeId, regimeToSave, flexToSave, effectiveFrom, version, ct);
                    action = "CREATED";
                }
                else
                {
                    if (expectedVersion is null)
                    {
                        // If-None-Match: * is create-only: never a blind overwrite of a recorded value.
                        await tx.RollbackAsync(ct);
                        return Results.Json(new { error = "HR facts already exist", currentVersion = live.Version }, statusCode: 409);
                    }
                    if (expectedVersion.Value != live.Version)
                    {
                        await tx.RollbackAsync(ct);
                        return ConcurrencyFailed(expectedVersion, live.Version);
                    }
                    // Never before the open row. A scheduled open row is named, so HR can void or replace it
                    // first (P-14); a started one keeps its start as the nearest valid date.
                    // shortcut(QUAL-BF-009): an HR-facts write is never dated before the open row's start, so history before the open row cannot be corrected (a save before a scheduled row waits until that row is voided or replaced); upgrade with stage 2's per-period regime history
                    if (effectiveFrom < live.EffectiveFrom)
                    {
                        await tx.RollbackAsync(ct);
                        return live.EffectiveFrom > today
                            ? BeforeScheduledRow(live)
                            : ValidationFailed([new FieldValidationError(
                                nameof(request.EffectiveFrom), "BEFORE_CURRENT_ROW", [live.EffectiveFrom])]);
                    }
                    // Values equal to the open row's write nothing, whatever the date: the date defaults
                    // to today, so an idle save would otherwise add a row.
                    if (string.Equals(regimeToSave, live.OvertimeRegime, StringComparison.Ordinal)
                        && flexToSave == live.OnFlexScheme)
                    {
                        await tx.RollbackAsync(ct);
                        context.Response.Headers.ETag = $"\"{live.Version}\"";
                        return Results.Ok(ToResponse(live));
                    }

                    if (effectiveFrom == live.EffectiveFrom)
                    {
                        written = await factsRepo.UpdateInPlaceAsync(conn, tx, live.FactsId, regimeToSave, flexToSave, ct);
                        action = "UPDATED";
                    }
                    else
                    {
                        await factsRepo.CloseAsync(conn, tx, live.FactsId, effectiveFrom, ct);
                        written = await factsRepo.InsertAsync(
                            conn, tx, employeeId, regimeToSave, flexToSave, effectiveFrom, version: live.Version + 1, ct);
                        action = "SUPERSEDED";
                        precedingFactsId = live.FactsId;
                    }
                }

                await RecordAsync(conn, tx, factsRepo, worklistRepo, outbox, auditMapper, auditRepo, actor,
                    employeeId, employeeOrgId, action, before: live, written, precedingFactsId, timeline, ct);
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
        }).RequireAuthorization("HROrAbove")
        .Produces<EmployeeHrFactsUpdatedResponse>(StatusCodes.Status200OK);

        // POST /api/admin/employees/{employeeId}/hr-facts/{factsId}/void — cancel the open row before it starts.
        //   No body; If-Match: "<version>" (the GET's ETag). The row stays, VOIDED, with its dates and values; the
        //   row before it, if any, is open again and carries the next version (the ETag), and the VOIDED event and
        //   audit row name it (R-5a-95); with none, the person has no open row and the next save is a create
        //   (If-None-Match: *).
        //   204 · 403 scope or self · 428 precondition · 404 person gone under the lock, or no ACTIVE row of the
        //   person with this id · 409 organisation drift (SEC-062), not the open row, or already started ·
        //   412 stale If-Match.
        app.MapPost("/api/admin/employees/{employeeId}/hr-facts/{factsId:guid}/void", async (
            string employeeId,
            Guid factsId,
            EmployeeHrFactsRepository factsRepo,
            UserRepository userRepo,
            HrBackdateWorklistRepository worklistRepo,
            DbConnectionFactory connectionFactory,
            OrgScopeValidator scopeValidator,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<EmployeeHrFactsChanged> auditMapper,
            AuditProjectionRepository auditRepo,
            TimeProvider timeProvider,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            var (refusal, authorisedOrgId) = await AdmitAsync(scopeValidator, loggerFactory, actor, employeeId, VoidRoute, ct);
            if (refusal is not null)
                return refusal;

            if (!EtagHeaderHelper.TryParseIfMatch(context.Request, out var expectedVersion, out var headerError))
                return Results.Json(new { error = headerError }, statusCode: 428);

            // The business date, read once (PAT-028): "not yet started" compares against it.
            var today = CopenhagenBusinessDate.Today(timeProvider);

            await using var conn = connectionFactory.Create();
            await conn.OpenAsync(ct);
            // READ COMMITTED, stated (PAT-015), as the PUT's.
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            try
            {
                // The pay-inputs lock exclusive, the first statement (Block C).
                await PayInputsLock.AcquireExclusiveAsync(conn, tx, ct);

                var (lockRefusal, employeeOrgId, timeline) = await LockPersonAsync(
                    conn, tx, userRepo, factsRepo, loggerFactory, actor, employeeId, authorisedOrgId, VoidRoute, ct);
                if (lockRefusal is not null)
                    return lockRefusal;
                if (await RefuseTargetAsync(tx, timeline, factsId, expectedVersion, today, ct) is { } targetRefusal)
                    return targetRefusal;
                var live = OpenRow(timeline)!;
                var predecessor = PredecessorOf(timeline, live);

                // The voided row leaves the open-row index first, so the row before it can be open again.
                var voided = await factsRepo.VoidAsync(conn, tx, live.FactsId, ct);
                if (predecessor is not null)
                    await factsRepo.ReopenAsync(conn, tx, predecessor.FactsId, voided.Version, ct);

                // The event and the audit row name the reopened predecessor, null when none was (R-5a-95).
                await RecordAsync(conn, tx, factsRepo, worklistRepo, outbox, auditMapper, auditRepo, actor,
                    employeeId, employeeOrgId, "VOIDED", before: live, written: voided, precedingFactsId: predecessor?.FactsId,
                    timeline, ct, reopenedFactsId: predecessor?.FactsId);
                await tx.CommitAsync(ct);

                if (predecessor is not null)
                    context.Response.Headers.ETag = $"\"{voided.Version}\"";
                return Results.NoContent();
            }
            catch
            {
                if (tx.Connection is not null)
                    await tx.RollbackAsync(ct);
                throw;
            }
        }).RequireAuthorization("HROrAbove")
        .Produces(StatusCodes.Status204NoContent);

        // POST /api/admin/employees/{employeeId}/hr-facts/{factsId}/replace — cancel the open row before it
        //   starts and record its substitute, in one write (REPLACED). Body as the PUT's: the date, past or future,
        //   must be after the start of the row before (which then ends on it). Omitted, it means today, as on the
        //   PUT, so the substitute has started at once and cannot itself be voided; the editor sends the date.
        //   If-Match: "<version>". Same date and same values write nothing.
        //   200 the substitute (ETag its version) · 403 scope or self · 428 precondition · 400 value, the date
        //   type's last day (DATE_OUT_OF_RANGE), or a date not after the row before's start (NOT_AFTER_PREVIOUS_ROW)
        //   · 404 person gone under the lock, or no ACTIVE row of the person with this id · 409 organisation drift
        //   (SEC-062), not the open row, or already started · 412 stale If-Match.
        app.MapPost("/api/admin/employees/{employeeId}/hr-facts/{factsId:guid}/replace", async (
            string employeeId,
            Guid factsId,
            SaveHrFactsRequest request,
            EmployeeHrFactsRepository factsRepo,
            UserAgreementCodeRepository agreementCodeRepo,
            UserRepository userRepo,
            HrBackdateWorklistRepository worklistRepo,
            DbConnectionFactory connectionFactory,
            OrgScopeValidator scopeValidator,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<EmployeeHrFactsChanged> auditMapper,
            AuditProjectionRepository auditRepo,
            TimeProvider timeProvider,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            var (refusal, authorisedOrgId) = await AdmitAsync(scopeValidator, loggerFactory, actor, employeeId, ReplaceRoute, ct);
            if (refusal is not null)
                return refusal;

            if (!EtagHeaderHelper.TryParseIfMatch(context.Request, out var expectedVersion, out var headerError))
                return Results.Json(new { error = headerError }, statusCode: 428);

            // The business date, read once (PAT-028): the default date and "not yet started" both use it.
            var today = CopenhagenBusinessDate.Today(timeProvider);
            var effectiveFrom = request.EffectiveFrom ?? today;

            if (await ValidateDateAndValuesAsync(request, employeeId, effectiveFrom, agreementCodeRepo, ct) is { } invalid)
                return invalid;

            await using var conn = connectionFactory.Create();
            await conn.OpenAsync(ct);
            // READ COMMITTED, stated (PAT-015), as the PUT's.
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            try
            {
                // The pay-inputs lock exclusive, the first statement (Block C).
                await PayInputsLock.AcquireExclusiveAsync(conn, tx, ct);

                var (lockRefusal, employeeOrgId, timeline) = await LockPersonAsync(
                    conn, tx, userRepo, factsRepo, loggerFactory, actor, employeeId, authorisedOrgId, ReplaceRoute, ct);
                if (lockRefusal is not null)
                    return lockRefusal;
                if (await RefuseTargetAsync(tx, timeline, factsId, expectedVersion, today, ct) is { } targetRefusal)
                    return targetRefusal;
                var live = OpenRow(timeline)!;
                var predecessor = PredecessorOf(timeline, live);

                // The substitute is a new row after the row before, which ends on its date.
                if (predecessor is not null && effectiveFrom <= predecessor.EffectiveFrom)
                {
                    await tx.RollbackAsync(ct);
                    return ValidationFailed([new FieldValidationError(
                        nameof(request.EffectiveFrom), "NOT_AFTER_PREVIOUS_ROW", [predecessor.EffectiveFrom.AddDays(1)])]);
                }
                if (effectiveFrom == live.EffectiveFrom
                    && string.Equals(request.OvertimeRegime, live.OvertimeRegime, StringComparison.Ordinal)
                    && request.OnFlexScheme == live.OnFlexScheme)
                {
                    await tx.RollbackAsync(ct);
                    context.Response.Headers.ETag = $"\"{live.Version}\"";
                    return Results.Ok(ToResponse(live));
                }

                // The voided row leaves both unique indexes first, so the substitute can take its date.
                await factsRepo.VoidAsync(conn, tx, live.FactsId, ct);
                if (predecessor is not null)
                    await factsRepo.CloseAsync(conn, tx, predecessor.FactsId, effectiveFrom, ct);
                var written = await factsRepo.InsertAsync(conn, tx, employeeId, request.OvertimeRegime, request.OnFlexScheme,
                    effectiveFrom, version: live.Version + 1, ct);

                await RecordAsync(conn, tx, factsRepo, worklistRepo, outbox, auditMapper, auditRepo, actor,
                    employeeId, employeeOrgId, "REPLACED", before: live, written, precedingFactsId: live.FactsId, timeline, ct);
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
        }).RequireAuthorization("HROrAbove")
        .Produces<EmployeeHrFactsUpdatedResponse>(StatusCodes.Status200OK);

        return app;
    }

    /// <summary>
    /// The two checks every write makes first, before its precondition, its validation and its transaction. (1) The
    /// scope, at the LocalHR floor; the sibling also returns the organisation it authorised, which the drift guard
    /// compares with the locked users row (SEC-062), and refuses a departed self with the validator's own reason. (2)
    /// Nobody records their own HR facts (RES-003): the regime decides the person's own pay. Unconditional, every role,
    /// GlobalAdmin included, so nothing further is read, locked or written. Both answers are date-free (ADR-040 D7).
    /// </summary>
    private static async Task<(IResult? Refusal, string? AuthorisedOrgId)> AdmitAsync(
        OrgScopeValidator scopeValidator, ILoggerFactory loggerFactory, ActorContext actor, string employeeId, string route,
        CancellationToken ct)
    {
        var (allowed, reason, authorisedOrgId) = await scopeValidator.ValidateEmployeeAccessWithOrgAsync(
            actor, employeeId, StatsTidRoles.LocalHR, ct);
        if (!allowed)
            return (Results.Json(new { error = "Access denied", reason }, statusCode: 403), null);

        if (ApprovalSelfGuard.IsSelf(actor, employeeId))
        {
            loggerFactory.CreateLogger("StatsTid.Backend.Api.Endpoints.EmployeeHrFactsEndpoints.SelfChange").LogWarning(
                "Access denied ({Clause}): Actor={ActorId} Role={ActorRole} Route={Route} CorrelationId={CorrelationId}",
                AdminEndpoints.SelfChangeClauseName, actor.ActorId, actor.ActorRole, route, actor.CorrelationId);
            return (Results.Json(new { error = "Access denied", reason = SelfHrFactsReason }, statusCode: 403), null);
        }

        return (null, authorisedOrgId);
    }

    /// <summary>
    /// The date and values of a PUT or a replace, the house 400 with one error per field, or null when they stand.
    /// <para>The date may be any day but the date type's last, <c>DATE_OUT_OF_RANGE</c> as the customs routes refuse it
    /// (R-5a-96): Npgsql stores 9999-12-31 as <c>'infinity'</c> while the event and the audit row carry the date, the
    /// divergence <c>EmployeeProfileRepository</c>'s binding note calls an auditability defect, and no later day could
    /// supersede it.</para>
    /// <para>The regime is null, or one of the five values the agreement in force on <paramref name="effectiveFrom"/>
    /// allows; the agreement is read only when the date stands, and a refused date leaves only the vocabulary check. The
    /// flex answer has no rule. The read runs before the transaction on the repository's own connection, closed again
    /// before the pay-inputs lock is requested, so a request waiting for that lock holds nothing (Block C).</para>
    /// </summary>
    private static async Task<IResult?> ValidateDateAndValuesAsync(
        SaveHrFactsRequest request, string employeeId, DateOnly effectiveFrom,
        UserAgreementCodeRepository agreementCodeRepo, CancellationToken ct)
    {
        var errors = new List<FieldValidationError>();
        var dateStands = effectiveFrom != DateOnly.MaxValue;
        if (!dateStands)
            errors.Add(new FieldValidationError(nameof(request.EffectiveFrom), "DATE_OUT_OF_RANGE", null));

        if (request.OvertimeRegime is { } regime)
        {
            var code = dateStands
                ? EmployeeHrFactsRules.OvertimeRegimeRefusal(
                    regime, await agreementCodeRepo.GetByUserIdAtAsync(employeeId, effectiveFrom, ct))
                : EmployeeHrFactsRules.IsOvertimeRegime(regime) ? null : "UNKNOWN_VALUE";
            if (code is not null)
                errors.Add(new FieldValidationError(nameof(request.OvertimeRegime), code, null));
        }

        return errors.Count > 0 ? ValidationFailed(errors) : null;
    }

    /// <summary>
    /// The locks after the pay-inputs lock, in Block C's order: the person's <c>users</c> row <c>FOR UPDATE</c> (404
    /// when the person is gone or inactive), its organisation compared, ordinal, with the one the scope check
    /// authorised (SEC-062; a null authorisation fails closed with the drift 409), then the person's ACTIVE facts
    /// rows, the timeline before the write. On a refusal the transaction is rolled back.
    /// </summary>
    private static async Task<(IResult? Refusal, string EmployeeOrgId, IReadOnlyList<EmployeeHrFactsRow> Timeline)> LockPersonAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, UserRepository userRepo, EmployeeHrFactsRepository factsRepo,
        ILoggerFactory loggerFactory, ActorContext actor, string employeeId, string? authorisedOrgId, string route,
        CancellationToken ct)
    {
        var lockedEmployee = await userRepo.GetByIdWithVersionAsync(conn, tx, employeeId, ct);
        if (lockedEmployee is null)
        {
            await tx.RollbackAsync(ct);
            return (Results.NotFound(new { error = "Employee not found" }), "", []);
        }
        var employeeOrgId = lockedEmployee.Value.User.PrimaryOrgId;
        if (authorisedOrgId is null || !string.Equals(employeeOrgId, authorisedOrgId, StringComparison.Ordinal))
            return (await OrganisationDriftGuard.RefuseAsync(tx, loggerFactory, actor, route, ct), "", []);

        return (null, employeeOrgId, await factsRepo.LockTimelineAsync(conn, tx, employeeId, ct));
    }

    /// <summary>
    /// The checks void and replace make under the lock, in this order: the token (412 when no row is open or the open
    /// row's version is not <paramref name="expectedVersion"/>); the row (404 when no ACTIVE row of the person has
    /// <paramref name="factsId"/>); the open row only (409 otherwise: an earlier row is reached by voiding the later
    /// ones first); not yet started (409 when it starts today or earlier; the writer's check against today, R-D18).
    /// On a refusal the transaction is rolled back. Every answer is date-free.
    /// </summary>
    private static async Task<IResult?> RefuseTargetAsync(
        NpgsqlTransaction tx, IReadOnlyList<EmployeeHrFactsRow> timeline, Guid factsId, long expectedVersion,
        DateOnly today, CancellationToken ct)
    {
        var live = OpenRow(timeline);
        IResult? refusal = null;
        if (live is null || live.Version != expectedVersion)
            refusal = ConcurrencyFailed(expectedVersion, live?.Version);
        else if (!timeline.Any(r => r.FactsId == factsId))
            refusal = Results.NotFound(new { error = "HR facts row not found" });
        // shortcut(QUAL-BF-014): only the open row can be voided or replaced, so an earlier row in a chain of scheduled rows is reached by voiding the later ones first; upgrade when HR needs to change a scheduled row that is not the latest in one step
        else if (live.FactsId != factsId)
            refusal = Results.Conflict(new { error = "Only the open HR facts row can be voided or replaced" });
        else if (live.EffectiveFrom <= today)
            refusal = Results.Conflict(new { error = "HR facts row has already started" });

        if (refusal is not null)
            await tx.RollbackAsync(ct);
        return refusal;
    }

    /// <summary>
    /// The tail of every write, on its transaction after the row change: the <c>employee_hr_facts_audit</c> row, the
    /// <c>EmployeeHrFactsChanged</c> outbox event on <c>employee-hr-facts-{employeeId}</c>, its audit-projection row
    /// targeting the person's organisation as the users lock found it, and the worklist hand-off, which compares the
    /// timeline the write locked (<paramref name="timelineBefore"/>) with the ACTIVE rows read again now (R2).
    /// <paramref name="before"/> is the row the write changed, ended or cancelled (null on a create): the audit row's
    /// previous data and the version before. <paramref name="written"/> is the row the event names in <c>FactsId</c>
    /// with its state after the write (R-5a-65): the created, updated or new row, or for VOIDED the voided row; its
    /// version is the person's token after the write. <paramref name="precedingFactsId"/> is the event's other row
    /// (R-5a-65 as amended by R-5a-95): for SUPERSEDED the row it ended, for REPLACED the voided row, for VOIDED the
    /// predecessor it reopened (null when none was). <paramref name="reopenedFactsId"/>, set by the void only, names that
    /// reopened predecessor in the audit row's new data too, because the audit row is keyed to the voided row.
    /// </summary>
    private static async Task RecordAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        EmployeeHrFactsRepository factsRepo, HrBackdateWorklistRepository worklistRepo, IOutboxEnqueue outbox,
        IAuditProjectionMapper<EmployeeHrFactsChanged> auditMapper, AuditProjectionRepository auditRepo,
        ActorContext actor, string employeeId, string employeeOrgId, string action,
        EmployeeHrFactsRow? before, EmployeeHrFactsRow written, Guid? precedingFactsId,
        IReadOnlyList<EmployeeHrFactsRow> timelineBefore, CancellationToken ct, Guid? reopenedFactsId = null)
    {
        await factsRepo.InsertAuditAsync(conn, tx, action, before, written,
            actor.ActorId ?? "unknown", actor.ActorRole ?? "unknown", ct, reopenedFactsId);

        var @event = new EmployeeHrFactsChanged
        {
            EmployeeId = employeeId,
            FactsId = written.FactsId,
            Action = action,
            OvertimeRegime = written.OvertimeRegime,
            OnFlexScheme = written.OnFlexScheme,
            EffectiveFrom = written.EffectiveFrom,
            EffectiveTo = written.EffectiveTo,
            PrecedingFactsId = precedingFactsId,
            VersionBefore = before?.Version,
            VersionAfter = written.Version,
            ActorId = actor.ActorId,
            ActorRole = actor.ActorRole,
            CorrelationId = actor.CorrelationId,
        };
        var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"employee-hr-facts-{employeeId}", @event, ct);

        // The projection targets the person's organisation as the users lock found it.
        var auditCtx = new AuditProjectionContext(
            ActorId: actor.ActorId,
            ActorPrimaryOrgId: actor.OrgId,
            CorrelationId: actor.CorrelationId,
            OccurredAt: new DateTimeOffset(@event.OccurredAt),
            ResolvedTargetOrgId: employeeOrgId);
        var auditRow = auditMapper.Map(@event, auditCtx);
        await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);

        // The timeline after the write, read on the same transaction; the months it reaches go on HR's worklist.
        var timelineAfter = await factsRepo.LockTimelineAsync(conn, tx, employeeId, ct);
        await worklistRepo.WriteForHrFactsChangeAsync(conn, tx, employeeId, timelineBefore, timelineAfter,
            @event.EventId, actor.ActorId ?? "unknown", ct);
    }

    /// <summary>The person's open row (null when none is open). At most one ACTIVE row is open (the live index).</summary>
    private static EmployeeHrFactsRow? OpenRow(IReadOnlyList<EmployeeHrFactsRow> timeline) =>
        timeline.LastOrDefault(r => r.EffectiveTo is null);

    /// <summary>The ACTIVE row that ends where <paramref name="row"/> starts, the row a supersede ended at its date, or
    /// null when none does.</summary>
    private static EmployeeHrFactsRow? PredecessorOf(IReadOnlyList<EmployeeHrFactsRow> timeline, EmployeeHrFactsRow row) =>
        timeline.LastOrDefault(r => r.EffectiveTo == row.EffectiveFrom);

    /// <summary>The house 400: <c>{ error, fields: [ { field, code, nearestValid } ] }</c>, dates
    /// ISO-8601, at most one error per field.</summary>
    private static IResult ValidationFailed(IReadOnlyList<FieldValidationError> errors) => Results.BadRequest(new
    {
        error = "HR facts validation failed",
        fields = errors.Select(e => new
        {
            field = e.Field,
            code = e.Code,
            nearestValid = e.NearestValid?.Select(d => d.ToString("O")).ToArray(),
        }).ToArray(),
    });

    /// <summary>
    /// The house 400 for a save dated before a scheduled open row (P-14): the date field's code
    /// <c>BEFORE_SCHEDULED_ROW</c>, its nearest valid date the scheduled row's start (a save there updates it), and the
    /// scheduled row's id in <c>scheduledFactsId</c>, the row to void or replace first.
    /// </summary>
    private static IResult BeforeScheduledRow(EmployeeHrFactsRow scheduled) => Results.BadRequest(new
    {
        error = "HR facts validation failed",
        fields = new[]
        {
            new
            {
                field = nameof(SaveHrFactsRequest.EffectiveFrom),
                code = "BEFORE_SCHEDULED_ROW",
                nearestValid = new[] { scheduled.EffectiveFrom.ToString("O") },
            },
        },
        scheduledFactsId = scheduled.FactsId,
    });

    private static IResult ConcurrencyFailed(long? expectedVersion, long? actualVersion) => Results.Json(new
    {
        error = "Concurrency precondition failed",
        expectedVersion,
        actualVersion,
    }, statusCode: 412);

    private static EmployeeHrFactsUpdatedResponse ToResponse(EmployeeHrFactsRow row) => new(
        EmployeeId: row.EmployeeId,
        FactsId: row.FactsId,
        EffectiveFrom: row.EffectiveFrom,
        OvertimeRegime: row.OvertimeRegime,
        OnFlexScheme: row.OnFlexScheme,
        Version: row.Version);

    /// <summary>
    /// PUT /api/admin/employees/{employeeId}/hr-facts and POST …/hr-facts/{factsId}/replace request body.
    /// <c>EffectiveFrom</c>: the first day the values apply, past or future but not 9999-12-31, omitted meaning
    /// today; on the PUT not before the open row's start, on the replace after the start of the row before the
    /// replaced one.
    /// <c>OvertimeRegime</c>: null (not recorded) or one of OVERTIME, EXEMPT, CONTRACTUAL, DISCRETIONARY, NONE
    /// that the person's agreement allows on that date. <c>OnFlexScheme</c>: true, false or null (not
    /// recorded). Both values are saved as sent.
    /// </summary>
    private sealed class SaveHrFactsRequest
    {
        public DateOnly? EffectiveFrom { get; init; }
        public string? OvertimeRegime { get; init; }
        public bool? OnFlexScheme { get; init; }
    }
}
