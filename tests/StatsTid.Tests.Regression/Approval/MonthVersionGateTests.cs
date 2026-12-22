using System.Net;
using System.Text.Json;
using Npgsql;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S152 / TASK-15212-T (AC-25, AC-26, plan contract C1) — GATE: these need the version the sprint creates.
/// Every action that changes the month raises the version by exactly one, answers with it, and writes it in the
/// month's audit row (ADR-019 D8).
/// </summary>
[Trait("Category", "Docker")]
[Trait("S152", "GATE")]
[Collection("SendCommandMatrix")]
public sealed class MonthVersionGateTests : MonthVersionTestBase
{
    public MonthVersionGateTests(SendCommandMatrixFixture fx) : base(fx) { }

    // ── AC-26: every action raises the version and answers with it ───────────────────────────────

    /// <summary>A first send. "1" is what the inserted row has before its status changes, so the sent month is
    /// at 2; its audit row names no version before.
    /// <para><b>Red conditions (mutation).</b> Drop the increment from the send's status change: "one higher than
    /// before" fails.</para></summary>
    [Fact]
    public async Task FirstSend_AnswersWithARaisedVersion()
    {
        const string employeeId = "s152_mv_up_send";
        await SeedEmployeeAsync(employeeId);
        await CoverMonthWithAbsencesAsync(employeeId);

        await AssertRaisedAsync(
            await PostSendAsync(EmployeeClient(employeeId), employeeId),
            new Before(Version: 1, Audit: []), "SUBMITTED", employeeId, firstSend: true);
    }

    /// <summary><b>Red conditions (mutation).</b> Drop the increment from the send: "one higher than before"
    /// fails.</summary>
    [Fact]
    public async Task SendAgain_RaisesTheVersion()
    {
        const string employeeId = "s152_mv_up_resend";
        var draft = await DraftMonthAsync(employeeId);
        var before = await ReadBeforeAsync(draft.PeriodId);

        await AssertRaisedAsync(
            await PostSendAsync(EmployeeClient(employeeId), employeeId), before, "SUBMITTED", employeeId);
    }

    /// <summary>The by-id send route.
    /// <para><b>Red conditions (mutation).</b> Drop the increment from the send: "one higher than before"
    /// fails.</para></summary>
    [Fact]
    public async Task EmployeeApprove_RaisesTheVersion()
    {
        const string employeeId = "s152_mv_up_employee_approve";
        var draft = await DraftMonthAsync(employeeId);
        var before = await ReadBeforeAsync(draft.PeriodId);

        await AssertRaisedAsync(
            await PostEmployeeApproveAsync(EmployeeClient(employeeId), draft.PeriodId), before, "SUBMITTED", employeeId);
    }

    /// <summary><b>Red conditions (mutation).</b> Drop the increment from the one action: "one higher than
    /// before" fails for it. Run once per action.</summary>
    [Theory]
    [InlineData("approve", false, "APPROVED")]
    [InlineData("reject", false, "REJECTED")]
    [InlineData("reopen", false, "REOPENED")]
    [InlineData("reopen", true, "REOPENED")]
    public async Task Decision_RaisesTheVersion(string action, bool byEmployee, string audited)
    {
        var employeeId = $"s152_mv_up_{action}_{(byEmployee ? "own" : "hr")}";
        var month = await SentMonthAsync(employeeId);
        var before = await ReadBeforeAsync(month.PeriodId);
        var actorId = byEmployee ? employeeId : "s152_mv_up_boss";
        var client = byEmployee ? EmployeeClient(actorId) : Hr(actorId);

        await AssertRaisedAsync(
            await ActAsync(client, month.PeriodId, action, month.IfMatch), before, audited, actorId);
    }

    // ── AC-25: after reloading, the action works ─────────────────────────────────────────────────

    /// <summary>
    /// The leader holds the version of the first send; the employee takes the month back and sends it again.
    /// That version answers 412; the new one works. (The same through the reads:
    /// <see cref="MonthVersionReadsGateTests"/>.)
    ///
    /// <para><b>Red conditions (mutation).</b> Compare the header with a constant (refuse only "1"): the 412
    /// for the once-valid version fails. Answer the send with the version minus one: the
    /// <c>actualVersion</c> equality fails.</para>
    /// </summary>
    [Theory]
    [InlineData("approve", "APPROVED")]
    [InlineData("reject", "REJECTED")]
    public async Task VersionFromBeforeAReopen_412_ThenTheNewOneWorks(string action, string endStatus)
    {
        var employeeId = $"s152_mv_reload_{action}";
        var boss = Hr("s152_mv_reload_boss");
        var loaded = await SentMonthAsync(employeeId);
        Assert.NotNull(loaded.Version);
        await OkAsync(await ActAsync(EmployeeClient(employeeId), loaded.PeriodId, "reopen", loaded.IfMatch));
        var resent = await OkAsync(await PostSendAsync(EmployeeClient(employeeId), employeeId));

        var stale = await BodyAsync(
            await ActAsync(boss, loaded.PeriodId, action, loaded.IfMatch), HttpStatusCode.PreconditionFailed);
        Assert.Equal(loaded.Version, stale.GetProperty("expectedVersion").GetInt64());
        Assert.Equal(resent.Version, stale.GetProperty("actualVersion").GetInt64());

        await OkAsync(await ActAsync(boss, loaded.PeriodId, action, resent.IfMatch));
        Assert.Equal(endStatus, (await ReadRowAsync(loaded.PeriodId))!.Status);
    }

