using StatsTid.SharedKernel.Models;

namespace StatsTid.SharedKernel.Events;

/// <summary>
/// The per-(employee, year, month) payroll-export fact — emitted once when a
/// month is handed off to payroll and the <c>payroll_export_records</c> lock row
/// commits (ADR-034 / SPRINT-90). Rides <c>employee-{EmployeeId}</c>.
///
/// <para>
/// RESHAPED in S90 (TASK-9001) from the vestigial never-emitted S22-era trace
/// event. The type NAME is preserved (it is the EventSerializer key), but the
/// payload now carries the export-lock identity. Caller-census confirmed ZERO
/// historical emit sites for the old shape, so the reshape is replay-safe (no
/// stream contains a <c>PayrollExportGenerated</c> event of the old shape to
/// deserialize). Emission lands in TASK-9002; this task defines the contract +
/// the audit mapper only.
/// </para>
/// </summary>
public sealed class PayrollExportGenerated : DomainEventBase
{
    public override string EventType => "PayrollExportGenerated";

    public required string EmployeeId { get; init; }
    public required int Year { get; init; }
    public required int Month { get; init; }
    public required Guid ExportId { get; init; }
    public required string ContentHash { get; init; }
    public required DateTimeOffset ExportedAt { get; init; }

    /// <summary>
    /// The approval period this export covers. Every export carries one since S147: TASK-14716
    /// retired the raw <c>/export</c> and <c>/export-period</c> routes, which bypassed approval.
    /// Null only on events those routes wrote before.
    /// </summary>
    public Guid? PeriodId { get; init; }

    /// <summary>
    /// The flex balance the month opened at (S146 flex ledger). In plain terms: the hours
    /// of flex the employee carried into this month. Optional and NOT required: null on an
    /// export of a month before the ledger start (flex not tracked, case 3a, S147 TASK-14715),
    /// on events the raw export routes wrote before S147 retired them, and on every pre-S146
    /// event, which keep deserializing to null.
    /// </summary>
    public decimal? OpeningFlexBalance { get; init; }

    /// <summary>
    /// The flex balance the month closed at (S146 flex ledger); the next month's opening.
    /// Optional and NOT required: null on an export of a month before the ledger start (flex not
    /// tracked, case 3a, S147 TASK-14715), on events the raw export routes wrote before S147
    /// retired them, and on pre-S146 events.
    /// </summary>
    public decimal? ClosingFlexBalance { get; init; }

    /// <summary>
    /// Where the opening balance came from: <c>LEDGER_START</c>, <c>CHAINED</c> or
    /// <c>REHIRE</c> (S146). Optional and NOT required: null on an export of a month before the
    /// ledger start (flex not tracked, case 3a, S147 TASK-14715), on events the raw export routes
    /// wrote before S147 retired them, and on pre-S146 events.
    /// </summary>
    public string? FlexProvenance { get; init; }

    /// <summary>
    /// The manifest of the calculation whose figures this export stores (ADR-016 D10). Set on
    /// <c>/calculate-and-export</c> only; null on events the raw <c>/export</c> and <c>/export-period</c>
    /// wrote before S147 retired them (their lines carried what their caller sent) and on every pre-fix
    /// event, which keep deserializing to null. A later
    /// correction's manifest is on its own <c>RetroactiveCorrectionRequested</c>. Optional and NOT required.
    /// </summary>
    public Guid? ManifestId { get; init; }

    /// <summary>
    /// The absence rows of the period that counted for less than their stored hours because their
    /// day's room ran out (<see cref="ClippedAbsence"/>; QUAL-284, NR-1), so a past month's clips are
    /// readable from the stream without replaying it. For unpaid leave <c>Credited</c> is the hours
    /// taken off the norm, not paid credit. Optional and NOT required: null when no row was clipped
    /// and on every earlier event, which keep deserializing to null.
    /// </summary>
    public IReadOnlyList<ClippedAbsence>? ClippedAbsences { get; init; }

    // The month's flex outcome (DV-3, NR-1): what payroll_export_records stores beside the balances, so a past
    // month is readable from the event stream alone (auditability). Same names and meanings as on the flex
    // result and the record's columns. All optional and NOT required, left out of the JSON when null: null on an
    // export that settled no flex (an UNTRACKED month, a month with no employed day) and on every earlier event.

    /// <summary>The outcome of the month's last cap test: <c>NO_CAP_CONFIGURED</c>, <c>WITHIN_CAP</c>, <c>FORFEITED</c>, <c>PAID_1_1</c>, <c>EXCEPTION</c> (the month-end test kept hours above the plus cap under a manager's exception, ADR-043 D6; an earlier test before an exit may still have removed hours) or <c>OFF_SCHEME</c>.</summary>
    public string? CapState { get; init; }

    /// <summary>The hours removed above the plus cap, summed over every cap test, forfeited or paid 1:1. 0, not null, whenever <see cref="CapState"/> is set.</summary>
    public decimal? CapRemovedHours { get; init; }

    /// <summary>The month's exits in date order (date, kind, signed balance after the stretch's cap test). Null when the month has none.</summary>
    public IReadOnlyList<FlexExit>? Exits { get; init; }

    /// <summary>The last exit's kind, <c>LEAVER</c> or <c>LEFT_SCHEME</c>. Null when the month has no exit.</summary>
    public string? LastExitKind { get; init; }

    /// <summary>The last exit's date. Null when the month has no exit.</summary>
    public DateOnly? LastExitDate { get; init; }

    /// <summary>The positive balances the month's exits closed, summed (&gt;= 0). Null when the month has no exit.</summary>
    public decimal? ExitForfeitedHours { get; init; }

    /// <summary>The negative balances the month's exits closed, as hours owed (&gt;= 0), recorded and never deducted. Null when the month has no exit.</summary>
    public decimal? ExitDeficitHours { get; init; }

    /// <summary>How far the balance at the month-end cap test lay below the minus cap (&gt;= 0). Null when not measured (no month-end test, or no minus cap set); 0 when within the cap.</summary>
    public decimal? MinusCapBreachHours { get; init; }

    /// <summary>The worked hours a daily credit cap left out of flex, summed. 0, not null, whenever <see cref="CapState"/> is set.</summary>
    public decimal? DailyCapExcessHours { get; init; }

    /// <summary>The month's flex membership as readable text, in the format documented on <c>payroll_export_records.flex_membership_stretches</c>.</summary>
    public string? FlexMembershipStretches { get; init; }
}
