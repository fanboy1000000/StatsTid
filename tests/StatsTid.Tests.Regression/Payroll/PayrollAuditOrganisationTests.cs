using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Npgsql;
using StatsTid.Auth;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using static StatsTid.Tests.Regression.Concurrency.PayInputsLockTestKit;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S154 / TASK-15404-T (REF C4, contract K5; AC C-14 and the payroll part of C-5) - whose organisation a payroll audit row
/// names.
///
/// <para>
/// <b>In plain language.</b> When payroll exports or corrects a month, one line goes into the audit page. That line must be
/// filed under the organisation the employee belongs to (so that HR there sees it) and say which organisation the person
/// who did it belongs to. Both come from the system's own records: the employee's from the database, the actor's from the
/// sign-in. Neither may be taken from what the caller typed into the request. So every test here sends a deliberately wrong
/// organisation in the request, and the actor belongs to a third organisation, so that each of the three values is
/// distinguishable: employee STY01, actor STY02, request STY04 (another ministry).
/// </para>
///
/// <para>
/// One database, one Backend host and one payroll host for the class; each test makes its own employee and reads only that
/// employee's rows. Docker-gated: <b>CI-pending</b>.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class PayrollAuditOrganisationTests : IClassFixture<PayrollAuditOrganisationTests.World>
{
    private const string EmployeeOrg = "STY01";
    private const string ActorOrg = "STY02";
    private const string RequestOrg = "STY04";
    private const string BystanderOrg = "STY03";
    private const string Actor = "ADMIN-S154";

    private static readonly DateOnly Feb01 = new(2026, 2, 1);
    private static readonly DateOnly Feb28 = new(2026, 2, 28);
    private static readonly DateOnly Mar01 = new(2026, 3, 1);
    private static readonly DateOnly Mar31 = new(2026, 3, 31);

    private readonly World _world;

    public PayrollAuditOrganisationTests(World world) => _world = world;

    /// <summary>
    /// <b>RED.</b> AC C-14, <c>/calculate-and-export</c>.
    /// <para><b>Red conditions.</b> Today both columns come from the request's <c>profile.orgId</c>:
    /// <c>Assert.Equal() Failure</c>, expected <c>(STY01, STY02)</c>, actual <c>(STY04, STY04)</c>.</para>
    /// <para>Mutation M11 (the employee's organisation used for the actor) fails the same assertion: actual
    /// <c>(STY01, STY01)</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task Export_AuditRow_HasEmployeesOrganisation_AndTheActorsOwn()
    {
        var employee = await NewEmployeeAsync();

        await ExportMarchAsync(employee);

        Assert.Equal((EmployeeOrg, ActorOrg, Actor), await AuditRowAsync("PayrollExportGenerated", employee));
    }

    /// <summary>
    /// <b>RED.</b> AC C-14, <c>/recalculate</c>. March is exported first; the correction carries the wrong organisation too.
    /// <para><b>Red conditions.</b> Today the correction row takes both columns from the request:
    /// <c>Assert.Equal() Failure</c>, expected <c>(STY01, STY02)</c>, actual <c>(STY04, STY04)</c>.</para>
    /// <para>Mutation M11 fails it with actual <c>(STY01, STY01)</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task Recalculate_AuditRow_HasEmployeesOrganisation_AndTheActorsOwn()
    {
        var employee = await NewEmployeeAsync();
        await ExportMarchAsync(employee);

        using var response = await _world.Payroll.RecalculateAsync(employee, RequestOrg, Mar01, Mar31, Guid.NewGuid());
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"the correction: {await response.Content.ReadAsStringAsync()}");

        Assert.Equal((EmployeeOrg, ActorOrg, Actor), await AuditRowAsync("RetroactiveCorrectionRequested", employee));
    }

    /// <summary>
    /// <b>RED.</b> AC C-5 for payroll: who may see the row. HR of the organisation the request named, and a person who is HR
    /// in another organisation and only a leader in the employee's, do not see it; HR of the employee's organisation does
    /// (the control).
    /// <para><b>Red conditions.</b> Today the row is filed under the request's organisation, so HR there sees it:
    /// <c>HR of the organisation named in the request sees the employee's payroll row.</c></para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task AuditPage_PayrollRow_IsVisibleToTheEmployeesHrOnly()
    {
        var employee = await NewEmployeeAsync();
        await ExportMarchAsync(employee);

        var requestOrgHr = await SeesExportRowAsync(employee,
            new RoleScope(StatsTidRoles.LocalHR, RequestOrg, "ORG_ONLY"));
        var hrElsewhereLeaderHere = await SeesExportRowAsync(employee,
            new RoleScope(StatsTidRoles.LocalHR, BystanderOrg, "ORG_ONLY"),
            new RoleScope(StatsTidRoles.LocalLeader, EmployeeOrg, "ORG_ONLY"));
        var employeeOrgHr = await SeesExportRowAsync(employee,
            new RoleScope(StatsTidRoles.LocalHR, EmployeeOrg, "ORG_ONLY"));

        Assert.False(requestOrgHr, "HR of the organisation named in the request sees the employee's payroll row.");
        Assert.False(hrElsewhereLeaderHere, "HR elsewhere who is only a leader in the employee's organisation sees the row.");
        Assert.True(employeeOrgHr, "HR of the employee's own organisation does not see the payroll row (the control).");
    }

    // ── helpers ──────────────────────────────────────────────────────────

    private Task<string> NewEmployeeAsync() =>
        SeedPayableEmployeeAsync(_world.ConnectionString, EmployeeOrg, (Feb01, Feb28), (Mar01, Mar31));

    private async Task ExportMarchAsync(string employee)
    {
        using var response = await _world.Payroll.ExportAsync(employee, RequestOrg, Mar01, Mar31);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"the export: {await response.Content.ReadAsStringAsync()}");
    }

    /// <summary>The one audit row of this event and employee: its organisation, the actor's organisation and the actor.</summary>
    private async Task<(string? Target, string? ActorOrg, string? Actor)> AuditRowAsync(string eventType, string employee)
    {
        await using var conn = new NpgsqlConnection(_world.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT target_org_id, actor_primary_org_id, actor_id FROM audit_projection " +
            "WHERE event_type = @t AND target_resource_id = @e", conn);
        cmd.Parameters.AddWithValue("t", eventType);
        cmd.Parameters.AddWithValue("e", employee);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), $"no {eventType} audit row for {employee}.");
        var row = (
            reader.IsDBNull(0) ? null : reader.GetString(0),
            reader.IsDBNull(1) ? null : reader.GetString(1),
            reader.IsDBNull(2) ? null : reader.GetString(2));
        Assert.False(await reader.ReadAsync(), $"more than one {eventType} audit row for {employee}.");
        return row;
    }

    /// <summary>Whether a signed-in person with these scopes finds the employee's export row on the audit page.</summary>
    private async Task<bool> SeesExportRowAsync(string employee, params RoleScope[] scopes)
    {
        using var client = _world.Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", Token("HR-S154", StatsTidRoles.LocalHR, scopes[0].OrgId, scopes));
        using var response = await client.GetAsync("/api/admin/audit?eventTypes=PayrollExportGenerated&pageSize=500");
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"the audit page: {(int)response.StatusCode} {text}");
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.GetProperty("rows").EnumerateArray()
            .Any(r => r.GetProperty("targetResourceId").GetString() == employee);
    }

    private static string Token(string id, string role, string? orgId, RoleScope[] scopes) =>
        new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = PayrollHostFactory.DevSigningKey,
            ExpirationMinutes = 60,
        }).GenerateToken(employeeId: id, name: id, role: role, agreementCode: "AC", orgId: orgId, scopes: scopes);

    /// <summary>One database, one Backend host and one payroll host whose caller is a GlobalAdmin of STY02.</summary>
    public sealed class World : IAsyncLifetime
    {
        private TestFixtures.DockerHarness _harness = null!;
        private PayrollHost _payroll = null!;

        internal string ConnectionString => _harness.ConnectionString;
        internal StatsTidWebApplicationFactory Factory { get; private set; } = null!;
        internal PayrollHost Payroll => _payroll;

        public async Task InitializeAsync()
        {
            _harness = await TestFixtures.DockerHarness.StartAsync();
            await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(ConnectionString);
            Factory = new StatsTidWebApplicationFactory(ConnectionString);
            using (Factory.CreateClient()) { } // boots the Backend host before anything is seeded (PAT-008)
            await TestFixtures.SeedWageTypeMappingsAsync(_harness.Factory);
            _payroll = PayrollHost.Start(ConnectionString);
            _payroll.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer", Token(Actor, StatsTidRoles.GlobalAdmin, ActorOrg,
                    new[] { new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL") }));
        }

        public async Task DisposeAsync()
        {
            if (_payroll is not null)
                await _payroll.DisposeAsync();
            Factory?.Dispose();
            if (_harness is not null)
                await _harness.DisposeAsync();
        }
    }
}
