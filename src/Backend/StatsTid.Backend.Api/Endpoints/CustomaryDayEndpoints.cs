using System.Data;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Backend.Api.Contracts;
using StatsTid.Backend.Api.Services;
using StatsTid.Backend.Api.Validators;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.Infrastructure.Security;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Backend.Api.Endpoints;

/// <summary>
/// An institution's customary days (ADR-043 D9): a paid day off no agreement requires (5 June from
/// noon, 24 December) or a closure day, recorded by the institution's own administrators. The
/// routes: list, create, withdraw (set the end), reinstate (a new row from a later date) and void
/// (cancel a custom that has not started; its row stays, <c>status</c> VOIDED).
///
/// <para><b>Access.</b> Every route is <c>LocalAdminOrAbove</c> and checks the organisation in the
/// address through the LocalAdmin floor first (FAIL-001: a non-admin scope covering the organisation
/// never admits; docs/SECURITY.md). A row is reachable only through its own organisation's address:
/// any other answers 404. A write whose organisation is soft-deleted after that check is refused at
/// its organisation lock with the check's own 403 "Organization not found".</para>
///
/// <para><b>Each write is one transaction</b> (ADR-018 D3, ADR-026 D2), READ COMMITTED (PAT-015), in
/// this lock order (the plan's Block C): the pay-inputs lock EXCLUSIVE as the first statement
/// (<see cref="PayInputsLock"/>); the organisation's customs read without a lock (for withdraw, reinstate
/// and void the custom's row among them), and from it the employees the write covers
/// (<see cref="HrBackdateWorklistRepository.GetCoveredEmployeesAsync(NpgsqlConnection, NpgsqlTransaction, CustomaryDayReach, CancellationToken)"/>);
/// the <c>employee-</c> lock of every one of them in one statement (<see cref="EmployeeConsumptionLock.AcquireManyAsync"/>);
/// the organisation's active row <c>FOR NO KEY UPDATE</c>; (withdraw, reinstate, void) the custom's row
/// <c>FOR UPDATE</c>, which must equal the row read before the locks; the checks decided under those locks;
/// the <c>customary_days</c> row, its <c>customary_days_audit</c> row, the <c>CustomaryDayChanged</c> outbox
/// event on the stream <c>customary-days-{orgId}</c> and the audit-projection row; the re-derived quota use;
/// HR's worklist rows; commit. Any failure keeps none of them. The pay-inputs lock serialises the customs
/// writers, so the overlap guard (one active row per day and agreement scope in force at a time) holds when
/// two administrators save at once, and the row read before the locks cannot change before its row lock.</para>
///
/// <para><b>Why the pay-inputs lock, the re-derivation and the worklist.</b> A custom changes what a day is
/// worth (ADR-043 D9), so a write is a change to a dated pay input: it takes the lock that makes it and
/// payroll's recording of a month take turns. A paid day off given to everyone is credited before any
/// absence (RQ-f), so a vacation booked on such a day costs no vacation day: the write re-derives the quota
/// use of every covered employee on the days whose custom it changes (S1-9; <see cref="QuotaUseDeriver.RederiveIntervalAsync"/>,
/// trigger kind <c>CUSTOMARY_DAY_CHANGE</c>), under their <c>employee-</c> locks, which also makes it and a
/// Skema save of the same person take turns (R-5a-85). It lists on HR's worklist every month already sent to
/// payroll and every settled holiday year holding such a day (<see cref="HrBackdateWorklistRepository.WriteForCustomaryDayChangeAsync"/>),
/// and every settled year whose counted use the re-derivation withheld (<see cref="HrBackdateWorklistRepository.WriteForSkippedSettledYearsAsync"/>).</para>
///
/// <para><b>A clock-time custom needs its office-hours windows</b> (RQ-g; S150 W2d-7). A <c>FROM_TIME</c> custom,
/// of either kind, is priced from the weekday's office-hours window, so create and reinstate refuse one unless
/// every local profile in its scope has the window on every weekday it can fall on
/// (<see cref="ClockTimeCustomWindows"/>); the profile PUT refuses removing such a window
/// (<see cref="ConfigEndpoints"/>). Both read under the pay-inputs lock, which both writers take first.</para>
///
/// <para><b>ON_REQUEST is refused</b> on create and on reinstate, the two routes that write a paid mode
/// (cut 3; S150 R7, DV-11): its crediting is not built, so no month may freeze one. The interim is to
/// book the day as leave with pay. The column's CHECK still allows the value.</para>
/// </summary>
public static class CustomaryDayEndpoints
{
    // The init.sql CHECK vocabularies of customary_days.kind, .part and .paid_mode, compared ordinally.
    private static readonly string[] Kinds = ["PAID_DAY_OFF", "CLOSURE_DAY"];
    private static readonly string[] Parts = ["WHOLE_DAY", "FROM_TIME", "HOURS"];
    private static readonly string[] PaidModes = ["GIVEN_TO_ALL", "ON_REQUEST"];

    // Cut 3 (S150 R7, DV-11): ON_REQUEST is in the vocabulary above (the column's CHECK) but its crediting is
    // not built, so the writer refuses it with its own code, distinct from UNKNOWN_VALUE, on every route that
    // writes a paid mode (create, reinstate). The one predicate and the one code serve both routes.
    private const string PaidModeNotSupported = "NOT_SUPPORTED";

    private static bool IsRefusedPaidMode(string? paidMode) =>
        string.Equals(paidMode, "ON_REQUEST", StringComparison.Ordinal);

    // RQ-g (S150 W2d-7): a FROM_TIME custom whose scope lacks an office-hours window it needs, on create and
    // reinstate, named on PartFromTime. The code names no date (the body is date-free).
    private const string OfficeHoursWindowMissing = "OFFICE_HOURS_WINDOW_MISSING";

    // part_hours is NUMERIC(4,2): the column's own limit, not a domain ceiling (SEC-033, owner
    // ruling OQ-2: no invented ceiling).
    private const decimal PartHoursColumnMax = 99.99m;

