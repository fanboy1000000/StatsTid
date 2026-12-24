using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using StatsTid.Infrastructure;
using ReportingLineModel = StatsTid.SharedKernel.Models.ReportingLine;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.TestSupport;
using Xunit;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S154 TASK-15405-T, the record of an accepted send (contract K1): the server's own list of blank weekdays, never
/// the browser's dates, in the event, its audit row and <c>approval_periods.blank_weekdays</c>.
///
/// <para>GATE: these read the column and the recorded fields the sprint creates, so they cannot pass today; they
/// join CI at CI-2. Docker-gated.</para>
/// </summary>
[Trait("Category", "Docker")]
[Collection("SendCommandMatrix")]
public sealed class SendBlankDaysRecordTests : SendBlankDaysTestBase
{
    public SendBlankDaysRecordTests(SendCommandMatrixFixture fx) : base(fx) { }

    private async Task<string> SeedFridayPartTimerAsync(string emp)
    {
        var org = await SeedOrgAndEmployeeAsync(emp, partTimeFraction: 0.8m);
        await EnterHoursAsync(emp, 2026, 3, _ => 7.4m, MarchFridays);
        return org;
    }

    /// <summary>
    /// A-4, A-5. The browser acknowledges the four Fridays (one filled after the first refusal), a weekend day and a
    /// filled Monday. The column, the event and the audit row hold the three blank Fridays only, and the
    /// <c>approval_audit</c> comment is unchanged. The leader's team-overview row reads the same three days.
    /// <para><b>Gate.</b> Mutation M13 (record the browser's dates) records 6, 7 and 9 March too.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GATE")]
    public async Task RecordedListIsTheServers_NotTheBrowsersDates()
    {
        const string emp = "t154_r_a4";
        var org = await SeedFridayPartTimerAsync(emp);
        using var client = EmployeeClient(emp, org);
        await ReadRefusalAsync(await PostSendAsync(client, emp));
        await AllocatedAsync(emp, Mar(6), 7.4m, "NORMAL", taskId: null); // filled after the dialog was shown

        await AssertOkEmployeeApprovedAsync(
            await PostSendWithAckAsync(client, emp, 2026, 3, [.. MarchFridays, Mar(7), Mar(9)]));

        var periodId = (await FindPeriodIdAsync(emp, MarchStart, MarchEnd))!.Value;
        await AssertRecordedAsync(emp, periodId, "2026-03-13", "2026-03-20", "2026-03-27");
        Assert.Equal("Employee self-approval", await ReadFirstAuditCommentAsync(periodId, "SUBMITTED"));

        // S156 K1: what the send stored is what the leader's list reads.
        const string leader = "t154_r_a4_leader";
        await SeedLeaderAsync(leader, emp, org);
        using var leaderClient = ClientForRole(leader, StatsTidRoles.LocalLeader, org);
        var overview = await leaderClient.GetAsync("/api/approval/team-overview?year=2026&month=3");
        await AssertStatusAsync(overview, HttpStatusCode.OK);
        using var body = JsonDocument.Parse(await overview.Content.ReadAsStringAsync());
        var row = body.RootElement.GetProperty("employees").EnumerateArray()
            .Single(e => e.GetProperty("employeeId").GetString() == emp);
        BlankWeekdaysAssert.Listed(row, "2026-03-13", "2026-03-20", "2026-03-27");
    }

    /// <summary>A leader in <paramref name="org"/> whose authority over the employee is one reporting line.</summary>
    private async Task SeedLeaderAsync(string leaderId, string employeeId, string org)
    {
        await RegressionSeed.SeedEmployeeAsync(Fx.ConnectionString, leaderId, org, "HK", "OK24", ensureOrg: false);
        await ExecAsync(
            "INSERT INTO role_assignments (user_id, role_id, org_id, scope_type, assigned_by) " +
            "VALUES (@id, 'LOCAL_LEADER', @org, 'ORG_ONLY', 'TEST')",
            ("id", leaderId), ("org", org));
        await new ReportingLineRepository(Fx.Db).AssignAsync(null, new ReportingLineModel
        {
            ReportingLineId = Guid.Empty,
            EmployeeId = employeeId,
            ManagerId = leaderId,
            OrganisationId = org,
            Relationship = "PRIMARY",
            EffectiveFrom = new DateOnly(2026, 1, 1),
            Source = "MANUAL",
            Version = 0,
            CreatedBy = "TEST",
        });
    }

    /// <summary>
    /// K1: a month with every weekday covered records an empty list, not nothing.
    /// <para><b>Gate.</b> Mutation: leaving the field null on an event with no blank days omits
    /// <c>blankWeekdays</c> from the payload.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GATE")]
    public async Task CoveredMonth_RecordsAnEmptyList()
    {
        const string emp = "t154_r_empty";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 3);
        using var client = EmployeeClient(emp, org);

        await AssertOkEmployeeApprovedAsync(await PostSendAsync(client, emp));

