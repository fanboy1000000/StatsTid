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
