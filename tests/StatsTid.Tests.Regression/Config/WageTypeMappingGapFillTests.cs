using System.Text.Json;
using Npgsql;
using StatsTid.SharedKernel.Security;
using static StatsTid.Tests.Regression.Config.GapFill;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S152 / 15222-T — filling a pay code gap back in time (contract C5; AC-19, AC-22).
///
/// <para>In plain terms: payroll looks a pay code up on a segment's first day. If a past day has no code, an
/// administrator may add one for those days only. A fill that touches a day that already has a code is refused whole
/// and writes nothing. "Covered" means payroll's own lookup finds a row: a position's own row, or else the general
/// row (empty position). The end date is the first day NOT covered.</para>
///
/// <para><b>All GATE.</b> The route does not exist on today's code, so a failure there (no 201/409/422) is not red
/// evidence (docs/AGENTS.md, "RED evidence"). Each fact names the mutation that proves it at the gate. The host's
/// today is pinned to 2026-06-15 (<see cref="GapFillHostFixture.Today"/>). Docker-gated, CI-pending.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class WageTypeMappingGapFillTests : IClassFixture<GapFillHostFixture>
{
    private static readonly DateOnly Today = GapFillHostFixture.Today;

    private readonly GapFillHostFixture _fx;

    public WageTypeMappingGapFillTests(GapFillHostFixture fixture) => _fx = fixture;

    private static DateOnly D(int month, int day) => new(2025, month, day);

    // ── Fills that work ──

    /// <summary>
    /// A bounded fill into an empty history answers 201 with <c>ETag "1"</c>, the seven mapping members plus both dates,
    /// and stores exactly one row with that end.
    /// <para><b>Red conditions.</b> Mutation: ignore <c>effectiveTo</c> when storing: the stored end is null, not
    /// 2025-03-15.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task BoundedFill_Answers201_AndStoresExactlyThoseDates()
    {
        var timeType = NewTimeType("BOUND");

        var response = await FillAsync(_fx.Client, FillBody(timeType, D(2, 1), D(3, 15)));

        await AssertStatusAsync(201, response);
        Assert.Equal("\"1\"", response.Headers.ETag?.Tag);
        var json = await JsonAsync(response);
        Assert.Equal(timeType, json.GetProperty("timeType").GetString());
        Assert.Equal("SLS_FILL", json.GetProperty("wageType").GetString());
        Assert.Equal(Ok, json.GetProperty("okVersion").GetString());
        Assert.Equal(Agreement, json.GetProperty("agreementCode").GetString());
        Assert.Equal("", json.GetProperty("position").GetString());
        Assert.Equal("gap fill", json.GetProperty("description").GetString());
        Assert.Equal(1L, json.GetProperty("version").GetInt64());
        Assert.Equal("2025-02-01", json.GetProperty("effectiveFrom").GetString());
        Assert.Equal("2025-03-15", json.GetProperty("effectiveTo").GetString());

        var row = Assert.Single(await RowsAsync(_fx.ConnectionString, timeType));
        Assert.Equal(("SLS_FILL", D(2, 1), (DateOnly?)D(3, 15), 1L), (row.WageType, row.From, row.To, row.Version));
    }

    /// <summary>
    /// A fill with no end, nothing covered later, is stored open-ended.
    /// <para><b>Red conditions.</b> Mutation: default a missing <c>effectiveTo</c> to today: the stored end is
    /// 2026-06-15, not null.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task OpenEndedFill_WithNothingLater_IsStoredOpen()
    {
        var timeType = NewTimeType("OPEN");

        var response = await FillAsync(_fx.Client, FillBody(timeType, D(3, 1), null));

        await AssertStatusAsync(201, response);
        var row = Assert.Single(await RowsAsync(_fx.ConnectionString, timeType));
        Assert.Equal((D(3, 1), (DateOnly?)null), (row.From, row.To));
    }

    /// <summary>
    /// The end may be today itself (only "after today" is refused), since the end day is not covered.
    /// <para><b>Red conditions.</b> Mutation: refuse an end of today (<c>&gt;= today</c>): the status 201.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task FillEndingToday_Is201()
    {
        var timeType = NewTimeType("ENDTODAY");

        var response = await FillAsync(_fx.Client, FillBody(timeType, Today.AddDays(-30), Today));

        await AssertStatusAsync(201, response);
        Assert.Equal((DateOnly?)Today, Assert.Single(await RowsAsync(_fx.ConnectionString, timeType)).To);
    }

    /// <summary>
    /// Adjacent fills work on both sides of a covered stretch [1 Mar, 1 Jun): one ends on 1 Mar, one begins on 1 Jun.
    /// <para><b>Red conditions.</b> Mutation: count the end day as covered (inclusive end): both fills answer 409
    /// instead of 201.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task AdjacentFills_OnBothSidesOfACoveredStretch_Are201()
    {
        var timeType = NewTimeType("ADJ");
        await SeedRowAsync(_fx.ConnectionString, timeType, D(3, 1), D(6, 1));

        var before = await FillAsync(_fx.Client, FillBody(timeType, D(1, 1), D(3, 1)));
        await AssertStatusAsync(201, before);
        var after = await FillAsync(_fx.Client, FillBody(timeType, D(6, 1), D(8, 1)));
        await AssertStatusAsync(201, after);

        var rows = await RowsAsync(_fx.ConnectionString, timeType);
        Assert.Equal(
            new[] { (D(1, 1), (DateOnly?)D(3, 1)), (D(3, 1), (DateOnly?)D(6, 1)), (D(6, 1), (DateOnly?)D(8, 1)) },
            rows.Select(r => (r.From, r.To)).ToArray());
    }

    /// <summary>
    /// A row created and deleted the same day is empty ([D, D)) but still holds the key (time type, OK version,
    /// agreement, position, start). A fill starting on D reopens that row: same row, version +1, new code and dates.
    /// The row is seeded as the product leaves it, at version 3 so that "+1" is visible.
    /// <para><b>Red conditions.</b> Mutation: always insert: the history key is violated and the answer is not 201.</para>
    /// </summary>
    [Theory]
    [Trait("S152", "GATE")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FillOnAnEmptyRowsStartDay_ReopensThatRow(bool openEnded)
    {
        var timeType = NewTimeType("REOPEN");
        var day = D(4, 1);
        var seededId = await SeedRowAsync(_fx.ConnectionString, timeType, day, day, version: 3);
        DateOnly? end = openEnded ? null : D(5, 1);

        var response = await FillAsync(_fx.Client, FillBody(timeType, day, end, description: "reopened"));

        await AssertStatusAsync(201, response);
        Assert.Equal("\"4\"", response.Headers.ETag?.Tag);
        Assert.Equal(4L, (await JsonAsync(response)).GetProperty("version").GetInt64());
        var row = Assert.Single(await RowsAsync(_fx.ConnectionString, timeType));
        Assert.Equal(
            (seededId, "SLS_FILL", "reopened", day, end, 4L),
            (row.MappingId, row.WageType, row.Description, row.From, row.To, row.Version));
    }

    /// <summary>
    /// A general fill over days where a position has its own row is allowed, and leaves that row untouched (the
    /// position's row still wins in payroll's lookup).
    /// <para><b>Red conditions.</b> Mutation: let the general gap check include position rows: 409 instead of 201.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task GeneralFill_BesideAPositionRow_Is201_AndLeavesItInForce()
    {
        var timeType = NewTimeType("GENBESIDE");
        var positionRowId = await SeedRowAsync(
            _fx.ConnectionString, timeType, D(4, 1), D(5, 1), position: "SPECIALIST", wageType: "SLS_POS");

        var response = await FillAsync(_fx.Client, FillBody(timeType, D(2, 1), D(6, 1)));

        await AssertStatusAsync(201, response);
        var rows = await RowsAsync(_fx.ConnectionString, timeType);
        Assert.Equal(2, rows.Count);
        var position = Assert.Single(rows, r => r.Position == "SPECIALIST");
        Assert.Equal(
            (positionRowId, "SLS_POS", D(4, 1), (DateOnly?)D(5, 1), 1L),
            (position.MappingId, position.WageType, position.From, position.To, position.Version));
        var general = Assert.Single(rows, r => r.Position == "");
        Assert.Equal((D(2, 1), (DateOnly?)D(6, 1)), (general.From, general.To));
    }

    // ── Refusals: a covered day ──

    /// <summary>
    /// The first day of the fill is free, a later one is not: refused with the first covered day, nothing written.
    /// <para><b>Red conditions.</b> Mutation: check only the first day of the fill: 201 instead of 409.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task FillTouchingALaterCoveredDay_Is409_WithThatDay_AndWritesNothing()
    {
        var timeType = NewTimeType("COVER");
        await SeedRowAsync(_fx.ConnectionString, timeType, D(4, 1), D(5, 1));
        await SeedRowAsync(_fx.ConnectionString, timeType, D(7, 1), D(8, 1));

        var response = await FillAsync(_fx.Client, FillBody(timeType, D(2, 1), D(9, 1)));

        await AssertCoveredAsync(response, D(4, 1));
        await AssertUnchangedAsync(timeType, seededRows: 2);
    }

    /// <summary>
    /// A fill whose first day is itself covered names that first day, not the covering row's start.
    /// <para><b>Red conditions.</b> Mutation: answer the covering row's <c>effective_from</c> as
    /// <c>coveredDate</c>: 2025-04-01 instead of 2025-04-10.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task FillStartingOnACoveredDay_NamesItsOwnFirstDay()
    {
        var timeType = NewTimeType("COVERFIRST");
        await SeedRowAsync(_fx.ConnectionString, timeType, D(4, 1), D(5, 1));

        var response = await FillAsync(_fx.Client, FillBody(timeType, D(4, 10), D(6, 1)));

        await AssertCoveredAsync(response, D(4, 10));
        await AssertUnchangedAsync(timeType, seededRows: 1);
    }

    /// <summary>
    /// An open-ended fill with anything covered later is refused.
    /// <para><b>Red conditions.</b> Mutation: check only up to today or only the first day: 201 instead of 409.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task OpenEndedFill_WithSomethingLater_Is409()
    {
        var timeType = NewTimeType("OPENLATER");
        await SeedRowAsync(_fx.ConnectionString, timeType, D(5, 1), D(6, 1));

        var response = await FillAsync(_fx.Client, FillBody(timeType, D(1, 1), null));

        await AssertCoveredAsync(response, D(5, 1));
        await AssertUnchangedAsync(timeType, seededRows: 1);
    }

    /// <summary>
    /// A position fill over days the general mapping covers is refused: payroll's lookup would find a code there.
    /// <para><b>Red conditions.</b> Mutation: drop the general-mapping fallback from the gap check: 201 instead of
    /// 409.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task PositionFill_OverDaysCoveredByTheGeneralMapping_Is409()
    {
        var timeType = NewTimeType("GENCOVER");
        await SeedRowAsync(_fx.ConnectionString, timeType, D(4, 1), D(5, 1), position: "");

        var response = await FillAsync(_fx.Client, FillBody(timeType, D(2, 1), D(6, 1), position: "SPECIALIST"));

        await AssertCoveredAsync(response, D(4, 1));
        await AssertUnchangedAsync(timeType, seededRows: 1);
    }

    /// <summary>
    /// A position fill over days the position's own row covers is refused.
    /// <para><b>Red conditions.</b> Mutation: look only at general rows in the gap check: 201 instead of 409 (the two
    /// rows start on different days, so no unique index hides it).</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task PositionFill_OverItsOwnRow_Is409()
    {
        var timeType = NewTimeType("OWNCOVER");
        await SeedRowAsync(_fx.ConnectionString, timeType, D(4, 1), D(5, 1), position: "SPECIALIST");

        var response = await FillAsync(_fx.Client, FillBody(timeType, D(2, 1), D(6, 1), position: "SPECIALIST"));

        await AssertCoveredAsync(response, D(4, 1));
        await AssertUnchangedAsync(timeType, seededRows: 1);
    }

    // ── Refusals: the dates ──

    /// <summary>
    /// A start of today or later, an end not after the start, or an end after today is 422 with the dates echoed and
    /// nothing written. Offsets are days from the pinned today; a null end offset means "left out".
    /// <para><b>Red conditions.</b> Mutations, one per rule: accept today as a start (row 1 answers 201); drop the
    /// "after the start" rule (rows 3 and 4); drop the "not after today" rule (row 5).</para>
    /// </summary>
    [Theory]
    [Trait("S152", "GATE")]
    [InlineData(0, null)]
    [InlineData(1, null)]
    [InlineData(-10, -10)]
    [InlineData(-10, -11)]
    [InlineData(-10, 1)]
    public async Task RefusedDates_Are422_AndWriteNothing(int fromOffset, int? toOffset)
    {
        var timeType = NewTimeType("DATES");
        var from = Today.AddDays(fromOffset);
        DateOnly? to = toOffset is null ? null : Today.AddDays(toOffset.Value);

        var response = await FillAsync(_fx.Client, FillBody(timeType, from, to));

        await AssertStatusAsync(422, response);
        var json = await JsonAsync(response);
        Assert.Equal("gap_fill_dates_invalid", json.GetProperty("error").GetString());
        Assert.Equal(Iso(from), json.GetProperty("suppliedEffectiveFrom").GetString());
        var suppliedTo = json.GetProperty("suppliedEffectiveTo");
        if (to is null)
            Assert.Equal(JsonValueKind.Null, suppliedTo.ValueKind);
        else
            Assert.Equal(Iso(to.Value), suppliedTo.GetString());
        Assert.Equal(Iso(Today), json.GetProperty("today").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.GetProperty("message").GetString()));
        await AssertUnchangedAsync(timeType, seededRows: 0);
    }

    // ── Access (contract C5: GlobalAdminOnly) ──

    /// <summary>
    /// The fill writes pay codes back in time, so only a global administrator may: a local administrator is 403 and
    /// nothing is written.
    /// <para><b>Red conditions.</b> Mutation: authorise the route for local administrators (or for any signed-in
    /// user): 201 instead of 403.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task FillByALocalAdmin_Is403_AndWritesNothing()
    {
        var timeType = NewTimeType("AUTHZ");
        using var localAdmin = _fx.ClientFor(StatsTidRoles.LocalAdmin);

        var response = await FillAsync(localAdmin, FillBody(timeType, D(2, 1), D(3, 1)));

        await AssertStatusAsync(403, response);
        await AssertUnchangedAsync(timeType, seededRows: 0);
    }

    // ── Dates on the event and in the audit (AC-22) ──

    /// <summary>
    /// An inserted row: the <c>WageTypeMappingCreated</c> event, the audit projection's details and the mapping audit
    /// row all carry the fill's two dates.
    /// <para><b>Red conditions.</b> Mutation: leave the dates off the created event: the dates in the audit details
    /// (and on the event) are missing.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task InsertedRow_EventAndAudit_CarryBothDates()
    {
        var timeType = NewTimeType("AUDINS");

        await AssertStatusAsync(201, await FillAsync(_fx.Client, FillBody(timeType, D(2, 1), D(3, 15))));

        await AssertDatedRecordAsync(timeType, "WageTypeMappingCreated", "CREATED", "2025-02-01", "2025-03-15");
    }

    /// <summary>
    /// The open-ended case: the start is carried, the end is null (absent or JSON null).
    /// <para><b>Red conditions.</b> Mutation: record today as the end of an open fill: the end is not null.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task OpenEndedRow_EventAndAudit_CarryStartAndNoEnd()
    {
        var timeType = NewTimeType("AUDOPEN");

        await AssertStatusAsync(201, await FillAsync(_fx.Client, FillBody(timeType, D(2, 1), null)));

        await AssertDatedRecordAsync(timeType, "WageTypeMappingCreated", "CREATED", "2025-02-01", null);
    }

    /// <summary>
    /// A reopened row writes <c>WageTypeMappingUpdated</c> (no created event), with both dates on the event, in the
    /// audit details and in the audit row.
    /// <para><b>Red conditions.</b> Mutation: leave the dates off the updated event: the dates in the audit details
    /// (and on the event) are missing.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task ReopenedRow_EventAndAudit_CarryBothDates()
    {
        var timeType = NewTimeType("AUDRE");
        await SeedRowAsync(_fx.ConnectionString, timeType, D(4, 1), D(4, 1));

        await AssertStatusAsync(201, await FillAsync(_fx.Client, FillBody(timeType, D(4, 1), D(5, 1))));

        await AssertDatedRecordAsync(timeType, "WageTypeMappingUpdated", "UPDATED", "2025-04-01", "2025-05-01");
    }

    // ── Helpers ──

    private async Task AssertUnchangedAsync(string timeType, int seededRows)
    {
        Assert.Equal(seededRows, (await RowsAsync(_fx.ConnectionString, timeType)).Count);
        Assert.Equal(0L, await EventCountAsync(_fx.ConnectionString, timeType));
        Assert.Equal(0L, await AuditCountAsync(_fx.ConnectionString, timeType));
    }

    private async Task AssertDatedRecordAsync(
        string timeType, string eventType, string auditAction, string from, string? to)
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();

        // Exactly one event for the time type, of the expected type.
        Guid eventId;
        await using (var cmd = new NpgsqlCommand(
            "SELECT event_id, event_type, event_payload::text FROM outbox_events WHERE event_payload->>'timeType' = @tt", conn))
        {
            cmd.Parameters.AddWithValue("tt", timeType);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync(), "no event was enqueued for the fill");
            eventId = reader.GetGuid(0);
            Assert.Equal(eventType, reader.GetString(1));
            AssertDates(reader.GetString(2), from, to);
            Assert.False(await reader.ReadAsync(), "more than one event was enqueued for the fill");
        }

        await using (var cmd = new NpgsqlCommand(
            "SELECT details::text FROM audit_projection WHERE event_id = @e", conn))
        {
            cmd.Parameters.AddWithValue("e", eventId);
            var details = (string?)await cmd.ExecuteScalarAsync();
            Assert.NotNull(details);
            AssertDates(details!, from, to);
        }

        await using (var cmd = new NpgsqlCommand(
            "SELECT action, new_data::text, actor_id FROM wage_type_mapping_audit WHERE time_type = @tt", conn))
        {
            cmd.Parameters.AddWithValue("tt", timeType);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync(), "no mapping audit row was written for the fill");
            Assert.Equal(auditAction, reader.GetString(0));
            AssertDates(reader.GetString(1), from, to);
            Assert.Equal(ActorId, reader.GetString(2));
            Assert.False(await reader.ReadAsync(), "more than one mapping audit row was written for the fill");
        }
    }

    /// <summary>Member names are matched without case: the audit row's <c>new_data</c> holds the request "as today".</summary>
    private static void AssertDates(string json, string from, string? to)
    {
        using var doc = JsonDocument.Parse(json);
        string? Read(string name) => doc.RootElement.EnumerateObject()
            .Where(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
            .Select(p => p.Value.ValueKind == JsonValueKind.Null ? null : p.Value.GetString())
            .SingleOrDefault();

        Assert.True(Read("effectiveFrom") == from && Read("effectiveTo") == to,
            $"expected effectiveFrom={from}, effectiveTo={to ?? "null"} in {json}");
    }
}
