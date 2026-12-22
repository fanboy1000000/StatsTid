using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Regression.Overtime;
using static StatsTid.Tests.Regression.Payroll.MissingPayCodeWorld;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S152 TASK-15220 (QUAL-304; PLAN C4) - the edges of the missing-pay-code refusal: the payout line before and after the flex
/// ledger starts, a month cut in two, a row that covers no day, codes edited while a month is calculated, a replay, and
/// the AC variants' own codes. Docker-gated: CI-pending, never run locally.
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
    /// The other side of that exception: June's flex IS tracked, so its 2 h payout line needs a code. With none the export
    /// is refused naming <c>FLEX_PAYOUT</c> and nothing is recorded; with the code back the same export holds the line.
    ///
    /// <para><b>Guard conditions.</b> Mutation: in <c>PeriodCalculationService.EvaluateAsync</c> drop the
    /// <c>if (untracked)</c> before <c>linesWithoutCode.RemoveAll(…)</c> and keep the <c>RemoveAll</c>: the export answers
    /// 200 without the payout line and the refusal assertion trips.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task PayoutLineInATrackedMonth_WithoutACode_IsRefused_NothingRecorded()
    {
        var fx = _w.Fixture;
        var june = SkemaPayrollScenario.June;
        var employeeId = "EMP-S152-" + Guid.NewGuid().ToString("N")[..10];
        await fx.SeedEmployeeAsync(employeeId);
        await fx.SeedApprovedMonthAsync(employeeId, june);
        await fx.SeedWeekdayHoursAsync(employeeId, june, SkemaPayrollScenario.JuneEnd);
        fx.Engine.Configure(employeeId, june, closing: 5m, payoutHours: 2m, aboveCapAction: "PAY_1_1");
        await _w.DeleteGeneralCodeAsync("FLEX_PAYOUT", "HK");
        var before = await _w.RecordedAsync(employeeId);

        AssertRefused(await fx.CalculateAndExportMonthAsync(employeeId, june), employeeId,
            new Line("FLEX_PAYOUT", "HK", Ok26, "", null, null));
        Assert.Equal(before, await _w.RecordedAsync(employeeId));

        await _w.AddCodeAsync("FLEX_PAYOUT", "SLS_0610", "HK", "", new DateOnly(2020, 1, 1));
        var accepted = await fx.CalculateAndExportMonthAsync(employeeId, june);
        SkemaPayrollScenario.AssertOk(accepted);
        var line = Assert.Single(
            FlexLedgerHostFixture.ReadResult(accepted.Json).ExportLines, l => l.SourceTimeType == "FLEX_PAYOUT");
        Assert.Equal(2m, line.Hours);
    }

    /// <summary>
    /// A code created and deleted on one day leaves a row that covers no day. Two of them inside a gap, one before the day
    /// looked up (1 June) and one after it, do not move the gap's dates.
    ///
    /// <para><b>Guard conditions.</b> Mutation: delete the line
    /// <c>AND (m.effective_to IS NULL OR m.effective_to > m.effective_from)</c> in
    /// <c>PayrollMappingService.GetWageTypesAtAsync</c>: the gap reads 20 May to 20 June.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task ARowThatCoversNoDay_DoesNotMoveTheGap()
    {
        var employeeId = await JuneWithoutNormalHoursCodeAsync();
        foreach (var day in new[] { new DateOnly(2026, 5, 20), new DateOnly(2026, 6, 20) })
        {
            await _w.AddCodeAsync("NORMAL_HOURS", "SLS_0110", "HK", "", day);
            await _w.CloseGeneralCodeAsync("NORMAL_HOURS", "HK", day);
        }

        AssertRefused(await _w.Skema.ExportJuneAsync(employeeId, "HK"), employeeId,
            new Line("NORMAL_HOURS", "HK", Ok26, "", "2026-05-01", null));
    }

    /// <summary>
    /// Codes are added for past days while a month is calculated. The export is held at its read of the codes by a table
    /// lock; a second lock queues behind it; the first lets go, so the export's read is served before the second, which
    /// then adds codes for 10 to 19 May, 1 to 9 June and 15 to 19 June. The refusal names the gap as it was when the codes
    /// were read, open from 1 May. PostgreSQL serves lock requests in order, so no timing is involved.
    ///
    /// <para><b>Red conditions.</b> When the gap is read by a statement of its own, after the lookup
    /// (<c>git checkout 3ac41dfa -- src</c>), it answers 20 May to 15 June: a gap that existed at no moment, because 1 to
    /// 9 June got their code together with the rest.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task CodesAddedDuringTheCalculation_TheGapIsTheOneTheLookupSaw()
    {
        var employeeId = await JuneWithoutNormalHoursCodeAsync();
        var gap = new Line("NORMAL_HOURS", "HK", Ok26, "", "2026-05-01", null);
        // Boots the hosts, whose start-up may read the table, before it is locked.
        AssertRefused(await _w.Skema.ExportJuneAsync(employeeId, "HK"), employeeId, gap);

        await using var first = _w.Fixture.Db.Create();
        await first.OpenAsync();
        await using var firstTx = await first.BeginTransactionAsync();
        await LockCodesAsync(first, firstTx);
        var export = _w.Skema.ExportJuneAsync(employeeId, "HK");
        await WaitForWaiterAsync("AccessShareLock", export);

        await using var second = _w.Fixture.Db.Create();
        await second.OpenAsync();
        await using var secondTx = await second.BeginTransactionAsync();
        var secondLock = LockCodesAsync(second, secondTx);
        await WaitForWaiterAsync("AccessExclusiveLock", secondLock);

        await firstTx.CommitAsync();
        await secondLock;
        await using (var add = new NpgsqlCommand(
            """
            INSERT INTO wage_type_mappings
                (time_type, wage_type, ok_version, agreement_code, position, effective_from, effective_to)
            VALUES ('NORMAL_HOURS', 'SLS_0110', 'OK26', 'HK', '', '2026-05-10', '2026-05-20'),
                   ('NORMAL_HOURS', 'SLS_0110', 'OK26', 'HK', '', '2026-06-01', '2026-06-10'),
                   ('NORMAL_HOURS', 'SLS_0110', 'OK26', 'HK', '', '2026-06-15', '2026-06-20')
            """, second, secondTx))
            Assert.Equal(3, await add.ExecuteNonQueryAsync());
        await secondTx.CommitAsync();

        AssertRefused(await export, employeeId, gap);
        SkemaPayrollScenario.AssertOk(await _w.Skema.ExportJuneAsync(employeeId, "HK")); // 1 June has its code now
    }

    /// <summary>
    /// A month with a sick day is exported and the sick-day code removed. The replay's lines are the exported ones without
    /// the sick-day line and with nothing in its place, although the rules still produced it, and one warning says so.
    ///
    /// <para><b>Guard conditions.</b> Mutations in <c>PeriodCalculationService</c>: delete the <c>LogWarning</c> call in
    /// <c>EvaluateAsync</c>, and the warning assertion trips; give the line a made-up code instead of <c>continue</c> in
    /// <c>MapSegmentToExportLines</c>, and the line comparison trips.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task Replay_LeavesTheLineWithoutACodeOut_AndLogsIt()
    {
        var employeeId = await _w.NewEmployeeAsync("HK");
        await _w.SaveAbsenceAsync(employeeId, "HK", (SkemaPayrollScenario.AbsenceDay, AbsenceTypes.SickDay, 7.4m));
        await _w.SeedJuneHoursAsync(employeeId, "HK", null, SkemaPayrollScenario.AbsenceDay);
        await _w.Skema.SeedApprovedJuneAsync(employeeId, "HK");
        var exported = await _w.Skema.ExportJuneAsync(employeeId, "HK");
        SkemaPayrollScenario.AssertOk(exported);
        var recorded = FlexLedgerHostFixture.ReadResult(exported.Json);
        Assert.Single(recorded.ExportLines, l => l.SourceTimeType == AbsenceTypes.SickDay);
        await _w.DeleteGeneralCodeAsync(AbsenceTypes.SickDay, "HK");

        var logs = new OvertimeSelfDecisionFixture.CapturingLogProvider();
        await using var host = _w.Fixture.RealEngineHost.WithWebHostBuilder(b =>
            b.ConfigureTestServices(s => s.AddSingleton<ILoggerProvider>(logs)));
        var replay = await host.Services.GetRequiredService<PeriodCalculationService>().ReplayAsync(
            recorded.RuleResults.First().ManifestId, "Bearer " + FlexLedgerHostFixture.MintGlobalAdminToken());

        Assert.True(replay.Success, replay.ErrorMessage);
        Assert.Contains(replay.RuleResults.SelectMany(r => r.LineItems), l => l.TimeType == AbsenceTypes.SickDay);
        Assert.Equal(
            Lines(recorded).Where(l => l.TimeType != AbsenceTypes.SickDay).ToList(),
            Lines(replay));
        var warning = Assert.Single(logs.Snapshot(), l => l.Message.Contains("No wage type mapping for", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains($"{AbsenceTypes.SickDay}/{Ok26}/HK/", warning.Message);
        Assert.Contains("the replay leaves the line out", warning.Message);

        static List<(string? TimeType, string WageType, decimal Hours, decimal Amount)> Lines(PeriodCalculationResult r) =>
            r.ExportLines.Select(l => (l.SourceTimeType, l.WageType, l.Hours, l.Amount))
                .OrderBy(l => l.SourceTimeType, StringComparer.Ordinal).ThenBy(l => l.Hours).ToList();
    }

    /// <summary>
    /// <c>AC_RESEARCH</c> and <c>AC_TEACHING</c> pay the five types under AC's codes, from the same first day, in both OK
    /// versions: 20 rows.
    ///
    /// <para><b>Guard conditions.</b> Mutation: change one of the 20 seed rows in <c>init.sql</c>, for example
    /// <c>('CALL_IN_WORK', 'SLS_0810', 'OK24', 'AC_TEACHING', …)</c> to <c>SLS_0110</c> or to another first day.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task AcVariants_HaveAcsCodesFromAcsFirstDay()
    {
        await using var conn = _w.Fixture.Db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT agreement_code, ok_version, time_type, wage_type, effective_from, effective_to
            FROM wage_type_mappings
            WHERE agreement_code IN ('AC', 'AC_RESEARCH', 'AC_TEACHING') AND position = ''
              AND time_type IN ('PARENTAL_LEAVE', 'SPECIAL_HOLIDAY_ALLOWANCE', 'FLEX_PAYOUT', 'ON_CALL_DUTY', 'CALL_IN_WORK')
            """, conn);
        var rows = new List<(string Agreement, string Code)>();
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync())
                rows.Add((r.GetString(0),
                    $"{r.GetString(1)} {r.GetString(2)} {r.GetString(3)} {r.GetFieldValue<DateOnly>(4):yyyy-MM-dd} open={r.IsDBNull(5)}"));
        List<string> CodesOf(string agreement) =>
            rows.Where(x => x.Agreement == agreement).Select(x => x.Code).Order(StringComparer.Ordinal).ToList();

        Assert.Equal(10, CodesOf("AC").Count);
        Assert.Equal(CodesOf("AC"), CodesOf("AC_RESEARCH"));
        Assert.Equal(CodesOf("AC"), CodesOf("AC_TEACHING"));
    }

    /// <summary>
    /// A part-time change on 16 June cuts the month in two, so the code is looked up on 1 and 16 June. With both days in
    /// one gap the combination is named once; with a code from 5 to 9 June between them, each gap is named, earliest first.
    ///
    /// <para><b>Guard conditions.</b> Mutations in <c>PeriodCalculationService.UnmappedRefusal</c>: drop the
    /// <c>.Distinct()</c>, and the first refusal names the gap twice; order <c>UncoveredFrom</c>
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

    /// <summary>An approved HK June with hours, whose normal-hours code ends on 1 May.</summary>
    private async Task<string> JuneWithoutNormalHoursCodeAsync()
    {
        var employeeId = await _w.NewEmployeeAsync("HK");
        await _w.SeedJuneHoursAsync(employeeId, "HK");
        await _w.Skema.SeedApprovedJuneAsync(employeeId, "HK");
        await _w.CloseGeneralCodeAsync("NORMAL_HOURS", "HK", new DateOnly(2026, 5, 1));
        return employeeId;
    }

    private static async Task LockCodesAsync(NpgsqlConnection conn, NpgsqlTransaction tx)
    {
        await using var cmd = new NpgsqlCommand("LOCK TABLE wage_type_mappings IN ACCESS EXCLUSIVE MODE", conn, tx);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>Returns when somebody waits for <paramref name="mode"/> on the codes; fails if <paramref name="waiting"/>
    /// ends first or nobody waits within 20 s (below the 30 s command timeout).</summary>
    private async Task WaitForWaiterAsync(string mode, Task waiting)
    {
        await using var conn = _w.Fixture.Db.Create();
        await conn.OpenAsync();
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            await using var cmd = new NpgsqlCommand(
                """
                SELECT EXISTS (SELECT 1 FROM pg_locks
                               WHERE relation = 'wage_type_mappings'::regclass AND NOT granted AND mode = @m)
                """, conn);
            cmd.Parameters.AddWithValue("m", mode);
            if ((bool)(await cmd.ExecuteScalarAsync())!)
                return;
            Assert.False(waiting.IsCompleted, $"finished without ever waiting for {mode}");
            await Task.Delay(50);
        }
        Assert.Fail($"nobody waits for {mode} on wage_type_mappings");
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
