using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using ReportingLineModel = StatsTid.SharedKernel.Models.ReportingLine;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S150 / TASK-15071-T (AC-3.5, "a reopen writes no worklist row") — reopening a month writes NOTHING to HR's follow-up
/// list, whatever the following months' state.
///
/// <para><b>Plain language.</b> A reopen used to flag the NEXT month when that month had already been exported, because
/// payroll paid the week that straddles two months with the later month: reopening September could change days October
/// had been paid for. Payroll now pays each month on its own days (ADR-043 stage 1), so a reopen of September cannot
/// change October's figures. What a reopen can still do to a later month goes through the flex ledger, which needs the
/// reopened month's export record, and a month with an export record cannot be reopened (the payroll lock, 409
/// <c>payroll-locked</c>). A later month that opened at 0 as the person's first ledger month (no record before it) is never
/// re-derived, so a reopen of September has nothing to flag. So a reopen has no hand-off to HR. The reopen's own steps are unchanged: 200, status
/// <c>DRAFT</c>, one <c>PeriodReopened</c> event.</para>
///
/// <para><b>What was retired.</b> Four facts pinned the old next-month row: the one-row fact (September reopened, October
/// exported), the October-only fact (October and November exported), and the two guards (October not exported; May reopened
/// with June exported, June opening on a Monday). Their subject, the row, no longer exists, so the guards have nothing to
/// guard. The October-and-November fact is kept, re-pinned as the "no row" fact, because it is the strictest: both later
/// months are exported, and neither is listed. October's and November's whole records (see <see cref="ExportRecordsAsync"/>) are
/// snapshotted before the reopen and equal after it.</para>
///
/// <para>HTTP and SQL only: the reopen is a real <c>POST /api/approval/{id}/reopen</c> by a leader, and the result is read
/// back through the real <c>GET /api/hr/backdate-worklist</c> and the tables. Topology mirrors
/// <see cref="ReopenPayrollLockTests"/>: STY02 Organisation, a PRIMARY manager edge granting the leader reopen. Every fact
/// starts its own container, so no cleanup is needed.</para>
///
/// <para><b>Seeded state.</b> October is seeded as the product writes the person's first ledger month: a LEDGER_START record,
/// opened and closed at 0, and November chained from it (CHAINED, 0 to 0). The state is reachable: with no ledger record the
/// first month exported opens at 0 and is never re-derived (<c>FlexLedgerOpening</c> cases 2 and 1), and case 4b's refusal
/// applies only after the ledger start, so September stays reopenable. A month that chained from September would need
/// September's record, and a recorded month cannot be reopened. This class was <c>ReopenFlagsNextMonthTests</c>.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class ReopenWritesNoWorklistRowTests : IAsyncLifetime
{
    private const string DevFallbackSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";

    private const string Emp = "s145_emp";            // STY02 — the employee whose month is reopened
    private const string Mgr = "s145_mgr";            // STY02 — PRIMARY manager of Emp (the leader who reopens)
    private const string AdminActor = "s145_admin";   // GLOBAL_ADMIN — reads the worklist only
    private const string TreeRootSty02 = "STY02";

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;
    private DbConnectionFactory _dbFactory = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        _dbFactory = new DbConnectionFactory(_harness.ConnectionString);

        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await SeedUsersAsync(conn);
    }

    public async Task DisposeAsync()
    {
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  A reopen writes no worklist row
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI), TASK-15071-T (AC-3.5).</b> September 2026 (approved, not exported) is reopened while October AND November
    /// are exported. The reopen answers 200 and the status is <c>DRAFT</c> (<see cref="ReopenAsync"/> proves both, and that
    /// exactly one <c>PeriodReopened</c> event exists), and NOTHING reaches the worklist: the GET answers an empty array,
    /// <c>hr_backdate_worklist</c> holds no row for the employee, and no <c>BackdateWorklistRowCreated</c> event was written
    /// (expected from the contract: ADR-043 stage 1, payroll pays each month on its own days).
    ///
    /// <para>This fact was <c>Reopen_ApprovedNotExportedSeptember_OctoberAndNovemberExported_WritesOctoberOnly</c> (old: one
    /// October row, kind named for the reopen); the other three facts of the file are retired with their subject.</para>
    ///
    /// <para><b>Red conditions (F against <c>f31d9397</c>).</b> There the reopen handler writes an <c>EXPORTED_MONTH</c> row
    /// for October (the month whose opening week holds 28 to 30 September), so the empty-array assertion in
    /// <see cref="AssertNothingWrittenToWorklistAsync"/> fails with one element (observed on the local PostgreSQL
    /// cluster at <c>f31d9397</c>). No task-local mutation is claimed: the fact names no member the sprint creates.</para>
    /// </summary>
    [Fact]
    public async Task Reopen_ApprovedNotExportedSeptember_OctoberAndNovemberExported_WritesNoWorklistRow()
    {
        Assert.Equal(DayOfWeek.Thursday, new DateOnly(2026, 10, 1).DayOfWeek);

        var september = await SeedMonthAsync(2026, 9, exported: false);
        await SeedMonthAsync(2026, 10, exported: true);
        await SeedMonthAsync(2026, 11, exported: true, provenance: "CHAINED");

        var recordsBefore = await ExportRecordsAsync();

        await ReopenAsync(september.PeriodId, september.Start);

        await AssertNothingWrittenToWorklistAsync();
        Assert.Equal(recordsBefore, await ExportRecordsAsync());
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  Shared assertions and flow
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Reopens <paramref name="periodId"/> as the leader and PROVES the reopen happened (200, status
    /// DRAFT, exactly one <c>PeriodReopened</c> event) — so a "nothing was written" assertion after it
    /// can never pass on a refused or failed request. Returns the <c>PeriodReopened</c> event id.
    /// </summary>
    private async Task<Guid> ReopenAsync(Guid periodId, DateOnly periodStart)
    {
        var rsp = await LeaderClient().PostAsJsonAsync($"/api/approval/{periodId}/reopen", new { reason = "S145 pin" });
        var body = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.OK, $"reopen answered {(int)rsp.StatusCode}: {body}");
        Assert.Equal("DRAFT", await ReadStatusAsync(periodId));

        var ids = await ReadGuidsAsync(
            "SELECT event_id FROM outbox_events WHERE stream_id = @p0 AND event_type = 'PeriodReopened'",
            $"approval-{Emp}-{periodStart:yyyy-MM-dd}");
        return Assert.Single(ids);
    }

    /// <summary>Every exported month's whole record, taken before the reopen and compared after it: export id, content
    /// hash, both line sets, export time, opening and closing balance, provenance, cap state, removed and excess hours, and
    /// membership stretches.</summary>
    private async Task<string> ExportRecordsAsync()
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT COALESCE(string_agg(concat_ws('|', year, month, export_id, content_hash, original_lines, current_effective_lines,
                   exported_at, opening_balance, closing_balance, balance_provenance, flex_cap_state, flex_cap_removed_hours,
                   flex_daily_cap_excess_hours, flex_membership_stretches), ';' ORDER BY year, month), '')
            FROM payroll_export_records WHERE employee_id = @e
            """, conn);
        cmd.Parameters.AddWithValue("e", Emp);
        var snapshot = (string)(await cmd.ExecuteScalarAsync())!;
        Assert.NotEmpty(snapshot);
        return snapshot;
    }

    private async Task AssertNothingWrittenToWorklistAsync()
    {
        using var doc = await GetWorklistAsync();
        Assert.Empty(doc.RootElement.EnumerateArray());
        Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM hr_backdate_worklist WHERE employee_id = @p0", Emp));
        Assert.Equal(0, await CountAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @p0 AND event_type = 'BackdateWorklistRowCreated'",
            $"employee-{Emp}"));
    }

    private async Task<JsonDocument> GetWorklistAsync()
    {
        var rsp = await AdminClient().GetAsync($"/api/hr/backdate-worklist?employeeId={Emp}");
        var body = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.OK, $"worklist GET answered {(int)rsp.StatusCode}: {body}");
        var doc = JsonDocument.Parse(body);
        Assert.Equal(JsonValueKind.Array, doc.RootElement.ValueKind); // a BARE array, not an envelope
        return doc;
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  Seed / SQL helpers
    // ════════════════════════════════════════════════════════════════════════════════

    private sealed record SeededMonth(Guid PeriodId, DateOnly Start, Guid ExportId, string ContentHash);

    /// <summary>
    /// Seeds one whole calendar month for <see cref="Emp"/> as an APPROVED, MONTHLY approval period
    /// and, when <paramref name="exported"/>, its <c>payroll_export_records</c> row (the "sent to
    /// payroll" lock — the Payroll service is the real writer; the test stages the state directly)
    /// linked to that period with a distinct content hash. The approved-but-not-exported shape is
    /// exactly "September in the fact's story".
    /// </summary>
    private async Task<SeededMonth> SeedMonthAsync(int year, int month, bool exported, string provenance = "LEDGER_START")
    {
        var start = new DateOnly(year, month, 1);
        var end = start.AddMonths(1).AddDays(-1);
        var periodId = Guid.NewGuid();
        await ExecAsync(
            """
            INSERT INTO approval_periods
                (period_id, employee_id, org_id, period_start, period_end, period_type, status, agreement_code, ok_version, submitted_at, submitted_by)
            VALUES
                (@p0, @p1, 'STY02', @p2, @p3, 'MONTHLY', 'APPROVED', 'HK', 'OK24', NOW(), @p1)
            """, periodId, Emp, start, end);

        var exportId = Guid.Empty;
        var hash = $"h-{year}-{month:00}";
        if (exported)
        {
            exportId = Guid.NewGuid();
            await ExecAsync(
                """
                INSERT INTO payroll_export_records
                    (export_id, period_id, employee_id, year, month, exported_at,
                     original_lines, current_effective_lines, content_hash, source,
                     opening_balance, closing_balance, balance_provenance, flex_cap_state, flex_cap_removed_hours, flex_daily_cap_excess_hours, flex_membership_stretches)
                VALUES
                    (@p0, @p1, @p2, @p3, @p4, NOW(), '[]'::jsonb, '[]'::jsonb, @p5, 'CALCULATE_AND_EXPORT',
                     0, 0, @p7, 'NO_CAP_CONFIGURED', 0, 0, @p6)
                """, exportId, periodId, Emp, year, month, hash,
                $"{start:yyyy-MM-dd}..{start.AddMonths(1):yyyy-MM-dd} ON", provenance);
        }

        return new SeededMonth(periodId, start, exportId, hash);
    }

    private async Task SeedUsersAsync(NpgsqlConnection conn)
    {
        await using (var cmd = new NpgsqlCommand(
            """
            INSERT INTO users (user_id, username, password_hash, display_name, email, primary_org_id, agreement_code, ok_version, is_active)
            VALUES
                (@emp, @emp, '$2a$11$fake', 'S145 Emp', 's145_emp@test.dk', 'STY02', 'HK', 'OK24', TRUE),
                (@mgr, @mgr, '$2a$11$fake', 'S145 Mgr', 's145_mgr@test.dk', 'STY02', 'HK', 'OK24', TRUE)
            ON CONFLICT DO NOTHING
            """, conn))
        {
            cmd.Parameters.AddWithValue("emp", Emp);
            cmd.Parameters.AddWithValue("mgr", Mgr);
            await cmd.ExecuteNonQueryAsync();
        }

        await using (var cmd = new NpgsqlCommand(
            """
            INSERT INTO role_assignments (user_id, role_id, org_id, scope_type, assigned_by)
            VALUES
                (@mgr, 'LOCAL_LEADER', 'STY02', 'ORG_ONLY', 'TEST'),
                (@emp, 'EMPLOYEE',     'STY02', 'ORG_ONLY', 'TEST')
            ON CONFLICT DO NOTHING
            """, conn))
        {
            cmd.Parameters.AddWithValue("emp", Emp);
            cmd.Parameters.AddWithValue("mgr", Mgr);
            await cmd.ExecuteNonQueryAsync();
        }

        // Emp (STY02) reports PRIMARY to Mgr (STY02) — the same-Organisation, same-tree edge that
        // grants the leader reopen (the ReopenPayrollLockTests topology).
        await new ReportingLineRepository(_dbFactory).AssignAsync(null, new ReportingLineModel
        {
            ReportingLineId = Guid.Empty,
            EmployeeId = Emp,
            ManagerId = Mgr,
            OrganisationId = TreeRootSty02,
            Relationship = "PRIMARY",
            EffectiveFrom = new DateOnly(2026, 1, 1),
            Source = "MANUAL",
            Version = 0,
            CreatedBy = "TEST",
        });
    }

    private async Task<string> ReadStatusAsync(Guid periodId)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT status FROM approval_periods WHERE period_id = @id", conn);
        cmd.Parameters.AddWithValue("id", periodId);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<List<Guid>> ReadGuidsAsync(string sql, params object[] args)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): SQL is a compile-time test constant; values go
        // through parameters below — never user input.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        for (var i = 0; i < args.Length; i++)
            cmd.Parameters.AddWithValue("p" + i, args[i]);
        var result = new List<Guid>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            result.Add(reader.GetGuid(0));
        return result;
    }

    private async Task<int> CountAsync(string sql, params object[] args)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): SQL is a compile-time test constant; values go
        // through parameters below — never user input.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        for (var i = 0; i < args.Length; i++)
            cmd.Parameters.AddWithValue("p" + i, args[i]);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private async Task ExecAsync(string sql, params object[] args)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): SQL is a compile-time test constant; values go
        // through parameters below — never user input.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        for (var i = 0; i < args.Length; i++)
            cmd.Parameters.AddWithValue("p" + i, args[i]);
        await cmd.ExecuteNonQueryAsync();
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  HTTP / token helpers
    // ════════════════════════════════════════════════════════════════════════════════

    private HttpClient LeaderClient() => ClientWithToken(MintLeaderToken(Mgr, "STY02"));

    private HttpClient AdminClient() => ClientWithToken(MintGlobalAdminToken(AdminActor));

    private HttpClient ClientWithToken(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static string MintLeaderToken(string userId, string orgId)
    {
        var scopes = new[] { new RoleScope(StatsTidRoles.LocalLeader, orgId, "ORG_ONLY") };
        return NewTokenService().GenerateToken(
            employeeId: userId, name: userId, role: StatsTidRoles.LocalLeader,
            agreementCode: "HK", orgId: orgId, scopes: scopes);
    }

    private static string MintGlobalAdminToken(string userId)
    {
        var scopes = new[] { new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL") };
        return NewTokenService().GenerateToken(
            employeeId: userId, name: userId, role: StatsTidRoles.GlobalAdmin,
            agreementCode: "AC", orgId: "STY02", scopes: scopes);
    }

    private static JwtTokenService NewTokenService() => new(new JwtSettings
    {
        Issuer = "statstid",
        Audience = "statstid",
        SigningKey = DevFallbackSigningKey,
        ExpirationMinutes = 60,
    });
}
