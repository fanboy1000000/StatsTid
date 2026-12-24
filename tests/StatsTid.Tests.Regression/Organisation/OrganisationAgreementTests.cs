using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using StatsTid.Tests.Regression.Config;
using StatsTid.Tests.Regression.UserAgreementCode;

namespace StatsTid.Tests.Regression.Organisation;

/// <summary>
/// S157 / TASK-15707 (REF criteria 30 to 33, plan contract K10; QUAL-367) — an organisation's agreement,
/// the pair of agreement code and OK version, must be one that is published and in force on today's
/// Copenhagen date. HTTP and SQL only. The host's clock stands at 24 December 2026, a day of OK26, so a
/// check that takes the OK version from the date (not the one to be stored) gives a different answer.
///
/// <para>
/// One database and the fixture of <see cref="AdminEndpointsAgreementCodeCheckTests"/>; every fact makes
/// its own organisations and its own agreement codes.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class OrganisationAgreementTests : IClassFixture<AgreementCodeCheckFixture>
{
    private const string Today = "24-12-2026";
    private const string Orgs = "/api/admin/organizations";
    private const string BlankMessage = "Overenskomsten må ikke være tom.";
    private static readonly TimeSpan LockWaitLimit = TimeSpan.FromSeconds(30);

    private readonly AgreementCodeCheckFixture _fx;

    public OrganisationAgreementTests(AgreementCodeCheckFixture fx) => _fx = fx;

    // ═════════════════════════════════════════════════════════════════════
    // 30 — creation
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>Red conditions.</b> Today creation asks only about the OK version:
    /// <c>Expected: BadRequest, Actual: Created</c>. The draft row also fails a check that accepts drafts,
    /// the row published from 2027 one that does not look at today's date.
    /// </summary>
    [Theory]
    [Trait("S157", "RED")]
    [InlineData("HKK")]
    [InlineData("draft")]
    [InlineData("from2027")]
    public async Task CreateWithACodeNotInForce_IsRefused_AndNothingIsStored(string kind)
    {
        var code = kind switch
        {
            "draft" => AgreementCodeCheckFixture.DraftOnlyCode,
            "from2027" => NewCode(),
            _ => kind,
        };
        if (kind == "from2027")
            await _fx.InsertConfigAsync(code, "OK26", new DateOnly(2027, 1, 1));
        var client = Admin();
        var before = await SnapshotAsync();

        using var rsp = await client.PostAsJsonAsync(Orgs,
            new { orgName = "15707 " + kind, orgType = "MAO", agreementCode = code, okVersion = "OK26" });

        await AssertNotInForceAsync(rsp, code, "OK26");
        Assert.Equal(before, await SnapshotAsync());
    }

    /// <summary>
    /// "HK", no code and a blank code (which means AC) are created. <b>Red conditions</b> (GUARD): a check
    /// that refuses a published code, or that checks the blank code before the default, answers 400.
    /// </summary>
    [Theory]
    [Trait("S157", "GUARD")]
    [InlineData("HK", "HK/OK24")]
    [InlineData(null, "AC/OK24")]
    [InlineData("", "AC/OK24")]
    [InlineData("   ", "AC/OK24")]
    public async Task CreateWithAPublishedCodeOrNone_IsAccepted(string? sent, string stored)
    {
        var client = Admin();
        object body = sent is null
            ? new { orgName = "15707 none", orgType = "MAO" }
            : new { orgName = "15707 code", orgType = "MAO", agreementCode = sent };

        using var rsp = await client.PostAsJsonAsync(Orgs, body);

        Assert.Equal(HttpStatusCode.Created, rsp.StatusCode);
        var orgId = (await rsp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orgId").GetString()!;
        Assert.Equal(stored, await KeysAsync(orgId));
    }

    /// <summary>
    /// The default pair, AC with OK24, is asked about like any other: with AC/OK24 not published until
    /// 2027, a creation with a name only is refused. The rows are put back afterwards; this class has its
    /// own database and runs its tests one at a time, so no other test sees the change.
    /// <b>Red conditions</b> (GUARD): deliberate error, the check is skipped when no code is sent:
    /// <c>Expected: BadRequest, Actual: Created</c>.
    /// </summary>
    [Fact]
    [Trait("S157", "GUARD")]
    public async Task CreateWithANameOnly_WhenTheDefaultPairIsNotInForce_IsRefused()
    {
        var client = Admin();
        var published = await DefaultPairDatesAsync();
        Assert.NotEmpty(published);
        try
        {
            await ExecAsync("""
                UPDATE agreement_configs SET applies_from = DATE '2027-01-01'
                WHERE agreement_code = 'AC' AND ok_version = 'OK24'
                """);
            var before = await SnapshotAsync();

            using var rsp = await client.PostAsJsonAsync(Orgs, new { orgName = "15707 name only", orgType = "MAO" });

            await AssertNotInForceAsync(rsp, "AC", "OK24");
            Assert.Equal(before, await SnapshotAsync());
        }
        finally
        {
            foreach (var (id, appliesFrom) in published)
                await ExecAsync("UPDATE agreement_configs SET applies_from = @from WHERE config_id = @id",
                    ("from", appliesFrom), ("id", id));
        }
    }

    // ═════════════════════════════════════════════════════════════════════
    // 31 — the pair that will be stored, not the code alone
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// A code published only for OK26, with the version left out (stored: OK24). The control: with OK26
    /// it is created. <b>Red conditions.</b> Today <c>Expected: BadRequest, Actual: Created</c>. Deliberate
    /// error M24 (the code alone is checked, the version taken from today, OK26) gives the same failure.
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task CreateWithAnOk26OnlyCode_AndTheVersionLeftOut_IsRefused()
    {
        var code = NewCode();
        await _fx.InsertConfigAsync(code, "OK26", new DateOnly(1, 1, 1));
        var client = Admin();
        var before = await SnapshotAsync();

        using (var rsp = await client.PostAsJsonAsync(Orgs,
                   new { orgName = "15707 ok24", orgType = "MAO", agreementCode = code }))
        {
            await AssertNotInForceAsync(rsp, code, "OK24");
        }
        Assert.Equal(before, await SnapshotAsync());

        var orgId = await CreateOrgAsync(client, code, "OK26");
        Assert.Equal($"{code}/OK26", await KeysAsync(orgId));
    }

    /// <summary>
    /// An organisation with an OK26-only code and OK26, changed to OK24 alone. <b>Red conditions.</b>
    /// Today <c>Expected: BadRequest, Actual: OK</c>. M24 gives the same failure.
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task ChangeOfTheVersionAlone_ToOneTheCodeIsNotPublishedFor_IsRefused()
    {
        var code = NewCode();
        await _fx.InsertConfigAsync(code, "OK26", new DateOnly(1, 1, 1));
        var client = Admin();
        var orgId = await CreateOrgAsync(client, code, "OK26");
        var before = await SnapshotAsync();

        using var rsp = await client.PutAsJsonAsync($"{Orgs}/{orgId}", new { okVersion = "OK24" });

        await AssertNotInForceAsync(rsp, code, "OK24");
        Assert.Equal(before, await SnapshotAsync());
    }

    /// <summary>
    /// The code sent alone is checked with the stored version. The control: the same code sent together
    /// with OK26 is accepted. <b>Red conditions.</b> Today <c>Expected: BadRequest, Actual: OK</c>.
    /// </summary>
    [Theory]
    [Trait("S157", "RED")]
    [InlineData("HKK")]
    [InlineData("ok26only")]
    public async Task ChangeOfTheCodeAlone_ToOneNotPublishedForTheStoredVersion_IsRefused(string kind)
    {
        var code = kind;
        if (kind == "ok26only")
        {
            code = NewCode();
            await _fx.InsertConfigAsync(code, "OK26", new DateOnly(1, 1, 1));
        }
        var client = Admin();
        var orgId = await CreateOrgAsync(client); // AC/OK24
        var before = await SnapshotAsync();

        using (var rsp = await client.PutAsJsonAsync($"{Orgs}/{orgId}", new { agreementCode = code }))
            await AssertNotInForceAsync(rsp, code, "OK24");
        Assert.Equal(before, await SnapshotAsync());

        var sent = kind == "ok26only" ? code : "HK";
        using var allowed = await client.PutAsJsonAsync($"{Orgs}/{orgId}",
            new { agreementCode = sent, okVersion = "OK26" });
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal($"{sent}/OK26", await KeysAsync(orgId));
    }

    /// <summary>
    /// The refusals decided before the agreement check still come first: the unknown OK version, the
    /// unknown organisation and access. The control: an actor who may, with the same code, is refused for
    /// the code on the same organisation. <b>Red conditions.</b> Today only the last assertions fail
    /// (<c>Expected: BadRequest, Actual: OK</c>); a check placed before the version, 404 or 403 answers
    /// 400 <c>agreement_code_not_in_force</c> in the earlier ones.
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task EarlierRefusals_StillComeBeforeTheAgreementCheck()
    {
        var client = Admin();
        var orgId = await CreateOrgAsync(client);
        var outsider = CustomaryDaysTests.LocalAdminClient(_fx.Christmas, "LADM_15707", "STY02");

        using (var version = await client.PostAsJsonAsync(Orgs,
                   new { orgName = "x", orgType = "MAO", agreementCode = "HKK", okVersion = "OK99" }))
            await AssertErrorAsync(version, "ok_version_unknown");
        using (var version = await client.PutAsJsonAsync($"{Orgs}/{orgId}",
                   new { agreementCode = "HKK", okVersion = "OK99" }))
            await AssertErrorAsync(version, "ok_version_unknown");
        using (var unknown = await client.PutAsJsonAsync($"{Orgs}/NONE15707", new { agreementCode = "HKK" }))
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        using (var denied = await outsider.PutAsJsonAsync($"{Orgs}/{orgId}", new { agreementCode = "HKK" }))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        using var allowed = await client.PutAsJsonAsync($"{Orgs}/{orgId}", new { agreementCode = "HKK" });
        await AssertNotInForceAsync(allowed, "HKK", "OK24");
    }

    // ═════════════════════════════════════════════════════════════════════
    // 32 — the change reads the row it has locked
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// A second connection changes the agreement to HK/OK26 and holds its transaction; a rename is sent
    /// and is seen waiting for that transaction; then it commits. Both changes stand, in the row and in
    /// the answer. <b>Red conditions.</b> Today the rename fills the fields left out from a read made
    /// before the wait: <c>Expected: "... / HK/OK26", Actual: "... / AC/OK24"</c>. Deliberate error M25
    /// gives the same failure.
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task RenameWhileTheAgreementIsBeingChanged_KeepsBothChanges()
    {
        var client = Admin();
        var orgId = await CreateOrgAsync(client); // AC/OK24

        using var rsp = await SendWhileHeldAsync(orgId, "HK", "OK26",
            () => client.PutAsJsonAsync($"{Orgs}/{orgId}", new { orgName = "15707 renamed" }));

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal("15707 renamed / HK/OK26", await NameAndKeysAsync(orgId));
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("15707 renamed", body.GetProperty("orgName").GetString());
        Assert.Equal("HK", body.GetProperty("agreementCode").GetString());
        Assert.Equal("OK26", body.GetProperty("okVersion").GetString());
    }

    /// <summary>
    /// The pair checked is made from the locked row too: the second connection puts an OK26-only code on
    /// an AC/OK26 organisation while a change to OK24 is waiting. <b>Red conditions.</b> Today
    /// <c>Expected: BadRequest, Actual: OK</c>; a check of the row read before the lock passes AC/OK24 and
    /// gives the same failure.
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task VersionChangeWhileTheCodeIsBeingChanged_IsCheckedAgainstTheNewCode()
    {
        var code = NewCode();
        await _fx.InsertConfigAsync(code, "OK26", new DateOnly(1, 1, 1));
        var client = Admin();
        var orgId = await CreateOrgAsync(client, "AC", "OK26");

        using var rsp = await SendWhileHeldAsync(orgId, code, "OK26",
            () => client.PutAsJsonAsync($"{Orgs}/{orgId}", new { okVersion = "OK24" }));

        await AssertNotInForceAsync(rsp, code, "OK24");
        Assert.Equal($"{code}/OK26", await KeysAsync(orgId));
    }

    /// <summary>
    /// A second connection soft-deletes the organisation and holds the row while a rename is waiting. The
    /// rename answers 404 and writes no event and no audit row. <b>Red conditions</b> (GUARD): deliberate
    /// error, falling back to the row read before the lock when the locked read finds none:
    /// <c>Expected: NotFound, Actual: OK</c>.
    /// </summary>
    [Fact]
    [Trait("S157", "GUARD")]
    public async Task RenameWhileTheOrganisationIsBeingDeleted_IsNotFound_AndNothingIsWritten()
    {
        var client = Admin();
        var orgId = await CreateOrgAsync(client); // AC/OK24
        var before = await EventAndAuditCountsAsync();

        using var rsp = await SendWhileHeldAsync(orgId, "AC", "OK24",
            () => client.PutAsJsonAsync($"{Orgs}/{orgId}", new { orgName = "15707 too late" }), active: false);

        Assert.Equal(HttpStatusCode.NotFound, rsp.StatusCode);
        Assert.Equal(before, await EventAndAuditCountsAsync());
        Assert.Equal("15707 org / AC/OK24", await NameAndKeysAsync(orgId));
    }

    // ═════════════════════════════════════════════════════════════════════
    // 33 — a stored code that is no longer in force; blank
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// An organisation whose stored code is not in force can be renamed, also by a caller that sends the
    /// stored code and version back unchanged. <b>Red conditions</b> (GUARD): a check of the stored pair on
    /// every change, or of every pair that is sent, answers 400.
    /// </summary>
    [Theory]
    [Trait("S157", "GUARD")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RenameOfAnOrganisationWithACodeNotInForce_IsAccepted(bool sendThePair)
    {
        var client = Admin();
        var orgId = await CreateOrgAsync(client);
        await SetCodeAsync(orgId, "HKK");
        object body = sendThePair
            ? new { orgName = "15707 stale", agreementCode = "HKK", okVersion = "OK24" }
            : new { orgName = "15707 stale" };

        using var rsp = await client.PutAsJsonAsync($"{Orgs}/{orgId}", body);

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal("15707 stale / HKK/OK24", await NameAndKeysAsync(orgId));
    }

    /// <summary>
    /// A blank code is refused on a change, over a blank one and over a published one. <b>Red
    /// conditions.</b> Today <c>Expected: BadRequest, Actual: OK</c>. Over a stored blank, a check made
    /// only when the value differs gives the same failure.
    /// </summary>
    [Theory]
    [Trait("S157", "RED")]
    [InlineData("", "")]
    [InlineData("   ", "   ")]
    [InlineData("AC", "")]
    [InlineData("AC", "   ")]
    public async Task ChangeToABlankCode_IsRefused_AndNothingIsStored(string stored, string sent)
    {
        var client = Admin();
        var orgId = await CreateOrgAsync(client);
        await SetCodeAsync(orgId, stored);
        var before = await SnapshotAsync();

        using var rsp = await client.PutAsJsonAsync($"{Orgs}/{orgId}",
            new { orgName = "15707 blank", agreementCode = sent });

        Assert.Equal(HttpStatusCode.BadRequest, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("agreement_code_not_in_force", body.GetProperty("error").GetString());
        Assert.Equal(BlankMessage, body.GetProperty("message").GetString());
        Assert.Equal(before, await SnapshotAsync());
    }

    // ─── Helpers ─────────────────────────────────────────────────────────

    private static string NewCode() => "K15707_" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    private HttpClient Admin() => TransferWriteTests.GlobalAdminClient(_fx.Christmas, "ADMIN_15707");

    private static async Task<string> CreateOrgAsync(HttpClient client, string? code = null, string? okVersion = null)
    {
        using var rsp = await client.PostAsJsonAsync(Orgs,
            new { orgName = "15707 org", orgType = "MAO", agreementCode = code, okVersion });
        Assert.Equal(HttpStatusCode.Created, rsp.StatusCode);
        return (await rsp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orgId").GetString()!;
    }

    private static async Task AssertNotInForceAsync(HttpResponseMessage rsp, string code, string okVersion)
    {
        Assert.Equal(HttpStatusCode.BadRequest, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("agreement_code_not_in_force", body.GetProperty("error").GetString());
        Assert.Equal($"Overenskomsten {code} med {okVersion} findes ikke eller gælder ikke den {Today}.",
            body.GetProperty("message").GetString());
    }

    private static async Task AssertErrorAsync(HttpResponseMessage rsp, string error)
    {
        Assert.Equal(HttpStatusCode.BadRequest, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(error, body.GetProperty("error").GetString());
    }

    /// <summary>
    /// Changes the organisation's agreement, or soft-deletes it, on a second connection, sends the request while that
    /// transaction is open, waits until a backend is blocked by it, commits and returns the answer.
    /// </summary>
    private async Task<HttpResponseMessage> SendWhileHeldAsync(
        string orgId, string code, string okVersion, Func<Task<HttpResponseMessage>> send, bool active = true)
    {
        await using var holder = new NpgsqlConnection(_fx.ConnectionString);
        await holder.OpenAsync();
        await using var tx = await holder.BeginTransactionAsync();
        await using (var update = new NpgsqlCommand(
                         "UPDATE organizations SET agreement_code = @c, ok_version = @v, is_active = @a WHERE org_id = @o", holder, tx))
        {
            update.Parameters.AddWithValue("c", code);
            update.Parameters.AddWithValue("v", okVersion);
            update.Parameters.AddWithValue("a", active);
            update.Parameters.AddWithValue("o", orgId);
            Assert.Equal(1, await update.ExecuteNonQueryAsync());
        }

        var request = send();

        await using var watch = new NpgsqlConnection(_fx.ConnectionString);
        await watch.OpenAsync();
        var deadline = DateTime.UtcNow + LockWaitLimit;
        while (true)
        {
            await using (var cmd = new NpgsqlCommand(
                             """
                             SELECT count(*) FROM pg_stat_activity
                             WHERE datname = current_database() AND @holder = ANY(pg_blocking_pids(pid))
                             """, watch))
            {
                cmd.Parameters.AddWithValue("holder", holder.ProcessID);
                if ((long)(await cmd.ExecuteScalarAsync())! > 0)
                    break;
            }

            if (request.IsCompleted)
                Assert.Fail($"The request answered {(int)(await request).StatusCode} instead of waiting for the row.");
            if (DateTime.UtcNow >= deadline)
                Assert.Fail($"No backend waited for the held organisation row within {LockWaitLimit.TotalSeconds:0} s.");
            await Task.Delay(50);
        }

        await tx.CommitAsync();
        return await request.WaitAsync(LockWaitLimit);
    }

    /// <summary>Stores a code the product would not accept today.</summary>
    private async Task SetCodeAsync(string orgId, string code)
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "UPDATE organizations SET agreement_code = @c WHERE org_id = @o", conn);
        cmd.Parameters.AddWithValue("c", code);
        cmd.Parameters.AddWithValue("o", orgId);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }

    /// <summary>The publication dates of every AC/OK24 configuration, to put back.</summary>
    private async Task<List<(Guid Id, DateOnly AppliesFrom)>> DefaultPairDatesAsync()
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT config_id, applies_from FROM agreement_configs WHERE agreement_code = 'AC' AND ok_version = 'OK24'",
            conn);
        var rows = new List<(Guid, DateOnly)>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add((reader.GetGuid(0), reader.GetFieldValue<DateOnly>(1)));
        return rows;
    }

    private async Task ExecAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        // CA2100-justified: the SQL text is written in the tests of this class; values go in as parameters.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<string> EventAndAuditCountsAsync()
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT (SELECT count(*) FROM outbox_events) || ' / ' || (SELECT count(*) FROM audit_projection)", conn);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    /// <summary>One text holding every organisation row and the event and audit counts.</summary>
    private async Task<string> SnapshotAsync()
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT concat_ws(' / ',
                (SELECT md5(string_agg(t::text, '|' ORDER BY t::text)) FROM organizations t),
                (SELECT count(*) FROM outbox_events),
                (SELECT count(*) FROM audit_projection))
            """, conn);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<string> KeysAsync(string orgId)
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT agreement_code || '/' || ok_version FROM organizations WHERE org_id = @o", conn);
        cmd.Parameters.AddWithValue("o", orgId);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<string> NameAndKeysAsync(string orgId)
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT org_name || ' / ' || agreement_code || '/' || ok_version FROM organizations WHERE org_id = @o", conn);
        cmd.Parameters.AddWithValue("o", orgId);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }
}
