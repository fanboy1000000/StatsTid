using System.Text.Json;
using Npgsql;
using StatsTid.Tests.Regression.Config;
using StatsTid.Tests.Regression.Hosting;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S152 / 15222-T (AC-19, first half) — a fill unblocks a refused past month, end to end over the real Backend and
/// Payroll hosts.
///
/// <para>In plain terms: June 2026 holds a sick day, and HK's pay code for a sick day is missing from 1 May to 31 July.
/// Payroll refuses the month and says which days have no code. The administrator fills exactly those days with a code,
/// and the same export now succeeds, with the sick day's line under that code.</para>
///
/// <para><b>Kind GATE</b> (the fill route, and payroll's refusal from TASK-15220, do not exist on this branch's base).
/// Docker-gated, CI-pending.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class GapFillUnblocksPayrollTests : IClassFixture<FlexLedgerHostFixture>, IAsyncLifetime
{
    private const string Agreement = "HK";
    private const string FilledCode = "SLS_S152_FILL";

    private readonly FlexLedgerHostFixture _fx;
    private SkemaPayrollScenario _s = null!;

    public GapFillUnblocksPayrollTests(FlexLedgerHostFixture fixture) => _fx = fixture;

    public Task InitializeAsync()
    {
        _s = SkemaPayrollScenario.Create(_fx);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _s.DisposeAsync();

    /// <summary>
    /// <para><b>Red conditions.</b> Mutation: store the fill's <c>effective_from</c> as today: June stays without a
    /// code, so the second export is not 200.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task RefusedPastMonth_ExportsAfterTheFill_UnderTheFilledCode()
    {
        var employeeId = await _s.NewEmployeeAsync(Agreement);
        var plan = SkemaPayrollScenario.FullMonthPlan(sickDayAbsenceHours: 7.4m, workedOnSickDay: 0m, surplusOnTuesday: 0m);
        await _s.SaveAndSeedAsync(employeeId, Agreement, plan, "SICK_DAY");
        await _s.SeedApprovedJuneAsync(employeeId, Agreement);
        await CutSickDayCodeAsync(); // gap [2026-05-01, 2026-08-01)

        var refused = await _s.ExportJuneAsync(employeeId, Agreement);
        Assert.True((int)refused.Status == 422, $"expected 422, got {(int)refused.Status}: {refused.Json}");
        string from, to;
        using (var body = JsonDocument.Parse(refused.Json))
        {
            Assert.Equal("payroll-wage-type-unmapped", body.RootElement.GetProperty("kind").GetString());
            var line = Assert.Single(body.RootElement.GetProperty("unmappedLines").EnumerateArray());
            Assert.Equal("SICK_DAY", line.GetProperty("timeType").GetString());
            from = line.GetProperty("uncoveredFrom").GetString()!;
            to = line.GetProperty("uncoveredTo").GetString()!;
        }
        Assert.Equal(("2026-05-01", "2026-08-01"), (from, to));

        using var backend = new StatsTidWebApplicationFactory(_fx.ConnectionString);
        using var admin = GapFill.AdminClient(backend);
        var fill = await GapFill.FillAsync(admin, new Dictionary<string, object?>
        {
            ["timeType"] = "SICK_DAY",
            ["wageType"] = FilledCode,
            ["okVersion"] = "OK26",
            ["agreementCode"] = Agreement,
            ["position"] = "",
            ["effectiveFrom"] = from,
            ["effectiveTo"] = to,
        });
        await GapFill.AssertStatusAsync(201, fill);

        var exported = await _s.ExportJuneAsync(employeeId, Agreement);
        SkemaPayrollScenario.AssertOk(exported);
        var sickLine = Assert.Single(
            FlexLedgerHostFixture.ReadResult(exported.Json).ExportLines, l => l.SourceTimeType == "SICK_DAY");
        Assert.Equal((FilledCode, 7.40m), (sickLine.WageType, sickLine.Hours));
    }

    /// <summary>Ends the seeded HK OK26 sick-day mapping on 1 May 2026 and starts it again on 1 August 2026.</summary>
    private async Task CutSickDayCodeAsync()
    {
        await using var conn = _fx.Db.Create();
        await conn.OpenAsync();
        await using (var close = new NpgsqlCommand(
            """
            UPDATE wage_type_mappings SET effective_to = DATE '2026-05-01'
            WHERE time_type = 'SICK_DAY' AND ok_version = 'OK26' AND agreement_code = 'HK'
              AND position = '' AND effective_to IS NULL
            """, conn))
            Assert.Equal(1, await close.ExecuteNonQueryAsync());

        await using var reopen = new NpgsqlCommand(
            """
            INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, position, effective_from)
            VALUES ('SICK_DAY', 'SLS_0540', 'OK26', 'HK', '', DATE '2026-08-01')
            """, conn);
        Assert.Equal(1, await reopen.ExecuteNonQueryAsync());
    }
}
