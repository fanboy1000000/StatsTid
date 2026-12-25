using StatsTid.Backend.Api.Endpoints;

namespace StatsTid.Backend.Api;

/// <summary>
/// S111 / TASK-11101 — the SINGLE source of truth for the Backend.Api endpoint surface. Invoked by
/// BOTH the normal host path (after the middleware, before <c>app.Run()</c>) AND the <c>--openapi</c>
/// doc-only entrypoint (before the seeders, no DB). Sharing ONE mapping routine is load-bearing: it
/// guarantees the generated OpenAPI spec reflects the EXACT runtime endpoint set, so the committed
/// <c>openapi.json</c> can never lie about which endpoints exist (a divergence would defeat both the
/// spec≡runtime gate and the convention gate).
/// </summary>
public static class ApiEndpoints
{
    public static void MapAll(WebApplication app, bool useDbAuth)
    {
        // ── Health ──
        app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "backend-api" })).AllowAnonymous(); // containers probe it without a token

        // ── Endpoint Groups ──
        app.MapAuthEndpoints(useDbAuth);
        app.MapTimeEndpoints();
        app.MapAdminEndpoints();
        app.MapUnitEndpoints(); // S104 ADR-038 D3 — units CRUD + leader designate/remove + same-Org person unit-assign
        app.MapApprovalEndpoints();
        app.MapConfigEndpoints();
        app.MapCustomaryDayEndpoints();
        app.MapSkemaEndpoints();
        app.MapProjectEndpoints();
        app.MapAgreementConfigEndpoints();
        app.MapPositionOverrideEndpoints();
        app.MapWageTypeMappingEndpoints();
        app.MapEntitlementConfigEndpoints();
        app.MapAgreementEntitlementEndpoints();
        app.MapEmployeeProfileEndpoints();
        app.MapEntitlementEligibilityEndpoints(); // S59 / TASK-5906 — CHILD_SICK eligibility + DOB (HR-only)
        app.MapEmployeeHrFactsEndpoints(); // S148 C-11 — the overtime regime and flex membership, dated (HR-only)
        app.MapFlexCapExceptionEndpoints(); // ADR-043 D6 / HRP-029 — a manager's flex-cap exception, one person and one month (LeaderOrAbove; the approve route's authority)
        app.MapEmploymentDateEndpoints(); // S60 / TASK-6006 — employment_start_date set/read (HR-only)
        app.MapBackdateWorklistEndpoints(); // S138 / TASK-13803 — HR backdate diagnostic worklist (ADR-040 D8, Increment 3; HR-only)
        app.MapHrFollowUpApprovalEndpoints(); // S140 / TASK-14004 — HR follow-up approval/lifecycle/org reads (HRP-011/012/013/014/015/022; HR-only, read-only)
        app.MapEmploymentHistoryEndpoints(); // S141 / TASK-14113 — employee dated history ordered by EFFECTIVE date (ADR-040 D8 / refinement C2; HR-only, read-only)
        app.MapBalanceEndpoints();
        app.MapComplianceEndpoints();
        app.MapOvertimeEndpoints();
        app.MapAuditEndpoints();
        app.MapReportingLineEndpoints();
        app.MapHrFollowUpSettlementEndpoints(); // S140 / TASK-14003 — HR follow-up settlement-family reads (HRP-005/005b/007/010; read-only)
        app.MapHrFollowUpPayrollEndpoints(); // HR follow-up: what payroll has not received (ADR-034 D4; HROrAbove, read-only)
        app.MapVacationDebtEndpoints(); // vacation days owed from a finished vacation year: HR's list and the decision (HROrAbove)
        app.MapVacationSettlementEndpoints(); // S68 ADR-033 slice 1a — §21 agreement + D10 resolve + §24 payout-pending
        app.MapTerminationPayoutRequestEndpoints(); // S71 / TASK-7102 — the §26 anmodning record + event (ADR-033 slice 3b, SPRINT-71 R6)
        app.MapSettlementReversalEndpoints();       // S71 / TASK-7102 — operator-authorized settlement reversal (ADR-033 D4/D5, SPRINT-71 R4)
        app.MapCalendarEndpoints(); // S143 / TASK-14300 — GET /api/calendar/today: the server's Copenhagen day + the seconds to its rollover (ADR-041; the FE app-shell bootstrap read, owner ruling OQ-1a/1b/1d)
    }
}
