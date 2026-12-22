using Npgsql;

namespace StatsTid.Tests.Regression.TestSupport;

/// <summary>
/// S152 - pauses a request at the moment it reaches one table. A transaction on a connection of its own
/// takes <c>ACCESS EXCLUSIVE</c> on the table, the test waits until <c>pg_locks</c> shows a request waiting
/// for that relation, writes its change in the SAME transaction and commits; the request then goes on with
/// the change in place. No hook in the product and no sleep that decides an outcome: every wait is on a
/// condition PostgreSQL reports, has a time limit well below the 30 seconds a database command waits, and
/// fails naming what it was waiting for. Sessions of this helper are marked by application name, so
/// "a waiting request" never means one of the test's own blockers.
/// </summary>
public sealed class TableLockPause : IAsyncDisposable
{
    private const string Marker = "s152-blocker";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private readonly string _connectionString;
    private readonly NpgsqlConnection _conn;
    private readonly NpgsqlTransaction _tx;
    private Task _lockTaken = Task.CompletedTask;

    private TableLockPause(string connectionString, NpgsqlConnection conn, NpgsqlTransaction tx, string table)
    {
        _connectionString = connectionString;
        _conn = conn;
        _tx = tx;
        Table = table;
    }

    public string Table { get; }

    /// <summary>Takes the lock now (nothing else may hold the table).</summary>
    public static async Task<TableLockPause> HoldAsync(string connectionString, string table)
    {
        var pause = await OpenAsync(connectionString, table);
        pause._lockTaken = pause.LockAsync();
        await pause._lockTaken.WaitAsync(Limit);
        return pause;
    }

    /// <summary>"Handover": asks for the lock while another blocker still holds the table, and returns once
    /// PostgreSQL shows this request queued. PostgreSQL serves lock requests in order, so this blocker gets
    /// the table after whoever is already waiting and before that session can come back to it.</summary>
    public static async Task<TableLockPause> QueueAsync(string connectionString, string table)
    {
        var pause = await OpenAsync(connectionString, table);
        var pid = pause._conn.ProcessID;
        pause._lockTaken = pause.LockAsync();
        await PollAsync(
            connectionString,
            "SELECT count(*) FROM pg_locks WHERE locktype = 'relation' AND NOT granted " +
            $"AND relation = '{table}'::regclass AND pid = {pid}",
            $"the second blocker to queue for {table}",
            pause._lockTaken);
        return pause;
    }

    /// <summary>Waits until a session that is not a blocker waits for the table. Fails if
    /// <paramref name="request"/> answers first: it never asked for the table, so nothing was proved.</summary>
    public async Task WaitForRequestAsync(Task<HttpResponseMessage> request)
    {
        await _lockTaken.WaitAsync(Limit); // a queued blocker must have the table before it can stop anyone
        await PollAsync(
            _connectionString,
            "SELECT count(*) FROM pg_locks l JOIN pg_stat_activity a ON a.pid = l.pid " +
            "WHERE l.locktype = 'relation' AND NOT l.granted " +
            $"AND l.relation = '{Table}'::regclass AND a.application_name <> '{Marker}'",
            $"the request to wait for a lock on {Table}",
            request);
    }

    public async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        // CA2100-justified (QUAL-073 ratchet): the SQL text is written in the tests; values go in as parameters.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, _conn, _tx);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        await cmd.ExecuteNonQueryAsync();
    }

    public Task CommitAsync() => _tx.CommitAsync();

    public async ValueTask DisposeAsync()
    {
        // Rolls back an uncommitted blocker, which releases the table.
        await _conn.DisposeAsync();
    }

    private static async Task<TableLockPause> OpenAsync(string connectionString, string table)
    {
        var conn = new NpgsqlConnection(MarkedConnectionString(connectionString));
        await conn.OpenAsync();
        var tx = await conn.BeginTransactionAsync();
        return new TableLockPause(connectionString, conn, tx, table);
    }

    private async Task LockAsync()
    {
        // CA2100-justified (QUAL-073 ratchet): the SQL text is written in the tests; values go in as parameters.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand($"LOCK TABLE {Table} IN ACCESS EXCLUSIVE MODE", _conn, _tx);
#pragma warning restore CA2100
        await cmd.ExecuteNonQueryAsync();
    }

    private static string MarkedConnectionString(string connectionString) =>
        new NpgsqlConnectionStringBuilder(connectionString) { ApplicationName = Marker, Pooling = false }.ConnectionString;

    private static async Task PollAsync(string connectionString, string countSql, string waitingFor, Task mustNotFinish)
    {
        await using var conn = new NpgsqlConnection(MarkedConnectionString(connectionString));
        await conn.OpenAsync();
        var deadline = DateTime.UtcNow + Limit;
        while (true)
        {
            // CA2100-justified (QUAL-073 ratchet): the SQL text is written in the tests; values go in as parameters.
#pragma warning disable CA2100
            await using (var cmd = new NpgsqlCommand(countSql, conn))
#pragma warning restore CA2100
            {
                if ((long)(await cmd.ExecuteScalarAsync())! > 0)
                    return;
            }

            if (mustNotFinish.IsCompleted)
            {
                var detail = mustNotFinish is Task<HttpResponseMessage> { IsCompletedSuccessfully: true } done
                    ? $" (it answered {(int)done.Result.StatusCode}: {await done.Result.Content.ReadAsStringAsync()})"
                    : $" (it ended as {mustNotFinish.Status}: {mustNotFinish.Exception?.GetBaseException().Message})";
                Assert.Fail($"Finished while the test was waiting for {waitingFor}{detail}.");
            }

            if (DateTime.UtcNow >= deadline)
                Assert.Fail($"Timed out after {Limit.TotalSeconds:0} s waiting for {waitingFor}.");

            await Task.Delay(25);
        }
    }
}
