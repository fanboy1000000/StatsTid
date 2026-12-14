using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Concurrency;
using StatsTid.Tests.Regression.Security;
using static StatsTid.Tests.Regression.FlexCap.FlexCapExceptionWorld;
using static StatsTid.Tests.Regression.Organisation.TransferWriteTests;

namespace StatsTid.Tests.Regression.FlexCap;

/// <summary>
/// S150 TASK-15060-T (AC-2.20; ADR-043 D3 (b) and (d), D6; HRP-029; RES-003; SEC-056; R-D72 W2e-6, W2e-11, W2e-12; R-D73; R-D75) -
/// the manager's flex-cap exception, pinned from the writer's side.
///
/// <para><b>In plain language.</b> A manager can decide that, for one person and one calendar month, the flex cap removes nothing at
/// the month's end. That is a decision about someone's pay, so these facts prove who may take it and what it leaves behind:
/// <list type="bullet">
/// <item>nobody decides on their own balance, whatever their role (403, one fixed date-free reason, nothing written, no lock taken);</item>
/// <item>only someone with authority to approve that person's month decides: the designated approver, a stand-in, or HR in scope; a
/// leader who merely sits in the same organisation, an HR user of another organisation and an employee are refused;</item>
/// <item>the appointing leader's own stand-in may decide for the leader's people but not on the leader's own balance (RES-003);</item>
/// <item>the record keeps which authority admitted the decider (HR's scope or the manager's own line), on the row, the event and the audit row;</item>
/// <item>a grant or a revoke for a month already sent to payroll, and for the later months it affects, reaches HR's worklist, and nothing else does;</item>
/// <item>every grant and revoke leaves exactly one event and one audit row.</item>
/// </list></para>
///
/// <para><b>Fixture.</b> One container and one booted Backend host for the class (<see cref="DepartedSelfHostFixture"/>), the clock fixed at
/// Tuesday 30 June 2026 (<see cref="FlexCapExceptionWorld.FixedClock"/>; PAT-008: the host boots first, then anyone is seeded). Each fact seeds
/// its own people in STY01 (HK) by <see cref="FlexCapExceptionWorld"/>. Actors: a LocalHR of STY01 who is not the subject (<see cref="HrActor"/>,
/// token only), a designated approver or a stand-in (a LOCAL_LEADER with the edge, unit or vikar row the authority predicate reads), a
/// LocalLeader of the organisation without an edge, an Employee, a LocalHR of STY02, a GlobalAdmin. Months are calendar months of 2026
/// (no weekday matters); the departed-person fact states its own dates, each weekday checked. Exports are ledger records by
/// <see cref="StatsTid.Tests.Regression.TestSupport.FlexLedgerSeed"/>, seeded after the set-up writes so a set-up write lands no worklist row.
/// Docker-gated: every fact is <b>CI-pending</b>, never locally green.</para>
///
/// <para><b>Kind.</b> Every fact fails at <c>bac5e7bb</c>, where no exception route or table exists (the requests answer 404 and the
/// reads of the table throw), so each is <b>F</b>. Their reds are named per fact; the task-local mutations are <c>15060-T/L-3</c> to
/// <c>15060-T/L-5</c> and <c>L-7</c> to <c>L-24</c> in the reports (there is no <c>L-6</c>: it was a second label of L-5).</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class FlexCapExceptionTests : IClassFixture<DepartedSelfHostFixture>, IAsyncLifetime
{
    private const string HrActor = "hr_s150_flexcap";

    private readonly DepartedSelfHostFixture _fx;
    private WebApplicationFactory<Program> _host = null!;

    public FlexCapExceptionTests(DepartedSelfHostFixture fx) => _fx = fx;

    private string Cs => _fx.ConnectionString;

    public Task InitializeAsync()
    {
        _host = _fx.Factory.WithFixedToday(FixedClock);
        _ = _host.CreateClient(); // boot before any fact seeds (PAT-008)
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        _host?.Dispose();
        return Task.CompletedTask;
    }

    private HttpClient Hr(string actor = HrActor) => LocalHrClient(_host, actor, HomeOrg);

    // ═════════════════════════════════════════════════════════════════════════════════════
    //  Fact 1 - one's own balance is 403, for every role, on the grant and on the revoke
    // ═════════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI)</b> (AC-2.20; ADR-043 D3 (b); RES-003; W2e-11). An actor acting on their OWN id, on the read, the grant and the revoke, is
    /// refused 403 with the one date-free reason <c>A flex cap exception cannot be decided on one's own balance; another approver must
    /// decide it</c> (the body is exactly <c>error</c> and <c>reason</c>), and nothing is written: the exception rows, the events, the
    /// audit rows, the worklist rows and the users row's version are as before, and no row lock or advisory lock is left behind. Three
    /// actors, each acting on their own id: a leader who holds the edge over another person; a LocalHR of the person's own organisation
    /// (without the self guard the org-scope arm would admit them); a GlobalAdmin. For the revoke, the exception is one that HR (another
    /// person) granted.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c> no route exists: the request answers 404, so the 403 assertion fails. With the
    /// self guard dropped from the revoke (<c>15060-T/L-3</c>) the three revoke rows answer 200 (the exception is revoked) or a scope
    /// refusal with another reason; with the guard dropped from the grant (<c>15060-T/L-4</c>) the LocalHR and GlobalAdmin grant rows
    /// answer 201 through the org-scope arm; with the guard moved to after the pay-inputs lock (<c>15060-T/L-5</c>, the guard dropped from both routes and taken inside the transaction) the
    /// leader's rows answer 403 with the scope's reason, not the self reason; with the self guard dropped from the read (<c>15060-T/L-21</c>) the LocalHR and GlobalAdmin read rows answer 200 through the
    /// org-scope arm and the leader's read row answers 403 with the scope's reason, not the self reason.</para>
    /// </summary>
    [Theory]
    [InlineData("Leader", "read")]
    [InlineData("LocalHR", "read")]
    [InlineData("GlobalAdmin", "read")]
    [InlineData("Leader", "grant")]
    [InlineData("Leader", "revoke")]
    [InlineData("LocalHR", "grant")]
    [InlineData("LocalHR", "revoke")]
    [InlineData("GlobalAdmin", "grant")]
    [InlineData("GlobalAdmin", "revoke")]
    public async Task OwnBalance_IsRefused403_ForEveryRole_NothingWritten(string role, string route)
    {
        var (person, actor) = await SeedSelfActorAsync(role);
        using var _ = actor;
        var existing = route == "revoke" ? await GrantOkAsync(Hr(), person, 2026, 3, "set-up: another person's grant") : null;
        var before = await TrailAsync(Cs, person);

        var request = route switch
        {
            "read" => ReadReq(person),
            "grant" => GrantReq(person, 2026, 3),
            _ => RevokeReq(person, existing!.ExceptionId, existing.Version.ToString()),
        };
        var (status, body) = await SendAsync(actor, request);

        AssertForbiddenDateFree(status, body, $"{role} on their own balance ({route})", SelfReason);
        Assert.Equal(before, await TrailAsync(Cs, person));
        await AssertNoLocksLeftAsync(Cs, person);
        if (existing is not null)
            Assert.Equal("ACTIVE", Assert.Single(await ReadRowsAsync(Cs, person)).Status);
    }

    /// <summary>
    /// <b>F (CI)</b> (W2e-11: the self check runs first, before the scope check and before anything is read or locked). A GlobalAdmin
    /// acting on their own id answers 403 although the pay-inputs lock (148, 1) is held by the test the whole time: the refusal never
    /// waits for a lock, so it holds none. The request is awaited for at most 30 seconds.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c> the request answers 404. With the self guard moved after the pay-inputs lock
    /// (<c>15060-T/L-5</c>) the request waits for the held lock and the bounded wait ends with "waited for the lock".</para>
    /// </summary>
    [Theory]
    [InlineData("grant")]
    [InlineData("revoke")]
    public async Task OwnBalance_IsRefusedWithoutWaitingForTheLock(string route)
    {
        var (person, actor) = await SeedSelfActorAsync("GlobalAdmin");
        using var _ = actor;
        var existing = route == "revoke" ? await GrantOkAsync(Hr(), person, 2026, 3, "set-up: another person's grant") : null;

        await using var held = await PayInputsLockTestKit.HeldLock.AcquirePayInputsAsync(Cs);
        var request = actor.SendAsync(route == "grant"
            ? GrantReq(person, 2026, 3)
            : RevokeReq(person, existing!.ExceptionId, existing.Version.ToString()));
        var finished = await Task.WhenAny(request, Task.Delay(TimeSpan.FromSeconds(30)));

        Assert.True(finished == request, "the self refusal waited for the pay-inputs lock: it must be answered before any lock is taken");
        using var rsp = await request;
        AssertForbiddenDateFree(rsp.StatusCode, await rsp.Content.ReadAsStringAsync(), $"{route} on one's own balance with the lock held", SelfReason);
    }

    private async Task<(string Person, HttpClient Actor)> SeedSelfActorAsync(string role)
    {
        switch (role)
        {
            case "Leader":
                var leader = await SeedLeaderAsync(Cs, "fx_self_l");
                await SeedEdgeAsync(Cs, await SeedHkPersonAsync(Cs), leader); // the leader has the edge over another person
                return (leader, LeaderClient(_host, leader));
            case "LocalHR":
                var hr = await SeedHkPersonAsync(Cs);
                return (hr, LocalHrClient(_host, hr, HomeOrg));
            case "GlobalAdmin":
                var admin = await SeedHkPersonAsync(Cs);
                return (admin, GlobalAdminClient(_host, admin));
            default:
                throw new ArgumentOutOfRangeException(nameof(role));
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════
    //  Fact 2 - the appointing leader's own stand-in (RES-003 instance 3)
    // ═════════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI)</b> (RES-003 instance 3: "Anna is on vacation, not her approver"; the security consult's four-eyes item). A leader leads
    /// a unit of which a person is a member and appoints a stand-in (a <c>manager_vikar</c> row, a LocalLeader of the organisation). The
    /// stand-in grants an exception for the leader's report: 201, <c>decidedVia</c> <c>MANAGER_PATH</c>. The same stand-in granting on the
    /// LEADER's own balance is refused 403, date-free, and nothing is written: a vikar inherits the approvals the absent leader owes, never
    /// the approval the leader receives.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c> both requests answer 404. With the authority predicate's vikar guard deleted
    /// (<c>15060-T/L-7</c>: <c>mv.absent_approver_id &lt;&gt; e.user_id</c> in <c>DesignatedApproverAuthorizer</c> replaced by <c>TRUE</c>) the second
    /// request answers 201.</para>
    /// </summary>
    [Fact]
    public async Task StandIn_MayDecideForTheLeadersReports_ButNotOnTheLeadersOwnBalance()
    {
        var leader = await SeedLeaderAsync(Cs, "fx_vk_lead");
        var standIn = await SeedLeaderAsync(Cs, "fx_vk_vik");
        var report = await SeedHkPersonAsync(Cs);
        await SeedUnitAsync(Cs, HomeOrg, leader, report);
        await SeedVikarAsync(Cs, leader, standIn);

        using var client = LeaderClient(_host, standIn);
        var granted = await GrantOkAsync(client, report, 2026, 3, "the stand-in's grant for the leader's report");
        var row = Assert.Single(await ReadRowsAsync(Cs, report));
        Assert.Equal((granted.ExceptionId, standIn, "MANAGER_PATH"), (row.ExceptionId, row.DecidedBy, row.DecidedVia));

        var before = await TrailAsync(Cs, leader);
        var (status, body) = await SendAsync(client, GrantReq(leader, 2026, 3));
        AssertForbiddenDateFree(status, body, "the stand-in on the leader's own balance");
        Assert.Equal(before, await TrailAsync(Cs, leader));
        Assert.Empty(await ReadRowsAsync(Cs, leader));
    }

    // ═════════════════════════════════════════════════════════════════════════════════════
    //  Fact 3 - the role floor and the authority floor
    // ═════════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI)</b> (the security consult's role floor; <c>LeaderOrAbove</c>; R-5a-158 item 4). The caller's TOKEN says Employee, but in the
    /// database they are a LocalLeader of the person's organisation and the person's designated approver (a <c>role_assignments</c> row and
    /// the primary edge), so the handler's own authority check would admit them. They are refused 403 on all three routes (read, grant,
    /// revoke) with the role policy's own answer, an EMPTY body (no handler code ran), and the person's exception rows, events, audit rows,
    /// worklist rows and users version are unchanged. The policy is the only thing that can refuse them.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c> the routes do not exist: 404. With <c>.RequireAuthorization("LeaderOrAbove")</c> removed
    /// from the routes (<c>15060-T/L-20</c>) the handler admits the caller: the read answers 200 and the grant 201.</para>
    /// </summary>
    [Fact]
    public async Task Employee_IsRefused403_OnAllThreeRoutes()
    {
        var person = await SeedHkPersonAsync(Cs);
        var granted = await GrantOkAsync(Hr(), person, 2026, 3, "set-up grant");
        var caller = await SeedLeaderAsync(Cs, "fx_emp_tok"); // LOCAL_LEADER in the database ...
        await SeedEdgeAsync(Cs, person, caller);              // ... with the primary edge over the person
        using var employee = EmployeeClient(_host, caller);   // ... but an Employee-role token

        await AssertRefusedOnAllThreeRoutesAsync(employee, person, granted, "an Employee-token caller who is the person's approver", policyRefusal: true);
    }

    /// <summary>
    /// <b>F (CI)</b> (FAIL-001's rule; <c>ApprovalEndpoints.cs:457-468</c>: the org-scope arm admits only at the LocalHR floor). A
    /// LocalLeader whose organisation scope covers the person (STY01) but who holds no approval edge, no unit and no stand-in role over
    /// them is refused 403 on all three routes, date-free, nothing written.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404. A writer that admitted bare organisation scope at the leader floor
    /// (<c>15060-T/L-8</c>: the org-scope arm's floor lowered to LocalLeader) answers the read 200 and the grant 201.</para>
    /// </summary>
    [Fact]
    public async Task LocalLeaderInScopeWithoutAnEdge_IsRefused403_OnAllThreeRoutes()
    {
        var person = await SeedHkPersonAsync(Cs);
        var granted = await GrantOkAsync(Hr(), person, 2026, 3, "set-up grant");
        var leader = await SeedLeaderAsync(Cs, "fx_noedge"); // a LocalLeader of STY01, no line over the person
        using var client = LeaderClient(_host, leader);

        await AssertRefusedOnAllThreeRoutesAsync(client, person, granted, "a LocalLeader in scope without an edge");
    }

    /// <summary>
    /// <b>F (CI)</b> (the organisation-scope arm). A LocalHR whose scope (STY02) does not cover the person (STY01) is refused 403 on all
    /// three routes, date-free, nothing written.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404. A writer that skipped the scope check would admit them (200/201).</para>
    /// </summary>
    [Fact]
    public async Task LocalHrWhoseScopeDoesNotCoverThePerson_IsRefused403_OnAllThreeRoutes()
    {
        var person = await SeedHkPersonAsync(Cs);
        var granted = await GrantOkAsync(Hr(), person, 2026, 3, "set-up grant");
        using var client = LocalHrClient(_host, "hr_s150_flexcap_other", OtherOrg);

        await AssertRefusedOnAllThreeRoutesAsync(client, person, granted, "a LocalHR of another organisation");
    }

    private async Task AssertRefusedOnAllThreeRoutesAsync(
        HttpClient client, string person, Granted granted, string who, bool policyRefusal = false)
    {
        var before = await TrailAsync(Cs, person);

        var (readStatus, readBody) = await SendAsync(client, ReadReq(person));
        AssertForbiddenDateFree(readStatus, readBody, $"{who}: the read", policyRefusal: policyRefusal);

        var (grantStatus, grantBody) = await SendAsync(client, GrantReq(person, 2026, 4));
        AssertForbiddenDateFree(grantStatus, grantBody, $"{who}: the grant", policyRefusal: policyRefusal);

        var (revokeStatus, revokeBody) = await SendAsync(client, RevokeReq(person, granted.ExceptionId, granted.Version.ToString()));
        AssertForbiddenDateFree(revokeStatus, revokeBody, $"{who}: the revoke", policyRefusal: policyRefusal);

        Assert.Equal(before, await TrailAsync(Cs, person));
        Assert.Equal("ACTIVE", Assert.Single(await ReadRowsAsync(Cs, person)).Status);
    }

    // ═════════════════════════════════════════════════════════════════════════════════════
    //  Fact 4 - who may decide, and see == act
    // ═════════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI)</b> (ADR-043 D3 (d): the authority to approve that person's month; W2e-12). The person's designated approver (a LocalLeader
    /// holding the primary edge) grants March 2026: 201, <c>ETag</c> "1", the body is the exception (status ACTIVE, <c>decidedBy</c> the
    /// leader, <c>decidedVia</c> <c>MANAGER_PATH</c>, the three revoke members null, version 1). The same leader then revokes it with
    /// <c>If-Match</c> "1": 200, <c>ETag</c> "2", status REVOKED, <c>revokedBy</c> the leader, <c>revokedVia</c> <c>MANAGER_PATH</c>, version 2.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404 on the grant. A writer that required the org-scope arm only (HR floor) would
    /// answer the approver 403.</para>
    /// </summary>
    [Fact]
    public async Task DesignatedApprover_Grants201_ThenRevokes200_ViaTheManagerPath()
    {
        var person = await SeedHkPersonAsync(Cs);
        var approver = await SeedLeaderAsync(Cs, "fx_appr");
        await SeedEdgeAsync(Cs, person, approver);
        using var client = LeaderClient(_host, approver);

        using var grant = await client.SendAsync(GrantReq(person, 2026, 3));
        var grantRaw = await grant.Content.ReadAsStringAsync();
        Assert.True(grant.StatusCode == HttpStatusCode.Created, $"the approver's grant: expected 201, got {(int)grant.StatusCode}: {grantRaw}");
        Assert.Equal("\"1\"", grant.Headers.ETag?.Tag);
        using var grantJson = JsonDocument.Parse(grantRaw);
        AssertBody(grantJson.RootElement, person, 2026, 3, "ACTIVE", approver, "MANAGER_PATH", null, null, 1);
        var id = grantJson.RootElement.GetProperty("exceptionId").GetGuid();

        using var revoke = await client.SendAsync(RevokeReq(person, id, "1"));
        var revokeRaw = await revoke.Content.ReadAsStringAsync();
        Assert.True(revoke.StatusCode == HttpStatusCode.OK, $"the approver's revoke: expected 200, got {(int)revoke.StatusCode}: {revokeRaw}");
        Assert.Equal("\"2\"", revoke.Headers.ETag?.Tag);
        using var revokeJson = JsonDocument.Parse(revokeRaw);
        AssertBody(revokeJson.RootElement, person, 2026, 3, "REVOKED", approver, "MANAGER_PATH", approver, "MANAGER_PATH", 2);
        Assert.Equal(id, revokeJson.RootElement.GetProperty("exceptionId").GetGuid());
    }

    /// <summary>
    /// <b>F (CI)</b> (HRP-029: "or HR"; W2e-12). A LocalHR of the person's organisation, who holds no line over the person, grants March
    /// 2026: 201, <c>decidedVia</c> <c>HR_SCOPE</c>. HR then revokes it: 200, <c>revokedVia</c> <c>HR_SCOPE</c>.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404. A writer that recorded the manager arm for an HR actor (the arms swapped,
    /// <c>15060-T/L-9</c>) fails the <c>decidedVia</c> assertion.</para>
    /// </summary>
    [Fact]
    public async Task LocalHrInScope_Grants201_ThenRevokes200_ViaHrScope()
    {
        var person = await SeedHkPersonAsync(Cs);
        using var hr = Hr();

        var granted = await GrantOkAsync(hr, person, 2026, 3, "HR's grant");
        var row = Assert.Single(await ReadRowsAsync(Cs, person));
        Assert.Equal((HrActor, "HR_SCOPE", "ACTIVE", 1L), (row.DecidedBy, row.DecidedVia, row.Status, row.Version));

        await RevokeOkAsync(hr, person, granted, "HR's revoke");
        row = Assert.Single(await ReadRowsAsync(Cs, person));
        Assert.Equal((HrActor, "HR_SCOPE", "REVOKED", HrActor, "HR_SCOPE", true, 2L),
            (row.DecidedBy, row.DecidedVia, row.Status, row.RevokedBy, row.RevokedVia, row.HasRevokedAt, row.Version));
    }

    /// <summary>
    /// <b>F (CI)</b> (R-D75 departure 4, the approve route's labelling). An HR user (LocalHR of STY01) who is ALSO the person's designated
    /// approver, so both arms admit, grants and revokes: the arm recorded on the row, in the event and in the audit details is
    /// <c>MANAGER_PATH</c> for the grant and for the revoke.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404. A writer that recorded <c>HR_SCOPE</c> whenever the org-scope arm admits
    /// (<c>15060-T/L-10</c>) fails the first assertion.</para>
    /// </summary>
    [Fact]
    public async Task BothArmsAdmit_TheRecordedAuthorityIsTheManagerPath()
    {
        var person = await SeedHkPersonAsync(Cs);
        var both = await SeedUserWithRoleAsync(Cs, "fx_both", "LOCAL_HR");
        await SeedEdgeAsync(Cs, person, both);
        using var client = LocalHrClient(_host, both, HomeOrg);

        var granted = await GrantOkAsync(client, person, 2026, 3, "the HR approver's grant");
        await RevokeOkAsync(client, person, granted, "the HR approver's revoke");

        var row = Assert.Single(await ReadRowsAsync(Cs, person));
        Assert.Equal(("MANAGER_PATH", "MANAGER_PATH"), (row.DecidedVia, row.RevokedVia));
        var events = await ReadEventsAsync(Cs, person);
        Assert.Equal(2, events.Count);
        Assert.Equal("MANAGER_PATH", events[0].Payload.GetProperty("decidedVia").GetString());
        Assert.Equal("MANAGER_PATH", events[1].Payload.GetProperty("revokedVia").GetString());
        foreach (var e in events)
            Assert.Equal("MANAGER_PATH", Assert.Single(await ReadAuditAsync(Cs, e.EventId)).Details.GetProperty("decidedVia").GetString());
        Assert.Equal("MANAGER_PATH",
            Assert.Single(await ReadAuditAsync(Cs, events[1].EventId)).Details.GetProperty("revokedVia").GetString());
    }

    /// <summary>
    /// <b>F (CI)</b> (ADR-027 D13: see == act; ADR-043 D3 (d)). The read admits exactly the callers the writes admit: the designated approver
    /// and an HR user in scope answer 200 with the person's exceptions, ordered by month (February then March), and only one month's when
    /// <c>year</c> and <c>month</c> are both given; an Employee, a LocalLeader in scope without an edge and a LocalHR of another
    /// organisation answer 403. Half a month (<c>year</c> alone, <c>month</c> alone) is 400 with the field named and code <c>REQUIRED</c>;
    /// month 13 is 400 <c>OUT_OF_RANGE</c>.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404. A read that skipped the authority check (<c>15060-T/L-11</c>) answers the
    /// leader without an edge 200.</para>
    /// </summary>
    [Fact]
    public async Task Read_AdmitsExactlyWhomTheWritesAdmit_AndAnswersTheRows()
    {
        var person = await SeedHkPersonAsync(Cs);
        var approver = await SeedLeaderAsync(Cs, "fx_read_appr");
        await SeedEdgeAsync(Cs, person, approver);
        var noEdge = await SeedLeaderAsync(Cs, "fx_read_noedge");
        using var hr = Hr();
        await GrantOkAsync(hr, person, 2026, 3, "set-up: March");
        await GrantOkAsync(hr, person, 2026, 2, "set-up: February");

        using var approverClient = LeaderClient(_host, approver);
        foreach (var admitted in new[] { approverClient, hr })
        {
            var (status, body) = await SendAsync(admitted, ReadReq(person));
            Assert.True(status == HttpStatusCode.OK, $"an admitted reader: expected 200, got {(int)status}: {body}");
            using var all = JsonDocument.Parse(body);
            Assert.Equal(new[] { (2026, 2), (2026, 3) },
                all.RootElement.EnumerateArray().Select(r => (r.GetProperty("year").GetInt32(), r.GetProperty("month").GetInt32())).ToArray());

            var (oneStatus, oneBody) = await SendAsync(admitted, ReadReq(person, 2026, 3));
            Assert.True(oneStatus == HttpStatusCode.OK, $"one month: expected 200, got {(int)oneStatus}: {oneBody}");
            using var one = JsonDocument.Parse(oneBody);
            var only = Assert.Single(one.RootElement.EnumerateArray().ToList());
            Assert.Equal((2026, 3, "ACTIVE"), (only.GetProperty("year").GetInt32(), only.GetProperty("month").GetInt32(), only.GetProperty("status").GetString()));
        }

        using var employee = EmployeeClient(_host, await SeedHkPersonAsync(Cs));
        using var leaderNoEdge = LeaderClient(_host, noEdge);
        using var hrOther = LocalHrClient(_host, "hr_s150_flexcap_other", OtherOrg);
        foreach (var (refused, who, byPolicy) in new[] { (employee, "an Employee", true), (leaderNoEdge, "a LocalLeader without an edge", false), (hrOther, "a LocalHR of another organisation", false) })
        {
            var (status, body) = await SendAsync(refused, ReadReq(person));
            AssertForbiddenDateFree(status, body, $"the read by {who}", policyRefusal: byPolicy);
        }

        await AssertValidationAsync(hr, ReadReq(person, 2026, null), "Month", "REQUIRED");
        await AssertValidationAsync(hr, ReadReq(person, null, 3), "Year", "REQUIRED");
        await AssertValidationAsync(hr, ReadReq(person, 2026, 13), "Month", "OUT_OF_RANGE");
    }

    // ═════════════════════════════════════════════════════════════════════════════════════
    //  Fact 5 - the record
    // ═════════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI)</b> (one ACTIVE exception per person and month). A second grant for the same person and month while one is ACTIVE answers
    /// 409 whose body names the existing exception (<c>exceptionId</c>); nothing is written; a grant for another month still answers 201.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404. Without the check the unique index throws and the request answers 500.</para>
    /// </summary>
    [Fact]
    public async Task SecondGrantWhileActive_Is409_NamingTheExisting()
    {
        var person = await SeedHkPersonAsync(Cs);
        using var hr = Hr();
        var first = await GrantOkAsync(hr, person, 2026, 3, "first grant");
        var before = await TrailAsync(Cs, person);

        var (status, body) = await SendAsync(hr, GrantReq(person, 2026, 3));

        Assert.True(status == HttpStatusCode.Conflict, $"the second grant: expected 409, got {(int)status}: {body}");
        using var json = JsonDocument.Parse(body);
        Assert.Equal(first.ExceptionId, json.RootElement.GetProperty("exceptionId").GetGuid());
        Assert.Equal(before, await TrailAsync(Cs, person));
        await GrantOkAsync(hr, person, 2026, 4, "another month is free");
    }

    /// <summary>
    /// <b>F (CI)</b> (the concurrency token). A revoke with a stale <c>If-Match</c> ("5" against version 1) answers 412 with the expected
    /// and the actual version; the exception stays ACTIVE at version 1 and nothing is written.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404. Without the version compare the revoke answers 200.</para>
    /// </summary>
    [Fact]
    public async Task Revoke_WithAStaleIfMatch_Is412_NothingChanges()
    {
        var person = await SeedHkPersonAsync(Cs);
        using var hr = Hr();
        var granted = await GrantOkAsync(hr, person, 2026, 3);
        var before = await TrailAsync(Cs, person);

        var (status, body) = await SendAsync(hr, RevokeReq(person, granted.ExceptionId, "5"));

        Assert.True(status == HttpStatusCode.PreconditionFailed, $"the stale revoke: expected 412, got {(int)status}: {body}");
        using var json = JsonDocument.Parse(body);
        Assert.Equal((5L, 1L), (json.RootElement.GetProperty("expectedVersion").GetInt64(), json.RootElement.GetProperty("actualVersion").GetInt64()));
        Assert.Equal(before, await TrailAsync(Cs, person));
    }

    /// <summary>
    /// <b>F (CI)</b> (R-D75 departure 5: the refusal order is 404, then 409, then 412; a missing <c>If-Match</c> is 428 before anything is
    /// looked up). On an exception HR granted and then revoked: a second revoke with the right token ("2") is 409; a second revoke with a
    /// STALE token ("1") is also 409, not 412 (the status is judged before the token); a revoke naming another person's exception, with a
    /// stale token, is 404 (the person's own exceptions only, judged before status and token); a revoke naming a random id is 404; a revoke
    /// without <c>If-Match</c> is 428 and leaves the ACTIVE exception ACTIVE. Nothing is written by any refusal.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404 on the second revoke where 409 is expected. A writer that compared the token
    /// before the status (<c>15060-T/L-12</c>) answers the stale second revoke 412; one that dropped the status check (<c>15060-T/L-18</c>) answers the
    /// second revoke 500.</para>
    /// </summary>
    [Fact]
    public async Task Revoke_RefusalOrder_404Then409Then412_AndMissingIfMatchIs428()
    {
        var person = await SeedHkPersonAsync(Cs);
        var other = await SeedHkPersonAsync(Cs);
        using var hr = Hr();
        var revoked = await GrantOkAsync(hr, person, 2026, 3);
        await RevokeOkAsync(hr, person, revoked);
        var active = await GrantOkAsync(hr, person, 2026, 4);
        var othersException = await GrantOkAsync(hr, other, 2026, 3);
        var before = await TrailAsync(Cs, person);
        var othersBefore = await TrailAsync(Cs, other);

        await AssertStatusAsync(hr, RevokeReq(person, revoked.ExceptionId, "2"), HttpStatusCode.Conflict, "a second revoke with the right token");
        await AssertStatusAsync(hr, RevokeReq(person, revoked.ExceptionId, "1"), HttpStatusCode.Conflict, "a second revoke with a stale token (409 before 412)");
        await AssertStatusAsync(hr, RevokeReq(person, othersException.ExceptionId, "9"), HttpStatusCode.NotFound, "another person's exception, stale token (404 before 412)");
        await AssertStatusAsync(hr, RevokeReq(person, Guid.NewGuid(), "1"), HttpStatusCode.NotFound, "a random id");
        await AssertStatusAsync(hr, RevokeReq(person, active.ExceptionId, null), (HttpStatusCode)428, "no If-Match");

        Assert.Equal(before, await TrailAsync(Cs, person));
        Assert.Equal(othersBefore, await TrailAsync(Cs, other));
        Assert.Equal(new[] { "REVOKED", "ACTIVE" }, (await ReadRowsAsync(Cs, person)).Select(r => r.Status).ToArray());
    }

    /// <summary>
    /// <b>F (CI)</b> (a revoke never deletes; the table is its own history). After a revoke the row stays, <c>REVOKED</c>, with who revoked
    /// it, by which authority and when (the three revoke columns all set), at version 2; a new grant for the same month afterwards answers
    /// 201 with a NEW exception id and a new row, so the person has two rows for the month, the first REVOKED and the second ACTIVE.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404. A revoke that deleted the row leaves one row after the new grant; a
    /// unique index that did not exclude revoked rows refuses the new grant.</para>
    /// </summary>
    [Fact]
    public async Task ARevokedException_Stays_AndANewGrantMakesANewRow()
    {
        var person = await SeedHkPersonAsync(Cs);
        using var hr = Hr();
        var first = await GrantOkAsync(hr, person, 2026, 3);
        await RevokeOkAsync(hr, person, first);

        var second = await GrantOkAsync(hr, person, 2026, 3, "a new grant after the revoke");

        Assert.NotEqual(first.ExceptionId, second.ExceptionId);
        var rows = await ReadRowsAsync(Cs, person);
        Assert.Equal(2, rows.Count);
        var kept = rows.Single(r => r.ExceptionId == first.ExceptionId);
        Assert.Equal(("REVOKED", HrActor, HrActor, "HR_SCOPE", true, 2L), (kept.Status, kept.DecidedBy, kept.RevokedBy, kept.RevokedVia, kept.HasRevokedAt, kept.Version));
        var fresh = rows.Single(r => r.ExceptionId == second.ExceptionId);
        Assert.Equal(("ACTIVE", null, false, 1L), (fresh.Status, fresh.RevokedBy, fresh.HasRevokedAt, fresh.Version));
    }

    /// <summary>
    /// <b>F (CI)</b> (R-D75 departure 6: the year is 1 to 9999 and the month 1 to 12, nothing narrower). A grant without a year or without
    /// a month is 400 <c>REQUIRED</c> naming the field; year 0, year 10000, month 0 and month 13 are 400 <c>OUT_OF_RANGE</c>; and the
    /// borders are accepted: January of year 1 and December of year 9999 each answer 201. A past, a current and a future month are all
    /// grantable (2026-06 is the clock's month; 2027-01 lies ahead). No refusal writes anything.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404 on every request. A route that refused years before 2000, or after 2100,
    /// fails the border rows.</para>
    /// </summary>
    [Fact]
    public async Task Grant_ValidatesTheMonth_AndAcceptsTheBorders()
    {
        var person = await SeedHkPersonAsync(Cs);
        using var hr = Hr();
        var before = await TrailAsync(Cs, person);

        await AssertValidationAsync(hr, GrantReq(person, new { month = 3 }), "Year", "REQUIRED");
        await AssertValidationAsync(hr, GrantReq(person, new { year = 2026 }), "Month", "REQUIRED");
        await AssertValidationAsync(hr, GrantReq(person, 0, 3), "Year", "OUT_OF_RANGE");
        await AssertValidationAsync(hr, GrantReq(person, 10000, 3), "Year", "OUT_OF_RANGE");
        await AssertValidationAsync(hr, GrantReq(person, 2026, 0), "Month", "OUT_OF_RANGE");
        await AssertValidationAsync(hr, GrantReq(person, 2026, 13), "Month", "OUT_OF_RANGE");
        Assert.Equal(before, await TrailAsync(Cs, person));

        foreach (var (year, month) in new[] { (1, 1), (9999, 12), (2026, 6), (2027, 1) })
            await GrantOkAsync(hr, person, year, month, $"the month {year}-{month:00}");
        Assert.Equal(4, (await ReadRowsAsync(Cs, person)).Count);
    }

    /// <summary>
    /// <b>F (CI)</b> (R-D75 departure 1 and 2: the authority date is today's Copenhagen day, read once, and a departed person inherits the
    /// approve route's rule: their manager acts until five days after the last day, HR from the sixth). The person's last day is
    /// Wednesday 4 March 2026. On a host pinned to Monday 9 March 2026 (day 5) the person's designated approver grants (201). On a host
    /// pinned to Tuesday 10 March 2026 (day 6) the same approver is refused 403, date-free, and HR in scope is admitted (201,
    /// <c>HR_SCOPE</c>). The person stays active in both (the grace state; no leaver job runs on this host).
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404. A writer that judged the manager without the date (or at the real clock)
    /// answers the day-6 approver 201.</para>
    /// </summary>
    [Fact]
    public async Task DepartedPerson_TheManagerActsUntilDay5_HrFromDay6()
    {
        var day5 = _fx.Factory.WithFixedToday(new DateOnly(2026, 3, 9));   // Monday
        var day6 = _fx.Factory.WithFixedToday(new DateOnly(2026, 3, 10));  // Tuesday
        _ = day5.CreateClient();
        _ = day6.CreateClient(); // both hosts boot before anyone is seeded (PAT-008)
        try
        {
            var person = await SeedHkPersonAsync(Cs);
            var approver = await SeedLeaderAsync(Cs, "fx_dep_appr");
            await SeedEdgeAsync(Cs, person, approver);
            await SeedLastDayAsync(Cs, person, new DateOnly(2026, 3, 4));

            using (var onDay5 = LeaderClient(day5, approver))
                await GrantOkAsync(onDay5, person, 2026, 3, "the manager on day 5");

            using var onDay6 = LeaderClient(day6, approver);
            var before = await TrailAsync(Cs, person);
            var (status, body) = await SendAsync(onDay6, GrantReq(person, 2026, 4));
            AssertForbiddenDateFree(status, body, "the manager on day 6");
            Assert.Equal(before, await TrailAsync(Cs, person));

            using var hr = LocalHrClient(day6, HrActor, HomeOrg);
            await GrantOkAsync(hr, person, 2026, 4, "HR on day 6");
            Assert.Equal(new[] { "MANAGER_PATH", "HR_SCOPE" }, (await ReadRowsAsync(Cs, person)).Select(r => r.DecidedVia).ToArray());
        }
        finally
        {
            day5.Dispose();
            day6.Dispose();
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════
    //  Fix c1 (R-5a-158 item 8) - a person who has been switched off
    // ═════════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI)</b> (R-5a-158 item 8; the R9c extension: the writer locks the person's reporting tree TERMINATED-INCLUSIVE; HRP-029: HR may
    /// decide). The person's last day was Wednesday 4 March 2026, far past the five days' grace on the clock (Tuesday 30 June 2026), and the
    /// leaver job has switched them off (<c>is_active = FALSE</c>). A LocalHR of the person's organisation grants March 2026: 201, <c>decidedVia</c>
    /// <c>HR_SCOPE</c>, one exception row, and the audit row is filed under the person's organisation, STY01, which the tree lock found.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404. With the tree lock swapped for the active-only one (<c>15060-T/L-23</c>:
    /// <c>AcquireTreeLockForEmployeeAsync</c> in place of <c>AcquireTreeLockForEmployeeIncludingTerminatedAsync</c>) the lock does not find a switched-off
    /// person and the grant answers 500 ("not found, inactive") instead of 201.</para>
    /// </summary>
    [Fact]
    public async Task SwitchedOffPerson_HrInScopeGrants201_ViaHrScope()
    {
        var person = await SeedHkPersonAsync(Cs);
        await SeedLastDayAsync(Cs, person, new DateOnly(2026, 3, 4));
        await ExecAsync(Cs, "UPDATE users SET is_active = FALSE WHERE user_id = @u", ("u", person));

        await GrantOkAsync(Hr(), person, 2026, 3, "HR's grant for a switched-off person");

        var row = Assert.Single(await ReadRowsAsync(Cs, person));
        Assert.Equal((2026, 3, "ACTIVE", HrActor, "HR_SCOPE", 1L), (row.Year, row.Month, row.Status, row.DecidedBy, row.DecidedVia, row.Version));
        var audit = Assert.Single(await ReadAuditAsync(Cs, Assert.Single(await ReadEventsAsync(Cs, person)).EventId));
        Assert.Equal((HomeOrg, person), (audit.TargetOrgId, audit.TargetResourceId));
    }

    // ═════════════════════════════════════════════════════════════════════════════════════
    //  Fix c1 (R-5a-158 item 9) - an id that differs from the actor's only in case or whitespace is not the actor's
    // ═════════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI)</b> (R-5a-158 item 9; the security consult's negative-test gap; four-eyes, RES-003). A LocalHR of the person's organisation, who
    /// is also a real person with their own exception, names in the route an id that differs from their own only in case (<c>upper</c>) or by
    /// a leading or trailing space (<c>leading</c>, <c>trailing</c>). User ids are exact text, so that id names nobody: every route refuses
    /// 403 (the handler's refusal: <c>error</c> and <c>reason</c> only, date-free) and writes nothing, for the actor's own record or for the
    /// look-alike. As the control, the exact id answers the self refusal, with its fixed reason.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404 on the control. Were the look-alike resolved to the actor's own record (a
    /// case-folding or trimming lookup) while the self check stays exact, the request would be admitted by HR scope and answer 200/201.</para>
    /// </summary>
    [Theory]
    [InlineData("upper", "read")]
    [InlineData("upper", "grant")]
    [InlineData("upper", "revoke")]
    [InlineData("leading", "read")]
    [InlineData("leading", "grant")]
    [InlineData("leading", "revoke")]
    [InlineData("trailing", "read")]
    [InlineData("trailing", "grant")]
    [InlineData("trailing", "revoke")]
    public async Task AnIdDifferingOnlyInCaseOrWhitespace_IsRefused403_NothingWritten(string variant, string route)
    {
        var actorId = await SeedUserWithRoleAsync(Cs, "fx_lookalike", "LOCAL_HR");
        using var actor = LocalHrClient(_host, actorId, HomeOrg);
        var existing = await GrantOkAsync(Hr(), actorId, 2026, 3, "set-up: another person's grant for the actor");
        var lookAlike = variant switch
        {
            "upper" => actorId.ToUpperInvariant(),
            "leading" => "%20" + actorId,
            _ => actorId + "%20",
        };
        Assert.NotEqual(actorId, Uri.UnescapeDataString(lookAlike));
        HttpRequestMessage Request(string id) => route switch
        {
            "read" => ReadReq(id),
            "grant" => GrantReq(id, 2026, 4),
            _ => RevokeReq(id, existing.ExceptionId, existing.Version.ToString()),
        };

        var (controlStatus, controlBody) = await SendAsync(actor, Request(actorId));
        AssertForbiddenDateFree(controlStatus, controlBody, $"the exact id ({route})", SelfReason);
        var before = await TrailAsync(Cs, actorId);

        var (status, body) = await SendAsync(actor, Request(lookAlike));

        AssertForbiddenDateFree(status, body, $"the {variant} look-alike of the actor's own id ({route})");
        Assert.Equal(before, await TrailAsync(Cs, actorId));
        Assert.Empty(await ReadRowsAsync(Cs, Uri.UnescapeDataString(lookAlike)));
        Assert.Equal("ACTIVE", Assert.Single(await ReadRowsAsync(Cs, actorId)).Status);
    }

    // ═════════════════════════════════════════════════════════════════════════════════════
    //  Fix c1 (R-5a-158 items 1, 10) - a token with no actor id
    // ═════════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI)</b> (R-5a-158 items 1 and 10; the approval routes' answer to a missing identity). A caller whose signed token carries an EMPTY
    /// actor id (a LocalHR of the person's organisation, so the role policy and the organisation scope would admit them) is refused on all
    /// three routes with 403 and the body exactly <c>{"error":"Access denied","reason":"No actor identity"}</c>, before the self check, and
    /// nothing is written: no row, event, audit row or worklist row, so no <c>decided_by</c> or <c>revoked_by</c> can name nobody.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404. With the check removed (<c>15060-T/L-24</c>, the three routes' checks removed together, in one compound group) each
    /// route's row stops answering 403: the self check cannot match an empty id, so the org-scope arm admits the caller; the read answers 200
    /// and the grant and the revoke answer 500 (the worklist hand-off refuses an empty actor, after the row was changed in the transaction).</para>
    /// </summary>
    [Theory]
    [InlineData("read")]
    [InlineData("grant")]
    [InlineData("revoke")]
    public async Task AToken_WithNoActorId_IsRefused403_NothingWritten(string route)
    {
        var person = await SeedHkPersonAsync(Cs);
        var existing = await GrantOkAsync(Hr(), person, 2026, 3, "set-up grant");
        using var noId = ClientFor(_host, "", StatsTidRoles.LocalHR, HomeOrg);
        var before = await TrailAsync(Cs, person);

        var (status, body) = await SendAsync(noId, route switch
        {
            "read" => ReadReq(person),
            "grant" => GrantReq(person, 2026, 4),
            _ => RevokeReq(person, existing.ExceptionId, existing.Version.ToString()),
        });

        AssertForbiddenDateFree(status, body, $"a token with no actor id ({route})", NoIdentityReason);
        Assert.Equal(before, await TrailAsync(Cs, person));
        Assert.Equal("ACTIVE", Assert.Single(await ReadRowsAsync(Cs, person)).Status);
    }

    // ═════════════════════════════════════════════════════════════════════════════════════
    //  Fact 7 - HR's worklist
    // ═════════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI)</b> (HRP-029; REF:205; TASK-15060's contract 7: the reach is open-ended from the exception month's first day). March 2026 is
    /// exported. A grant for March lists March on HR's worklist (one row, kind <c>EXPORTED_MONTH</c>) with one trigger of kind
    /// <c>FLEX_CAP_EXCEPTION_CHANGE</c>, effective from <c>2026-03-01</c>, pointing at the grant's own event, with the actor; no
    /// <c>SETTLED_YEAR</c> row.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c> the grant answers 404 (and the kind is not a known kind). A hand-off that listed
    /// nothing leaves the worklist empty.</para>
    /// </summary>
    [Fact]
    public async Task Grant_ForAnExportedMonth_ListsThatMonth()
    {
        var person = await SeedHkPersonAsync(Cs);
        await SeedExportAsync(Cs, person, 2026, 3);

        await GrantOkAsync(Hr(), person, 2026, 3);

        await AssertWorklistAsync(person, "2026-03-01", new[] { (2026, 3) }, (await ReadEventsAsync(Cs, person)).Select(e => e.EventId).ToArray());
    }

    /// <summary>
    /// <b>F (CI)</b> (the reach runs on to later exported months: every later month opens on the changed closing). March and April 2026 are
    /// exported. A grant for March lists both, each with one trigger effective from <c>2026-03-01</c>.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404. A hand-off whose reach is cut at the exception month's start
    /// (<c>15060-T/L-13</c>: <c>toExclusive</c> set to the month's first day) lists nothing: the two-month assertion fails.</para>
    /// </summary>
    [Fact]
    public async Task Grant_ForMarch_ListsMarchAndTheLaterExportedApril()
    {
        var person = await SeedHkPersonAsync(Cs);
        await SeedExportAsync(Cs, person, 2026, 3);
        await SeedExportAsync(Cs, person, 2026, 4);

        await GrantOkAsync(Hr(), person, 2026, 3);

        await AssertWorklistAsync(person, "2026-03-01", new[] { (2026, 3), (2026, 4) }, (await ReadEventsAsync(Cs, person)).Select(e => e.EventId).ToArray());
    }

    /// <summary>
    /// <b>F (CI)</b> (the reach runs on, even from a month that is not exported). Only March 2026 is exported. A grant for FEBRUARY lists
    /// March, effective from <c>2026-02-01</c> (the exception's month, not the listed month).
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404. A hand-off that listed only the exception's own month lists nothing
    /// (<c>15060-T/L-13</c>).</para>
    /// </summary>
    [Fact]
    public async Task Grant_ForFebruary_ListsTheLaterExportedMarch()
    {
        var person = await SeedHkPersonAsync(Cs);
        await SeedExportAsync(Cs, person, 2026, 3);

        await GrantOkAsync(Hr(), person, 2026, 2);

        await AssertWorklistAsync(person, "2026-02-01", new[] { (2026, 3) }, (await ReadEventsAsync(Cs, person)).Select(e => e.EventId).ToArray());
    }

    /// <summary>
    /// <b>F (CI)</b> (no month before the exception's is reached). Only March 2026 is exported. A grant for MAY lists nothing: May's
    /// exception cannot change March's closing.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c> the grant answers 404, so the 201 in the set-up assertion fails (a "nothing
    /// written" assertion alone would hold there, so the positive half is the grant's own 201 and the written exception row). A hand-off
    /// that listed every exported month of the person (<c>15060-T/L-14</c>: the reach's lower bound dropped) lists March.</para>
    /// </summary>
    [Fact]
    public async Task Grant_ForMay_ListsNothing_WhenOnlyMarchIsExported()
    {
        var person = await SeedHkPersonAsync(Cs);
        await SeedExportAsync(Cs, person, 2026, 3);

        await GrantOkAsync(Hr(), person, 2026, 5);

        var written = Assert.Single(await ReadRowsAsync(Cs, person));
        Assert.Equal((2026, 5, "ACTIVE"), (written.Year, written.Month, written.Status));
        Assert.Empty(await WorklistAsync(Cs, person));
    }

    /// <summary>
    /// <b>F (CI)</b> (a revoke is a second trigger on the open rows). March and April 2026 are exported. A grant for March lists both; the
    /// revoke lists the same two months again: still two rows, each now with TWO triggers, the grant's event and then the revoke's event,
    /// both of kind <c>FLEX_CAP_EXCEPTION_CHANGE</c> effective from <c>2026-03-01</c>; no <c>SETTLED_YEAR</c> row.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404 on the grant. A revoke that listed nothing leaves one trigger per row; a
    /// revoke bounded to the month appends to March only.</para>
    /// </summary>
    [Fact]
    public async Task Revoke_ListsTheSameMonthsAgain_AsASecondTrigger()
    {
        var person = await SeedHkPersonAsync(Cs);
        await SeedExportAsync(Cs, person, 2026, 3);
        await SeedExportAsync(Cs, person, 2026, 4);
        using var hr = Hr();
        var granted = await GrantOkAsync(hr, person, 2026, 3);
        await RevokeOkAsync(hr, person, granted);

        var events = (await ReadEventsAsync(Cs, person)).Select(e => e.EventId).ToArray();
        Assert.Equal(2, events.Length);
        await AssertWorklistAsync(person, "2026-03-01", new[] { (2026, 3), (2026, 4) }, events);
    }

    /// <summary>The person's worklist is exactly the given months (kind <c>EXPORTED_MONTH</c>, in order, never <c>SETTLED_YEAR</c>), each
    /// carrying one trigger per given event id, in order: kind <c>FLEX_CAP_EXCEPTION_CHANGE</c> (a literal), the event id, the effective-from
    /// date and the actor.</summary>
    private async Task AssertWorklistAsync(string person, string effectiveFrom, (int Year, int Month)[] months, Guid[] eventIds)
    {
        var rows = await WorklistAsync(Cs, person);
        Assert.Equal(months, rows.Select(r => (r.Year, r.Month)).ToArray());
        Assert.DoesNotContain(rows, r => r.Kind == "SETTLED_YEAR");
        foreach (var row in rows)
        {
            Assert.Equal("EXPORTED_MONTH", row.Kind);
            Assert.Equal(eventIds.Length, row.Triggers.Count);
            for (var i = 0; i < eventIds.Length; i++)
            {
                var trigger = row.Triggers[i];
                Assert.Multiple(
                    () => Assert.Equal("FLEX_CAP_EXCEPTION_CHANGE", trigger.GetProperty("kind").GetString()),
                    () => Assert.Equal(eventIds[i], trigger.GetProperty("eventId").GetGuid()),
                    () => Assert.Equal(effectiveFrom, trigger.GetProperty("effectiveFrom").GetString()),
                    () => Assert.Equal(HrActor, trigger.GetProperty("actorId").GetString()));
            }
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════
    //  Fact 8 - the event and the audit row
    // ═════════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI)</b> (ADR-018 D3; ADR-026 D2; W2e-12). HR grants March 2026 and revokes it. Each write appends EXACTLY ONE
    /// <c>FlexCapExceptionChanged</c> on the stream <c>flex-cap-exception-{person}</c>: the grant's has action <c>GRANTED</c>, status ACTIVE,
    /// the person, the month, the decider, <c>decidedVia</c> <c>HR_SCOPE</c>, no revoke member, version before absent and after 1; the
    /// revoke's has action <c>REVOKED</c>, status REVOKED, the revoker and <c>revokedVia</c> <c>HR_SCOPE</c>, version before 1 and after 2; both
    /// name the actor. Each event has exactly ONE audit-projection row, TENANT_TARGETED, filed under the person's organisation (STY01),
    /// with the person's id as the target, the actor, and details carrying the action, the month and the authority arms. The actor is a LocalHR
    /// HOMED in STY02 with scope over both STY02 and STY01 (not the person's organisation), so the person's organisation, STY01, is told apart
    /// from the actor's.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404. A writer that emitted no event, a second event, or no audit row fails the
    /// counts; one that filed the audit row under the actor's organisation (<c>15060-T/L-22</c>: <c>ResolvedTargetOrgId: actor.OrgId</c>) files it
    /// under STY02 and fails the target-organisation assertion; one without the arm fails the details assertions.</para>
    /// </summary>
    [Fact]
    public async Task EachWrite_AppendsOneEvent_AndOneAuditRow_OfTheHrScope()
    {
        var person = await SeedHkPersonAsync(Cs);
        using var hr = LocalHrClient(_host, HrActor, OtherOrg, HomeOrg); // home STY02, scope over STY02 and STY01
        var granted = await GrantOkAsync(hr, person, 2026, 3);
        var afterGrant = await ReadEventsAsync(Cs, person);
        await RevokeOkAsync(hr, person, granted);
        var events = await ReadEventsAsync(Cs, person);

        Assert.Single(afterGrant);
        Assert.Equal(2, events.Count);
        AssertEvent(events[0].Payload, person, granted.ExceptionId, "GRANTED", "ACTIVE", HrActor, "HR_SCOPE", null, null, null, 1, HrActor);
        AssertEvent(events[1].Payload, person, granted.ExceptionId, "REVOKED", "REVOKED", HrActor, "HR_SCOPE", HrActor, "HR_SCOPE", 1, 2, HrActor);

        var grantAudit = Assert.Single(await ReadAuditAsync(Cs, events[0].EventId));
        var revokeAudit = Assert.Single(await ReadAuditAsync(Cs, events[1].EventId));
        foreach (var audit in new[] { grantAudit, revokeAudit })
            Assert.Equal(("TENANT_TARGETED", HomeOrg, person, HrActor), (audit.VisibilityScope, audit.TargetOrgId, audit.TargetResourceId, audit.ActorId));
        Assert.Equal(("GRANTED", 2026, 3, "HR_SCOPE"),
            (grantAudit.Details.GetProperty("action").GetString(), grantAudit.Details.GetProperty("year").GetInt32(),
             grantAudit.Details.GetProperty("month").GetInt32(), grantAudit.Details.GetProperty("decidedVia").GetString()));
        Assert.Equal(("REVOKED", "HR_SCOPE", "HR_SCOPE"),
            (revokeAudit.Details.GetProperty("action").GetString(), revokeAudit.Details.GetProperty("decidedVia").GetString(),
             revokeAudit.Details.GetProperty("revokedVia").GetString()));
    }

    /// <summary>
    /// <b>F (CI)</b> (W2e-12, the manager arm on all three records). The designated approver grants and revokes: the row, the event and the
    /// audit details of the grant carry <c>MANAGER_PATH</c> as <c>decidedVia</c>, and the revoke's carry it as <c>revokedVia</c>; the audit
    /// row is filed under the person's organisation and targets the person.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404. A writer that recorded the arm on the row but not in the event, or in the
    /// event but not the audit details, fails the matching assertion.</para>
    /// </summary>
    [Fact]
    public async Task EachWrite_ByTheDesignatedApprover_RecordsTheManagerPath_OnRowEventAndAudit()
    {
        var person = await SeedHkPersonAsync(Cs);
        var approver = await SeedLeaderAsync(Cs, "fx_ev_appr");
        await SeedEdgeAsync(Cs, person, approver);
        using var client = LeaderClient(_host, approver);
        var granted = await GrantOkAsync(client, person, 2026, 3);
        await RevokeOkAsync(client, person, granted);

        var row = Assert.Single(await ReadRowsAsync(Cs, person));
        Assert.Equal(("MANAGER_PATH", "MANAGER_PATH"), (row.DecidedVia, row.RevokedVia));
        var events = await ReadEventsAsync(Cs, person);
        Assert.Equal(2, events.Count);
        AssertEvent(events[0].Payload, person, granted.ExceptionId, "GRANTED", "ACTIVE", approver, "MANAGER_PATH", null, null, null, 1, approver);
        AssertEvent(events[1].Payload, person, granted.ExceptionId, "REVOKED", "REVOKED", approver, "MANAGER_PATH", approver, "MANAGER_PATH", 1, 2, approver);
        var grantAudit = Assert.Single(await ReadAuditAsync(Cs, events[0].EventId));
        var revokeAudit = Assert.Single(await ReadAuditAsync(Cs, events[1].EventId));
        Assert.Equal(("TENANT_TARGETED", HomeOrg, person), (grantAudit.VisibilityScope, grantAudit.TargetOrgId, grantAudit.TargetResourceId));
        Assert.Equal("MANAGER_PATH", grantAudit.Details.GetProperty("decidedVia").GetString());
        Assert.Equal("MANAGER_PATH", revokeAudit.Details.GetProperty("revokedVia").GetString());
    }

    // ─── assertions ───

    private static void AssertBody(
        JsonElement body, string person, int year, int month, string status, string decidedBy, string decidedVia,
        string? revokedBy, string? revokedVia, long version)
    {
        Assert.Equal(
            new[] { "decidedAt", "decidedBy", "decidedVia", "employeeId", "exceptionId", "month", "revokedAt", "revokedBy", "revokedVia", "status", "version", "year" },
            body.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray());
        Assert.Equal((person, year, month, status, decidedBy, decidedVia, version),
            (body.GetProperty("employeeId").GetString(), body.GetProperty("year").GetInt32(), body.GetProperty("month").GetInt32(),
             body.GetProperty("status").GetString(), body.GetProperty("decidedBy").GetString(), body.GetProperty("decidedVia").GetString(),
             body.GetProperty("version").GetInt64()));
        Assert.Equal(revokedBy, NullableString(body, "revokedBy"));
        Assert.Equal(revokedVia, NullableString(body, "revokedVia"));
        Assert.Equal(revokedBy is null, body.GetProperty("revokedAt").ValueKind == JsonValueKind.Null);
        Assert.Equal(JsonValueKind.String, body.GetProperty("decidedAt").ValueKind);
    }

    private static void AssertEvent(
        JsonElement p, string person, Guid exceptionId, string action, string status, string decidedBy, string decidedVia,
        string? revokedBy, string? revokedVia, long? versionBefore, long versionAfter, string actor)
    {
        Assert.Equal((person, exceptionId, action, 2026, 3, status, decidedBy, decidedVia, versionAfter, actor),
            (p.GetProperty("employeeId").GetString(), p.GetProperty("exceptionId").GetGuid(), p.GetProperty("action").GetString(),
             p.GetProperty("year").GetInt32(), p.GetProperty("month").GetInt32(), p.GetProperty("status").GetString(),
             p.GetProperty("decidedBy").GetString(), p.GetProperty("decidedVia").GetString(), p.GetProperty("versionAfter").GetInt64(),
             p.GetProperty("actorId").GetString()));
        Assert.Equal(revokedBy, NullableString(p, "revokedBy"));
        Assert.Equal(revokedVia, NullableString(p, "revokedVia"));
        Assert.Equal(revokedBy is null, !p.TryGetProperty("revokedAt", out var at) || at.ValueKind == JsonValueKind.Null);
        Assert.Equal(versionBefore, p.TryGetProperty("versionBefore", out var vb) && vb.ValueKind != JsonValueKind.Null ? vb.GetInt64() : (long?)null);
    }

    private static string? NullableString(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetString() : null;

    private static async Task AssertStatusAsync(HttpClient client, HttpRequestMessage request, HttpStatusCode expected, string what)
    {
        var (status, body) = await SendAsync(client, request);
        Assert.True(status == expected, $"{what}: expected {(int)expected}, got {(int)status}: {body}");
    }

    /// <summary>The house 400: <c>error</c> and one <c>fields</c> entry naming <paramref name="field"/> with <paramref name="code"/>.</summary>
    private static async Task AssertValidationAsync(HttpClient client, HttpRequestMessage request, string field, string code)
    {
        var (status, body) = await SendAsync(client, request);
        Assert.True(status == HttpStatusCode.BadRequest, $"{field} {code}: expected 400, got {(int)status}: {body}");
        using var json = JsonDocument.Parse(body);
        var entry = Assert.Single(json.RootElement.GetProperty("fields").EnumerateArray().ToList());
        Assert.Equal((field, code), (entry.GetProperty("field").GetString(), entry.GetProperty("code").GetString()));
    }
}
