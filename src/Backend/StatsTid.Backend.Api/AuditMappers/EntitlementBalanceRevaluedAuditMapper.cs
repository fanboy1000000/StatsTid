using System.Text.Json;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Serialization;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Backend.Api.AuditMappers;

/// <summary>
/// S66 / TASK-6604 (ADR-032 D4). <see cref="IAuditProjectionMapper{TEvent}"/> for
/// <see cref="EntitlementBalanceRevalued"/> — the re-derived quota-use balance event (one per affected
/// (entitlementType, entitlementYear) group), emitted by the writer named in
/// <see cref="EntitlementBalanceRevalued.TriggerKind"/>: the EmployeeProfile PUT, the Skema save, the user
/// edit, the agreement-code PUT, the agreement-config publish, the local profile, the four position-override
/// writes, and the settlement reversal (S150 P-4, O-1).
/// TENANT_TARGETED; target_org_id = <c>context.ResolvedTargetOrgId</c> (the employee's primary org,
/// resolved by the writer before the mapper runs); target_resource_id = employee_id. The details
/// capture the outcome: entitlement type/year, the aggregate used-delta, the affected-absence count,
/// the per-absence replacement set, the triggering event id (audit lineage back to the change; the
/// <c>triggeringProfileEventId</c> label keeps its name), and since S150 (R21) the trigger kind and, for a
/// settled holiday year's rewrite (owner Q3 = A) and the settlement reversal's release of the pending
/// figure, the withheld use and the pending figure after — both null in an open year and on events stored
/// before S150.
/// </summary>
public sealed class EntitlementBalanceRevaluedAuditMapper : IAuditProjectionMapper<EntitlementBalanceRevalued>
{
    public AuditProjectionRowData Map(EntitlementBalanceRevalued @event, AuditProjectionContext context)
    {
        // Null-tolerant per the mapper-family convention: the catalog visibility test
        // instantiates events via Activator.CreateInstance, which bypasses `required`
        // init — Replacements arrives null there (never in production emission). TriggerKind
        // reads PROFILE_CHANGE by the event's own default; the two settled-year members are null
        // outside a settled year's rewrite.
        var replacements = @event.Replacements ?? Array.Empty<AbsenceFeriedageReplacement>();
        var details = new
        {
            employeeId = @event.EmployeeId,
            entitlementType = @event.EntitlementType,
            entitlementYear = @event.EntitlementYear,
            usedDelta = @event.UsedDelta,
            affectedAbsenceCount = replacements.Count,
            replacements,
            triggeringProfileEventId = @event.TriggeringProfileEventId,
            triggerKind = @event.TriggerKind,
            withheldUsedDelta = @event.WithheldUsedDelta,
            pendingUsedDeltaAfter = @event.PendingUsedDeltaAfter,
        };
        return new AuditProjectionRowData(
            VisibilityScope: AuditVisibilityScope.TenantTargeted,
            TargetOrgId: context.ResolvedTargetOrgId,
            TargetResourceId: @event.EmployeeId,
            DetailsJson: JsonSerializer.Serialize(details, AuditMapperJsonOptions.Default));
    }
}
