using Npgsql;
using NpgsqlTypes;

namespace StatsTid.Tests.Regression.PhaseE;

/// <summary>
/// S157 / TASK-15702 (QUAL-274), criterion 6 for the audit rebuild, forced. GATE: needs <c>BetweenReads</c> and
/// <c>FromOutbox</c> (PLAN-s157 K4). Each fact has its own database (the counters cover every row).
/// </summary>
[Trait("Category", "Docker")]
public sealed class AuditBackfillRaceTests : IAsyncLifetime
{
    private AuditBackfillWorld _world = null!;

    public async Task InitializeAsync() => _world = await AuditBackfillWorld.StartAsync();

    public async Task DisposeAsync() => await _world.DisposeAsync();

    private Task<long> EnqueueCreatedAsync(out Guid eventId)
    {
        var created = AuditBackfillWorld.OrganisationCreated();
        eventId = created.EventId;
        return _world.EnqueueAsync("backend-api", "org-" + AuditBackfillWorld.Org, created);
    }

    private async Task CopyToLogAsync(long outboxId, bool markPublished)
    {
        await _world.ExecAsync(
            """
            INSERT INTO event_streams (stream_id) SELECT stream_id FROM outbox_events WHERE outbox_id = @id
            ON CONFLICT (stream_id) DO NOTHING
            """, ("id", outboxId));
        await _world.ExecAsync(
            """
            WITH copied AS (
                INSERT INTO events (event_id, stream_id, stream_version, event_type, data, occurred_at)
                SELECT event_id, stream_id, 1, event_type, event_payload, created_at
                FROM outbox_events WHERE outbox_id = @id
                RETURNING stream_version)
            UPDATE outbox_events SET published_at = NOW(), stream_version = copied.stream_version
            FROM copied WHERE outbox_id = @id AND @mark
            """, ("id", outboxId), ("mark", markPublished));
    }

    /// <summary>
    /// The publisher copies the row and commits while the rebuild is between its two reads: the row has its audit row,
    /// exactly once.
    ///
    /// <para>GATE. Red conditions, by mutation M4 (the second read outside the snapshot): the collection of audit rows is
    /// empty.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "GATE")]
    public async Task RowPublishedBetweenTheReads_HasItsAuditRowOnce()
    {
        var outboxId = await EnqueueCreatedAsync(out var eventId);
        var service = _world.Service;
        var paused = 0;
        service.BetweenReads = async _ =>
        {
            paused++;
            await CopyToLogAsync(outboxId, markPublished: true);
        };

        var result = await service.RunAsync();

        Assert.Equal(1, paused);
        Assert.Equal(eventId, Assert.Single(await _world.AuditRowsAsync()).EventId);
        Assert.Equal((1, 1), (result.Inserted, result.FromOutbox));
    }

    /// <summary>
    /// Another host writes the same audit row and commits while the rebuild is between its reads: the rebuild ends without
    /// a serialization failure and the row is there once.
    ///
    /// <para>GATE. Red conditions, by mutation M4b (the inserts run inside the snapshot): the rebuild throws 40001.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "GATE")]
    public async Task SameAuditRowWrittenByAnotherHost_GivesOneRowAndNoError()
    {
        var outboxId = await EnqueueCreatedAsync(out var eventId);
        var service = _world.Service;
        var paused = 0;
        service.BetweenReads = async _ =>
        {
            paused++;
            await _world.ExecAsync(
                """
                INSERT INTO audit_projection (event_id, outbox_id, event_type, visibility_scope, target_org_id,
                                              occurred_at, details)
                VALUES (@id, @o, 'OrganizationCreated', 'TENANT_TARGETED', @org, NOW(), '{}'::jsonb)
                """, ("id", eventId), ("o", outboxId), ("org", AuditBackfillWorld.Org));
        };

        var result = await service.RunAsync();

        Assert.Equal(1, paused);
        Assert.Equal(eventId, Assert.Single(await _world.AuditRowsAsync()).EventId);
        Assert.Equal((0, 1), (result.Inserted, result.Conflicts));
    }

