using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Overtime;
using Xunit;
using ReportingLineModel = StatsTid.SharedKernel.Models.ReportingLine;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S155 / 15504-T (criteria B-1, B-2, B-3; contract K2). Whose month it is decides the reopening path, never
/// the role name: a person takes back their own sent month in every role, nobody takes back their own approved
/// month, and another person's month is reopened only by HR with access or the approver, never by the Employee
/// role.
///
/// <para>One table, one row per role and state. A RED row fails before 15504 (the server picks the path by
/// role name); a GUARD row passes before it. Every refused row also proves that nothing was written.</para>
///
/// <para>Roles: <c>employee</c>, <c>leader</c>, <c>hr</c> (HR with access to their own organisation),
/// <c>hrNoAccess</c> (HR whose scope is another organisation), <c>localAdmin</c>, <c>globalAdmin</c>. The
/// actor's id is the month's owner.</para>
/// </summary>
[Trait("Category", "Docker")]
[Collection("SendCommandMatrix")]
public sealed class ReopenOwnMonthTests : MonthVersionTestBase
{
    private const string DepartedReason = "A departed employee cannot act on their own record";
    private const string EmployeeStatusReason = "Employee can only reopen EMPLOYEE_APPROVED periods";
    private const string SelfApprovedReason = "self-reopen of an approved period is not permitted (segregation of duties)";
    private const string ConcurrentError = "Period status changed concurrently; refresh and retry.";

    private static readonly DateOnly EndedBeforeTheMonth = new(2026, 2, 28);

    public ReopenOwnMonthTests(SendCommandMatrixFixture fx) : base(fx) { }

    private HttpClient Own(string role, string id) => role switch
    {
        "employee" => EmployeeClient(id),
        "leader" => ClientForRole(id, StatsTidRoles.LocalLeader),
        "hr" => ClientForRole(id, StatsTidRoles.LocalHR),
        "hrNoAccess" => RoleClient(id, StatsTidRoles.LocalHR, Org,
            new RoleScope(StatsTidRoles.LocalHR, OtherOrg, "ORG_ONLY")),
        "localAdmin" => ClientForRole(id, StatsTidRoles.LocalAdmin),
        "globalAdmin" => GlobalAdminClient(id),
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
    };

    // ── B-1: the sent month is taken back ────────────────────────────────────────────────────────

    /// <summary><b>Red conditions.</b> Before 15504 a leader, and HR without access to their own organisation,
    /// are sent down the path for another person's month: "expected 200, got 403".</summary>
    [Theory]
    [Trait("S155", "RED")]
    [InlineData("leader")]
    [InlineData("hrNoAccess")]
    public Task OwnSentMonth_IsTakenBack(string role) => TakenBackAsync(role);

    /// <summary><b>Red conditions (mutation).</b> Refuse a role on its own month, or drop the audit row or the
    /// event from the own-month path: the status or a count fails.</summary>
    [Theory]
    [Trait("S155", "GUARD")]
    [InlineData("employee")]
    [InlineData("hr")]
    [InlineData("localAdmin")]
    [InlineData("globalAdmin")]
    public Task OwnSentMonth_IsTakenBack_Today(string role) => TakenBackAsync(role);

    private async Task TakenBackAsync(string role)
    {
        var id = $"s155_ro_back_{role}";
        var month = await SentMonthAsync(id);

        var rsp = await ActAsync(Own(role, id), month.PeriodId, "reopen", month.IfMatch);

        var body = await BodyAsync(rsp, HttpStatusCode.OK);
        Assert.Equal("DRAFT", body.GetProperty("status").GetString());
        Assert.Equal(month.Version!.Value + 1, body.GetProperty("version").GetInt64());
        Assert.Equal("DRAFT", (await ReadRowAsync(month.PeriodId))!.Status);
        Assert.Equal(1L, await CountApprovalAuditAsync(month.PeriodId, "REOPENED"));
        Assert.Equal(id, await ReadActorOfReopenAsync(month.PeriodId));
        Assert.Equal(1L, await CountOutboxAsync(StreamId(id), "PeriodReopened"));
        Assert.Equal(1L, await ScalarLongAsync(
            "SELECT COUNT(*) FROM audit_projection WHERE event_type = 'PeriodReopened' AND target_resource_id = @id",
            ("id", month.PeriodId.ToString())));
    }

