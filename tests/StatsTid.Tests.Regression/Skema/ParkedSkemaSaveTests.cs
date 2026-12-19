using System.Data;
using System.Net;
using Npgsql;
using Xunit;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S150 TASK-15004-T (R17, R19, R22; brief obligations 7 and 10; mutations M-47, M-13) - a configuration publish locks every
/// employee it covers, and a Skema save that is parked behind a publish reads the NEW configuration.
///
/// <para><b>Plain language.</b> A publish of a new agreement version holds one lock per covered employee until it commits
/// (that is how it re-counts each person's bookings without anyone saving in the middle). A person who saves in Skema
/// while a publish is open must wait for it and, once it commits, must be judged against the NEW norm, not the figure the
/// save read before it started to wait. These facts park a publish half way (it holds its locks and is stopped at the
/// agreement's own row lock, which the test holds), queue a save behind it, release the publish, and check what the save
/// stored. They also check which employees the publish locked.</para>
///
/// <para><b>How a publish is parked.</b> The test opens a transaction that locks the (AC, OK26) agreement rows
/// (<c>FOR UPDATE</c>) and then starts the publish: the publish takes the pay-inputs lock and the employee locks
/// first (the lock order), then waits for the agreement rows. The test observes in <c>pg_locks</c> that the publish backend
/// holds <c>(148, 1)</c> and is waiting, starts the save, observes the save waiting on the employee's key, and then commits
/// the row lock. Nothing here is timing: every wait is an observation of <c>pg_locks</c>.</para>
///
/// <para><b>The numbers</b> (ADR-032 D1, ADR-043 D2, R-5a-24; never from a run). A publish of 35 h a week from Monday 1 June
/// 2026 (the clock) makes the day 7.00 h from then. A save of 3.7 h vacation on Wednesday 10 June stores
/// 3.7 / 7.00 = <b>0.5286</b> under it (0.5000 under the old 7.40 h). A day holding 7.0 h of vacation and 0.2 h of newly
/// saved work: room = 7.00 - 0.2 = 6.8 < 7.0, refused by the day bound; under the old norm 7.40 - 0.2 = 7.2 &gt;= 7.0, accepted.</para>
///
/// <para><b>Mutations.</b> <b>M-47</b> (the Skema save's authoritative derivation, <c>ComputeAsync</c> at
/// <c>SkemaEndpoints.cs:2797</c>, goes back on the request path) turns red
/// <see cref="SkemaSave_ParkedBehindPublish_StoresUseUnderNewNorm"/>; the bound fact stays green under it (a save without
/// absences reads its day's room through the bound's own in-lock read). <b>15004-T/L-2</b> (the day-bound re-check's
/// in-lock read, <c>SkemaEndpoints.cs:2227</c>, goes back on the request path) turns red
/// <see cref="SkemaWorkOnlySave_ParkedBehindPublish_RefusedByDayBound"/> and not the use fact. <b>M-13</b> (the publish skips
/// the re-derivation; its employee-lock take is NOT touched) leaves both parked-save facts green: they depend on the lock
/// and on the save's in-lock read, not on the publish's re-derivation.</para>
///
/// Docker-gated: <b>CI-pending</b>. One container per fact.
/// </summary>
[Trait("Category", "Docker")]
public sealed class ParkedSkemaSaveTests : QuotaUseWriterTestBase
{
    private const string From = "2026-06-01";

    /// <summary>A publish stopped at the agreement rows, holding the pay-inputs lock and the covered employees' locks.</summary>
    private sealed class ParkedPublish : IAsyncDisposable
    {
        private readonly NpgsqlConnection _conn;
        private readonly NpgsqlTransaction _tx;
        private bool _released;

        public Task<HttpResponseMessage> Publish { get; }
        public int Pid { get; }

        public ParkedPublish(NpgsqlConnection conn, NpgsqlTransaction tx, Task<HttpResponseMessage> publish, int pid)
        {
            _conn = conn;
            _tx = tx;
            Publish = publish;
            Pid = pid;
        }