    public static WebApplication MapCustomaryDayEndpoints(this WebApplication app)
    {
        // GET /api/config/{orgId}/customary-days — every row of the organisation, withdrawn and voided
        // ones included, each with its status (the editor lists a stopped custom so it can be reinstated,
        // and shows a voided one as history).
        app.MapGet("/api/config/{orgId}/customary-days", async (
            string orgId,
            CustomaryDayRepository customsRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, orgId, StatsTidRoles.LocalAdmin, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            var rows = await customsRepo.GetByOrgAsync(orgId, ct);
            return Results.Ok(rows.Select(ToResponse).ToList());
        }).RequireAuthorization("LocalAdminOrAbove")
        .Produces<IEnumerable<CustomaryDayResponse>>(StatusCodes.Status200OK); // a bare array

        // POST /api/config/{orgId}/customary-days — create. 201 with the row.
        app.MapPost("/api/config/{orgId}/customary-days", async (
            string orgId,
            CreateCustomaryDayRequest request,
            CustomaryDayRepository customsRepo,
            HrBackdateWorklistRepository worklistRepo,
            LocalAgreementProfileRepository profileRepo,
            UserRepository userRepo,
            QuotaUseDeriver quotaUseDeriver,
            DbConnectionFactory connectionFactory,
            OrgScopeValidator scopeValidator,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<CustomaryDayChanged> auditMapper,
            AuditProjectionRepository auditRepo,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, orgId, StatsTidRoles.LocalAdmin, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            // The value check, before any transaction: a bad value is a 400, never a CHECK's 500.
            // The agreement scope is the one rule that needs a read; it is made here, on its own
            // connection, and handed to the pure check.
            var agreementCodeKnown = request.AgreementCode is null
                || await customsRepo.AgreementCodeExistsAsync(request.AgreementCode, ct);
            var errors = ValidateCreate(request, agreementCodeKnown);
            if (errors.Count > 0)
                return ValidationFailed(errors);

            var candidate = new NewCustomaryDay(
                OrgId: orgId,
                AgreementCode: request.AgreementCode,
                RecurringMonth: request.RecurringMonth,
                RecurringDay: request.RecurringDay,
                SingleDate: request.SingleDate,
                Kind: request.Kind!,
                Part: request.Part!,
                PartFromTime: request.PartFromTime,
                PartHours: request.PartHours,
                PaidMode: request.PaidMode,
                ValidFrom: request.ValidFrom!.Value,
                CreatedBy: actor.ActorId ?? "unknown");

            await using var conn = connectionFactory.Create();
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            try
            {
                // The pay-inputs lock exclusive, the first statement (Block C); nothing is held before it on
                // any connection (the scope check and the agreement-code read have finished on their own).
                await PayInputsLock.AcquireExclusiveAsync(conn, tx, ct);

                // The organisation's customs before the write, and the employees the new custom's days from its
                // start cover, locked before any row lock (Block C).
                var orgRows = await customsRepo.GetByOrgAsync(conn, tx, orgId, ct);
                var reach = Reach(candidate);
                var covered = await LockCoveredEmployeesAsync(conn, tx, worklistRepo, reach, ct);

                if (!await customsRepo.LockOrganisationAsync(conn, tx, orgId, ct))
                {
                    await tx.RollbackAsync(ct);
                    return OrganisationNotFound();
                }

                if (await LacksOfficeHoursWindowAsync(conn, tx, profileRepo, candidate, ct))
                {
                    await tx.RollbackAsync(ct);
                    return ValidationFailed([new FieldValidationError(
                        nameof(CreateCustomaryDayRequest.PartFromTime), OfficeHoursWindowMissing, null)]);
                }

                var conflictingCustomId = await customsRepo.FindOverlapAsync(conn, tx, candidate, ct);
                if (conflictingCustomId is not null)
                {
                    await tx.RollbackAsync(ct);
                    return Overlap(conflictingCustomId.Value);
                }

                var created = await customsRepo.InsertAsync(conn, tx, candidate, ct);
                var eventId = await RecordAsync(conn, tx, customsRepo, outbox, auditMapper, auditRepo, actor, orgId,
                    "CREATED", before: null, created, versionBefore: null, precedingCustomId: null, ct);
                // The new custom is in force after the write: the organisation's other customs and it.
                var written = ToPrecedenceInput(created);
                await RederiveAndListAsync(conn, tx, worklistRepo, userRepo, quotaUseDeriver, reach, covered,
                    [.. orgRows.Select(ToPrecedenceInput), written], written, eventId, actor, ct);
                await tx.CommitAsync(ct);
                return Results.Json(ToResponse(created), statusCode: StatusCodes.Status201Created);
            }
            catch
            {
                if (tx.Connection is not null)
                    await tx.RollbackAsync(ct);
                throw;
            }
        }).RequireAuthorization("LocalAdminOrAbove")
        .Produces<CustomaryDayResponse>(StatusCodes.Status201Created);

        // POST /api/config/{orgId}/customary-days/{customId}/withdraw — set the end. 200 with the row.
        app.MapPost("/api/config/{orgId}/customary-days/{customId:guid}/withdraw", async (
            string orgId,
            Guid customId,
            WithdrawCustomaryDayRequest request,
            CustomaryDayRepository customsRepo,
            HrBackdateWorklistRepository worklistRepo,
            UserRepository userRepo,
            QuotaUseDeriver quotaUseDeriver,
            DbConnectionFactory connectionFactory,
            OrgScopeValidator scopeValidator,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<CustomaryDayChanged> auditMapper,
            AuditProjectionRepository auditRepo,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, orgId, StatsTidRoles.LocalAdmin, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            if (request.ValidTo is not { } validTo)
                return ValidationFailed([new FieldValidationError(nameof(request.ValidTo), "REQUIRED", null)]);

            await using var conn = connectionFactory.Create();
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            try
            {
                // The pay-inputs lock exclusive, the first statement (Block C).
                await PayInputsLock.AcquireExclusiveAsync(conn, tx, ct);

                // The custom's row read without a lock, and the employees the days it stops covering from the new
                // end reach, locked before any row lock (Block C).
                var orgRows = await customsRepo.GetByOrgAsync(conn, tx, orgId, ct);
                var unlocked = orgRows.FirstOrDefault(r => r.CustomId == customId);
                var reach = unlocked is null ? null : Reach(unlocked, unlocked.ValidFrom, toExclusive: null);
                var covered = await LockCoveredEmployeesAsync(conn, tx, worklistRepo, reach, ct);

                if (!await customsRepo.LockOrganisationAsync(conn, tx, orgId, ct))
                {
                    await tx.RollbackAsync(ct);
                    return OrganisationNotFound();
                }

                var current = await customsRepo.LockByIdAsync(conn, tx, orgId, customId, ct);
                RequireUnchangedSinceRead(current, unlocked, customId);
                if (current is null)
                {
                    await tx.RollbackAsync(ct);
                    return NotFound();
                }
                if (IsVoided(current))
                {
                    await tx.RollbackAsync(ct);
                    return Voided();
                }
                if (current.ValidTo is not null)
                {
                    await tx.RollbackAsync(ct);
                    return Results.Json(new { error = "Customary day is already withdrawn" }, statusCode: 409);
                }
                if (validTo <= current.ValidFrom)
                {
                    await tx.RollbackAsync(ct);
                    // No day follows DateOnly.MaxValue, so a row starting on it gets no nearestValid.
                    // Create and reinstate refuse that start (DATE_OUT_OF_RANGE), so only a row written
                    // outside these routes reaches this.
                    IReadOnlyList<DateOnly>? nearestValid = current.ValidFrom == DateOnly.MaxValue
                        ? null
                        : [current.ValidFrom.AddDays(1)];
                    return ValidationFailed([new FieldValidationError(
                        nameof(request.ValidTo), "VALID_TO_NOT_AFTER_VALID_FROM", nearestValid)]);
                }

                // The row is locked, open, active and the organisation's, so the update finds it.
                var withdrawn = await customsRepo.WithdrawAsync(conn, tx, orgId, customId, validTo, ct)
                    ?? throw new InvalidOperationException($"Customary day {customId} was not open under its row lock.");
                var eventId = await RecordAsync(conn, tx, customsRepo, outbox, auditMapper, auditRepo, actor, orgId,
                    "WITHDRAWN", before: current, withdrawn, versionBefore: current.Version, precedingCustomId: null, ct);
                // The days the custom no longer covers, from the new end on, where it was in force before the
                // write (the row was open): the organisation's customs as they stood.
                var written = ToPrecedenceInput(current);
                await RederiveAndListAsync(conn, tx, worklistRepo, userRepo, quotaUseDeriver, reach!, covered,
                    [.. orgRows.Select(r => r.CustomId == customId ? written : ToPrecedenceInput(r))], written,
                    eventId, actor, ct);
                await tx.CommitAsync(ct);
                return Results.Ok(ToResponse(withdrawn));
            }
            catch
            {
                if (tx.Connection is not null)
                    await tx.RollbackAsync(ct);
                throw;
            }
        }).RequireAuthorization("LocalAdminOrAbove")
        .Produces<CustomaryDayResponse>(StatusCodes.Status200OK);

        // POST /api/config/{orgId}/customary-days/{customId}/reinstate — a NEW row from a date on or
        // after the withdrawn row's end, with its day, kind, part, part values, mode and agreement
        // scope. The withdrawn row is not changed, so the gap between stays a dated "no custom". 201
        // with the new row. A voided row is not reinstated (409); a row whose mode is ON_REQUEST is
        // refused like the create (400, cut 3), since the copy would write that mode again.
        app.MapPost("/api/config/{orgId}/customary-days/{customId:guid}/reinstate", async (
            string orgId,
            Guid customId,
            ReinstateCustomaryDayRequest request,
            CustomaryDayRepository customsRepo,
            HrBackdateWorklistRepository worklistRepo,
            LocalAgreementProfileRepository profileRepo,
            UserRepository userRepo,
            QuotaUseDeriver quotaUseDeriver,
            DbConnectionFactory connectionFactory,
            OrgScopeValidator scopeValidator,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<CustomaryDayChanged> auditMapper,
            AuditProjectionRepository auditRepo,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, orgId, StatsTidRoles.LocalAdmin, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            if (request.ValidFrom is not { } validFrom)
                return ValidationFailed([new FieldValidationError(nameof(request.ValidFrom), "REQUIRED", null)]);
            // The create's rule (ValidateCreate): a start on the last day of the date type is unstoppable.
            if (validFrom == DateOnly.MaxValue)
                return ValidationFailed([new FieldValidationError(nameof(request.ValidFrom), "DATE_OUT_OF_RANGE", null)]);

            await using var conn = connectionFactory.Create();
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            try
            {
                // The pay-inputs lock exclusive, the first statement (Block C).
                await PayInputsLock.AcquireExclusiveAsync(conn, tx, ct);

                // The withdrawn row read without a lock, and the employees its copy's days from the new start
                // cover, locked before any row lock (Block C).
                var orgRows = await customsRepo.GetByOrgAsync(conn, tx, orgId, ct);
                var unlocked = orgRows.FirstOrDefault(r => r.CustomId == customId);
                var reach = unlocked is null ? null : Reach(unlocked, validFrom, toExclusive: null);
                var covered = await LockCoveredEmployeesAsync(conn, tx, worklistRepo, reach, ct);

                if (!await customsRepo.LockOrganisationAsync(conn, tx, orgId, ct))
                {
                    await tx.RollbackAsync(ct);
                    return OrganisationNotFound();
                }

                var withdrawn = await customsRepo.LockByIdAsync(conn, tx, orgId, customId, ct);
                RequireUnchangedSinceRead(withdrawn, unlocked, customId);
                if (withdrawn is null)
                {
                    await tx.RollbackAsync(ct);
                    return NotFound();
                }
                if (IsVoided(withdrawn))
                {
                    await tx.RollbackAsync(ct);
                    return Voided();
                }
                if (withdrawn.ValidTo is not { } withdrawnTo)
                {
                    await tx.RollbackAsync(ct);
                    return Results.Json(new { error = "Customary day is not withdrawn" }, statusCode: 409);
                }
                if (IsRefusedPaidMode(withdrawn.PaidMode))
                {
                    await tx.RollbackAsync(ct);
                    return ValidationFailed([new FieldValidationError(
                        nameof(CreateCustomaryDayRequest.PaidMode), PaidModeNotSupported, null)]);
                }
                if (validFrom < withdrawnTo)
                {
                    await tx.RollbackAsync(ct);
                    return ValidationFailed([new FieldValidationError(
                        nameof(request.ValidFrom), "BEFORE_WITHDRAWAL", [withdrawnTo])]);
                }

                var candidate = new NewCustomaryDay(
                    OrgId: orgId,
                    AgreementCode: withdrawn.AgreementCode,
                    RecurringMonth: withdrawn.RecurringMonth,
                    RecurringDay: withdrawn.RecurringDay,
                    SingleDate: withdrawn.SingleDate,
                    Kind: withdrawn.Kind,
                    Part: withdrawn.Part,
                    PartFromTime: withdrawn.PartFromTime,
                    PartHours: withdrawn.PartHours,
                    PaidMode: withdrawn.PaidMode,
                    ValidFrom: validFrom,
                    CreatedBy: actor.ActorId ?? "unknown");

                // RQ-g: the copy's clock time needs its windows from the new start, as a create's does.
                if (await LacksOfficeHoursWindowAsync(conn, tx, profileRepo, candidate, ct))
                {
                    await tx.RollbackAsync(ct);
                    return ValidationFailed([new FieldValidationError(
                        nameof(CreateCustomaryDayRequest.PartFromTime), OfficeHoursWindowMissing, null)]);
                }

                // The withdrawn row itself never matches: it ends on or before validFrom.
                var conflictingCustomId = await customsRepo.FindOverlapAsync(conn, tx, candidate, ct);
                if (conflictingCustomId is not null)
                {
                    await tx.RollbackAsync(ct);
                    return Overlap(conflictingCustomId.Value);
                }

                var reinstated = await customsRepo.InsertAsync(conn, tx, candidate, ct);
                var eventId = await RecordAsync(conn, tx, customsRepo, outbox, auditMapper, auditRepo, actor, orgId,
                    "REINSTATED", before: withdrawn, reinstated, versionBefore: null, precedingCustomId: withdrawn.CustomId, ct);
                // The new row is in force after the write: the organisation's other customs (the withdrawn row
                // among them, ended on or before the new start) and it.
                var written = ToPrecedenceInput(reinstated);
                await RederiveAndListAsync(conn, tx, worklistRepo, userRepo, quotaUseDeriver, reach!, covered,
                    [.. orgRows.Select(ToPrecedenceInput), written], written, eventId, actor, ct);
                await tx.CommitAsync(ct);
                return Results.Json(ToResponse(reinstated), statusCode: StatusCodes.Status201Created);
            }
            catch
            {
                if (tx.Connection is not null)
                    await tx.RollbackAsync(ct);
                throw;
            }
        }).RequireAuthorization("LocalAdminOrAbove")
        .Produces<CustomaryDayResponse>(StatusCodes.Status201Created);

        // POST /api/config/{orgId}/customary-days/{customId}/void — cancel a custom that has not started
        // (its valid_from after today), withdrawn or not: the row stays with status VOIDED and its dates,
        // and is never in force. No body. 200 with the row. A started custom is refused (409 "Customary day
        // has already started"; withdraw it instead), a voided one too (409 "Customary day is voided").
        app.MapPost("/api/config/{orgId}/customary-days/{customId:guid}/void", async (
            string orgId,
            Guid customId,
            CustomaryDayRepository customsRepo,
            HrBackdateWorklistRepository worklistRepo,
            UserRepository userRepo,
            QuotaUseDeriver quotaUseDeriver,
            DbConnectionFactory connectionFactory,
            OrgScopeValidator scopeValidator,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<CustomaryDayChanged> auditMapper,
            AuditProjectionRepository auditRepo,
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, orgId, StatsTidRoles.LocalAdmin, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            // The business date, read once for the whole write (PAT-028): the "not yet started" check
            // compares against it.
            var today = CopenhagenBusinessDate.Today(timeProvider);

            await using var conn = connectionFactory.Create();
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            try
            {
                // The pay-inputs lock exclusive, the first statement (Block C).
                await PayInputsLock.AcquireExclusiveAsync(conn, tx, ct);

                // The custom's row read without a lock, and the employees every day it would have covered
                // reaches, locked before any row lock (Block C).
                var orgRows = await customsRepo.GetByOrgAsync(conn, tx, orgId, ct);
                var unlocked = orgRows.FirstOrDefault(r => r.CustomId == customId);
                var reach = unlocked is null ? null : Reach(unlocked, unlocked.ValidFrom, unlocked.ValidTo);
                var covered = await LockCoveredEmployeesAsync(conn, tx, worklistRepo, reach, ct);

                if (!await customsRepo.LockOrganisationAsync(conn, tx, orgId, ct))
                {
                    await tx.RollbackAsync(ct);
                    return OrganisationNotFound();
                }

                var current = await customsRepo.LockByIdAsync(conn, tx, orgId, customId, ct);
                RequireUnchangedSinceRead(current, unlocked, customId);
                if (current is null)
                {
                    await tx.RollbackAsync(ct);
                    return NotFound();
                }
                if (IsVoided(current))
                {
                    await tx.RollbackAsync(ct);
                    return Voided();
                }
                if (current.ValidFrom <= today)
                {
                    await tx.RollbackAsync(ct);
                    return Results.Json(new { error = "Customary day has already started" }, statusCode: 409);
                }

                // The row is locked, active and the organisation's, so the update finds it.
                var voided = await customsRepo.VoidAsync(conn, tx, orgId, customId, ct)
                    ?? throw new InvalidOperationException($"Customary day {customId} was not active under its row lock.");
                var eventId = await RecordAsync(conn, tx, customsRepo, outbox, auditMapper, auditRepo, actor, orgId,
                    "VOIDED", before: current, voided, versionBefore: current.Version, precedingCustomId: null, ct);
                // Every day the custom would have covered, where it was in force before the write: the
                // organisation's customs as they stood.
                var written = ToPrecedenceInput(current);
                await RederiveAndListAsync(conn, tx, worklistRepo, userRepo, quotaUseDeriver, reach!, covered,
                    [.. orgRows.Select(r => r.CustomId == customId ? written : ToPrecedenceInput(r))], written,
                    eventId, actor, ct);
                await tx.CommitAsync(ct);
                return Results.Ok(ToResponse(voided));
            }
            catch
            {
                if (tx.Connection is not null)
                    await tx.RollbackAsync(ct);
                throw;
            }
        }).RequireAuthorization("LocalAdminOrAbove")
        .Produces<CustomaryDayResponse>(StatusCodes.Status200OK);

        return app;
    }

