using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using StatsTid.Auth;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;

namespace StatsTid.Tests.Regression.UserAgreementCode;

/// <summary>
/// One database and two pinned hosts for the class: 24 December 2026 (most facts) and 31 March 2026
/// (the day before OK26 starts). Every fact makes its own people and its own agreement codes, so no
/// two facts share state.
/// </summary>
public sealed class AgreementCodeCheckFixture : IAsyncLifetime
{
    /// <summary>A code that exists only as a DRAFT.</summary>
    public const string DraftOnlyCode = "DRAFT_ONLY_15604";

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;

    public WebApplicationFactory<Program> Christmas { get; private set; } = null!;
    public WebApplicationFactory<Program> TurnOfVersion { get; private set; } = null!;
    public string ConnectionString => _harness.ConnectionString;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        Christmas = _factory.WithFixedToday(new DateOnly(2026, 12, 24));
        TurnOfVersion = _factory.WithFixedToday(new DateOnly(2026, 3, 31));
        // The first client of each host runs the startup seeders.
        _ = Christmas.CreateClient();
        _ = TurnOfVersion.CreateClient();
        await InsertConfigAsync(DraftOnlyCode, "OK26", new DateOnly(1, 1, 1), published: false);
    }

    public async Task DisposeAsync()
    {
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    /// <summary>A copy of AC OK26 (or OK24) under another code, published or left a draft.</summary>
    public async Task InsertConfigAsync(string code, string okVersion, DateOnly appliesFrom, bool published = true)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            CREATE TEMP TABLE t15604_config AS
                SELECT * FROM agreement_configs WHERE agreement_code = 'AC' AND ok_version = @version AND status = 'ACTIVE';
            UPDATE t15604_config SET config_id = gen_random_uuid(), agreement_code = @code, applies_from = @from,
                status = @status, published_at = CASE WHEN @published THEN NOW() END;
            INSERT INTO agreement_configs SELECT * FROM t15604_config;
            DROP TABLE t15604_config;
            """, conn);
        cmd.Parameters.AddWithValue("code", code);
        cmd.Parameters.AddWithValue("version", okVersion);
        cmd.Parameters.AddWithValue("from", appliesFrom);
        cmd.Parameters.AddWithValue("status", published ? "ACTIVE" : "DRAFT");
        cmd.Parameters.AddWithValue("published", published);
        await cmd.ExecuteNonQueryAsync();

        // A copy of a missing source row would insert nothing, and a refusal would then prove nothing.
        await using var count = new NpgsqlCommand(
            """
            SELECT count(*) FROM agreement_configs
            WHERE agreement_code = @code AND ok_version = @version AND applies_from = @from
              AND status = @status AND (published_at IS NOT NULL) = @published
            """, conn);
        count.Parameters.AddWithValue("code", code);
        count.Parameters.AddWithValue("version", okVersion);
        count.Parameters.AddWithValue("from", appliesFrom);
        count.Parameters.AddWithValue("status", published ? "ACTIVE" : "DRAFT");
        count.Parameters.AddWithValue("published", published);
        Assert.Equal(1L, (long)(await count.ExecuteScalarAsync())!);
    }
}

/// <summary>
/// S156 / TASK-15604 (REF B-19 to B-20, rulings 18, 27, 37, 38, 42; plan contract K3) — the server
/// refuses an agreement code that has no published configuration in force on the checked date (the
/// later of the change's first day and today), an unknown OK version on creation, and stores a cleared
/// e-mail as null; ruling 67 adds the planned row's own date, a missing code, the organisation routes
/// and the e-mail on creation. HTTP and SQL only.
///
/// <para>
/// The three routes: <c>POST /api/admin/users</c> ("create"), <c>PUT /api/admin/users/{id}</c>
/// ("person") and <c>PUT /api/admin/users/{id}/agreement-code</c> ("code").
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class AdminEndpointsAgreementCodeCheckTests : IClassFixture<AgreementCodeCheckFixture>
{
    private const string DevFallbackSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";
    private const string Christmas = "24-12-2026";

    private readonly AgreementCodeCheckFixture _fx;

    public AdminEndpointsAgreementCodeCheckTests(AgreementCodeCheckFixture fx) => _fx = fx;

    // ═════════════════════════════════════════════════════════════════════
    // B-19 — a code that is not in force
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>Red conditions.</b> Today no route asks whether the code exists, so the status assertion fails:
    /// <c>Expected: BadRequest, Actual: Created</c> ("create") and <c>Actual: OK</c> ("person", "code").
    /// Deliberate error M11 (the check accepts drafts) turns the DRAFT rows red.
    /// </summary>
    [Theory]
    [Trait("S156", "RED")]
    [InlineData("create", "HKK")]
    [InlineData("create", "hk")]
    [InlineData("create", AgreementCodeCheckFixture.DraftOnlyCode)]
    [InlineData("person", "HKK")]
    [InlineData("person", "hk")]
    [InlineData("person", AgreementCodeCheckFixture.DraftOnlyCode)]
    [InlineData("code", "HKK")]
    [InlineData("code", "hk")]
    [InlineData("code", AgreementCodeCheckFixture.DraftOnlyCode)]
    public async Task CodeNotInForce_IsRefused_AndNothingIsStored(string route, string code)
    {
        var client = Admin(_fx.Christmas);
        var userId = NewId();
        if (route != "create")
            await CreateOkAsync(client, userId);
        var before = await SnapshotAsync();

        using var rsp = route switch
        {
            "create" => await CreateAsync(client, userId, code, "OK26"),
            "person" => await PutPersonAsync(client, userId, new { agreementCode = code, effectiveFrom = "2026-12-24" }),
            _ => await PutCodeAsync(client, userId, code, "2026-12-24"),
        };

        await AssertNotInForceAsync(rsp, code, Christmas);
        Assert.Equal(before, await SnapshotAsync());
    }

    /// <summary>
    /// The five real codes pass on all three routes. <b>Red conditions</b> (GUARD): a check that knows
    /// fewer codes, or reads the wrong column or version, answers 400 here.
    /// </summary>
    [Theory]
    [Trait("S156", "GUARD")]
    [InlineData("AC")]
    [InlineData("HK")]
    [InlineData("PROSA")]
    [InlineData("AC_RESEARCH")]
    [InlineData("AC_TEACHING")]
    public async Task RealCode_PassesOnAllThreeRoutes(string code)
    {
        var client = Admin(_fx.Christmas);
        var created = NewId();
        using (var rsp = await CreateAsync(client, created, code, "OK26"))
            Assert.Equal(HttpStatusCode.Created, rsp.StatusCode);
        Assert.Equal(code, await StoredAsync("agreement_code", created));

        var person = NewId();
        await CreateOkAsync(client, person);
        using (var rsp = await PutPersonAsync(client, person, new { agreementCode = code, effectiveFrom = "2026-12-24" }))
            Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal(code, await StoredAsync("agreement_code", person));

        var other = NewId();
        await CreateOkAsync(client, other);
        using (var rsp = await PutCodeAsync(client, other, code, "2026-12-24"))
            Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal(code, await StoredAsync("agreement_code", other));
    }

    // ═════════════════════════════════════════════════════════════════════
    // B-19a — a change dated ahead, and a change carried into the planned one
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>Red conditions.</b> Today <c>Expected: BadRequest, Actual: OK</c>: a made-up code dated
    /// 1 March 2027 is stored as a planned change. The checked date is the change's first day.
    /// </summary>
    [Theory]
    [Trait("S156", "RED")]
    [InlineData("person")]
    [InlineData("code")]
    public async Task MadeUpCodeDatedAhead_IsRefused_WithTheChangesDate(string route)
    {
        var client = Admin(_fx.Christmas);
        var userId = NewId();
        await CreateOkAsync(client, userId);
        var before = await SnapshotAsync();

        using var rsp = route == "person"
            ? await PutPersonAsync(client, userId, new { agreementCode = "HKK", effectiveFrom = "2027-03-01" })
            : await PutCodeAsync(client, userId, "HKK", "2027-03-01");

        await AssertNotInForceAsync(rsp, "HKK", "01-03-2027");
        Assert.Equal(before, await SnapshotAsync());
    }

    /// <summary>
    /// With HK planned from 1 March 2027, a made-up code sent today with "also the planned change" is
    /// refused and the planned row is untouched. <b>Red conditions.</b> Today
    /// <c>Expected: BadRequest, Actual: OK</c>.
    /// </summary>
    [Theory]
    [Trait("S156", "RED")]
    [InlineData("person")]
    [InlineData("code")]
    public async Task MadeUpCodeCarriedIntoThePlannedChange_IsRefused_AndThePlanStands(string route)
    {
        var client = Admin(_fx.Christmas);
        var userId = NewId();
        await CreateOkAsync(client, userId);
        using (var planned = await PutCodeAsync(client, userId, "HK", "2027-03-01"))
            Assert.Equal(HttpStatusCode.OK, planned.StatusCode);
        var before = await SnapshotAsync();

        using var rsp = route == "person"
            ? await PutPersonAsync(client, userId, new
            {
                agreementCode = "HKK",
                effectiveFrom = "2026-12-24",
                carryForwardToScheduledChange = true,
            })
            : await PutCodeAsync(client, userId, "HKK", "2026-12-24", carryForward: true);

        await AssertNotInForceAsync(rsp, "HKK", Christmas);
        Assert.Equal(before, await SnapshotAsync());
        Assert.Equal("HK", await CodeOnAsync(userId, "2027-03-01"));
    }

    // ═════════════════════════════════════════════════════════════════════
    // Ruling 42 — the place of the check
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// One's own record with a made-up code answers 400, not the self-change 403 decided inside the
    /// transaction. The control sends a REAL code on the same record and gets the 403, which shows the
    /// actor is the subject. <b>Red conditions.</b> Today <c>Expected: BadRequest, Actual: Forbidden</c>.
    /// </summary>
    [Theory]
    [Trait("S156", "RED")]
    [InlineData("person")]
    [InlineData("code")]
    public async Task OwnRecordWithAMadeUpCode_IsRefusedByTheCodeCheck(string route)
    {
        var admin = Admin(_fx.Christmas);
        var userId = NewId();
        await CreateOkAsync(admin, userId);
        var self = Client(_fx.Christmas, userId, StatsTidRoles.GlobalAdmin, new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL"));
        var before = await SnapshotAsync();

        using var rsp = route == "person"
            ? await PutPersonAsync(self, userId, new { agreementCode = "HKK", effectiveFrom = "2026-12-24" })
            : await PutCodeAsync(self, userId, "HKK", "2026-12-24");
        await AssertNotInForceAsync(rsp, "HKK", Christmas);

        using var control = route == "person"
            ? await PutPersonAsync(self, userId, new { agreementCode = "HK", effectiveFrom = "2026-12-24" })
            : await PutCodeAsync(self, userId, "HK", "2026-12-24");
        Assert.Equal(HttpStatusCode.Forbidden, control.StatusCode);
        Assert.Equal(before, await SnapshotAsync());
    }

    /// <summary>
    /// Moving oneself with a made-up code answers 400, not the self-transfer 403 decided inside the
    /// transaction; the same move with a real code gets that 403. <b>Red conditions</b> (GUARD): the code
    /// check moved into the transaction, after the self refusal, answers 403 to the first request.
    /// </summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public async Task OwnTransferWithAMadeUpCode_IsRefusedByTheCodeCheck()
    {
        var userId = NewId();
        await CreateOkAsync(Admin(_fx.Christmas), userId);
        var self = Client(_fx.Christmas, userId, StatsTidRoles.GlobalAdmin, new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL"));
        var before = await SnapshotAsync();

        using var rsp = await PutPersonAsync(self, userId,
            new { primaryOrgId = "STY02", agreementCode = "HKK", effectiveFrom = "2026-12-24" });
        await AssertNotInForceAsync(rsp, "HKK", Christmas);

        using var control = await PutPersonAsync(self, userId,
            new { primaryOrgId = "STY02", agreementCode = "HK", effectiveFrom = "2026-12-24" });
        Assert.Equal(HttpStatusCode.Forbidden, control.StatusCode);
        Assert.Equal(before, await SnapshotAsync());
    }

    /// <summary>
    /// The check is before the transaction, so a stale version (412, decided inside it) comes after.
    /// <b>Red conditions.</b> Today <c>Expected: BadRequest, Actual: PreconditionFailed</c>.
    /// </summary>
    [Theory]
    [Trait("S156", "RED")]
    [InlineData("person")]
    [InlineData("code")]
    public async Task MadeUpCodeWithAStaleVersion_IsRefusedByTheCodeCheck(string route)
    {
        var client = Admin(_fx.Christmas);
        var userId = NewId();
        await CreateOkAsync(client, userId);

        var path = route == "person" ? $"/api/admin/users/{userId}" : $"/api/admin/users/{userId}/agreement-code";
        using var rsp = await SendAsync(client, path,
            new { agreementCode = "HKK", effectiveFrom = "2026-12-24" }, new EntityTagHeaderValue("\"999\""));

        await AssertNotInForceAsync(rsp, "HKK", Christmas);
    }

    /// <summary>
    /// Every refusal that comes before the transaction today still comes before the code check, although
    /// the code sent is made up: 404, 428, 403 (access), 422 (no date) and the empty code. The control
    /// shows an actor inside the scope gets through. <b>Red conditions</b> (GUARD): the agreement check
    /// moved first in either handler answers 400 <c>agreement_code_not_in_force</c> instead.
    /// </summary>
    [Theory]
    [Trait("S156", "GUARD")]
    [InlineData("person")]
    [InlineData("code")]
    public async Task EarlierRefusals_StillComeBeforeTheCodeCheck(string route)
    {
        var client = Admin(_fx.Christmas);
        var userId = NewId();
        await CreateOkAsync(client, userId);
        var etag = await EtagAsync(client, userId);
        string Path(string id) => route == "person" ? $"/api/admin/users/{id}" : $"/api/admin/users/{id}/agreement-code";
        var bad = new { agreementCode = "HKK", effectiveFrom = "2026-12-24" };

        using (var unknown = await SendAsync(client, Path(NewId()), bad, etag))
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        using (var noIfMatch = await SendAsync(client, Path(userId), bad, ifMatch: null))
            Assert.Equal(HttpStatusCode.PreconditionRequired, noIfMatch.StatusCode);

        var otherOrgHr = Client(_fx.Christmas, "HR_OTHER_15604", StatsTidRoles.LocalHR,
            new RoleScope(StatsTidRoles.LocalHR, "STY02", "ORG_ONLY"));
        using (var denied = await SendAsync(otherOrgHr, Path(userId), bad, etag))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        using (var noDate = await SendAsync(client, Path(userId), new { agreementCode = "HKK" }, etag))
            Assert.Equal(HttpStatusCode.UnprocessableEntity, noDate.StatusCode);

        if (route == "code")
        {
            using var empty = await SendAsync(client, Path(userId), new { agreementCode = "", effectiveFrom = "2026-12-24" }, etag);
            Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
            var body = await empty.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("AgreementCode is required.", body.GetProperty("error").GetString());
        }

        using var control = await SendAsync(client, Path(userId), new { agreementCode = "HK", effectiveFrom = "2026-12-24" }, etag);
        Assert.Equal(HttpStatusCode.OK, control.StatusCode);
    }

    // ═════════════════════════════════════════════════════════════════════
    // B-19b — the OK version on creation
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// The OK version is judged before the agreement, so "OK99" with a made-up code gives the version's
    /// answer. <b>Red conditions.</b> Today <c>Expected: BadRequest, Actual: Created</c>.
    /// </summary>
    [Theory]
    [Trait("S156", "RED")]
    [InlineData("AC")]
    [InlineData("HKK")]
    public async Task CreateWithAnUnknownOkVersion_IsRefused_AndNothingIsStored(string code)
    {
        var client = Admin(_fx.Christmas);
        var before = await SnapshotAsync();

        using var rsp = await CreateAsync(client, NewId(), code, "OK99");

        Assert.Equal(HttpStatusCode.BadRequest, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("ok_version_unknown", body.GetProperty("error").GetString());
        Assert.Equal("OK-versionen OK99 findes ikke.", body.GetProperty("message").GetString());
        Assert.Equal(before, await SnapshotAsync());
    }

    /// <summary><b>Red conditions</b> (GUARD): a check that knows only one version refuses the other.</summary>
    [Theory]
    [Trait("S156", "GUARD")]
    [InlineData("OK24")]
    [InlineData("OK26")]
    public async Task CreateWithAKnownOkVersion_IsAccepted(string okVersion)
    {
        using var rsp = await CreateAsync(Admin(_fx.Christmas), NewId(), "AC", okVersion);
        Assert.Equal(HttpStatusCode.Created, rsp.StatusCode);
    }

    /// <summary>
    /// A known number or user name answers 409 before the OK version and the agreement are looked at.
    /// <b>Red conditions</b> (GUARD): either new check moved before the 409 check answers 400.
    /// </summary>
    [Theory]
    [Trait("S156", "GUARD")]
    [InlineData("HKK", "OK26")]
    [InlineData("AC", "OK99")]
    public async Task CreateWithAKnownNumber_Answers409_BeforeTheCodeAndVersionChecks(string code, string okVersion)
    {
        var client = Admin(_fx.Christmas);
        var userId = NewId();
        await CreateOkAsync(client, userId);

        using var rsp = await CreateAsync(client, userId, code, okVersion);

        Assert.Equal(HttpStatusCode.Conflict, rsp.StatusCode);
    }

    // ═════════════════════════════════════════════════════════════════════
    // B-19c — the turn of the version (clock: 31 March 2026)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Sent on 31 March with effect from 1 April, for a code published only under OK26: the checked date
    /// is 1 April and its version OK26. <b>Red conditions</b> (GUARD; deliberate error M10, the check
    /// uses today only): 31 March is OK24, the code is not found, and the answer is 400.
    /// </summary>
    [Theory]
    [Trait("S156", "GUARD")]
    [InlineData("person")]
    [InlineData("code")]
    public async Task SentTheDayBeforeOk26_EffectiveOnIt_AcceptsAnOk26OnlyCode(string route)
    {
        var code = NewCode();
        await _fx.InsertConfigAsync(code, "OK26", new DateOnly(1, 1, 1));
        var client = Admin(_fx.TurnOfVersion);
        var userId = NewId();
        await CreateOkAsync(client, userId, okVersion: "OK24");

        using var rsp = route == "person"
            ? await PutPersonAsync(client, userId, new { agreementCode = code, effectiveFrom = "2026-04-01" })
            : await PutCodeAsync(client, userId, code, "2026-04-01");

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal(code, await CodeOnAsync(userId, "2026-04-01"));
    }

    /// <summary>
    /// The same OK26-only code dated 31 March itself, or given at creation (checked date: today), is
    /// checked under OK24 and refused. <b>Red conditions.</b> Today <c>Expected: BadRequest, Actual:
    /// OK</c> ("person", "code") or <c>Actual: Created</c> ("create").
    /// </summary>
    [Theory]
    [Trait("S156", "RED")]
    [InlineData("create")]
    [InlineData("person")]
    [InlineData("code")]
    public async Task Ok26OnlyCode_OnAnOk24Day_IsRefused(string route)
    {
        var code = NewCode();
        await _fx.InsertConfigAsync(code, "OK26", new DateOnly(1, 1, 1));
        var client = Admin(_fx.TurnOfVersion);
        var userId = NewId();
        if (route != "create")
            await CreateOkAsync(client, userId, okVersion: "OK24");
        var before = await SnapshotAsync();

        using var rsp = route switch
        {
            "create" => await CreateAsync(client, userId, code, "OK24"),
            "person" => await PutPersonAsync(client, userId, new { agreementCode = code, effectiveFrom = "2026-03-31" }),
            _ => await PutCodeAsync(client, userId, code, "2026-03-31"),
        };

        await AssertNotInForceAsync(rsp, code, "31-03-2026");
        Assert.Equal(before, await SnapshotAsync());
    }

    /// <summary>
    /// A published code that applies from 1 May 2026 is not in force on 1 April.
    /// <b>Red conditions.</b> Today <c>Expected: BadRequest, Actual: OK</c>.
    /// </summary>
    [Theory]
    [Trait("S156", "RED")]
    [InlineData("person")]
    [InlineData("code")]
    public async Task CodeThatTakesEffectAfterTheCheckedDate_IsRefused(string route)
    {
        var code = NewCode();
        await _fx.InsertConfigAsync(code, "OK26", new DateOnly(2026, 5, 1));
        var client = Admin(_fx.TurnOfVersion);
        var userId = NewId();
        await CreateOkAsync(client, userId, okVersion: "OK24");
        var before = await SnapshotAsync();

        using var rsp = route == "person"
            ? await PutPersonAsync(client, userId, new { agreementCode = code, effectiveFrom = "2026-04-01" })
            : await PutCodeAsync(client, userId, code, "2026-04-01");

        await AssertNotInForceAsync(rsp, code, "01-04-2026");
        Assert.Equal(before, await SnapshotAsync());
    }

    // ═════════════════════════════════════════════════════════════════════
    // B-20 — the stated limit of ruling 18
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// A correction dated March 2026, sent in December 2026, is checked under today's version (OK26), so
    /// an OK26-only code passes: the stated limit of ruling 18, not a proof it applied in March.
    /// <b>Red conditions</b> (GUARD): a check on the change's first day alone reads OK24 and answers 400.
    /// </summary>
    [Theory]
    [Trait("S156", "GUARD")]
    [InlineData("person")]
    [InlineData("code")]
    public async Task BackdatedCorrection_IsCheckedOnToday_NotOnItsOwnDate(string route)
    {
        var code = NewCode();
        await _fx.InsertConfigAsync(code, "OK26", new DateOnly(1, 1, 1));
        var client = Admin(_fx.Christmas);
        var userId = await CreateWithHistoryAsync(client, "AC", new DateOnly(2018, 1, 1));

        using var rsp = route == "person"
            ? await PutPersonAsync(client, userId, new { agreementCode = code, effectiveFrom = "2026-03-15" })
            : await PutCodeAsync(client, userId, code, "2026-03-15");

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal(code, await CodeOnAsync(userId, "2026-03-15"));
    }

    /// <summary>
    /// A correction dated 2019 with a known code passes too. <b>Red conditions</b> (GUARD): a check that
    /// refuses a date before the earliest OK version period answers 400.
    /// </summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public async Task CorrectionDated2019WithAKnownCode_Passes()
    {
        var client = Admin(_fx.Christmas);
        var userId = await CreateWithHistoryAsync(client, "AC", new DateOnly(2018, 1, 1));

        using var rsp = await PutCodeAsync(client, userId, "HK", "2019-03-01");

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal("HK", await CodeOnAsync(userId, "2019-03-01"));
    }

    // ═════════════════════════════════════════════════════════════════════
    // No code sent, and ruling 38
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// No code sent: no check, even for a person whose stored code is made up (written by SQL).
    /// <b>Red conditions</b> (GUARD): a check run on the person's stored code answers 400.
    /// </summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public async Task ChangeWithoutACode_IsNotChecked()
    {
        var client = Admin(_fx.Christmas);
        var userId = NewId();
        await CreateOkAsync(client, userId);
        await ExecAsync("UPDATE users SET agreement_code = 'HKK' WHERE user_id = @u", userId);
        await ExecAsync("UPDATE user_agreement_codes SET agreement_code = 'HKK' WHERE user_id = @u", userId);

        using var rsp = await PutPersonAsync(client, userId, new { displayName = "New name" });

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal("New name", await StoredAsync("display_name", userId));
    }

    /// <summary>
    /// Ruling 38's server half. HK until 30 November, AC since. A change of name dated 1 November that
    /// carries no code leaves November as HK; one that carries AC makes November AC. October stays HK.
    /// <b>Red conditions</b> (GUARD): a handler that fills a missing code with the person's present one
    /// and writes it from the date turns the "no code" row's November into AC.
    /// </summary>
    [Theory]
    [Trait("S156", "GUARD")]
    [InlineData(null, "HK")]
    [InlineData("AC", "AC")]
    public async Task ChangeOfNameDatedBack_MovesTheCodeOnlyWhenItIsSent(string? sentCode, string novemberCode)
    {
        var client = Admin(_fx.Christmas);
        var userId = await CreateWithHistoryAsync(client, "HK", new DateOnly(2026, 1, 1));
        using (var toAc = await PutCodeAsync(client, userId, "AC", "2026-12-01"))
            Assert.Equal(HttpStatusCode.OK, toAc.StatusCode);

        using var rsp = await PutPersonAsync(client, userId, sentCode is null
            ? (object)new { displayName = "Dated back", effectiveFrom = "2026-11-01" }
            : new { displayName = "Dated back", effectiveFrom = "2026-11-01", agreementCode = sentCode });

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal(novemberCode, await CodeOnAsync(userId, "2026-11-15"));
        Assert.Equal("HK", await CodeOnAsync(userId, "2026-10-31"));
        Assert.Equal("AC", await CodeOnAsync(userId, "2026-12-15"));
    }

    // ═════════════════════════════════════════════════════════════════════
    // Ruling 37 — the e-mail on a change of person
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// An e-mail sent empty or as spaces is cleared: stored as null. <b>Red conditions.</b> Today the
    /// text is stored as sent: <c>Assert.Null() Failure</c> with the empty (or blank) text as value.
    /// </summary>
    [Theory]
    [Trait("S156", "RED")]
    [InlineData("")]
    [InlineData("   ")]
    public async Task EmptyEmail_IsStoredAsNull(string sent)
    {
        var client = Admin(_fx.Christmas);
        var userId = NewId();
        await CreateOkAsync(client, userId, email: "before@example.dk");

        using var rsp = await PutPersonAsync(client, userId, new { email = sent });

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Null(await StoredAsync("email", userId));
        await AssertEventAndAuditEmailAsync(userId, "UserUpdated", "UPDATED", null);
        var after = await client.GetFromJsonAsync<JsonElement>($"/api/admin/users/{userId}");
        Assert.Equal(JsonValueKind.Null, after.GetProperty("email").ValueKind);
    }

    /// <summary>
    /// Any other text is trimmed. <b>Red conditions.</b> Today the spaces are stored:
    /// <c>Assert.Equal() Failure</c>, expected <c>new@example.dk</c>.
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task EmailWithSpacesAround_IsTrimmed()
    {
        var client = Admin(_fx.Christmas);
        var userId = NewId();
        await CreateOkAsync(client, userId, email: "before@example.dk");

        using var rsp = await PutPersonAsync(client, userId, new { email = "  new@example.dk  " });

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal("new@example.dk", await StoredAsync("email", userId));
        await AssertEventAndAuditEmailAsync(userId, "UserUpdated", "UPDATED", "new@example.dk");
    }

    /// <summary>
    /// Left out or null: unchanged. <b>Red conditions</b> (GUARD; deliberate error M12, a missing e-mail
    /// also clears it): the stored value is null instead of the address.
    /// </summary>
    [Theory]
    [Trait("S156", "GUARD")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EmailLeftOutOrNull_IsUnchanged(bool sendNull)
    {
        var client = Admin(_fx.Christmas);
        var userId = NewId();
        await CreateOkAsync(client, userId, email: "before@example.dk");

        using var rsp = await PutPersonAsync(client, userId, sendNull
            ? (object)new { displayName = "Only the name", email = (string?)null }
            : new { displayName = "Only the name" });

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal("before@example.dk", await StoredAsync("email", userId));
        await AssertEventAndAuditEmailAsync(userId, "UserUpdated", "UPDATED", "before@example.dk");
    }

    // ═════════════════════════════════════════════════════════════════════
    // Ruling 67 (d) — creation stores the e-mail as change does
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Blank becomes null, anything else is trimmed, in the row and the audit row (<c>UserCreated</c>
    /// carries no e-mail). <b>Red conditions.</b> At 5935ce41 the text is stored as sent:
    /// <c>Assert.Equal() Failure</c>, the empty, blank or untrimmed text as actual.
    /// </summary>
    [Theory]
    [Trait("S156", "RED")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("  new@example.dk  ", "new@example.dk")]
    public async Task CreateStoresTheEmailAsChangeDoes(string sent, string? stored)
        => await AssertCreatedEmailAsync(sent, stored);

    /// <summary><b>Red conditions</b> (GUARD): a null e-mail stored as an empty text.</summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public async Task CreateWithoutAnEmail_StoresNull() // mutation: a null e-mail stored as an empty text
        => await AssertCreatedEmailAsync(null, null);

    private async Task AssertCreatedEmailAsync(string? sent, string? stored)
    {
        var userId = NewId();
        await CreateOkAsync(Admin(_fx.Christmas), userId, email: sent);

        Assert.Equal(stored, await StoredAsync("email", userId));
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT new_data->>'email' FROM users_audit WHERE user_id = @u AND action = 'CREATED'", conn);
        cmd.Parameters.AddWithValue("u", userId);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "Creation writes a CREATED users_audit row.");
        Assert.Equal(stored, reader.IsDBNull(0) ? null : reader.GetString(0));
    }

    // ═════════════════════════════════════════════════════════════════════
    // Ruling 67 (a) — "also the planned change" is checked on the planned row's own date
    // (clock: 31 March 2026; HK planned from 15 April, in OK26)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// An OK24-only code is in force on 31 March but not on 15 April: with the tick, nothing is stored,
    /// the first write included. <b>Red conditions.</b> At 5935ce41 both writes are stored:
    /// <c>Expected: BadRequest, Actual: OK</c>.
    /// </summary>
    [Theory]
    [Trait("S156", "RED")]
    [InlineData("person")]
    [InlineData("code")]
    public async Task TickedCodeNotInForceOnThePlannedDate_IsRefused_AndNothingIsStored(string route)
    {
        var code = NewCode();
        await _fx.InsertConfigAsync(code, "OK24", new DateOnly(1, 1, 1));
        var client = Admin(_fx.TurnOfVersion);
        var userId = await CreateWithPlannedHkAsync(client);
        var before = await SnapshotAsync();

        using var rsp = await SendFrom31MarchAsync(client, route, userId, code, tick: true);

        await AssertNotInForceAsync(rsp, code, "15-04-2026");
        Assert.Equal(before, await SnapshotAsync());
    }

    /// <summary>
    /// The same without the tick writes no second row, and the first may run on past the version turn
    /// (ruling 18). <b>Red conditions</b> (GUARD): a check of the planned date made whether or not the
    /// tick is set answers 400.
    /// </summary>
    [Theory]
    [Trait("S156", "GUARD")]
    [InlineData("person")]
    [InlineData("code")]
    public async Task SameCodeWithoutTheTick_IsAccepted(string route)
    {
        var code = NewCode();
        await _fx.InsertConfigAsync(code, "OK24", new DateOnly(1, 1, 1));
        var client = Admin(_fx.TurnOfVersion);
        var userId = await CreateWithPlannedHkAsync(client);

        using var rsp = await SendFrom31MarchAsync(client, route, userId, code, tick: false);

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal(code, await CodeOnAsync(userId, "2026-03-31"));
        Assert.Equal("HK", await CodeOnAsync(userId, "2026-04-15"));
    }

    /// <summary>
    /// A code in force under both versions passes with the tick and lands in both rows.
    /// <b>Red conditions</b> (GUARD): a tick refused outright when a change is planned answers 400 here.
    /// </summary>
    [Theory]
    [Trait("S156", "GUARD")]
    [InlineData("person")]
    [InlineData("code")]
    public async Task TickedCodeInForceOnBothDates_IsAccepted(string route)
    {
        var client = Admin(_fx.TurnOfVersion);
        var userId = await CreateWithPlannedHkAsync(client);

        using var rsp = await SendFrom31MarchAsync(client, route, userId, "PROSA", tick: true);

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal("PROSA", await CodeOnAsync(userId, "2026-03-31"));
        Assert.Equal("PROSA", await CodeOnAsync(userId, "2026-04-15"));
    }

    /// <summary>
    /// Ruling 70 (b): a planned row that already has the code is left alone and refuses nothing. The row
    /// gets the OK24-only code by SQL, since the check would refuse it. <b>Red conditions.</b> At c40318d7
    /// the planned date is checked although nothing would be written there:
    /// <c>Expected: OK, Actual: BadRequest</c>.
    /// </summary>
    [Theory]
    [Trait("S156", "GUARD")]
    [InlineData("person")]
    [InlineData("code")]
    public async Task TickedCodeAlreadyOnThePlannedRow_IsAccepted_AndTheRowIsUnchanged(string route)
    {
        var code = NewCode();
        await _fx.InsertConfigAsync(code, "OK24", new DateOnly(1, 1, 1));
        var client = Admin(_fx.TurnOfVersion);
        var userId = await CreateWithPlannedHkAsync(client);
        await using (var conn = new NpgsqlConnection(_fx.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """
                UPDATE user_agreement_codes SET agreement_code = @code
                WHERE user_id = @u AND effective_from = DATE '2026-04-15'
                """, conn);
            cmd.Parameters.AddWithValue("code", code);
            cmd.Parameters.AddWithValue("u", userId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }
        var planned = await PlannedRowAsync(userId);

        using var rsp = await SendFrom31MarchAsync(client, route, userId, code, tick: true);

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal(code, await CodeOnAsync(userId, "2026-03-31"));
        Assert.Equal(planned, await PlannedRowAsync(userId));
    }

    /// <summary>The whole stored row that starts on 15 April.</summary>
    private async Task<string> PlannedRowAsync(string userId)
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT t::text FROM user_agreement_codes t
            WHERE user_id = @u AND effective_from = DATE '2026-04-15'
            """, conn);
        cmd.Parameters.AddWithValue("u", userId);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<string> CreateWithPlannedHkAsync(HttpClient client)
    {
        var userId = NewId();
        await CreateOkAsync(client, userId, okVersion: "OK24");
        using var planned = await PutCodeAsync(client, userId, "HK", "2026-04-15");
        Assert.Equal(HttpStatusCode.OK, planned.StatusCode);
        return userId;
    }

    private Task<HttpResponseMessage> SendFrom31MarchAsync(
        HttpClient client, string route, string userId, string code, bool tick)
        => route == "person"
            ? PutPersonAsync(client, userId, new
            {
                agreementCode = code,
                effectiveFrom = "2026-03-31",
                carryForwardToScheduledChange = tick,
            })
            : PutCodeAsync(client, userId, code, "2026-03-31", carryForward: tick);

    // ═════════════════════════════════════════════════════════════════════
    // Ruling 67 (b) — a missing, null or blank code
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>Red conditions.</b> At 5935ce41: left out answers 400 from body binding with no such body (the
    /// JSON read or the property read fails); null reaches the database query and fails as a server error
    /// (500, or the exception through the test host); blank answers <c>agreement_code_not_in_force</c>.
    /// </summary>
    [Theory]
    [Trait("S156", "RED")]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(true, "")]
    [InlineData(true, "   ")]
    public async Task CreateWithoutACode_IsRefused_AndNothingIsStored(bool sendMember, string? code)
    {
        var client = Admin(_fx.Christmas);
        var userId = NewId();
        var body = new Dictionary<string, object?>
        {
            ["userId"] = userId,
            ["username"] = userId,
            ["password"] = "TestPassword123!",
            ["displayName"] = "15604 person",
            ["primaryOrgId"] = "STY01",
            ["okVersion"] = "OK26",
        };
        if (sendMember)
            body["agreementCode"] = code;
        var before = await SnapshotAsync();

        using var rsp = await client.PostAsJsonAsync("/api/admin/users", body);

        await AssertCodeRequiredAsync(rsp);
        Assert.Equal(before, await SnapshotAsync());
    }

    /// <summary>
    /// <b>Red conditions.</b> At 5935ce41 <c>Assert.Equal() Failure</c> on <c>error</c>: actual
    /// <c>agreement_code_not_in_force</c>.
    /// </summary>
    [Theory]
    [Trait("S156", "RED")]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ChangeOfPersonWithABlankCode_IsRefused_AndNothingIsStored(string code)
    {
        var client = Admin(_fx.Christmas);
        var userId = NewId();
        await CreateOkAsync(client, userId);
        var before = await SnapshotAsync();

        using var rsp = await PutPersonAsync(client, userId, new { agreementCode = code, effectiveFrom = "2026-12-24" });

        await AssertCodeRequiredAsync(rsp);
        Assert.Equal(before, await SnapshotAsync());
    }

    /// <summary><b>Red conditions</b> (GUARD): a null code treated as blank answers 400.</summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public async Task ChangeOfPersonWithANullCode_IsNotSent()
    {
        var client = Admin(_fx.Christmas);
        var userId = NewId();
        await CreateOkAsync(client, userId);

        using var rsp = await PutPersonAsync(client, userId,
            new { displayName = "Null code", agreementCode = (string?)null });

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal("AC", await StoredAsync("agreement_code", userId));
        Assert.Equal("Null code", await StoredAsync("display_name", userId));
    }

    private static async Task AssertCodeRequiredAsync(HttpResponseMessage rsp)
    {
        Assert.Equal(HttpStatusCode.BadRequest, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("AgreementCode is required.", body.GetProperty("error").GetString());
    }

    // ═════════════════════════════════════════════════════════════════════
    // Ruling 67 (c) — the OK version on the organisation routes
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>Red conditions.</b> At 5935ce41 the organisation is created with OK99:
    /// <c>Expected: BadRequest, Actual: Created</c>.
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task OrganisationCreateWithAnUnknownOkVersion_IsRefused_AndNothingIsStored()
    {
        var client = Admin(_fx.Christmas);
        var before = await OrgSnapshotAsync();

        using var rsp = await client.PostAsJsonAsync("/api/admin/organizations",
            new { orgName = "15604 OK99", orgType = "MAO", okVersion = "OK99" });

        await AssertOkVersionUnknownAsync(rsp);
        Assert.Equal(before, await OrgSnapshotAsync());
    }

    /// <summary>
    /// <b>Red conditions.</b> At 5935ce41 the organisation is changed:
    /// <c>Expected: BadRequest, Actual: OK</c>.
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task OrganisationChangeToAnUnknownOkVersion_IsRefused_AndNothingIsStored()
    {
        var client = Admin(_fx.Christmas);
        var orgId = await CreateOrgAsync(client);
        var before = await OrgSnapshotAsync();

        using var rsp = await client.PutAsJsonAsync($"/api/admin/organizations/{orgId}", new { okVersion = "OK99" });

        await AssertOkVersionUnknownAsync(rsp);
        Assert.Equal(before, await OrgSnapshotAsync());
    }

    /// <summary>
    /// An empty text is sent, and no version is called that. <b>Red conditions.</b> At 5935ce41 it is
    /// stored: <c>Expected: BadRequest, Actual: OK</c>.
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task OrganisationChangeToAnEmptyOkVersion_IsRefused_AndNothingIsStored()
    {
        var client = Admin(_fx.Christmas);
        var orgId = await CreateOrgAsync(client);
        var before = await OrgSnapshotAsync();

        using var rsp = await client.PutAsJsonAsync($"/api/admin/organizations/{orgId}", new { okVersion = "" });

        Assert.Equal(HttpStatusCode.BadRequest, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("ok_version_unknown", body.GetProperty("error").GetString());
        Assert.Equal("Angiv en OK-version.", body.GetProperty("message").GetString());
        Assert.Equal(before, await OrgSnapshotAsync());
    }

    /// <summary>
    /// Ruling 70 (a): a blank version counts as sent on creation too. <b>Red conditions.</b> At c40318d7
    /// blank becomes OK24 and the organisation is created: <c>Expected: BadRequest, Actual: Created</c>.
    /// </summary>
    [Theory]
    [Trait("S156", "RED")]
    [InlineData("")]
    [InlineData("   ")]
    public async Task OrganisationCreateWithABlankOkVersion_IsRefused_AndNothingIsStored(string okVersion)
    {
        var client = Admin(_fx.Christmas);
        var before = await OrgSnapshotAsync();

        using var rsp = await client.PostAsJsonAsync("/api/admin/organizations",
            new { orgName = "15604 blank", orgType = "MAO", okVersion });

        Assert.Equal(HttpStatusCode.BadRequest, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("ok_version_unknown", body.GetProperty("error").GetString());
        Assert.Equal("Angiv en OK-version.", body.GetProperty("message").GetString());
        Assert.Equal(before, await OrgSnapshotAsync());
    }

    /// <summary>
    /// Left out and null are not sent and give OK24. <b>Red conditions</b> (GUARD): a null version
    /// refused like a blank one answers 400.
    /// </summary>
    [Theory]
    [Trait("S156", "GUARD")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OrganisationCreateWithoutAnOkVersion_GetsOk24(bool sendNull)
    {
        var client = Admin(_fx.Christmas);

        using var rsp = await client.PostAsJsonAsync("/api/admin/organizations", sendNull
            ? (object)new { orgName = "15604 null", orgType = "MAO", okVersion = (string?)null }
            : new { orgName = "15604 none", orgType = "MAO" });

        Assert.Equal(HttpStatusCode.Created, rsp.StatusCode);
        var orgId = (await rsp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orgId").GetString()!;
        Assert.Equal("AC/OK24", await OrgKeysAsync(orgId));
    }

    /// <summary>
    /// Today's shape and access refusals come first, although the version sent is unknown.
    /// <b>Red conditions</b> (GUARD): the version check moved first answers 400
    /// <c>ok_version_unknown</c> in each of them.
    /// </summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public async Task OrganisationRefusals_StillComeBeforeTheOkVersionCheck()
    {
        var client = Admin(_fx.Christmas);
        var orgId = await CreateOrgAsync(client);
        var localAdmin = Client(_fx.Christmas, "LADM_15604", StatsTidRoles.LocalAdmin,
            new RoleScope(StatsTidRoles.LocalAdmin, "STY02", "ORG_ONLY"));

        foreach (var (body, error) in new (object, string)[]
                 {
                     (new { orgName = "x", orgType = "NOPE", okVersion = "OK99" }, "Invalid orgType."),
                     (new { orgName = "x", orgType = "MAO", parentOrgId = orgId, okVersion = "OK99" },
                         "A MAO is a root organization"),
                     (new { orgName = "x", orgType = "ORGANISATION", okVersion = "OK99" },
                         "An ORGANISATION must have a MAO parent."),
                 })
        {
            using var refused = await client.PostAsJsonAsync("/api/admin/organizations", body);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            var json = await refused.Content.ReadFromJsonAsync<JsonElement>();
            Assert.StartsWith(error, json.GetProperty("error").GetString());
        }

        using (var denied = await localAdmin.PostAsJsonAsync("/api/admin/organizations",
                   new { orgName = "x", orgType = "ORGANISATION", parentOrgId = orgId, okVersion = "OK99" }))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using (var denied = await localAdmin.PutAsJsonAsync($"/api/admin/organizations/{orgId}", new { okVersion = "OK99" }))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using (var unknown = await client.PutAsJsonAsync("/api/admin/organizations/NONE15604", new { okVersion = "OK99" }))
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

        // The control: an actor who may, with a known version.
        using var allowed = await client.PutAsJsonAsync($"/api/admin/organizations/{orgId}", new { okVersion = "OK26" });
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    /// <summary>
    /// Known versions and a version not sent pass; a made-up agreement code is refused (S157, contract
    /// K10). <b>Red conditions.</b> Without the organisation's agreement check the create with HKK is
    /// accepted: <c>Expected: BadRequest, Actual: Created</c>. A check of a version that was not sent answers
    /// 400 earlier in the test.
    /// </summary>
    [Fact]
    [Trait("S156", "GUARD")]
    [Trait("S157", "RED")]
    public async Task OrganisationWithAKnownOrNoOkVersion_IsAccepted_AndAMadeUpCodeIsRefused()
    {
        var client = Admin(_fx.Christmas);
        var defaulted = await CreateOrgAsync(client);
        Assert.Equal("AC/OK24", await OrgKeysAsync(defaulted));

        using (var renamed = await client.PutAsJsonAsync($"/api/admin/organizations/{defaulted}", new { orgName = "15604 renamed" }))
            Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.Equal("AC/OK24", await OrgKeysAsync(defaulted));

        var before = await OrgSnapshotAsync();
        using var refused = await client.PostAsJsonAsync("/api/admin/organizations",
            new { orgName = "15604 HKK", orgType = "MAO", agreementCode = "HKK", okVersion = "OK26" });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("agreement_code_not_in_force", body.GetProperty("error").GetString());
        Assert.Equal($"Overenskomsten HKK med OK26 findes ikke eller gælder ikke den {Christmas}.",
            body.GetProperty("message").GetString());
        Assert.Equal(before, await OrgSnapshotAsync());
    }

    private static async Task<string> CreateOrgAsync(HttpClient client)
    {
        using var rsp = await client.PostAsJsonAsync("/api/admin/organizations",
            new { orgName = "15604 " + NewId(), orgType = "MAO" });
        Assert.Equal(HttpStatusCode.Created, rsp.StatusCode);
        return (await rsp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orgId").GetString()!;
    }

    private static async Task AssertOkVersionUnknownAsync(HttpResponseMessage rsp)
    {
        Assert.Equal(HttpStatusCode.BadRequest, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("ok_version_unknown", body.GetProperty("error").GetString());
        Assert.Equal("OK-versionen OK99 findes ikke.", body.GetProperty("message").GetString());
    }

    private async Task<string> OrgSnapshotAsync()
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

    private async Task<string> OrgKeysAsync(string orgId)
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT agreement_code || '/' || ok_version FROM organizations WHERE org_id = @o", conn);
        cmd.Parameters.AddWithValue("o", orgId);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    // ─── Helpers ─────────────────────────────────────────────────────────

    private static string NewId() => "u15604_" + Guid.NewGuid().ToString("N")[..10];

    private static string NewCode() => "K15604_" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    private static HttpClient Admin(WebApplicationFactory<Program> host)
        => Client(host, "ADMIN_15604", StatsTidRoles.GlobalAdmin, new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL"));

    private static HttpClient Client(WebApplicationFactory<Program> host, string actorId, string role, RoleScope scope)
    {
        var tokens = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = DevFallbackSigningKey,
            ExpirationMinutes = 60,
        });
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            tokens.GenerateToken(employeeId: actorId, name: actorId, role: role, agreementCode: "AC",
                orgId: scope.OrgId, scopes: new[] { scope }));
        return client;
    }

    private static Task<HttpResponseMessage> CreateAsync(
        HttpClient client, string userId, string agreementCode, string okVersion, string? email = null,
        string? employmentStartDate = null)
        => client.PostAsJsonAsync("/api/admin/users", new
        {
            userId,
            username = userId,
            password = "TestPassword123!",
            displayName = "15604 person",
            email,
            primaryOrgId = "STY01",
            agreementCode,
            okVersion,
            employmentStartDate,
        });

    private static async Task CreateOkAsync(
        HttpClient client, string userId, string okVersion = "OK26", string? email = null)
    {
        using var rsp = await CreateAsync(client, userId, "AC", okVersion, email);
        Assert.Equal(HttpStatusCode.Created, rsp.StatusCode);
    }

    /// <summary>
    /// A person employed from <paramref name="hired"/> whose one agreement-code row starts that day
    /// (creation stamps the row with today, so the start is moved by SQL).
    /// </summary>
    private async Task<string> CreateWithHistoryAsync(HttpClient client, string code, DateOnly hired)
    {
        var userId = NewId();
        using (var rsp = await CreateAsync(client, userId, code, "OK26",
                   employmentStartDate: hired.ToString("yyyy-MM-dd")))
            Assert.Equal(HttpStatusCode.Created, rsp.StatusCode);
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "UPDATE user_agreement_codes SET effective_from = @from WHERE user_id = @u", conn);
        cmd.Parameters.AddWithValue("from", hired);
        cmd.Parameters.AddWithValue("u", userId);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        return userId;
    }

    private static async Task<EntityTagHeaderValue> EtagAsync(HttpClient client, string userId)
    {
        using var rsp = await client.GetAsync($"/api/admin/users/{userId}");
        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.NotNull(rsp.Headers.ETag);
        return rsp.Headers.ETag!;
    }

    private static Task<HttpResponseMessage> SendAsync(
        HttpClient client, string path, object body, EntityTagHeaderValue? ifMatch)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
        if (ifMatch is not null)
            request.Headers.IfMatch.Add(ifMatch);
        return client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PutPersonAsync(HttpClient client, string userId, object body)
        => await SendAsync(client, $"/api/admin/users/{userId}", body, await CurrentEtagAsync(userId));

    private async Task<HttpResponseMessage> PutCodeAsync(
        HttpClient client, string userId, string code, string effectiveFrom, bool? carryForward = null)
        => await SendAsync(client, $"/api/admin/users/{userId}/agreement-code",
            new { agreementCode = code, effectiveFrom, carryForwardToScheduledChange = carryForward },
            await CurrentEtagAsync(userId));

    /// <summary>The version read by SQL, so a client acting on its own record needs no read access.</summary>
    private async Task<EntityTagHeaderValue> CurrentEtagAsync(string userId)
        => new($"\"{await StoredAsync("version", userId)}\"");

    private static async Task AssertNotInForceAsync(HttpResponseMessage rsp, string code, string date)
    {
        Assert.Equal(HttpStatusCode.BadRequest, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("agreement_code_not_in_force", body.GetProperty("error").GetString());
        Assert.Equal($"Overenskomsten {code} findes ikke eller gælder ikke den {date}.",
            body.GetProperty("message").GetString());
    }

    /// <summary>One text holding every stored person and agreement-code row and the event and audit counts.</summary>
    private async Task<string> SnapshotAsync()
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT concat_ws(' / ',
                (SELECT md5(string_agg(t::text, '|' ORDER BY t::text)) FROM users t),
                (SELECT md5(string_agg(t::text, '|' ORDER BY t::text)) FROM user_agreement_codes t),
                (SELECT count(*) FROM outbox_events),
                (SELECT count(*) FROM users_audit),
                (SELECT count(*) FROM user_agreement_codes_audit),
                (SELECT count(*) FROM audit_projection))
            """, conn);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    /// <summary>The e-mail in the person's latest event and latest audit row of the given kinds.</summary>
    private async Task AssertEventAndAuditEmailAsync(string userId, string eventType, string action, string? expected)
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            (SELECT 'event', event_payload::jsonb->>'email' FROM outbox_events
             WHERE stream_id = 'user-' || @u AND event_type = @type ORDER BY outbox_id DESC LIMIT 1)
            UNION ALL
            (SELECT 'audit', new_data->>'email' FROM users_audit
             WHERE user_id = @u AND action = @action ORDER BY audit_id DESC LIMIT 1)
            """, conn);
        cmd.Parameters.AddWithValue("u", userId);
        cmd.Parameters.AddWithValue("type", eventType);
        cmd.Parameters.AddWithValue("action", action);
        var found = new Dictionary<string, string?>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            found[reader.GetString(0)] = reader.IsDBNull(1) ? null : reader.GetString(1);
        Assert.Equal(2, found.Count);
        Assert.Equal(expected, found["event"]);
        Assert.Equal(expected, found["audit"]);
    }

    private async Task<string?> StoredAsync(string column, string userId)
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // column is a literal of this class; the value is a parameter.
        await using var cmd = new NpgsqlCommand($"SELECT {column}::text FROM users WHERE user_id = @u", conn);
#pragma warning restore CA2100
        cmd.Parameters.AddWithValue("u", userId);
        var value = await cmd.ExecuteScalarAsync();
        return value is DBNull or null ? null : (string)value;
    }

    private async Task<string?> CodeOnAsync(string userId, string day)
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT agreement_code FROM user_agreement_codes
            WHERE user_id = @u AND effective_from <= @day AND (effective_to IS NULL OR effective_to > @day)
            """, conn);
        cmd.Parameters.AddWithValue("u", userId);
        cmd.Parameters.AddWithValue("day", DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture));
        return (string?)await cmd.ExecuteScalarAsync();
    }

    private async Task ExecAsync(string sql, string userId)
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // sql is a literal at each call site; the value is a parameter.
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        cmd.Parameters.AddWithValue("u", userId);
        Assert.True(await cmd.ExecuteNonQueryAsync() > 0);
    }
}
