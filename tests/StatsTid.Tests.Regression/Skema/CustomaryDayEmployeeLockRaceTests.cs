using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S150 TASK-15051-T (R-5a-85, closed by TASK-15051's lock order; Block C) - an on-behalf Skema save by HR and an administrator's customs write
/// that lands the same NEW worklist row take turns; neither answers a deadlock.
///
/// <para><b>In plain language.</b> HR saves an employee's timesheet for them while, at the same moment, an administrator records a paid day
/// off that touches the same employee's settled holiday year. Both want to write the same line on HR's worklist ("this year needs a look"),
/// which does not exist yet. Before the customs write took the employee's lock, each could end up waiting for the other and PostgreSQL would
/// kill one with a deadlock error (<c>40P01</c>). Now both take the employee's lock first, so the second simply waits for the first.</para>
///
/// <para><b>The lock-order argument</b> (R-5a-85; TASK-15051's report). The on-behalf save takes the employee's advisory lock, then the employee's
/// <c>users</c> row <c>FOR UPDATE</c> (the drift guard), then upserts its worklist row. The customs write takes the pay-inputs lock (which the save never
/// takes), reads who it covers, takes the <c>employee-</c> lock of every covered employee in one statement, and only then the organisation's row, the
/// custom's row, the worklist inserts. Both therefore take the employee's lock before any lock the other needs, so whichever takes it second holds no
/// lock the first one wants and waits on one key only: there is no circular wait. The ordering of this fact is forced by observation, never by a sleep:
/// the test holds the employee's lock on a third connection, fires both requests, waits until <c>pg_locks</c> shows BOTH queued on that key, and only
/// then releases it.</para>
///
/// <para><b>Kind: F, by the lock-order observation only</b> (R-5a-151 item 3). The fact is red on the merge base <c>3f166866</c>; the deadlock
/// itself is <b>not reproduced</b>: no interleaving can be forced through HTTP that makes master's customs write (which took no employee lock) wait
/// at the right statement, so no assertion here fails on master <i>because of</i> a deadlock. What fails on master is the lock-order half: the customs
/// write is never observed waiting on the employee's key (it takes none), so only the HR save queues and <c>WaitForWaitersAsync</c> times out
/// after 30 s with "Only N advisory-lock waiter(s) ... expected 2". N is <b>0 or 1</b>, by a race between two 30 s clocks: the HR save does wait on the
/// held lock (a diagnostic run on the base saw one waiter from the start to the last poll, at 30.0 s), but the save's own command timeout is also 30 s
/// and started a moment before the poll's, so when it fires first the last poll finds no waiter at all. The first base run read "Only 0
/// advisory-lock waiter(s)", the diagnostic run "Only 1". Either text is the same failure. The class is Docker-gated: <b>CI-pending</b>.</para>
///
/// <para><b>Fixture.</b> <see cref="QuotaUseWriterTestBase"/> (Backend host at Monday 1 June 2026, the entitlement-validation stub behind the Skema
/// save): an HK employee of STY01 whose holiday year 2025 is settled <c>YEAR_END</c> (boundary 31 December 2026) with bookings already saved
/// (<see cref="QuotaUseWriterTestBase.SeedSettledWithPendingAsync"/>); the employee's existing worklist rows are deleted so the row both writes
/// want is NEW. The save is HR's, on behalf: a vacation of 7.40 h on Wednesday 11 March 2026. The custom is a whole-day paid day off given to all on
/// Thursday 12 March 2026, which lies in the settled year's window and on or before its boundary.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class CustomaryDayEmployeeLockRaceTests : QuotaUseWriterTestBase
{
    private static readonly DateOnly Wed11Mar = new(2026, 3, 11);

    /// <summary>
    /// <b>Kind F (CI), R-5a-85 (lock order observed, deadlock not reproduced).</b> Both requests are queued behind the employee's lock (observed: two waiters on the key); after the release
    /// both complete: the HR save answers <b>200</b>, the customs write <b>201</b>, neither a 500 and no body naming a deadlock; and the (VACATION, 2025)
    /// <c>SETTLED_YEAR</c> row exists exactly once, carrying the customs write's <c>CUSTOMARY_DAY_CHANGE</c> trigger and at least one trigger of the
    /// save (so both writes landed on the one row).
    /// <para><b>Red conditions.</b> A customs writer that took no employee lock is never observed waiting: the poll times out. A save and a write that
    /// raced into the row without the lock answer a 500 (PostgreSQL's <c>40P01</c> surfaces as an unhandled exception). Mutation <c>15051-T/L-9</c>
    /// (the customs writer takes no <c>employee-</c> lock) turns this red by that timeout, and so <c>QuotaUseWriterCensusTests.CustomaryDayCreate_Rederives</c>
    /// (its lock-order half); no other fact.</para>
    /// </summary>
    [Fact]
    public async Task OnBehalfSkemaSave_AndACustomsWriteLandingTheSameNewRow_BothComplete_NoDeadlock()
    {
        var emp = await SeedSettledWithPendingAsync();
        await ExecAsync("DELETE FROM hr_backdate_worklist WHERE employee_id = @e", ("e", emp));
        Assert.Equal(0L, await ScalarLongAsync("SELECT COUNT(*) FROM hr_backdate_worklist WHERE employee_id = @e", ("e", emp))); // premise: the row is NEW
        var hr = HrA();
        var admin = Admin();

        var (conn, tx) = await HoldEmployeeLockAsync(emp);
        Task<HttpResponseMessage> save, custom;
        try
        {
            save = Task.Run(() => PostSaveAsync(hr, emp, Save(absences: new[] { (Wed11Mar, Vac, 7.4m) }, year: 2026, month: 3)));
            custom = Task.Run(() => admin.PostAsJsonAsync("/api/config/STY01/customary-days", new
            {
                singleDate = "2026-03-12", kind = "PAID_DAY_OFF", part = "WHOLE_DAY", paidMode = "GIVEN_TO_ALL", validFrom = "2026-01-01",
            }));
            await WaitForWaitersAsync(emp, 2); // both are queued behind the holder: neither has taken any lock the other needs
            await tx.CommitAsync();
        }
        finally
        {
            await tx.DisposeAsync();
            await conn.DisposeAsync();
        }

        using var saveRsp = await save;
        using var customRsp = await custom;
        var saveBody = await saveRsp.Content.ReadAsStringAsync();
        var customBody = await customRsp.Content.ReadAsStringAsync();
        Assert.Multiple(
            () => Assert.True(saveRsp.StatusCode == HttpStatusCode.OK, $"the HR save should answer 200, got {(int)saveRsp.StatusCode}: {saveBody}"),
            () => Assert.True(customRsp.StatusCode == HttpStatusCode.Created, $"the customs write should answer 201, got {(int)customRsp.StatusCode}: {customBody}"),
            () => Assert.DoesNotContain("40P01", saveBody + customBody),
            () => Assert.DoesNotContain("deadlock", saveBody + customBody, StringComparison.OrdinalIgnoreCase));

        var rows = Convert.ToInt64(await ScalarAsync(
            "SELECT COUNT(*) FROM hr_backdate_worklist WHERE employee_id = @e AND kind = 'SETTLED_YEAR' AND entitlement_type = 'VACATION' AND entitlement_year = 2025", ("e", emp)));
        Assert.Equal(1L, rows);
        var triggers = JsonDocument.Parse((string)(await ScalarAsync(
            "SELECT triggers::text FROM hr_backdate_worklist WHERE employee_id = @e AND kind = 'SETTLED_YEAR' AND entitlement_type = 'VACATION' AND entitlement_year = 2025",
            ("e", emp)))!).RootElement.EnumerateArray().Select(t => t.GetProperty("kind").GetString()).ToList();
        Assert.Multiple(
            () => Assert.Contains("CUSTOMARY_DAY_CHANGE", triggers),
            () => Assert.Contains(triggers, k => k != "CUSTOMARY_DAY_CHANGE"));
    }
}
