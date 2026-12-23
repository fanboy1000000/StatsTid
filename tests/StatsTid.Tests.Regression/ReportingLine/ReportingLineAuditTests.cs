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
using StatsTid.Tests.Regression.TestSupport;
using ReportingLineModel = StatsTid.SharedKernel.Models.ReportingLine;

namespace StatsTid.Tests.Regression.ReportingLine;

/// <summary>
/// One database and one booted Backend per test class. Every test seeds its own people and its own acting
/// administrator, so no two tests share state. The reporting lines sit in <see cref="LineOrg"/>; every actor
/// belongs to <see cref="ActorOrg"/>, so a row that carried the line's organisation as the actor's would show.
/// </summary>
public sealed class ReportingLineAuditFixture : IAsyncLifetime
{
    public const string LineOrg = "STY02";
    public const string ActorOrg = "STY05";

    private const string DevSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";
    private const string LineEventTypes =
        "ReportingLineAssigned,ReportingLineSuperseded,ReportingLineBulkImported,ManagerVikarEnded";

    private TestFixtures.DockerHarness _harness = null!;

    public string ConnectionString { get; private set; } = null!;
    public StatsTidWebApplicationFactory Factory { get; private set; } = null!;
    private ReportingLineRepository _lines = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        ConnectionString = _harness.ConnectionString;
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(ConnectionString);
        Factory = new StatsTidWebApplicationFactory(ConnectionString);
        _ = Factory.CreateClient();
        var db = new DbConnectionFactory(ConnectionString);
        _lines = new ReportingLineRepository(db, new ManagerVikarRepository(db));
    }

    public async Task DisposeAsync()
    {
        Factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    // ── Seeding ──

    public async Task SeedAsync(string orgId, params string[] ids)
    {
        foreach (var id in ids)
            await RegressionSeed.SeedEmployeeAsync(ConnectionString, id, orgId, "HK", ensureOrg: false);
    }

    /// <summary>A line written directly, so the act of the test is the only write that goes through HTTP.</summary>
    public async Task SeedLineAsync(
        string employeeId, string managerId, string relationship = "PRIMARY", string orgId = LineOrg) =>
        await _lines.AssignAsync(null, new ReportingLineModel
        {
            ReportingLineId = Guid.Empty,
            EmployeeId = employeeId,
            ManagerId = managerId,
            OrganisationId = orgId,
            Relationship = relationship,
            EffectiveFrom = new DateOnly(2026, 1, 1),
            Source = "MANUAL",
            Version = 0,
            CreatedBy = "TEST",
        });

    // ── Clients ──

    private HttpClient ClientFor(string actorId, string orgId, string role, params RoleScope[] scopes)
    {
        var token = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = DevSigningKey,
            ExpirationMinutes = 60,
        }).GenerateToken(
            employeeId: actorId, name: actorId, role: role, agreementCode: "HK", orgId: orgId, scopes: scopes);
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>A local administrator who belongs to <see cref="ActorOrg"/> and administers the given organisations.</summary>
    public HttpClient Admin(string actorId, params string[] orgs) =>
        ClientFor(actorId, ActorOrg, StatsTidRoles.LocalAdmin,
            (orgs.Length == 0 ? new[] { LineOrg } : orgs)
            .Select(o => new RoleScope(StatsTidRoles.LocalAdmin, o, "ORG_ONLY")).ToArray());

    public HttpClient GlobalAdmin(string actorId) =>
        ClientFor(actorId, ActorOrg, StatsTidRoles.GlobalAdmin,
            new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL"));

    public HttpClient Viewer(string viewerId, params (string Role, string Org)[] scopes) =>
        ClientFor(viewerId, scopes[0].Org, scopes[0].Role,
            scopes.Select(s => new RoleScope(s.Role, s.Org, "ORG_ONLY")).ToArray());

    // ── Writing and reading ──

    public static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string url, object? body = null,
        (string Name, string Value)? precondition = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        if (precondition is { } p)
            request.Headers.TryAddWithoutValidation(p.Name, p.Value);
        return await client.SendAsync(request);
    }

    public static readonly (string, string) FirstAssignment = ("If-None-Match", "*");

    public static (string, string) IfMatch(long version) => ("If-Match", $"\"{version}\"");

    public static async Task ExpectAsync(HttpStatusCode expected, HttpResponseMessage response)
    {
        if (response.StatusCode != expected)
            Assert.Fail($"Expected {(int)expected}, got {(int)response.StatusCode}: " +
                        await response.Content.ReadAsStringAsync());
    }

    /// <summary>The reporting-line and stand-in rows the audit page holds for one actor, as the given viewer sees them.</summary>
    public static async Task<IReadOnlyList<PageRow>> AuditPageAsync(HttpClient viewer, string actorId)
    {
        var response = await viewer.GetAsync(
            $"/api/admin/audit?actorId={actorId}&eventTypes={LineEventTypes}&pageSize=100");
        await ExpectAsync(HttpStatusCode.OK, response);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("rows").EnumerateArray().Select(r => new PageRow(
            r.GetProperty("eventType").GetString()!,
            r.GetProperty("targetOrgId").GetString(),
            r.GetProperty("actorId").GetString(),
            r.GetProperty("actorPrimaryOrgId").GetString(),
            r.GetProperty("targetResourceId").GetString(),
            JsonDocument.Parse(r.GetProperty("details").GetString()!).RootElement.Clone())).ToList();
    }

    public sealed record PageRow(
        string EventType, string? TargetOrgId, string? ActorId, string? ActorPrimaryOrgId,
        string? TargetResourceId, JsonElement Details)
    {
        public string? Detail(string name) =>
            Details.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetString() : null;
    }

    /// <summary>Every row: the line's organisation as the target, the acting person and where THEY belong.</summary>
    public static void AssertAttribution(IEnumerable<PageRow> rows, string actorId, string lineOrg = LineOrg) =>
        Assert.All(rows, r =>
        {
            Assert.Equal(lineOrg, r.TargetOrgId);
            Assert.Equal(actorId, r.ActorId);
            Assert.Equal(ActorOrg, r.ActorPrimaryOrgId);
        });

    public async Task<IReadOnlyList<(Guid EventId, long Rows)>> RowsPerEventAsync(string[] streamIds)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT e.event_id, COUNT(a.projection_id)
            FROM events e LEFT JOIN audit_projection a ON a.event_id = e.event_id
            WHERE e.stream_id = ANY(@streams)
            GROUP BY e.event_id
            """, conn);
        cmd.Parameters.AddWithValue("streams", streamIds);
        var result = new List<(Guid, long)>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            result.Add((reader.GetGuid(0), reader.GetInt64(1)));
        return result;
    }
}

/// <summary>
/// S154 / TASK-15406 (QUAL-315; REF C-1, C-3, C-5) — every change to a reporting line is on the audit page at once.
///
/// <para>
/// <b>Plain language.</b> A reporting line says who approves whose month. Changing one is recorded as an event, but
/// the audit page reads its own table, and today only a restart fills that table for these events, without the
/// acting person's organisation. Each test below makes one kind of change through the API and reads the audit page
/// straight afterwards.
/// </para>
///
/// <para>
/// <b>Red conditions</b>: RED today at the first row count, "Assert.Equal() Failure: Values differ / Expected: N /
/// Actual: 0" (N named per test), because the write queues its event with no audit row. After TASK-15406, mutations:
/// M22 (one site back to the plain queue call) turns the test of that write red; M24 (the line's organisation
/// stored as the actor's) fails <c>AssertAttribution</c> with "Expected: STY05 / Actual: STY02". The restart test is
/// a GUARD and names its own mutation.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class ReportingLineAuditTests : IClassFixture<ReportingLineAuditFixture>
{
    private const string LineOrg = ReportingLineAuditFixture.LineOrg;
    private const string ActorOrg = ReportingLineAuditFixture.ActorOrg;

    private readonly ReportingLineAuditFixture _f;

    public ReportingLineAuditTests(ReportingLineAuditFixture fixture) => _f = fixture;

    private static Task ExpectAsync(HttpStatusCode code, HttpResponseMessage response) =>
        ReportingLineAuditFixture.ExpectAsync(code, response);

    private static Task<HttpResponseMessage> PostAsync(
        HttpClient client, string url, object body, (string, string)? precondition = null) =>
        ReportingLineAuditFixture.SendAsync(client, HttpMethod.Post, url, body, precondition);

    private static object Assignment(string employeeId, string managerId) =>
        new { employeeId, managerId, effectiveFrom = "2026-06-01" };

    // ── C-1: assign, reassign, remove ──

    [Fact]
    [Trait("S154", "RED")]
    public async Task AFirstAssignment_IsOnTheAuditPageAtOnce_WithTheActorsOrganisation()
    {
        const string actor = "rla_as_actor", emp = "rla_as_emp", mgr = "rla_as_mgr";
        await _f.SeedAsync(ActorOrg, actor);
        await _f.SeedAsync(LineOrg, emp, mgr);
        var client = _f.Admin(actor);

        await ExpectAsync(HttpStatusCode.Created, await PostAsync(client, "/api/admin/reporting-lines",
            Assignment(emp, mgr), ReportingLineAuditFixture.FirstAssignment));

        var rows = await ReportingLineAuditFixture.AuditPageAsync(_f.GlobalAdmin("rla_reader"), actor);
        Assert.Equal(1L, (long)rows.Count);
        var row = rows[0];
        Assert.Equal("ReportingLineAssigned", row.EventType);
        Assert.Equal(emp, row.Detail("employeeId"));
        Assert.Equal(mgr, row.Detail("managerId"));
        Assert.Equal(row.Detail("reportingLineId"), row.TargetResourceId);
        ReportingLineAuditFixture.AssertAttribution(rows, actor);
    }

    [Fact]
    [Trait("S154", "RED")]
    public async Task AReassignment_GivesTheClosedLineAndTheNewOne()
    {
        const string actor = "rla_re_actor", emp = "rla_re_emp", old = "rla_re_old", next = "rla_re_new";
        await _f.SeedAsync(ActorOrg, actor);
        await _f.SeedAsync(LineOrg, emp, old, next);
        await _f.SeedLineAsync(emp, old);

        await ExpectAsync(HttpStatusCode.OK, await PostAsync(_f.Admin(actor), "/api/admin/reporting-lines",
            Assignment(emp, next), ReportingLineAuditFixture.IfMatch(1)));

        var rows = await ReportingLineAuditFixture.AuditPageAsync(_f.GlobalAdmin("rla_reader"), actor);
        Assert.Equal(2, rows.Count);
        var assigned = Assert.Single(rows, r => r.EventType == "ReportingLineAssigned");
        var closed = Assert.Single(rows, r => r.EventType == "ReportingLineSuperseded");
        Assert.Equal(next, assigned.Detail("managerId"));
        Assert.Equal(old, closed.Detail("previousManagerId"));
        Assert.Equal(next, closed.Detail("newManagerId"));
        ReportingLineAuditFixture.AssertAttribution(rows, actor);
    }

    /// <summary>
    /// The removal is refused (409) when it would leave the organisation with two tops, so this one has its own
    /// organisation holding a single line: nothing another test or the start-up data adds can reach it.
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task RemovingALine_IsOnTheAuditPage()
    {
        const string actor = "rla_rm_actor", emp = "rla_rm_emp", mgr = "rla_rm_mgr", org = "RLA_RM";
        await _f.SeedAsync(ActorOrg, actor);
        foreach (var id in new[] { emp, mgr })
            await RegressionSeed.SeedEmployeeAsync(_f.ConnectionString, id, org, "HK");
        await _f.SeedLineAsync(emp, mgr, orgId: org);

        await ExpectAsync(HttpStatusCode.NoContent, await ReportingLineAuditFixture.SendAsync(
            _f.Admin(actor, org), HttpMethod.Delete, $"/api/admin/reporting-lines/{emp}",
            precondition: ReportingLineAuditFixture.IfMatch(1)));

        var rows = await ReportingLineAuditFixture.AuditPageAsync(_f.GlobalAdmin("rla_reader"), actor);
        Assert.Equal(1L, (long)rows.Count);
        Assert.Equal("ReportingLineSuperseded", rows[0].EventType);
        Assert.Equal(mgr, rows[0].Detail("previousManagerId"));
        Assert.Null(rows[0].Detail("newManagerId"));
        ReportingLineAuditFixture.AssertAttribution(rows, actor, org);
    }

    [Fact]
    [Trait("S154", "RED")]
    public async Task AnActingManager_AssignedReplacedAndEnded_GivesEachItsRows()
    {
        const string actor = "rla_ac_actor", emp = "rla_ac_emp", first = "rla_ac_first", second = "rla_ac_second";
        await _f.SeedAsync(ActorOrg, actor);
        await _f.SeedAsync(LineOrg, emp, first, second);
        var client = _f.Admin(actor);
        var reader = _f.GlobalAdmin("rla_reader");
        var url = $"/api/admin/reporting-lines/{emp}/acting";

        await ExpectAsync(HttpStatusCode.Created, await PostAsync(client, url,
            new { managerId = first, effectiveFrom = "2026-06-01" }, ReportingLineAuditFixture.FirstAssignment));
        var rows = await ReportingLineAuditFixture.AuditPageAsync(reader, actor);
        Assert.Equal(1L, (long)rows.Count);
        Assert.Equal("ReportingLineAssigned", rows[0].EventType);

        await ExpectAsync(HttpStatusCode.OK, await PostAsync(client, url,
            new { managerId = second, effectiveFrom = "2026-07-01" }, ReportingLineAuditFixture.IfMatch(1)));
        rows = await ReportingLineAuditFixture.AuditPageAsync(reader, actor);
        Assert.Equal(3, rows.Count);
        Assert.Equal(2, rows.Count(r => r.EventType == "ReportingLineAssigned"));
        var replaced = Assert.Single(rows, r => r.EventType == "ReportingLineSuperseded");
        Assert.Equal(first, replaced.Detail("previousManagerId"));
        Assert.Equal(second, replaced.Detail("newManagerId"));

        await using (var conn = new NpgsqlConnection(_f.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "SELECT version FROM reporting_lines WHERE employee_id = @e AND relationship = 'ACTING' " +
                "AND effective_to IS NULL", conn);
            cmd.Parameters.AddWithValue("e", emp);
            var version = Convert.ToInt64(await cmd.ExecuteScalarAsync());
            await ExpectAsync(HttpStatusCode.NoContent, await ReportingLineAuditFixture.SendAsync(
                client, HttpMethod.Delete, url, precondition: ReportingLineAuditFixture.IfMatch(version)));
        }

        rows = await ReportingLineAuditFixture.AuditPageAsync(reader, actor);
        Assert.Equal(4, rows.Count);
        Assert.Single(rows, r => r.EventType == "ReportingLineSuperseded" && r.Detail("newManagerId") is null
                                                                        && r.Detail("previousManagerId") == second);
        ReportingLineAuditFixture.AssertAttribution(rows, actor);
    }

    // ── C-1: the three other writers ──

    [Fact]
    [Trait("S154", "RED")]
    public async Task CreatingAPersonWithAnApprover_PutsTheFirstLineOnTheAuditPage()
    {
        const string actor = "rla_cr_actor", approver = "rla_cr_mgr", created = "rla_cr_new";
        await _f.SeedAsync(ActorOrg, actor);
        await _f.SeedAsync(LineOrg, approver);

        await ExpectAsync(HttpStatusCode.Created, await PostAsync(_f.Admin(actor), "/api/admin/users", new
        {
            userId = created,
            username = created,
            password = "Passw0rd!Test",
            displayName = created,
            primaryOrgId = LineOrg,
            agreementCode = "HK",
            okVersion = "OK24",
            approverId = approver,
        }));

        var rows = await ReportingLineAuditFixture.AuditPageAsync(_f.GlobalAdmin("rla_reader"), actor);
        Assert.Equal(1L, (long)rows.Count);
        Assert.Equal("ReportingLineAssigned", rows[0].EventType);
        Assert.Equal(created, rows[0].Detail("employeeId"));
        Assert.Equal(approver, rows[0].Detail("managerId"));
        ReportingLineAuditFixture.AssertAttribution(rows, actor);
    }

    [Fact]
    [Trait("S154", "RED")]
    public async Task RemovingAManagerWithReassignment_GivesARowForEveryLineClosedAndOpened()
    {
        const string actor = "rla_rp_actor", leaving = "rla_rp_leaving", above = "rla_rp_above",
            report = "rla_rp_report", acting = "rla_rp_acting", stand = "rla_rp_repl";
        await _f.SeedAsync(ActorOrg, actor);
        await _f.SeedAsync(LineOrg, leaving, above, report, acting, stand);
        await _f.SeedLineAsync(leaving, above);
        await _f.SeedLineAsync(report, leaving);
        await _f.SeedLineAsync(acting, leaving, "ACTING");

        await ExpectAsync(HttpStatusCode.OK, await PostAsync(_f.Admin(actor),
            $"/api/admin/reporting-lines/{leaving}/remove",
            new { replacements = new Dictionary<string, string> { [report] = stand } }));

        var rows = await ReportingLineAuditFixture.AuditPageAsync(_f.GlobalAdmin("rla_reader"), actor);
        Assert.Equal(4, rows.Count);
        var assigned = Assert.Single(rows, r => r.EventType == "ReportingLineAssigned");
        Assert.Equal(report, assigned.Detail("employeeId"));
        Assert.Equal(stand, assigned.Detail("managerId"));
        var closed = rows.Where(r => r.EventType == "ReportingLineSuperseded")
            .Select(r => (r.Detail("employeeId"), r.Detail("previousManagerId"), r.Detail("newManagerId")))
            .OrderBy(t => t.Item1, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(
            new (string?, string?, string?)[] { (acting, leaving, null), (leaving, above, null), (report, leaving, stand) },
            closed);
        ReportingLineAuditFixture.AssertAttribution(rows, actor);
    }

    [Fact]
    [Trait("S154", "RED")]
    public async Task ATransfer_PutsTheClosedLineAndTheEndedStandInOnTheAuditPage()
    {
        const string actor = "rla_tr_actor", mover = "rla_tr_mover", mgr = "rla_tr_mgr", absent = "rla_tr_absent";
        await _f.SeedAsync(ActorOrg, actor);
        await _f.SeedAsync(LineOrg, mover, mgr, absent);
        await _f.SeedLineAsync(mover, mgr);
        var vikarId = Guid.NewGuid();
        await using (var conn = new NpgsqlConnection(_f.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """
                INSERT INTO manager_vikar (vikar_id, absent_approver_id, vikar_user_id, until_date, reason,
                                           organisation_id, created_by)
                VALUES (@id, @absent, @vikar, DATE '2099-01-01', 'FERIE', @org, 'TEST')
                """, conn);
            cmd.Parameters.AddWithValue("id", vikarId);
            cmd.Parameters.AddWithValue("absent", absent);
            cmd.Parameters.AddWithValue("vikar", mover);
            cmd.Parameters.AddWithValue("org", LineOrg);
            await cmd.ExecuteNonQueryAsync();
        }

        // A transfer takes effect on the day sent; the UTC day is never ahead of the server's Danish day.
        var today = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd");
        await ExpectAsync(HttpStatusCode.OK, await ReportingLineAuditFixture.SendAsync(
            _f.Admin(actor, LineOrg, ActorOrg), HttpMethod.Put, $"/api/admin/users/{mover}",
            new { primaryOrgId = ActorOrg, effectiveFrom = today }, ReportingLineAuditFixture.IfMatch(1)));

        var rows = await ReportingLineAuditFixture.AuditPageAsync(_f.GlobalAdmin("rla_reader"), actor);
        Assert.Equal(2, rows.Count);
        var closed = Assert.Single(rows, r => r.EventType == "ReportingLineSuperseded");
        Assert.Equal(mover, closed.Detail("employeeId"));
        Assert.Equal(mgr, closed.Detail("previousManagerId"));
        var ended = Assert.Single(rows, r => r.EventType == "ManagerVikarEnded");
        Assert.Equal(vikarId.ToString(), ended.TargetResourceId);
        Assert.Equal("APPROVER_REMOVED", ended.Detail("endReason"));
        ReportingLineAuditFixture.AssertAttribution(rows, actor);
    }

    // ── C-5: who may see the new rows ──

    /// <summary>
    /// The actor belongs to STY05, the line is in STY02. HR in STY02 sees the row (the control). Neither HR in
    /// STY05 (the actor's own organisation) nor a person who is HR in STY05 and leader in STY02 does.
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task TheRow_IsSeenByHrInTheLinesOrganisation_AndByNobodyElse()
    {
        const string actor = "rla_vis_actor", emp = "rla_vis_emp", mgr = "rla_vis_mgr";
        await _f.SeedAsync(ActorOrg, actor);
        await _f.SeedAsync(LineOrg, emp, mgr);
        await ExpectAsync(HttpStatusCode.Created, await PostAsync(_f.Admin(actor), "/api/admin/reporting-lines",
            Assignment(emp, mgr), ReportingLineAuditFixture.FirstAssignment));

        var right = await ReportingLineAuditFixture.AuditPageAsync(
            _f.Viewer("rla_vis_hr_b", (StatsTidRoles.LocalHR, LineOrg)), actor);
        var other = await ReportingLineAuditFixture.AuditPageAsync(
            _f.Viewer("rla_vis_hr_a", (StatsTidRoles.LocalHR, ActorOrg)), actor);
        var mixed = await ReportingLineAuditFixture.AuditPageAsync(
            _f.Viewer("rla_vis_mixed", (StatsTidRoles.LocalHR, ActorOrg), (StatsTidRoles.LocalLeader, LineOrg)),
            actor);

        Assert.Equal(1L, (long)right.Count);
        Assert.Equal(ActorOrg, right[0].ActorPrimaryOrgId);
        Assert.Empty(other);
        Assert.Empty(mixed);
    }

    // ── C-3: a restart adds nothing twice ──

    /// <summary>
    /// The start-up backfill replays stored events into the audit table. After a restart each reporting-line event
    /// still has exactly one row.
    ///
    /// <para><b>Red conditions</b>: GUARD, green today (the backfill adds the one row). Goes red by MUTATION: in
    /// the endpoint, insert the audit row under a new id instead of the queued event's <c>EventId</c>; the backfill
    /// then adds a second row, and this reads 2 rows for that id's event or an unmatched extra row.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GUARD")]
    public async Task ARestart_AddsNoDuplicateRows()
    {
        const string actor = "rla_rs_actor", emp = "rla_rs_emp", old = "rla_rs_old", next = "rla_rs_new";
        await _f.SeedAsync(ActorOrg, actor);
        await _f.SeedAsync(LineOrg, emp, old, next);
        await _f.SeedLineAsync(emp, old);
        await ExpectAsync(HttpStatusCode.OK, await PostAsync(_f.Admin(actor), "/api/admin/reporting-lines",
            Assignment(emp, next), ReportingLineAuditFixture.IfMatch(1)));
        var streams = new[] { $"reporting-line-{emp}" };

        // The publisher moves the queued events to the event store, which is what the backfill reads.
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while ((await _f.RowsPerEventAsync(streams)).Count < 2)
        {
            Assert.True(DateTime.UtcNow < deadline, "The two events were not published within 30 seconds.");
            await Task.Delay(100);
        }

        using var restarted = new StatsTidWebApplicationFactory(_f.ConnectionString);
        _ = restarted.CreateClient();

        var perEvent = await _f.RowsPerEventAsync(streams);
        Assert.Equal(new long[] { 1, 1 }, perEvent.Select(e => e.Rows).ToArray());

        // Rows for this change under any other event id would be duplicates the join above cannot see.
        var page = await ReportingLineAuditFixture.AuditPageAsync(_f.GlobalAdmin("rla_reader"), actor);
        Assert.Equal(2, page.Count);
    }
}
