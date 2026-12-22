using System.Net;
using System.Net.Http.Json;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Tests.Regression.Security;

/// <summary>
/// S152 TASK-15211-T, AC-31 and AC-32 (SEC-077): what closing the Employee role must NOT take away (one's own
/// record; the access leaders, unit leaders and stand-ins have) and what it must not give (an HR-only route on
/// oneself). All of these pass before the fix; each names the mutation that must turn it red.
/// </summary>
[Trait("Category", "Docker")]
[Trait("S152", "GUARD")]
public sealed class S152EmployeeRoleGuardTests : IClassFixture<S152EmployeeRoleFixture>
{
    private readonly S152EmployeeRoleFixture _fx;
    public S152EmployeeRoleGuardTests(S152EmployeeRoleFixture fx) => _fx = fx;

    private static async Task<int> GetStatusAsync(HttpClient client, string url)
    {
        using var rsp = await client.GetAsync(url);
        return (int)rsp.StatusCode;
    }

    // ── AC-31: the own record in B ──

    /// <summary>
    /// Own reads through the active-only check.
    /// <para><b>Red conditions (mutation):</b> remove the own-record admit from the active-only core
    /// (<c>CheckEmployeeAccessAsync</c>): each status is 403 where 200 is expected.</para>
    /// </summary>
    [Fact]
    public async Task OwnReads_ActiveOnlyCheck_Are200()
    {
        var w = await _fx.NewWorldAsync();
        var me = await w.LeaderInAEmployeeInBAsync();

        Assert.Equal(200, await GetStatusAsync(me, $"/api/time-entries/{w.Me}"));
        Assert.Equal(200, await GetStatusAsync(me, $"/api/balance/{w.Me}/summary?year=2026&month=3"));
        Assert.Equal(200, await GetStatusAsync(me, $"/api/compliance/{w.Me}/period?year=2026&month=3"));
    }

    /// <summary>
    /// The person creates an overtime request for themselves (active-only check).
    /// <para><b>Red conditions (mutation):</b> state the leader minimum for a request on oneself too (or remove
    /// the own-record admit from the active-only core): 403 where 201 is expected.</para>
    /// </summary>
    [Fact]
    public async Task OwnOvertimeRequest_Is201()
    {
        var w = await _fx.NewWorldAsync();
        var me = await w.LeaderInAEmployeeInBAsync();

        using var rsp = await me.PostAsJsonAsync("/api/overtime/pre-approval", new
        {
            employeeId = w.Me, periodStart = "2026-03-01", periodEnd = "2026-03-31", maxHours = 5, reason = "x",
        });

        Assert.Equal(HttpStatusCode.Created, rsp.StatusCode);
        Assert.Equal("1", await w.ScalarAsync(
            "SELECT COUNT(*) FROM overtime_pre_approvals WHERE employee_id = @e AND status = 'PENDING'", ("e", w.Me)));
    }

    /// <summary>
    /// Own Skema save (terminated-inclusive check), on a Wednesday.
    /// <para><b>Red conditions (mutation):</b> remove the own-record admit from the terminated-inclusive core
    /// (<c>CheckEmployeeAccessIncludingTerminatedAsync</c>): 403 where 200 is expected.</para>
    /// </summary>
    [Fact]
    public async Task OwnSkemaSave_Is200()
    {
        var w = await _fx.NewWorldAsync();
        var me = await w.LeaderInAEmployeeInBAsync();

        using var rsp = await me.PostAsJsonAsync($"/api/skema/{w.Me}/save", new
        {
            year = 2026, month = 6, absences = new[] { new { date = "2026-06-10", absenceType = "SICK_DAY", hours = 7.4m } },
        });

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal("1", await w.ScalarAsync("SELECT COUNT(*) FROM absences_projection WHERE employee_id = @e", ("e", w.Me)));
    }

    /// <summary>
    /// Own year overview (terminated-inclusive check).
    /// <para><b>Red conditions (mutation):</b> remove the own-record admit from the terminated-inclusive core:
    /// 403 where 200 is expected.</para>
    /// </summary>
    [Fact]
    public async Task OwnYearOverview_Is200()
    {
        var w = await _fx.NewWorldAsync();
        var me = await w.LeaderInAEmployeeInBAsync();

        Assert.Equal(200, await GetStatusAsync(me, $"/api/balance/{w.Me}/year-overview?year=2026"));
    }

    /// <summary>
    /// Sending one's own month (terminated-inclusive check).
    /// <para><b>Red conditions (mutation):</b> remove the own-record admit from the terminated-inclusive core:
    /// 403 where 200 is expected, and no month row.</para>
    /// </summary>
    [Fact]
    public async Task OwnMonthSend_Is200()
    {
        var w = await _fx.NewWorldAsync();
        await w.CoverMarchAsync(w.Me);
        var me = await w.LeaderInAEmployeeInBAsync();

        using var rsp = await me.PostAsJsonAsync("/api/approval/send", new { employeeId = w.Me, year = 2026, month = 3 });

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal("EMPLOYEE_APPROVED", await w.ScalarAsync(
            "SELECT status FROM approval_periods WHERE employee_id = @e", ("e", w.Me)));
    }

    // ── AC-32: HR in A, Employee in B, on their OWN id ──

