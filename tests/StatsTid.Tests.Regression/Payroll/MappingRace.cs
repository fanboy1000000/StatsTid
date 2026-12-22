using System.Net;
using Npgsql;
using static StatsTid.Tests.Regression.Payroll.FlexRecordingWorld;
using static StatsTid.Tests.Regression.Payroll.WageCodeProofKit;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S152 / TASK-15221-T (AC-40) - a calculation is held at its first mapping read with a table lock, a second lock queues behind
/// that read, the holder lets go, and the second changes the code before the calculation can read again ("handover": PostgreSQL
/// serves lock requests in order). Every wait has a limit and fails loudly, so a request that never waits cannot pass by accident.
/// </summary>
internal static class MappingRace
{
    internal const string Changed = "SLS_0777";
    private static readonly DateOnly Jun = new(2026, 6, 1);
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20); // below the 30 s command timeout

    /// <summary>June with two worked days, exported while the mapping changes. Returns the person and the response body.</summary>
    internal static async Task<(Person Person, string Json)> RunAsync(FlexLedgerHostFixture fx, FlexRecordingWorld w)
    {
        // Boot both hosts first: their start-up reads the table too.
        var warm = await w.NewPersonAsync();
        await w.ApproveMonthAsync(warm, Jun);
        Ok(await w.ExportAsync(warm, Jun), "warm-up");

        var p = await w.NewPersonAsync();
        await w.ApproveMonthAsync(p, Jun);
        await w.SeedHoursAsync(p, new DateOnly(2026, 6, 2), 7.4m);
        await w.SeedHoursAsync(p, new DateOnly(2026, 6, 3), 7.4m);

        await using var first = fx.Db.Create();
        await first.OpenAsync();
        await using var firstTx = await first.BeginTransactionAsync();
        await LockAsync(first, firstTx);

        var export = w.ExportAsync(p, Jun);
        await WaitForWaiterAsync(fx, "AccessShareLock", export);

        await using var second = fx.Db.Create();
        await second.OpenAsync();
        await using var secondTx = await second.BeginTransactionAsync();
        var secondLock = LockAsync(second, secondTx);
        await WaitForWaiterAsync(fx, "AccessExclusiveLock", secondLock);

        await firstTx.CommitAsync(); // the first read goes first, then the second lock is granted
        await secondLock;
        await using (var cmd = new NpgsqlCommand(
            "UPDATE wage_type_mappings SET wage_type = @w WHERE time_type = 'NORMAL_HOURS' AND ok_version = 'OK26' " +
            "AND agreement_code = 'HK' AND position = '' AND effective_to IS NULL", second, secondTx))
        {
            cmd.Parameters.AddWithValue("w", Changed);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }
        await secondTx.CommitAsync();

        var response = await export;
        Assert.True(response.Status == HttpStatusCode.OK, $"export: {(int)response.Status}: {response.Json}");
        return (p, response.Json);
    }

    private static async Task LockAsync(NpgsqlConnection conn, NpgsqlTransaction tx)
    {
        await using var cmd = new NpgsqlCommand("LOCK TABLE wage_type_mappings IN ACCESS EXCLUSIVE MODE", conn, tx);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task WaitForWaiterAsync(FlexLedgerHostFixture fx, string mode, Task waiting)
    {
        var deadline = DateTime.UtcNow + Limit;
        while (DateTime.UtcNow < deadline)
        {
            var count = (long)(await ScalarAsync(fx,
                "SELECT COUNT(*) FROM pg_locks WHERE relation = 'wage_type_mappings'::regclass AND NOT granted AND mode = @m",
                ("m", mode)))!;
            if (count > 0)
                return;
            Assert.False(waiting.IsCompleted, $"the request finished without ever waiting for {mode}");
            await Task.Delay(50);
        }
        Assert.Fail($"no {mode} waiter on wage_type_mappings within {Limit}");
    }
}
