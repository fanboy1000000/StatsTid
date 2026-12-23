using System.Text.Json;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S153 / TASK-15312-T (QUAL-347; REF section 3; plan contract C4; P-13, P-13c) - a correction compares an exported month
/// PART BY PART, through <c>POST /api/payroll/recalculate</c>.
///
/// <para>
/// <b>In plain language.</b> A month is cut into parts when something changes inside it, for example a transfer. Payroll
/// holds the hours of each part under five facts: pay code, the part's first and last day, the OK version (agreement
/// period) and the pay type. A correction must say what changed under each of them, even when the month's total is the same.
/// </para>
///
/// <para>
/// HK full-timer, June 2026 (22 weekdays, 7.4 h each = 162.80 h; 1-14 June holds 10 weekdays = 74.00 h and 15-30 June holds
/// 12 = 88.80 h), pay code <c>SLS_0110</c>, OK26. The expected lines are REF's arithmetic, never read from the code.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class CorrectionByPartHostTests : DatedPayrollFixture
{
    private const string FromOrg = "STY01";
    private const string ToOrg = "STY02";
    private const string Normal = "NORMAL_HOURS";

    private static readonly DateOnly Jun01 = new(2026, 6, 1);
    private static readonly DateOnly Jun10 = new(2026, 6, 10); // Wednesday
    private static readonly DateOnly Jun12 = new(2026, 6, 12); // Friday
    private static readonly DateOnly Jun14 = new(2026, 6, 14);
    private static readonly DateOnly Jun15 = new(2026, 6, 15); // Monday
    private static readonly DateOnly Jun22 = new(2026, 6, 22); // Monday
    private static readonly DateOnly Jun30 = new(2026, 6, 30);

    /// <summary>
    /// REF's worked example, correction 1 (P-13, P-13c): a transfer on 15 June was recorded BEFORE June was exported, then
    /// 2 hours move from 12 June (7.4 to 5.4) to 15 June (7.4 to 9.4). Payroll holds 1-14: 74.00 and 15-30: 88.80; the
    /// correction must say 74.00 to 72.00 and 88.80 to 90.80. The month is 162.80 h before and after, so the event's
    /// <c>totalDifferenceHours</c> is 0 (it keeps the change per pay code over the month).
    ///
    /// <para>
    /// <b>Red conditions.</b> Today the diff groups by pay code alone and June's total is unchanged, so
    /// <c>correctionLines</c> is empty: "Assert.Equal() Failure: Collections differ ... Actual: []". Mutation afterwards:
    /// sum the lines' differences (absolute) into the event instead of the month's change: 4.00, not 0.
    /// </para>
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task HoursMovedBetweenTwoParts_GivesOneLinePerPart_AndTheEventTotalStaysZero()
    {
        const string employeeId = "EMP-S153-BYPART-MOVE";
        await SeedEmployeeAsync(employeeId, FromOrg, "HK");
        await RecordTransferAsync(employeeId, Jun15);
        await SeedWeekdayHoursAsync(employeeId, "HK", Ok26, Jun01, Jun30);
        await SeedApprovedMonthAsync(employeeId, FromOrg, "HK", Ok26, Jun01, Jun30);
        var exported = await ExportAsync(employeeId);
        Assert.Equal(
            new[] { (Jun01, Jun14, 74.00m), (Jun15, Jun30, 88.80m) },
            exported.Where(l => l.SourceTimeType == Normal)
                .GroupBy(l => (l.PeriodStart, l.PeriodEnd))
                .OrderBy(g => g.Key.PeriodStart)
                .Select(g => (g.Key.PeriodStart, g.Key.PeriodEnd, g.Sum(l => l.Hours)))
                .ToArray());

        await SetHoursAsync(employeeId, Jun12, 5.4m);
        await SetHoursAsync(employeeId, Jun15, 9.4m);
        var lines = await RecalculateJuneAsync(employeeId, ToOrg);

        Assert.Equal(
            new[]
            {
                ("SLS_0110", Jun01, Jun14, "OK26", Normal, 74.00m, 72.00m, -2.00m),
                ("SLS_0110", Jun15, Jun30, "OK26", Normal, 88.80m, 90.80m, 2.00m),
            },
            lines.Select(Shape).ToArray());
        AssertAmountsAgreeWithHeld(exported, lines);
        var evt = await LatestCorrectionEventAsync(employeeId);
        Assert.Equal(2, evt.GetProperty("correctionLineCount").GetInt32());
        Assert.Equal(0m, evt.GetProperty("totalDifferenceHours").GetDecimal());
    }

    /// <summary>
    /// P-13: a sick day turned into parental leave. <c>SICK_DAY</c> and <c>PARENTAL_LEAVE</c> share pay code
    /// <c>SLS_0540</c>, so only the pay type tells them apart. 10 June is sick (7.4 h, no work), the other weekdays worked;
    /// the correction must take the sick 7.40 h away and add 7.40 h of parental leave, ordered by pay type (ordinal:
    /// PARENTAL_LEAVE before SICK_DAY). The month's total per pay code is unchanged, so the event's total is 0.
    ///
    /// <para>
    /// <b>Red conditions.</b> Today the two lines are summed under <c>SLS_0540</c>, nothing differs, and
    /// <c>correctionLines</c> is empty: "Assert.Equal() Failure: Collections differ ... Actual: []". Mutation afterwards:
    /// leave the pay type out of the key: empty again.
    /// </para>
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task SickDayBecomesParentalLeave_SamePayCode_GivesTwoLines()
    {
        const string employeeId = "EMP-S153-BYPART-ABSENCE";
        await SeedEmployeeAsync(employeeId, FromOrg, "HK");
        await SeedWeekdayHoursAsync(employeeId, "HK", Ok26, Jun01, Jun10.AddDays(-1));
        await SeedWeekdayHoursAsync(employeeId, "HK", Ok26, Jun10.AddDays(1), Jun30);
        await SeedSickDayAsync(employeeId, Jun10);
        await SeedApprovedMonthAsync(employeeId, FromOrg, "HK", Ok26, Jun01, Jun30);
        var exported = await ExportAsync(employeeId);
        var sick = Assert.Single(exported, l => l.SourceTimeType == "SICK_DAY");
        Assert.Equal(("SLS_0540", 7.4m), (sick.WageType, sick.Hours));

        await ExecAsync(
            "UPDATE absences_projection SET absence_type = 'PARENTAL_LEAVE' WHERE employee_id = @e AND date = @d",
            ("e", employeeId), ("d", Jun10));
        var lines = await RecalculateJuneAsync(employeeId, FromOrg);

        Assert.Equal(
            new[]
            {
                ("SLS_0540", Jun01, Jun30, "OK26", "PARENTAL_LEAVE", 0m, 7.40m, 7.40m),
                ("SLS_0540", Jun01, Jun30, "OK26", "SICK_DAY", 7.40m, 0m, -7.40m),
            },
            lines.Select(Shape).ToArray());
        AssertAmountsAgreeWithHeld(exported, lines);
        var evt = await LatestCorrectionEventAsync(employeeId);
        Assert.Equal(0m, evt.GetProperty("totalDifferenceHours").GetDecimal());
    }

    /// <summary>
    /// P-13c, a real change: 2 hours are added to Monday 22 June after June was exported. One line for the one part,
    /// 162.80 to 164.80, and the event's total is 2.
    ///
    /// <para>
    /// <b>Guard</b> (green today). <b>Mutation</b> that must fail it: write 0 into <c>TotalDifferenceHours</c> always.
    /// </para>
    /// </summary>
    [Fact]
    [Trait("S153", "GUARD")]
    public async Task RealChangeOfTwoHours_EventTotalIsTwo()
    {
        const string employeeId = "EMP-S153-BYPART-REAL";
        await SeedEmployeeAsync(employeeId, FromOrg, "HK");
        await SeedWeekdayHoursAsync(employeeId, "HK", Ok26, Jun01, Jun30);
        await SeedApprovedMonthAsync(employeeId, FromOrg, "HK", Ok26, Jun01, Jun30);
        await ExportAsync(employeeId);

        await SetHoursAsync(employeeId, Jun22, 9.4m);
        var lines = await RecalculateJuneAsync(employeeId, FromOrg);

        var line = Assert.Single(lines);
        Assert.Equal(("SLS_0110", Jun01, Jun30, "OK26", Normal, 162.80m, 164.80m, 2.00m), Shape(line));
        var evt = await LatestCorrectionEventAsync(employeeId);
        Assert.Equal(2.00m, evt.GetProperty("totalDifferenceHours").GetDecimal());
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private static (string, DateOnly, DateOnly, string, string?, decimal, decimal, decimal) Shape(CorrectionExportLine l) =>
        (l.WageType, l.PeriodStart, l.PeriodEnd, l.OkVersion, l.SourceTimeType,
            l.OriginalHours, l.CorrectedHours, l.DifferenceHours);

    /// <summary>Each line's "original" is what the export sent under its key (0 for a new key), and the difference is
    /// corrected minus original (REF section 3).</summary>
    private static void AssertAmountsAgreeWithHeld(
        IReadOnlyList<PayrollExportLine> exported, IReadOnlyList<CorrectionExportLine> lines)
    {
        foreach (var line in lines)
        {
            var held = exported
                .Where(e => e.WageType == line.WageType && e.PeriodStart == line.PeriodStart
                    && e.PeriodEnd == line.PeriodEnd && e.OkVersion == line.OkVersion
                    && e.SourceTimeType == line.SourceTimeType)
                .Sum(e => e.Amount);
            Assert.Equal(held, line.OriginalAmount);
            Assert.Equal(line.CorrectedAmount - line.OriginalAmount, line.DifferenceAmount);
        }
    }

    private async Task<IReadOnlyList<PayrollExportLine>> ExportAsync(string employeeId)
    {
        var response = await CalculateAndExportAsync(employeeId, "HK", Ok26, FromOrg, Jun01, Jun30);
        AssertOk(response);
        return ReadResult(response.Json).ExportLines;
    }

    private async Task<IReadOnlyList<CorrectionExportLine>> RecalculateJuneAsync(string employeeId, string orgId)
    {
        var response = await RecalculateAsync(employeeId, "HK", Ok26, orgId, Jun01, Jun30);
        AssertOk(response);
        using var doc = JsonDocument.Parse(response.Json);
        return doc.RootElement.GetProperty("correctionLines")
            .Deserialize<List<CorrectionExportLine>>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    private async Task<JsonElement> LatestCorrectionEventAsync(string employeeId)
    {
        await using var conn = new Npgsql.NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new Npgsql.NpgsqlCommand(
            """
            SELECT event_payload::text FROM outbox_events
            WHERE event_type = 'RetroactiveCorrectionRequested' AND stream_id LIKE @s
            ORDER BY outbox_id DESC LIMIT 1
            """, conn);
        cmd.Parameters.AddWithValue("s", $"retro-correction-{employeeId}-%");
        var payload = (string?)await cmd.ExecuteScalarAsync()
            ?? throw new Xunit.Sdk.XunitException($"no correction event for {employeeId}");
        using var doc = JsonDocument.Parse(payload);
        return doc.RootElement.Clone();
    }

    private Task SetHoursAsync(string employeeId, DateOnly day, decimal hours) =>
        ExecAsync(
            "UPDATE time_entries_projection SET hours = @h WHERE employee_id = @e AND date = @d",
            ("h", hours), ("e", employeeId), ("d", day));

    private Task SeedSickDayAsync(string employeeId, DateOnly day) =>
        ExecAsync(
            """
            INSERT INTO absences_projection
                (event_id, employee_id, date, absence_type, hours, feriedage,
                 agreement_code, ok_version, occurred_at, outbox_id)
            VALUES (gen_random_uuid(), @e, @d, 'SICK_DAY', 7.4, 1.0, 'HK', 'OK26', NOW(), 9100000)
            """,
            ("e", employeeId), ("d", day));

    /// <summary>A transfer to STY02 effective <paramref name="effectiveFrom"/>, written by SQL as the route's row shape
    /// (end-exclusive close, successor row, <c>users.primary_org_id</c>), as in <c>TransferPayrollNormTests</c>.</summary>
    private async Task RecordTransferAsync(string employeeId, DateOnly effectiveFrom)
    {
        await ExecAsync(
            "UPDATE user_organisations SET effective_to = @d WHERE user_id = @u AND effective_to IS NULL",
            ("d", effectiveFrom), ("u", employeeId));
        await ExecAsync(
            """
            INSERT INTO user_organisations (assignment_id, user_id, org_id, effective_from, effective_to, version)
            VALUES (gen_random_uuid(), @u, @o, @d, NULL, 2)
            """, ("u", employeeId), ("o", ToOrg), ("d", effectiveFrom));
        await ExecAsync("UPDATE users SET primary_org_id = @o WHERE user_id = @u", ("o", ToOrg), ("u", employeeId));
    }
}
