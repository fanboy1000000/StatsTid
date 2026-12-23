namespace StatsTid.SharedKernel.Models;

/// <summary>
/// One line of a correction to payroll: what changed for one key (pay code, part start, part end, OK version, pay
/// type). "Corrected" is the new total for the key and replaces what payroll holds; it is never added to it, and 0
/// means the key is gone. The difference is corrected minus original (ADR-034 D5).
/// </summary>
public sealed class CorrectionExportLine
{
    public required string EmployeeId { get; init; }
    public required string WageType { get; init; }
    public required DateOnly PeriodStart { get; init; }
    public required DateOnly PeriodEnd { get; init; }
    public required string OkVersion { get; init; }
    public required decimal OriginalHours { get; init; }
    public required decimal OriginalAmount { get; init; }
    public required decimal CorrectedHours { get; init; }
    public required decimal CorrectedAmount { get; init; }
    public required decimal DifferenceHours { get; init; }
    public required decimal DifferenceAmount { get; init; }
    public string? SourceRuleId { get; init; }
    public string? SourceTimeType { get; init; }

    /// <summary>
    /// The corrected paid-out flex hours of this line's own key: the new total, not a difference. 0 when the key is
    /// gone, null on a line that is not flex.
    /// </summary>
    public decimal? FlexDelta { get; init; }
}
