using System.Net;
using System.Text.Json;
using Npgsql;
using StatsTid.Tests.Regression.Contracts;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;

namespace StatsTid.Tests.Regression.Config;

/// <summary>One database for the class; every fact owns its organisations, so no fact sees another's rows.</summary>
public sealed class AbsenceTypeVisibilityFixture : IAsyncLifetime
{
    private TestFixtures.DockerHarness _harness = null!;

    public StatsTidWebApplicationFactory Factory { get; private set; } = null!;

    public string ConnectionString => _harness.ConnectionString;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        Factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        _ = Factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        Factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }
}

/// <summary>
/// S156 / TASK-15611-T, criterion B-21 (QUAL-320 b, ruling 19, contract K3): hiding an absence type refuses an unknown
/// type, and a change is stored together with its event <c>AbsenceTypeVisibilityChanged</c> on <c>org-{orgId}</c> and one
/// audit row for that organisation, or not at all. A write that changes nothing writes nothing. Docker, CI-pending.
/// </summary>
[Trait("Category", "Docker")]
public sealed class AbsenceTypeVisibilityTests : IClassFixture<AbsenceTypeVisibilityFixture>
{
    private const string EventName = "AbsenceTypeVisibilityChanged";
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    private readonly AbsenceTypeVisibilityFixture _db;

    public AbsenceTypeVisibilityTests(AbsenceTypeVisibilityFixture db) => _db = db;

    /// <summary>
    /// <b>RED.</b> B-21: "CAREDAY" is not a labelled absence type, so 400 <c>absence_type_unknown</c> and nothing stored.
    /// <b>Red conditions</b> (today): the answer is 200 instead of 400 ("Expected: BadRequest, Actual: OK"). Also red if
    /// the message or error code differs, or anything is stored for the refused type.
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task UnknownType_Refused400_NothingStored()
    {
        const string org = "B21UNK";
        await SeedOrgAsync(org);
        using var admin = Admin(org, "b21_unk");

        using var response = await PostAsync(admin, org, "CAREDAY", hidden: true);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("absence_type_unknown", body.GetProperty("error").GetString());
        Assert.Equal("Fraværstypen CAREDAY findes ikke.", body.GetProperty("message").GetString());
        await AssertNothingStoredAsync(org);
    }

    /// <summary>
    /// <b>RED</b> against the code before 15611. K3: a null absence type is not a labelled one, so 400
    /// <c>absence_type_unknown</c> and nothing stored. <b>Red conditions</b> (before 15611): the null reaches the NOT NULL
    /// column, so the call ends in a 500 or the database exception (23502) instead of 400. Mutation: drop the null check.
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task NullType_Refused400_NothingStored()
    {
        const string org = "B21NULL";
        await SeedOrgAsync(org);
        using var admin = Admin(org, "b21_null");

        using var response = await admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Post, $"/api/config/{org}/absence-types/visibility", """{ "absenceType": null, "isHidden": true }"""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("absence_type_unknown", body.GetProperty("error").GetString());
        await AssertNothingStoredAsync(org);
    }

    /// <summary>
    /// <b>GUARD.</b> A body without <c>absenceType</c> is refused with 400 by the binder (the member is <c>required</c>)
    /// and stores nothing. Mutation: give the request member a default value instead of <c>required</c>.
    /// </summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public async Task LeftOutType_Refused400_NothingStored()
    {
        const string org = "B21OMIT";
        await SeedOrgAsync(org);
        using var admin = Admin(org, "b21_omit");

        using var response = await admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Post, $"/api/config/{org}/absence-types/visibility", """{ "isHidden": true }"""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertNothingStoredAsync(org);
    }

