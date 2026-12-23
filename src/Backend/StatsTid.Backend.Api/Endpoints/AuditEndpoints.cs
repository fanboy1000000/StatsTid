using System.Globalization;
using StatsTid.Auth;
using StatsTid.Backend.Api.Contracts;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Security;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Backend.Api.Endpoints;

public static class AuditEndpointsExtension
{
    // The accepted days, both included. The limit also keeps "the day after" within what DateOnly
    // can hold.
    private static readonly DateOnly FirstDay = new(2000, 1, 1);
    private static readonly DateOnly LastDay = new(2100, 12, 31);

    public static void MapAuditEndpoints(this WebApplication app)
    {
        app.MapGet("/api/admin/audit", async (
            AuditProjectionRepository auditRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            string? eventTypes,
            string? targetOrgId,
            string? actorId,
            string? from,
            string? to,
            int page = 1,
            int pageSize = 50,
            CancellationToken ct = default) =>
        {
            var actor = context.GetActorContext();
            // S76 / TASK-7600 B1 (completeness-sweep find): HROrAbove read → LocalHR floor on
            // the accessible-org union. Pre-fix a mixed-role actor (HR@A + Leader@B) had B's
            // subtree unioned in via the non-admin Leader scope, leaking B's audit rows into
            // the result — the same picker-leak class the original 7600 closed on person-search.
            var accessibleOrgIds = await scopeValidator.GetAccessibleOrgsAsync(actor, StatsTidRoles.LocalHR, ct);

            if (accessibleOrgIds is { Count: 0 })
                return Results.Forbid();

            // After the access check: a caller without access gets 403 whatever the dates look like.
            if (!TryReadDay(from, out var fromDay) || !TryReadDay(to, out var toDay))
                return Results.BadRequest(new { error = "Datoen kan ikke læses. Den skal skrives som åååå-mm-dd, for eksempel 2026-12-31." });
            if (IsOutsideAcceptedDays(fromDay) || IsOutsideAcceptedDays(toDay))
                return Results.BadRequest(new { error = "Datoen skal ligge fra 2000-01-01 til 2100-12-31." });
            if (fromDay > toDay)
                return Results.BadRequest(new { error = "Fra-datoen må ikke ligge efter til-datoen." });

            var filter = new AuditQueryFilter(
                EventTypes: string.IsNullOrWhiteSpace(eventTypes) ? null : eventTypes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                TargetOrgId: targetOrgId,
                ActorId: actorId,
                OccurredAtFrom: fromDay is { } first ? CopenhagenBusinessDate.StartOfDayUtc(first) : null,
                OccurredAtToExclusive: toDay is { } last ? CopenhagenBusinessDate.StartOfDayUtc(last.AddDays(1)) : null);

            var (rows, totalCount) = await auditRepo.QueryByOrgScopeAsync(accessibleOrgIds, filter, page, pageSize, ct);

            // S115 / TASK-11501 — named records (BYTE-IDENTICAL wire JSON). `details` stays the
            // RAW JSONB text as a plain string passthrough (NO reshaping — the caller
            // deserializes per the audit-projection catalog).
            return Results.Ok(new AuditLogResponse(
                Rows: rows.Select(r => new AuditLogRow(
                    ProjectionId: r.ProjectionId,
                    EventId: r.EventId,
                    EventType: r.EventType,
                    VisibilityScope: r.VisibilityScope,
                    TargetOrgId: r.TargetOrgId,
                    TargetResourceId: r.TargetResourceId,
                    ActorId: r.ActorId,
                    ActorPrimaryOrgId: r.ActorPrimaryOrgId,
                    OccurredAt: r.OccurredAt,
                    CorrelationId: r.CorrelationId,
                    Details: r.DetailsJson,
                    ProjectedAt: r.ProjectedAt)).ToList(),
                TotalCount: totalCount,
                Page: page,
                PageSize: pageSize));
        }).RequireAuthorization("HROrAbove")
        .Produces<AuditLogResponse>(StatusCodes.Status200OK); // S115 / TASK-11501
    }

    /// <summary>Reads an optional <c>yyyy-MM-dd</c> day. Absent means no bound; anything else that
    /// is not a day in that form, an empty value included, is refused.</summary>
    private static bool TryReadDay(string? raw, out DateOnly? day)
    {
        day = null;
        if (raw is null)
            return true;
        if (!DateOnly.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            return false;
        day = parsed;
        return true;
    }

    private static bool IsOutsideAcceptedDays(DateOnly? day) => day < FirstDay || day > LastDay;
}
