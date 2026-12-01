using System.Text.Json;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S150 / TASK-15002-T (AC-0.1, payroll half; r3.1 REF:273; QUAL-284) - the register's example, through the real
/// Payroll host and the real Rule Engine.
///
/// <para>
/// <b>In plain language.</b> An HK full-timer's norm is cut to 35 hours a week from 1 June 2026, so each weekday is
/// worth 7.0 h, while every one of June's 22 weekdays still carries an absence stored at 7.4 h (what the old 37-hour
/// norm allowed). A day cannot count for more than it is worth: before this change payroll paid, and flex credited,
/// the stored 7.4 h on each day, so the month closed 22 x 0.4 = 8.8 h too high. Now each day counts for 7.0 h and the
/// month closes exactly where it opened, for a vacation, a sick day and an unpaid-leave day alike; the pay line says
/// 7.0 h a day, and the 22 cut rows are named in the result's clip list and in both payroll events.
/// </para>
///
/// <para>
/// <b>Expected values by hand (the spec, never a run).</b> Planned day = 35 / 5 = 7.00 h; nothing is worked, so the
/// room is 7.00 - 0 = 7.00 h and each 7.4 h row is allocated 7.00 h: <c>ABSENCE_CALC</c> = 22 lines of 7.00 h, 154.00 h
/// in all (not 22 x 7.4 = 162.80). A vacation or sick row is credited toward the norm and unpaid leave is taken off
/// it, so the month's flex delta is 22 x 7.0 - 22 x 7.0 = 0.00 for each: the closing equals the opening (10.00 h, a
/// non-zero seed so that a "closes at zero" cannot come from a balance that was never computed). Each cut row is
/// (date, type, stored 7.4, credited 7.0).
/// </para>
///
/// <para>
/// <b>Kind: F (CI).</b> At <c>784d8a39</c> payroll sends the absence call neither member, so the pay lines are the
/// stored hours: 22 lines of 7.4 (162.80 h); a request with only one member is refused. The flex is already bounded
/// there (the engine's timeline has allocated each day since TASK-15000), so the closing equals the opening already
/// and is a control, not a red. Only the pay-line assertions (7.00 h a line, the 154.00 total) and the clip-list
/// assertion (the member is created by the sprint) fail there. Docker-gated; CI-pending, never locally green. Red
/// conditions beyond master: payroll's absence call omits <c>config</c> or <c>entries</c> (the lines are stored hours
/// again), the engine's list is not carried onto the result, or either event drops it.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class Qual284RegisterExampleTests : Qual284PayrollFixture
{
    [Theory]
    [InlineData(AbsenceTypes.Vacation)]
    [InlineData(AbsenceTypes.SickDay)]
    [InlineData(AbsenceTypes.LeaveWithoutPay)]
    public async Task PayrollHalf_SqlSeeded_ClosesZero(string absenceType)
    {
        var employeeId = "EMP-S150-REG-" + absenceType.Replace('_', '-');
        var weekdays = JuneWeekdays();
        Assert.Equal(22, weekdays.Count);

        await SeedHkWeeklyNormFromJune1Async(35m);
        await SeedHkEmployeeForJuneAsync(employeeId, openingBalance: 10m);
        foreach (var day in weekdays)
            await SeedStoredAbsenceAsync(employeeId, day, absenceType, 7.4m);

        var response = await CalculateAndExportAsync(employeeId, "HK", Ok26, OrgId, Jun01, Jun30);

        AssertOk(response);
        var result = ReadResult(response.Json);
        var absenceLines = result.RuleResults
            .Where(r => r.RuleId == "ABSENCE_CALC")
            .SelectMany(r => r.LineItems)
            .OrderBy(l => l.Date)
            .ToList();

        Assert.Multiple(
            () => Assert.Equal(weekdays, absenceLines.Select(l => l.Date).ToList()),
            () => Assert.All(absenceLines, l => Assert.Equal(absenceType, l.TimeType)),
            () => Assert.All(absenceLines, l => Assert.Equal(7.00m, l.Hours)),
            () => Assert.Equal(154.00m, absenceLines.Sum(l => l.Hours)),
            // Closes +0.00 h: the closing equals the opening.
            () => Assert.Equal((decimal?)10.00m, result.OpeningFlexBalance),
            () => Assert.Equal((decimal?)10.00m, result.ClosingFlexBalance),
            // Every cut row is named: stored 7.4, credited 7.0.
            () => Assert.Equal(
                weekdays.Select(d => (d, absenceType, 7.4m, 7.0m)).ToList(),
                Clipped(result.ClippedAbsences).OrderBy(c => c.Date).ToList()));
    }

    /// <summary>
    /// <b>Kind: N (CI).</b> The same month for vacation: the calculation's export event and, after a recalculation of
    /// the month, the correction event both carry the 22 cut rows (r3.1 P-3, NR-1), as <c>clippedAbsences</c> with
    /// (date, type, stored, credited). Red conditions: <c>PayrollExportService</c> or <c>RetroactiveCorrectionService</c>
    /// leaves the member unset (the event then has no <c>clippedAbsences</c> key, an empty list here). None of the plan's
    /// CI-M0 mutations acts on these payroll events.
    /// </summary>
    [Fact]
    public async Task PayrollHalf_BothEventsCarryTheClipList()
    {
        const string employeeId = "EMP-S150-REG-EVENTS";
        var weekdays = JuneWeekdays();
        await SeedHkWeeklyNormFromJune1Async(35m);
        await SeedHkEmployeeForJuneAsync(employeeId, openingBalance: 10m);
        foreach (var day in weekdays)
            await SeedStoredAbsenceAsync(employeeId, day, AbsenceTypes.Vacation, 7.4m);
        var expected = weekdays.Select(d => (d, AbsenceTypes.Vacation, 7.4m, 7.0m)).ToList();

        var exported = await CalculateAndExportAsync(employeeId, "HK", Ok26, OrgId, Jun01, Jun30);
        AssertOk(exported);
        using (var exportEvent = await LatestEventAsync(employeeId, "PayrollExportGenerated"))
            Assert.Equal(expected, Clipped(exportEvent.RootElement).OrderBy(c => c.Date).ToList());

        var recalculated = await RecalculateAsync(employeeId, "HK", Ok26, OrgId, Jun01, Jun30);
        AssertOk(recalculated);
        using var correctionEvent = await LatestEventAsync(employeeId, "RetroactiveCorrectionRequested");
        Assert.Equal(expected, Clipped(correctionEvent.RootElement).OrderBy(c => c.Date).ToList());

        // The /recalculate response names the same rows as the event: date, code, stored, credited.
        // Red condition (15002-T/M-1): ClippedAbsences = newResult.ClippedAbsences dropped from RetroactiveCorrectionResult,
        // so the response has no clippedAbsences key and this list is empty.
        using var response = JsonDocument.Parse(recalculated.Json);
        Assert.Equal(expected, Clipped(response.RootElement).OrderBy(c => c.Date).ToList());
    }

    /// <summary>
    /// <b>Kind: N (CI).</b> A month with no clip (HK at 37 h, three vacation days stored at 7.4 h, each within its
    /// 7.4 h day): the <c>/recalculate</c> response has no <c>clippedAbsences</c> key at all (omitted when null, r3.1
    /// P-3). Red condition (15002-T/M-2): the response property is serialized as an empty list or as null.
    /// </summary>
    [Fact]
    public async Task PayrollHalf_NoClip_RecalculateResponseOmitsClippedAbsences()
    {
        const string employeeId = "EMP-S150-REG-NOCLIP";
        await SeedHkEmployeeForJuneAsync(employeeId, openingBalance: 10m);
        foreach (var day in JuneWeekdays().Take(3))
            await SeedStoredAbsenceAsync(employeeId, day, AbsenceTypes.Vacation, 7.4m);

        AssertOk(await CalculateAndExportAsync(employeeId, "HK", Ok26, OrgId, Jun01, Jun30));
        var recalculated = await RecalculateAsync(employeeId, "HK", Ok26, OrgId, Jun01, Jun30);

        AssertOk(recalculated);
        using var response = JsonDocument.Parse(recalculated.Json);
        Assert.False(response.RootElement.TryGetProperty("clippedAbsences", out _));
    }
}