    /// <summary>
    /// <b>RED.</b> B-21: hiding "CARE_DAY" stores the row, one event and one audit row with the actor and the
    /// organisation. <b>Red conditions</b> (today): the row is stored, but there is no event ("Expected: 1, Actual: 0").
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task HidingAKnownType_StoresRowEventAndOneAuditRow()
    {
        const string org = "B21HIDE";
        await SeedOrgAsync(org);
        using var admin = Admin(org, "b21_hide");

        await AssertStoredAsync(admin, org, "CARE_DAY", hidden: true);

        Assert.Equal((true, "b21_hide"), await ReadRowAsync(org, "CARE_DAY"));
        var payload = Assert.Single(await EventsAsync(org));
        Assert.Equal(org, payload.GetProperty("orgId").GetString());
        Assert.Equal("CARE_DAY", payload.GetProperty("absenceType").GetString());
        Assert.True(payload.GetProperty("isHidden").GetBoolean());
        var audit = Assert.Single(await AuditAsync(org));
        Assert.Equal("b21_hide", audit.ActorId);
        Assert.Equal("TENANT_TARGETED", audit.VisibilityScope);
        Assert.Equal("CARE_DAY", audit.TargetResourceId);
        Assert.Equal(
            new[] { "absenceType", "isHidden", "orgId" },
            audit.Details.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal));
        Assert.Equal(org, audit.Details.GetProperty("orgId").GetString());
        Assert.Equal("CARE_DAY", audit.Details.GetProperty("absenceType").GetString());
        Assert.True(audit.Details.GetProperty("isHidden").GetBoolean());
    }

    /// <summary>
    /// <b>RED.</b> B-21 and K3: hiding what is already hidden answers 200 and writes nothing (a second admin's name does
    /// not replace the first's). Showing it again is a change: a second event and audit row. <b>Red conditions</b> (today):
    /// no event after the first hide ("Expected: 1, Actual: 0"). Mutation M13 (the event written although nothing changed):
    /// two events after the second hide.
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task HidingAgain_WritesNothing_AndShowingIsASecondChange()
    {
        const string org = "B21AGAIN";
        await SeedOrgAsync(org);
        using var first = Admin(org, "b21_again_first");
        using var second = Admin(org, "b21_again_second");
        await AssertStoredAsync(first, org, "CARE_DAY", hidden: true);
        Assert.Single(await EventsAsync(org));
        var setAt = await ReadSetAtAsync(org, "CARE_DAY");

        await AssertStoredAsync(second, org, "CARE_DAY", hidden: true);

        Assert.Single(await EventsAsync(org));
        Assert.Single(await AuditAsync(org));
        Assert.Equal((true, "b21_again_first"), await ReadRowAsync(org, "CARE_DAY"));
        Assert.Equal(setAt, await ReadSetAtAsync(org, "CARE_DAY"));

        await AssertStoredAsync(second, org, "CARE_DAY", hidden: false);

        var events = await EventsAsync(org);
        Assert.Equal(2, events.Count);
        Assert.False(events[1].GetProperty("isHidden").GetBoolean());
        var auditRows = await AuditAsync(org);
        Assert.Equal(2, auditRows.Count);
        Assert.False(auditRows[1].Details.GetProperty("isHidden").GetBoolean());
        Assert.Equal((false, "b21_again_second"), await ReadRowAsync(org, "CARE_DAY"));
    }

    /// <summary>
    /// <b>RED.</b> K3: "show" for a type that was never hidden answers 200 and writes nothing, not even a row.
    /// <b>Red conditions</b> (today): a row with <c>is_hidden = false</c> is inserted ("Expected: 0, Actual: 1").
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task ShowingANeverHiddenType_WritesNothing()
    {
        const string org = "B21NEVER";
        await SeedOrgAsync(org);
        using var admin = Admin(org, "b21_never");

        await AssertStoredAsync(admin, org, "CARE_DAY", hidden: false);

        await AssertNothingStoredAsync(org);
    }

    /// <summary>
    /// <b>RED.</b> B-21: two equal hides at the same moment, on a type with no row yet, give one event and one audit row.
    /// Both requests are held at the table until PostgreSQL shows both waiting; a read-then-write implementation has read
    /// "not hidden" twice by then and gives two. <b>Red conditions</b> (today): no event at all ("Expected: 1, Actual: 0").
    /// Mutation M13 gives two.
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task TwoEqualHidesAtOnce_GiveOneEventAndOneAuditRow()
    {
        const string org = "B21RACE1";
        await SeedOrgAsync(org);

        await SendTwoAtOnceAsync(org, "CARE_DAY", firstHidden: true, secondHidden: true);

        Assert.Single(await EventsAsync(org));
        Assert.Single(await AuditAsync(org));
        Assert.True((await ReadRowAsync(org, "CARE_DAY"))!.Value.IsHidden);
    }

    /// <summary>
    /// <b>RED.</b> B-21, the other direction: two equal "show" writes at once on a hidden type give one event
    /// (<c>isHidden: false</c>). <b>Red conditions</b> (today): no event ("Expected: 1, Actual: 0"). Mutation M13 gives two.
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task TwoEqualShowsAtOnce_GiveOneEventAndOneAuditRow()
    {
        const string org = "B21RACE2";
        await SeedOrgAsync(org);
        await ExecuteAsync(
            "INSERT INTO absence_type_visibility (org_id, absence_type, is_hidden, set_by) VALUES ('B21RACE2', 'CARE_DAY', TRUE, 'b21_seed')");

        await SendTwoAtOnceAsync(org, "CARE_DAY", firstHidden: false, secondHidden: false);

        var payload = Assert.Single(await EventsAsync(org));
        Assert.False(payload.GetProperty("isHidden").GetBoolean());
        Assert.Single(await AuditAsync(org));
        Assert.False((await ReadRowAsync(org, "CARE_DAY"))!.Value.IsHidden);
    }

    /// <summary>
    /// <b>RED.</b> B-21: if the event cannot be stored, neither is the row (nor the audit row). A trigger refuses the
    /// outbox insert for this organisation's stream only; with it removed the same request succeeds (the control).
    /// <b>Red conditions</b> (today): no event is written, so the trigger never fires and the answer is 200.
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task EventThatCannotBeStored_LeavesNoRow()
    {
        const string org = "B21EVT";
        await SeedOrgAsync(org);
        await ExecuteAsync(
            "CREATE FUNCTION b21_reject() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'b21 rejected'; END $$");
        await ExecuteAsync(
            "CREATE TRIGGER b21_evt BEFORE INSERT ON outbox_events FOR EACH ROW WHEN (NEW.stream_id = 'org-B21EVT') EXECUTE FUNCTION b21_reject()");

        await AssertRejectedByTheDatabaseThenAcceptedAsync(org, "DROP TRIGGER b21_evt ON outbox_events");
    }

    /// <summary>
    /// <b>RED.</b> K3: row, event and audit row are one transaction, so a refused audit row leaves neither row nor event.
    /// <b>Red conditions</b> (today): no audit row is written, so the trigger never fires and the answer is 200.
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task AuditRowThatCannotBeStored_LeavesNoRowAndNoEvent()
    {
        const string org = "B21AUD";
        await SeedOrgAsync(org);
        await ExecuteAsync(
            "CREATE FUNCTION b21_reject_audit() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'b21 rejected'; END $$");
        await ExecuteAsync(
            "CREATE TRIGGER b21_aud BEFORE INSERT ON audit_projection FOR EACH ROW WHEN (NEW.target_org_id = 'B21AUD') EXECUTE FUNCTION b21_reject_audit()");

        await AssertRejectedByTheDatabaseThenAcceptedAsync(org, "DROP TRIGGER b21_aud ON audit_projection");
    }

    /// <summary>
    /// <b>GUARD.</b> B-21: an administrator of another organisation gets 403, also with an unknown type (K3: the 400 comes
    /// after the 403), and nothing is stored. Control: the organisation's own administrator gets 200 for the same write.
    /// Mutations: remove the scope check (200 for the stranger); move the unknown-type check before it (400).
    /// </summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public async Task AnotherOrganisationsAdmin_Gets403_AlsoForAnUnknownType()
    {
        const string org = "B21FORB";
        await SeedOrgAsync(org);
        await SeedOrgAsync("B21OTHER");
        using var stranger = Admin("B21OTHER", "b21_stranger");
        using var own = Admin(org, "b21_own");

        using (var known = await PostAsync(stranger, org, "CARE_DAY", hidden: true))
            Assert.Equal(HttpStatusCode.Forbidden, known.StatusCode);
        using (var unknown = await PostAsync(stranger, org, "CAREDAY", hidden: true))
            Assert.Equal(HttpStatusCode.Forbidden, unknown.StatusCode);
        await AssertNothingStoredAsync(org);

        using var control = await PostAsync(own, org, "CARE_DAY", hidden: true);
        Assert.Equal(HttpStatusCode.OK, control.StatusCode);
        Assert.Equal((true, "b21_own"), await ReadRowAsync(org, "CARE_DAY"));
    }

    /// <summary>
    /// <b>RED</b> against the code before 15611. K3: a hide and a show sent at once on a stored, hidden row give one change
    /// (the hide lands first and changes nothing) or two (the show lands first): as many events as audit rows, and the last
    /// event says what the stored row says. <b>Red conditions</b>: no event at all (before 15611); an event without its audit
    /// row; or a write that changes the row without an event, so the last event and the row disagree. It does not catch M13
    /// (the extra event of a hide that changed nothing is followed by the show's).
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task OppositeChangesAtOnce_EventsMatchAuditRowsAndTheStoredRow()
    {
        const string org = "B21RACE3";
        await SeedOrgAsync(org);
        await ExecuteAsync(
            "INSERT INTO absence_type_visibility (org_id, absence_type, is_hidden, set_by) VALUES ('B21RACE3', 'CARE_DAY', TRUE, 'b21_seed')");

        await SendTwoAtOnceAsync(org, "CARE_DAY", firstHidden: true, secondHidden: false);

        var events = await EventsAsync(org);
        Assert.InRange(events.Count, 1, 2);
        Assert.Equal(events.Count, (await AuditAsync(org)).Count);
        Assert.Equal((await ReadRowAsync(org, "CARE_DAY"))!.Value.IsHidden, events[^1].GetProperty("isHidden").GetBoolean());
    }

    // ─────────────────────────────── requests ───────────────────────────────

    private HttpClient Admin(string org, string actorId)
        => SpecRuntimeTestSupport.CreateLocalAdminClient(_db.Factory, actorId, org);

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string org, string type, bool hidden)
        => client.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Post, $"/api/config/{org}/absence-types/visibility",
            $$"""{ "absenceType": "{{type}}", "isHidden": {{(hidden ? "true" : "false")}} }"""));

    private static async Task AssertStoredAsync(HttpClient client, string org, string type, bool hidden)
    {
        using var response = await PostAsync(client, org, type, hidden);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var echo = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(org, echo.GetProperty("orgId").GetString());
        Assert.Equal(type, echo.GetProperty("absenceType").GetString());
        Assert.Equal(hidden, echo.GetProperty("isHidden").GetBoolean());
    }

    /// <summary>An unhandled database error reaches the test host's client as a 500 or as an exception.</summary>
    private async Task AssertRejectedByTheDatabaseThenAcceptedAsync(string org, string dropTrigger)
    {
        using var admin = Admin(org, "b21_" + org);
        HttpResponseMessage? refused = null;
        try
        {
            refused = await PostAsync(admin, org, "CARE_DAY", hidden: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The database's refusal surfaced as an exception; the stored state below is what counts.
        }
        if (refused is not null)
        {
            using (refused)
                Assert.True((int)refused.StatusCode >= 500,
                    $"expected a failure because the database refused a write, but the answer was {(int)refused.StatusCode}");
        }
        await AssertNothingStoredAsync(org);

        await ExecuteAsync(dropTrigger);
        await AssertStoredAsync(admin, org, "CARE_DAY", hidden: true);
        Assert.Single(await EventsAsync(org));
        Assert.Single(await AuditAsync(org));
    }

    private async Task SendTwoAtOnceAsync(string org, string type, bool firstHidden, bool secondHidden)
    {
        using var one = Admin(org, "b21_one_" + org);
        using var two = Admin(org, "b21_two_" + org);
        await using var blocker = new NpgsqlConnection(_db.ConnectionString);
        await blocker.OpenAsync();
        await using var tx = await blocker.BeginTransactionAsync();
        // EXCLUSIVE lets reads through and holds every write, so an implementation that reads first has read by now.
        await using (var lockCmd = new NpgsqlCommand("LOCK TABLE absence_type_visibility IN EXCLUSIVE MODE", blocker, tx))
            await lockCmd.ExecuteNonQueryAsync();

        var first = PostAsync(one, org, type, firstHidden);
        var second = PostAsync(two, org, type, secondHidden);
        await WaitForTwoWaitingRequestsAsync(first, second);
        await tx.CommitAsync();

        using var a = await first.WaitAsync(WaitLimit);
        using var b = await second.WaitAsync(WaitLimit);
        Assert.Equal(HttpStatusCode.OK, a.StatusCode);
        Assert.Equal(HttpStatusCode.OK, b.StatusCode);
    }

    private async Task WaitForTwoWaitingRequestsAsync(Task first, Task second)
    {
        var deadline = DateTime.UtcNow + WaitLimit;
        await using var conn = new NpgsqlConnection(_db.ConnectionString);
        await conn.OpenAsync();
        while (true)
        {
            await using (var cmd = new NpgsqlCommand(
                "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' " +
                "AND pid <> pg_backend_pid() AND query ILIKE '%absence_type_visibility%'", conn))
            {
                if ((long)(await cmd.ExecuteScalarAsync())! >= 2)
                    return;
            }
            if (first.IsCompleted || second.IsCompleted)
                Assert.Fail("A request finished while the test held the table: it never waited, so no race was forced.");
            if (DateTime.UtcNow >= deadline)
                Assert.Fail($"Timed out after {WaitLimit.TotalSeconds:0} s waiting for both requests to wait on a lock in a statement on absence_type_visibility.");
            await Task.Delay(25);
        }
    }

    // ─────────────────────────────── database ───────────────────────────────

    private async Task AssertNothingStoredAsync(string org)
    {
        Assert.Equal(0L, await CountAsync("SELECT count(*) FROM absence_type_visibility WHERE org_id = @v", org));
        Assert.Equal(0L, await CountAsync("SELECT count(*) FROM outbox_events WHERE stream_id = @v", "org-" + org));
        Assert.Equal(0L, await CountAsync("SELECT count(*) FROM audit_projection WHERE target_org_id = @v", org));
    }

    private async Task<long> CountAsync(string sql, string value)
    {
        await using var conn = new NpgsqlConnection(_db.ConnectionString);
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): the SQL text is written in the tests; values go in as parameters.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        cmd.Parameters.AddWithValue("v", value);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<(bool IsHidden, string SetBy)?> ReadRowAsync(string org, string type)
    {
        await using var conn = new NpgsqlConnection(_db.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT is_hidden, set_by FROM absence_type_visibility WHERE org_id = @o AND absence_type = @t", conn);
        cmd.Parameters.AddWithValue("o", org);
        cmd.Parameters.AddWithValue("t", type);
        await using var reader = await cmd.ExecuteReaderAsync();
        return await reader.ReadAsync() ? (reader.GetBoolean(0), reader.GetString(1)) : null;
    }

    private async Task<DateTime> ReadSetAtAsync(string org, string type)
    {
        await using var conn = new NpgsqlConnection(_db.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT set_at FROM absence_type_visibility WHERE org_id = @o AND absence_type = @t", conn);
        cmd.Parameters.AddWithValue("o", org);
        cmd.Parameters.AddWithValue("t", type);
        return (DateTime)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<List<JsonElement>> EventsAsync(string org)
    {
        await using var conn = new NpgsqlConnection(_db.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT event_payload::text FROM outbox_events WHERE stream_id = @s AND event_type = @t ORDER BY outbox_id", conn);
        cmd.Parameters.AddWithValue("s", "org-" + org);
        cmd.Parameters.AddWithValue("t", EventName);
        await using var reader = await cmd.ExecuteReaderAsync();
        var payloads = new List<JsonElement>();
        while (await reader.ReadAsync())
            payloads.Add(JsonDocument.Parse(reader.GetString(0)).RootElement.Clone());
        return payloads;
    }

    private async Task<List<(string? ActorId, string VisibilityScope, string? TargetResourceId, JsonElement Details)>> AuditAsync(string org)
    {
        await using var conn = new NpgsqlConnection(_db.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT actor_id, visibility_scope, target_resource_id, details::text FROM audit_projection " +
            "WHERE target_org_id = @o AND event_type = @t ORDER BY outbox_id", conn);
        cmd.Parameters.AddWithValue("o", org);
        cmd.Parameters.AddWithValue("t", EventName);
        await using var reader = await cmd.ExecuteReaderAsync();
        var rows = new List<(string?, string, string?, JsonElement)>();
        while (await reader.ReadAsync())
            rows.Add((reader.IsDBNull(0) ? null : reader.GetString(0), reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2), JsonDocument.Parse(reader.GetString(3)).RootElement.Clone()));
        return rows;
    }

    private async Task SeedOrgAsync(string org)
    {
        await using var conn = new NpgsqlConnection(_db.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO organizations (org_id, org_name, org_type, parent_org_id,
                                       materialized_path, agreement_code, ok_version)
            VALUES (@o, @o, 'ORGANISATION', NULL, '/' || @o || '/', 'AC', 'OK24')
            ON CONFLICT DO NOTHING
            """, conn);
        cmd.Parameters.AddWithValue("o", org);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var conn = new NpgsqlConnection(_db.ConnectionString);
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): the SQL text is written in the tests.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        await cmd.ExecuteNonQueryAsync();
    }
}
