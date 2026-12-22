using System.Net;
using System.Text.Json;
using Npgsql;
using StatsTid.Tests.Regression.Payroll;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S152 / TASK-15230 (AC-13), the implementer's own facts: the publish race both ways round, two writes at once,
/// the order of the refusals, the archived row with nothing ACTIVE (S152 wave-0 ruling 2), and the history a
/// successful write leaves. Docker-gated: CI-verified, never locally green.
/// </summary>
[Trait("Category", "Docker")]
public sealed class AgreementQuotaRuleTests : AgreementQuotaFixture
{
    /// <summary>
    /// A publish of one draft holds its locks, uncommitted, while the other draft writes a quota. The write
    /// waits, and once the publish commits it is refused; nothing is stored.
    /// <para><b>Red conditions</b> (mutation): remove the rule's <c>LockKeyAsync</c> call: "the {write} never
    /// waited for the publish".</para>
    /// </summary>
    [Theory]
    [Trait("S152", "GATE")]
    [InlineData("create")]
    [InlineData("change")]
    [InlineData("delete")]
    public async Task WriteDuringAPublish_WaitsThenIsRefused(string write)
    {
        using var client = AdminAt(Today);
        var code = UniqueCode("Q_RACE_");
        var (first, firstVersion) = await CreateDraftAsync(client, ConfigBody(code));
        var (second, _) = await CreateDraftAsync(client, ConfigBody(code));
        var quota = await CreateQuotaAsync(client, second, Quota("CHILD_SICK"), "second draft creates");
        var before = await QuotaStateAsync(code);

        await using var side = Db.Create();
        await side.OpenAsync();
        await using var sideTx = await side.BeginTransactionAsync();
        await ConfigRepo.PublishAsync(side, sideTx, first, firstVersion, DateOnly.Parse(PreviousMonday), "tester");

        var request = write switch
        {
            "create" => SendAsync(client, HttpMethod.Post, ChildUrl(second), Quota("CARE_DAY")),
            "change" => SendAsync(client, HttpMethod.Put, ChildUrl(second, quota), Quota("CHILD_SICK", annualQuota: 9m), 1),
            _ => SendAsync(client, HttpMethod.Delete, ChildUrl(second, quota), ifMatch: 1),
        };
        var waited = await WaitsOnRowOfAsync("agreement_configs", request);
        await sideTx.CommitAsync();

        using var response = await request;
        Assert.True(waited, $"the {write} never waited for the publish (answer: {(int)response.StatusCode})");
        var root = await ExpectAsync(response, HttpStatusCode.Conflict, write);
        Assert.Equal(first, root.GetProperty("activeConfigId").GetGuid());
        Assert.Equal(before, await QuotaStateAsync(code));
    }

    /// <summary>
    /// The other way round: a change that may still edit holds the key lock (it is stopped at its quota row, which
    /// the test holds) while the same key's other draft is published. The publish waits. Released, the change is
    /// stored, the publish succeeds, and the draft that made the change may edit no more.
    /// <para><b>Red conditions</b> (mutation): commit the rule's transaction and begin a new one before the write:
    /// "the publish never waited for the change".</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task PublishDuringAWrite_WaitsThenBothStand()
    {
        using var client = AdminAt(Today);
        var code = UniqueCode("Q_RACE2_");
        var (first, firstVersion) = await CreateDraftAsync(client, ConfigBody(code));
        var (second, _) = await CreateDraftAsync(client, ConfigBody(code));
        var quota = await CreateQuotaAsync(client, second, Quota("CHILD_SICK"), "second draft creates");

        await using var side = Db.Create();
        await side.OpenAsync();
        await using var sideTx = await side.BeginTransactionAsync();
        await HoldQuotaRowAsync(side, sideTx, quota);

        var change = SendAsync(client, HttpMethod.Put, ChildUrl(second, quota), Quota("CHILD_SICK", annualQuota: 9m), 1);
        var changeWaited = await WaitsOnRowOfAsync("entitlement_configs", change);
        var publish = PublishAsync(client, first, firstVersion, PreviousMonday);
        var publishWaited = await WaitsOnRowOfAsync("agreement_configs", publish);
        await sideTx.CommitAsync();

        using var changed = await change;
        using var published = await publish;
        Assert.True(changeWaited, "the change never waited at its quota row");
        Assert.True(publishWaited, "the publish never waited for the change");
        await ExpectAsync(changed, HttpStatusCode.OK, "change");
        await ExpectAsync(published, HttpStatusCode.OK, "publish");

        Assert.Equal("rows=[CHILD_SICK:9:0:1:-:v2:open] audit=2 events=2", await QuotaStateAsync(code));
        Assert.Equal("ACTIVE", await StatusOfConfigAsync(first));
        Assert.False(await ReadOnlyFlagAsync(client, first));
        await AssertMayNotEditAsync(client, second, code, quota, "CHILD_SICK", 2, first, "draft after the publish");
    }

