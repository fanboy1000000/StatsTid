using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S150 / TASK-15002-T (AC-0.3, payroll half; r3.1 REF:275, R7; QUAL-284) - a day that leaves no room for an absence
/// gets no pay line for it, and the absence is named, through the real Payroll host and the real Rule Engine.
///
/// <para>
/// <b>In plain language.</b> The norm is cut to 18.5 hours a week from 1 June 2026, so a weekday is worth 3.7 h. On
/// Wednesday 10 June the employee has a sick day stored at 3.7 h and a vacation day stored at 3.7 h: together 7.4 h on
/// a 3.7 h day. The sick day takes the whole day, so the vacation day gets nothing: payroll must pay the sick day
/// (3.7 h) and write no vacation line (a 0-hour line would be noise at the payroll boundary), and must say so by
/// naming the vacation row in the result's clip list (stored 3.7, credited 0) instead of letting it vanish.
/// </para>
///
/// <para>
/// <b>Expected values by hand.</b> Planned day = 18.5 / 5 = 3.70 h; nothing is worked on the 10th, so the room is
/// 3.70 h. A day's rows share the room in the engine's order, a sick day before a vacation day: sick takes
/// min(3.7, 3.7) = 3.7 and leaves 0, so vacation takes 0. The other 21 weekdays carry 3.7 h of work, exactly their
/// planned hours, so the month's flex moves only by the 10th, which is 3.7 credited against 3.7 planned: the closing
/// equals the opening (10.00 h).
/// </para>
///
/// <para>
/// <b>Kind: F (CI).</b> On master the absence call carries no config or entries, so both rows are paid their stored
/// 3.7 h: a <c>VACATION</c> line of 3.7 is emitted and the "no vacation line" assertions fail there; the clip-list
/// assertion names <c>ClippedAbsences</c>, created by the sprint. Docker-gated; CI-pending, never locally green. Red
/// conditions beyond master: the engine's refusal to emit a 0-hour line is dropped (M-5 in the engine), payroll's
/// request drops <c>entries</c> or <c>config</c>, or the list is not carried onto the result.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class Qual284ZeroUseTests : Qual284PayrollFixture
{
    private static readonly DateOnly Wednesday10Jun = new(2026, 6, 10);

    [Fact]
    public async Task PayrollHalf_Sick37Vacation37_Planned37_NoVacationLine_Named()
    {
        const string employeeId = "EMP-S150-ZERO-USE";
        Assert.Equal(DayOfWeek.Wednesday, Wednesday10Jun.DayOfWeek);

        await SeedHkWeeklyNormFromJune1Async(18.5m);
        await SeedHkEmployeeForJuneAsync(employeeId, openingBalance: 10m);
        foreach (var day in JuneWeekdays().Where(d => d != Wednesday10Jun))
            await SeedHoursOnAsync(employeeId, "HK", Ok26, day, 3.7m);
        // Sick and vacation are different classes, so the day's allocation serves sick first whatever the storage order.
        await SeedStoredAbsenceAsync(employeeId, Wednesday10Jun, AbsenceTypes.SickDay, 3.7m);
        await SeedStoredAbsenceAsync(employeeId, Wednesday10Jun, AbsenceTypes.Vacation, 3.7m);

        var response = await CalculateAndExportAsync(employeeId, "HK", Ok26, OrgId, Jun01, Jun30);

        AssertOk(response);
        var result = ReadResult(response.Json);
        var absenceLines = result.RuleResults
            .Where(r => r.RuleId == "ABSENCE_CALC")
            .SelectMany(r => r.LineItems)
            .ToList();

        Assert.Multiple(
            // Sick credited 3.7, and it is the only absence line.
            () => Assert.Equal(
                new[] { (Wednesday10Jun, AbsenceTypes.SickDay, 3.7m) },
                absenceLines.Select(l => (l.Date, l.TimeType, l.Hours)).ToArray()),
            // No vacation pay line, in the rule results or the export lines.
            () => Assert.DoesNotContain(
                result.RuleResults.SelectMany(r => r.LineItems), l => l.TimeType == AbsenceTypes.Vacation),
            () => Assert.DoesNotContain(result.ExportLines, l => l.SourceTimeType == AbsenceTypes.Vacation),
            // The vacation row is named: stored 3.7, credited 0.
            () => Assert.Equal(
                new[] { (Wednesday10Jun, AbsenceTypes.Vacation, 3.7m, 0m) },
                Clipped(result.ClippedAbsences).ToArray()),
            // The flex agrees with the pay: the 10th counts for its 3.7 planned hours, no more.
            () => Assert.Equal((decimal?)10.00m, result.ClosingFlexBalance));
    }
}
