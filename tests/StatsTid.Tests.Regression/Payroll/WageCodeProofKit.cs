using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;
using static StatsTid.Tests.Regression.Payroll.FlexRecordingWorld;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S152 / TASK-15221-T - shared helpers of the stored-pay-code facts (QUAL-259; ADR-018 D14, ADR-016 D10): the month's proof keeps
/// the pay code it used (contract C4, <c>wageTypeCodes</c>), so a replay never reads the mapping table again.
/// Mapping changes and damaged proofs are written straight to the database (the gap-fill route is TASK-15222's).
/// </summary>
internal static class WageCodeProofKit
{
    internal const string NormalHours = "NORMAL_HOURS";
    internal const string Manifest = "SELECT manifest_id FROM segment_manifests WHERE employee_id = @e ORDER BY created_at DESC LIMIT 1";

    internal static async Task<int> ExecAsync(FlexLedgerHostFixture fx, string sql, params (string Name, object Value)[] args)
    {
        await using var conn = fx.Db.Create();
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): the SQL text is written in the tests; values go in as parameters.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in args)
            cmd.Parameters.AddWithValue(name, value);
        return await cmd.ExecuteNonQueryAsync();
    }

    internal static async Task<object?> ScalarAsync(FlexLedgerHostFixture fx, string sql, params (string Name, object Value)[] args)
    {
        await using var conn = fx.Db.Create();
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): the SQL text is written in the tests; values go in as parameters.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in args)
            cmd.Parameters.AddWithValue(name, value);
        return await cmd.ExecuteScalarAsync();
    }

    /// <summary>The person's newest manifest id.</summary>
    internal static async Task<Guid> NewestManifestAsync(FlexLedgerHostFixture fx, string employeeId) =>
        (Guid)(await ScalarAsync(fx, Manifest, ("e", employeeId))
            ?? throw new Xunit.Sdk.XunitException($"no segment_manifests row for {employeeId}"));

    // ─── mapping changes, in the product's end-exclusive shape ─────────────────────────────────────────────────

    /// <summary>The soft delete the product does: the open general HK row ends (exclusively) on <paramref name="day"/>.</summary>
    internal static async Task DeleteMappingAsync(FlexLedgerHostFixture fx, string timeType, string ok, DateOnly day) =>
        Assert.Equal(1, await ExecAsync(fx,
            "UPDATE wage_type_mappings SET effective_to = @d WHERE time_type = @t AND ok_version = @ok AND agreement_code = 'HK' " +
            "AND position = '' AND effective_to IS NULL",
            ("d", day), ("t", timeType), ("ok", ok)));

    /// <summary>A new open general HK row from <paramref name="from"/> with <paramref name="wageType"/>.</summary>
    internal static async Task InsertMappingAsync(FlexLedgerHostFixture fx, string timeType, string ok, string wageType, DateOnly from) =>
        Assert.Equal(1, await ExecAsync(fx,
            "INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, position, effective_from) " +
            "VALUES (@t, @w, @ok, 'HK', '', @d)",
            ("t", timeType), ("w", wageType), ("ok", ok), ("d", from)));

    // ─── replay ────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Replay on the real-engine payroll host's own service (the one the export route used).</summary>
    internal static Task<PeriodCalculationResult> ReplayRealAsync(FlexLedgerHostFixture fx, Guid manifestId) =>
        fx.RealEngineHost.Services.GetRequiredService<PeriodCalculationService>()
            .ReplayAsync(manifestId, "Bearer " + FlexLedgerHostFixture.MintGlobalAdminToken());

    /// <summary>Replay on the stub-engine host's service; <see cref="FlexLedgerStubEngine.CallCountFor"/> counts its engine calls.</summary>
    internal static Task<PeriodCalculationResult> ReplayStubAsync(FlexLedgerHostFixture fx, Guid manifestId) =>
        fx.StubHost.Services.GetRequiredService<PeriodCalculationService>()
            .ReplayAsync(manifestId, "Bearer " + FlexLedgerHostFixture.MintGlobalAdminToken());

    /// <summary>(segment start, time type, pay code, hours) per group of the export lines, ordered.</summary>
    internal static IReadOnlyList<(DateOnly From, string TimeType, string WageType, decimal Hours)> Summary(
        IEnumerable<PayrollExportLine> lines) =>
        lines.GroupBy(l => (l.PeriodStart, TimeType: l.SourceTimeType ?? "", l.WageType))
            .Select(g => (g.Key.PeriodStart, g.Key.TimeType, g.Key.WageType, g.Sum(l => l.Hours)))
            .OrderBy(t => t.PeriodStart).ThenBy(t => t.TimeType, StringComparer.Ordinal).ThenBy(t => t.WageType, StringComparer.Ordinal)
            .ToList();

    // ─── the month with a segment from the 25th ────────────────────────────────────────────────────────────────

    /// <summary>
    /// A person whose <paramref name="month"/> is cut on the 25th by leaving the flex scheme (HR-facts writer), worked 7.40 h on
    /// every weekday and approved (with the previous month). The export pays every worked hour as <c>NORMAL_HOURS</c> in two
    /// segments, so the lookup of the second segment is made on the 25th.
    /// </summary>
    internal static async Task<Person> CutPersonAsync(FlexRecordingWorld w, DateOnly month)
    {
        var p = await w.NewPersonAsync();
        await w.SaveMembershipAsync(p, new DateOnly(month.Year, month.Month, 25), onFlexScheme: false);
        await w.ApproveMonthAsync(p, month.AddMonths(-1));
        await w.ApproveMonthAsync(p, month);
        await w.SeedWeekdaysAsync(p, month, month.AddMonths(1).AddDays(-1));
        return p;
    }
}