    private async Task<string?> ReadActorOfReopenAsync(Guid periodId)
    {
        await using var conn = new Npgsql.NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new Npgsql.NpgsqlCommand(
            "SELECT actor_id FROM approval_audit WHERE period_id = @id AND action = 'REOPENED'", conn);
        cmd.Parameters.AddWithValue("id", periodId);
        return await cmd.ExecuteScalarAsync() as string;
    }

    // ── B-2: the version header and the unknown month ────────────────────────────────────────────

    /// <summary><b>Red conditions (mutation).</b> Read the period before requiring the header, or drop the
    /// header requirement on the own-month path: the answer is not 428.</summary>
    [Theory]
    [Trait("S155", "GUARD")]
    [InlineData("employee")]
    [InlineData("leader")]
    [InlineData("hr")]
    [InlineData("hrNoAccess")]
    [InlineData("localAdmin")]
    [InlineData("globalAdmin")]
    public async Task OwnMonth_NoVersionHeader_Is428(string role)
    {
        var id = $"s155_ro_428_{role}";
        var month = await SentMonthAsync(id);
        var before = await SnapshotAsync(month.PeriodId, id);

        var rsp = await ActAsync(Own(role, id), month.PeriodId, "reopen", ifMatch: null);

        await BodyAsync(rsp, (HttpStatusCode)428);
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, id));
    }

    /// <summary><b>Red conditions (mutation).</b> Answer 403 or 409 before looking the month up: not 404.</summary>
    [Theory]
    [Trait("S155", "GUARD")]
    [InlineData("employee")]
    [InlineData("leader")]
    [InlineData("hr")]
    [InlineData("hrNoAccess")]
    [InlineData("localAdmin")]
    [InlineData("globalAdmin")]
    public async Task UnknownMonth_Is404(string role)
    {
        var rsp = await ActAsync(Own(role, $"s155_ro_404_{role}"), Guid.NewGuid(), "reopen", Stale);

        await BodyAsync(rsp, HttpStatusCode.NotFound);
    }

    // ── B-2: an old version ──────────────────────────────────────────────────────────────────────

    /// <summary><b>Red conditions.</b> Before 15504: "expected 412, got 403".</summary>
    [Theory]
    [Trait("S155", "RED")]
    [InlineData("leader")]
    [InlineData("hrNoAccess")]
    public Task OwnSentMonth_OldVersion_Is412(string role) => OldVersionAsync(role);

    /// <summary><b>Red conditions (mutation).</b> Drop the version check on the own-month path: 200.</summary>
    [Theory]
    [Trait("S155", "GUARD")]
    [InlineData("employee")]
    [InlineData("hr")]
    [InlineData("localAdmin")]
    [InlineData("globalAdmin")]
    public Task OwnSentMonth_OldVersion_Is412_Today(string role) => OldVersionAsync(role);

    private async Task OldVersionAsync(string role)
    {
        var id = $"s155_ro_412_{role}";
        var month = await SentMonthAsync(id);
        var before = await SnapshotAsync(month.PeriodId, id);

        var rsp = await ActAsync(Own(role, id), month.PeriodId, "reopen", Stale);

        await BodyAsync(rsp, HttpStatusCode.PreconditionFailed);
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, id));
    }

    // ── B-2: the own approved month ──────────────────────────────────────────────────────────────

    /// <summary>One's own approved month is refused, sent to payroll or not (rulings step4-c2 4: this answer
    /// comes before the payroll lock). Each role keeps its sentence.
    /// <para><b>Red conditions (mutation).</b> Let the own-month path reopen from APPROVED: 200. Judge the
    /// payroll lock first: 409 on the exported rows.</para></summary>
    [Theory]
    [Trait("S155", "GUARD")]
    [InlineData("employee", false)]
    [InlineData("leader", false)]
    [InlineData("hr", false)]
    [InlineData("hrNoAccess", false)]
    [InlineData("localAdmin", false)]
    [InlineData("globalAdmin", false)]
    [InlineData("employee", true)]
    [InlineData("leader", true)]
    [InlineData("hr", true)]
    [InlineData("hrNoAccess", true)]
    [InlineData("localAdmin", true)]
    [InlineData("globalAdmin", true)]
    public async Task OwnApprovedMonth_Is403(string role, bool sentToPayroll)
    {
        var id = $"s155_ro_appr_{role}_{sentToPayroll}";
        var month = await ApprovedMonthAsync(id);
        if (sentToPayroll)
            await InsertExportRecordAsync(month.PeriodId, id);
        var before = await SnapshotAsync(month.PeriodId, id);

        var rsp = await ActAsync(Own(role, id), month.PeriodId, "reopen", month.IfMatch);

        var body = await BodyAsync(rsp, HttpStatusCode.Forbidden);
        Assert.Equal(
            role == "employee" ? EmployeeStatusReason : SelfApprovedReason,
            body.GetProperty("reason").GetString());
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, id));
    }

    // ── B-2: sent to payroll ─────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The payroll record is put straight into the database beside a month that is still EMPLOYEE_APPROVED.
    /// REAL USE DOES NOT REACH THIS STATE (only an approved month is sent to payroll); it is constructed to
    /// show that the lock is also read on one's own month.
    /// <para><b>Red conditions.</b> Before 15504: "expected 409, got 403".</para>
    /// </summary>
    [Theory]
    [Trait("S155", "RED")]
    [InlineData("leader")]
    [InlineData("hrNoAccess")]
    public Task OwnSentMonth_WithAPayrollRecord_Is409(string role) => PayrollLockedAsync(role);

    /// <summary>Same constructed state as above; real use does not reach it.
    /// <para><b>Red conditions (mutation).</b> Leave the payroll lock out on the own-month path: 200.</para></summary>
    [Theory]
    [Trait("S155", "GUARD")]
    [InlineData("employee")]
    [InlineData("hr")]
    [InlineData("localAdmin")]
    [InlineData("globalAdmin")]
    public Task OwnSentMonth_WithAPayrollRecord_Is409_Today(string role) => PayrollLockedAsync(role);

    private async Task PayrollLockedAsync(string role)
    {
        var id = $"s155_ro_pay_{role}";
        var month = await SentMonthAsync(id);
        await InsertExportRecordAsync(month.PeriodId, id);
        var before = await SnapshotAsync(month.PeriodId, id);

        var rsp = await ActAsync(Own(role, id), month.PeriodId, "reopen", month.IfMatch);

        var body = await BodyAsync(rsp, HttpStatusCode.Conflict);
        Assert.Equal("payroll-locked", body.GetProperty("kind").GetString());
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, id));
    }

    // ── B-2: another wrong status ────────────────────────────────────────────────────────────────

    /// <summary><b>Red conditions.</b> Before 15504: "expected 409, got 403".</summary>
    [Theory]
    [Trait("S155", "RED")]
    [InlineData("leader")]
    [InlineData("hrNoAccess")]
    public Task OwnDraftMonth_IsRefused_ByStatus(string role) => WrongStatusAsync(role);

    /// <summary><b>Red conditions (mutation).</b> Give every role the Employee role's 403, or the Employee
    /// role the 409: the status or sentence fails.</summary>
    [Theory]
    [Trait("S155", "GUARD")]
    [InlineData("employee")]
    [InlineData("hr")]
    [InlineData("localAdmin")]
    [InlineData("globalAdmin")]
    public Task OwnDraftMonth_IsRefused_ByStatus_Today(string role) => WrongStatusAsync(role);

    private async Task WrongStatusAsync(string role)
    {
        var id = $"s155_ro_draft_{role}";
        var month = await DraftMonthAsync(id);
        var before = await SnapshotAsync(month.PeriodId, id);

        var rsp = await ActAsync(Own(role, id), month.PeriodId, "reopen", month.IfMatch);

        if (role == "employee")
        {
            var body = await BodyAsync(rsp, HttpStatusCode.Forbidden);
            Assert.Equal(EmployeeStatusReason, body.GetProperty("reason").GetString());
        }
        else
        {
            var body = await BodyAsync(rsp, HttpStatusCode.Conflict);
            Assert.Equal(
                "Cannot reopen period with status DRAFT. Only EMPLOYEE_APPROVED or APPROVED periods can be reopened.",
                body.GetProperty("error").GetString());
        }

        Assert.Equal(before, await SnapshotAsync(month.PeriodId, id));
    }

    // ── B-2: approved in between ─────────────────────────────────────────────────────────────────

    /// <summary><b>Red conditions.</b> Before 15504: the leader and HR without access never reach the row
    /// ("A request answered 403 instead of waiting"); HR with access and the administrators may update from
    /// APPROVED and are stopped only by the version: "expected 409, got 412".</summary>
    [Theory]
    [Trait("S155", "RED")]
    [InlineData("leader")]
    [InlineData("hrNoAccess")]
    [InlineData("hr")]
    [InlineData("localAdmin")]
    [InlineData("globalAdmin")]
    public Task ApprovedWhileReopening_Is409_AndTheApprovalStands(string role) => ApprovedInBetweenAsync(role);

    /// <summary><b>Red conditions (mutation).</b> Let the own-month update run from APPROVED as well: 412.</summary>
    [Theory]
    [Trait("S155", "GUARD")]
    [InlineData("employee")]
    public Task ApprovedWhileReopening_Is409_AndTheApprovalStands_Today(string role) => ApprovedInBetweenAsync(role);

    private async Task ApprovedInBetweenAsync(string role)
    {
        var id = $"s155_ro_race_{role}";
        var month = await SentMonthAsync(id);
        var client = Own(role, id);

        await using var blocker = await HoldRowAsync(month.PeriodId);
        var reopening = ActAsync(client, month.PeriodId, "reopen", month.IfMatch);
        await WaitForBlockedAsync(blocker.Pid, 1, "the reopening to wait for the month's row", reopening);
        await blocker.ExecuteAsync(
            "UPDATE approval_periods SET status = 'APPROVED', version = version + 1, approved_at = NOW(), " +
            "approved_by = 's155_ro_race_boss' WHERE period_id = @id", month.PeriodId);
        var approved = await SnapshotAsync(month.PeriodId, id, blocker);
        await blocker.ReleaseAsync();

        var body = await BodyAsync(await reopening, HttpStatusCode.Conflict);
        Assert.Equal(ConcurrentError, body.GetProperty("error").GetString());
        Assert.Equal("APPROVED", (await ReadRowAsync(month.PeriodId))!.Status);
        Assert.Equal(approved, await SnapshotAsync(month.PeriodId, id));
    }

    // ── B-2, B-3: an export that lands while the reopening waits ─────────────────────────────────

    /// <summary>The month goes to payroll while the reopening waits for the month's row: the test holds the row,
    /// as the export does, writes the payroll record in that transaction and commits. The reopening must take
    /// the row lock BEFORE it looks for the record. One's own month stays EMPLOYEE_APPROVED beside the record,
    /// which real use does not reach.
    /// <para><b>Red conditions (mutation M17b).</b> Remove the explicit <c>SELECT ... FOR UPDATE</c> before the
    /// payroll read: the record is looked for while still uncommitted, the reopening then waits at the update
    /// and succeeds: "expected 409, got 200".</para></summary>
    [Theory]
    [Trait("S155", "GUARD")]
    [InlineData("own", "employee")]
    [InlineData("another", "approver")]
    [InlineData("another", "hr")]
    public Task ExportedWhileReopening_Is409PayrollLocked(string path, string who)
        => ExportedWhileReopeningAsync(path, who);

    /// <summary>The same on a leader's own month (real use does not reach the state, as above).
    /// <para><b>Red conditions.</b> Before 15504 the leader never reaches the row: "A request answered 403
    /// instead of waiting". Under M17b: "expected 409, got 200".</para></summary>
    [Fact]
    [Trait("S155", "RED")]
    public Task Leader_ExportedWhileReopeningOwnMonth_Is409PayrollLocked()
        => ExportedWhileReopeningAsync("own", "leader");

    private async Task ExportedWhileReopeningAsync(string path, string who)
    {
        string id;
        Sent month;
        HttpClient client;
        if (path == "own")
        {
            id = $"s155_ro_exprace_{who}";
            month = await SentMonthAsync(id);
            client = Own(who, id);
        }
        else
        {
            (id, month, client) = await AnothersApprovedMonthAsync("exprace", who);
        }

        await using var blocker = await HoldRowAsync(month.PeriodId);
        var reopening = ActAsync(client, month.PeriodId, "reopen", month.IfMatch);
        await WaitForBlockedAsync(blocker.Pid, 1, "the reopening to wait for the month's row", reopening);
        await blocker.ExecuteAsync(
            """
            INSERT INTO payroll_export_records
                (export_id, period_id, employee_id, year, month, exported_at,
                 original_lines, current_effective_lines, content_hash, source)
            SELECT gen_random_uuid(), period_id, employee_id,
                   EXTRACT(YEAR FROM period_start)::int, EXTRACT(MONTH FROM period_start)::int, NOW(),
                   '[]'::jsonb, '[]'::jsonb, 'test-hash', 'CALCULATE_AND_EXPORT'
            FROM approval_periods WHERE period_id = @id
            """, month.PeriodId);
        var exported = await SnapshotAsync(month.PeriodId, id, blocker);
        await blocker.ReleaseAsync();

        var body = await BodyAsync(await reopening, HttpStatusCode.Conflict);
        Assert.Equal("payroll-locked", body.GetProperty("kind").GetString());
        Assert.Equal(exported, await SnapshotAsync(month.PeriodId, id));
    }

    // ── The warnings of two refusals ─────────────────────────────────────────────────────────────

    /// <summary>One's own approved month in an elevated role leaves exactly one warning, naming the actor (who
    /// is the person) and the month.
    /// <para><b>Red conditions (mutation).</b> Delete the <c>LogWarning</c> of the self-reopen refusal: no
    /// warning. Log it twice: two.</para></summary>
    [Theory]
    [Trait("S155", "GUARD")]
    [InlineData("leader")]
    [InlineData("hr")]
    [InlineData("hrNoAccess")]
    [InlineData("localAdmin")]
    [InlineData("globalAdmin")]
    public async Task OwnApprovedMonth_ElevatedRole_LogsOneWarning(string role)
    {
        var id = $"s155_ro_warn_{role}";
        var month = await ApprovedMonthAsync(id);

        var warning = Assert.Single(await WarningsOfRefusedReopenAsync(Own(role, id), id, month));

        Assert.Contains(id, warning);
        Assert.Contains(month.PeriodId.ToString(), warning);
    }

    /// <summary>The Employee role on another person's month leaves exactly one warning, naming the actor and
    /// the person.
    /// <para><b>Red conditions (mutation).</b> Delete the <c>LogWarning</c> of that refusal: no warning.</para></summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task EmployeeRole_OnAnothersMonth_LogsOneWarning()
    {
        // Neither id contains the other, so each assertion can fail alone.
        const string person = "s155_ro_warnother_person";
        const string actor = "s155_ro_warnother_caller";
        var month = await SentMonthAsync(person);

        var warning = Assert.Single(await WarningsOfRefusedReopenAsync(EmployeeClient(actor), actor, month));

        Assert.Contains(actor, warning);
        Assert.Contains(person, warning);
    }

    /// <summary>Sends the reopening, asserts 403, and returns the warnings (and errors) naming the actor, from
    /// a host with the log captured.</summary>
    private async Task<List<string>> WarningsOfRefusedReopenAsync(HttpClient asActor, string actorId, Sent month)
    {
        var log = new OvertimeSelfDecisionFixture.CapturingLogProvider();
        await using var host = Fx.Factory.WithWebHostBuilder(
            b => b.ConfigureLogging(l => l.AddProvider(log)));
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = asActor.DefaultRequestHeaders.Authorization;

        await BodyAsync(await ActAsync(client, month.PeriodId, "reopen", month.IfMatch), HttpStatusCode.Forbidden);

        return log.Snapshot()
            .Where(r => r.Level >= LogLevel.Warning && r.Message.Contains(actorId, StringComparison.Ordinal))
            .Select(r => r.Message)
            .ToList();
    }

    // ── B-2: a departed or switched-off person ───────────────────────────────────────────────────

    /// <summary>A switched-off person, whose employment ended before the month (so that the employed-month
    /// bound would answer 422 if it were reached first), gets the departed sentence on a sent month.
    /// <para><b>Red conditions (mutation).</b> Ask the active-only access validator before the departed check:
    /// the leader's and HR's rows answer "Target employee not found". Run the employed-month bound first:
    /// 422.</para></summary>
    [Theory]
    [Trait("S155", "GUARD")]
    [InlineData("employee")]
    [InlineData("leader")]
    [InlineData("hr")]
    [InlineData("hrNoAccess")]
    [InlineData("localAdmin")]
    [InlineData("globalAdmin")]
    public Task SwitchedOff_OwnSentMonth_IsTheDepartedSentence(string role)
        => DepartedAsync($"s155_ro_off_sent_{role}", role, approved: false, switchedOff: true);

    /// <summary><b>Red conditions.</b> Before 15504 every role but Employee is refused by the segregation rule
    /// first: the reason is "self-reopen of an approved period is not permitted (segregation of duties)".</summary>
    [Theory]
    [Trait("S155", "RED")]
    [InlineData("leader")]
    [InlineData("hr")]
    [InlineData("hrNoAccess")]
    [InlineData("localAdmin")]
    [InlineData("globalAdmin")]
    public Task SwitchedOff_OwnApprovedMonth_IsTheDepartedSentence(string role)
        => DepartedAsync($"s155_ro_off_appr_{role}", role, approved: true, switchedOff: true);

    /// <summary><b>Red conditions (mutation).</b> Judge the status before the departed check: the reason is the
    /// Employee role's status sentence.</summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public Task SwitchedOff_Employee_OwnApprovedMonth_IsTheDepartedSentence()
        => DepartedAsync("s155_ro_off_appr_employee", "employee", approved: true, switchedOff: true);

    /// <summary>Departed by date and not yet switched off.
    /// <para><b>Red conditions (mutation).</b> Look only at <c>is_active</c>: 200.</para></summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public Task DepartedByDate_Leader_OwnSentMonth_IsTheDepartedSentence()
        => DepartedAsync("s155_ro_gone_sent_leader", "leader", approved: false, switchedOff: false);

    /// <summary><b>Red conditions.</b> Before 15504 the reason is the self-reopen sentence.</summary>
    [Fact]
    [Trait("S155", "RED")]
    public Task DepartedByDate_Leader_OwnApprovedMonth_IsTheDepartedSentence()
        => DepartedAsync("s155_ro_gone_appr_leader", "leader", approved: true, switchedOff: false);

    private async Task DepartedAsync(string id, string role, bool approved, bool switchedOff)
    {
        var month = approved ? await ApprovedMonthAsync(id) : await SentMonthAsync(id);
        await SetEmploymentWindowAsync(id, start: null, end: EndedBeforeTheMonth);
        if (switchedOff)
            await DeactivateEmployeeAsync(id);
        var before = await SnapshotAsync(month.PeriodId, id);

        var rsp = await ActAsync(Own(role, id), month.PeriodId, "reopen", month.IfMatch);

        var body = await BodyAsync(rsp, HttpStatusCode.Forbidden);
        Assert.Equal(DepartedReason, body.GetProperty("reason").GetString());
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, id));
    }

    // ── B-3: another person's month ──────────────────────────────────────────────────────────────

    /// <summary>A person acting with the Employee role is refused also when the reporting lines name them as the
    /// approver. The control is the same person with the leader role, who can reopen the month: the line is
    /// effective, so the refusal is the role's. (The reporting-line predicate itself wants a leader role
    /// assignment in the database; the acting role is the token's.)
    /// <para><b>Red conditions (mutation).</b> Send the Employee role down the leader path for another's month:
    /// the approver edge admits it, 200.</para></summary>
    [Theory]
    [Trait("S155", "GUARD")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EmployeeRole_RecordedAsApprover_IsRefused(bool approved)
    {
        var id = $"s155_ro_emprole_{approved}";
        var approver = id + "_appr";
        var month = approved ? await ApprovedMonthAsync(id) : await SentMonthAsync(id);
        await AssignApproverAsync(id, approver);
        var before = await SnapshotAsync(month.PeriodId, id);

        var rsp = await ActAsync(EmployeeClient(approver), month.PeriodId, "reopen", month.IfMatch);

        await BodyAsync(rsp, HttpStatusCode.Forbidden);
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, id));
        await OkAsync(await ActAsync(
            ClientForRole(approver, StatsTidRoles.LocalLeader), month.PeriodId, "reopen", month.IfMatch));
    }

    /// <summary><b>Red conditions (mutation).</b> Allow only EMPLOYEE_APPROVED on another's month, or drop the
    /// approver edge: 409 or 403.</summary>
    [Theory]
    [Trait("S155", "GUARD")]
    [InlineData("approver")]
    [InlineData("hr")]
    public async Task AnothersApprovedMonth_IsReopened(string who)
    {
        var (id, month, client) = await AnothersApprovedMonthAsync("ok", who);

        var body = await BodyAsync(
            await ActAsync(client, month.PeriodId, "reopen", month.IfMatch), HttpStatusCode.OK);

        Assert.Equal("DRAFT", body.GetProperty("status").GetString());
        Assert.Equal("DRAFT", (await ReadRowAsync(month.PeriodId))!.Status);
        Assert.Equal(1L, await CountOutboxAsync(StreamId(id), "PeriodReopened"));
    }

    /// <summary><b>Red conditions (mutation).</b> Drop the header requirement, the version check or the payroll
    /// lock on another's month: 200.</summary>
    [Theory]
    [Trait("S155", "GUARD")]
    [InlineData("approver", "noVersion")]
    [InlineData("hr", "noVersion")]
    [InlineData("approver", "oldVersion")]
    [InlineData("hr", "oldVersion")]
    [InlineData("approver", "payroll")]
    [InlineData("hr", "payroll")]
    public async Task AnothersApprovedMonth_IsRefused(string who, string why)
    {
        var (id, month, client) = await AnothersApprovedMonthAsync(why, who);
        if (why == "payroll")
            await InsertExportRecordAsync(month.PeriodId, id);
        var before = await SnapshotAsync(month.PeriodId, id);

        var rsp = await ActAsync(client, month.PeriodId, "reopen", why switch
        {
            "noVersion" => null,
            "oldVersion" => Stale,
            _ => month.IfMatch,
        });

        var body = await BodyAsync(rsp, why switch
        {
            "noVersion" => (HttpStatusCode)428,
            "oldVersion" => HttpStatusCode.PreconditionFailed,
            _ => HttpStatusCode.Conflict,
        });
        if (why == "payroll")
            Assert.Equal("payroll-locked", body.GetProperty("kind").GetString());
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, id));
    }

    private async Task<(string Id, Sent Month, HttpClient Client)> AnothersApprovedMonthAsync(string tag, string who)
    {
        var id = $"s155_ro_other_{tag}_{who}";
        var month = await ApprovedMonthAsync(id);
        if (who == "hr")
            return (id, month, Hr(id + "_hr"));

        var approver = id + "_appr";
        await AssignApproverAsync(id, approver);
        return (id, month, ClientForRole(approver, StatsTidRoles.LocalLeader));
    }

    private async Task AssignApproverAsync(string employeeId, string approverId)
    {
        await SeedEmployeeAsync(approverId);
        await new ReportingLineRepository(Fx.Db).AssignAsync(null, new ReportingLineModel
        {
            ReportingLineId = Guid.Empty,
            EmployeeId = employeeId,
            ManagerId = approverId,
            OrganisationId = Org,
            Relationship = "PRIMARY",
            EffectiveFrom = new DateOnly(2026, 1, 1),
            Source = "MANUAL",
            Version = 0,
            CreatedBy = "TEST",
        });
        await using var conn = new Npgsql.NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new Npgsql.NpgsqlCommand(
            """
            INSERT INTO role_assignments (user_id, role_id, org_id, scope_type, assigned_by)
            VALUES (@id, 'LOCAL_LEADER', 'STY02', 'ORG_ONLY', 'TEST')
            """, conn);
        cmd.Parameters.AddWithValue("id", approverId);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }
}