    // ── C1: one's own sent month can be taken back, both ways ────────────────────────────────────

    /// <summary>An employee, and an HR user filing their own hours (who takes the leader's way).
    /// <para><b>Red conditions (mutation).</b> Refuse one's own month on reopen, as approve does: the 200
    /// fails.</para></summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OwnSentMonth_CanBeReopened(bool asHr)
    {
        var employeeId = $"s152_mv_own_back_{(asHr ? "hr" : "emp")}";
        var month = await SentMonthAsync(employeeId);
        Assert.NotNull(month.Version);
        var client = asHr ? Hr(employeeId) : EmployeeClient(employeeId);

        await OkAsync(await ActAsync(client, month.PeriodId, "reopen", month.IfMatch));
        Assert.Equal("DRAFT", (await ReadRowAsync(month.PeriodId))!.Status);
    }

    // ── AC-7 with AC-25: unreadable clock times, and which answer comes first ────────────────────

    /// <summary><b>Red conditions (mutation).</b> Judge the version before the clock times: 412 where 422 is
    /// asserted.</summary>
    [Fact]
    public async Task UnreadableTime_AndAnOldVersion_Answers422()
    {
        const string employeeId = "s152_mv_time_stale";
        var month = await ResentMonthAsync(employeeId);
        await WorkedAsync(employeeId, GapDay, new[] { ("ab", "cd") });
        var before = await SnapshotAsync(month.PeriodId, employeeId);

        var rsp = await ActAsync(Hr("s152_mv_time_boss"), month.PeriodId, "approve", Stale);

        var body = await BodyAsync(rsp, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("work_time_interval_unreadable", body.GetProperty("error").GetString());
        Assert.Equal(new[] { "2026-03-05" },
            body.GetProperty("days").EnumerateArray().Select(d => d.GetString()!).ToArray());
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, employeeId));
    }

    /// <summary><b>Red conditions (mutation).</b> Judge the clock times before the status: 422 where 409 is
    /// asserted.</summary>
    [Fact]
    public async Task UnreadableTime_AndWrongStatus_Answers409()
    {
        const string employeeId = "s152_mv_time_status";
        var month = await DraftMonthAsync(employeeId);
        await WorkedAsync(employeeId, GapDay, new[] { ("ab", "cd") });

        var rsp = await ActAsync(Hr("s152_mv_time_boss"), month.PeriodId, "approve", Stale);

        var body = await BodyAsync(rsp, HttpStatusCode.Conflict);
        Assert.StartsWith("Cannot approve period with status DRAFT.", body.GetProperty("error").GetString());
    }

    // ─────────────────────────────────────────────────────────────────────────────────────────────

    private sealed record AuditRow(string Action, string ActorId, long? VersionBefore, long? VersionAfter);

    private sealed record Before(long Version, AuditRow[] Audit);

    private async Task<Before> ReadBeforeAsync(Guid periodId)
        => new(await ReadColumnVersionAsync(periodId), await ReadAuditAsync(periodId));

    /// <summary>The month's audit rows, oldest first.</summary>
    private async Task<AuditRow[]> ReadAuditAsync(Guid periodId)
    {
        await using var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT action, actor_id, version_before, version_after FROM approval_audit WHERE period_id = @id ORDER BY audit_id", conn);
        cmd.Parameters.AddWithValue("id", periodId);
        await using var reader = await cmd.ExecuteReaderAsync();
        var rows = new List<AuditRow>();
        while (await reader.ReadAsync())
        {
            rows.Add(new AuditRow(reader.GetString(0), reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetInt64(2), reader.IsDBNull(3) ? null : reader.GetInt64(3)));
        }
        return rows.ToArray();
    }

    private async Task<long> ReadColumnVersionAsync(Guid periodId)
    {
        var version = await ReadVersionAsync(periodId);
        Assert.True(version is not null, "approval_periods has no version");
        return version.Value;
    }

    /// <summary>200, the answer's <c>version</c> and ETag are the column's value, it is one higher than
    /// before, and the month has exactly one new audit row, which names the action, the actor and both
    /// versions. A first send has no version before.</summary>
    private async Task AssertRaisedAsync(
        HttpResponseMessage rsp, Before before, string action, string actorId, bool firstSend = false)
    {
        var body = await BodyAsync(rsp, HttpStatusCode.OK);
        var periodId = body.GetProperty("periodId").GetGuid();
        var after = await ReadColumnVersionAsync(periodId);
        Assert.Equal(before.Version + 1, after);
        var written = new AuditRow(action, actorId, firstSend ? null : before.Version, after);
        Assert.Equal(before.Audit.Append(written).ToArray(), await ReadAuditAsync(periodId));
        Assert.True(body.TryGetProperty("version", out var answered) && answered.ValueKind == JsonValueKind.Number,
            "the answer carries no version");
        Assert.Equal(after, answered.GetInt64());
        Assert.Equal($"\"{after}\"", rsp.Headers.ETag?.Tag);
    }
}
