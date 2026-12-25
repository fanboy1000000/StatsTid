using System.Text.Json;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Serialization;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Infrastructure.AuditMappers;

/// <summary>
/// TASK-15706. Audit-page row for <see cref="VacationDebtDecided"/>: TENANT_TARGETED (ADR-025 D3, personal
/// data), the target organisation is the employee's, resolved by the caller (ADR-026 D2; no I/O here).
/// The details carry what the event carries, so HR's reason is not on the audit page.
///
/// <para>
/// Tolerates null in the <c>required</c> members: the catalogue tests build events with
/// <c>Activator.CreateInstance</c>, which skips them.
/// </para>
/// </summary>
public sealed class VacationDebtDecidedAuditMapper : IAuditProjectionMapper<VacationDebtDecided>
{
    public AuditProjectionRowData Map(VacationDebtDecided @event, AuditProjectionContext context)
    {
        var details = new
        {
            kind = "VacationDebtDecided",
            employeeId = @event.EmployeeId,
            entitlementYear = @event.EntitlementYear,
            cause = @event.Cause,
            outcome = @event.Outcome,
            daysOwed = @event.DaysOwed,
        };
        return new AuditProjectionRowData(
            VisibilityScope: AuditVisibilityScope.TenantTargeted,
            TargetOrgId: context.ResolvedTargetOrgId,
            TargetResourceId: @event.EmployeeId ?? string.Empty,
            DetailsJson: JsonSerializer.Serialize(details, AuditMapperJsonOptions.Default));
    }
}
