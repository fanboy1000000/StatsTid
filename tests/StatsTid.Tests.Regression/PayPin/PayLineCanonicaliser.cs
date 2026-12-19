using System.Globalization;
using System.Text;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Regression.PayPin;

/// <summary>
/// One payroll export record for an employee-month: the balance triple, the nine flex-outcome columns (each named as its
/// <c>payroll_export_records</c> column), and <see cref="ResultNorm"/>, the month's norm from the calculation answer.
/// A member is null when the record (or the answer) carries none.
/// </summary>
internal sealed record PayRecord(
    string EmployeeId, int Year, int Month, decimal? Opening, decimal? Closing, string? Provenance,
    string? FlexCapState, decimal? FlexCapRemovedHours, string? FlexExitKind, DateOnly? FlexExitDate,
    decimal? FlexExitForfeitedHours, decimal? FlexExitDeficitHours, decimal? FlexMinusCapBreachHours,
    decimal? FlexDailyCapExcessHours, string? FlexMembershipStretches, decimal? ResultNorm);

/// <summary>
/// PIN-1's canonical text, version 2 (ADR-043) — turns what payroll produced for a demo world into ONE
/// canonical text, the form the golden files hold and the form two runs are compared in.
///
/// <para>
/// <b>Format</b> (LF line endings, a final LF; "canonical" means the same bytes on any machine):
/// <code>
/// pay-pin-golden v2
/// &lt;the other header lines, as given&gt;
/// record|&lt;employee&gt;|&lt;yyyy-MM&gt;|opening=&lt;n&gt;|closing=&lt;n&gt;|provenance=&lt;s&gt;|flex_cap_state=&lt;s&gt;|flex_cap_removed_hours=&lt;n&gt;|flex_exit_kind=&lt;s&gt;|flex_exit_date=&lt;d&gt;|flex_exit_forfeited_hours=&lt;n&gt;|flex_exit_deficit_hours=&lt;n&gt;|flex_minus_cap_breach_hours=&lt;n&gt;|flex_daily_cap_excess_hours=&lt;n&gt;|flex_membership_stretches=&lt;s&gt;|result_norm=&lt;n&gt;
/// line|&lt;employee&gt;|&lt;start&gt;|&lt;end&gt;|&lt;wageType&gt;|&lt;sourceRuleId&gt;|&lt;sourceTimeType&gt;|&lt;hours&gt;|&lt;amount&gt;|&lt;okVersion&gt;
/// </code>
/// The first header line, written by <see cref="Header"/>, names the version. After <c>provenance</c> the record line holds the nine flex-outcome
/// columns of <c>payroll_export_records</c>, in the table's column order, each spelled as its column name; the stretches
/// text prints as stored. The last field, <c>result_norm</c>, is NOT a column: it is the month's norm from the
/// calculation answer (the one <c>NORM_CHECK_37H</c> row that carries <c>NormHoursTotal</c>), because the record stores
/// no norm. No pay line carries a day, so no field here shows an absence's day.
/// Records come first, sorted by (employee, year, month); lines follow, sorted by (EmployeeId, PeriodStart, WageType,
/// SourceRuleId, SourceTimeType, Hours, Amount, OkVersion). Strings sort by ordinal comparison, with a null as the empty
/// string; numbers sort by value. A null string, number or date prints as <c>~</c>. Dates print as ISO
/// <c>yyyy-MM-dd</c>. Numbers print with the invariant culture and no trailing zeros, so 7.40 and 7.4 are the same figure
/// and a later change that moves only the scale moves no byte. The manifest id, which is new on every calculation, is
/// left out; every other <see cref="PayrollExportLine"/> field is in.
/// </para>
/// </summary>
internal static class PayLineCanonicaliser
{
    private const string Null = "~";