        public async Task ReleaseAsync()
        {
            if (_released) return;
            _released = true;
            await _tx.CommitAsync();
        }

        public async ValueTask DisposeAsync()
        {
            if (!_released)
            {
                _released = true;
                await _tx.RollbackAsync();
            }
            await _tx.DisposeAsync();
            await _conn.DisposeAsync();
        }
    }

    /// <summary>
    /// Locks the (AC, OK26) agreement rows, creates the 35 h draft, starts its publish dated 1 June and waits until PostgreSQL
    /// shows the publish backend holding <c>(148, 1)</c> while waiting on something (the rows): it has taken the employee
    /// locks and is parked. The draft is created BEFORE the rows are locked.
    /// </summary>
    private async Task<ParkedPublish> ParkPublishAsync(HttpClient admin, decimal weeklyNorm = 35m)
    {
        var (draftId, draftVersion) = await CreateDraftAsync(admin, "AC", weeklyNorm);
        var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await using (var lockRows = new NpgsqlCommand(
            "SELECT config_id FROM agreement_configs WHERE agreement_code = 'AC' AND ok_version = 'OK26' FOR UPDATE", conn, tx))
            await lockRows.ExecuteNonQueryAsync();

        var publish = PublishAsync(admin, draftId, draftVersion, From);
        var parked = await PollAsync(async () => (await PidsAsync(
            """
            SELECT pid FROM pg_locks
            WHERE locktype = 'advisory' AND classid = 148 AND objid = 1 AND objsubid = 2 AND granted
              AND pid IN (SELECT pid FROM pg_locks WHERE NOT granted)
            """)).Count > 0, () => publish.IsCompleted);
        Assert.True(parked, $"the publish was never observed parked at the agreement rows (request status: {publish.Status}).");
        var pid = Assert.Single(await PidsAsync(
            "SELECT pid FROM pg_locks WHERE locktype = 'advisory' AND classid = 148 AND objid = 1 AND objsubid = 2 AND granted"));
        return new ParkedPublish(conn, tx, publish, pid);
    }

    /// <summary>
    /// <b>N; mutation M-47's frozen red.</b> R19, brief obligation 7. A publish of 35 h from 1 June is parked holding the
    /// employee's lock; a Skema save of 3.7 h vacation on Wednesday 10 June is started, read its configuration before it
    /// queued (37 h), and waits on the employee's key. After the publish commits the save runs in its lock and stores
    /// <b>3.7 / 7.00 = 0.5286</b>, never the 0.5000 of the figure it saw before it queued; <c>used</c> is 0.5286. Both
    /// requests answer 200. <b>Red conditions:</b> M-47 (the in-lock authoritative read back on the request path, whose
    /// stretch cache holds the pre-wait 37 h) stores 0.5000.
    /// </summary>
    [Fact]
    public async Task SkemaSave_ParkedBehindPublish_StoresUseUnderNewNorm()
    {
        var emp = await SeedEmployeeAsync("AC", employmentStart: new DateOnly(2024, 1, 1));
        await using var parked = await ParkPublishAsync(Admin());

        var save = PostSaveAsync(EmployeeClient(emp, "AC"), emp, Save(absences: new[] { (Wed10, Vac, 3.7m) }));
        await WaitForWaitersAsync(emp, 1);
        Assert.False(save.IsCompleted, "the save finished while the publish still held the employee's lock.");

        await parked.ReleaseAsync();
        using var publishRsp = await parked.Publish;
        using var saveRsp = await save;

        await AssertStatusAsync(publishRsp, HttpStatusCode.OK, "the parked publish");
        await AssertStatusAsync(saveRsp, HttpStatusCode.OK, "the parked save");
        Assert.Equal(0.5286m, (await CurrentVacationAsync(emp)).Feriedage);
        Assert.Equal(0.5286m, await UsedAsync(emp, Vac));
    }

