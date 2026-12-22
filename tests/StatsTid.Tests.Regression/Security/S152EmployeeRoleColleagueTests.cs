using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Tests.Regression.Security;

/// <summary>
/// S152 TASK-15211-T, AC-30 (SEC-077). Somebody who is a leader in organisation A and a plain employee in
/// organisation B gets nothing of anybody else's in B: a role below leader never admits to another person's
/// record, a global one included. Expected values are AC-30's (403, and no row of B in the lists).
/// </summary>
[Trait("Category", "Docker")]
[Trait("S152", "RED")]
public sealed class S152EmployeeRoleColleagueTests : IClassFixture<S152EmployeeRoleFixture>
{
    private readonly S152EmployeeRoleFixture _fx;
    public S152EmployeeRoleColleagueTests(S152EmployeeRoleFixture fx) => _fx = fx;

    private static async Task<string> GetStatusesAsync(HttpClient client, params (string Name, string Url)[] reads)
    {
        var lines = new List<string>();
        foreach (var (name, url) in reads)
        {
            using var rsp = await client.GetAsync(url);
            lines.Add($"{name}={(int)rsp.StatusCode}");
        }
        return string.Join("\n", lines);
    }

    private static string All(int status, params (string Name, string Url)[] reads) =>
        string.Join("\n", reads.Select(r => $"{r.Name}={status}"));

    private static (string Name, string Url)[] ActiveOnlyReads(string emp) => new[]
    {
        ("skema", $"/api/skema/{emp}/month?year=2026&month=3"),
        ("compliance", $"/api/compliance/{emp}/period?year=2026&month=3"),
        ("compensatory-rest", $"/api/compliance/{emp}/compensatory-rest"),
        ("balance-summary", $"/api/balance/{emp}/summary?year=2026&month=3"),
        ("balance-series", $"/api/balance/{emp}/series?year=2026&month=3"),
        ("time-entries", $"/api/time-entries/{emp}"),
        ("absences", $"/api/absences/{emp}"),
        ("overtime-balance", $"/api/overtime/{emp}/balance?year=2026"),
        ("overtime-pre-approvals", $"/api/overtime/{emp}/pre-approvals"),
        ("compensation-choice", $"/api/overtime/{emp}/compensation-choice?periodYear=2026"),
        ("reporting-line", $"/api/admin/reporting-lines/{emp}"),
        ("approval-periods", $"/api/approval/{emp}"),
        ("direct-reports", $"/api/admin/reporting-lines/{emp}/reports"),
    };

    /// <summary>
    /// The reads that go through the active-only check. The Skema month goes through the terminated-inclusive
    /// check first (to classify the reader) and then the active-only one.
    /// <para><b>Red conditions:</b> today the Employee scope in B covers the colleague, so the reads answer 200:
    /// the string comparison shows e.g. <c>skema=200</c>, <c>compliance=200</c> where 403 is expected. The
    /// control (the same person reading a colleague in A, where they are leader) is 200 before and after.</para>
    /// </summary>
    [Fact]
    public async Task ColleagueInB_ActiveOnlyReads_Are403_ColleagueInA_Are200()
    {
        var w = await _fx.NewWorldAsync();
        await w.SentMarchAsync(w.ColleagueA, w.OrgA);
        await w.SentMarchAsync(w.ColleagueB, w.OrgB);
        await w.OvertimeBalanceAsync(w.ColleagueB);
        var me = await w.LeaderInAEmployeeInBAsync();

        var reads = ActiveOnlyReads(w.ColleagueB);
        Assert.Equal(All(403, reads), await GetStatusesAsync(me, reads));

        (string, string)[] control =
        {
            ("skema", $"/api/skema/{w.ColleagueA}/month?year=2026&month=3"),
            ("balance-summary", $"/api/balance/{w.ColleagueA}/summary?year=2026&month=3"),
            ("time-entries", $"/api/time-entries/{w.ColleagueA}"),
        };
        Assert.Equal(All(200, control), await GetStatusesAsync(me, control));
    }

    /// <summary>
    /// The year overview goes through the terminated-inclusive check.
    /// <para><b>Red conditions:</b> today it answers 200 for the colleague in B:
    /// <c>Assert.Equal() Failure: Expected: Forbidden, Actual: OK</c>.</para>
    /// </summary>
    [Fact]
    public async Task ColleagueInB_YearOverview_Is403_ColleagueInA_Is200()
    {
        var w = await _fx.NewWorldAsync();
        var me = await w.LeaderInAEmployeeInBAsync();

        using var denied = await me.GetAsync($"/api/balance/{w.ColleagueB}/year-overview?year=2026");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        using var own = await me.GetAsync($"/api/balance/{w.ColleagueA}/year-overview?year=2026");
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
    }

