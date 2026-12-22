using System.Net;
using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Security;
using StatsTid.SharedKernel.Security;
using ReportingLineModel = StatsTid.SharedKernel.Models.ReportingLine;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S152 / TASK-15212-T (AC-25, AC-26) — GUARD: every refusal approve, reject and reopen give today keeps
/// its place, status and body; the version is judged last (plan contract C1). Every action here carries the
/// stale version, so a version check moved ahead of a refusal turns that answer into 412. They pass on a
/// tree without the version, where the header is ignored.
/// </summary>
[Trait("Category", "Docker")]
[Trait("S152", "GUARD")]
[Collection("SendCommandMatrix")]
public sealed class MonthVersionGuardTests : MonthVersionTestBase
{
    public MonthVersionGuardTests(SendCommandMatrixFixture fx) : base(fx) { }

    /// <summary><b>Red conditions (mutation).</b> Judge the version before the status, once per way: the
    /// answer becomes 412 where 409 is asserted.</summary>
    [Theory]
    [InlineData("approve", "Cannot approve period with status DRAFT. Only SUBMITTED or EMPLOYEE_APPROVED periods can be approved.")]
    [InlineData("reject", "Cannot reject period with status DRAFT. Only SUBMITTED or EMPLOYEE_APPROVED periods can be rejected.")]
    [InlineData("reopen", "Cannot reopen period with status DRAFT. Only EMPLOYEE_APPROVED or APPROVED periods can be reopened.")]
    public async Task WrongStatus_WithAnOldVersion_Stays409(string action, string error)
    {
        var employeeId = $"s152_mv_status_{action}";
        var month = await DraftMonthAsync(employeeId);
        var before = await SnapshotAsync(month.PeriodId, employeeId);

        var rsp = await ActAsync(Hr("s152_mv_status_boss"), month.PeriodId, action, Stale);

        var body = await BodyAsync(rsp, HttpStatusCode.Conflict);
        Assert.Equal(error, body.GetProperty("error").GetString());
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, employeeId));
    }

    /// <summary><b>Red conditions (mutation).</b> Judge the version before the status on the employee's way:
    /// 412 where 403 is asserted.</summary>
    [Fact]
    public async Task WrongStatus_EmployeesOwnReopen_WithAnOldVersion_Stays403()
    {
        const string employeeId = "s152_mv_status_own";
        var month = await ApprovedMonthAsync(employeeId);
        var before = await SnapshotAsync(month.PeriodId, employeeId);

        var rsp = await ActAsync(EmployeeClient(employeeId), month.PeriodId, "reopen", Stale);

        var body = await BodyAsync(rsp, HttpStatusCode.Forbidden);
        Assert.Equal("Employee can only reopen EMPLOYEE_APPROVED periods", body.GetProperty("reason").GetString());
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, employeeId));
    }

    /// <summary>A leader with no reporting line to the employee.
    /// <para><b>Red conditions (mutation).</b> Judge the version before the authority: 412 where 403 is
    /// asserted (once for approve, once for the leader's reopen).</para></summary>
    [Theory]
    [InlineData("approve")]
    [InlineData("reopen")]
    public async Task NoAuthority_WithAnOldVersion_Stays403(string action)
    {
        var employeeId = $"s152_mv_noauth_{action}";
        var month = await SentMonthAsync(employeeId);

        await AssertNoAuthorityAsync(month, employeeId, action);
    }

    /// <summary>The leader's reopen judges the authority before the status.
    /// <para><b>Red conditions (mutation).</b> Judge the status before the authority: 409 where 403 is
    /// asserted.</para></summary>
    [Fact]
    public async Task NoAuthority_OverADraft_LeadersReopen_Stays403()
    {
        const string employeeId = "s152_mv_noauth_draft";
        var month = await DraftMonthAsync(employeeId);

        await AssertNoAuthorityAsync(month, employeeId, "reopen");
    }

    /// <summary><b>Red conditions (mutation).</b> Judge the version before the own-month check: 412 where 403
    /// is asserted.</summary>
    [Theory]
    [InlineData("approve", "self-approval is not permitted (segregation of duties)")]
    [InlineData("reject", "self-rejection is not permitted (segregation of duties)")]
    public async Task OwnMonth_Decision_WithAnOldVersion_Stays403(string action, string reason)
    {
        var employeeId = $"s152_mv_own_{action}";
        var month = await SentMonthAsync(employeeId);

        await AssertForbiddenAsync(Hr(employeeId), month, employeeId, action, reason);
    }

    /// <summary><b>Red conditions (mutation).</b> Judge the version before the own-month check on the
    /// leader's reopen: 412 where 403 is asserted.</summary>
    [Fact]
    public async Task OwnApprovedMonth_LeadersReopen_WithAnOldVersion_Stays403()
    {
        const string employeeId = "s152_mv_own_reopen";
        var month = await ApprovedMonthAsync(employeeId);

        await AssertForbiddenAsync(Hr(employeeId), month, employeeId, "reopen",
            "self-reopen of an approved period is not permitted (segregation of duties)");
    }

    /// <summary>Four-eyes: HR sent the month on the employee's behalf and may not sign it.
    /// <para><b>Red conditions (mutation).</b> Judge the version before the sender check: 412 where 403 is
    /// asserted.</para></summary>
    [Theory]
    [InlineData("approve")]
    [InlineData("reject")]
    public async Task OwnSend_Decision_WithAnOldVersion_Stays403(string action)
    {
        var employeeId = $"s152_mv_sender_{action}";
        var sender = Hr("s152_mv_sender_hr");
        await SeedEmployeeAsync(employeeId);
        await CoverMonthWithAbsencesAsync(employeeId);
        var month = await OkAsync(await PostSendAsync(sender, employeeId));

        await AssertForbiddenAsync(sender, month, employeeId, action, SenderReason);
    }

    /// <summary>A month sent to payroll, on both ways of reopening.
    /// <para><b>Red conditions (mutation).</b> Judge the version before the payroll lock: 412 where
    /// <c>kind: "payroll-locked"</c> is asserted.</para></summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SentToPayroll_Reopen_WithAnOldVersion_Stays409PayrollLocked(bool byEmployee)
    {
        var employeeId = $"s152_mv_payroll_{(byEmployee ? "own" : "hr")}";
        var month = byEmployee ? await SentMonthAsync(employeeId) : await ApprovedMonthAsync(employeeId);
        await InsertExportRecordAsync(month.PeriodId, employeeId);
        var before = await SnapshotAsync(month.PeriodId, employeeId);
        var client = byEmployee ? EmployeeClient(employeeId) : Hr("s152_mv_payroll_boss");

        var rsp = await ActAsync(client, month.PeriodId, "reopen", Stale);

        var body = await BodyAsync(rsp, HttpStatusCode.Conflict);
        Assert.Equal("payroll-locked", body.GetProperty("kind").GetString());
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, employeeId));
    }

    /// <summary>
    /// AC-26 — two approvals at once with the same version: one succeeds, the loser gets 409 (the month is
    /// already approved). The test holds the month's row, so the first waits in its UPDATE and the second
    /// behind the first.
    ///
    /// <para><b>Red conditions (mutation).</b> Leave out the status and version check in the transaction:
    /// both answer 200, so "exactly one 200" fails.</para>
    /// </summary>
    [Fact]
    public async Task TwoApprovalsAtOnce_ExactlyOneSucceeds()
    {
        const string employeeId = "s152_mv_two_approvals";
        var month = await SentMonthAsync(employeeId);
        var first = Hr("s152_mv_two_first");
        var second = Hr("s152_mv_two_second");

        Task<HttpResponseMessage> one, two;
        await using (var row = await HoldRowAsync(month.PeriodId))
        {
            one = ActAsync(first, month.PeriodId, "approve", month.IfMatch);
            await WaitForBlockedAsync(row.Pid, 1, "the first approval waiting for the month's row", one);
            two = ActAsync(second, month.PeriodId, "approve", month.IfMatch);
            await WaitForBlockedAsync(row.Pid, 2, "the second approval waiting behind the first", one, two);
            await row.ReleaseAsync();
        }

        var statuses = new[] { (await one).StatusCode, (await two).StatusCode };
        Assert.Equal(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }, statuses.Order().ToArray());
        Assert.Equal(1L, await CountApprovalAuditAsync(month.PeriodId, "APPROVED"));
    }

    /// <summary>
    /// The refusals approve, reject and reopen give inside their transaction, each reached with an old version.
    /// The request passes its first checks and waits for a lock the test holds; the test's transaction makes the
    /// change that refuses it and commits. The payroll lock is
    /// <see cref="SentToPayroll_Reopen_WithAnOldVersion_Stays409PayrollLocked"/>, the unreadable clock time
    /// <see cref="MonthVersionGateTests.UnreadableTime_AndAnOldVersion_Answers422"/>.
    ///
    /// <para><b>Red conditions (mutation).</b> Judge the version, on the row as it stands, before the one
    /// refusal: 412 where its own answer is asserted.</para>
    /// </summary>
    [Theory]
    [InlineData("approve", "organisation")]
    [InlineData("reject", "organisation")]
    [InlineData("reopen", "organisation")]
    [InlineData("approve", "authority")]
    [InlineData("reject", "authority")]
    [InlineData("reopen", "authority")]
    [InlineData("approve", "sender")]
    [InlineData("reject", "sender")]
    [InlineData("approve", "status")]
    [InlineData("reject", "status")]
    [InlineData("reopen", "status")]
    [InlineData("reopen", "status-own")]
    public async Task RefusedInsideTheTransaction_WithAnOldVersion_KeepsItsAnswer(string action, string changed)
    {
        var employeeId = $"s152_mv_intx_{action}_{changed}";
        var actorId = employeeId + "_actor";
        var month = await SentMonthAsync(employeeId);
        if (changed == "authority")
            await SeedLeaderAsync(actorId, employeeId);
        var client = changed switch
        {
            "authority" => ClientForRole(actorId, StatsTidRoles.LocalLeader),
            "status-own" => EmployeeClient(employeeId),
            _ => Hr(actorId),
        };

        // The organisation must change between the scope check's read of it and the lock; the employee's own
        // reopen takes no organisation lock and waits for the month's row.
        await using var hold = changed switch
        {
            "organisation" => await HoldAsync("LOCK TABLE organizations IN ACCESS EXCLUSIVE MODE", employeeId),
            "status-own" => await HoldRowAsync(month.PeriodId),
            _ => await HoldAsync("SELECT pg_advisory_xact_lock(hashtext('reporting-org-' || @id))", Org),
        };
        var request = ActAsync(client, month.PeriodId, action, Stale);
        await WaitForBlockedAsync(hold.Pid, 1, $"the {action} waiting for the lock the test holds", request);
        switch (changed)
        {
            case "organisation":
                await hold.ExecuteAsync("UPDATE users SET primary_org_id = 'STY01', version = version + 1 WHERE user_id = @id", employeeId);
                break;
            case "authority":
                await hold.ExecuteAsync("DELETE FROM reporting_lines WHERE employee_id = @id", employeeId);
                break;
            case "sender":
                await hold.ExecuteAsync(
                    "UPDATE approval_periods SET employee_approved_by = employee_id || '_actor', version = version + 2 WHERE period_id = @id",
                    month.PeriodId);
                break;
            default:
                await hold.ExecuteAsync(
                    "UPDATE approval_periods SET status = 'DRAFT', version = version + 1 WHERE period_id = @id", month.PeriodId);
                break;
        }
        var before = await SnapshotAsync(month.PeriodId, employeeId, hold);
        await hold.ReleaseAsync();

        var refusedAs = changed is "authority" or "sender" ? HttpStatusCode.Forbidden : HttpStatusCode.Conflict;
        var body = await BodyAsync(await request, refusedAs);
        switch (changed)
        {
            case "organisation":
                Assert.Equal(OrgScopeValidator.OrganisationDriftReason, body.GetProperty("error").GetString());
                break;
            case "authority":
                Assert.Equal("Access denied", body.GetProperty("error").GetString());
                Assert.NotEqual(SenderReason, body.GetProperty("reason").GetString());
                break;
            case "sender":
                Assert.Equal(SenderReason, body.GetProperty("reason").GetString());
                break;
            default:
                Assert.Equal("Period status changed concurrently; refresh and retry.", body.GetProperty("error").GetString());
                break;
        }
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, employeeId));
    }

    /// <summary>A leader whose authority over the employee is one reporting line.</summary>
    private async Task SeedLeaderAsync(string leaderId, string employeeId)
    {
        await SeedEmployeeAsync(leaderId);
        await using (var conn = new NpgsqlConnection(Fx.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "INSERT INTO role_assignments (user_id, role_id, org_id, scope_type, assigned_by) " +
                "VALUES (@id, 'LOCAL_LEADER', 'STY02', 'ORG_ONLY', 'TEST')", conn);
            cmd.Parameters.AddWithValue("id", leaderId);
            await cmd.ExecuteNonQueryAsync();
        }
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
    }

    private Task AssertNoAuthorityAsync(Sent month, string employeeId, string action)
        => AssertForbiddenAsync(
            ClientForRole("s152_mv_noauth_leader", StatsTid.SharedKernel.Security.StatsTidRoles.LocalLeader),
            month, employeeId, action, reason: null);

    /// <summary>403 "Access denied", with the named reason (or, for a missing authority, one that is none of
    /// the other 403s), and nothing changed.</summary>
    private async Task AssertForbiddenAsync(
        HttpClient client, Sent month, string employeeId, string action, string? reason)
    {
        var before = await SnapshotAsync(month.PeriodId, employeeId);

        var rsp = await ActAsync(client, month.PeriodId, action, Stale);

        var body = await BodyAsync(rsp, HttpStatusCode.Forbidden);
        Assert.Equal("Access denied", body.GetProperty("error").GetString());
        var actualReason = body.GetProperty("reason").GetString();
        if (reason is not null)
            Assert.Equal(reason, actualReason);
        else
            Assert.DoesNotContain("segregation of duties", actualReason);
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, employeeId));
    }
}