    /// <summary>
    /// <b>N; mutation 15004-T/L-2's red, brief obligation 7's second parked case.</b> The employee holds 7.0 h of vacation on
    /// Wednesday 10 June (booked at the 37 h norm: 7.0 &lt;= 7.40). A publish of 35 h from 1 June is parked, and a WORK-ONLY
    /// save (0.2 h of project work on that Wednesday) is queued behind it. The save's advisory check before the lock read the
    /// old norm (room 7.40 - 0.2 = 7.2 &gt;= 7.0: passes); after the publish commits the in-lock day-bound re-check reads
    /// 7.00 and refuses: <b>422</b>, kind <c>paid-absence-day-bound</c>, planned hours <b>7.00</b>, worked <b>0.2</b>
    /// (room 7.00 - 0.2 = 6.8 &lt; 7.0), and nothing is written (no project entry). <b>Red conditions:</b> 15004-T/L-2 (the
    /// bound's in-lock read on the request path) accepts the save with a 200; M-47 leaves this fact green.
    /// </summary>
    [Fact]
    public async Task SkemaWorkOnlySave_ParkedBehindPublish_RefusedByDayBound()
    {
        var emp = await SeedEmployeeAsync("AC", employmentStart: new DateOnly(2024, 1, 1));
        await SaveOkAsync(emp, Save(absences: new[] { (Wed10, Vac, 7.0m) }), "7.0 h vacation under the 37 h norm", EmployeeClient(emp, "AC"));
        await using var parked = await ParkPublishAsync(Admin());

        var save = PostSaveAsync(EmployeeClient(emp, "AC"), emp, Save(entries: new[] { (Wed10, "PRJ-1", 0.2m) }));
        await WaitForWaitersAsync(emp, 1);
        Assert.False(save.IsCompleted, "the save finished while the publish still held the employee's lock.");

        await parked.ReleaseAsync();
        using var publishRsp = await parked.Publish;
        using var saveRsp = await save;

        await AssertStatusAsync(publishRsp, HttpStatusCode.OK, "the parked publish");
        var body = await RefusalAsync(saveRsp, HttpStatusCode.UnprocessableEntity);
        Assert.Multiple(
            () => Assert.Equal("paid-absence-day-bound", body.GetProperty("kind").GetString()),
            () => Assert.Equal(7.00m, body.GetProperty("plannedHours").GetDecimal()),
            () => Assert.Equal(0.2m, body.GetProperty("workedHours").GetDecimal()));
        Assert.Empty(await EntriesAsync(emp));
    }

    /// <summary>
    /// <b>F (R17).</b> The publish waits for a covered employee WITHOUT any booking row: the employee holds nothing, the test
    /// holds the employee's lock, the publish of 35 h from 1 June covering every AC employee is started and observed waiting on
    /// that employee's key (after taking the pay-inputs lock), and answers 200 once the lock is released. A publish that
    /// locked only the employees with rows would complete without waiting (the Skema save never takes the pay-inputs lock,
    /// so "has rows" is not stable under it; coverage is). <b>Red conditions:</b> a publish that locks only employees with
    /// rows is never observed waiting: <c>WaitForWaitersAsync</c> times out.
    /// </summary>
    [Fact]
    public async Task Publish_WaitsForACoveredEmployeeWithoutRows()
    {
        var emp = await SeedEmployeeAsync("AC", employmentStart: new DateOnly(2024, 1, 1));
        var admin = Admin();
        var (draftId, draftVersion) = await CreateDraftAsync(admin, "AC", 35m);
        var (empConn, empTx) = await HoldEmployeeLockAsync(emp);
        try
        {
            var publish = PublishAsync(admin, draftId, draftVersion, From);

            await WaitForWaitersAsync(emp, 1);
            Assert.False(publish.IsCompleted, "the publish finished while the covered employee's lock was held.");

            await empTx.CommitAsync();
            using var rsp = await publish;
            await AssertStatusAsync(rsp, HttpStatusCode.OK, "the publish");
        }
        finally
        {
            await empTx.DisposeAsync();
            await empConn.DisposeAsync();
        }
    }

