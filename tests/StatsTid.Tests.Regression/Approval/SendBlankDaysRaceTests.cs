using System.Data;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.Backend.Api.Services;
using StatsTid.Infrastructure.Outbox;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Outbox;
using Xunit;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S154 TASK-15405-T: blank days under concurrency and rollback (A-13, A-14, A-24). Every overlap is forced by a
/// held lock that the racing request is seen waiting on; every wait has a limit.
///
/// <para>GATE: these read <c>approval_periods.blank_weekdays</c> or post acknowledgements, so they join CI at CI-2.
/// Docker-gated.</para>
/// </summary>
[Trait("Category", "Docker")]
[Collection("SendConcurrency")]
public sealed class SendBlankDaysRaceTests : SendConcurrencyTestBase
{
    public SendBlankDaysRaceTests(SendConcurrencyFixture fx) : base(fx) { }

    private static readonly DateOnly[] Fridays =
        [new(2026, 3, 6), new(2026, 3, 13), new(2026, 3, 20), new(2026, 3, 27)];

    private static readonly string[] Ack = Fridays.Select(d => d.ToString("yyyy-MM-dd")).ToArray();

    /// <summary>March covered with absences except the four Fridays, which are blank.</summary>
    private async Task<string> SeedFourBlankFridaysAsync(string tag)
    {
        var emp = UniqueEmp(tag);
        await SeedEmployeeAsync(emp);
        await CoverMarchWithAbsencesAsync(emp);
        await ExecAsync("DELETE FROM absences_projection WHERE employee_id = @e AND date = ANY(@d)", ("e", emp), ("d", Fridays));
        return emp;
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string emp, Guid? periodId) =>
        periodId is null
            ? client.PostAsJsonAsync("/api/approval/send", new { employeeId = emp, year = 2026, month = 3, acknowledgedBlankDays = Ack })
            : client.PostAsJsonAsync($"/api/approval/{periodId}/employee-approve", new { acknowledgedBlankDays = Ack });

    /// <summary>
    /// A-13. A save that fills the blank 6 March and the send that acknowledged it queue on the employee's lock, in
    /// either order, on both routes. Save first: the send records the three remaining Fridays. Send first: the save
    /// is refused because the month is locked and the record holds four.
    /// <para><b>Gate.</b> A send that works out the blank days before taking the lock records 6 March although it was
    /// filled.</para>
    /// </summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [Trait("S154", "GATE")]
    public async Task SaveAndSend_NeverRecordAFilledDayAsBlank(bool byId, bool saveFirst)
    {
        var emp = await SeedFourBlankFridaysAsync("a13");
        Guid? periodId = byId ? await SeedApprovalRowAsync(emp, "DRAFT", MarchStart, MarchEnd) : null;
        var (classId, objId) = await AdvisoryKeyPartsAsync(emp);

        await using var blockerConn = Fx.Db.Create();
        await blockerConn.OpenAsync();
        await using var blockerTx = await blockerConn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await EmployeeConsumptionLock.AcquireAsync(blockerConn, blockerTx, emp);

        var sendClient = EmployeeClient(emp);
        var saveClient = EmployeeClient(emp);
        Func<Task<HttpResponseMessage>> send = () => PostAsync(sendClient, emp, periodId);
        Func<Task<HttpResponseMessage>> save = () => saveClient.PostAsJsonAsync($"/api/skema/{emp}/save", new
        {
            year = 2026, month = 3,
            entries = new[] { new { date = Fridays[0], projectCode = "DRIFT-01", hours = 7.4m } },
            workTime = new[] { new { date = Fridays[0], intervals = new[] { new { start = "09:00", end = "16:24" } } } },
        });

        var first = Task.Run(saveFirst ? save : send);
        await WaitForWaitersAsync(classId, objId, expected: 1);
        var second = Task.Run(saveFirst ? send : save);
        await WaitForWaitersAsync(classId, objId, expected: 2);
        await blockerTx.CommitAsync(); // FIFO: the first in the queue runs first

        var responses = await Task.WhenAll(first, second);
        var sendRsp = responses[saveFirst ? 1 : 0];
        var saveRsp = responses[saveFirst ? 0 : 1];

        Assert.True(sendRsp.StatusCode == HttpStatusCode.OK, $"send: {await BodyAsync(sendRsp)}");
        Assert.Equal(saveFirst ? HttpStatusCode.OK : HttpStatusCode.Conflict, saveRsp.StatusCode);
        var expected = saveFirst ? Fridays[1..] : Fridays;
        Assert.Equal(expected, await ReadColumnAsync((await FindPeriodIdAsync(emp, MarchStart, MarchEnd))!.Value));
        Assert.Equal(saveFirst ? 1L : 0L, await CountTimeEntryRowsAsync(emp, Fridays[0]));
    }

