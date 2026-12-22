using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S152 TASK-15220-T (REF AC-15, last sentence) - refusing a month with a missing code must not reach the replay of a
/// month recorded earlier. A separate file from the RED facts. Docker-gated: CI-pending, never run locally.
/// </summary>
[Trait("Category", "Docker")]
public sealed class MissingPayCodeReplayGuardTests : IAsyncLifetime
{
    private MissingPayCodeWorld _w = null!;

    public async Task InitializeAsync() => _w = await MissingPayCodeWorld.CreateAsync();

    public async Task DisposeAsync() => await _w.DisposeAsync();

    /// <summary>
    /// June with a sick day is exported, then the sick-day code is removed. Replaying the recorded month still
    /// succeeds, and every line of another time type is what was exported. (The sick-day line itself
    /// carries its stored code: <c>MissingPayCodeEdgeTests.Replay_AfterACodeIsRemoved_ShowsTheExportedLines</c>.)
    ///
    /// <para><b>Guard conditions.</b> Passes today. Mutation: run the C4 refusal in replay too (the unmapped-lines
    /// check is not restricted to calculations): the replay fails and <c>Assert.True(replay.Success)</c> trips.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task ReplayOfARecordedMonth_AfterItsCodeIsRemoved_StillSucceeds()
    {
        var employeeId = await _w.NewEmployeeAsync("HK");
        await _w.SaveAbsenceAsync(employeeId, "HK", (SkemaPayrollScenario.AbsenceDay, AbsenceTypes.SickDay, 7.4m));
        await _w.SeedJuneHoursAsync(employeeId, "HK", null, SkemaPayrollScenario.AbsenceDay);
        await _w.Skema.SeedApprovedJuneAsync(employeeId, "HK");
        var exported = await _w.Skema.ExportJuneAsync(employeeId, "HK");
        SkemaPayrollScenario.AssertOk(exported);
        var recorded = FlexLedgerHostFixture.ReadResult(exported.Json);
        Assert.Single(recorded.ExportLines, l => l.SourceTimeType == AbsenceTypes.SickDay); // the line the removal targets
        Guid manifestId;
        await using (var conn = _w.Fixture.Db.Create())
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand("SELECT manifest_id FROM segment_manifests WHERE employee_id = @e", conn);
            cmd.Parameters.AddWithValue("e", employeeId);
            manifestId = (Guid)(await cmd.ExecuteScalarAsync())!;
        }
        await _w.DeleteGeneralCodeAsync(AbsenceTypes.SickDay, "HK");

        var replay = await _w.Fixture.RealEngineHost.Services.GetRequiredService<PeriodCalculationService>()
            .ReplayAsync(manifestId, "Bearer " + FlexLedgerHostFixture.MintGlobalAdminToken());

        Assert.True(replay.Success, replay.ErrorMessage);
        static List<(string?, string, decimal)> Others(PeriodCalculationResult r) => r.ExportLines
            .Where(l => l.SourceTimeType != AbsenceTypes.SickDay)
            .Select(l => (l.SourceTimeType, l.WageType, l.Hours))
            .OrderBy(t => t.Item1, StringComparer.Ordinal).ThenBy(t => t.Item3).ToList();
        Assert.Equal(Others(recorded), Others(replay));
    }
}