    /// <summary>A write's view of the days it changes (<see cref="CustomaryDayReach"/>): the row's
    /// organisation, agreement scope and day, and the stretch in which the write changes that day.</summary>
    private static CustomaryDayReach Reach(CustomaryDayRow row, DateOnly from, DateOnly? toExclusive) => new(
        OrgId: row.OrgId,
        AgreementCode: row.AgreementCode,
        SingleDate: row.SingleDate,
        RecurringMonth: row.RecurringMonth,
        RecurringDay: row.RecurringDay,
        From: from,
        ToExclusive: toExclusive);

    /// <summary>A create's reach: the new custom's days from its start, open.</summary>
    private static CustomaryDayReach Reach(NewCustomaryDay candidate) => new(
        OrgId: candidate.OrgId,
        AgreementCode: candidate.AgreementCode,
        SingleDate: candidate.SingleDate,
        RecurringMonth: candidate.RecurringMonth,
        RecurringDay: candidate.RecurringDay,
        From: candidate.ValidFrom,
        ToExclusive: null);

    private static bool IsVoided(CustomaryDayRow row) =>
        string.Equals(row.Status, "VOIDED", StringComparison.Ordinal);

    /// <summary>A stored row as <see cref="CustomaryDayPrecedence.Select"/> reads it, the rule of
    /// <see cref="CustomOfTheDay"/>'s reader: a <c>VOIDED</c> row maps to <see cref="CustomaryDay.IsVoided"/>, so
    /// the precedence skips it, as payroll's reader, which returns ACTIVE rows only, never offers it.</summary>
    private static CustomaryDay ToPrecedenceInput(CustomaryDayRow row) => new(
        AgreementCode: row.AgreementCode,
        SingleDate: row.SingleDate,
        RecurringMonth: row.RecurringMonth,
        RecurringDay: row.RecurringDay,
        Kind: row.Kind,
        Part: row.Part,
        PartFromTime: row.PartFromTime,
        PartHours: row.PartHours,
        PaidMode: row.PaidMode,
        ValidFrom: row.ValidFrom,
        ValidTo: row.ValidTo,
        IsVoided: IsVoided(row));

