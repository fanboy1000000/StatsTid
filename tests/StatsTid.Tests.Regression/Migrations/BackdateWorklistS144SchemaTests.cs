using Npgsql;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Migrations;

/// <summary>
/// S144 / TASK-14401 and S150 TASK-15092-T (R-D91, AC-3.7 clause 3) — schema pins for <c>hr_backdate_worklist</c>, run on
/// the FULL canonical schema (<see cref="StatsTidWebApplicationFactory.ApplyFullSchemaAsync"/>).
///
/// <para><b>Plain language.</b> S144 lets HR/Global Admin record a third resolution verb,
/// <c>HANDLED_MANUALLY</c>. The database itself enforces the shape, so no code path can write a half-recorded
/// resolution: the three resolution columns (<c>resolved_at</c>, <c>resolved_by</c>, <c>resolution</c>) are all
/// NULL (the row is open) or all set (it is resolved). S150 removed the extra column that once recorded which known
/// limitation had blocked an automatic recalculation when HR closed a row (the mechanism is gone, R-D91), so a
/// resolved row needs nothing besides those three; the facts below pin that the column is absent from a freshly built
/// database and that the pairing CHECK is the three-column one.</para>
///
/// <para>Spec: named CHECK <c>hr_backdate_worklist_resolution_check</c> accepts exactly <c>RECALCULATED</c>,
/// <c>DISMISSED</c>, <c>HANDLED_MANUALLY</c>; <c>hr_backdate_worklist_resolution_paired</c> requires the three
/// resolution columns to be all NULL or all NOT NULL.</para>
///
/// <para><b>Red conditions (all speak SQL only, so they compile today and fail on behaviour).</b>
/// (1) Leave the verb CHECK at the two S138 verbs → the HANDLED_MANUALLY insert throws 23514 and the acceptance fact
/// fails. (2) Leave the old stamp column and its four-column pairing in <c>init.sql</c> → the column-absence fact and
/// the stampless acceptance fact fail (the stampless resolved row is refused 23514; F against TASK-15092's parent
/// <c>08d4f3d7</c>). (3) Drop <c>_paired</c> → the half-resolved inserts are accepted and no 23514 is thrown; rename
/// it → the <c>ConstraintName</c> assertions fail; rename the verb CHECK away from
/// <c>hr_backdate_worklist_resolution_check</c> → the unknown-verb name assertion fails (Postgres' auto-name for the
/// old inline column CHECK is the same string, so that assertion pins the name while the HANDLED_MANUALLY acceptance
/// pins the widening). (4) Drop the verb CHECK entirely → the unknown-verb insert is accepted.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class BackdateWorklistS144SchemaTests : IAsyncLifetime
{
    private const string Employee = "emp_s144_schema";
    private const string OneTriggerJson =
        """[{"kind":"PROFILE_CHANGE","eventId":"11111111-1111-1111-1111-111111111111","effectiveFrom":"2026-03-10","appendedAt":"2026-09-03T08:00:00+00:00","actorId":"hr01","baselineContentHash":"h1"}]""";

    private TestFixtures.DockerHarness _harness = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, Employee, "STY_S144_SCHEMA");
    }

    public async Task DisposeAsync()
    {
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    /// <summary>
    /// <b>F (Docker; CI-pending), AC-3.7 clause 3, R-D91.</b> The block stamp's column is gone from a freshly built
    /// database, and the table holds exactly its sixteen columns (set equality, so the stamp cannot return under another
    /// name). Red on TASK-15092's parent (<c>08d4f3d7</c>): the column exists and the set has seventeen members.
    /// </summary>
    [Fact]
    public async Task TheBlockStampColumn_IsGone_AndTheTableHoldsExactlyItsSixteenColumns()
    {
        // S150 R-D91: the column the retired block mechanism stamped.
        Assert.Equal(0, await CountAsync(
            "SELECT COUNT(*) FROM information_schema.columns WHERE table_name = 'hr_backdate_worklist' AND column_name = 'resolution_blocked_by'"));

        var columns = new List<string>();
        await using (var conn = new NpgsqlConnection(_harness.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "SELECT column_name FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'hr_backdate_worklist'", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                columns.Add(reader.GetString(0));
        }
        var expected = new[]
        {
            "worklist_id", "employee_id", "kind", "year", "month", "export_id", "entitlement_type", "entitlement_year",
            "triggers", "created_at", "created_by", "resolved_at", "resolved_by", "resolution", "resolution_reason", "version",
        };
        Assert.Equal(expected.OrderBy(c => c, StringComparer.Ordinal).ToArray(), columns.OrderBy(c => c, StringComparer.Ordinal).ToArray());
    }

    /// <summary>
    /// <b>F (Docker; CI-pending), AC-3.7 clause 3, R-D91.</b> A resolved row (<c>resolved_at</c>, <c>resolved_by</c>,
    /// <c>resolution</c> set, nothing else) is accepted on every one of the three verbs, including the S144 verb
    /// <c>HANDLED_MANUALLY</c>. This was <c>ResolvedRow_HandledManually_WithStamp_IsAccepted_NonEmptyAndEmpty</c>: the
    /// stamp half retired with the column; the verb widening stays. Red on TASK-15092's parent (<c>08d4f3d7</c>): the
    /// four-column pairing refuses a resolved row without a stamp (23514).
    /// </summary>
    [Fact]
    public async Task ResolvedRow_WithoutAnyStamp_IsAccepted_OnEveryVerb_IncludingHandledManually()
    {
        // S150 R-D91: the stamp is gone; the three resolution columns are all a resolved row needs.
        await InsertResolvedAsync(month: 1, resolution: "HANDLED_MANUALLY");
        await InsertResolvedAsync(month: 2, resolution: "RECALCULATED");
        await InsertResolvedAsync(month: 3, resolution: "DISMISSED");
        Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM hr_backdate_worklist WHERE month = 1 AND resolution = 'HANDLED_MANUALLY' AND resolved_at IS NOT NULL AND resolved_by = 'hr01'"));
        Assert.Equal(3, await CountAsync("SELECT COUNT(*) FROM hr_backdate_worklist"));
    }

    /// <summary>
    /// <b>R (Docker; CI-pending), AC-3.7 clause 3.</b> A <c>resolution</c> without <c>resolved_at</c> (and the other
    /// half-resolved shapes) is still refused 23514 by <c>hr_backdate_worklist_resolution_paired</c>. This is the
    /// pairing subject of the retired <c>ResolvedRow_WithNullStamp_IsRefused_23514_OnEveryVerb</c> and
    /// <c>OpenRow_WithAStamp_IsRefused_23514_NonEmptyAndEmpty</c> (their stamp subject left with the column; the
    /// pairing stays, now over three columns). Red conditions: drop or rename the pairing CHECK, or loosen it to
    /// accept any one of the half-resolved shapes below.
    /// </summary>
    [Fact]
    public async Task HalfResolvedRow_IsRefused_23514_ByThePairingCheck()
    {
        // S150 R-D91: each shape sets a proper subset of the three resolution columns.
        var shapes = new[]
        {
            "resolution = 'DISMISSED'",
            "resolved_at = NOW()",
            "resolved_by = 'hr01'",
            "resolved_at = NOW(), resolved_by = 'hr01'",
            "resolved_at = NOW(), resolution = 'DISMISSED'",
            "resolved_by = 'hr01', resolution = 'DISMISSED'",
        };
        var month = 1;
        foreach (var shape in shapes)
        {
            var thisMonth = month++;
            var ex = await Assert.ThrowsAsync<PostgresException>(() => InsertOpenWithAsync(thisMonth, shape));
            Assert.Equal("23514", ex.SqlState);
            Assert.Equal("hr_backdate_worklist_resolution_paired", ex.ConstraintName);
        }
        Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM hr_backdate_worklist"));
    }

    [Fact]
    public async Task ResolvedRow_UnknownVerb_IsRefused_23514_ByTheNamedVerbCheck()
    {
        // A fully well-formed resolved row whose ONLY defect is the verb.
        var ex = await Assert.ThrowsAsync<PostgresException>(
            () => InsertResolvedAsync(month: 1, resolution: "IGNORED"));
        Assert.Equal("23514", ex.SqlState);
        Assert.Equal("hr_backdate_worklist_resolution_check", ex.ConstraintName);
        Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM hr_backdate_worklist"));
    }

    // ─── helpers ────────────────────────────────────────────────────────────

    private Task InsertResolvedAsync(int month, string resolution) =>
        // CA2100-justified (QUAL-073 ratchet): every interpolated fragment is a compile-time test
        // constant (an int, a verb literal) — never user input.
        ExecAsync(
            $"""
            INSERT INTO hr_backdate_worklist
                (worklist_id, employee_id, kind, year, month, export_id, triggers, created_by,
                 resolved_at, resolved_by, resolution, resolution_reason)
            VALUES (@p0, '{Employee}', 'EXPORTED_MONTH', 2026, {month}, @p1, @p2::jsonb, 'hr01',
                    NOW(), 'hr01', '{resolution}', 'S144 schema pin')
            """, Guid.NewGuid(), Guid.NewGuid(), OneTriggerJson);

    /// <summary>An otherwise open row with the given resolution columns set (a fragment of compile-time constants).</summary>
    private Task InsertOpenWithAsync(int month, string setFragment)
    {
        var columns = string.Join(", ", setFragment.Split(", ").Select(p => p.Split(" = ")[0]));
        var values = string.Join(", ", setFragment.Split(", ").Select(p => p.Split(" = ")[1]));
        // CA2100-justified (QUAL-073 ratchet): the fragments are compile-time test constants — never user input.
        return ExecAsync(
            $"""
            INSERT INTO hr_backdate_worklist
                (worklist_id, employee_id, kind, year, month, export_id, triggers, created_by, {columns})
            VALUES (@p0, '{Employee}', 'EXPORTED_MONTH', 2026, {month}, @p1, @p2::jsonb, 'hr01', {values})
            """, Guid.NewGuid(), Guid.NewGuid(), OneTriggerJson);
    }

    private async Task ExecAsync(string sql, params object[] args)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        for (var i = 0; i < args.Length; i++)
            cmd.Parameters.AddWithValue("p" + i, args[i]);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<int> CountAsync(string sql)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }
}
