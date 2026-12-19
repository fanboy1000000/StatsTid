using System.Text.Json;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Serialization;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Infrastructure.AuditMappers;

/// <summary>
/// S90 / TASK-9001 (ADR-034) — cross-process audit projection for
/// <see cref="PayrollExportGenerated"/>, the per-(employee, year, month)
/// payroll-export lock fact. Lives in Infrastructure (not Backend.Api) because
/// the event is emitted from the Payroll process (TASK-9002), mirroring
/// <see cref="RetroactiveCorrectionRequestedAuditMapper"/>. TENANT_TARGETED,
/// target resource = the employee; the endpoint pre-resolves the target org
/// (<c>employee → users.primary_org_id</c>) into the context.
/// </summary>
public sealed class PayrollExportGeneratedAuditMapper : IAuditProjectionMapper<PayrollExportGenerated>
{
    public AuditProjectionRowData Map(PayrollExportGenerated @event, AuditProjectionContext context)
    {
        var details = new
        {
            action = "PAYROLL_EXPORTED",
            employeeId = @event.EmployeeId,
            year = @event.Year,
            month = @event.Month,
            exportId = @event.ExportId,
            contentHash = @event.ContentHash,
            exportedAt = @event.ExportedAt,
            periodId = @event.PeriodId,
            // S146 TASK-14605 (C1, AC-C7): the month's recorded flex balances — what it opened and closed at and
            // where the opening came from. Null on an untracked export (a month before the ledger start, S147
            // TASK-14715), on events the retired raw routes wrote, and on every pre-S146 event, and then omitted
            // (AuditMapperJsonOptions writes no nulls), so those details are byte-identical to before.
            openingFlexBalance = @event.OpeningFlexBalance,
            closingFlexBalance = @event.ClosingFlexBalance,
            flexProvenance = @event.FlexProvenance,
            // S146 Step 7a (R-54; TASK-14610): the manifest of the calculation whose figures this export stores, so a
            // record with no lines (the employed zero-line month) still names it. Null on events the retired raw routes
            // wrote and on every pre-fix event, and then omitted like the flex keys above. Appended LAST so every existing golden is unchanged.
            manifestId = @event.ManifestId,
            // S150 R-5a-1 (QUAL-284, NR-1): the absences the month counted for less than their stored hours, each with
            // its date, code, stored hours and hours credited, so the audit row names which absence was cut. Absent when
            // the event carries none (no clip, and every event before S150), never an empty array; appended last.
            clippedAbsences = @event.ClippedAbsences is { Count: > 0 } clipped ? clipped : null,
            // ADR-043 D6 (DV-3, NR-1; R-D52 Q4): the month's flex outcome the record stores (the cap state and removed
            // hours, the last exit and the exit sums, the minus-cap breach, the daily-cap excess, the membership
            // stretches) and the dated exit list, each exit with its date, kind and signed balance. Each key is absent
            // when the event carries none (no flex settled, no exit, not measured, and every event before S150), never
            // an empty array; appended last, so earlier details are byte-identical.
            capState = @event.CapState,
            capRemovedHours = @event.CapRemovedHours,
            exits = @event.Exits is { Count: > 0 } exitList ? exitList : null,
            lastExitKind = @event.LastExitKind,
            lastExitDate = @event.LastExitDate,
            exitForfeitedHours = @event.ExitForfeitedHours,
            exitDeficitHours = @event.ExitDeficitHours,
            minusCapBreachHours = @event.MinusCapBreachHours,
            dailyCapExcessHours = @event.DailyCapExcessHours,
            flexMembershipStretches = @event.FlexMembershipStretches,
        };
        return new AuditProjectionRowData(
            VisibilityScope: AuditVisibilityScope.TenantTargeted,
            TargetOrgId: context.ResolvedTargetOrgId,
            TargetResourceId: @event.EmployeeId,
            DetailsJson: JsonSerializer.Serialize(details, AuditMapperJsonOptions.Default));
    }
}
