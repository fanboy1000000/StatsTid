using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Npgsql;
using StatsTid.Backend.Api.Http;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using ReportingLineModel = StatsTid.SharedKernel.Models.ReportingLine;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S152 / TASK-15212-T (AC-25, plan contract C1) — GATE: every read that shows a month carries the version
/// the last action answered with, so a person who reloads can act. The read members are TASK-15213's.
///
/// <para>The host has a fixed clock, so that March stays inside the HR lists' look-back, and a stub for the
/// rule engine the compliance read calls.</para>
///
/// <para><b>Red conditions (mutation).</b> Leave the member out of one read: the equality of that read's test
/// fails. Once per read.</para>
/// </summary>
[Trait("Category", "Docker")]
[Trait("S152", "GATE")]
[Collection("SendCommandMatrix")]
public sealed class MonthVersionReadsGateTests : MonthVersionTestBase
{
    private static readonly DateOnly Today = new(2026, 5, 15);
    private const string MonthQuery = "year=2026&month=3";

    public MonthVersionReadsGateTests(SendCommandMatrixFixture fx) : base(fx) { }

    [Theory]
    [InlineData("/api/approval/pending")]
    [InlineData("/api/approval/by-month?" + MonthQuery)]
    public async Task ListReads_CarryTheVersion(string url)
    {
        var employeeId = "s152_mv_read_list_" + (url.Contains("pending") ? "pending" : "month");
        var month = await SentMonthAsync(employeeId);

        using var host = Host(employeeId);
        var body = await GetAsync(host, Hr("s152_mv_read_hr"), url);

        AssertVersion(month, ItemFor(body, employeeId), "version");
    }

    [Fact]
    public async Task EmployeesOwnList_CarriesTheVersion()
    {
        const string employeeId = "s152_mv_read_own";
        var month = await SentMonthAsync(employeeId);

        using var host = Host(employeeId);
        var body = await GetAsync(host, EmployeeClient(employeeId), $"/api/approval/{employeeId}");

        AssertVersion(month, ItemFor(body, employeeId), "version");
    }

    [Fact]
    public async Task SkemaMonth_CarriesTheVersion()
    {
        const string employeeId = "s152_mv_read_skema";
        var month = await SentMonthAsync(employeeId);

        using var host = Host(employeeId);
        var body = await GetAsync(host, Hr("s152_mv_read_hr"), $"/api/skema/{employeeId}/month?{MonthQuery}");

        AssertVersion(month, body.GetProperty("approval"), "version");
    }

    [Fact]
    public async Task BalanceSummary_CarriesThePeriodVersion()
    {
        const string employeeId = "s152_mv_read_balance";
        var month = await SentMonthAsync(employeeId);

        using var host = Host(employeeId);
        var body = await GetAsync(host, Hr("s152_mv_read_hr"), $"/api/balance/{employeeId}/summary?{MonthQuery}");

        AssertVersion(month, body, "periodVersion");
    }

    [Fact]
    public async Task Compliance_CarriesThePeriodVersion()
    {
        const string employeeId = "s152_mv_read_compliance";
        var month = await SentMonthAsync(employeeId);

        using var host = Host(employeeId);
        var body = await GetAsync(host, Hr("s152_mv_read_hr"), $"/api/compliance/{employeeId}/period?{MonthQuery}");

        AssertVersion(month, body, "periodVersion");
    }

