using StatsTid.Auth;
using StatsTid.Backend.Api.Contracts;
using StatsTid.Infrastructure.Security;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Backend.Api.Endpoints;

/// <summary>
/// Vacation days owed from a finished vacation year: HR's list of the cases, and the decision on one of them.
/// StatsTid records what HR decided; it moves no days and deducts no pay (ADR-033 D6).
/// </summary>
public static class VacationDebtEndpoints
{
    private const string DecisionRoute = "PUT /api/vacation-debts/{employeeId}/{entitlementYear}/decision";

    public static WebApplication MapVacationDebtEndpoints(this WebApplication app)
    {
        // GET /api/hr/follow-up/vacation-debts: the cases in the organisations where the caller is HR.
        //   200 · 403 no organisation where the caller is HR.
        app.MapGet("/api/hr/follow-up/vacation-debts", async (
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            var accessibleOrgIds = await scopeValidator.GetAccessibleOrgsAsync(actor, StatsTidRoles.LocalHR, ct);
            // A 403, not an empty list: a scope problem must not look like "nothing to do".
            if (accessibleOrgIds is { Count: 0 })
                return Results.Json(new { error = "Access denied", reason = "No HR-level organisation scope" }, statusCode: 403);

            // The contract only: no case is looked up yet.
            return Results.Ok(new VacationDebtListResponse(Items: [], CannotCompute: []));
        }).RequireAuthorization("HROrAbove")
        .Produces<VacationDebtListResponse>(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status403Forbidden);

        // PUT /api/vacation-debts/{employeeId}/{entitlementYear}/decision: record or change the decision.
        //   If-None-Match: * the first time, else If-Match: "<version>". Refusals, in the order they are checked:
        //   403 outside the caller's HR scope (leavers are inside it), or one's own case
        //   428 the version header missing, both, or malformed
        //   422 an unknown cause or outcome, or a blank reason
        //   404 the person is gone · 409 the person has changed organisation (SEC-062)
        //   412 another version, or a decision exists already
        //   422 the year has not ended, there is no case, or the year cannot be worked out
        //   409 code NUMBERS_CHANGED, with the new daysOwed: one of the three numbers is another now
        //   422 the outcome does not fit the debt
        //   409 code SETTLEMENT_WAIVED: "claimed" while the settlement of the leaving year stands as waived
        //   200 the new decision, its version as ETag.
        app.MapPut("/api/vacation-debts/{employeeId}/{entitlementYear:int}/decision", async (
            string employeeId,
            int entitlementYear,
            DecideVacationDebtRequest request,
            OrgScopeValidator scopeValidator,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // Terminated-inclusive: a leaver's debt is decided too. The LocalHR floor keeps a leader's scope out.
            var (allowed, reason) = await scopeValidator.ValidateEmployeeAccessIncludingTerminatedAsync(
                actor, employeeId, StatsTidRoles.LocalHR, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            if (OwnSettlementRefusal.RefuseIfOwn(loggerFactory, actor, employeeId, DecisionRoute) is { } ownRefusal)
                return ownRefusal;

            // The contract only: nothing is checked further or stored yet.
            return Results.Json(new { error = "Not implemented" }, statusCode: StatusCodes.Status501NotImplemented);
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
}