    /// <summary>
    /// Two drafts change the same quota at the same moment, both holding version 1. The first to hold the locks
    /// succeeds, the other gets 412, and only one change is stored and recorded.
    /// <para><b>Red conditions</b> (mutation): skip the version comparison in
    /// <c>EntitlementConfigRepository.SupersedeAndCreateAsync</c>: "second change: expected 412".</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task TwoChangesAtOnce_SameVersion_OneStored_TheOther412()
    {
        using var client = AdminAt(Today);
        var code = UniqueCode("Q_BOTH_");
        var (first, _) = await CreateDraftAsync(client, ConfigBody(code));
        var (second, _) = await CreateDraftAsync(client, ConfigBody(code));
        var quota = await CreateQuotaAsync(client, first, Quota("CHILD_SICK"), "first draft creates");

        await using var side = Db.Create();
        await side.OpenAsync();
        await using var sideTx = await side.BeginTransactionAsync();
        await HoldQuotaRowAsync(side, sideTx, quota);

        var one = SendAsync(client, HttpMethod.Put, ChildUrl(first, quota), Quota("CHILD_SICK", annualQuota: 7m), 1);
        var oneWaited = await WaitsOnRowOfAsync("entitlement_configs", one);
        var two = SendAsync(client, HttpMethod.Put, ChildUrl(second, quota), Quota("CHILD_SICK", annualQuota: 8m), 1);
        var twoWaited = await WaitsOnRowOfAsync("agreement_configs", two);
        await sideTx.CommitAsync();

        using var oneAnswer = await one;
        using var twoAnswer = await two;
        Assert.True(oneWaited, "the first change never waited at the quota row");
        Assert.True(twoWaited, "the second change never waited for the first");
        await ExpectAsync(oneAnswer, HttpStatusCode.OK, "first change");
        var root = await ExpectAsync(twoAnswer, HttpStatusCode.PreconditionFailed, "second change");
        Assert.Equal(1L, root.GetProperty("expectedVersion").GetInt64());
        Assert.Equal(2L, root.GetProperty("actualVersion").GetInt64());
        Assert.Equal("rows=[CHILD_SICK:7:0:1:-:v2:open] audit=2 events=2", await QuotaStateAsync(code));
    }

