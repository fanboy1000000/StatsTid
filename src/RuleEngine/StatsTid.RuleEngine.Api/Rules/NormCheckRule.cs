using StatsTid.SharedKernel.Models;

namespace StatsTid.RuleEngine.Api.Rules;

/// <summary>
/// Whether an employee's registered hours fulfil the norm for a period. Pure, deterministic,
/// no I/O (ADR-002).
///
/// <para>
/// <b>The norm is the calendar month's (ADR-043 D1).</b> Every norm id runs through
/// <see cref="MonthlyTimelineCore"/>, which reports the norm flex settles on: the SUM of
/// <c>MonthNorm.ForDay</c> over the period's own evaluated days, so a weekday søgnehelligdag carries 0
/// (April 2026 for a full-timer on 37 h: 19 × 7.40 = 140.60 h). A day under annual activity carries
/// the annual norm instead, days ÷ 365 per piece (<see cref="AnnualNorm"/>; RQ-d). There are two
/// forcing ids beside the legacy one (ADR-016 D2): <see cref="WeeklyRuleId"/> forces the month norm
/// on every day and <see cref="AnnualRuleId"/> the annual norm; the legacy <see cref="RuleId"/>
/// (<c>NORM_CHECK_37H</c>), the id payroll and the Orchestrator's rule-evaluation task call, reads each day under its
/// own piece's <c>NormModel</c>. The dispatch passes the forced mode (<see cref="TimelineNormMode"/>)
/// and tags the result with the requested id. What stays here is the ids and the pure helpers the
/// core uses.
/// </para>
/// </summary>
public static class NormCheckRule
{
    /// <summary>
    /// Legacy RuleId — preserved for callers that pre-date the S20 segmentation classification
    /// (the Orchestrator's rule-evaluation task, payroll integration, smoke tests). Reads each day's NormModel.
    /// </summary>
    public const string RuleId = "NORM_CHECK_37H";

    // S20 / TASK-2006 — the forcing ids (ADR-016 D2):
    public const string WeeklyRuleId = "NORM_CHECK_WEEKLY";
    public const string AnnualRuleId = "NORM_CHECK_ANNUAL";

    /// <summary>The day count the annual-activity norm is pro-rated over (days ÷ 365).</summary>
    public const decimal DaysPerYear = 365m;

    /// <summary>
    /// Pure: the annual-activity (academic) norm for <paramref name="days"/> calendar days of one
    /// piece: <c>AnnualNormHours × fraction × days ÷ 365</c>, unrounded. The monthly core uses it for
    /// every annual-activity day, under <c>NORM_CHECK_37H</c> and the forced <c>NORM_CHECK_ANNUAL</c> alike.
    /// </summary>
    public static decimal AnnualNorm(AgreementRuleConfig config, decimal partTimeFraction, int days)
    {
        ArgumentNullException.ThrowIfNull(config);
        return config.AnnualNormHours * partTimeFraction * days / DaysPerYear;
    }

    /// <summary>Pure: the <c>NORMAL_HOURS</c> line one time entry produces (its own hours and date).</summary>
    public static CalculationLineItem NormalHoursLine(TimeEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new CalculationLineItem
        {
            TimeType = "NORMAL_HOURS",
            Hours = entry.Hours,
            Rate = 1.0m,
            Date = entry.Date
        };
    }

    /// <summary>Pure: the norm result shape (deviation = actual − norm; fulfilled when actual ≥ norm).</summary>
    public static CalculationResult BuildResult(
        string ruleId,
        string employeeId,
        List<CalculationLineItem> lineItems,
        decimal normHours,
        decimal actualHours) =>
        new()
        {
            RuleId = ruleId,
            EmployeeId = employeeId,
            Success = true,
            LineItems = lineItems,
            NormHoursTotal = normHours,
            ActualHoursTotal = actualHours,
            Deviation = actualHours - normHours,
            NormFulfilled = actualHours >= normHours
        };
}
