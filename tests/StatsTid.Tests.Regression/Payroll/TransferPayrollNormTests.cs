using System.Text.Json;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S148 / TASK-14828-T (AC-C13a pay half; R9 of TASK-14822's Step 5a cycle 1; C2-R5 of its cycle 2) - what a transfer does
/// to pay.
///
/// <para>
/// <b>In plain language.</b> Mette (HK) works at STY01 and moves to STY02 on Monday 15 June 2026. Each institution may
/// have its own local agreement profile, so June is priced in two parts, each under its own institution's profile. A
/// transfer that changes nothing else (the same agreement, no profiles) must not move one øre: June's totals are the same
/// with and without it. A recalculation after such a transfer reissues the month part by part (S153, QUAL-347): the
/// old part to 0 and the new parts in, with the month's total unchanged.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class TransferPayrollNormTests : DatedPayrollFixture
{
    private const string FromOrg = "STY01";
    private const string ToOrg = "STY02";

    private static readonly DateOnly Jun01 = new(2026, 6, 1);
    private static readonly DateOnly Jun14 = new(2026, 6, 14);
    private static readonly DateOnly Jun15 = new(2026, 6, 15);
    private static readonly DateOnly Jun22 = new(2026, 6, 22);
    private static readonly DateOnly Jun30 = new(2026, 6, 30);

    /// <summary>
    /// <b>Kind F (CI).</b> AC-C13a, pay half. STY01's HK/OK26 local profile has a weekly norm of 30 h and STY02's 32 h (both
    /// open from Monday 4 May 2026). An HK full-timer in STY01 moves to STY02 on Monday 15 June 2026 (the split is
    /// TASK-14822-T's fact); 7.4 h on every June weekday, June APPROVED. <c>calculate-and-export</c> June answers 200; the month
    /// is two parts (1-14 and 15-30 June) and the norm figure is <b>136.80</b> h: 10 weekdays at STY01's 30 / 5 = 6.00 plus 12
    /// weekdays at STY02's 32 / 5 = 6.40.
    ///
    /// <para>
    /// <b>Red conditions</b> (Docker-gated; CI-pending; argued statically). Before the stack no local profile reached pay: both
    /// parts were priced at the compiled 37 h, so the norm total is 162.80 and the 136.80 assertion fails. Priced
    /// with one institution's profile for the whole month it would be 30 or 32 h throughout (132.00 or 140.80).
    /// </para>
    /// </summary>
    [Fact]
    public async Task EachPartResolvesItsOwnInstitutionsProfile()
    {
        const string employeeId = "EMP-S148-PAY-TRANSFER-NORM";
        await SeedEmployeeAsync(employeeId, FromOrg, "HK");
        await SeedLocalProfileAsync(FromOrg, 30m);
        await SeedLocalProfileAsync(ToOrg, 32m);
        await RecordTransferAsync(employeeId, Jun15);
        await SeedWeekdayHoursAsync(employeeId, "HK", Ok26, Jun01, Jun30);
        await SeedApprovedMonthAsync(employeeId, FromOrg, "HK", Ok26, Jun01, Jun30);

        var response = await CalculateAndExportAsync(employeeId, "HK", Ok26, ToOrg, Jun01, Jun30);

        AssertOk(response);
        Assert.Equal(new[] { (Jun01, Jun14), (Jun15, Jun30) }, (await ManifestSegmentsAsync(employeeId)).ToArray());
        Assert.Equal(136.80m, NormTotal(ReadResult(response.Json)));
    }

    /// <summary>
    /// <b>Kind R (CI).</b> R9. Two HK full-timers with the same recorded hours (7.4 h on each June weekday and 9.4 h on Monday
    /// 22 June, 2.00 h above the day norm), neither institution having a local profile: employee A
    /// stays in STY01 all June; employee B moves to STY02 on Monday 15 June 2026 and nothing else changes. Both Junes are
    /// calculated. B's month is cut at the 15th (two segments; A's has one) and the two months' export lines have equal totals:
    /// per wage type, equal hours and equal amounts, with NORMAL_HOURS (SLS_0110) present and OVERTIME_50 (SLS_0210) absent. A
    /// pure transfer split moves no amount.
    ///
    /// <para>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20, S1-3: no weekly overtime line, so no SLS_0210; the 2.00 h are flex). Docker-gated,
    /// CI-pending. The invariance is kept: the two months' export totals are equal per wage type. By hand: June 2026 has 22
    /// weekdays and no weekday holiday (Whit Monday was 25 May); NORMAL_HOURS totals 21 x 7.40 + 9.40 = <b>164.80</b> h for
    /// each employee, and each month's flex is <b>+2.00</b> (not exposed by the host result). The old premise that a
    /// transfer must not judge a week twice no longer has a line to carry it.
    /// </para>
    ///
    /// <para>
    /// <b>Product code between the two readings:</b> each month is a real calculation by the real engine; the transfer
    /// changes only B's plan. <b>Red conditions.</b> R: green before the stack as well (the split did not exist, the totals were
    /// equal trivially); the two-segment assertion is what proves B's calculation saw the transfer. It fails if the split
    /// priced a part differently (a part dropped, a context day counted twice, a week judged twice).
    /// </para>
    /// </summary>
    [Fact]
    public async Task PureTransferSplit_JuneLineTotalsEqualWithAndWithoutTheTransfer()
    {
        const string stays = "EMP-S148-PAY-R9-STAYS";
        const string moves = "EMP-S148-PAY-R9-MOVES";
        foreach (var employeeId in new[] { stays, moves })
        {
            await SeedEmployeeAsync(employeeId, FromOrg, "HK");
            await SeedWeekdayHoursAsync(employeeId, "HK", Ok26, Jun01, Jun22.AddDays(-1));
            await SeedHoursOnAsync(employeeId, "HK", Ok26, Jun22, 9.4m); // Monday 22 June, 2.0 h above the day norm
            await SeedWeekdayHoursAsync(employeeId, "HK", Ok26, Jun22.AddDays(1), Jun30);
            await SeedApprovedMonthAsync(employeeId, FromOrg, "HK", Ok26, Jun01, Jun30);
        }
        await RecordTransferAsync(moves, Jun15);

        var a = await CalculateAndExportAsync(stays, "HK", Ok26, FromOrg, Jun01, Jun30);
        var b = await CalculateAndExportAsync(moves, "HK", Ok26, ToOrg, Jun01, Jun30);

        AssertOk(a);
        AssertOk(b);
        Assert.Single(await ManifestSegmentsAsync(stays));
        Assert.Equal(2, (await ManifestSegmentsAsync(moves)).Count);
        var totalsA = LineTotals(ReadResult(a.Json));
        var totalsB = LineTotals(ReadResult(b.Json));
        Assert.Contains("SLS_0110", totalsA.Keys);
        Assert.DoesNotContain("SLS_0210", totalsA.Keys); // S150 TASK-15030-T: re-pinned (was Contains: the week of 22-28 June paid OVERTIME_50 2.00)
        Assert.Equal(164.80m, totalsA["SLS_0110"].Hours);
        Assert.Equal(164.80m, totalsB["SLS_0110"].Hours);
        Assert.Equal(totalsA, totalsB);
    }

    /// <summary>
    /// <b>P-13, P-13c (QUAL-347; plan contract C4).</b> June 2026 is exported for an HK full-timer in STY01, then a transfer
    /// to STY02 effective Monday 15 June 2026 is recorded (it changes nothing else), then a GlobalAdmin's
    /// <c>POST /api/payroll/recalculate</c> of June runs. A line is identified by pay code, part start, part end, OK version
    /// and pay type, so the correction has THREE lines, ordered by part start then part end: 1-14 June 0 to 74.00 h (10
    /// weekdays at 7.4), 1-30 June 162.80 to 0 h (22 weekdays), 15-30 June 0 to 88.80 h (12 weekdays). The differences add up
    /// to 0 and no øre moves; the event's <c>totalDifferenceHours</c>, the change per pay code over the month, is 0. The
    /// recalculation's own manifest has two segments, which proves it saw the transfer.
    ///
    /// <para>
    /// <b>Red conditions.</b> Today lines are grouped by pay code alone and June's total is unchanged, so
    /// <c>correctionLines</c> is empty: "Assert.Equal() Failure: Collections differ ... Actual: []". Mutation
    /// afterwards: add the lines' absolute differences into the event's total: 325.60, not 0.
    /// </para>
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task RecalculateAfterAPureTransfer_ReissuesTheMonthPartByPart()
    {
        const string employeeId = "EMP-S148-PAY-C2R5";
        await SeedEmployeeAsync(employeeId, FromOrg, "HK");
        await SeedWeekdayHoursAsync(employeeId, "HK", Ok26, Jun01, Jun30);
        await SeedApprovedMonthAsync(employeeId, FromOrg, "HK", Ok26, Jun01, Jun30);

        var exported = await CalculateAndExportAsync(employeeId, "HK", Ok26, FromOrg, Jun01, Jun30);
        AssertOk(exported);
        Assert.Single(await ManifestSegmentsAsync(employeeId));
        var heldAmount = ReadResult(exported.Json).ExportLines.Sum(l => l.Amount);

        await RecordTransferAsync(employeeId, Jun15);
        var recalculated = await RecalculateAsync(employeeId, "HK", Ok26, ToOrg, Jun01, Jun30);

        AssertOk(recalculated);
        using var doc = JsonDocument.Parse(recalculated.Json);
        var lines = doc.RootElement.GetProperty("correctionLines")
            .Deserialize<List<StatsTid.SharedKernel.Models.CorrectionExportLine>>(
                new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal(
            new[]
            {
                (Jun01, Jun14, 0m, 74.00m, 74.00m),
                (Jun01, Jun30, 162.80m, 0m, -162.80m),
                (Jun15, Jun30, 0m, 88.80m, 88.80m),
            },
            lines.Select(l => (l.PeriodStart, l.PeriodEnd, l.OriginalHours, l.CorrectedHours, l.DifferenceHours)).ToArray());
        Assert.All(lines, l => Assert.Equal(("SLS_0110", "OK26", "NORMAL_HOURS"), (l.WageType, l.OkVersion, l.SourceTimeType)));
        Assert.Equal(0m, lines.Sum(l => l.DifferenceHours));
        Assert.Equal(0m, lines.Sum(l => l.DifferenceAmount));
        Assert.Equal(heldAmount, lines.Single(l => l.PeriodEnd == Jun30 && l.PeriodStart == Jun01).OriginalAmount);
        Assert.Equal(2, (await ManifestSegmentsAsync(employeeId)).Count);
        Assert.Equal(0m, await CorrectionEventTotalHoursAsync(employeeId));
    }

    private async Task<decimal> CorrectionEventTotalHoursAsync(string employeeId)
    {
        await using var conn = new Npgsql.NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new Npgsql.NpgsqlCommand(
            """
            SELECT (event_payload ->> 'totalDifferenceHours')::numeric FROM outbox_events
            WHERE event_type = 'RetroactiveCorrectionRequested' AND stream_id LIKE @s
            ORDER BY outbox_id DESC LIMIT 1
            """, conn);
        cmd.Parameters.AddWithValue("s", $"retro-correction-{employeeId}-%");
        return (decimal)(await cmd.ExecuteScalarAsync())!;
    }

    private static SortedDictionary<string, (decimal Hours, decimal Amount)> LineTotals(StatsTid.SharedKernel.Models.PeriodCalculationResult result) =>
        new(result.ExportLines
            .GroupBy(l => l.WageType)
            .ToDictionary(g => g.Key, g => (g.Sum(l => l.Hours), g.Sum(l => l.Amount))));

    private Task SeedLocalProfileAsync(string orgId, decimal weeklyNorm) =>
        ExecAsync(
            """
            INSERT INTO local_agreement_profiles (
                profile_id, org_id, agreement_code, ok_version,
                effective_from, effective_to,
                weekly_norm_hours,
                max_overtime_hours_per_period, overtime_requires_pre_approval,
                created_by)
            VALUES (
                gen_random_uuid(), @org, 'HK', 'OK26',
                DATE '2026-05-04', NULL,
                @norm, NULL, NULL,
                'admin1')
            """,
            ("org", orgId), ("norm", weeklyNorm));

    /// <summary>A transfer to STY02 effective <paramref name="effectiveFrom"/>, written by SQL as the route's row shape (end-exclusive close, successor row, <c>users.primary_org_id</c>).</summary>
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