    internal static string Canonicalise(
        IEnumerable<string> header, IEnumerable<PayrollExportLine> lines, IEnumerable<PayRecord> records)
    {
        var sb = new StringBuilder();
        foreach (var h in header)
            sb.Append(h).Append('\n');

        foreach (var r in records
                     .OrderBy(r => r.EmployeeId, StringComparer.Ordinal)
                     .ThenBy(r => r.Year)
                     .ThenBy(r => r.Month))
        {
            sb.Append("record|").Append(r.EmployeeId)
              .Append('|').Append(r.Year.ToString("D4", CultureInfo.InvariantCulture))
              .Append('-').Append(r.Month.ToString("D2", CultureInfo.InvariantCulture))
              .Append("|opening=").Append(Number(r.Opening))
              .Append("|closing=").Append(Number(r.Closing))
              .Append("|provenance=").Append(r.Provenance ?? Null)
              .Append("|flex_cap_state=").Append(r.FlexCapState ?? Null)
              .Append("|flex_cap_removed_hours=").Append(Number(r.FlexCapRemovedHours))
              .Append("|flex_exit_kind=").Append(r.FlexExitKind ?? Null)
              .Append("|flex_exit_date=").Append(r.FlexExitDate is { } exitDate ? Date(exitDate) : Null)
              .Append("|flex_exit_forfeited_hours=").Append(Number(r.FlexExitForfeitedHours))
              .Append("|flex_exit_deficit_hours=").Append(Number(r.FlexExitDeficitHours))
              .Append("|flex_minus_cap_breach_hours=").Append(Number(r.FlexMinusCapBreachHours))
              .Append("|flex_daily_cap_excess_hours=").Append(Number(r.FlexDailyCapExcessHours))
              .Append("|flex_membership_stretches=").Append(r.FlexMembershipStretches ?? Null)
              .Append("|result_norm=").Append(Number(r.ResultNorm))
              .Append('\n');
        }

        foreach (var l in lines
                     .OrderBy(l => l.EmployeeId, StringComparer.Ordinal)
                     .ThenBy(l => l.PeriodStart)
                     .ThenBy(l => l.WageType, StringComparer.Ordinal)
                     .ThenBy(l => l.SourceRuleId ?? string.Empty, StringComparer.Ordinal)
                     .ThenBy(l => l.SourceTimeType ?? string.Empty, StringComparer.Ordinal)
                     .ThenBy(l => l.Hours)
                     .ThenBy(l => l.Amount)
                     .ThenBy(l => l.OkVersion, StringComparer.Ordinal)
                     // Tie-breakers appended after the keys above, so lines those keys already order keep their order:
                     // the period end, then the whole printed line (settles a null versus an empty string).
                     .ThenBy(l => l.PeriodEnd)
                     .ThenBy(PrintLine, StringComparer.Ordinal))
        {
            sb.Append(PrintLine(l)).Append('\n');
        }

        return sb.ToString();
    }

    private static string PrintLine(PayrollExportLine l) =>
        "line|" + l.EmployeeId
        + '|' + Date(l.PeriodStart)
        + '|' + Date(l.PeriodEnd)
        + '|' + l.WageType
        + '|' + (l.SourceRuleId ?? Null)
        + '|' + (l.SourceTimeType ?? Null)
        + '|' + Number(l.Hours)
        + '|' + Number(l.Amount)
        + '|' + l.OkVersion;

    /// <summary>
    /// The header lines PIN-1's text opens with, every number and date formatted with the invariant culture so the
    /// bytes do not depend on the machine's culture or calendar.
    /// </summary>
    internal static string[] Header(
        string scale, DateOnly referenceDate, int activityYear, int activityMonth, int seed,
        int manifestApproved, int loaderApproved, int calculated, int lineCount)
    {
        var inv = CultureInfo.InvariantCulture;
        return new[]
        {
            "pay-pin-golden v2",
            $"world: scale={scale} referenceDate={Date(referenceDate)} " +
                $"activityMonth={activityYear.ToString("D4", inv)}-{activityMonth.ToString("D2", inv)} seed={seed.ToString(inv)}",
            $"manifestApprovedMonths: {manifestApproved.ToString(inv)}",
            $"loaderPeriodsApproved: {loaderApproved.ToString(inv)}",
            $"monthsCalculated: {calculated.ToString(inv)}",
            $"lines: {lineCount.ToString(inv)}",
        };
    }

    private static string Date(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Number(decimal? d) =>
        d is null ? Null : Normalise(d.Value).ToString(CultureInfo.InvariantCulture);

    /// <summary>Dividing by 1.000…0 (28 places) drops every trailing zero of the scale and changes no value.</summary>
    private static decimal Normalise(decimal d) => d / 1.0000000000000000000000000000m;
}
