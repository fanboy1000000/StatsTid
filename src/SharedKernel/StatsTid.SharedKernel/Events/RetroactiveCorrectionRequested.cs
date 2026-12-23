using StatsTid.SharedKernel.Models;

namespace StatsTid.SharedKernel.Events;

public sealed class RetroactiveCorrectionRequested : DomainEventBase
{
    public override string EventType => "RetroactiveCorrectionRequested";

    public required string EmployeeId { get; init; }
    public required DateOnly OriginalPeriodStart { get; init; }
    public required DateOnly OriginalPeriodEnd { get; init; }

    /// <summary>
    /// The agreement the recalculation ran under: that of the period's first EMPLOYED segment, as the
    /// calculation's frozen inputs record it, never the request body (S145 R-11). Empty when no day of the
    /// period was employed. The full per-piece record is reachable through <see cref="ManifestId"/>
    /// (<c>PlanInputs.Pieces</c>).
    /// </summary>
    public required string AgreementCode { get; init; }
    public required string OkVersion { get; init; }
    public required string Reason { get; init; }
    public required string CorrectedByActorId { get; init; }

    /// <summary>
    /// The number of correction lines: one per part of the month, pay code, OK version and pay type that changed
    /// (ADR-034 D5). A finer grain than <see cref="TotalDifferenceHours"/>.
    /// </summary>
    public required int CorrectionLineCount { get; init; }

    /// <summary>
    /// The size of the change in hours per pay code over the whole month, added up. It is not the sum of the lines'
    /// differences: hours that only move between the month's parts give lines, and 0 here.
    /// </summary>
    public required decimal TotalDifferenceHours { get; init; }

    public Guid? IdempotencyToken { get; init; }

    /// <summary>
    /// The previous OK version when an OK version transition occurred mid-period.
    /// Null when no version split was needed.
    /// </summary>
    public string? PreviousOkVersion { get; init; }

    /// <summary>
    /// The position the recalculation ran under: that of the period's first EMPLOYED segment, as the
    /// calculation's frozen inputs record it, never the request body (S145 R-10, R-11). Null when the dated
    /// record carries no position or no day of the period was employed. The full per-piece record is
    /// reachable through <see cref="ManifestId"/> (<c>PlanInputs.Pieces</c>).
    /// </summary>
    public string? Position { get; init; }

    /// <summary>
    /// Manifest id of the planner-driven recalculation that produced these correction lines
    /// (ADR-016 D10). Audit consumers join to <c>SegmentManifestCreated</c> via this id to
    /// recover the actual N-segment plan; the legacy <c>OkVersion</c>/<c>PreviousOkVersion</c>
    /// pair only describes the canonicalized 2-version view and under-reports N&gt;2 cases.
    /// Default <see cref="Guid.Empty"/> for pre-S20 events.
    /// </summary>
    public Guid ManifestId { get; init; } = Guid.Empty;

    /// <summary>
    /// First day of the next pay period whose opening flex balance this recalculation left stale
    /// (Q7 (b), narrowed to its closing test: S146 C4, R-48; R-D88 W3-7). In plain terms: the next
    /// month opened at this month's closing flex balance, so a correction that changes that closing
    /// (or leaves a month that held a ledger record with no employed day) changes a figure the next
    /// month already used, and this names that later period so the follow-up recalculation is visible
    /// in the audit trail. Pay-period dates, never employment dates. Optional and NOT required: null
    /// when no such period applies, and every earlier event keeps deserializing to null.
    /// </summary>
    public DateOnly? NextPeriodToRecalculateStart { get; init; }

    /// <summary>
    /// Last day of the next pay period whose opening flex balance this recalculation left stale
    /// (Q7 (b)'s closing test); set together with <see cref="NextPeriodToRecalculateStart"/>.
    /// Pay-period dates, never employment dates. Optional and NOT required.
    /// </summary>
    public DateOnly? NextPeriodToRecalculateEnd { get; init; }

    /// <summary>
    /// The opening flex balance the recalculation used (S146 flex ledger). In plain terms: the
    /// hours of flex the month opened at, as read from the ledger. Optional and NOT required:
    /// null on raw corrections and on every pre-S146 event, which keep deserializing to null.
    /// </summary>
    public decimal? OpeningFlexBalanceUsed { get; init; }