    /// <summary>The leader's screen: the row, then the panel's breakdown. The row's version approves.</summary>
    [Fact]
    public async Task TeamOverviewAndBreakdown_CarryThePeriodVersion_AndItApproves()
    {
        const string employeeId = "s152_mv_read_team";
        const string leaderId = "s152_mv_read_leader";
        var month = await SentMonthAsync(employeeId);
        await SeedEmployeeAsync(leaderId);
        await ExecuteAsync(
            "INSERT INTO role_assignments (user_id, role_id, org_id, scope_type, assigned_by) " +
            "VALUES (@id, 'LOCAL_LEADER', 'STY02', 'ORG_ONLY', 'TEST')", leaderId);
        await new ReportingLineRepository(Fx.Db).AssignAsync(null, new ReportingLineModel
        {
            ReportingLineId = Guid.Empty,
            EmployeeId = employeeId,
            ManagerId = leaderId,
            OrganisationId = Org,
            Relationship = "PRIMARY",
            EffectiveFrom = new DateOnly(2026, 1, 1),
            Source = "MANUAL",
            Version = 0,
            CreatedBy = "TEST",
        });
        var leader = ClientForRole(leaderId, StatsTidRoles.LocalLeader);

        using var host = Host(employeeId);
        var overview = await GetAsync(host, leader, $"/api/approval/team-overview?{MonthQuery}");
        var row = ItemFor(overview.GetProperty("employees"), employeeId);
        AssertVersion(month, row, "periodVersion");
        var breakdown = await GetAsync(host, leader, $"/api/approval/{employeeId}/allocation-breakdown?{MonthQuery}");
        AssertVersion(month, breakdown, "periodVersion");

        var shown = row.GetProperty("periodVersion").GetInt64();
        await OkAsync(await ActAsync(leader, month.PeriodId, "approve", $"\"{shown}\""));
    }

    [Fact]
    public async Task HrPastDeadline_CarriesThePeriodVersion()
    {
        const string employeeId = "s152_mv_read_late";
        var month = await SentMonthAsync(employeeId);

        using var host = Host(employeeId);
        var body = await GetAsync(host, Hr("s152_mv_read_hr"), "/api/hr/follow-up/past-deadline");

        AssertVersion(month, ItemFor(body.GetProperty("approverLate"), employeeId), "periodVersion");
    }

    [Fact]
    public async Task HrLeaverFinalMonth_CarriesThePeriodVersion()
    {
        const string employeeId = "s152_mv_read_leaver";
        var month = await SentMonthAsync(employeeId);
        await SetEmploymentWindowAsync(employeeId, start: null, end: MarchEnd);

        using var host = Host(employeeId);
        var body = await GetAsync(host, Hr("s152_mv_read_hr"), "/api/hr/follow-up/leaver-final-month");

        AssertVersion(month, ItemFor(body.GetProperty("items"), employeeId), "periodVersion");
    }

    [Fact]
    public async Task HrApprovedNotExported_CarriesThePeriodVersion()
    {
        const string employeeId = "s152_mv_read_unexported";
        var month = await ApprovedMonthAsync(employeeId);

        using var host = Host(employeeId);
        var body = await GetAsync(host, Hr("s152_mv_read_hr"), "/api/hr/follow-up/approved-not-exported");

        AssertVersion(month, ItemFor(body.GetProperty("items"), employeeId), "periodVersion");
    }

    // ─────────────────────────────────────────────────────────────────────────────────────────────

    private async Task ExecuteAsync(string sql, string id)
    {
        await using var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // a hardcoded literal at the one call site
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        cmd.Parameters.AddWithValue("id", id);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }

    private WebApplicationFactory<Program> Host(string employeeId)
        => Fx.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(new FixedTimeProvider(Today));
            services.Configure<HttpClientFactoryOptions>(RuleEngineClient.Name,
                o => o.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = new CleanComplianceStub(employeeId)));
        }));

    /// <summary>A GET on <paramref name="host"/> under <paramref name="actor"/>'s token.</summary>
    private static async Task<JsonElement> GetAsync(WebApplicationFactory<Program> host, HttpClient actor, string url)
    {
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = actor.DefaultRequestHeaders.Authorization;
        return await BodyAsync(await client.GetAsync(url), HttpStatusCode.OK);
    }

    private static JsonElement ItemFor(JsonElement array, string employeeId)
        => Assert.Single(array.EnumerateArray(), i => i.GetProperty("employeeId").GetString() == employeeId);

    private static void AssertVersion(Sent month, JsonElement holder, string member)
    {
        Assert.True(month.Version is not null, "the action's answer carries no version");
        Assert.True(holder.TryGetProperty(member, out var shown) && shown.ValueKind == JsonValueKind.Number,
            $"the read carries no {member}: {holder.GetRawText()}");
        Assert.Equal(month.Version.Value, shown.GetInt64());
    }

    private sealed class CleanComplianceStub(string employeeId) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    $$"""{"ruleId":"S152_STUB","employeeId":"{{employeeId}}","success":true,"violations":[],"warnings":[],"restNotCheckedDays":[]}""",
                    Encoding.UTF8, "application/json"),
            });
    }
}
