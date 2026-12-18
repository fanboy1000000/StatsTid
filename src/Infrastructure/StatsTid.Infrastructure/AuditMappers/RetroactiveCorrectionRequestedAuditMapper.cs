using System.Text.Json;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Serialization;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Infrastructure.AuditMappers;

public sealed class RetroactiveCorrectionRequestedAuditMapper : IAuditProjectionMapper<RetroactiveCorrectionRequested>
{
    public AuditProjectionRowData Map(RetroactiveCorrectionRequested @event, AuditProjectionContext context)
    {
        var details = new
        {
            employeeId = @event.EmployeeId,
            originalPeriodStart = @event.OriginalPeriodStart,
            originalPeriodEnd = @event.OriginalPeriodEnd,
            agreementCode = @event.AgreementCode,
            okVersion = @event.OkVersion,
            reason = @event.Reason,
            correctedByActorId = @event.CorrectedByActorId,
            correctionLineCount = @event.CorrectionLineCount,
            totalDifferenceHours = @event.TotalDifferenceHours,
            manifestId = @event.ManifestId,
            // S145 TASK-14512 — Q7 (b), R37, narrowed to its closing test (S146 R-48; S150 W3-7): the next month's pay
            // period when this correction left that month's opening flex balance stale (the admin must recalculate it
            // too). Null otherwise, and then
            // omitted (AuditMapperJsonOptions writes no nulls), so the details of every correction that
            // names nothing are byte-identical to before.
            nextPeriodToRecalculateStart = @event.NextPeriodToRecalculateStart,
            nextPeriodToRecalculateEnd = @event.NextPeriodToRecalculateEnd,
            // S146 TASK-14605 (C1, AC-C7; ADR-013 item 2): the opening the recalculation used, the month's closing
            // before and after, and the opening's provenance (UNTRACKED when flex is not tracked). Null on every
            // pre-S146 event, and then omitted, like the next-period keys above.
            openingFlexBalanceUsed = @event.OpeningFlexBalanceUsed,
            closingFlexBalanceBefore = @event.ClosingFlexBalanceBefore,
            closingFlexBalanceAfter = @event.ClosingFlexBalanceAfter,
            flexProvenance = @event.FlexProvenance,
            // S150 R-5a-1 (QUAL-284, NR-1): the absences the recalculated period counted for less than their stored
            // hours, each with its date, code, stored hours and hours credited. Absent when the event carries none (no
            // clip, and every event before S150), never an empty array; appended last.
            clippedAbsences = @event.ClippedAbsences is { Count: > 0 } clipped ? clipped : null,
            // ADR-043 D6 (DV-3, NR-1; R-D52 Q4; R-D53 ruling 2): the month's flex outcome after this correction, as the
            // record now stores it, and the dated exit list, each exit with its date, kind and signed balance. Each key
            // is absent when the event carries none (the correction settled no flex, no exit, not measured, and every
            // event before S150), never an empty array; appended last, so earlier details are byte-identical.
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