        await AssertRecordedAsync(emp, (await FindPeriodIdAsync(emp, MarchStart, MarchEnd))!.Value);
    }

    /// <summary>
    /// A-3. After a refusal naming four days, a filled Monday becomes blank; the acknowledgement of the four is
    /// refused with all five and nothing is stored.
    /// <para><b>Gate.</b> Mutation: trusting the earlier list sends the month.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GATE")]
    public async Task AFifthDayTurnedBlank_RefusesTheOldAcknowledgement_NamingAllFive()
    {
        const string emp = "t154_r_a3";
        var org = await SeedFridayPartTimerAsync(emp);
        using var client = EmployeeClient(emp, org);
        await ReadRefusalAsync(await PostSendAsync(client, emp));
        await ExecAsync("DELETE FROM time_entries_projection WHERE employee_id = @e AND date = @d", ("e", emp), ("d", Mar(9)));

        var root = await ReadRefusalAsync(await PostSendWithAckAsync(client, emp, 2026, 3, MarchFridays));

        AssertBlankDays(root, Ok(Mar(6)), Ok(Mar(9)), Ok(Mar(13)), Ok(Mar(20)), Ok(Mar(27)));
        await AssertNothingStoredAsync(emp, 2026, 3);
    }

    /// <summary>
    /// K1: reopening empties the column; the next send records the list as it is then.
    /// <para><b>Gate.</b> Mutation: keeping the list on the return to DRAFT fails the emptiness assertion; not
    /// replacing it at the resend leaves 6 March in the column.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GATE")]
    public async Task ReopenEmptiesTheColumn_AndTheResendReplacesTheList()
    {
        const string emp = "t154_r_reopen";
        var org = await SeedFridayPartTimerAsync(emp);
        using var client = EmployeeClient(emp, org);
        await AssertOkEmployeeApprovedAsync(await PostSendWithAckAsync(client, emp, 2026, 3, MarchFridays));
        var periodId = (await FindPeriodIdAsync(emp, MarchStart, MarchEnd))!.Value;

        await AssertStatusAsync(await PostReopenAsync(client, periodId, "S154 reopen"), HttpStatusCode.OK);
        Assert.Empty(await ReadColumnAsync(periodId));

        await AllocatedAsync(emp, Mar(6), 7.4m, "NORMAL", taskId: null);
        await AssertOkEmployeeApprovedAsync(await PostSendWithAckAsync(client, emp, 2026, 3, MarchFridays));

        Assert.Equal(new[] { Mar(13), Mar(20), Mar(27) }, await ReadColumnAsync(periodId));
    }

    /// <summary>
    /// A-12, K1. The configuration cannot be read (the central repository is on an unreachable database): 503 as
    /// today's screens answer it, with or without acknowledgement, and nothing stored.
    /// <para><b>Gate.</b> Mutation: treating a failed read as "cannot accept" answers 422, and as "no hours" sends.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GATE")]
    public async Task ConfigurationCannotBeRead_503_AndNothingStored()
    {
        const string emp = "t154_r_503";
        var org = await SeedFridayPartTimerAsync(emp);
        using var host = Fx.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ConfigResolutionService>();
            services.AddSingleton(_ =>
            {
                var broken = new DbConnectionFactory("Host=localhost;Port=1;Database=na;Username=na;Password=na;Timeout=1;Command Timeout=1");
                return new ConfigResolutionService(
                    new AgreementConfigRepository(broken), new LocalConfigurationRepository(broken),
                    new PositionOverrideRepository(broken), new LocalAgreementProfileRepository(broken),
                    NullLogger<ConfigResolutionService>.Instance);
            });
        }));
        using var client = EmployeeClientOn(host, emp, org);

        foreach (var rsp in new[]
                 {
                     await PostSendAsync(client, emp),
                     await PostSendWithAckAsync(client, emp, 2026, 3, MarchFridays),
                 })
        {
            var body = await rsp.Content.ReadAsStringAsync();
            Assert.True(rsp.StatusCode == HttpStatusCode.ServiceUnavailable, $"expected 503, got {(int)rsp.StatusCode}: {body}");
            Assert.Equal("""{"error":"Agreement configuration service unavailable"}""", body);
        }
        await AssertNothingStoredAsync(emp, 2026, 3);
    }

    // ── reads ──────────────────────────────────────────────────────────────────────────────────────

    private async Task AssertRecordedAsync(string emp, Guid periodId, params string[] dates)
    {
        Assert.Equal(dates, (await ReadColumnAsync(periodId)).Select(Iso).ToArray());

        var payload = await JsonScalarAsync(
            "SELECT (event_payload->'blankWeekdays')::text FROM outbox_events WHERE stream_id = @v AND event_type = 'PeriodEmployeeApproved' ORDER BY outbox_id DESC LIMIT 1",
            $"approval-{emp}-{Iso(MarchStart)}");
        Assert.Equal(dates, payload);

        var details = await JsonScalarAsync(
            "SELECT (details->'blankWeekdays')::text FROM audit_projection WHERE target_resource_id = @v AND event_type = 'PeriodEmployeeApproved' ORDER BY outbox_id DESC LIMIT 1",
            periodId.ToString());
        Assert.Equal(dates, details);
    }

    private async Task<DateOnly[]> ReadColumnAsync(Guid periodId)
    {
        await using var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT blank_weekdays FROM approval_periods WHERE period_id = @id", conn);
        cmd.Parameters.AddWithValue("id", periodId);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "no approval_periods row");
        return reader.GetFieldValue<DateOnly[]>(0);
    }

#pragma warning disable CA2100 // the two callers pass literal SQL
    private async Task<string[]> JsonScalarAsync(string sql, string value)
    {
        await using var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        cmd.Parameters.AddWithValue("v", value);
        var json = await cmd.ExecuteScalarAsync() as string;
        Assert.True(json is not null, "the record carries no blankWeekdays");
        return JsonSerializer.Deserialize<string[]>(json!)!;
    }
}
