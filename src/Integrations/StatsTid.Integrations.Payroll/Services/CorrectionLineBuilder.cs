using StatsTid.SharedKernel.Models;

namespace StatsTid.Integrations.Payroll.Services;

/// <summary>
/// Compares two sets of a month's export lines part by part (ADR-034 D5, amendment 2026-12-23; QUAL-347).
/// "Corrected" on a line is the new total for its key, never an addition, and 0 means the key is gone. So the lines,
/// applied to the current lines, give exactly the corrected ones, key by key.
/// </summary>
public static class CorrectionLineBuilder
{
    /// <summary>
    /// One line per key (pay code, part start, part end, OK version, pay type) whose summed hours or amount changed,
    /// ordered by that key. Lines of one key are summed first, because equal lines cannot be told apart. The pay type is
    /// in the key because two pay types can share a pay code (sickness and parental leave: <c>SLS_0540</c>).
    /// </summary>
    public static IReadOnlyList<CorrectionExportLine> Build(
        string employeeId, IReadOnlyList<PayrollExportLine> current, IReadOnlyList<PayrollExportLine> corrected)
    {
        var currentByKey = current.ToLookup(KeyOf);
        var correctedByKey = corrected.ToLookup(KeyOf);

        // Ordinal, so the order does not depend on the machine's culture; a missing pay type sorts before an empty one.
        var keys = current.Concat(corrected).Select(KeyOf).Distinct()
            .OrderBy(k => k.WageType, StringComparer.Ordinal)
            .ThenBy(k => k.PeriodStart)
            .ThenBy(k => k.PeriodEnd)
            .ThenBy(k => k.OkVersion, StringComparer.Ordinal)
            .ThenBy(k => k.SourceTimeType, StringComparer.Ordinal);

        var lines = new List<CorrectionExportLine>();
        foreach (var key in keys)
        {
            var originalHours = currentByKey[key].Sum(l => l.Hours);
            var originalAmount = currentByKey[key].Sum(l => l.Amount);
            var correctedHours = correctedByKey[key].Sum(l => l.Hours);
            var correctedAmount = correctedByKey[key].Sum(l => l.Amount);
            if (correctedHours == originalHours && correctedAmount == originalAmount)
                continue;

            var sourceRuleId = correctedByKey[key].Concat(currentByKey[key]).First().SourceRuleId;
            lines.Add(new CorrectionExportLine
            {
                EmployeeId = employeeId,
                WageType = key.WageType,
                PeriodStart = key.PeriodStart,
                PeriodEnd = key.PeriodEnd,
                OkVersion = key.OkVersion,
                OriginalHours = originalHours,
                OriginalAmount = originalAmount,
                CorrectedHours = correctedHours,
                CorrectedAmount = correctedAmount,
                DifferenceHours = correctedHours - originalHours,
                DifferenceAmount = correctedAmount - originalAmount,
                SourceRuleId = sourceRuleId,
                SourceTimeType = key.SourceTimeType,
                // The key's own hours, not the month's: a month in several parts would count them more than once.
                FlexDelta = string.Equals(sourceRuleId, "FLEX_BALANCE", StringComparison.OrdinalIgnoreCase)
                    ? correctedHours
                    : null,
            });
        }

        return lines;
    }

    /// <summary>
    /// The size of the change in hours per pay code over the whole month, added up. Hours that only move between the
    /// month's parts count as 0.
    /// </summary>
    public static decimal NetChangedHours(
        IReadOnlyList<PayrollExportLine> current, IReadOnlyList<PayrollExportLine> corrected) =>
        corrected.Select(l => (l.WageType, l.Hours))
            .Concat(current.Select(l => (l.WageType, Hours: -l.Hours)))
            .GroupBy(l => l.WageType, l => l.Hours)
            .Sum(g => Math.Abs(g.Sum()));

    private static (string WageType, DateOnly PeriodStart, DateOnly PeriodEnd, string OkVersion, string? SourceTimeType)
        KeyOf(PayrollExportLine line) =>
        (line.WageType, line.PeriodStart, line.PeriodEnd, line.OkVersion, line.SourceTimeType);
}
