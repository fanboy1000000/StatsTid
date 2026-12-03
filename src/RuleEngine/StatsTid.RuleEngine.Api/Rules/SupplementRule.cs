using StatsTid.SharedKernel.Models;

namespace StatsTid.RuleEngine.Api.Rules;

/// <summary>
/// <c>SUPPLEMENT_CALC</c>: answers success with no lines, whatever the entries (ADR-043 D7, stage 1).
///
/// <para>
/// <b>Why.</b> The state agreement has one +25 % supplement, for work from 17:00 to 06:00, at weekends,
/// on søgnehelligdage, on Grundlovsdag from 12:00 and on 24 December from 14:00, and it is due only for
/// work placed by order or an approved roster (§ 13; ADR-043 D7, C2). The table this rule paid from
/// (evening 1.25, night 1.50, Saturday 1.50, Sunday and holidays 2.0, for every timed hour) is
/// contradicted by the sources, and StatsTid does not record an ordered placement until stage 2 (D3),
/// so paying any timed hour would pay placements nobody ordered. The rule stays among the rules
/// payroll evaluates, so its row id and the per-segment lane are unchanged; the supplement returns in
/// stage 2, reading the placement fact.
/// </para>
///
/// <para>
/// <see cref="CalculateOverlapHours"/> is kept: it measures a clock span's overlap with a window that
/// may cross midnight, as § 13's 17:00–06:00 window does, and no pay path calls it now.
/// </para>
/// </summary>
public static class SupplementRule
{
    public const string RuleId = "SUPPLEMENT_CALC";

    /// <summary>
    /// Pure: a successful <c>SUPPLEMENT_CALC</c> result with no lines (the class summary's reason).
    /// </summary>
    public static CalculationResult Evaluate(
        EmploymentProfile profile,
        IReadOnlyList<TimeEntry> entries,
        DateOnly periodStart,
        DateOnly periodEnd,
        AgreementRuleConfig config)
    {
        ArgumentNullException.ThrowIfNull(profile);

        // shortcut(QUAL-BF-020): ordered evening, night, weekend and holiday work earns no § 13 supplement (+25 %)
        // until stage 2 records which hours were ordered or placed by an approved roster (ADR-043 D3, D7).

        return new CalculationResult
        {
            RuleId = RuleId,
            EmployeeId = profile.EmployeeId,
            Success = true,
            LineItems = []
        };
    }

    /// <summary>
    /// Calculates hours of overlap between a work period [workStart, workEnd]
    /// and a supplement window [windowStart, windowEnd].
    /// Handles midnight crossing for both work period and window.
    /// </summary>
    public static decimal CalculateOverlapHours(
        TimeOnly workStart, TimeOnly workEnd, int windowStartHour, int windowEndHour)
    {
        // Convert to minutes since midnight for easier math
        int wsMin = workStart.Hour * 60 + workStart.Minute;
        int weMin = workEnd.Hour * 60 + workEnd.Minute;
        int winStartMin = windowStartHour * 60;
        int winEndMin = windowEndHour * 60;

        // Handle midnight-crossing work period (e.g., 22:00 - 02:00)
        var workSegments = new List<(int Start, int End)>();
        if (weMin <= wsMin)
        {
            // Crosses midnight
            workSegments.Add((wsMin, 24 * 60));
            workSegments.Add((0, weMin));
        }
        else
        {
            workSegments.Add((wsMin, weMin));
        }

        // Handle midnight-crossing window (e.g., 23:00 - 06:00)
        var windowSegments = new List<(int Start, int End)>();
        if (winEndMin <= winStartMin)
        {
            windowSegments.Add((winStartMin, 24 * 60));
            windowSegments.Add((0, winEndMin));
        }
        else
        {
            windowSegments.Add((winStartMin, winEndMin));
        }

        // Calculate total overlap
        decimal totalMinutes = 0;
        foreach (var ws in workSegments)
        {
            foreach (var win in windowSegments)
            {
                int overlapStart = Math.Max(ws.Start, win.Start);
                int overlapEnd = Math.Min(ws.End, win.End);
                if (overlapEnd > overlapStart)
                    totalMinutes += overlapEnd - overlapStart;
            }
        }

        return totalMinutes / 60m;
    }
}
