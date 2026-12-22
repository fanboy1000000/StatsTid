using System.Net;
using System.Text.Json;
using Npgsql;
using StatsTid.Tests.Regression.Payroll;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S152 / TASK-15230 (AC-13), the implementer's own facts: the publish race, the order of the refusals and the
/// archived row with nothing ACTIVE (S152 wave-0 ruling 2). Docker-gated: CI-verified, never locally green.
/// </summary>
[Trait("Category", "Docker")]
public sealed class AgreementQuotaRuleTests : AgreementQuotaFixture
{
    /// <summary>
    /// A publish of one draft holds its locks, uncommitted, while the other draft writes a quota. The write
    /// waits, and once the publish commits it is refused; nothing is stored.
    /// <para><b>Red conditions</b> (mutation): drop <c>FOR UPDATE</c> from the rule's lock statement: "the
    /// {write} never waited for the publish".</para>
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
        var waited = await PriorMonthExportRaceTests.WaitUntilAsync(async () =>
        {
            await using var conn = new NpgsqlConnection(ConnectionString);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """
                SELECT EXISTS (
                    SELECT 1 FROM pg_stat_activity
                    WHERE pid <> pg_backend_pid()
                      AND datname = current_database()
                      AND wait_event_type = 'Lock'
                      AND query ILIKE '%FROM agreement_configs%FOR UPDATE%')
                """, conn);
            return await cmd.ExecuteScalarAsync() is true;
        }, TimeSpan.FromSeconds(30), () => request.IsCompleted);
        await sideTx.CommitAsync();

        using var response = await request;
        Assert.True(waited, $"the {write} never waited for the publish (answer: {(int)response.StatusCode})");
        var root = await ExpectAsync(response, HttpStatusCode.Conflict, write);
        Assert.Equal(first, root.GetProperty("activeConfigId").GetGuid());
        Assert.Equal(before, await QuotaStateAsync(code));
    }

    /// <summary>
    /// The read-only refusal comes before the number checks and before the If-Match check, and the number checks
    /// come before the version.
    /// <para><b>Red conditions</b> (mutation): move the number checks above the rule: "read-only and -5:
    /// expected 409, got 400".</para>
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
}
