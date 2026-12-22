using System.Diagnostics;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using static StatsTid.Tests.Regression.Config.GapFill;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S152 / 15222-T — two writers on the same pay code at once (AC-20; contract C5 "Lock"): one wins and no overlap is
/// stored. Each test has a database of its own.
///
/// <para><b>How the schedule is forced.</b> The test holds <c>LOCK TABLE wage_type_mappings IN SHARE MODE</c>: reads and
/// <c>SELECT ... FOR UPDATE</c> pass, every insert or update waits. The first request is sent and waited for until it is
/// blocked (at its INSERT, after it has checked the history). Then the second is sent and waited for until it is blocked
/// too: with the per-key transaction lock it waits on that advisory lock, before reading; without it, it reads the
/// history (not yet showing the first writer's row) and waits at its own INSERT. The table lock is then released. A
/// barrier that times out fails the test.</para>
///
/// <para><b>All GATE</b> (the route does not exist today). Docker-gated, CI-pending.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class WageTypeMappingGapFillRaceTests : IAsyncLifetime
{
    private static readonly DateOnly Today = GapFillHostFixture.Today;

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _base = null!;
    private WebApplicationFactory<Program> _pinned = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _base = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        _pinned = _base.WithFixedToday(Today);
        _client = AdminClient(_pinned); // the host boots here, before any lock is held
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        _pinned?.Dispose();
        _base?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    /// <summary>
    /// Two bounded fills that overlap, with different start days (so no unique index can hide a missing lock). The first
    /// wins; the second is 409 naming its own first day, which the first one covers.
    /// <para><b>Red conditions.</b> Mutation: remove the lock from the fill: both answer 201 and two rows overlap, so
    /// the second's 409 assertion fails.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task TwoOverlappingFills_FirstWins_SecondIs409()
    {
        var timeType = NewTimeType("RACEFILL");

        var (first, second) = await RaceAsync(
            () => FillAsync(_client, FillBody(timeType, new(2025, 1, 1), new(2025, 3, 1), wageType: "SLS_A")),
            () => FillAsync(_client, FillBody(timeType, new(2025, 2, 1), new(2025, 4, 1), wageType: "SLS_B")));

        await AssertStatusAsync(201, first);
        await AssertCoveredAsync(second, new DateOnly(2025, 2, 1));
        var row = Assert.Single(await RowsAsync(_harness.ConnectionString, timeType));
        Assert.Equal(("SLS_A", new DateOnly(2025, 1, 1), (DateOnly?)new DateOnly(2025, 3, 1)),
            (row.WageType, row.From, row.To));
    }

    /// <summary>
    /// An ordinary create of the general mapping (from today) against an open-ended fill for one position: the create
    /// wins, and the fill is 409 because the general mapping now covers today. The two rows have different keys, so no
    /// unique index hides a missing lock.
    /// <para><b>Red conditions.</b> Mutations: remove the lock from the create; separately, from the fill. Each makes
    /// the fill answer 201 instead of 409.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task GeneralCreate_ThenPositionFill_FillIs409()
    {
        var timeType = NewTimeType("RACECREATE");

        var (create, fill) = await RaceAsync(
            () => CreateAsync(timeType),
            () => FillAsync(_client, FillBody(timeType, new(2025, 1, 1), null, position: "SPECIALIST")));

        await AssertStatusAsync(201, create);
        await AssertCoveredAsync(fill, Today);
        var row = Assert.Single(await RowsAsync(_harness.ConnectionString, timeType));
        Assert.Equal(("", Today, (DateOnly?)null), (row.Position, row.From, row.To));
    }

    /// <summary>
    /// The other order, same key: an open-ended fill wins, and the ordinary create that loses keeps its 412.
    /// <para><b>Red conditions.</b> Mutation: drop the create's translation of the open-row key violation into 412: the
    /// create answers 500. (The key index, not only the lock, stops this pair, so removing a lock does not trip it.)</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task FillThenOrdinaryCreate_SameKey_CreateKeeps412()
    {
        var timeType = NewTimeType("RACEFIRST");

        var (fill, create) = await RaceAsync(
            () => FillAsync(_client, FillBody(timeType, new(2025, 1, 1), null)),
            () => CreateAsync(timeType));

        await AssertStatusAsync(201, fill);
        await AssertStatusAsync(412, create);
        var row = Assert.Single(await RowsAsync(_harness.ConnectionString, timeType));
        Assert.Equal(("SLS_FILL", new DateOnly(2025, 1, 1), (DateOnly?)null), (row.WageType, row.From, row.To));
    }

    /// <summary>
    /// A change that waited for an open-ended fill of the same key sees the filled row: it ends that row today and starts
    /// a new one.
    /// <para><b>Red conditions.</b> Mutation: remove the lock from the change (or read the row before it): the change
    /// finds no row and answers 404 instead of 200.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task FillThenChange_SameKey_ChangeSeesTheFilledRow()
    {
        var timeType = NewTimeType("RACECHANGE");

        var (fill, change) = await RaceAsync(
            () => FillAsync(_client, FillBody(timeType, new(2025, 1, 1), null)),
            () => ChangeAsync(_client, timeType, "SLS_CHANGED", version: 1));

        await AssertStatusAsync(201, fill);
        await AssertStatusAsync(200, change);
        Assert.Equal(
            new[]
            {
                ("SLS_FILL", new DateOnly(2025, 1, 1), (DateOnly?)Today),
                ("SLS_CHANGED", Today, (DateOnly?)null),
            },
            (await RowsAsync(_harness.ConnectionString, timeType)).Select(r => (r.WageType, r.From, r.To)).ToArray());
    }

    /// <summary>
    /// The general mapping, created today, is deleted; an open-ended fill for one position waited for the delete, so it
    /// finds today free. The two rows have different keys.
    /// <para><b>Red conditions.</b> Mutation: remove the lock from the delete: the fill reads the mapping as still open
    /// and answers 409 instead of 201.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task GeneralDelete_ThenPositionFill_FillSeesTheFreedDay()
    {
        var timeType = NewTimeType("RACEDELETE");
        await SeedRowAsync(_harness.ConnectionString, timeType, Today, null);

        var (delete, fill) = await RaceAsync(
            () => DeleteAsync(_client, timeType, version: 1),
            () => FillAsync(_client, FillBody(timeType, new(2025, 1, 1), null, position: "SPECIALIST")));

        await AssertStatusAsync(204, delete);
        await AssertStatusAsync(201, fill);
        Assert.Equal(
            new[]
            {
                ("SPECIALIST", new DateOnly(2025, 1, 1), (DateOnly?)null),
                ("", Today, (DateOnly?)Today),
            },
            (await RowsAsync(_harness.ConnectionString, timeType)).Select(r => (r.Position, r.From, r.To)).ToArray());
    }

    // ── Helpers ──

    private Task<HttpResponseMessage> CreateAsync(string timeType) =>
        _client.PostAsJsonAsync(CreateRoute, new
        {
            timeType,
            wageType = "SLS_CREATE",
            okVersion = Ok,
            agreementCode = Agreement,
            position = "",
            description = "ordinary create",
            effectiveFrom = Iso(Today),
        });

    private async Task<(HttpResponseMessage First, HttpResponseMessage Second)> RaceAsync(
        Func<Task<HttpResponseMessage>> first, Func<Task<HttpResponseMessage>> second)
    {
        await using var gate = new NpgsqlConnection(_harness.ConnectionString);
        await gate.OpenAsync();
        await using var tx = await gate.BeginTransactionAsync();
        await using (var cmd = new NpgsqlCommand("LOCK TABLE wage_type_mappings IN SHARE MODE", gate, tx))
            await cmd.ExecuteNonQueryAsync();

        var a = Task.Run(first);
        await WaitUntilBlockedAsync(1, a);
        var b = Task.Run(second);
        await WaitUntilBlockedAsync(2, b);

        await tx.CommitAsync();
        return (await a, await b);
    }

    /// <summary>
    /// Waits until <paramref name="waiters"/> backends of this database wait on a lock. A request that answers without
    /// ever blocking ends the wait, so its own assertions report it.
    /// </summary>
    private async Task WaitUntilBlockedAsync(int waiters, Task<HttpResponseMessage> request)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        var clock = Stopwatch.StartNew();
        while (!request.IsCompleted)
        {
            await using var cmd = new NpgsqlCommand(
                """
                SELECT COUNT(DISTINCT l.pid) FROM pg_locks l
                JOIN pg_stat_activity a ON a.pid = l.pid
                WHERE NOT l.granted AND a.datname = current_database() AND l.pid <> pg_backend_pid()
                """, conn);
            var blocked = (long)(await cmd.ExecuteScalarAsync())!;
            if (blocked >= waiters)
                return;
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20),
                $"only {blocked} of {waiters} requests reached a lock within 20 s");
            await Task.Delay(20);
        }
    }
}