    /// <summary>
    /// Block C's affected set of a customs write, locked: the employees the write covers
    /// (<see cref="HrBackdateWorklistRepository.GetCoveredEmployeesAsync(NpgsqlConnection, NpgsqlTransaction, CustomaryDayReach, CancellationToken)"/>:
    /// the organisation's members, narrowed to the custom's agreement when it has one, on a day of the reach, with
    /// or without bookings; R17, R22), read without a lock under the pay-inputs lock, which user creation and every
    /// writer of an organisation or agreement code also take, so the set cannot change under it; then the
    /// <c>employee-</c> lock of each in one statement (R26), before the organisation's and the custom's row locks.
    /// No reach (the custom was not found before its lock, so the write answers 404 under it) locks no one.
    /// </summary>
    private static async Task<IReadOnlyList<CoveredEmployee>> LockCoveredEmployeesAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, HrBackdateWorklistRepository worklistRepo, CustomaryDayReach? reach,
        CancellationToken ct)
    {
        if (reach is null)
            return Array.Empty<CoveredEmployee>();

        // shortcut(F13): a customary-day write holds one employee- lock per covered employee for its whole transaction, as the local profile and the publish do, so a Skema save of any of them waits for it, and the locks fill PostgreSQL's shared lock table, which caps how many one transaction can hold (default PostgreSQL 16: 12,000 taken, 30,000 failed "out of shared memory"), so a write covering more cannot complete (performance register, O-4); upgrade before any dataset above about 10,000 covered employees per write, or when CI shows the wait
        var covered = await worklistRepo.GetCoveredEmployeesAsync(conn, tx, reach, ct);
        await EmployeeConsumptionLock.AcquireManyAsync(conn, tx, covered.Select(c => c.EmployeeId).ToList(), ct);
        return covered;
    }

    /// <summary>
    /// The custom's row under its lock must be the row read before the locks: the set the write locked was derived
    /// from that read. Every customs writer takes the pay-inputs lock exclusively first, so nothing can change the row
    /// in between; a difference is a broken invariant, and the write fails (500) and rolls back rather than re-derive
    /// and list for a set it did not lock (Block C).
    /// </summary>
    private static void RequireUnchangedSinceRead(CustomaryDayRow? locked, CustomaryDayRow? read, Guid customId)
    {
        if (locked != read)
            throw new InvalidOperationException(
                $"Customary day {customId} changed between its read under the pay-inputs lock and its row lock.");
    }

    /// <summary>
    /// S1-9's re-derivation and the hand-off of a customs write, after the row and its record (Block C: the write → the
    /// re-derivation → the worklist rows), all on the write's <paramref name="conn"/>/<paramref name="tx"/>.
    ///
    /// <para><b>Which employee-days</b> (S150 W2d-6). A day counts for a covered employee when it is a day of the reach
    /// inside the employee's matching stretch, the employee is employed on it (<c>users</c>' start and end dates, the
    /// end inclusive, ADR-040 D1), and <see cref="CustomaryDayPrecedence.Select"/> picks <paramref name="written"/> for the
    /// agreement the employee carries that day among <paramref name="inForce"/>, the organisation's customs in the
    /// state in which the written custom is in force (payroll's keys, R-D30): then the write changes which custom
    /// counts that day, and otherwise it does not. The agreement is the custom's own when it names one (the stretch
    /// guarantees it); for a custom that names none, it matters only against an agreement-scoped custom of the
    /// organisation, so the employees carrying each such agreement on the reach are read in one statement pair per
    /// agreement, and an employee carrying none of them is judged among the customs for every agreement. The same
    /// answer drives the re-derivation's day filter and the hand-off, so the bookings rewritten and the periods listed
    /// are one set; the lock set stays the full coverage set.</para>
    ///
    /// <para><b>The re-derivation</b> (W2d-15): one <see cref="QuotaUseDeriver.RederiveIntervalAsync"/> per covered
    /// employee over the hull of their matching stretches, the filter restricting it to those days among the ones
    /// that hold a quota row, so an open recurring reach is never enumerated. It reads the day's custom on this
    /// transaction (<see cref="ConsumptionCalculator.DeriveUseAsync"/> → <see cref="CustomOfTheDay.On"/>), so it sees
    /// the row this write just wrote. Each moved (type, year) gets one <c>EntitlementBalanceRevalued</c> under
    /// <c>CUSTOMARY_DAY_CHANGE</c>, pointing at <paramref name="eventId"/>. A settled year's rows get their own days
    /// while its counted use stays frozen (owner Q3 = A), and the year is reported on the skip path; the hand-off's
    /// date path then appends its own trigger to the same row when a changed day threatens the settlement, so such a
    /// year can carry two triggers of one write (QUAL-289, a product question; the eight other dated writers do the
    /// same).</para>
    /// </summary>
    private static async Task RederiveAndListAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        HrBackdateWorklistRepository worklistRepo,
        UserRepository userRepo,
        QuotaUseDeriver quotaUseDeriver,
        CustomaryDayReach reach,
        IReadOnlyList<CoveredEmployee> covered,
        IReadOnlyList<CustomaryDay> inForce,
        CustomaryDay written,
        Guid eventId,
        ActorContext actor,
        CancellationToken ct)
    {
        if (covered.Count == 0)
            return;

        // Every covered employee has a day of the reach in their stretch, so the reach has a first day: the trigger's
        // date on every row of this write (R-D24), as the hand-off's own.
        var actorId = actor.ActorId ?? "unknown";
        var trigger = new WorklistTrigger(
            WorklistTriggerKinds.CustomaryDayChange, eventId,
            BackdateWorklistDerivation.CustomaryDayDays(reach, reach.From, reach.ToExclusive).First(), actorId);

        var carriers = new List<(string AgreementCode, Dictionary<string, IReadOnlyList<(DateOnly From, DateOnly? ToExclusive)>> Stretches)>();
        if (written.AgreementCode is null)
        {
            foreach (var code in inForce.Where(c => !c.IsVoided && c.AgreementCode is not null)
                         .Select(c => c.AgreementCode!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
            {
                var onCode = await worklistRepo.GetCoveredEmployeesAsync(conn, tx, reach with { AgreementCode = code }, ct);
                carriers.Add((code, onCode.ToDictionary(c => c.EmployeeId, c => c.Intervals, StringComparer.Ordinal)));
            }
        }
        var forEveryAgreement = inForce.Where(c => c.AgreementCode is null).ToList();
        var stretchesOf = covered.ToDictionary(c => c.EmployeeId, c => c.Intervals, StringComparer.Ordinal);
        var employment = new Dictionary<string, (DateOnly? Start, DateOnly? End)>(StringComparer.Ordinal);

        static bool Within(IReadOnlyList<(DateOnly From, DateOnly? ToExclusive)> stretches, DateOnly day) =>
            stretches.Any(s => s.From <= day && (s.ToExclusive is not { } end || day < end));

        bool ChangesDay(string employeeId, DateOnly day)
        {
            if (!BackdateWorklistDerivation.CustomaryDayDays(reach, day, day.AddDays(1)).Any()
                || !stretchesOf.TryGetValue(employeeId, out var stretches) || !Within(stretches, day))
                return false;

            var (start, end) = employment[employeeId];
            if ((start is { } first && day < first) || (end is { } last && day > last))
                return false;

            var agreement = written.AgreementCode;
            foreach (var (code, byEmployee) in carriers)
            {
                if (byEmployee.TryGetValue(employeeId, out var onCode) && Within(onCode, day))
                {
                    agreement = code;
                    break;
                }
            }
            // An employee carrying none of the agreements a custom here names meets only the customs for every
            // agreement; the code passed is then compared with no candidate.
            var winner = agreement is null
                ? CustomaryDayPrecedence.Select(forEveryAgreement, string.Empty, day)
                : CustomaryDayPrecedence.Select(inForce, agreement, day);
            return ReferenceEquals(winner, written);
        }

        // shortcut(F14): the re-derivation reads each covered employee's users row and absence rows one employee at a time and makes about thirty statements per re-derived booking day (F12's per-day reads and the apply writes), all under the exclusive pay-inputs lock: measured 1.0 to 1.5 s for the demo world's 1,925 covered employees with no booking on the custom's days, and 60 s for 3,251 employees with 6,459 booking days re-derived. Every waiting pay-input writer fails after 30 s (F9), which one write reaches at about 3,000 re-derived booking days; the demo world's largest organisation stays under it (about 19 s even if all 1,925 had booked the day). Upgrade before one write can re-derive about 3,000 booking days, or with F12's upgrade: a set-based read of the covered employees holding a quota row on the custom's days
        foreach (var (employeeId, stretches) in covered)
        {
            var holder = await userRepo.GetByIdIncludingTerminatedAsync(conn, tx, employeeId, ct)
                ?? throw new InvalidOperationException($"Covered employee '{employeeId}' has no users row.");
            employment[employeeId] = (holder.EmploymentStartDate, holder.EmploymentEndDate);

            var settledGroups = await quotaUseDeriver.RederiveIntervalAsync(
                conn, tx, employeeId,
                stretches.Min(s => s.From),
                stretches.Any(s => s.ToExclusive is null) ? null : stretches.Max(s => s.ToExclusive),
                inHand: null, fallbackOrgId: holder.PrimaryOrgId, liveAgreementCode: holder.AgreementCode,
                WorklistTriggerKinds.CustomaryDayChange, eventId, actor,
                new AuditProjectionContext(
                    actor.ActorId, actor.OrgId, actor.CorrelationId, DateTimeOffset.UtcNow, holder.PrimaryOrgId),
                ct,
                dayFilter: day => ChangesDay(employeeId, day));
            await worklistRepo.WriteForSkippedSettledYearsAsync(conn, tx, employeeId, trigger, settledGroups, ct);
        }

        // The date path, last before the commit: the exported months and threatened settled years of the same
        // employee-days (flag only for pay).
        await worklistRepo.WriteForCustomaryDayChangeAsync(conn, tx, reach, covered, ChangesDay, eventId, actorId, ct);
    }

    /// <summary>
    /// RQ-g, direction 1 (S150 W2d-7): true when <paramref name="custom"/> is a <c>FROM_TIME</c> custom, of either kind,
    /// whose scope lacks an office-hours window it needs (<see cref="ClockTimeCustomWindows.ProfilesHaveEveryWindow"/>).
    /// The profiles are read on the write's transaction, under the pay-inputs lock the profile PUT also takes first,
    /// so the answer stands until the commit.
    /// </summary>
    private static async Task<bool> LacksOfficeHoursWindowAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, LocalAgreementProfileRepository profileRepo, NewCustomaryDay custom,
        CancellationToken ct)
    {
        if (!ClockTimeCustomWindows.IsClockTime(custom.Part))
            return false;
        var profiles = await profileRepo.GetInForceFromAsync(
            conn, tx, custom.OrgId, custom.AgreementCode, custom.ValidFrom, ct);
        return !ClockTimeCustomWindows.ProfilesHaveEveryWindow(
            new CustomaryDayReach(custom.OrgId, custom.AgreementCode, custom.SingleDate, custom.RecurringMonth,
                custom.RecurringDay, custom.ValidFrom, ToExclusive: null),
            profiles);
    }

    /// <summary>
    /// The write's record, on the caller's connection and transaction, after the row is written: the
    /// <c>customary_days_audit</c> row, the <c>CustomaryDayChanged</c> outbox event carrying the row's
    /// state after the write, on the organisation's stream (ADR-018 D3), and the audit-projection row
    /// (ADR-026 D2). The mapper reads the organisation from the payload; the context names the same
    /// organisation, the route's. Returns the event's id, the worklist trigger's causal link.
    /// </summary>
    private static async Task<Guid> RecordAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        CustomaryDayRepository customsRepo,
        IOutboxEnqueue outbox,
        IAuditProjectionMapper<CustomaryDayChanged> auditMapper,
        AuditProjectionRepository auditRepo,
        ActorContext actor,
        string orgId,
        string action,
        CustomaryDayRow? before,
        CustomaryDayRow after,
        long? versionBefore,
        Guid? precedingCustomId,
        CancellationToken ct)
    {
        await customsRepo.InsertAuditAsync(conn, tx, action, before, after, versionBefore,
            actor.ActorId ?? "unknown", actor.ActorRole ?? "unknown", ct);

        var @event = new CustomaryDayChanged
        {
            CustomId = after.CustomId,
            OrgId = after.OrgId,
            Action = action,
            AgreementCode = after.AgreementCode,
            RecurringMonth = after.RecurringMonth,
            RecurringDay = after.RecurringDay,
            SingleDate = after.SingleDate,
            Kind = after.Kind,
            Part = after.Part,
            PartFromTime = after.PartFromTime,
            PartHours = after.PartHours,
            PaidMode = after.PaidMode,
            ValidFrom = after.ValidFrom,
            ValidTo = after.ValidTo,
            PrecedingCustomId = precedingCustomId,
            VersionBefore = versionBefore,
            VersionAfter = after.Version,
            ActorId = actor.ActorId,
            ActorRole = actor.ActorRole,
            CorrelationId = actor.CorrelationId,
        };
        var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"customary-days-{orgId}", @event, ct);

        var auditCtx = new AuditProjectionContext(
            ActorId: actor.ActorId,
            ActorPrimaryOrgId: actor.OrgId,
            CorrelationId: actor.CorrelationId,
            OccurredAt: new DateTimeOffset(@event.OccurredAt),
            ResolvedTargetOrgId: orgId);
        var auditRow = auditMapper.Map(@event, auditCtx);
        await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);
        return @event.EventId;
    }

    /// <summary>
    /// The create's value check, pure: every field with a violation, at most one error per field
    /// (its first failure), named by the request member. The rules that depend on <c>Part</c> or
    /// <c>Kind</c> are skipped when that field is itself refused. <c>PaidMode</c> ON_REQUEST, a value of
    /// the vocabulary, is refused with <c>NOT_SUPPORTED</c> (cut 3), after the presence rule, so a closure
    /// day that names a mode still answers <c>NOT_ALLOWED</c>. Not refused here: a past or future date
    /// (except a start on 9999-12-31, below) and 29 February in a recurring custom (a real day in leap
    /// years). A <c>FROM_TIME</c> custom's office-hours windows live on the local profiles per agreement
    /// and OK version, so they are checked in the transaction, under the pay-inputs lock
    /// (<c>OFFICE_HOURS_WINDOW_MISSING</c>; RQ-g, <see cref="ClockTimeCustomWindows"/>).
    /// </summary>
    private static List<FieldValidationError> ValidateCreate(CreateCustomaryDayRequest r, bool agreementCodeKnown)
    {
        var errors = new List<FieldValidationError>();
        void Refuse(string field, string code)
        {
            if (!errors.Exists(e => string.Equals(e.Field, field, StringComparison.Ordinal)))
                errors.Add(new FieldValidationError(field, code, null));
        }
        void Presence(string field, bool given, bool needed)
        {
            if (needed && !given)
                Refuse(field, "REQUIRED");
            else if (!needed && given)
                Refuse(field, "NOT_ALLOWED");
        }
        // Null is REQUIRED, never read as a default (an omitted non-nullable DateOnly binds as 0001-01-01).
        bool Vocabulary(string field, string? value, string[] allowed, bool required)
        {
            if (value is null)
            {
                if (required)
                    Refuse(field, "REQUIRED");
                return false;
            }
            if (allowed.Contains(value, StringComparer.Ordinal))
                return true;
            Refuse(field, "UNKNOWN_VALUE");
            return false;
        }

        if (r.ValidFrom is null)
            Refuse(nameof(r.ValidFrom), "REQUIRED");
        // A start on DateOnly.MaxValue (9999-12-31), the last day the date type holds, has no later
        // end date, so the table's CHECK (valid_to > valid_from) would leave the row in force for ever.
        // The type's limit, not a domain ceiling (SEC-033, owner ruling OQ-2).
        else if (r.ValidFrom == DateOnly.MaxValue)
            Refuse(nameof(r.ValidFrom), "DATE_OUT_OF_RANGE");

        // The day: exactly one form, a single date or a month with a day.
        var monthGiven = r.RecurringMonth is not null;
        var dayGiven = r.RecurringDay is not null;
        if ((r.SingleDate is not null) == (monthGiven || dayGiven))
            Refuse(nameof(r.SingleDate), "DAY_FORM_INVALID");
        if (monthGiven != dayGiven)
            Refuse(monthGiven ? nameof(r.RecurringDay) : nameof(r.RecurringMonth), "DAY_INCOMPLETE");
        if (r.RecurringMonth is < 1 or > 12)
            Refuse(nameof(r.RecurringMonth), "NOT_A_CALENDAR_DAY");
        if (r.RecurringDay is { } day)
        {
            // Measured in a leap year, so 29 February is allowed; without a valid month, 1-31.
            var lastDay = r.RecurringMonth is >= 1 and <= 12 ? DateTime.DaysInMonth(2024, r.RecurringMonth.Value) : 31;
            if (day < 1 || day > lastDay)
                Refuse(nameof(r.RecurringDay), "NOT_A_CALENDAR_DAY");
        }

        var kindValid = Vocabulary(nameof(r.Kind), r.Kind, Kinds, required: true);
        var partValid = Vocabulary(nameof(r.Part), r.Part, Parts, required: true);
        Vocabulary(nameof(r.PaidMode), r.PaidMode, PaidModes, required: false);

        if (partValid)
        {
            Presence(nameof(r.PartFromTime), r.PartFromTime is not null, string.Equals(r.Part, "FROM_TIME", StringComparison.Ordinal));
            Presence(nameof(r.PartHours), r.PartHours is not null, string.Equals(r.Part, "HOURS", StringComparison.Ordinal));
        }
        if (kindValid)
            Presence(nameof(r.PaidMode), r.PaidMode is not null, string.Equals(r.Kind, "PAID_DAY_OFF", StringComparison.Ordinal));
        if (IsRefusedPaidMode(r.PaidMode))
            Refuse(nameof(r.PaidMode), PaidModeNotSupported);

        if (r.PartFromTime is { } fromTime && fromTime.Ticks % TimeSpan.TicksPerMinute != 0)
            Refuse(nameof(r.PartFromTime), "NOT_WHOLE_MINUTE");

        if (r.PartHours is { } hours)
        {
            var code = hours <= 0 ? "MUST_BE_POSITIVE"
                : decimal.Round(hours, 2) != hours ? "TOO_MANY_DECIMALS"
                : hours > PartHoursColumnMax ? "EXCEEDS_STORAGE_LIMIT"
                : null;
            if (code is not null)
                Refuse(nameof(r.PartHours), code);
        }

        // "" is not null: it names no agreement, so it is an unknown code.
        if (r.AgreementCode is not null && !agreementCodeKnown)
            Refuse(nameof(r.AgreementCode), "UNKNOWN_VALUE");

        return errors;
    }

    /// <summary>The house 400: <c>{ error, fields: [ { field, code, nearestValid } ] }</c>, dates ISO-8601.</summary>
    private static IResult ValidationFailed(IReadOnlyList<FieldValidationError> errors) => Results.BadRequest(new
    {
        error = "Customary day validation failed",
        fields = errors.Select(e => new
        {
            field = e.Field,
            code = e.Code,
            nearestValid = e.NearestValid?.Select(d => d.ToString("O")).ToArray(),
        }).ToArray(),
    });

    private static IResult Overlap(Guid conflictingCustomId) =>
        Results.Json(new { error = "Customary day overlaps an existing one", conflictingCustomId }, statusCode: 409);

    private static IResult NotFound() => Results.NotFound(new { error = "Customary day not found" });

    // A voided custom is history: it is not withdrawn, reinstated or voided again.
    private static IResult Voided() =>
        Results.Json(new { error = "Customary day is voided" }, statusCode: 409);

    // The scope validator's own refusal for an unknown or soft-deleted organisation
    // (OrgScopeValidator.ValidateOrgAccessAsync), given when the soft-delete commits between that
    // check and the write's organisation lock.
    private static IResult OrganisationNotFound() =>
        Results.Json(new { error = "Access denied", reason = "Organization not found" }, statusCode: 403);

    private static CustomaryDayResponse ToResponse(CustomaryDayRow row) => new(
        CustomId: row.CustomId,
        OrgId: row.OrgId,
        AgreementCode: row.AgreementCode,
        RecurringMonth: row.RecurringMonth,
        RecurringDay: row.RecurringDay,
        SingleDate: row.SingleDate,
        Kind: row.Kind,
        Part: row.Part,
        PartFromTime: row.PartFromTime,
        PartHours: row.PartHours,
        PaidMode: row.PaidMode,
        ValidFrom: row.ValidFrom,
        ValidTo: row.ValidTo,
        Status: row.Status,
        Version: row.Version,
        CreatedBy: row.CreatedBy,
        CreatedAt: row.CreatedAt,
        UpdatedAt: row.UpdatedAt);

    // ── Request DTOs (co-located) ──
    // ValidFrom, ValidTo, Kind and Part are nullable on purpose: null answers REQUIRED, where an
    // omitted non-nullable DateOnly would bind as 0001-01-01 and pass as the start of history.

    /// <summary>
    /// POST /api/config/{orgId}/customary-days request body. The day is a <c>SingleDate</c>, or a
    /// <c>RecurringMonth</c> with a <c>RecurringDay</c>. <c>Kind</c>: PAID_DAY_OFF or CLOSURE_DAY;
    /// <c>Part</c>: WHOLE_DAY, FROM_TIME (with <c>PartFromTime</c>, whole minutes) or HOURS (with
    /// <c>PartHours</c>); <c>PaidMode</c> exactly for a paid day off: GIVEN_TO_ALL (ON_REQUEST is in the
    /// vocabulary but refused, <c>NOT_SUPPORTED</c>, cut 3).
    /// <c>AgreementCode</c> optionally narrows the custom to one agreement. A clock time is
    /// <c>"HH:mm:ss"</c> on the wire.
    /// </summary>
    private sealed class CreateCustomaryDayRequest
    {
        public string? AgreementCode { get; init; }
        public int? RecurringMonth { get; init; }
        public int? RecurringDay { get; init; }
        public DateOnly? SingleDate { get; init; }
        public string? Kind { get; init; }
        public string? Part { get; init; }
        public TimeOnly? PartFromTime { get; init; }
        public decimal? PartHours { get; init; }
        public string? PaidMode { get; init; }
        public DateOnly? ValidFrom { get; init; }
    }

    /// <summary>POST …/customary-days/{customId}/withdraw request body: the end, end-exclusive
    /// (ADR-018 D8), after the row's <c>validFrom</c>.</summary>
    private sealed class WithdrawCustomaryDayRequest
    {
        public DateOnly? ValidTo { get; init; }
    }

    /// <summary>POST …/customary-days/{customId}/reinstate request body: the new row's start, on or
    /// after the withdrawn row's end.</summary>
    private sealed class ReinstateCustomaryDayRequest
    {
        public DateOnly? ValidFrom { get; init; }
    }
}

