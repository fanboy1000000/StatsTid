using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using StatsTid.Tests.Regression.Concurrency;
using StatsTid.Tests.Regression.Security;
using static StatsTid.Tests.Regression.FlexCap.FlexCapExceptionWorld;
using static StatsTid.Tests.Regression.Organisation.TransferWriteTests;

namespace StatsTid.Tests.Regression.FlexCap;

/// <summary>
/// S150 TASK-15060-T (R-D72 W2e-6: the authority holds until the commit; R-D75: the race facts) - what happens when the world changes
/// between the moment a manager's request is admitted and the moment its transaction can run.
///
/// <para><b>In plain language.</b> A grant or a revoke first checks, without any lock, that the caller may decide; it then waits for the
/// system-wide "pay inputs" lock, because it may change what payroll should have calculated. While it waits, the world can move: the
/// manager can lose the authority (their reporting line is closed), or the person can be moved to another organisation, or another
/// request can decide the same month first. The writer must not act on the check it made before the wait. So each fact here
/// <b>holds the lock itself</b>, starts the request, waits until PostgreSQL shows the request waiting on exactly that lock (never a
/// sleep), changes the world, then releases the lock, and reads what the request answered and left behind.</para>
///
/// <para><b>Can an HTTP interleaving force each race?</b> Yes, all six: the writer takes the pay-inputs lock as the first statement of
/// its transaction (R-D75 departure 3), after the lock-free admission, so a test that holds the lock holds the request exactly between
/// the two. Docker-gated: <b>CI-pending</b>. Each is <b>F</b>: at <c>bac5e7bb</c> no route exists and every request answers 404.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class FlexCapExceptionRaceTests : IClassFixture<DepartedSelfHostFixture>, IAsyncLifetime
{
    private const string HrActor = "hr_s150_flexcap_race";

    private readonly DepartedSelfHostFixture _fx;
    private WebApplicationFactory<Program> _host = null!;

    public FlexCapExceptionRaceTests(DepartedSelfHostFixture fx) => _fx = fx;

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

    /// <summary>
    /// <b>F (CI)</b> (W2e-6 step 5: the combined predicate is evaluated once under the held locks, on the transaction; R-D75 departure 1).
    /// The person's designated approver sends a grant, is admitted by the lock-free check, and waits for the pay-inputs lock. While it
    /// waits the person's reporting line is closed (the approver's authority ends). Once the lock is released the request answers 403,
    /// date-free, and nothing is written: no exception row, no event, no audit row, no worklist row.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404. A writer that trusted the lock-free check (<c>15060-T/L-15</c>: the
    /// in-lock predicate replaced by "admitted") answers 201 and records the decision of someone who no longer holds the authority.</para>
    /// </summary>
    [Fact]
    public async Task Grant_AuthorityEndsWhileTheRequestWaits_Is403_NothingWritten()
    {
        var person = await SeedHkPersonAsync(Cs);
        var approver = await SeedLeaderAsync(Cs, "fx_race_appr");
        await SeedEdgeAsync(Cs, person, approver);
        using var client = LeaderClient(_host, approver);
        var before = await TrailAsync(Cs, person);

        var (status, body) = await RaceAsync(client, GrantReq(person, 2026, 3), () => CloseTheLineAsync(person), "the grant");

        AssertForbiddenDateFree(status, body, "the grant after the authority ended");
        Assert.Equal(before, await TrailAsync(Cs, person));
        Assert.Empty(await ReadRowsAsync(Cs, person));
    }

    /// <summary>
    /// <b>F (CI)</b> (a revoke racing the predicate). HR grants March 2026; the designated approver sends the revoke, is admitted, and waits
    /// for the lock; the person's reporting line is closed meanwhile. The revoke answers 403, date-free; the exception stays ACTIVE at
    /// version 1 and nothing else is written.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404. A writer that trusted the lock-free check (<c>15060-T/L-15</c>) answers 200
    /// and revokes on authority the revoker no longer holds.</para>
    /// </summary>
    [Fact]
    public async Task Revoke_AuthorityEndsWhileTheRequestWaits_Is403_TheExceptionStaysActive()
    {
        var person = await SeedHkPersonAsync(Cs);
        var approver = await SeedLeaderAsync(Cs, "fx_race_appr");
        await SeedEdgeAsync(Cs, person, approver);
        using var hr = LocalHrClient(_host, HrActor, HomeOrg);
        var granted = await GrantOkAsync(hr, person, 2026, 3, "set-up: HR's grant");
        using var client = LeaderClient(_host, approver);
        var before = await TrailAsync(Cs, person);

        var (status, body) = await RaceAsync(client, RevokeReq(person, granted.ExceptionId, granted.Version.ToString()), () => CloseTheLineAsync(person), "the revoke");

        AssertForbiddenDateFree(status, body, "the revoke after the authority ended");
        Assert.Equal(before, await TrailAsync(Cs, person));
        Assert.Equal("ACTIVE", Assert.Single(await ReadRowsAsync(Cs, person)).Status);
    }

    /// <summary>
    /// <b>F (CI)</b> (SEC-062; W2e-6 step 3: the drift guard, for an actor the org-scope arm admitted). A LocalHR scoped to STY01 only is
    /// admitted for a person of STY01 and waits for the lock; the person is moved to STY02 meanwhile. The request answers 409 with exactly
    /// the member <c>error</c> and the house sentence (it names no organisation, so HR of STY01 does not learn where the person went);
    /// nothing is written beyond the move.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404. A writer without the organisation compare (<c>15060-T/L-16</c>) grants for
    /// a person now in an organisation the HR user does not cover and answers 201.</para>
    /// </summary>
    [Fact]
    public async Task Grant_OrganisationChangesWhileTheRequestWaits_Is409_NothingWritten()
    {
        var person = await SeedHkPersonAsync(Cs);
        using var client = LocalHrClient(_host, HrActor, HomeOrg); // STY01 only
        var before = await TrailAsync(Cs, person, withUsersVersion: false);

        var (status, body) = await RaceAsync(client, GrantReq(person, 2026, 3), () => MoveToOtherOrganisationAsync(person), "the grant");

        AssertDrift(status, body);
        Assert.Equal(before, await TrailAsync(Cs, person, withUsersVersion: false));
        Assert.Empty(await ReadRowsAsync(Cs, person));
    }

    /// <summary>
    /// <b>F (CI)</b> (SEC-062 on the revoke). HR of STY01 grants March 2026, then sends the revoke, waits for the lock while the person is
    /// moved to STY02: 409, the same one-member body; the exception stays ACTIVE at version 1.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404. Without the organisation compare (<c>15060-T/L-16</c>) the revoke answers 200.</para>
    /// </summary>
    [Fact]
    public async Task Revoke_OrganisationChangesWhileTheRequestWaits_Is409_TheExceptionStaysActive()
    {
        var person = await SeedHkPersonAsync(Cs);
        using var client = LocalHrClient(_host, HrActor, HomeOrg);
        var granted = await GrantOkAsync(client, person, 2026, 3, "set-up: HR's grant");
        var before = await TrailAsync(Cs, person, withUsersVersion: false);

        var (status, body) = await RaceAsync(client, RevokeReq(person, granted.ExceptionId, granted.Version.ToString()),
            () => MoveToOtherOrganisationAsync(person), "the revoke");

        AssertDrift(status, body);
        Assert.Equal(before, await TrailAsync(Cs, person, withUsersVersion: false));
        Assert.Equal("ACTIVE", Assert.Single(await ReadRowsAsync(Cs, person)).Status);
    }

    /// <summary>
    /// <b>F (CI)</b> (one ACTIVE exception per person and month, held by the lock's turn-taking). Two grants for the same person and month
    /// are sent at once and both wait for the lock; once it is released the first to run answers 201 and the second answers 409 (not a
    /// 500 from the unique index). The statuses are {201, 409} as a set; the person has exactly one row, one event and one audit row.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404 twice. A writer without the month's ACTIVE-row check (<c>15060-T/L-17</c>)
    /// lets the second insert reach the unique index and answers 500.</para>
    /// </summary>
    [Fact]
    public async Task TwoGrantsAtOnce_OneLands201_TheOtherIs409_OneEvent()
    {
        var person = await SeedHkPersonAsync(Cs);
        using var a = LocalHrClient(_host, HrActor, HomeOrg);
        using var b = LocalHrClient(_host, HrActor + "_b", HomeOrg);

        var statuses = await TwoAtOnceAsync(a, GrantReq(person, 2026, 3), b, GrantReq(person, 2026, 3));

        Assert.True(new[] { 201, 409 }.SequenceEqual(statuses.Select(s => (int)s.Status).OrderBy(s => s)),
            $"expected one 201 and one 409, got {string.Join("; ", statuses.Select(s => $"{(int)s.Status} {s.Body}"))}");
        Assert.Single(await ReadRowsAsync(Cs, person));
        var events = await ReadEventsAsync(Cs, person);
        Assert.Single(events);
        Assert.Single(await ReadAuditAsync(Cs, events[0].EventId));
    }

    /// <summary>
    /// <b>F (CI)</b> (the revoke's status check under the row lock). Two revokes of the same ACTIVE exception, both with the right token
    /// ("1"), are sent at once and wait for the lock; the first to run answers 200 and the second 409 ("already revoked"; the status is
    /// judged before the stale token). The row is REVOKED at version 2, with exactly two events in all (the grant and one revoke).
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404 twice. A writer that revoked without its status check
    /// (<c>15060-T/L-18</c>) lets the second request reach the update's own predicate and answers 500.</para>
    /// </summary>
    [Fact]
    public async Task TwoRevokesAtOnce_OneLands200_TheOtherIs409_OneRevokeEvent()
    {
        var person = await SeedHkPersonAsync(Cs);
        using var a = LocalHrClient(_host, HrActor, HomeOrg);
        using var b = LocalHrClient(_host, HrActor + "_b", HomeOrg);
        var granted = await GrantOkAsync(a, person, 2026, 3, "set-up: the grant");

        var statuses = await TwoAtOnceAsync(a, RevokeReq(person, granted.ExceptionId, "1"), b, RevokeReq(person, granted.ExceptionId, "1"));

        Assert.True(new[] { 200, 409 }.SequenceEqual(statuses.Select(s => (int)s.Status).OrderBy(s => s)),
            $"expected one 200 and one 409, got {string.Join("; ", statuses.Select(s => $"{(int)s.Status} {s.Body}"))}");
        var row = Assert.Single(await ReadRowsAsync(Cs, person));
        Assert.Equal(("REVOKED", 2L), (row.Status, row.Version));
        Assert.Equal(new[] { "GRANTED", "REVOKED" },
            (await ReadEventsAsync(Cs, person)).Select(e => e.Payload.GetProperty("action").GetString()).ToArray());
    }

    // ─── the choreography ───

    /// <summary>Holds the pay-inputs lock, starts the request, waits until it is the one waiter, runs <paramref name="whileWaiting"/>, releases
    /// the lock and returns the answer.</summary>
    private async Task<(HttpStatusCode Status, string Body)> RaceAsync(
        HttpClient client, HttpRequestMessage request, Func<Task> whileWaiting, string who)
    {
        await using var held = await PayInputsLockTestKit.HeldLock.AcquirePayInputsAsync(Cs);
        var pending = client.SendAsync(request);
        await PayInputsLockTestKit.AssertWaitingAsync(Cs, 1, pending, who);

        await whileWaiting();
        await held.ReleaseAsync();
        using var rsp = await pending;
        return (rsp.StatusCode, await rsp.Content.ReadAsStringAsync());
    }

    private async Task<IReadOnlyList<(HttpStatusCode Status, string Body)>> TwoAtOnceAsync(
        HttpClient first, HttpRequestMessage firstRequest, HttpClient second, HttpRequestMessage secondRequest)
    {
        await using var held = await PayInputsLockTestKit.HeldLock.AcquirePayInputsAsync(Cs);
        var taskA = first.SendAsync(firstRequest);
        await PayInputsLockTestKit.AssertWaitingAsync(Cs, 1, taskA, "the first request");
        var taskB = second.SendAsync(secondRequest);
        await PayInputsLockTestKit.AssertWaitingAsync(Cs, 2, taskB, "the second request");

        await held.ReleaseAsync();
        var answers = new List<(HttpStatusCode, string)>();
        foreach (var task in new[] { taskA, taskB })
        {
            using var rsp = await task;
            answers.Add((rsp.StatusCode, await rsp.Content.ReadAsStringAsync()));
        }
        return answers;
    }

    /// <summary>The person's primary reporting line ends before the clock's day (the approver's authority is gone).</summary>
    private Task CloseTheLineAsync(string person) =>
        ExecAsync(Cs, "UPDATE reporting_lines SET effective_to = DATE '2026-06-29' WHERE employee_id = @e", ("e", person));

    private Task MoveToOtherOrganisationAsync(string person) =>
        ExecAsync(Cs, "UPDATE users SET primary_org_id = @o, version = version + 1 WHERE user_id = @u", ("o", OtherOrg), ("u", person));

    private static void AssertDrift(HttpStatusCode status, string body)
    {
        Assert.True(status == HttpStatusCode.Conflict, $"expected 409, got {(int)status}: {body}");
        using var json = JsonDocument.Parse(body);
        Assert.Equal(new[] { "error" }, json.RootElement.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal(DriftError, json.RootElement.GetProperty("error").GetString());
    }
}