    /// <summary>
    /// The history of successful writes on the agreement's own route: a create, a change the same day, a change
    /// the next day (two emissions: the old row closed, the new one created) and a delete. Each leaves its audit
    /// row, its event and that event's audit projection.
    /// <para><b>Red conditions</b> (mutation): remove any one <c>AppendAuditAsync</c>, or one emission's
    /// <c>EnqueueAndReturnIdAsync</c> with its <c>auditRepo.InsertAsync</c>, or that insert alone: the matching
    /// line of the audit or the event list is missing or reads "no projection".</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task SuccessfulWrites_LeaveAuditRowEventAndProjection()
    {
        // Both hosts boot before anything is seeded (the fixture's boot-order rule).
        using var client = AdminAt(Today);
        using var nextDay = AdminAt(Today.AddDays(1));
        var code = UniqueCode("Q_HIST_");
        var (draft, _) = await CreateDraftAsync(client, ConfigBody(code));

        var old = await CreateQuotaAsync(client, draft, Quota("CHILD_SICK", annualQuota: 2m), "create");
        using (var sameDay = await SendAsync(client, HttpMethod.Put, ChildUrl(draft, old), Quota("CHILD_SICK", annualQuota: 3m), 1))
            await ExpectAsync(sameDay, HttpStatusCode.OK, "change the same day");
        Guid successor;
        using (var later = await SendAsync(nextDay, HttpMethod.Put, ChildUrl(draft, old), Quota("CHILD_SICK", annualQuota: 4m), 2))
            successor = (await ExpectAsync(later, HttpStatusCode.OK, "change the next day")).GetProperty("configId").GetGuid();
        Assert.NotEqual(old, successor);
        using (var delete = await SendAsync(nextDay, HttpMethod.Delete, ChildUrl(draft, successor), ifMatch: 1))
            await ExpectAsync(delete, HttpStatusCode.NoContent, "delete");

        const string actor = "s148_dated_gadmin";
        var audit = await ScalarAsync<string>(
            """
            SELECT string_agg(concat_ws(' ', action, config_id,
                'v' || COALESCE(version_before::text, '-') || '>' || version_after,
                'quota ' || COALESCE(trim_scale((previous_data->>'AnnualQuota')::numeric)::text, '-')
                    || '>' || COALESCE(trim_scale((new_data->>'AnnualQuota')::numeric)::text, '-'),
                actor_id), E'\n' ORDER BY audit_id)
            FROM entitlement_config_audit WHERE agreement_code = @code
            """, ("code", code));
        Assert.Equal(string.Join('\n',
            $"CREATED {old} v->1 quota ->2 {actor}",
            $"UPDATED {old} v1>2 quota 2>3 {actor}",
            $"SUPERSEDED {old} v2>2 quota 3>- {actor}",
            $"CREATED {successor} v->1 quota ->4 {actor}",
            $"DELETED {successor} v1>1 quota 4>- {actor}"), audit);

        var events = await ScalarAsync<string>(
            """
            SELECT string_agg(concat_ws(' ', e.event_type, e.event_payload->>'configId',
                'quota ' || COALESCE(trim_scale((e.event_payload->>'annualQuota')::numeric)::text, '-'),
                CASE WHEN p.event_id IS NULL THEN 'no projection'
                     ELSE concat_ws(' ', 'projected', p.event_type, p.target_resource_id, p.actor_id) END),
                E'\n' ORDER BY e.outbox_id)
            FROM outbox_events e
            LEFT JOIN audit_projection p ON p.event_id = e.event_id AND p.outbox_id = e.outbox_id
            WHERE e.stream_id = @stream
            """, ("stream", $"entitlement-config-CHILD_SICK-{code}-{Ok26}"));
        string Event(string type, Guid id, string quota) => $"{type} {id} quota {quota} projected {type} {id} {actor}";
        Assert.Equal(string.Join('\n',
            Event("EntitlementConfigCreated", old, "2"),
            Event("EntitlementConfigCreated", old, "3"),
            Event("EntitlementConfigSuperseded", old, "-"),
            Event("EntitlementConfigCreated", successor, "4"),
            Event("EntitlementConfigSoftDeleted", successor, "-")), events);
    }

    /// <summary>
    /// The read-only refusal comes before the number checks and before the If-Match check, and the number checks
    /// and the changed start month come before the version.
    /// <para><b>Red conditions</b> (mutation): move the number checks above the rule: "read-only and -5:
    /// expected 409, got 400"; move the start-month check below the write: "changed start month and an old
    /// version: expected 422, got 412".</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task RefusalOrder_ReadOnly_ThenNumbers_ThenVersion()
    {
        using var client = AdminAt(Today);
        var code = UniqueCode("Q_ORDER_");
        var (active, version) = await CreateDraftAsync(client, ConfigBody(code));
        var quota = await CreateQuotaAsync(client, active, Quota("CHILD_SICK"), "lone draft creates");
        await PublishOkAsync(client, active, version, PreviousMonday);
        var (draft, _) = await CreateDraftAsync(client, ConfigBody(code));

        using (var create = await SendAsync(client, HttpMethod.Post, ChildUrl(draft), Quota("CARE_DAY", annualQuota: -5m)))
            await ExpectAsync(create, HttpStatusCode.Conflict, "read-only and -5");
        using (var change = await SendAsync(client, HttpMethod.Put, ChildUrl(draft, quota), Quota("CHILD_SICK", annualQuota: -5m)))
            await ExpectAsync(change, HttpStatusCode.Conflict, "read-only, -5 and no If-Match");
        using (var delete = await SendAsync(client, HttpMethod.Delete, ChildUrl(draft, quota)))
            await ExpectAsync(delete, HttpStatusCode.Conflict, "read-only and no If-Match");
        using (var stale = await SendAsync(client, HttpMethod.Put, ChildUrl(active, quota), Quota("CHILD_SICK", annualQuota: -5m), 99))
            await ExpectAsync(stale, HttpStatusCode.BadRequest, "-5 and an old version");
        using (var month = await SendAsync(client, HttpMethod.Put, ChildUrl(active, quota), Quota("CHILD_SICK", resetMonth: 2), 99))
            await ExpectAsync(month, HttpStatusCode.UnprocessableEntity, "changed start month and an old version");
        using (var old = await SendAsync(client, HttpMethod.Put, ChildUrl(active, quota), Quota("CHILD_SICK"), 99))
            await ExpectAsync(old, HttpStatusCode.PreconditionFailed, "an old version alone");
    }

