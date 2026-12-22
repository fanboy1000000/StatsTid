using System.Net;
using System.Text.Json;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S152 / TASK-15212-T (QUAL-309; AC-25, AC-26) — RED: approve, reject and reopen must be told which
/// version of the month the person saw (plan contract C1). On a tree without the version every test here
/// gets 200 (or 404 for an unknown month) where a refusal is required.
/// </summary>
[Trait("Category", "Docker")]
[Trait("S152", "RED")]
[Collection("SendCommandMatrix")]
public sealed class MonthVersionRedTests : MonthVersionTestBase
{
    public MonthVersionRedTests(SendCommandMatrixFixture fx) : base(fx) { }

    /// <summary>
    /// AC-25 — the month was reopened and sent again; an action carrying the old version answers 412 and
    /// changes nothing. All four ways: approve, reject, the leader's reopen, the employee's own reopen.
    ///
    /// <para><b>Red conditions.</b> Today the header is ignored: "expected 412, got 200", and the month is
    /// APPROVED, REJECTED or DRAFT.</para>
    /// </summary>
    [Theory]
    [InlineData("approve", false)]
    [InlineData("reject", false)]
    [InlineData("reopen", false)]
    [InlineData("reopen", true)]
    public async Task OldVersion_Answers412_AndChangesNothing(string action, bool byEmployee)
    {
        var employeeId = $"s152_mv_stale_{action}_{(byEmployee ? "own" : "hr")}";
        var month = await ResentMonthAsync(employeeId);
        var before = await SnapshotAsync(month.PeriodId, employeeId);
        var client = byEmployee ? EmployeeClient(employeeId) : Hr("s152_mv_stale_boss");

        var rsp = await ActAsync(client, month.PeriodId, action, Stale);

        var body = await BodyAsync(rsp, HttpStatusCode.PreconditionFailed);
        Assert.Equal("Concurrency precondition failed", body.GetProperty("error").GetString());
        Assert.Equal(1L, body.GetProperty("expectedVersion").GetInt64());
        var actual = body.GetProperty("actualVersion").GetInt64();
        Assert.True(actual > 1, $"actualVersion {actual} must be higher than the stale 1");
        Assert.Equal(await ReadVersionAsync(month.PeriodId), actual);
        Assert.Equal("EMPLOYEE_APPROVED", body.GetProperty("currentState").GetString());
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, employeeId));
    }

    /// <summary>
    /// AC-25 — a missing or malformed If-Match answers 428 <c>{ error }</c> and changes nothing.
    ///
    /// <para><b>Red conditions.</b> Today: "expected 428, got 200", and the month is changed.</para>
    /// </summary>
    [Theory]
    [InlineData("approve", false, null)]
    [InlineData("approve", false, "\"abc\"")]
    [InlineData("reject", false, null)]
    [InlineData("reject", false, "\"abc\"")]
    [InlineData("reopen", false, null)]
    [InlineData("reopen", false, "\"abc\"")]
    [InlineData("reopen", true, null)]
    [InlineData("reopen", true, "\"abc\"")]
    public async Task MissingOrMalformedVersion_Answers428_AndChangesNothing(string action, bool byEmployee, string? ifMatch)
    {
        var employeeId = $"s152_mv_428_{action}_{(byEmployee ? "own" : "hr")}_{(ifMatch is null ? "none" : "bad")}";
        var month = await SentMonthAsync(employeeId);
        var before = await SnapshotAsync(month.PeriodId, employeeId);
        var client = byEmployee ? EmployeeClient(employeeId) : Hr("s152_mv_428_boss");

        var rsp = await ActAsync(client, month.PeriodId, action, ifMatch);

        var body = await BodyAsync(rsp, HttpStatusCode.PreconditionRequired);
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("error").GetString()));
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, employeeId));
    }

    /// <summary>
    /// C1 — the header is judged first of all, before the month is looked up.
    ///
    /// <para><b>Red conditions.</b> Today: "expected 428, got 404".</para>
    /// </summary>
    [Theory]
    [InlineData("approve")]
    [InlineData("reject")]
    [InlineData("reopen")]
    public async Task MissingVersion_OnAnUnknownMonth_Answers428(string action)
    {
        var rsp = await ActAsync(Hr("s152_mv_unknown_boss"), Guid.NewGuid(), action, ifMatch: null);

        await BodyAsync(rsp, HttpStatusCode.PreconditionRequired);
    }

    /// <summary>
    /// AC-26 — an approval and a leader's reopen race with the same version: the approval wins, the reopen
    /// answers 412. The reopen's status rule allows an approved month, so only the version stops it. The
    /// test holds the month's row, so the approval waits in its UPDATE and the reopen behind the approval.
    ///
    /// <para><b>Red conditions.</b> Today both answer 200: "expected 412, got 200", and the month the
    /// approver just signed is DRAFT.</para>
    /// </summary>
    [Fact]
    public async Task ApprovalThenLeaderReopen_WithTheSameVersion_Reopen412()
    {
        const string employeeId = "s152_mv_race_reopen";
        var month = await SentMonthAsync(employeeId);
        var approver = Hr("s152_mv_race_approver");
        var reopener = Hr("s152_mv_race_reopener");

        Task<HttpResponseMessage> approve, reopen;
        await using (var row = await HoldRowAsync(month.PeriodId))
        {
            approve = ActAsync(approver, month.PeriodId, "approve", month.IfMatch);
            await WaitForBlockedAsync(row.Pid, 1, "the approval waiting for the month's row", approve);
            reopen = ActAsync(reopener, month.PeriodId, "reopen", month.IfMatch);
            await WaitForBlockedAsync(row.Pid, 2, "the reopen waiting behind the approval", approve, reopen);
            await row.ReleaseAsync();
        }

        await BodyAsync(await approve, HttpStatusCode.OK);
        var body = await BodyAsync(await reopen, HttpStatusCode.PreconditionFailed);
        Assert.Equal(month.Version, body.GetProperty("expectedVersion").GetInt64());
        Assert.True(body.GetProperty("actualVersion").GetInt64() > month.Version);
        Assert.Equal("APPROVED", body.GetProperty("currentState").GetString());
        Assert.Equal("APPROVED", (await ReadRowAsync(month.PeriodId))!.Status);
        Assert.Equal(0L, await CountApprovalAuditAsync(month.PeriodId, "REOPENED"));
    }
}
