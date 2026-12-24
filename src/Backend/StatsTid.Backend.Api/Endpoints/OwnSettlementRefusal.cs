using StatsTid.Auth;
using StatsTid.Backend.Api.Endpoints.Helpers;

namespace StatsTid.Backend.Api.Endpoints;

/// <summary>
/// SEC-065 (RES-003) — nobody handles their own vacation settlement: a second administrator does it,
/// whatever the actor's role. Shared by the five doors (decision, transfer agreement, reconciliation,
/// payout request, reversal), so the rule, the body and the WARNING are one. Each door calls it right
/// after its access check, so a departed person gets that check's sentence, and before body and
/// headers. The answer carries no date and no amount (ADR-040 D7).
/// </summary>
internal static class OwnSettlementRefusal
{
    /// <summary>The clause name the refusal's WARNING carries.</summary>
    internal const string ClauseName = "own-settlement";

    internal const string Reason =
        "Own vacation settlement cannot be handled by the person it concerns; a second administrator must do it";

    private const string LogCategory = "StatsTid.Backend.Api.Endpoints.OwnSettlement";

    /// <summary>The 403 when the actor is the settlement's own person, after one WARNING; otherwise null.</summary>
    internal static IResult? RefuseIfOwn(ILoggerFactory loggerFactory, ActorContext actor, string employeeId, string route)
    {
        if (!ApprovalSelfGuard.IsSelf(actor, employeeId))
            return null;

        loggerFactory.CreateLogger(LogCategory).LogWarning(
            "Access denied ({Clause}): Actor={ActorId} Role={ActorRole} Route={Route} CorrelationId={CorrelationId}",
            ClauseName, actor.ActorId, actor.ActorRole, route, actor.CorrelationId);
        return Results.Json(new { error = "Access denied", reason = Reason }, statusCode: 403);
    }
}