    /// <summary>
    /// A quota type deleted today cannot be created again the same day: 412 with the code the screen explains it
    /// by, and the refusal stores nothing.
    /// <para><b>Red conditions</b>: without the route's <c>code</c> member the body's names differ (no "code").</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task CreateAgainTheDayItWasDeleted_412QuotaTypeClosedToday_NothingWritten()
    {
        using var client = AdminAt(Today);
        var code = UniqueCode("Q_AGAIN_");
        var (draft, _) = await CreateDraftAsync(client, ConfigBody(code));
        var quota = await CreateQuotaAsync(client, draft, Quota("CHILD_SICK"), "create");
        using (var delete = await SendAsync(client, HttpMethod.Delete, ChildUrl(draft, quota), ifMatch: 1))
            await ExpectAsync(delete, HttpStatusCode.NoContent, "delete");
        var before = await QuotaStateAsync(code);

        using var again = await SendAsync(client, HttpMethod.Post, ChildUrl(draft), Quota("CHILD_SICK"));
        var root = await ExpectAsync(again, HttpStatusCode.PreconditionFailed, "create again");

        Assert.Equal(new[] { "error", "code", "message" }, root.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal("quota_type_closed_today", root.GetProperty("code").GetString());
        Assert.Equal(before, await QuotaStateAsync(code));
    }

    /// <summary>
    /// An archived row never edits its quotas, also when nothing is ACTIVE; <c>activeConfigId</c> is then null.
    /// <para><b>Red conditions</b> (mutation): let any row edit when none is ACTIVE: "archived row: expected 409,
    /// got 201".</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task ArchivedRow_NothingActive_Refused_ActiveConfigIdIsNull()
    {
        using var client = AdminAt(Today);
        var code = UniqueCode("Q_ARCH_");
        var (archived, version) = await CreateDraftAsync(client, ConfigBody(code));
        using (var archive = await SendAsync(client, HttpMethod.Post, $"/api/agreement-configs/{archived}/archive", ifMatch: version))
            await ExpectAsync(archive, HttpStatusCode.OK, "archive of the draft");

        using var create = await SendAsync(client, HttpMethod.Post, ChildUrl(archived), Quota("CARE_DAY"));
        var root = await ExpectAsync(create, HttpStatusCode.Conflict, "archived row");

        Assert.Equal("entitlements_read_only", root.GetProperty("error").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("activeConfigId").ValueKind);
        Assert.True(await ReadOnlyFlagAsync(client, archived));
    }

    private static async Task HoldQuotaRowAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid quotaId)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT 1 FROM entitlement_configs WHERE config_id = @id FOR UPDATE", conn, tx);
        cmd.Parameters.AddWithValue("id", quotaId);
        Assert.NotNull(await cmd.ExecuteScalarAsync());
    }

    /// <summary>True once a backend waits on a lock in a <c>SELECT … FOR UPDATE</c> of <paramref name="table"/>;
    /// false when <paramref name="request"/> finishes first or 30 seconds pass.</summary>
    private Task<bool> WaitsOnRowOfAsync(string table, Task request)
        => PriorMonthExportRaceTests.WaitUntilAsync(
            () => ScalarAsync<bool>(
                """
                SELECT EXISTS (
                    SELECT 1 FROM pg_stat_activity
                    WHERE pid <> pg_backend_pid()
                      AND datname = current_database()
                      AND wait_event_type = 'Lock'
                      AND query ILIKE '%FROM ' || @table || '%FOR UPDATE%')
                """, ("table", table)),
            TimeSpan.FromSeconds(30), () => request.IsCompleted);
}
