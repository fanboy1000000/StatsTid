using System.Net;
using System.Text;
using System.Text.Json;
using Npgsql;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S152 / TASK-15212-T — shared helpers of the month-version pins (QUAL-309; plan contract C1; AC-25, AC-26).
///
/// <para>They speak HTTP and SQL only, so they compile against code that has no version yet. The current
/// version is taken from the <c>version</c> member of an action's answer; where the answer has none, no
/// header is sent. The column is read through <c>to_jsonb</c>, which yields null instead of an SQL error
/// while the column does not exist.</para>
///
/// <para>Shares the send-command matrix fixture (serial collection). Every test uses employee ids of its own.</para>
/// </summary>
public abstract class MonthVersionTestBase : SendCommandMatrixTestBase
{
    /// <summary>A sent month is at 2 or higher (C1), so "1" is out of date for every month these tests send.</summary>
    protected const string Stale = "\"1\"";

    protected const string SenderReason = "the sender of a month cannot approve or reject it (four-eyes)";

    private static readonly TimeSpan LockWaitLimit = TimeSpan.FromSeconds(10);

    protected MonthVersionTestBase(SendCommandMatrixFixture fx) : base(fx) { }

    protected sealed record Sent(Guid PeriodId, long? Version)
    {
        /// <summary>The If-Match value for the version the last action answered with; null = no header.</summary>
        public string? IfMatch => Version is null ? null : $"\"{Version}\"";
    }

    protected HttpClient Hr(string actorId) => ClientForRole(actorId, StatsTidRoles.LocalHR);

    // ── Actions ──────────────────────────────────────────────────────────────────────────────────

