using System.Data;
using StatsTid.Auth;
using StatsTid.Backend.Api.Contracts;
using StatsTid.Backend.Api.Endpoints.Helpers;
using StatsTid.Backend.Api.Services;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.Infrastructure.Security;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Backend.Api.Endpoints;

/// <summary>
/// Vacation days owed from a finished vacation year: HR's list of the cases, and the decision on one of them.
/// StatsTid records what HR decided; it moves no days and deducts no pay (ADR-033 D6).
/// <para>HR's reason stays in the decision's own tables: never in the event, the log or an error.</para>
/// </summary>
public static class VacationDebtEndpoints
{
    private const string DecisionRoute = "PUT /api/vacation-debts/{employeeId}/{entitlementYear}/decision";

    /// <summary>As the other reasons HR and leaders write.</summary>
    private const int MaxReasonLength = 1000;

    public static WebApplication MapVacationDebtEndpoints(this WebApplication app)
    {
        // GET /api/hr/follow-up/vacation-debts: the cases in the organisations where the caller is HR.
        //   200 · 403 no organisation where the caller is HR.
        app.MapGet("/api/hr/follow-up/vacation-debts", async (
            VacationDebtReader debtReader,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            var accessibleOrgIds = await scopeValidator.GetAccessibleOrgsAsync(actor, StatsTidRoles.LocalHR, ct);
            // A 403, not an empty list: a scope problem must not look like "nothing to do".
            if (accessibleOrgIds is { Count: 0 })
                return Results.Json(new { error = "Access denied", reason = "No HR-level organisation scope" }, statusCode: 403);

            var list = await debtReader.ReadListAsync(accessibleOrgIds, ct: ct);
            return Results.Ok(new VacationDebtListResponse(
                Items: list.Cases.Select(c => ToItem(c, actor)).ToList(),
                CannotCompute: list.CannotCompute
                    .Select(c => new VacationDebtCannotComputeItem(c.EmployeeId, c.EmployeeName, c.EntitlementYear, ToMissing(c.Missing)))
                    .ToList()));
        }).RequireAuthorization("HROrAbove")
        .Produces<VacationDebtListResponse>(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status403Forbidden);

        // PUT /api/vacation-debts/{employeeId}/{entitlementYear}/decision: record or change the decision.
        //   If-None-Match: * the first time, else If-Match: "<version>". Refusals, in the order they are checked:
        //   400 a member of the body is missing (the binder)
        //   403 outside the caller's HR scope (leavers are inside it), or one's own case
        //   428 the version header missing, both, or malformed
        //   422 an unknown cause or outcome, or a blank or too long reason
        //   404 the person is gone · 409 the person has changed organisation (SEC-062)
        //   412 another version, or a decision exists already
        //   422 the year has not ended, there is no case, or the year cannot be worked out
        //   409 code NUMBERS_CHANGED, with the new daysOwed: one of the three numbers is another now
        //   422 the outcome does not fit the debt, or a withdrawal has no standing claim or another cause than it
        //   409 code SETTLEMENT_WAIVED: "claimed" while the settlement of the leaving year stands as waived
        //   200 the new decision, its version as ETag.
        app.MapPut("/api/vacation-debts/{employeeId}/{entitlementYear:int}/decision", async (
            string employeeId,
            int entitlementYear,
            DecideVacationDebtRequest request,
            VacationDebtReader debtReader,
            VacationDebtDecisionRepository decisionRepo,
            VacationSettlementRepository settlementRepo,
            UserRepository userRepo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<VacationDebtDecided> auditMapper,
            AuditProjectionRepository auditRepo,
            OrgScopeValidator scopeValidator,
            TimeProvider timeProvider,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // Terminated-inclusive: a leaver's debt is decided too. The LocalHR floor keeps a leader's scope out.
            var (allowed, reason, authorisedOrgId) = await scopeValidator.ValidateEmployeeAccessIncludingTerminatedWithOrgAsync(
                actor, employeeId, StatsTidRoles.LocalHR, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            if (OwnSettlementRefusal.RefuseIfOwn(loggerFactory, actor, employeeId, DecisionRoute) is { } ownRefusal)
                return ownRefusal;

            if (!EtagHeaderHelper.TryParseIfMatchOrIfNoneMatchStar(context.Request, out var expectedVersion, out var headerError))
                return Results.Json(new { error = headerError }, statusCode: 428);

            if (request.Cause is not ("AGREED_ADVANCE" or "ERROR_OR_CORRECTION"))
                return Results.UnprocessableEntity(new { error = "cause must be 'AGREED_ADVANCE' or 'ERROR_OR_CORRECTION'." });
            if (request.Outcome is not (VacationDebt.Claimed or VacationDebt.GivenUp or VacationDebt.Withdrawn))
                return Results.UnprocessableEntity(new { error = "outcome must be 'CLAIMED', 'GIVEN_UP' or 'WITHDRAWN'." });
            if (string.IsNullOrWhiteSpace(request.Reason))
                return Results.UnprocessableEntity(new { error = "A reason is required." });
            if (request.Reason.Length > MaxReasonLength)
                return Results.UnprocessableEntity(new { error = $"The reason must be at most {MaxReasonLength} characters." });

            await using var conn = connectionFactory.Create();
            await conn.OpenAsync(ct);
            // ReadCommitted pinned (PAT-015): every read after the lock must see what its last holder committed.
            // A refusal leaves the block without a commit, which rolls back.
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await EmployeeConsumptionLock.AcquireAsync(conn, tx, employeeId, ct);

            // SEC-062: the person must still be in the organisation the scope check authorised.
            var lockedEmployee = await userRepo.GetByIdWithVersionIncludingTerminatedAsync(conn, tx, employeeId, ct);
            if (lockedEmployee is null)
                return Results.NotFound(new { error = "Employee not found" });
            var employeeOrgId = lockedEmployee.Value.User.PrimaryOrgId;
            if (authorisedOrgId is null || !string.Equals(employeeOrgId, authorisedOrgId, StringComparison.Ordinal))
                return await OrganisationDriftGuard.RefuseAsync(tx, loggerFactory, actor, DecisionRoute, ct);

            var stored = await decisionRepo.GetAsync(conn, tx, employeeId, entitlementYear, ct);
            if (stored?.Version != expectedVersion)
                return Results.Json(new
                {
                    error = "The decision has been changed by someone else.",
                    expectedVersion,
                    actualVersion = stored?.Version,
                }, statusCode: 412);

            VacationDebtCase? current;
            try
            {
                current = await debtReader.ReadYearAsync(conn, tx, employeeId, entitlementYear, stored, ct);
            }
            catch (InvalidOperationException ex)
            {
                // The detail names dates, so it goes to the log only (ADR-040 D7).
                loggerFactory.CreateLogger("StatsTid.Backend.Api.Endpoints.VacationDebtEndpoints").LogWarning(ex,
                    "Vacation debt decision refused: the year {EntitlementYear} of {EmployeeId} cannot be worked out.",
                    entitlementYear, employeeId);
                return Results.UnprocessableEntity(new { error = "The vacation year cannot be worked out." });
            }
            if (current is null)
                return Results.UnprocessableEntity(new { error = "No days are owed for this vacation year, or it has not ended." });

            if (request.Earned != current.Earned || request.BroughtIn != current.BroughtIn || request.Taken != current.Taken)
                return Results.Conflict(new
                {
                    error = "The numbers have changed.",
                    code = "NUMBERS_CHANGED",
                    daysOwed = current.DaysOwed,
                });

            // With days owed: claim or give up. With none, a case exists only after a claim, which can be withdrawn.
            var isWithdrawal = request.Outcome == VacationDebt.Withdrawn;
            if (isWithdrawal != (current.DaysOwed == 0m))
                return Results.UnprocessableEntity(new { error = "The outcome does not fit the days owed.", daysOwed = current.DaysOwed });

            if (isWithdrawal && stored?.Outcome != VacationDebt.Claimed)
                return Results.UnprocessableEntity(new { error = "Only a claim that stands can be withdrawn." });
            if (isWithdrawal && request.Cause != stored?.Cause)
                return Results.UnprocessableEntity(new { error = "A withdrawal keeps the cause of the claim." });

            // A claim and a waiver must not stand for the same days.
            if (request.Outcome == VacationDebt.Claimed
                && await settlementRepo.GetActiveAsync(conn, tx, employeeId, "VACATION", entitlementYear, ct)
                    is { Trigger: "TERMINATION", ReviewDisposition: "WAIVED" })
                return Results.Conflict(new
                {
                    error = "The claim was already waived in the termination settlement.",
                    code = "SETTLEMENT_WAIVED",
                });

            var actorId = actor.ActorId ?? "unknown";
            var actorRole = actor.ActorRole ?? "unknown";
            var decidedAt = timeProvider.GetUtcNow();
            var next = new VacationDebtDecisionRow
            {
                EmployeeId = employeeId,
                EntitlementYear = entitlementYear,
                Cause = request.Cause,
                Outcome = request.Outcome,
                Reason = request.Reason,
                Earned = current.Earned,
                BroughtIn = current.BroughtIn,
                Taken = current.Taken,
                DecidedBy = actorId,
                DecidedAt = decidedAt,
            };
            var written = stored is null
                ? await decisionRepo.InsertAsync(conn, tx, next, actorRole, ct)
                : await decisionRepo.UpdateAsync(conn, tx, stored, next, actorRole, ct)
                    ?? throw new InvalidOperationException("The decision changed while the person's lock was held.");

            var decided = new VacationDebtDecided
            {
                EmployeeId = employeeId,
                EntitlementYear = entitlementYear,
                Cause = written.Cause,
                Outcome = written.Outcome,
                DaysOwed = current.DaysOwed,
                ActorId = actorId,
                ActorRole = actorRole,
                CorrelationId = actor.CorrelationId,
                OccurredAt = decidedAt.UtcDateTime,
            };
            var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"employee-{employeeId}", decided, ct);
            var auditContext = new AuditProjectionContext(
                ActorId: actorId,
                ActorPrimaryOrgId: actor.OrgId,
                CorrelationId: decided.CorrelationId,
                OccurredAt: decidedAt,
                ResolvedTargetOrgId: employeeOrgId);
            await auditRepo.InsertAsync(
                conn, tx, decided.EventId, outboxId, decided.EventType, auditMapper.Map(decided, auditContext), auditContext, ct);
            await tx.CommitAsync(ct);

            context.Response.Headers.ETag = $"\"{written.Version}\"";
            return Results.Ok(ToDecision(written, written.Reason));
        }).RequireAuthorization("HROrAbove")
        .Produces<VacationDebtDecisionResponse>(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status403Forbidden)
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status409Conflict)
        .Produces(StatusCodes.Status412PreconditionFailed)
        .Produces(StatusCodes.Status422UnprocessableEntity)
        .Produces(StatusCodes.Status428PreconditionRequired);