    /// <summary>
    /// An HR-only route states a minimum role, and owning the record never satisfies it. One route per check:
    /// start date (active-only), end date (terminated-inclusive), assigning one's own approver. The control (HR
    /// in B doing the same three) shows the requests are otherwise valid.
    /// <para><b>Red conditions (mutation):</b> let the own-record admit satisfy a stated minimum: the three 403s
    /// become 200, 200 and 201 (the end-date one only if the mutation is in the terminated-inclusive core; the
    /// other two only if it is in the active-only core).</para>
    /// </summary>
    [Fact]
    public async Task HrInAEmployeeInB_OwnId_HrOnlyRoutes_Are403()
    {
        var w = await _fx.NewWorldAsync();
        var approver = $"{w.Me}_boss";
        await w.PersonAsync(approver, w.OrgB);
        await w.RoleAsync(approver, "LOCAL_LEADER", w.OrgB);
        var hrInB = $"{w.Me}_hr";
        await w.PersonAsync(hrInB, w.OrgB);
        await w.RoleAsync(hrInB, "LOCAL_HR", w.OrgB);
        await w.RoleAsync(w.Me, "LOCAL_HR", w.OrgA);
        await w.RoleAsync(w.Me, "EMPLOYEE", w.OrgB);
        var me = w.Client(w.Me, StatsTidRoles.LocalHR, w.Hr(w.OrgA), w.Employee(w.OrgB));

        Assert.Equal(403, await GetStatusAsync(me, $"/api/admin/employees/{w.Me}/employment-start-date"));
        Assert.Equal(403, await GetStatusAsync(me, $"/api/admin/employees/{w.Me}/employment-end-date"));
        // A refused write records nothing (the request log apart; see StoredStateAsync).
        var before = await w.StoredStateAsync();
        Assert.Equal(HttpStatusCode.Forbidden, await AssignApproverAsync(me, w.Me, approver));
        Assert.Equal(before, await w.StoredStateAsync());
        Assert.Equal("0", await w.ScalarAsync("SELECT COUNT(*) FROM reporting_lines WHERE employee_id = @e", ("e", w.Me)));

        var control = w.Client(hrInB, StatsTidRoles.LocalHR, w.Hr(w.OrgB));
        Assert.Equal(200, await GetStatusAsync(control, $"/api/admin/employees/{w.Me}/employment-start-date"));
        Assert.Equal(200, await GetStatusAsync(control, $"/api/admin/employees/{w.Me}/employment-end-date"));
        Assert.Equal(HttpStatusCode.Created, await AssignApproverAsync(control, w.Me, approver));
        Assert.NotEqual(before, await w.StoredStateAsync()); // the comparison does see an accepted write
    }

    private static async Task<HttpStatusCode> AssignApproverAsync(HttpClient client, string employeeId, string managerId)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/admin/reporting-lines")
        {
            Content = JsonContent.Create(new { employeeId, managerId, relationship = "PRIMARY", effectiveFrom = "2026-01-01" }),
        };
        req.Headers.TryAddWithoutValidation("If-None-Match", "*");
        using var rsp = await client.SendAsync(req);
        return rsp.StatusCode;
    }

    // ── AC-32: existing access is unchanged ──

    /// <summary>
    /// A leader of B reads an employee in B, through both checks.
    /// <para><b>Red conditions (mutation):</b> make both cores refuse every role below LocalHR for another
    /// person: 403 where 200 is expected.</para>
    /// </summary>
    [Fact]
    public async Task Leader_ReadsOwnOrganisation()
    {
        var w = await _fx.NewWorldAsync();
        await w.SentMarchAsync(w.ColleagueB, w.OrgB);
        await w.RoleAsync(w.Me, "LOCAL_LEADER", w.OrgB);
        var leader = w.Client(w.Me, StatsTidRoles.LocalLeader, w.Leader(w.OrgB));

        Assert.Equal(200, await GetStatusAsync(leader, $"/api/skema/{w.ColleagueB}/month?year=2026&month=3"));
        Assert.Equal(200, await GetStatusAsync(leader, $"/api/time-entries/{w.ColleagueB}"));
        Assert.Equal(200, await GetStatusAsync(leader, $"/api/balance/{w.ColleagueB}/year-overview?year=2026"));
    }

    /// <summary>
    /// A unit leader whose organisation scope (A) does not cover the employee still reads the sent month.
    /// <para><b>Red conditions (mutation):</b> leave the unit-leader path out of the approver check the Skema
    /// month read falls back to: 403 where 200 is expected.</para>
    /// </summary>
    [Fact]
    public async Task UnitLeader_ReadsTheSentMonth()
    {
        var w = await _fx.NewWorldAsync();
        await w.SentMarchAsync(w.ColleagueB, w.OrgB);
        await w.UnitLeaderOfAsync(w.Me, w.ColleagueB);
        await w.RoleAsync(w.Me, "LOCAL_LEADER", w.OrgA);
        var unitLeader = w.Client(w.Me, StatsTidRoles.LocalLeader, w.Leader(w.OrgA));

        Assert.Equal(200, await GetStatusAsync(unitLeader, $"/api/skema/{w.ColleagueB}/month?year=2026&month=3"));
    }

    /// <summary>
    /// A stand-in for the employee's manager, whose organisation scope (A) does not cover the employee, still
    /// reads the sent month.
    /// <para><b>Red conditions (mutation):</b> leave the stand-in path out of the approver check: 403 where 200
    /// is expected.</para>
    /// </summary>
    [Fact]
    public async Task StandIn_ReadsTheSentMonth()
    {
        var w = await _fx.NewWorldAsync();
        var manager = $"{w.Me}_boss";
        await w.PersonAsync(manager, w.OrgB);
        await w.RoleAsync(manager, "LOCAL_LEADER", w.OrgB);
        await w.SentMarchAsync(w.ColleagueB, w.OrgB);
        await w.StandInAsync(w.ColleagueB, manager, w.Me);
        await w.RoleAsync(w.Me, "LOCAL_LEADER", w.OrgA);
        var standIn = w.Client(w.Me, StatsTidRoles.LocalLeader, w.Leader(w.OrgA));

        Assert.Equal(200, await GetStatusAsync(standIn, $"/api/skema/{w.ColleagueB}/month?year=2026&month=3"));
    }
}