    /// <summary>
    /// The month's closing flex balance on the export record before this correction (S146).
    /// Optional and NOT required.
    /// </summary>
    public decimal? ClosingFlexBalanceBefore { get; init; }

    /// <summary>
    /// The month's closing flex balance after this correction (S146). Optional and NOT required.
    /// </summary>
    public decimal? ClosingFlexBalanceAfter { get; init; }

    /// <summary>
    /// Where the opening balance came from: <c>LEDGER_START</c>, <c>CHAINED</c> or
    /// <c>REHIRE</c> (S146), or <c>UNTRACKED</c> (flex not tracked: a raw-recorded month before
    /// the ledger start, R-14 case 3b; the balances are then null). Optional and NOT required:
    /// null on pre-S146 events.
    /// </summary>
    public string? FlexProvenance { get; init; }

    /// <summary>
    /// The absence rows of the recalculated period that counted for less than their stored hours
    /// because their day's room ran out (<see cref="ClippedAbsence"/>; QUAL-284, NR-1). For unpaid
    /// leave <c>Credited</c> is the hours taken off the norm, not paid credit. Optional and NOT
    /// required: null when no row was clipped and on every earlier event.
    /// </summary>
    public IReadOnlyList<ClippedAbsence>? ClippedAbsences { get; init; }

    // The month's flex outcome after this correction (DV-3, NR-1), under the same names as on
    // PayrollExportGenerated, with no "before" members: the record's value after this correction; the value
    // before is on the previous event for this employee and month (the export, or the earlier correction).
    // All optional and NOT required, left out of the JSON when null: null when this correction settled no flex
    // (an UNTRACKED month, a month with no employed day, or a raw correction) and on every earlier event.

    /// <summary>The outcome of the month's last cap test after this correction: <c>NO_CAP_CONFIGURED</c>, <c>WITHIN_CAP</c>, <c>FORFEITED</c>, <c>PAID_1_1</c>, <c>EXCEPTION</c> (the month-end test kept hours above the plus cap under a manager's exception, ADR-043 D6; an earlier test before an exit may still have removed hours) or <c>OFF_SCHEME</c>.</summary>
    public string? CapState { get; init; }

    /// <summary>The hours removed above the plus cap, summed over every cap test, after this correction. 0, not null, whenever <see cref="CapState"/> is set.</summary>
    public decimal? CapRemovedHours { get; init; }

    /// <summary>The month's exits in date order (date, kind, signed balance after the stretch's cap test), after this correction. Null when the month has none.</summary>
    public IReadOnlyList<FlexExit>? Exits { get; init; }

    /// <summary>The last exit's kind, <c>LEAVER</c> or <c>LEFT_SCHEME</c>. Null when the month has no exit. The record's value after this correction; the value before is on the previous event for this employee and month (the export, or the earlier correction).</summary>
    public string? LastExitKind { get; init; }

    /// <summary>The last exit's date. Null when the month has no exit. The record's value after this correction; the value before is on the previous event for this employee and month (the export, or the earlier correction).</summary>
    public DateOnly? LastExitDate { get; init; }

    /// <summary>The positive balances the month's exits closed, summed (&gt;= 0). Null when the month has no exit. The record's value after this correction; the value before is on the previous event for this employee and month (the export, or the earlier correction).</summary>
    public decimal? ExitForfeitedHours { get; init; }

    /// <summary>The negative balances the month's exits closed, as hours owed (&gt;= 0), recorded and never deducted. Null when the month has no exit. The record's value after this correction; the value before is on the previous event for this employee and month (the export, or the earlier correction).</summary>
    public decimal? ExitDeficitHours { get; init; }

    /// <summary>How far the balance at the month-end cap test lay below the minus cap (&gt;= 0). Null when not measured; 0 when within the cap. The record's value after this correction; the value before is on the previous event for this employee and month (the export, or the earlier correction).</summary>
    public decimal? MinusCapBreachHours { get; init; }

    /// <summary>The worked hours a daily credit cap left out of flex, summed, after this correction. 0, not null, whenever <see cref="CapState"/> is set.</summary>
    public decimal? DailyCapExcessHours { get; init; }

    /// <summary>The month's flex membership after this correction, as readable text in the format documented on <c>payroll_export_records.flex_membership_stretches</c>.</summary>
    public string? FlexMembershipStretches { get; init; }
}