    /// <summary>
    /// The person cannot decide or create overtime for a colleague in B, and nothing is written: no row, event,
    /// outbox message or audit row (<see cref="S152World.StoredStateAsync"/> says what is compared and what is not).
    /// <para><b>Red conditions:</b> today the Employee scope admits, so the statuses are
    /// <c>approve=200, reject=200, compensate=200, create=201</c> instead of 403.</para>
    /// </summary>
    [Fact]
    public async Task ColleagueInB_OvertimeDecisions_Are403_AndNothingChanges()
    {
        var w = await _fx.NewWorldAsync();
        var toApprove = await w.PendingPreApprovalAsync(w.ColleagueB);
        var toReject = await w.PendingPreApprovalAsync(w.ColleagueB);
        await w.OvertimeBalanceAsync(w.ColleagueB);
        var me = await w.LeaderInAEmployeeInBAsync();
        var before = await w.StoredStateAsync();

        using var approve = await me.PutAsJsonAsync($"/api/overtime/pre-approval/{toApprove}/approve", new { reason = "x" });
        using var reject = await me.PutAsJsonAsync($"/api/overtime/pre-approval/{toReject}/reject", new { reason = "x" });
        using var compensate = await me.PostAsJsonAsync(
            $"/api/overtime/{w.ColleagueB}/compensate", new { periodYear = 2026, hours = 2, compensationType = "PAYOUT" });
        using var create = await me.PostAsJsonAsync("/api/overtime/pre-approval", new
        {
            employeeId = w.ColleagueB, periodStart = "2026-04-01", periodEnd = "2026-04-30", maxHours = 3, reason = "x",
        });

        Assert.Equal(
            "approve=403 reject=403 compensate=403 create=403",
            $"approve={(int)approve.StatusCode} reject={(int)reject.StatusCode} " +
            $"compensate={(int)compensate.StatusCode} create={(int)create.StatusCode}");

        Assert.Equal(before, await w.StoredStateAsync());
        Assert.Equal("PENDING,PENDING", await w.ScalarAsync(
            "SELECT string_agg(status, ',') FROM overtime_pre_approvals WHERE employee_id = @e", ("e", w.ColleagueB)));
        Assert.Equal("0", await w.ScalarAsync(
            "SELECT paid_out FROM overtime_balances WHERE employee_id = @e", ("e", w.ColleagueB)));
    }

    private static async Task<string> IdsAsync(HttpClient client, string url, string member)
    {
        using var rsp = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        var rows = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        return string.Join(",", rows.EnumerateArray().Select(r => r.GetProperty(member).GetString()).OrderBy(s => s, StringComparer.Ordinal));
    }

    /// <summary>
    /// The three lists (pending, by month, overtime pre-approvals) hold exactly A's row, never B's.
    /// <para><b>Red conditions:</b> today each list also holds the colleague in B, so the first comparison fails
    /// with <c>Expected: "pending=s152_ca_..."</c>, <c>Actual: "pending=s152_ca_...,s152_cb_..."</c>.</para>
    /// </summary>
    [Fact]
    public async Task Lists_HoldOnlyOrganisationA()
    {
        var w = await _fx.NewWorldAsync();
        await w.SentMarchAsync(w.ColleagueA, w.OrgA);
        await w.SentMarchAsync(w.ColleagueB, w.OrgB);
        await w.PendingPreApprovalAsync(w.ColleagueA);
        await w.PendingPreApprovalAsync(w.ColleagueB);
        var me = await w.LeaderInAEmployeeInBAsync();

        await AssertListsHoldOnlyColleagueAAsync(w, me);
    }

    private static async Task AssertListsHoldOnlyColleagueAAsync(S152World w, HttpClient me)
    {
        Assert.Equal($"pending={w.ColleagueA}", "pending=" + await IdsAsync(me, "/api/approval/pending", "employeeId"));
        Assert.Equal($"by-month={w.ColleagueA}", "by-month=" + await IdsAsync(me, "/api/approval/by-month?year=2026&month=3", "employeeId"));
        Assert.Equal($"overtime={w.ColleagueA}", "overtime=" + await IdsAsync(me, "/api/overtime/pre-approvals", "employeeId"));
    }

    /// <summary>
    /// A GLOBAL Employee scope is still a role below leader: it opens nobody else's record and adds no row to
    /// a list.
    /// <para><b>Red conditions:</b> today the global scope admits every record (<c>time-entries=200</c> where
    /// 403 is expected), and the lists hold every organisation's rows.</para>
    /// </summary>
    [Fact]
    public async Task GlobalEmployeeScope_OpensNoColleague_AndAddsNoListRow()
    {
        var w = await _fx.NewWorldAsync();
        await w.SentMarchAsync(w.ColleagueA, w.OrgA);
        await w.SentMarchAsync(w.ColleagueB, w.OrgB);
        await w.PendingPreApprovalAsync(w.ColleagueA);
        await w.PendingPreApprovalAsync(w.ColleagueB);
        var me = w.Client(w.Me, StatsTidRoles.LocalLeader,
            w.Leader(w.OrgA), new RoleScope(StatsTidRoles.Employee, null, "GLOBAL"));

        (string, string)[] reads =
        {
            ("time-entries", $"/api/time-entries/{w.ColleagueB}"),
            ("year-overview", $"/api/balance/{w.ColleagueB}/year-overview?year=2026"),
        };
        Assert.Equal(All(403, reads), await GetStatusesAsync(me, reads));
        await AssertListsHoldOnlyColleagueAAsync(w, me);
    }
}
