using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Worklist;

/// <summary>
/// S145 Stage B / TASK-14524 (pins for TASK-14521), re-pinned by S150 TASK-15071-T (AC-3.5, "no row is blocked") - the HR
/// worklist's "cannot recalculate" marker derives nothing for any trigger, over the real HTTP host (R50: a new file).
/// Docker-gated: the class ran green on a throwaway local PostgreSQL 16 cluster in TASK-15071-T; CI is the run of record.
///
/// <para>
/// <b>The story, in plain language.</b> When HR corrects someone's history after a month was sent to payroll, the
/// worklist flags the month and used to mark it "cannot recalculate in the system" for one case: an agreement change
/// dated inside a Monday-Sunday week the month settled. Payroll now pays every month part by part, on the days each part
/// holds (ADR-043 stage 1), so that case is paid like the others: no trigger derives a block, the row shows
/// <c>recalcBlockedBy: []</c>, and a Global Admin may record RECALCULATED on any exported month. The mechanism (the
/// field, the 409 refusal, the stamp) stays until TASK-15092 (R-D91); nothing can trigger it. Retired with this pass, as
/// their only subject was the block: the 409 fact and the context-day fact (a correction near a month's end listing the
/// NEXT month's row, which the own-dates reach no longer does; the reach is pinned in
/// <c>HrBackdateWorklistRepositoryTests</c>). Listed for TASK-15092-T.
/// </para>
///
/// <para>
/// <b>Red conditions.</b> The block is derived by <c>BackdateWorklistDerivation.RecalcBlockedByForTrigger</c>, a pure
/// core; the Unit pins are <c>BackdateWorklistResidualDerivationTests</c>. WR2 is F against <c>f31d9397</c>, where the
/// mid-week agreement change answers 409.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class WorklistResidualBlockTests : IAsyncLifetime
{
    private const string DevFallbackSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";
    private const string Org = "STY_WL_RESIDUAL";

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        _ = _factory.CreateClient(); // boots the host (seeders run)
    }

    public async Task DisposeAsync()
    {
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    // =====================================================================
    // WR1 - the non-agreement triggers and a Monday agreement change: RECALCULATED is accepted
    // =====================================================================

    /// <summary>
    /// <b>R (CI), WR1.</b> An exported April 2026 with ONE open row, raised by a trigger that never blocks:
    /// PROFILE_CHANGE on Wed 15 Apr, EMPLOYMENT_CATEGORY_CHANGE on Wed 15 Apr, or AGREEMENT_CODE_CHANGE on
    /// Monday 13 Apr. Each case is its own employee and row. A Global Admin
    /// resolving it RECALCULATED gets <b>200</b> (ETag "2"), and the resolution is stamped with the EMPTY set (not
    /// NULL: NULL means open) on the row and on the event's <c>blockedBy</c>.
    ///
    /// Red conditions: kind R, green on <c>f31d9397</c> and at the tip. Mutation <c>15071-T/L-3</c> (the agreement arm
    /// blocks a non-Monday) does not turn it red, because its agreement case is a Monday; a derivation that blocked
    /// a profile or category trigger, or an agreement trigger on a Monday, would turn the case into 409.
    /// </summary>
    [Theory]
    [InlineData(WorklistTriggerKinds.ProfileChange, "2026-04-15")]
    [InlineData(WorklistTriggerKinds.EmploymentCategoryChange, "2026-04-15")]
    [InlineData(WorklistTriggerKinds.AgreementCodeChange, "2026-04-13")]
    public async Task Resolve_Recalculated_NonResidualTriggerInsideExportedMonth_GlobalAdmin200_StampsEmptySet(
        string kind, string date)
    {
        var employee = $"wl_res_wr1_{kind.ToLowerInvariant()}";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, employee, Org);
        await InsertExportRecordAsync(employee, 2026, 4);
        var rowId = await RaiseRowAsync(employee, kind, DateOnly.Parse(date), new DateOnly(2026, 5, 1));

        var rsp = await SendResolveAsync(Client(GlobalAdminToken()), $"/api/hr/backdate-worklist/{rowId}/resolve", "\"1\"",
            new { resolution = "RECALCULATED", reason = "Re-planned April 2026 via /api/payroll/recalculate" });

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal("\"2\"", rsp.Headers.ETag!.Tag);
        Assert.Equal(1, await CountAsync(
            "SELECT COUNT(*) FROM hr_backdate_worklist WHERE worklist_id = @p0 AND resolution = 'RECALCULATED' AND version = 2 AND resolution_blocked_by = '{}'",
            rowId));
        Assert.Equal(1, await CountAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @p0 AND event_type = 'BackdateWorklistRowResolved' AND event_payload ->> 'worklistId' = @p1 AND event_payload -> 'blockedBy' = '[]'::jsonb",
            $"employee-{employee}", rowId.ToString()));
    }

    // =====================================================================
    // WR2 - a mid-week agreement change is accepted
    // =====================================================================

    /// <summary>
    /// <b>F (CI), TASK-15071-T (AC-3.5).</b> WR2. The same exported April 2026, the open row raised by an
    /// AGREEMENT_CODE_CHANGE on WEDNESDAY 15 Apr (inside the week Mon 13 - Sun 19 Apr). The list shows the row and its
    /// trigger unblocked (<c>recalcBlockedBy: []</c> on the row, null on the trigger), and a Global Admin resolving it
    /// RECALCULATED gets <b>200</b> (ETag "2"), the resolution stamped with the EMPTY set on the row and on the event's
    /// <c>blockedBy</c> (not NULL: NULL means open), and one audit row.
    ///
    /// <para>This fact was <c>Resolve_Recalculated_MidWeekAgreementChange_GlobalAdmin409_BlockedByResidual</c> (old: 409
    /// <c>worklist-recalc-blocked</c>, nothing written).</para>
    ///
    /// <para><b>Red conditions (F against <c>f31d9397</c>).</b> There the row's block set is <c>["QUAL-209"]</c> and the
    /// resolve answers 409: the empty-list assertion on the GET fails first. Mutation <c>15071-T/L-3</c> (the agreement arm
    /// blocks again) restores that.</para>
    /// </summary>
    [Fact]
    public async Task Resolve_Recalculated_MidWeekAgreementChange_GlobalAdmin200_StampsAnEmptyBlockList()
    {
        const string employee = "wl_res_wr2";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, employee, Org);
        await InsertExportRecordAsync(employee, 2026, 4);
        Assert.Equal(DayOfWeek.Wednesday, new DateOnly(2026, 4, 15).DayOfWeek);
        var rowId = await RaiseRowAsync(employee, WorklistTriggerKinds.AgreementCodeChange, new DateOnly(2026, 4, 15), new DateOnly(2026, 5, 1));

        using (var doc = JsonDocument.Parse(
            await Client(GlobalAdminToken()).GetStringAsync($"/api/hr/backdate-worklist?employeeId={employee}")))
        {
            var row = Assert.Single(doc.RootElement.EnumerateArray());
            Assert.Empty(row.GetProperty("recalcBlockedBy").EnumerateArray());
            var trigger = Assert.Single(row.GetProperty("triggers").EnumerateArray());
            // The trigger's own block is null; the field is on the wire, so dropping it fails here.
            Assert.Equal(JsonValueKind.Null, trigger.GetProperty("recalcBlockedBy").ValueKind);
        }

        var rsp = await SendResolveAsync(Client(GlobalAdminToken()), $"/api/hr/backdate-worklist/{rowId}/resolve", "\"1\"",
            new { resolution = "RECALCULATED", reason = "Re-planned April 2026 via /api/payroll/recalculate" });

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal("\"2\"", rsp.Headers.ETag!.Tag);
        Assert.Equal(1, await CountAsync(
            "SELECT COUNT(*) FROM hr_backdate_worklist WHERE worklist_id = @p0 AND resolution = 'RECALCULATED' AND version = 2 AND resolution_blocked_by = '{}'",
            rowId));
        Assert.Equal(1, await CountAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @p0 AND event_type = 'BackdateWorklistRowResolved' AND event_payload ->> 'worklistId' = @p1 AND event_payload -> 'blockedBy' = '[]'::jsonb",
            $"employee-{employee}", rowId.ToString()));
        Assert.Equal(1, await CountAsync(
            "SELECT COUNT(*) FROM audit_projection WHERE event_type = 'BackdateWorklistRowResolved' AND target_resource_id = @p0", employee));
    }

    // =====================================================================
    // Seeding (copied from BackdateWorklistEndpointTests: the files may not share a private helper)
    // =====================================================================

    private async Task InsertExportRecordAsync(string employee, int year, int month) =>
        await ExecAsync(
            """
            INSERT INTO payroll_export_records
                (export_id, period_id, employee_id, year, month, original_lines, current_effective_lines, content_hash)
            VALUES (@p0, NULL, @p1, @p2, @p3, '[]'::jsonb, '[]'::jsonb, @p4)
            """, Guid.NewGuid(), employee, year, month, $"h-{year}-{month}");

    /// <summary>Raises the worklist row(s) for one correction through the production writer, in its own tx.</summary>
    private async Task<IReadOnlyList<Guid>> RaiseRowsAsync(string employee, string kind, DateOnly effectiveFrom, DateOnly toExclusive)
    {
        var repo = _factory.Services.GetRequiredService<HrBackdateWorklistRepository>();
        var dbFactory = _factory.Services.GetRequiredService<DbConnectionFactory>();
        await using var conn = dbFactory.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var ids = await repo.WriteForExportedMonthsAsync(conn, tx, employee,
            new WorklistTrigger(kind, Guid.NewGuid(), effectiveFrom, "hr_seed"),
            effectiveFrom, toExclusive, CancellationToken.None);
        await tx.CommitAsync();
        return ids;
    }

    private async Task<Guid> RaiseRowAsync(string employee, string kind, DateOnly effectiveFrom, DateOnly toExclusive) =>
        Assert.Single(await RaiseRowsAsync(employee, kind, effectiveFrom, toExclusive));

    // =====================================================================
    // HTTP helpers
    // =====================================================================

    private static async Task<HttpResponseMessage> SendResolveAsync(HttpClient client, string url, string ifMatch, object body)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        req.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(ifMatch));
        return await client.SendAsync(req);
    }

    private HttpClient Client(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static string GlobalAdminToken() => new JwtTokenService(new JwtSettings
    {
        Issuer = "statstid",
        Audience = "statstid",
        SigningKey = DevFallbackSigningKey,
        ExpirationMinutes = 60,
    }).GenerateToken(
        employeeId: "wl_res_admin", name: "S145 QA Admin", role: StatsTidRoles.GlobalAdmin, agreementCode: "AC",
        scopes: new[] { new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL") });

    // =====================================================================
    // DB helpers
    // =====================================================================

    private async Task<int> CountAsync(string sql, params object[] args)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): SQL is a compile-time test constant; values go
        // through parameters below, never user input.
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
        // through parameters below, never user input.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        for (var i = 0; i < args.Length; i++)
            cmd.Parameters.AddWithValue("p" + i, args[i]);
        await cmd.ExecuteNonQueryAsync();
    }
}
