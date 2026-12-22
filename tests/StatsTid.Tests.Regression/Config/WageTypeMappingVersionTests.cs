using System.Net.Http.Json;
using Npgsql;
using static StatsTid.Tests.Regression.Config.GapFill;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// The version of a mapping key (time type, OK version, agreement, position) never repeats or goes back (QUAL-282). The
/// key's rows share one <c>If-Match</c> token, so a version that came back on a later row would let a stale change or
/// delete through. All writes go through the routes, on a host whose today is <see cref="GapFillHostFixture.Today"/>.
/// </summary>
[Trait("Category", "Docker")]
public sealed class WageTypeMappingVersionTests : IClassFixture<GapFillHostFixture>
{
    private static readonly DateOnly Feb = new(2025, 2, 1);
    private static readonly DateOnly Mar = new(2025, 3, 1);
    private static DateOnly Today => GapFillHostFixture.Today;

    private readonly GapFillHostFixture _fx;

    public WageTypeMappingVersionTests(GapFillHostFixture fixture) => _fx = fixture;

    /// <summary>
    /// Two administrators change the same older row from the same version: the first wins, the second is refused.
    /// <para><b>Red conditions.</b> Mutation: insert the successor at version 1: the second change answers 200.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task SecondChangeFromTheSameVersion_Is412_AndWritesNothing()
    {
        var timeType = NewTimeType("TWOCHANGES");
        await SeedRowAsync(_fx.ConnectionString, timeType, Feb, null);
        await AssertStatusAsync(200, await ChangeAsync(_fx.Client, timeType, "SLS_FIRST", version: 1));

        await AssertRefusedAsync(timeType, () => ChangeAsync(_fx.Client, timeType, "SLS_SECOND", version: 1));

        Assert.Equal([("SUPERSEDED", 1L, 2L)], await AuditVersionsAsync(timeType));
    }

    /// <summary>
    /// A delete from the version before someone else's change is refused.
    /// <para><b>Red conditions.</b> Mutation: insert the successor at version 1: 204 instead of 412.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task DeleteFromBeforeAChange_Is412_AndWritesNothing()
    {
        var timeType = NewTimeType("STALEDELETE");
        await SeedRowAsync(_fx.ConnectionString, timeType, Feb, null);
        await AssertStatusAsync(200, await ChangeAsync(_fx.Client, timeType, "SLS_FIRST", version: 1));

        await AssertRefusedAsync(timeType, () => DeleteAsync(_fx.Client, timeType, version: 1));
    }

    /// <summary>
    /// A change from the version before a delete is refused, though a create has given the key an open row again.
    /// <para><b>Red conditions.</b> Mutation: create every row at version 1: 200 instead of 412.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task ChangeFromBeforeADeleteAndACreate_Is412_AndWritesNothing()
    {
        var timeType = NewTimeType("DELCREATE");
        await SeedRowAsync(_fx.ConnectionString, timeType, Feb, null);
        await AssertStatusAsync(204, await DeleteAsync(_fx.Client, timeType, version: 1));
        var created = await CreateAsync(timeType);
        await AssertStatusAsync(201, created);
        Assert.Equal("\"2\"", created.Headers.ETag?.Tag);
        Assert.Equal(2L, (await JsonAsync(created)).GetProperty("version").GetInt64());

        await AssertRefusedAsync(timeType, () => ChangeAsync(_fx.Client, timeType, "SLS_STALE", version: 1));

        Assert.Equal([("DELETED", 1L, 1L), ("CREATED", null, 2L)], await AuditVersionsAsync(timeType));
    }

    /// <summary>
    /// The same when an open-ended fill, not a create, gives the key an open row again.
    /// <para><b>Red conditions.</b> Mutation: insert every fill at version 1: 200 instead of 412.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task ChangeFromBeforeADeleteAndAFill_Is412_AndWritesNothing()
    {
        var timeType = NewTimeType("DELFILL");
        await AssertStatusAsync(201, await CreateAsync(timeType));
        await AssertStatusAsync(204, await DeleteAsync(_fx.Client, timeType, version: 1));
        var filled = await FillAsync(_fx.Client, FillBody(timeType, Feb, null));
        await AssertStatusAsync(201, filled);
        Assert.Equal("\"2\"", filled.Headers.ETag?.Tag);
        Assert.Equal(2L, (await JsonAsync(filled)).GetProperty("version").GetInt64());

        await AssertRefusedAsync(timeType, () => ChangeAsync(_fx.Client, timeType, "SLS_STALE", version: 1));

        Assert.Equal(
            [("CREATED", null, 1L), ("DELETED", 1L, 1L), ("CREATED", null, 2L)], await AuditVersionsAsync(timeType));
    }

