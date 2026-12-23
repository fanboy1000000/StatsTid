using StatsTid.Auth;
using StatsTid.Backend.Api.Contracts;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Security;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Backend.Api.Endpoints;

/// <summary>
/// HR's list of what payroll has not received. Read-only, with no "send now": payroll itself keeps sending a
/// message until it is received, and tries a payout until it gives up. HR sees its own organisations; a
/// GlobalAdmin sees everyone, with payroll's raw error.
/// </summary>
public static class HrFollowUpPayrollEndpoints
{
    public static WebApplication MapHrFollowUpPayrollEndpoints(this WebApplication app)
    {
        app.MapGet("/api/hr/follow-up/payroll-undelivered", async (
            bool? summary,
            HrFollowUpPayrollReadRepository followUpRepo,
            OrgScopeValidator scopeValidator,
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            var accessibleOrgIds = await scopeValidator.GetAccessibleOrgsAsync(actor, StatsTidRoles.LocalHR, ct);
            // A 403, not an empty list: a scope problem must not look like "nothing to do".
            if (accessibleOrgIds is { Count: 0 })
                return Results.Json(new { error = "Access denied", reason = "No HR-level organisation scope" }, statusCode: 403);

            var today = CopenhagenBusinessDate.Today(timeProvider);
            var rows = await followUpRepo.GetUndeliveredAsync(accessibleOrgIds, ct);

            return Results.Ok(new HrPayrollUndeliveredResponse(
                Today: today,
                Count: rows.Count,
                OldestAnchor: rows.Count == 0 ? null : CopenhagenBusinessDate.FromInstant(rows[0].WaitingSince),
                Items: (summary ?? false) ? null : rows.Select(row => ToItem(row, today)).ToList()));
        }).RequireAuthorization("HROrAbove")
        .Produces<HrPayrollUndeliveredResponse>(StatusCodes.Status200OK);

        return app;
    }

    private static HrPayrollUndeliveredItem ToItem(HrPayrollUndeliveredRow row, DateOnly today) =>
        new(
            Kind: row.Kind,
            EmployeeId: row.EmployeeId,
            DisplayName: row.DisplayName,
            OrgId: row.OrgId,
            Year: row.Year,
            Month: row.Month,
            EntitlementType: row.EntitlementType,
            EntitlementYear: row.EntitlementYear,
            WaitingSince: row.WaitingSince,
            // A row can be stamped just after "today" was read.
            DaysWaiting: Math.Max(0, today.DayNumber - CopenhagenBusinessDate.FromInstant(row.WaitingSince).DayNumber),
            Attempts: row.Attempts,
            Reason: row.Reason,
            MissingPayCode: row.MissingPayCode,
            ErrorDetail: row.ErrorDetail);
}