        return app;
    }

    private static VacationDebtItem ToItem(VacationDebtCase found, ActorContext reader) =>
        new(
            EmployeeId: found.EmployeeId,
            EmployeeName: found.EmployeeName,
            EntitlementYear: found.EntitlementYear,
            State: found.State,
            DaysOwed: found.DaysOwed,
            Earned: found.Earned,
            BroughtIn: found.BroughtIn,
            Taken: found.Taken,
            DaysMovedOn: found.DaysMovedOn,
            DaysPaidOut: found.DaysPaidOut,
            AgeDays: found.AgeDays,
            HasLeft: found.HasLeft,
            Corrections: found.Corrections
                .Select(c => new VacationDebtCorrection(c.IsHireDate ? "HIRE_DATE" : "DAYS_RECALCULATED", c.On))
                .ToList(),
            // Nobody reads the reason about themselves.
            Decision: found.Decision is { } decision
                ? ToDecision(decision, ApprovalSelfGuard.IsSelf(reader, found.EmployeeId) ? null : decision.Reason)
                : null);

    private static VacationDebtDecisionResponse ToDecision(VacationDebtDecisionRow row, string? reason) =>
        new(row.Cause, row.Outcome, reason, VacationDebt.DaysOwed(row.Earned, row.BroughtIn, row.Taken), row.Version);

    private static string ToMissing(VacationYearInput? missing) => missing switch
    {
        VacationYearInput.Agreement => "AGREEMENT",
        VacationYearInput.Profile => "PROFILE",
        VacationYearInput.VacationRules => "VACATION_RULES",
        _ => "OTHER",
    };
}