/// <summary>
/// RQ-g (S150 W2d-7): the office-hours windows a clock-time (<c>FROM_TIME</c>) customary day needs, read one way in
/// both directions. The customs writer refuses such a custom unless its scope has them
/// (<see cref="ProfilesHaveEveryWindow"/>, create and reinstate), and the local-profile PUT refuses a profile that
/// lacks one a custom needs (<see cref="WeekdaysNeeded"/>). A <c>FROM_TIME</c> custom of either kind is priced from
/// the weekday's window (<see cref="CustomaryDayHours.ForDay"/>; ADR-043 D9 allows a clock-time part only where
/// office hours are set), and without one payroll refuses the month (S150 R-D53 Ruling 6), which stays the
/// calculation's backstop.
///
/// <para><b>The rule.</b> The scope is the organisation's local profiles for the custom's agreement, or for every
/// agreement when it names none. The profiles checked are those in force on one of the custom's days from its start,
/// each at the day's own OK version (<see cref="OkVersionResolver"/>). The weekdays checked are a single date's own
/// weekday when it is a working day (another day is never priced, so it is not checked), and Monday to Friday for a
/// recurring custom, which can fall on any of them. No profile is no window: a day on which an agreement of the scope
/// has no profile in force is refused. A window is one <see cref="CustomaryDayHours.ForDay"/> prices from: both times
/// set, on whole minutes, the end after the start.</para>
///
/// <para><b>Given up</b> (W2d-7): an institution with no Friday window cannot record a recurring clock-time custom;
/// it uses the hours part or single dates. An employee on an agreement that has no local profile in the organisation,
/// under a custom that names no agreement, is not seen here and stays with payroll's refusal.</para>
/// </summary>
internal static class ClockTimeCustomWindows
{
    private const string FromTimePart = "FROM_TIME";