    /// <summary>
    /// <b>F (R22).</b> The set the publish locks contains every employee the worklist writer matches. Four employees: A (AC,
    /// STY01, a booking and June 2026 exported), B (AC, STY01, no booking, nothing exported), C (AC, STY02, a booking and June
    /// 2026 exported), D (HK, STY01, a booking and June exported: not covered by an AC version). With the 35 h publish dated
    /// 1 June parked, the publish backend's granted employee locks (read from <c>pg_locks</c>) include the keys of A, B and C
    /// and not D's. After the publish commits, every employee the worklist writer matched (those with an
    /// <c>EXPORTED_MONTH</c> row of the publish) has its key among them, and A is one of them. <b>Red conditions:</b> a locked
    /// set computed another way than the worklist's coverage read (one missing an employee of another organisation, or one
    /// without rows) misses a key.
    /// </summary>
    [Fact]
    public async Task LockedSet_ContainsEveryEmployeeTheWorklistWriterMatches()
    {
        var a = await SeedBookedAsync();
        var b = await SeedEmployeeAsync("AC", employmentStart: new DateOnly(2024, 1, 1));
        var c = await SeedEmployeeAsync("AC", org: "STY02", employmentStart: new DateOnly(2024, 1, 1));
        await SaveOkAsync(c, Save(absences: new[] { (Wed10, Vac, 3.7m) }), "C's booking", ClientFor(c, StatsTid.SharedKernel.Security.StatsTidRoles.Employee, "STY02", "AC"));
        var d = await SeedBookedAsync("HK");
        foreach (var exported in new[] { a, c, d })
            await ExecAsync(
                """
                INSERT INTO payroll_export_records (export_id, period_id, employee_id, year, month,
                                                    original_lines, current_effective_lines, content_hash)
                VALUES (gen_random_uuid(), NULL, @e, 2026, 6, '[]'::jsonb, '[]'::jsonb, @h)
                """, ("e", exported), ("h", "hash-" + exported));

        await using var parked = await ParkPublishAsync(Admin());
        var locked = await LockedKeysAsync(parked.Pid);
        await parked.ReleaseAsync();
        using var rsp = await parked.Publish;
        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the publish");

        var matched = new List<string>();
        foreach (var emp in new[] { a, b, c, d })
            if (await ScalarLongAsync(
                    "SELECT COUNT(*) FROM hr_backdate_worklist WHERE employee_id = @e AND kind = 'EXPORTED_MONTH'", ("e", emp)) > 0)
                matched.Add(emp);
        Assert.Contains(a, matched); // the premise: the worklist writer matched A
        Assert.DoesNotContain(d, matched); // an HK employee is not reached by an AC version
        var (keyA, keyB, keyC, keyD) = (await KeyOfAsync(a), await KeyOfAsync(b), await KeyOfAsync(c), await KeyOfAsync(d));
        Assert.Multiple(
            () => Assert.Contains(keyA, locked),
            () => Assert.Contains(keyB, locked), // no rows, still locked (R17)
            () => Assert.Contains(keyC, locked), // another organisation, still locked
            () => Assert.DoesNotContain(keyD, locked));
        foreach (var emp in matched)
            Assert.Contains(await KeyOfAsync(emp), locked);
    }

    private async Task<(long ClassId, long ObjId)> KeyOfAsync(string emp)
    {
        var k = await ScalarLongAsync("SELECT hashtext('employee-' || @id)::bigint", ("id", emp));
        var u = unchecked((ulong)k);
        return ((long)(u >> 32), (long)(u & 0xFFFFFFFFUL));
    }

    private async Task<HashSet<(long ClassId, long ObjId)>> LockedKeysAsync(int pid)
    {
        await using var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT classid::bigint, objid::bigint FROM pg_locks WHERE pid = @p AND locktype = 'advisory' AND objsubid = 1 AND granted", conn);
        cmd.Parameters.AddWithValue("p", pid);
        var keys = new HashSet<(long, long)>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            keys.Add((reader.GetInt64(0), reader.GetInt64(1)));
        return keys;
    }
}
