using System.Net;
using Npgsql;
using static StatsTid.Tests.Regression.Payroll.MissingPayCodeWorld;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S152 TASK-15220 (QUAL-304; PLAN C4) - two edges of the missing-pay-code refusal: the payout line a month before the
/// flex ledger drops anyway, and a month cut in two. Docker-gated: CI-pending, never run locally.
/// </summary>
[Trait("Category", "Docker")]
public sealed class MissingPayCodeEdgeTests : IAsyncLifetime
{
    private static readonly DateOnly Apr = new(2026, 4, 1);

    private MissingPayCodeWorld _w = null!;

    public async Task InitializeAsync() => _w = await MissingPayCodeWorld.CreateAsync();

    public async Task DisposeAsync() => await _w.DisposeAsync();

    /// <summary>
    /// The flex ledger starts in June, so April's flex is not tracked and the engine's 2 h payout line is dropped. It
    /// needs no pay code: with none, April still exports, without that line.
    ///
    /// <para><b>Guard conditions.</b> Mutation: remove the <c>if (untracked) linesWithoutCode.RemoveAll(…)</c> statement in
    /// <c>PeriodCalculationService.EvaluateAsync</c>: the export answers 422 and <c>AssertOk</c> trips.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task PayoutLineBeforeTheLedger_NeedsNoCode_MonthExports()
    {
        var fx = _w.Fixture;
        var employeeId = "EMP-S152-" + Guid.NewGuid().ToString("N")[..10];
        await fx.SeedEmployeeAsync(employeeId);
        await fx.SeedLedgerRecordAsync(employeeId, SkemaPayrollScenario.June, closing: 1m);
        await fx.SeedApprovedMonthAsync(employeeId, Apr);
        await fx.SeedWeekdayHoursAsync(employeeId, Apr, new DateOnly(2026, 4, 30));
        fx.Engine.Configure(employeeId, Apr, closing: 5m, payoutHours: 2m, aboveCapAction: "PAY_1_1");
        await _w.DeleteGeneralCodeAsync("FLEX_PAYOUT", FlexLedgerHostFixture.Agreement);

        var response = await fx.CalculateAndExportMonthAsync(employeeId, Apr);

        SkemaPayrollScenario.AssertOk(response);
        var result = FlexLedgerHostFixture.ReadResult(response.Json);
        Assert.Contains(result.RuleResults.SelectMany(r => r.LineItems), l => l.TimeType == "FLEX_PAYOUT");
        Assert.NotEmpty(result.ExportLines);
        Assert.DoesNotContain(result.ExportLines, l => l.SourceTimeType == "FLEX_PAYOUT");
    }

    /// <summary>
    /// A part-time change on 16 June cuts the month in two, so the code is looked up on 1 and 16 June. With both days in
    /// one gap the combination is named once; with a code from 5 to 9 June between them, each gap is named, earliest first.
    ///
    /// <para><b>Guard conditions.</b> Mutations in <c>PeriodCalculationService.UnmappedRefusalAsync</c>: drop the
    /// <c>.Distinct()</c> on the built list, and the first refusal names the gap twice; order <c>UncoveredFrom</c>
    /// descending, and the second refusal's two lines change places.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task SplitMonth_OneGapIsNamedOnce_TwoGapsAreNamedInOrder()
    {
        var employeeId = await _w.NewEmployeeAsync("HK");
        await _w.SeedJuneHoursAsync(employeeId, "HK");
        await _w.Skema.SeedApprovedJuneAsync(employeeId, "HK");
        await ChangePartTimeFractionAsync(employeeId, 0.8m, new DateOnly(2026, 6, 16));
        await _w.CloseGeneralCodeAsync("NORMAL_HOURS", "HK", new DateOnly(2026, 5, 1));

        AssertRefused(await _w.Skema.ExportJuneAsync(employeeId, "HK"), employeeId,
            new Line("NORMAL_HOURS", "HK", Ok26, "", "2026-05-01", null));

        await _w.AddCodeAsync("NORMAL_HOURS", "SLS_0110", "HK", "", new DateOnly(2026, 6, 5));
        await _w.CloseGeneralCodeAsync("NORMAL_HOURS", "HK", new DateOnly(2026, 6, 10));

        AssertRefused(await _w.Skema.ExportJuneAsync(employeeId, "HK"), employeeId,
            new Line("NORMAL_HOURS", "HK", Ok26, "", "2026-05-01", "2026-06-05"),
            new Line("NORMAL_HOURS", "HK", Ok26, "", "2026-06-10", null));
    }

    /// <summary>Closes the live profile row on <paramref name="from"/> and opens a copy of it with the new fraction.</summary>
    private async Task ChangePartTimeFractionAsync(string employeeId, decimal fraction, DateOnly from)
    {
        await using var conn = _w.Fixture.Db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "UPDATE employee_profiles SET effective_to = @from WHERE employee_id = @e AND effective_to IS NULL", conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("from", from);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());

        await using var insert = new NpgsqlCommand(
            """
            INSERT INTO employee_profiles (employee_id, part_time_fraction, position, effective_from, employment_category)
            SELECT employee_id, @f, position, @from, employment_category
            FROM employee_profiles WHERE employee_id = @e AND effective_to = @from
            """, conn);
        insert.Parameters.AddWithValue("e", employeeId);
        insert.Parameters.AddWithValue("f", fraction);
        insert.Parameters.AddWithValue("from", from);
        Assert.Equal(1, await insert.ExecuteNonQueryAsync());
    }
}