    private static readonly DayOfWeek[] Weekdays =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    /// <summary>True for the clock-time part, of either kind.</summary>
    public static bool IsClockTime(string? part) => string.Equals(part, FromTimePart, StringComparison.Ordinal);

    /// <summary>
    /// Direction 1: true when every profile of the scope that a day of <paramref name="custom"/> (its days from
    /// <see cref="CustomaryDayReach.From"/>, the custom's start) reads has the window of every weekday the day needs,
    /// and every agreement of the scope has a profile in force on each such day. <paramref name="profiles"/> are the
    /// organisation's profiles for the custom's agreement, or for every agreement, in force on or after its start
    /// (<see cref="LocalAgreementProfileRepository.GetInForceFromAsync"/>). Pure.
    /// </summary>
    public static bool ProfilesHaveEveryWindow(CustomaryDayReach custom, IReadOnlyList<LocalAgreementProfile> profiles)
    {
        ArgumentNullException.ThrowIfNull(custom);
        ArgumentNullException.ThrowIfNull(profiles);

        string[] agreements = custom.AgreementCode is { } code
            ? [code]
            : profiles.Select(p => p.AgreementCode).Distinct(StringComparer.Ordinal).ToArray();
        // After the last profile boundary every later day reads the same profiles (Days stops there).
        var horizon = profiles.Count == 0
            ? custom.From
            : profiles.Max(p => p.EffectiveTo is { } to && to > p.EffectiveFrom ? to : p.EffectiveFrom);

        foreach (var day in Days(custom, horizon))
        {
            if (agreements.Length == 0)
                return false; // no profile is no window
            var okVersion = OkVersionResolver.ResolveVersion(day);
            foreach (var agreementCode in agreements)
            {
                var profile = profiles.FirstOrDefault(p =>
                    string.Equals(p.AgreementCode, agreementCode, StringComparison.Ordinal)
                    && string.Equals(p.OkVersion, okVersion, StringComparison.Ordinal)
                    && p.EffectiveFrom <= day && (p.EffectiveTo is not { } end || day < end));
                if (profile is null || WeekdaysOf(custom, day).Any(weekday => !HasWindow(profile, weekday)))
                    return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Direction 2: the weekdays a profile of <paramref name="agreementCode"/> at <paramref name="okVersion"/> in force
    /// from <paramref name="from"/>, open-ended, must have a window on, for the organisation's
    /// <paramref name="customs"/>: those of every ACTIVE clock-time custom for that agreement or for every agreement
    /// that has a day on or after <paramref name="from"/> at that OK version. Empty when none needs one. Pure.
    /// </summary>
    public static IReadOnlyList<DayOfWeek> WeekdaysNeeded(
        IEnumerable<CustomaryDayRow> customs, string agreementCode, string okVersion, DateOnly from)
    {
        ArgumentNullException.ThrowIfNull(customs);
        var needed = new SortedSet<DayOfWeek>();
        foreach (var row in customs)
        {
            if (!IsClockTime(row.Part)
                || string.Equals(row.Status, "VOIDED", StringComparison.Ordinal)
                || (row.AgreementCode is not null && !string.Equals(row.AgreementCode, agreementCode, StringComparison.Ordinal)))
                continue;

            var start = from > row.ValidFrom ? from : row.ValidFrom;
            var custom = new CustomaryDayReach(
                row.OrgId, row.AgreementCode, row.SingleDate, row.RecurringMonth, row.RecurringDay, start, row.ValidTo);
            foreach (var day in Days(custom, horizon: start))
            {
                if (!string.Equals(OkVersionResolver.ResolveVersion(day), okVersion, StringComparison.Ordinal))
                    continue;
                needed.UnionWith(WeekdaysOf(custom, day));
                break;
            }
        }
        return needed.ToList();
    }

    /// <summary>True when <paramref name="profile"/> has a window on <paramref name="weekday"/> that
    /// <see cref="CustomaryDayHours.ForDay"/> prices from: both times set, on whole minutes, the end after the start
    /// (<c>ConfigResolutionService</c> keeps a weekday's window when both times are set).</summary>
    public static bool HasWindow(LocalAgreementProfile profile, DayOfWeek weekday)
    {
        var (start, end) = weekday switch
        {
            DayOfWeek.Monday => (profile.OfficeHoursMonStart, profile.OfficeHoursMonEnd),
            DayOfWeek.Tuesday => (profile.OfficeHoursTueStart, profile.OfficeHoursTueEnd),
            DayOfWeek.Wednesday => (profile.OfficeHoursWedStart, profile.OfficeHoursWedEnd),
            DayOfWeek.Thursday => (profile.OfficeHoursThuStart, profile.OfficeHoursThuEnd),
            DayOfWeek.Friday => (profile.OfficeHoursFriStart, profile.OfficeHoursFriEnd),
            _ => ((TimeOnly?)null, (TimeOnly?)null),
        };
        return start is { } s && end is { } e
            && s.Ticks % TimeSpan.TicksPerMinute == 0 && e.Ticks % TimeSpan.TicksPerMinute == 0
            && e > s;
    }

    /// <summary>The profile member that holds <paramref name="weekday"/>'s window start, the field a refusal names
    /// (the profile PUT's request carries the same names).</summary>
    public static string WindowStartField(DayOfWeek weekday) => weekday switch
    {
        DayOfWeek.Monday => nameof(LocalAgreementProfile.OfficeHoursMonStart),
        DayOfWeek.Tuesday => nameof(LocalAgreementProfile.OfficeHoursTueStart),
        DayOfWeek.Wednesday => nameof(LocalAgreementProfile.OfficeHoursWedStart),
        DayOfWeek.Thursday => nameof(LocalAgreementProfile.OfficeHoursThuStart),
        DayOfWeek.Friday => nameof(LocalAgreementProfile.OfficeHoursFriStart),
        _ => throw new ArgumentOutOfRangeException(nameof(weekday), weekday, "A weekend day has no office-hours window."),
    };

    /// <summary>
    /// The custom's days in <c>[From, ToExclusive)</c> that need a window, in date order
    /// (<see cref="BackdateWorklistDerivation.CustomaryDayDays"/>): a single date when it is a working day; every day of
    /// a recurring custom, up to the first one after <paramref name="horizon"/> in the last OK version, after which
    /// every later day is judged alike (the profiles' dates and the OK versions no longer change). A recurring custom
    /// is checked on all five weekdays whatever day it falls on, so its days are not filtered by weekday.
    /// </summary>
    private static IEnumerable<DateOnly> Days(CustomaryDayReach custom, DateOnly horizon)
    {
        var lastVersion = OkVersionResolver.ResolveVersion(DateOnly.MaxValue);
        foreach (var day in BackdateWorklistDerivation.CustomaryDayDays(custom, custom.From, custom.ToExclusive))
        {
            if (custom.SingleDate is not null && !DanishCalendar.IsWorkingDay(day))
                yield break;
            yield return day;
            if (day > horizon && string.Equals(OkVersionResolver.ResolveVersion(day), lastVersion, StringComparison.Ordinal))
                yield break;
        }
    }

    private static IEnumerable<DayOfWeek> WeekdaysOf(CustomaryDayReach custom, DateOnly day) =>
        custom.SingleDate is not null ? [day.DayOfWeek] : Weekdays;
}
