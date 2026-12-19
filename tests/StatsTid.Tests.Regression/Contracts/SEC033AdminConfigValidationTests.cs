using System.Net.Http;
using System.Text.Json;
using Npgsql;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;

namespace StatsTid.Tests.Regression.Contracts;

/// <summary>
/// SEC-033 — server-side range validation on the three admin config write surfaces. Before this
/// fix, money/compliance-adjacent config numbers could be set to corrupting values (the flagship:
/// <c>minimum_rest_hours = 0</c> DISABLES the daily-rest compliance check). These tests are the
/// endpoint-level (400-wiring) proof that each newly-guarded field is now rejected before persist,
/// that boundary/legitimate values still succeed, and that a representative fully-valid config on
/// each surface is not locked out. The pure per-field logic is additionally unit-tested without a
/// container in <c>StatsTid.Tests.Unit.Validation.*ValidatorTests</c>.
///
/// <para><b>Bounds are non-negativity + domain sets ONLY (owner ruling):</b> no invented upper
/// ceilings — the pre-existing <c>WeeklyNormHours &lt;= 50</c> is the only ceiling, kept as-is.</para>
///
/// <para><b>RED-before-green:</b> every <c>*_Returns400</c> case returned 2xx before the src
/// validation landed. Docker-backed (a fresh testcontainer per test, the established harness);
/// CI-deferred where no Docker daemon is present. Natural keys are <c>SEC033*</c>/<c>OKSEC033</c>,
/// disjoint from the boot seeders and every other suite.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class SEC033AdminConfigValidationTests : IAsyncLifetime
{
    private const string ActorId = "sec033_gadmin";
    private const string JwtOrg = "SEC033M";
    private const string OkVersion = "OKSEC033";
    private const string PositionCode = "SEC033_POS"; // seeded positions FK target for the PO positive control

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        _ = _factory.CreateClient(); // boot seeders

        // FK target for the position-override positive control (negatives fail before the FK).
        await ExecAsync(
            """
            INSERT INTO positions (position_code, display_label, agreement_code)
            VALUES ('SEC033_POS', 'SEC033 Testposition', 'AC')
            ON CONFLICT DO NOTHING
            """);
    }

    public async Task DisposeAsync()
    {
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    private HttpClient Admin()
        => SpecRuntimeTestSupport.CreateGlobalAdminClient(_factory, ActorId, JwtOrg);

    // ════════════════════════════════════════════════════════════════════════════════
    //  AGREEMENT-CONFIG  (POST /api/agreement-configs)
    // ════════════════════════════════════════════════════════════════════════════════

    [Fact] // flagship corruption: 0 disables the daily-rest check
    public async Task AgreementConfig_MinimumRestHoursZero_Returns400()
        => await AssertAgreement400(AgreementJson(minimumRestHours: "0"), "MinimumRestHours");

    [Fact]
    public async Task AgreementConfig_MaxDailyHoursZero_Returns400()
        => await AssertAgreement400(AgreementJson(maxDailyHours: "0"), "MaxDailyHours");

    [Fact]
    public async Task AgreementConfig_AnnualNormHoursZero_Returns400()
        => await AssertAgreement400(AgreementJson(annualNormHours: "0"), "AnnualNormHours");

    // S150 TASK-15072-T (R-D101): the fact "an agreement config with a norm period of 7 is refused (400)" retired. Its whole subject was the
    // SEC-033 rule "the norm period is one of the valid set"; the setting and the rule left with TASK-15072, and no other
    // 400 path takes that body. SEC-033's other rules stay pinned here.

    [Fact] // boundary + positive control: MinimumRestHours = 1 succeeds (S150 TASK-15072-T: the norm-period half retired with its setting)
    public async Task AgreementConfig_FullyValid_BoundaryValues_Succeeds()
    {
        using var admin = Admin();
        using var response = await admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Post, "/api/agreement-configs",
            AgreementJson(minimumRestHours: "1")));
        var body = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode == 201, $"expected 201, got {(int)response.StatusCode}: {body}");
    }

    private async Task AssertAgreement400(string json, string expectedErrorFragment)
    {
        using var admin = Admin();
        using var response = await admin.SendAsync(
            SpecRuntimeTestSupport.JsonRequest(HttpMethod.Post, "/api/agreement-configs", json));
        var body = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode == 400, $"expected 400, got {(int)response.StatusCode}: {body}");
        AssertErrorMentions(body, expectedErrorFragment);
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  ENTITLEMENT-CONFIG  (POST /api/admin/entitlement-configs)
    // ════════════════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task Entitlement_NegativeAnnualQuota_Returns400()
        => await AssertEntitlement400(EntitlementJson(annualQuota: "-1"), "AnnualQuota");

    [Fact] // non-VACATION reset_month must be 1..12 (a 400 range error, distinct from VACATION's 422)
    public async Task Entitlement_ResetMonthThirteen_NonVacation_Returns400()
        => await AssertEntitlement400(EntitlementJson(resetMonth: "13"), "ResetMonth");

    [Fact]
    public async Task Entitlement_NegativeMinAge_Returns400()
        => await AssertEntitlement400(EntitlementJson(minAge: "-1"), "MinAge");

    [Fact] // CarryoverMax = 0 is legitimate and must NOT be rejected
    public async Task Entitlement_CarryoverMaxZero_Succeeds()
    {
        using var admin = Admin();
        using var response = await admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Post, "/api/admin/entitlement-configs", EntitlementJson(carryoverMax: "0")));
        var body = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode == 201, $"expected 201, got {(int)response.StatusCode}: {body}");
    }

    private async Task AssertEntitlement400(string json, string expectedErrorFragment)
    {
        using var admin = Admin();
        using var response = await admin.SendAsync(
            SpecRuntimeTestSupport.JsonRequest(HttpMethod.Post, "/api/admin/entitlement-configs", json));
        var body = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode == 400, $"expected 400, got {(int)response.StatusCode}: {body}");
        AssertErrorMentions(body, expectedErrorFragment);
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  POSITION-OVERRIDE  (POST /api/admin/position-overrides)
    // ════════════════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task PositionOverride_WeeklyNormHoursZero_Returns400()
        => await AssertPositionOverride400(PositionOverrideJson(weeklyNormHours: "0"), "WeeklyNormHours");

    // S150 TASK-15072-T (R-D101): the fact "a position override with a norm period of 7 is refused (400)" retired, for the same reason as the
    // agreement-config twin above: the setting and its rule are gone and no other 400 path takes that body.

    [Fact]
    public async Task PositionOverride_NegativeWeeklyNormHours_Returns400() // S150 TASK-15041 (RQ-j): was NegativeFlexCap; the cap is retired, the SEC-033 range guarantee moves to the one member with a range check left
        => await AssertPositionOverride400(PositionOverrideJson(weeklyNormHours: "-1"), "WeeklyNormHours");

    [Fact] // all-null numeric fields ("don't override") is legitimate and must NOT be rejected
    public async Task PositionOverride_AllNullNumericFields_Succeeds()
    {
        using var admin = Admin();
        using var response = await admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Post, "/api/admin/position-overrides",
            PositionOverrideJson(weeklyNormHours: "null")));
        var body = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode == 201, $"expected 201, got {(int)response.StatusCode}: {body}");
    }

    [Fact] // positive control: a valid weekly norm and a Monday date (S150 TASK-15072-T: the norm-period half retired with its setting)
    public async Task PositionOverride_FullyValid_Succeeds()
    {
        using var admin = Admin();
        using var response = await admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Post, "/api/admin/position-overrides",
            // S148 C-5 (NR-P14): a weekly norm written from no value is a change; the Monday rule needs a Monday,
            // so the date is explicit (a past Monday) and the fact does not depend on the real clock's weekday.
            PositionOverrideJson(weeklyNormHours: "37.0", appliesFrom: "2026-01-05")));
        var body = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode == 201, $"expected 201, got {(int)response.StatusCode}: {body}");
    }

    private async Task AssertPositionOverride400(string json, string expectedErrorFragment)
    {
        using var admin = Admin();
        using var response = await admin.SendAsync(
            SpecRuntimeTestSupport.JsonRequest(HttpMethod.Post, "/api/admin/position-overrides", json));
        var body = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode == 400, $"expected 400, got {(int)response.StatusCode}: {body}");
        AssertErrorMentions(body, expectedErrorFragment);
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  UNKNOWN REQUEST MEMBERS ARE IGNORED  (S150 TASK-15072-T fix c1, R-5a-183 item 6)
    // ════════════════════════════════════════════════════════════════════════════════

    private const string UnknownMember = "someUnknownSetting";

    /// <summary>
    /// <b>R (CI, Docker).</b> A request that carries a member the API does not have is accepted and the member ignored. This is
    /// what keeps a client that still sends a removed setting working, pinned here without spelling any removed name. Two
    /// agreement-config drafts are created, the first with one extra made-up member and the second without; each is then edited
    /// (PUT, weekly norm 36) the same way, again the first with the extra member. Each pair answers alike (status and body, minus
    /// the draft's identity and timestamps), and the stored rows are equal.
    /// <para><b>Red conditions</b> (<c>15072-T/fix-c1/L-12</c>): the Backend's JSON options refuse unmapped members, so the
    /// first create answers 400 and the first assertion fails.</para>
    /// </summary>
    [Fact]
    public async Task AgreementConfig_UnknownRequestMember_IsIgnored_CreateAndPut()
    {
        using var admin = Admin();
        var (withId, withCreate) = await CreateDraftAsync(admin, "SEC033U1", withUnknown: true);
        var (plainId, plainCreate) = await CreateDraftAsync(admin, "SEC033U2", withUnknown: false);
        AssertSameAnswer(withCreate, plainCreate, "create");
        await AssertSameRowAsync(false, withId, plainId);

        var withPut = await PutDraftAsync(admin, withId, "SEC033U1", withUnknown: true);
        var plainPut = await PutDraftAsync(admin, plainId, "SEC033U2", withUnknown: false);
        AssertSameAnswer(withPut, plainPut, "PUT");
        await AssertSameRowAsync(false, withId, plainId);
        Assert.Equal(36m, await WeeklyNormAsync(false, withId));
    }

    /// <summary>
    /// <b>R (CI, Docker).</b> The same for a position-override create: one body with an extra made-up member, one without (another
    /// agreement code, since an ACTIVE override is one per key), each dated Monday 5 January 2026 with a weekly norm of 35. The
    /// answers are alike and the stored rows are equal. <b>Red conditions</b> (<c>15072-T/fix-c1/L-12</c>): as above, the create answers 400.
    /// </summary>
    [Fact]
    public async Task PositionOverride_UnknownRequestMember_IsIgnored_Create()
    {
        using var admin = Admin();
        var (withId, withAnswer) = await CreateOverrideAsync(admin, "SEC033PU1", withUnknown: true);
        var (plainId, plainAnswer) = await CreateOverrideAsync(admin, "SEC033PU2", withUnknown: false);
        AssertSameAnswer(withAnswer, plainAnswer, "override create");
        await AssertSameRowAsync(true, withId, plainId);
        Assert.Equal(35m, await WeeklyNormAsync(true, withId));
    }

    private static string Shaped(string json, string agreementCode, bool withUnknown, string? weeklyNorm = null)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        node["agreementCode"] = agreementCode;
        if (weeklyNorm is not null) node["weeklyNormHours"] = decimal.Parse(weeklyNorm, System.Globalization.CultureInfo.InvariantCulture);
        if (withUnknown) node[UnknownMember] = 42;
        return node.ToJsonString();
    }

    private async Task<(Guid Id, System.Text.Json.Nodes.JsonObject Answer)> CreateDraftAsync(HttpClient admin, string code, bool withUnknown)
    {
        using var rsp = await admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Post, "/api/agreement-configs", Shaped(AgreementJson(), code, withUnknown)));
        var text = await rsp.Content.ReadAsStringAsync();
        Assert.True((int)rsp.StatusCode == 201, $"create ({(withUnknown ? "with" : "without")} the extra member) expected 201, got {(int)rsp.StatusCode}: {text}");
        var answer = System.Text.Json.Nodes.JsonNode.Parse(text)!.AsObject();
        return (answer["configId"]!.GetValue<Guid>(), answer);
    }

    private async Task<System.Text.Json.Nodes.JsonObject> PutDraftAsync(HttpClient admin, Guid id, string code, bool withUnknown)
    {
        long version;
        await using (var conn = new NpgsqlConnection(_harness.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand("SELECT version FROM agreement_configs WHERE config_id = @id", conn);
            cmd.Parameters.AddWithValue("id", id);
            version = (long)(await cmd.ExecuteScalarAsync())!;
        }
        using var rsp = await admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Put, $"/api/agreement-configs/{id}", Shaped(AgreementJson(), code, withUnknown, weeklyNorm: "36.0"), ifMatchVersion: version));
        var text = await rsp.Content.ReadAsStringAsync();
        Assert.True((int)rsp.StatusCode == 200, $"PUT ({(withUnknown ? "with" : "without")} the extra member) expected 200, got {(int)rsp.StatusCode}: {text}");
        return System.Text.Json.Nodes.JsonNode.Parse(text)!.AsObject();
    }

    private async Task<(Guid Id, System.Text.Json.Nodes.JsonObject Answer)> CreateOverrideAsync(HttpClient admin, string code, bool withUnknown)
    {
        using var rsp = await admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Post, "/api/admin/position-overrides",
            Shaped(PositionOverrideJson(weeklyNormHours: "35.0", appliesFrom: "2026-01-05"), code, withUnknown)));
        var text = await rsp.Content.ReadAsStringAsync();
        Assert.True((int)rsp.StatusCode == 201, $"override create ({(withUnknown ? "with" : "without")} the extra member) expected 201, got {(int)rsp.StatusCode}: {text}");
        var answer = System.Text.Json.Nodes.JsonNode.Parse(text)!.AsObject();
        return (answer["overrideId"]!.GetValue<Guid>(), answer);
    }

    private static readonly string[] IdentityAndClock =
        { "configId", "overrideId", "agreementCode", "createdAt", "updatedAt", "timestamp", "config_id", "override_id", "agreement_code", "created_at", "updated_at" };

    private static void AssertSameAnswer(System.Text.Json.Nodes.JsonObject a, System.Text.Json.Nodes.JsonObject b, string what)
    {
        foreach (var k in IdentityAndClock) { a.Remove(k); b.Remove(k); }
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(a, b), $"{what}: the answers differ.\n{a.ToJsonString()}\n{b.ToJsonString()}");
    }

    private async Task AssertSameRowAsync(bool isOverride, Guid a, Guid b)
    {
        var table = isOverride ? "position_override_configs" : "agreement_configs";
        async Task<System.Text.Json.Nodes.JsonObject> Row(Guid id)
        {
            await using var conn = new NpgsqlConnection(_harness.ConnectionString);
            await conn.OpenAsync();
            await using var cmd = isOverride
                ? new NpgsqlCommand("SELECT to_jsonb(t)::text FROM position_override_configs t WHERE override_id = @id", conn)
                : new NpgsqlCommand("SELECT to_jsonb(t)::text FROM agreement_configs t WHERE config_id = @id", conn);
            cmd.Parameters.AddWithValue("id", id);
            var row = System.Text.Json.Nodes.JsonNode.Parse((string)(await cmd.ExecuteScalarAsync())!)!.AsObject();
            foreach (var k in IdentityAndClock) row.Remove(k);
            return row;
        }
        var ra = await Row(a); var rb = await Row(b);
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(ra, rb), $"{table}: the stored rows differ.\n{ra.ToJsonString()}\n{rb.ToJsonString()}");
    }

    private async Task<decimal> WeeklyNormAsync(bool isOverride, Guid id)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = isOverride
            ? new NpgsqlCommand("SELECT weekly_norm_hours FROM position_override_configs WHERE override_id = @id", conn)
            : new NpgsqlCommand("SELECT weekly_norm_hours FROM agreement_configs WHERE config_id = @id", conn);
        cmd.Parameters.AddWithValue("id", id);
        return (decimal)(await cmd.ExecuteScalarAsync())!;
    }

    // ─────────────────────────────── helpers ───────────────────────────────

    private static void AssertErrorMentions(string body, string fragment)
    {
        var error = JsonDocument.Parse(body).RootElement.GetProperty("error").GetString();
        Assert.Contains(fragment, error);
    }

    private async Task ExecAsync(string sql)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    // ─────────────────────────────── request bodies (raw JSON tokens for range values) ───────────────────────────────

    /// <summary>Full AgreementConfigRequest body; the fields under test are raw JSON tokens so
    /// out-of-range values (e.g. "0", "7") go on the wire verbatim. Unlisted fields are valid.</summary>
    private static string AgreementJson(
        string weeklyNormHours = "37.0", string annualNormHours = "1924.0",
        string maxDailyHours = "13.0", string minimumRestHours = "11.0")
        => $$"""
           {
             "agreementCode": "SEC033A", "okVersion": "{{OkVersion}}",
             "description": "SEC-033 validation", "normModel": "WEEKLY_HOURS",
             "weeklyNormHours": {{weeklyNormHours}},
             "annualNormHours": {{annualNormHours}},
             "hasOvertime": true, "hasMerarbejde": false,
             "eveningSupplementEnabled": true, "nightSupplementEnabled": true,
             "weekendSupplementEnabled": true, "holidaySupplementEnabled": true,
             "eveningStart": 17, "eveningEnd": 23, "nightStart": 23, "nightEnd": 6,
             "eveningRate": 0.25, "nightRate": 0.50, "weekendSaturdayRate": 0.50,
             "weekendSundayRate": 1.00, "holidayRate": 1.00,
             "onCallDutyEnabled": true, "onCallDutyRate": 0.25,
             "callInWorkEnabled": true, "callInMinimumHours": 3.0, "callInRate": 1.50,
             "travelTimeEnabled": true, "workingTravelRate": 1.00, "nonWorkingTravelRate": 0.50,
             "maxDailyHours": {{maxDailyHours}}, "minimumRestHours": {{minimumRestHours}}
           }
           """;

    /// <summary>CHILD_SICK entitlement body (not full-day-only, so no 422 day-shape guard;
    /// not VACATION, so the generic reset_month 1..12 range applies). effectiveFrom omitted ⇒ today.</summary>
    private static string EntitlementJson(
        string annualQuota = "3.0", string carryoverMax = "0", string resetMonth = "1", string minAge = "null")
        => $$"""
           { "entitlementType": "CHILD_SICK", "agreementCode": "SEC033E", "okVersion": "{{OkVersion}}",
             "annualQuota": {{annualQuota}}, "accrualModel": "IMMEDIATE", "resetMonth": {{resetMonth}},
             "carryoverMax": {{carryoverMax}}, "proRateByPartTime": false, "isPerEpisode": true,
             "minAge": {{minAge}}, "description": "SEC-033 validation", "fullDayOnly": false }
           """;

    /// <summary>Position-override body; the weekly norm is a raw JSON token so "null"
    /// (don't-override) and literals both go on the wire verbatim.</summary>
    private static string PositionOverrideJson(
        string weeklyNormHours = "37.0", string? appliesFrom = null)
        => $$"""
           { "agreementCode": "SEC033P", "okVersion": "{{OkVersion}}", "positionCode": "{{PositionCode}}",
             "weeklyNormHours": {{weeklyNormHours}},
             "appliesFrom": {{(appliesFrom is null ? "null" : "\"" + appliesFrom + "\"")}},
             "description": "SEC-033 validation" }
           """;
}
