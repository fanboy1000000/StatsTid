using System.Text.Json.Serialization;

namespace StatsTid.SharedKernel.Models;

public sealed class PeriodCalculationResult
{
    public required string EmployeeId { get; init; }
    public required DateOnly PeriodStart { get; init; }
    public required DateOnly PeriodEnd { get; init; }
    public required string AgreementCode { get; init; }
    public required string OkVersion { get; init; }
    public required IReadOnlyList<CalculationResult> RuleResults { get; init; }
    public required IReadOnlyList<PayrollExportLine> ExportLines { get; init; }
    public required bool Success { get; init; }
    public string? ErrorMessage { get; init; }

    /// <summary>S146 flex ledger: the balance the period opened at. Optional; null when not computed.</summary>
    public decimal? OpeningFlexBalance { get; init; }

    /// <summary>S146 flex ledger: the balance the period closed at. Optional; null when not computed.</summary>
    public decimal? ClosingFlexBalance { get; init; }

    /// <summary>
    /// S146 flex ledger: where the opening came from (<c>LEDGER_START</c>, <c>CHAINED</c>,
    /// <c>REHIRE</c>, or <c>UNTRACKED</c> - allowed on a result, never stored on a record).
    /// Optional; null when not computed.
    /// </summary>
    public string? FlexProvenance { get; init; }

    /// <summary>
    /// The absence rows of the period that counted for less than their stored hours because their day's room ran
    /// out (<see cref="ClippedAbsence"/>; QUAL-284), as the Rule Engine's timeline answer lists them; payroll carries
    /// the list onto <c>PayrollExportGenerated</c> and <c>RetroactiveCorrectionRequested</c>. A row that counted for 0
    /// has no <c>ABSENCE_CALC</c> line, so this list is where it is named. For unpaid leave
    /// <c>Credited</c> is the hours taken off the norm, not paid credit. Null when no row was clipped, and then
    /// absent from the JSON, so a clip-free response keeps its shape.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ClippedAbsence>? ClippedAbsences { get; init; }

    // The month's flex outcome, as the Rule Engine's flex answer decides it (FlexEvaluationResponse, same
    // names, same null rules; the exit date and kind are the LAST exit's) plus the membership text payroll builds. Payroll stores them on
    // payroll_export_records and carries them onto PayrollExportGenerated and RetroactiveCorrectionRequested.
    // All optional and NOT required, absent from the JSON when null: null on an UNTRACKED month, a month
    // with no employed day, and any result built before the flex outcome existed.

    /// <summary>
    /// The outcome of the month's last cap test: <c>NO_CAP_CONFIGURED</c>, <c>WITHIN_CAP</c>, <c>FORFEITED</c>,
    /// <c>PAID_1_1</c>, <c>EXCEPTION</c> (the month-end test kept hours above the plus cap under a manager's exception,
    /// ADR-043 D6; a test before an exit runs as without one, so <see cref="CapRemovedHours"/> can still be above 0), or
    /// <c>OFF_SCHEME</c> (no day of the month on the scheme).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CapState { get; init; }

    /// <summary>The hours removed above the plus cap, summed over every cap test of the month, forfeited or paid 1:1 (0 when none; null when <see cref="CapState"/> is).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? CapRemovedHours { get; init; }

    /// <summary>The month's exits in date order (<see cref="FlexExit"/>: date, kind, signed balance after the stretch's cap test). Null when the month holds none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FlexExit>? Exits { get; init; }

    /// <summary>The last exit's kind, <c>LEAVER</c> or <c>LEFT_SCHEME</c>. Null when the month holds no exit.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LastExitKind { get; init; }

    /// <summary>The last exit's date. Null when the month holds no exit.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? LastExitDate { get; init; }

    /// <summary>The positive balances the month's exits closed, summed (&gt;= 0). Null when the month holds no exit.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? ExitForfeitedHours { get; init; }

    /// <summary>The negative balances the month's exits closed, as a sum of hours owed (&gt;= 0), recorded and never deducted. Null when the month holds no exit.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? ExitDeficitHours { get; init; }

    /// <summary>How far the balance at the month-end cap test lay below the minus cap (&gt;= 0). Null when no month-end test ran or no minus cap is set; 0 when it ran within the cap.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? MinusCapBreachHours { get; init; }

    /// <summary>The worked hours a daily credit cap left out of flex, summed (0 when none; null when <see cref="CapState"/> is).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? DailyCapExcessHours { get; init; }

    /// <summary>
    /// The month's flex membership as readable text, the format documented on
    /// <c>payroll_export_records.flex_membership_stretches</c>: MAXIMAL runs (adjacent days with the same state are
    /// one run) <c>&lt;first&gt;..&lt;last&gt; ON</c> or <c>OFF</c>, in date order; a single day is <c>d..d</c>; dates
    /// <c>yyyy-MM-dd</c>, Gregorian, culture-invariant, inclusive; exactly one space before <c>ON</c>/<c>OFF</c>; runs
    /// joined by <c>"; "</c> with no leading or trailing separator or whitespace; covering the month's days plus the
    /// day after, from resolved membership only (unset counts as ON). One spelling per history, because a later
    /// stale-month check compares the text. Null when the month is not tracked.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FlexMembershipStretches { get; init; }
}