    /// <summary>
    /// A fill of past days takes a version of its own, so a change of today's row the same day moves past it: the fill's
    /// version never names today's row.
    /// <para><b>Red conditions.</b> Mutation: let the same-day change count from the row's own version: its answer is
    /// "2", the fill's.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task SameDayChangeAfterAFillOfPastDays_MovesPastTheFillsVersion()
    {
        var timeType = NewTimeType("SAMEDAY");
        await AssertStatusAsync(201, await CreateAsync(timeType));
        await AssertStatusAsync(201, await FillAsync(_fx.Client, FillBody(timeType, Feb, Mar)));

        var changed = await ChangeAsync(_fx.Client, timeType, "SLS_CHANGED", version: 1);

        await AssertStatusAsync(200, changed);
        Assert.Equal("\"3\"", changed.Headers.ETag?.Tag);
        await AssertRefusedAsync(timeType, () => ChangeAsync(_fx.Client, timeType, "SLS_STALE", version: 2));
        Assert.Equal(
            [("CREATED", null, 1L), ("CREATED", null, 2L), ("UPDATED", 1L, 3L)], await AuditVersionsAsync(timeType));
    }

    /// <summary>
    /// The same for a create that reopens the row deleted earlier today.
    /// <para><b>Red conditions.</b> Mutation: let the reopen count from the row's own version: its answer is "2", the
    /// fill's.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task ReopenAfterAFillOfPastDays_MovesPastTheFillsVersion()
    {
        var timeType = NewTimeType("REOPEN");
        await AssertStatusAsync(201, await CreateAsync(timeType));
        await AssertStatusAsync(204, await DeleteAsync(_fx.Client, timeType, version: 1));
        await AssertStatusAsync(201, await FillAsync(_fx.Client, FillBody(timeType, Feb, Mar)));

        var reopened = await CreateAsync(timeType);

        await AssertStatusAsync(201, reopened);
        Assert.Equal("\"3\"", reopened.Headers.ETag?.Tag);
        Assert.Equal(
            [("CREATED", null, 1L), ("DELETED", 1L, 1L), ("CREATED", null, 2L), ("UPDATED", 1L, 3L)],
            await AuditVersionsAsync(timeType));
    }

    /// <summary>
    /// A position's row and the general row are two keys: each starts at 1.
    /// <para><b>Red conditions.</b> Mutation: leave the position out of the highest-version read: "2" for the
    /// position's first row.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task APositionsFirstRow_StartsAtOne_BesideTheGeneralRow()
    {
        var timeType = NewTimeType("TWOKEYS");
        await SeedRowAsync(_fx.ConnectionString, timeType, Today, null);

        var filled = await FillAsync(_fx.Client, FillBody(timeType, Feb, Mar, position: "SPECIALIST"));

        await AssertStatusAsync(201, filled);
        Assert.Equal("\"1\"", filled.Headers.ETag?.Tag);
    }

    private Task<HttpResponseMessage> CreateAsync(string timeType) =>
        _fx.Client.PostAsJsonAsync(CreateRoute, new
        {
            timeType,
            wageType = "SLS_CREATE",
            okVersion = Ok,
            agreementCode = Agreement,
            effectiveFrom = Iso(Today),
        });

    private async Task AssertRefusedAsync(string timeType, Func<Task<HttpResponseMessage>> staleWrite)
    {
        var before = await SnapshotAsync(_fx.ConnectionString, timeType);
        await AssertStatusAsync(412, await staleWrite());
        Assert.Equal(before, await SnapshotAsync(_fx.ConnectionString, timeType));
    }

    /// <summary>The mapping audit's rows for the time type, oldest first.</summary>
    private async Task<IReadOnlyList<(string Action, long? Before, long? After)>> AuditVersionsAsync(string timeType)
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT action, version_before, version_after
            FROM wage_type_mapping_audit WHERE time_type = @tt ORDER BY audit_id
            """, conn);
        cmd.Parameters.AddWithValue("tt", timeType);
        var rows = new List<(string, long?, long?)>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add((reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetInt64(1),
                reader.IsDBNull(2) ? null : reader.GetInt64(2)));
        }
        return rows;
    }
}