    /// <summary>
    /// A-24, the losing send. A legacy SUBMITTED March is approved by another transaction between the send's first
    /// check and its update: the test holds the row lock, sees the send waiting inside <c>UPDATE approval_periods</c>,
    /// approves with its own stored list and commits. The send answers 409; the approval and its list are kept; no
    /// event and no audit row.
    /// <para><b>Gate.</b> Mutation M33 (the update without its status condition) answers 200; M21 (the list written
    /// before the conditional update, outside the transaction) replaces the stored list.</para>
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("S154", "GATE")]
    public async Task SendThatLosesToAnApproval_409_WinnerAndItsListKept(bool byId)
    {
        var emp = await SeedFourBlankFridaysAsync("a24");
        var periodId = await SeedApprovalRowAsync(emp, "SUBMITTED", MarchStart, MarchEnd);

        await using var holder = Fx.Db.Create();
        await holder.OpenAsync();
        await using var tx = await holder.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await using (var lockCmd = new NpgsqlCommand("SELECT 1 FROM approval_periods WHERE period_id = @id FOR UPDATE", holder, tx))
        {
            lockCmd.Parameters.AddWithValue("id", periodId);
            await lockCmd.ExecuteScalarAsync();
        }

        var client = EmployeeClient(emp);
        var send = Task.Run(() => PostAsync(client, emp, byId ? periodId : null));
        await WaitForBlockedUpdateAsync(send);

        await using (var approve = new NpgsqlCommand(
            """
            UPDATE approval_periods SET status = 'APPROVED', approved_by = 'S154-BOSS', approved_at = NOW(),
                   blank_weekdays = ARRAY[DATE '2026-03-06'], version = version + 1
            WHERE period_id = @id
            """, holder, tx))
        {
            approve.Parameters.AddWithValue("id", periodId);
            Assert.Equal(1, await approve.ExecuteNonQueryAsync());
        }
        await tx.CommitAsync();

        var rsp = await send;

        Assert.True(rsp.StatusCode == HttpStatusCode.Conflict, $"expected 409, got {(int)rsp.StatusCode}: {await BodyAsync(rsp)}");
        Assert.Equal("APPROVED", (await ReadRowAsync(periodId))!.Value.Status);
        Assert.Equal(new[] { Fridays[0] }, await ReadColumnAsync(periodId));
        Assert.Equal(0L, await CountApprovalAuditAsync(periodId, "SUBMITTED"));
        Assert.Equal(0L, await CountOutboxAsync(SendStreamId(emp), "PeriodEmployeeApproved"));
        Assert.Equal(0L, await CountAuditProjectionByPeriodAsync(periodId));
    }

    /// <summary>
    /// A-14. The outbox throws as the last step of an acknowledged send: nothing remains, on both routes, and the
    /// column of an existing DRAFT row stays empty.
    /// <para><b>Gate.</b> Writing the list outside the send's transaction leaves it behind.</para>
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("S154", "GATE")]
    public async Task RolledBackSend_LeavesNoEventAuditOrStoredList(bool byId)
    {
        var emp = await SeedFourBlankFridaysAsync("a14");
        Guid? periodId = byId ? await SeedApprovalRowAsync(emp, "DRAFT", MarchStart, MarchEnd) : null;
        using var factory = Fx.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IOutboxEnqueue>();
            services.AddSingleton<IOutboxEnqueue>(new ForcedRollbackHarness.ThrowingOutboxEnqueue());
        }));
        using var client = ClientFor(factory, emp, StatsTidRoles.Employee, Org,
            new RoleScope(StatsTidRoles.Employee, Org, "ORG_ONLY"));

        var rsp = await PostAsync(client, emp, periodId);

        Assert.Equal(HttpStatusCode.InternalServerError, rsp.StatusCode);
        if (periodId is { } id)
        {
            Assert.Equal("DRAFT", (await ReadRowAsync(id))!.Value.Status);
            Assert.Empty(await ReadColumnAsync(id));
        }
        else
        {
            Assert.Equal(0L, await CountApprovalRowsAsync(emp));
        }
        Assert.Equal(0L, await CountApprovalAuditByActorAsync(emp));
        await ForcedRollbackHarness.AssertNoOutboxRowAsync(Fx.ConnectionString, SendStreamId(emp));
        await ForcedRollbackHarness.AssertNoEventRowAsync(Fx.ConnectionString, SendStreamId(emp));
        Assert.Equal(0L, await CountAuditProjectionByEmployeeAsync(emp));
    }

    // ── helpers ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Waits, at most 30 s, until a backend is blocked on a lock inside an <c>UPDATE approval_periods</c>.</summary>
    private async Task WaitForBlockedUpdateAsync(Task send)
    {
        var sw = Stopwatch.StartNew();
        while (await ScalarLongAsync(
                   """
                   SELECT COUNT(*) FROM pg_stat_activity
                   WHERE datname = current_database() AND pid <> pg_backend_pid() AND wait_event_type = 'Lock'
                     AND query ILIKE '%UPDATE approval_periods%'
                   """) == 0L)
        {
            Assert.False(send.IsCompleted, "the send finished without ever waiting on the held row");
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(30), "the send never waited inside UPDATE approval_periods");
            await Task.Delay(20);
        }
    }

    private async Task ExecAsync(string sql, params (string Name, object Value)[] ps) =>
        await StatsTid.Tests.Regression.Contracts.S120ContractAssert.ExecAsync(Fx.ConnectionString, sql, ps);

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
}
