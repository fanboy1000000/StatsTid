using System.Net;

namespace StatsTid.Tests.Regression.ReportingLine;

/// <summary>
/// S157 / TASK-15703 (QUAL-325; REF criterion 15; contract K8: "All its callers get it").
///
/// <para><b>Plain language.</b> An approver can be chosen from a later day. Whatever closes such a line before that
/// day — removing it, moving the person, deactivating the person, removing a manager — must leave a line that
/// covers no days: it ends on the day it was to start. The business date in every test is 20 March 2026; the
/// future lines start on 1 April.</para>
///
/// <para><b>Red conditions</b> (all tests): today each operation succeeds but stores the end 2026-03-20, before the
/// start: "Assert.Equal() Failure", actual "... 2026-04-01..2026-03-20". Mutation M23 (the end is corrected in one
/// route instead of in <c>RemoveAsync</c>): every test whose route was not corrected stays red.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class ApproverLineClosersTests : IClassFixture<ApproverLineFixture>
{
    private const string Org = ApproverLineFixture.Org;
    private const string OtherOrg = ApproverLineFixture.OtherOrg;
    private const string Zero = "2026-04-01..2026-04-01";
    private static readonly (string, string) First = ReportingLineAuditFixture.FirstAssignment;

    private readonly ApproverLineFixture _f;

    public ApproverLineClosersTests(ApproverLineFixture fixture) => _f = fixture;

    private static Task ExpectAsync(HttpStatusCode code, HttpResponseMessage response) =>
        ReportingLineAuditFixture.ExpectAsync(code, response);

    /// <summary>An ordinary and an acting approver, both from 1 April.</summary>
    private static async Task FutureLinesAsync(HttpClient admin, string person, string primary, string acting)
    {
        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignAsync(admin, person, primary, "2026-04-01", First));
        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignActingAsync(admin, person, acting, "2026-04-01", First));
    }

    /// <summary><b>RED.</b> Removal of a future acting line (the ordinary kind is in
    /// <see cref="ApproverLineDatesTests"/>).</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task RemovingAFutureActingLine_LeavesALineThatCoversNoDays()
    {
        const string person = "s157ac_p1", acting = "s157ac_v1";
        await _f.SeedPeopleAsync(person, acting);
        var admin = _f.Admin("s157ac_admin1");
        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignActingAsync(admin, person, acting, "2026-04-01", First));

        await ApproverLineFixture.RemoveAsync(admin, person, version: 1, acting: true);

        Assert.Equal($"ACTING {acting} {Zero}", await _f.LinesAsync(person));
        Assert.Equal($"{acting} {Zero}", await _f.ClosedEventsAsync(person));
    }

    /// <summary><b>RED.</b> The person is moved to another organisation; both future lines are closed.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task MovingAPersonWithFutureLines_Succeeds_AndTheLinesCoverNoDays()
    {
        const string person = "s157ac_p2", primary = "s157ac_a2", acting = "s157ac_v2";
        await _f.SeedPeopleAsync(person, primary, acting);
        var admin = _f.Admin("s157ac_admin2", Org, OtherOrg);
        await FutureLinesAsync(admin, person, primary, acting);

        var moved = await ReportingLineAuditFixture.SendAsync(
            admin, HttpMethod.Put, $"/api/admin/users/{person}", new { primaryOrgId = OtherOrg },
            ReportingLineAuditFixture.IfMatch(1));

        await ExpectAsync(HttpStatusCode.OK, moved);
        Assert.Equal($"ACTING {acting} {Zero}; PRIMARY {primary} {Zero}", await _f.LinesAsync(person));
        Assert.Equal($"{primary} {Zero}; {acting} {Zero}", await _f.ClosedEventsAsync(person));
    }

    /// <summary><b>RED.</b> The person is deactivated through the removal route, which closes their own lines.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task DeactivatingAPersonWithFutureLines_Succeeds_AndTheLinesCoverNoDays()
    {
        const string person = "s157ac_p3", primary = "s157ac_a3", acting = "s157ac_v3";
        await _f.SeedPeopleAsync(person, primary, acting);
        var admin = _f.Admin("s157ac_admin3");
        await FutureLinesAsync(admin, person, primary, acting);

        await ExpectAsync(HttpStatusCode.OK, await ReportingLineAuditFixture.SendAsync(
            admin, HttpMethod.Post, $"/api/admin/reporting-lines/{person}/remove", new { }));

        Assert.Equal("false", await _f.ScalarAsync(
            "SELECT CASE WHEN is_active THEN 'true' ELSE 'false' END FROM users WHERE user_id = @id", person));
        Assert.Equal($"ACTING {acting} {Zero}; PRIMARY {primary} {Zero}", await _f.LinesAsync(person));
        Assert.Equal($"{primary} {Zero}; {acting} {Zero}", await _f.ClosedEventsAsync(person));
    }

    /// <summary>
    /// <b>RED.</b> A manager is removed who has a future approver of their own and is somebody's future acting
    /// approver. A report whose ordinary line already runs is moved to the replacement on 20 March.
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task RemovingAManagerWithFutureLines_Succeeds_AndTheFutureLinesCoverNoDays()
    {
        const string manager = "s157ac_m4", above = "s157ac_a4", report = "s157ac_r4",
            covered = "s157ac_s4", replacement = "s157ac_x4";
        await _f.SeedPeopleAsync(manager, above, report, covered, replacement);
        await _f.Base.SeedLineAsync(report, manager);
        var admin = _f.Admin("s157ac_admin4");
        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignAsync(admin, manager, above, "2026-04-01", First));
        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignActingAsync(admin, covered, manager, "2026-04-01", First));

        await ExpectAsync(HttpStatusCode.OK, await ReportingLineAuditFixture.SendAsync(
            admin, HttpMethod.Post, $"/api/admin/reporting-lines/{manager}/remove",
            new { replacements = new Dictionary<string, string> { [report] = replacement } }));

        Assert.Equal($"PRIMARY {above} {Zero}", await _f.LinesAsync(manager));
        Assert.Equal($"ACTING {manager} {Zero}", await _f.LinesAsync(covered));
        Assert.Equal($"{manager} {Zero}", await _f.ClosedEventsAsync(covered));
        Assert.Equal(
            $"PRIMARY {manager} 2026-01-01..2026-03-20; PRIMARY {replacement} 2026-03-20..open",
            await _f.LinesAsync(report));
    }
}