    /// <summary>approve / reject / reopen with a raw If-Match value (null = the header is left out).</summary>
    protected static Task<HttpResponseMessage> ActAsync(HttpClient client, Guid periodId, string action, string? ifMatch)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/approval/{periodId}/{action}");
        if (action != "approve")
            request.Content = new StringContent("""{"reason":"s152"}""", Encoding.UTF8, "application/json");
        if (ifMatch is not null)
            Assert.True(request.Headers.TryAddWithoutValidation("If-Match", ifMatch));
        return client.SendAsync(request);
    }

    /// <summary>Asserts 200 and returns the period id and the answer's <c>version</c> (null when absent).</summary>
    protected static async Task<Sent> OkAsync(HttpResponseMessage rsp)
    {
        var body = await BodyAsync(rsp, HttpStatusCode.OK);
        return new Sent(
            body.GetProperty("periodId").GetGuid(),
            body.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : null);
    }

    protected static async Task<JsonElement> BodyAsync(HttpResponseMessage rsp, HttpStatusCode expected)
    {
        var raw = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == expected, $"expected {(int)expected}, got {(int)rsp.StatusCode}: {raw}");
        return JsonDocument.Parse(raw).RootElement.Clone();
    }

    // ── States, reached through the routes ───────────────────────────────────────────────────────

    /// <summary>A new employee whose March the employee sent: EMPLOYEE_APPROVED.</summary>
    protected async Task<Sent> SentMonthAsync(string employeeId)
    {
        await SeedEmployeeAsync(employeeId);
        await CoverMonthWithAbsencesAsync(employeeId);
        return await OkAsync(await PostSendAsync(EmployeeClient(employeeId), employeeId));
    }

    /// <summary>Sent, then taken back by the employee: DRAFT.</summary>
    protected async Task<Sent> DraftMonthAsync(string employeeId)
    {
        var sent = await SentMonthAsync(employeeId);
        return await OkAsync(await ActAsync(EmployeeClient(employeeId), sent.PeriodId, "reopen", sent.IfMatch));
    }

    /// <summary>Sent, taken back, sent again: EMPLOYEE_APPROVED, several status changes on.</summary>
    protected async Task<Sent> ResentMonthAsync(string employeeId)
    {
        await DraftMonthAsync(employeeId);
        return await OkAsync(await PostSendAsync(EmployeeClient(employeeId), employeeId));
    }

    /// <summary>Sent by the employee, approved by an HR user: APPROVED.</summary>
    protected async Task<Sent> ApprovedMonthAsync(string employeeId)
    {
        var sent = await SentMonthAsync(employeeId);
        return await OkAsync(await ActAsync(Hr(employeeId + "_boss"), sent.PeriodId, "approve", sent.IfMatch));
    }

    // ── Reading and writing state by SQL ─────────────────────────────────────────────────────────

    /// <summary>The month's version; null while the column does not exist.</summary>
    protected async Task<long?> ReadVersionAsync(Guid periodId)
        => (long?)await ScalarAsync(
            "SELECT (to_jsonb(p)->>'version')::bigint FROM approval_periods p WHERE period_id = @id", periodId);

    /// <summary>Everything a refused action must leave alone, contents included: the month's row, its audit
    /// rows, the audit projection, and the events of the approval stream and of the employee's reporting-line
    /// stream. Left out: the outbox columns the publisher fills in by itself, and the published copy of an
    /// outbox event (an event that is in no outbox row is included). <paramref name="within"/> reads on that
    /// transaction, so it sees what the transaction has not committed yet.</summary>
    protected async Task<string> SnapshotAsync(Guid periodId, string employeeId, Blocker? within = null)
    {
        await using var own = within is null ? new NpgsqlConnection(Fx.ConnectionString) : null;
        if (own is not null)
            await own.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT jsonb_build_object(
                'month', (SELECT to_jsonb(p) FROM approval_periods p WHERE p.period_id = @id),
                'audit', (SELECT jsonb_agg(to_jsonb(a) ORDER BY a.audit_id) FROM approval_audit a WHERE a.period_id = @id),
                'projection', (SELECT jsonb_agg(to_jsonb(x) ORDER BY x.projection_id) FROM audit_projection x
                               WHERE x.target_resource_id IN (@id::text, @emp) OR x.details->>'employeeId' = @emp),
                'outbox', (SELECT jsonb_agg(to_jsonb(o) - ARRAY['published_at', 'stream_version', 'attempts', 'last_error', 'last_attempt_at']
                                            ORDER BY o.outbox_id)
                           FROM outbox_events o WHERE o.stream_id = ANY(@streams)),
                'events', (SELECT jsonb_agg(to_jsonb(e) ORDER BY e.global_position) FROM events e
                           WHERE e.stream_id = ANY(@streams)
                             AND NOT EXISTS (SELECT 1 FROM outbox_events o WHERE o.event_id = e.event_id)))::text
            """, within?.Connection ?? own!);
        cmd.Parameters.AddWithValue("id", periodId);
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("streams", new[] { StreamId(employeeId), $"reporting-line-{employeeId}" });
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<object?> ScalarAsync(string sql, Guid periodId)
    {
        await using var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // a hardcoded literal at the call site above
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        cmd.Parameters.AddWithValue("id", periodId);
        var value = await cmd.ExecuteScalarAsync();
        return value is DBNull ? null : value;
    }

    /// <summary>The month as sent to payroll (the lock the reopen route reads).</summary>
    protected async Task InsertExportRecordAsync(Guid periodId, string employeeId)
    {
        await using var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO payroll_export_records
                (export_id, period_id, employee_id, year, month, exported_at,
                 original_lines, current_effective_lines, content_hash, source)
            VALUES (gen_random_uuid(), @pid, @emp, @y, @m, NOW(), '[]'::jsonb, '[]'::jsonb,
                    'test-hash', 'CALCULATE_AND_EXPORT')
            """, conn);
        cmd.Parameters.AddWithValue("pid", periodId);
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("y", MarchYear);
        cmd.Parameters.AddWithValue("m", MarchMonth);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }

    // ── Holding the month's row (plan, "Pausing a request at the right moment") ──────────────────

    /// <summary>A transaction of the test's own that holds the month's row until it is disposed.</summary>
    protected Task<Blocker> HoldRowAsync(Guid periodId)
        => HoldAsync("SELECT 1 FROM approval_periods WHERE period_id = @id FOR UPDATE", periodId);

    /// <summary>A transaction of the test's own that holds what <paramref name="lockSql"/> locks until it is
    /// disposed. <paramref name="id"/> is its @id.</summary>
    protected async Task<Blocker> HoldAsync(string lockSql, object id)
    {
        var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        var blocker = new Blocker(conn, await conn.BeginTransactionAsync());
        await blocker.ExecuteAsync(lockSql, id);
        return blocker;
    }

    protected sealed class Blocker(NpgsqlConnection conn, NpgsqlTransaction tx) : IAsyncDisposable
    {
        private bool _released;

        public int Pid => conn.ProcessID;

        public NpgsqlConnection Connection => conn;

        /// <summary>Runs a statement in the holding transaction; others see it once it is released.</summary>
        public async Task ExecuteAsync(string sql, object id)
        {
#pragma warning disable CA2100 // hardcoded literals at the call sites; the value is a parameter
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
#pragma warning restore CA2100
            cmd.Parameters.AddWithValue("id", id);
            await cmd.ExecuteNonQueryAsync();
        }

        /// <summary>Commits and lets go.</summary>
        public async Task ReleaseAsync()
        {
            if (_released)
                return;
            _released = true;
            await tx.CommitAsync();
        }

        /// <summary>Rolls back what was not released.</summary>
        public async ValueTask DisposeAsync()
        {
            await tx.DisposeAsync();
            await conn.DisposeAsync();
        }
    }

    /// <summary>Waits until <paramref name="expected"/> backends are blocked, the first of them directly or
    /// indirectly behind the test's own transaction. Returns what each waits for. Fails after
    /// <see cref="LockWaitLimit"/>, or at once when the request answers instead of waiting.</summary>
    protected async Task<string> WaitForBlockedAsync(
        int blockerPid, int expected, string waitedFor, params Task<HttpResponseMessage>[] requests)
    {
        await using var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        var deadline = DateTime.UtcNow + LockWaitLimit;
        var seen = "nothing blocked";
        while (DateTime.UtcNow < deadline)
        {
            var blocked = new List<string>();
            var behindBlocker = false;
            await using (var cmd = new NpgsqlCommand(
                """
                SELECT pid, pg_blocking_pids(pid), coalesce(wait_event, '?')
                FROM pg_stat_activity
                WHERE datname = current_database() AND cardinality(pg_blocking_pids(pid)) > 0
                """, conn))
            await using (var reader = await cmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    var blockers = reader.GetFieldValue<int[]>(1);
                    behindBlocker |= blockers.Contains(blockerPid);
                    blocked.Add($"pid {reader.GetInt32(0)} waits ({reader.GetString(2)}) for pid {string.Join(',', blockers)}");
                }
            }

            seen = blocked.Count == 0 ? "nothing blocked" : string.Join("; ", blocked);
            if (behindBlocker && blocked.Count >= expected)
                return seen;

            foreach (var request in requests)
            {
                if (request.IsCompleted)
                    Assert.Fail($"A request answered {(int)(await request).StatusCode} instead of waiting. " +
                                $"Waited for: {waitedFor}. Seen: {seen}");
            }

            await Task.Delay(50);
        }

        Assert.Fail($"Timed out after {LockWaitLimit.TotalSeconds}s waiting for: {waitedFor}. " +
                    $"Blocker pid {blockerPid}; seen: {seen}");
        return seen;
    }
}
