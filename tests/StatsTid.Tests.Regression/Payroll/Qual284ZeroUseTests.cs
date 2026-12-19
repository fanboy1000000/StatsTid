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

    /// <summary>
    /// <b>Kind: F (CI); end to end, AC-0.3, r3.1 REF:275, R7.</b> The zero-use day through the real publish. On Wednesday
    /// 10 June 2026 an HK full-timer has a sick day of 3.7 h and a vacation day of 3.7 h, saved under the 37-hour norm (a 7.4 h
    /// day: the vacation row recorded at 3.7 / 7.4 = <b>0.5000</b> day, the year's use 0.5000); every other June weekday carries
    /// 3.7 h of work. A draft of HK/OK26 at 18.5 hours a week is published through the real route dated 1 June 2026, so the day
    /// is planned at 18.5 / 5 = 3.70 h; then payroll calculates June.
    ///
    /// <para><b>Expected values by hand.</b> Planned 3.70, worked 0, room 3.70. A day's rows share the room in the engine's order,
    /// sick before vacation: sick takes min(3.7, 3.70) = 3.7 and leaves 0, so vacation is allocated 0. The publish therefore
    /// re-derives the vacation row's use as 0 (a row allocated 0 on a covered day), moves the year's use from 0.5000 to 0, and
    /// records one <c>EntitlementBalanceRevalued</c> (trigger <c>CONFIG_PUBLISHED</c>, <c>usedDelta</c> -0.5000, the one
    /// replacement 0). Payroll then pays sick 3.7 h and writes NO vacation line, names the vacation row (stored 3.7, credited 0)
    /// in the clip list, and the month's flex agrees with the pay: the 10th counts for its 3.7 planned hours, so the month
    /// closes at its opening of 10.00.</para>
    ///
    /// <para><b>Red conditions.</b> On <c>784d8a39</c> the publish never re-derives, so the vacation row keeps 0.5000 and the
    /// year's use stays 0.5000 (the use assertions fail); payroll's absence call carries no configuration, so both rows are
    /// paid their stored 3.7 h (a VACATION line of 3.7 is emitted) and no clip list exists (the line and clip assertions fail).
    /// CI-M0: M-13 (the publish skips the re-derivation) leaves 0.5000 and no event, failing the use assertions and nothing
    /// after them; M-8 to M-12, M-36, M-37, M-40, M-45 and M-47 leave it green (their writers and gates are not on this path).
    /// Docker-gated; CI-pending, never locally green.</para>
    /// </summary>
    [Fact]
    public async Task Sick37Vacation37_Planned37_VacationZeroUseNoLineNamed()
    {
        const string employeeId = "EMP-S150-ZERO-USE-E2E";
        Assert.Equal(DayOfWeek.Wednesday, Wednesday10Jun.DayOfWeek);

        using var admin = AdminAt(PublishClock); // boots the Backend host before anyone is seeded (PAT-008)
        await SeedEmployeeAsync(employeeId, OrgId, "HK");
        foreach (var day in JuneWeekdays().Where(d => d != Wednesday10Jun))
            await SeedHoursOnAsync(employeeId, "HK", Ok26, day, 3.7m);
        await SeedStoredAbsenceAsync(employeeId, Wednesday10Jun, AbsenceTypes.SickDay, 3.7m);
        await SeedStoredAbsenceAsync(employeeId, Wednesday10Jun, AbsenceTypes.Vacation, 3.7m, feriedage: 0.5m);
        await SeedVacationBalanceAsync(employeeId, used: 0.5m);

        await CreateAndPublishAsync(admin, HkBody(18.5m), "2026-06-01");
        await SeedHkFlexAndApprovalsForJuneAsync(employeeId, openingBalance: 10m);

        // The publish re-derived the use: 0, and the year's use follows.
        Assert.Equal(
            new[] { (Wednesday10Jun, (decimal?)0m) },
            (await StoredUseAsync(employeeId, AbsenceTypes.Vacation)).ToArray());
        Assert.Equal(0m, await ScalarAsync<decimal>(
            "SELECT used FROM entitlement_balances WHERE employee_id = @e AND entitlement_type = 'VACATION' AND entitlement_year = 2025",
            ("e", employeeId)));
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE event_type = 'EntitlementBalanceRevalued' AND stream_id = @s",
            ("s", $"employee-{employeeId}")));
        using (var revalued = await LatestEventAsync(employeeId, "EntitlementBalanceRevalued"))
        {
            var p = revalued.RootElement;
            Assert.Multiple(
                () => Assert.Equal("CONFIG_PUBLISHED", p.GetProperty("triggerKind").GetString()),
                () => Assert.Equal(-0.5m, p.GetProperty("usedDelta").GetDecimal()),
                () => Assert.Equal(0m, p.GetProperty("replacements").EnumerateArray().Single().GetProperty("newFeriedage").GetDecimal()));
        }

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