    private async Task<Guid> EnqueueRawAsync(string content)
    {
        var id = Guid.NewGuid();
        await using var conn = new NpgsqlConnection(_world.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO outbox_events (service_id, stream_id, event_id, event_type, event_payload)
            VALUES ('backend-api', 'damaged', @id, 'OrganizationCreated', @p::jsonb)
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("p", NpgsqlDbType.Text, content);
        await cmd.ExecuteNonQueryAsync();
        return id;
    }

    /// <summary>
    /// Ruling 86 (2), audit. An unreadable event nested deeper than the reader's limit: the rebuild ends, counts it,
    /// names its id and says "unknown" for person and date; the readable row gets its audit row.
    ///
    /// <para>RED on 33e70612. Red conditions: <c>RunAsync</c> throws <c>JsonReaderException</c> ("maximum configured
    /// depth of 64") while naming the event.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task ContentNestedPastTheReadersLimit_IsCountedAndNamed()
    {
        await EnqueueCreatedAsync(out var good);
        var damaged = await EnqueueRawAsync("{\"deep\":" + new string('[', 100) + new string(']', 100) + "}");

        var result = await _world.Service.RunAsync();

        Assert.Equal(1, result.DeserializationErrors);
        var line = Assert.Single(_world.Log.ErrorsNaming("AuditProjectionBackfillService", damaged)).Message;
        Assert.Equal(2, line.Split("unknown").Length - 1);
        Assert.Equal(good, Assert.Single(await _world.AuditRowsAsync()).EventId);
    }

    /// <summary>
    /// Rulings 86 (3) and 89 N5, audit.
    ///
    /// <para>RED on 33e70612. Red conditions: the exception is passed to the logger: <c>Assert.Null() Failure</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task ErrorEntryForDamagedContent_HoldsNoneOfItAndNoException()
    {
        const string marker = "S157MARKER";
        var damaged = await EnqueueRawAsync($$$"""{"orgId":"x","orgName":{"{{{marker}}}":"{{{marker}}}"}}""");

        await _world.Service.RunAsync();

        var entry = Assert.Single(_world.Log.ErrorsNaming("AuditProjectionBackfillService", damaged));
        Assert.DoesNotContain(marker, entry.Everything);
        Assert.Null(entry.Exception);
    }

    /// <summary>
    /// Ruling 89 N2. A readable event whose organisation cannot be found (its employee has no user row) is skipped with a
    /// reason of its own, not as content that cannot be read.
    ///
    /// <para>RED on 33e70612. Red conditions: the line says "its content cannot be read":
    /// <c>Assert.DoesNotContain() Failure</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task EventWithoutAnOrganisation_IsSkippedForThatReason()
    {
        await EnqueueCreatedAsync(out var good);
        var orphan = new StatsTid.SharedKernel.Events.RetroactiveCorrectionRequested
        {
            EmployeeId = "emp_s157_nobody",
            OriginalPeriodStart = new DateOnly(2026, 5, 1),
            OriginalPeriodEnd = new DateOnly(2026, 5, 31),
            AgreementCode = "AC",
            OkVersion = "OK26",
            Reason = "S157",
            CorrectedByActorId = "admin",
            CorrectionLineCount = 1,
            TotalDifferenceHours = 1m,
        };
        await _world.EnqueueAsync("payroll", "employee-emp_s157_nobody", orphan);

        await _world.Service.RunAsync();

        var line = Assert.Single(_world.Log.ErrorsNaming("AuditProjectionBackfillService", orphan.EventId)).Message;
        Assert.DoesNotContain("cannot be read", line);
        Assert.Contains("organi", line, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(good, Assert.Single(await _world.AuditRowsAsync()).EventId);
    }

    /// <summary>
    /// Ruling 89 N2. A mapper that fails on a readable event has its own reason too.
    ///
    /// <para>RED on 33e70612. Red conditions: the line says "its content cannot be read":
    /// <c>Assert.DoesNotContain() Failure</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task EventWhoseMapperFails_IsSkippedForThatReason()
    {
        await using var world = await AuditBackfillWorld.StartAsync(organisationMapperFails: true);
        var created = AuditBackfillWorld.OrganisationCreated();
        await world.EnqueueAsync("backend-api", "org-" + AuditBackfillWorld.Org, created);

        await world.Service.RunAsync();

        var line = Assert.Single(world.Log.ErrorsNaming("AuditProjectionBackfillService", created.EventId)).Message;
        Assert.DoesNotContain("cannot be read", line);
        Assert.Contains("mapper", line, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Ruling 89 N1. Two rebuilds at once that meet the same two missing rows in opposite orders end without a deadlock,
    /// each row there once. Forced: the first takes its snapshot while one row is still unpublished (order: the logged row,
    /// then that one); the row is then published, so the second reads both from the log in stream order (that one first).
    /// A trigger makes each rebuild wait after its first insert until both are seen waiting.
    ///
    /// <para>RED on 33e70612. Red conditions: each holds the row the other inserts next, and PostgreSQL ends one of them
    /// with <c>PostgresException 40P01: deadlock detected</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task TwoRebuildsInOppositeOrders_EndWithoutADeadlock()
    {
        var logged = AuditBackfillWorld.OrganisationCreated();
        var late = AuditBackfillWorld.OrganisationCreated();
        var loggedOutboxId = await _world.EnqueueAsync("backend-api", "audit-b", logged);
        var lateOutboxId = await _world.EnqueueAsync("backend-api", "audit-a", late);
        await CopyToLogAsync(loggedOutboxId, markPublished: true);
        await _world.ExecAsync(
            """
            CREATE FUNCTION s157_gate() RETURNS trigger LANGUAGE plpgsql AS
            'BEGIN PERFORM pg_advisory_xact_lock_shared(157); RETURN NULL; END';
            CREATE TRIGGER s157_gate AFTER INSERT ON audit_projection FOR EACH ROW EXECUTE FUNCTION s157_gate()
            """);

        await using var gate = new NpgsqlConnection(_world.ConnectionString);
        await gate.OpenAsync();
        await using (var take = new NpgsqlCommand("SELECT pg_advisory_lock(157)", gate))
            await take.ExecuteNonQueryAsync();

        var firstHasRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstService = _world.Service;
        firstService.BetweenReads = async _ =>
        {
            await CopyToLogAsync(lateOutboxId, markPublished: true);
            firstHasRead.SetResult();
        };
        var first = Task.Run(() => firstService.RunAsync());
        await firstHasRead.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var second = Task.Run(() => _world.SecondService().RunAsync());

        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            await using var waiting = new NpgsqlCommand(
                "SELECT COUNT(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'", gate);
            if (Convert.ToInt64(await waiting.ExecuteScalarAsync()) >= 2) break;
            Assert.True(DateTime.UtcNow < deadline, "the two rebuilds were never both seen waiting");
            await Task.Delay(100);
        }
        await using (var release = new NpgsqlCommand("SELECT pg_advisory_unlock(157)", gate))
            await release.ExecuteNonQueryAsync();

        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(
            new[] { logged.EventId, late.EventId },
            (await _world.AuditRowsAsync()).Select(r => r.EventId).ToArray());
    }

    /// <summary>
    /// An event already in the log while its outbox row is unpublished is read once.
    ///
    /// <para>GATE. Red conditions, by mutation M4a: <c>FromOutbox</c> Expected: 0, Actual: 1.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "GATE")]
    public async Task EventInBothSources_IsReadFromTheLogOnly()
    {
        var outboxId = await EnqueueCreatedAsync(out var eventId);
        await CopyToLogAsync(outboxId, markPublished: false);

        var result = await _world.Service.RunAsync();

        Assert.Equal((0, 1, 1), (result.FromOutbox, result.Scanned, result.Inserted));
        Assert.Equal(eventId, Assert.Single(await _world.AuditRowsAsync()).EventId);
    }
}
