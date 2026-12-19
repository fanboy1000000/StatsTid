using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using StatsTid.Tests.Regression.Contracts;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S150 TASK-15098-T (R-D105, R-D106) — the agreement editor's requests and a few shared reads, so the facts of
/// <see cref="AgreementConfigSaveKeepsMembersTests"/> and the two consumer facts (a rest check, the employee's
/// compensation choice) build the same request.
///
/// <para>
/// <b>The 30 keys are a copy of the editor's send set</b>, pinned on the frontend by
/// <c>EXPECTED_SAVE_KEYS</c> in <c>frontend/src/pages/admin/__tests__/AgreementConfigEditor.test.tsx</c>: a reader
/// who changes one list finds the other here. The editor sends the 28 required request members, <c>description</c>
/// and <c>status</c> (the server ignores <c>status</c>, SEC033AdminConfigValidationTests); it never sends the five
/// compliance members, and no request can carry the four overtime-governance members.
/// </para>
/// </summary>
internal static class EditorSaveSupport
{
    /// <summary>The editor's save keys, in the order of the frontend pin.</summary>
    internal static readonly string[] SaveKeys =
    {
        "agreementCode", "annualNormHours", "callInMinimumHours", "callInRate", "callInWorkEnabled", "description",
        "eveningEnd", "eveningRate", "eveningStart", "eveningSupplementEnabled", "hasMerarbejde", "hasOvertime",
        "holidayRate", "holidaySupplementEnabled", "nightEnd", "nightRate", "nightStart", "nightSupplementEnabled",
        "nonWorkingTravelRate", "normModel", "okVersion", "onCallDutyEnabled", "onCallDutyRate", "status",
        "travelTimeEnabled", "weekendSaturdayRate", "weekendSundayRate", "weekendSupplementEnabled",
        "weeklyNormHours", "workingTravelRate",
    };

    /// <summary>
    /// The editor's save request for a draft: each of the 30 keys taken from the draft's by-id GET
    /// (<c>configToForm</c>), then <c>eveningRate</c> raised by <paramref name="eveningRateRise"/>.
    /// </summary>
    internal static JsonObject RequestFrom(JsonElement config, decimal eveningRateRise = 0m)
    {
        Assert.Equal(30, SaveKeys.Length);
        var request = new JsonObject();
        foreach (var key in SaveKeys)
        {
            Assert.True(config.TryGetProperty(key, out var value), $"the by-id response has no '{key}': {config.GetRawText()}");
            request[key] = JsonNode.Parse(value.GetRawText());
        }
        if (eveningRateRise != 0m)
            request["eveningRate"] = JsonValue.Create(config.GetProperty("eveningRate").GetDecimal() + eveningRateRise);
        return request;
    }

    /// <summary>
    /// The editor's create request: <c>emptyForm</c>'s 30 keys (<c>AgreementConfigEditor.tsx</c>) with the given
    /// <paramref name="agreementCode"/> and <c>okVersion</c> "OK26" (the form starts with an empty one, which the
    /// server refuses; a person types it).
    /// </summary>
    internal static JsonObject EmptyFormCreateBody(string agreementCode) => new()
    {
        ["agreementCode"] = agreementCode,
        ["okVersion"] = "OK26",
        ["status"] = "DRAFT",
        ["description"] = "",
        ["normModel"] = "WEEKLY_HOURS",
        ["weeklyNormHours"] = 37,
        ["annualNormHours"] = 1924,
        ["hasOvertime"] = false,
        ["hasMerarbejde"] = false,
        ["eveningSupplementEnabled"] = false,
        ["nightSupplementEnabled"] = false,
        ["weekendSupplementEnabled"] = false,
        ["holidaySupplementEnabled"] = false,
        ["eveningStart"] = 17,
        ["eveningEnd"] = 23,
        ["nightStart"] = 23,
        ["nightEnd"] = 6,
        ["eveningRate"] = 0,
        ["nightRate"] = 0,
        ["weekendSaturdayRate"] = 0,
        ["weekendSundayRate"] = 0,
        ["holidayRate"] = 0,
        ["onCallDutyEnabled"] = false,
        ["onCallDutyRate"] = 0,
        ["callInWorkEnabled"] = false,
        ["callInMinimumHours"] = 3,
        ["callInRate"] = 1,
        ["travelTimeEnabled"] = false,
        ["workingTravelRate"] = 1,
        ["nonWorkingTravelRate"] = 0.5m,
    };

    /// <summary>Clones <paramref name="sourceId"/> (no query: the same key) as a DRAFT; returns its id and ETag version.</summary>
    internal static async Task<(Guid Id, long Version)> CloneAsync(HttpClient admin, Guid sourceId)
    {
        using var response = await admin.PostAsync($"/api/agreement-configs/{sourceId}/clone", content: null);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created,
            $"clone of {sourceId} expected 201, got {(int)response.StatusCode}: {text}");
        return (JsonDocument.Parse(text).RootElement.GetProperty("configId").GetGuid(),
            S118ContractAssert.EtagVersion(response));
    }

    /// <summary>The by-id GET: the response body and the ETag version.</summary>
    internal static async Task<(JsonElement Config, long Version)> GetAsync(HttpClient admin, Guid id)
    {
        using var response = await admin.GetAsync($"/api/agreement-configs/{id}");
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK,
            $"GET of {id} expected 200, got {(int)response.StatusCode}: {text}");
        return (JsonDocument.Parse(text).RootElement.Clone(), S118ContractAssert.EtagVersion(response));
    }

    /// <summary>The save route: <c>PUT /api/agreement-configs/{id}</c> with <c>If-Match</c> <paramref name="version"/>.</summary>
    internal static Task<HttpResponseMessage> PutAsync(HttpClient admin, Guid id, long version, JsonObject body)
        => admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Put, $"/api/agreement-configs/{id}", body.ToJsonString(), version));

    /// <summary>A save that must answer 200; returns the new ETag version.</summary>
    internal static async Task<long> PutOkAsync(HttpClient admin, Guid id, long version, JsonObject body)
    {
        using var response = await PutAsync(admin, id, version, body);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK,
            $"save of {id} expected 200, got {(int)response.StatusCode}: {text}");
        return S118ContractAssert.EtagVersion(response);
    }

    /// <summary>
    /// A clone of <paramref name="sourceId"/> saved once with the editor's request, <c>eveningRate</c> up by 0.05;
    /// returns the draft's id and the version after the save (what the publish sends as <c>If-Match</c>).
    /// </summary>
    internal static async Task<(Guid Id, long Version)> CloneAndSaveAsync(HttpClient admin, Guid sourceId)
    {
        var (id, cloneVersion) = await CloneAsync(admin, sourceId);
        var (config, version) = await GetAsync(admin, id);
        Assert.Equal(cloneVersion, version);
        var saved = await PutOkAsync(admin, id, version, RequestFrom(config, eveningRateRise: 0.05m));
        return (id, saved);
    }
}

/// <summary>
/// S150 TASK-15098-T (R-D105, R-D106 design A; AC-3.9; QUAL-294) — a save of an agreement-configuration draft
/// changes no setting it does not carry.
///
/// <para>
/// <b>Why, in plain language.</b> The only way to change a live agreement is to copy it to a draft, edit, save and
/// publish. The save used to reset nine settings it did not carry: five working-time rules the editor never shows
/// and four overtime settings no request can carry. For HK and PROSA that switched off the shorter-rest allowance
/// and the employee's compensation choice. These facts prove that every setting a save does not carry stays as
/// stored (compared column by column over the whole table row, so a column added later is compared by itself), that
/// a sent value still replaces and an invalid one is still refused, that a save naming another key is refused with
/// nothing written, and that the audit rows record the stored row.
/// </para>
///
/// <para>
/// <b>The census.</b> A row is read as <c>to_jsonb(t)</c> and compared key by key, numbers by decimal value (37.0
/// equals 37.00). The settings are the table's columns minus ten that are not settings (<c>config_id</c>,
/// <c>status</c>, <c>created_by</c>, <c>created_at</c>, <c>updated_at</c>, <c>published_at</c>, <c>archived_at</c>,
/// <c>applies_from</c>, <c>cloned_from_id</c>, <c>version</c>); the compared keys must equal that set (38 settings
/// at the field stack's tip), so an empty comparison cannot pass. Every fact has its own database; "the off-defaults
/// draft" is built again inside each fact by <see cref="CloneOffDefaultsDraftAsync"/>. Docker-gated: CI-pending;
/// a local PostgreSQL 16 cluster run is a pre-check, not CI evidence.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class AgreementConfigSaveKeepsMembersTests : DatedConfigDockerFixture
{
    private static readonly DateOnly Monday9Nov2026 = new(2026, 11, 9);

    /// <summary>The ten table columns that are not settings (ADR-014): identity, state, stamps, links and the version.</summary>
    private static readonly string[] NotSettings =
    {
        "config_id", "status", "created_by", "created_at", "updated_at", "published_at", "archived_at",
        "applies_from", "cloned_from_id", "version",
    };

    /// <summary>The nine compliance and overtime-governance settings, every one off its default (init.sql's column defaults).</summary>
    private const string OffDefaultsJson =
        """
        {"max_daily_hours":12.5,"minimum_rest_hours":11.5,"rest_period_derogation_allowed":true,
         "weekly_max_hours_reference_period":4,"voluntary_unsocial_hours_allowed":false,
         "default_compensation_model":"UDBETALING","employee_compensation_choice":true,
         "max_overtime_hours_per_period":25,"overtime_requires_pre_approval":true}
        """;

    /// <summary>The nine settings at their defaults, as a create stores them.</summary>
    private const string DefaultsJson =
        """
        {"max_daily_hours":13.0,"minimum_rest_hours":11.0,"rest_period_derogation_allowed":false,
         "weekly_max_hours_reference_period":17,"voluntary_unsocial_hours_allowed":true,
         "default_compensation_model":"AFSPADSERING","employee_compensation_choice":false,
         "max_overtime_hours_per_period":0,"overtime_requires_pre_approval":false}
        """;

    private const string HkOk26SeedDescription = "HK OK26 \u2014 Handels- og kontorfunktion\u00e6rer";

    private static readonly (string Code, string Ok)[] SeededLive =
    {
        ("AC", "OK24"), ("AC", "OK26"), ("HK", "OK24"), ("HK", "OK26"), ("PROSA", "OK24"), ("PROSA", "OK26"),
        ("AC_RESEARCH", "OK24"), ("AC_RESEARCH", "OK26"), ("AC_TEACHING", "OK24"), ("AC_TEACHING", "OK26"),
    };

    // ── Fact 1 ────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// AC-3.9, clause 1. For each of the ten seeded live configurations in one database: the source row is read,
    /// cloned, the clone read and saved with the editor's request (<c>eveningRate</c> up by 0.05), and published
    /// dated Monday 2 November 2026 with today Monday 9 November 2026. The published row equals the source in every
    /// other setting, and its <c>evening_rate</c> is the source's plus 0.05. The fact collects every mismatch of
    /// every pair before it asserts.
    ///
    /// <para>
    /// <b>Kind: F (on the four HK and PROSA rows; R on the six others).</b> Docker, CI-pending. <b>Red conditions</b>
    /// (the parent of TASK-15098): the save turned <c>rest_period_derogation_allowed</c> (the request's default) and
    /// <c>employee_compensation_choice</c> (the entity's default) off, so exactly eight mismatches: those two
    /// settings on HK and PROSA, OK24 and OK26. The six other seeds hold the defaults in all nine settings, so
    /// they equal their source even when reset (R). Source: init.sql's ten seeds, which differ from the column
    /// defaults in those two settings on those four rows and nowhere else.
    /// </para>
    /// </summary>
    [Fact]
    public async Task EverySeededLiveConfig_CloneSaveOneRatePublish_EveryOtherColumnEqualsTheSource()
    {
        using var admin = AdminAt(Monday9Nov2026);
        var mismatches = new List<string>();
        var compared = 0;

        foreach (var (code, ok) in SeededLive)
        {
            var sourceId = await ScalarAsync<Guid>(
                "SELECT config_id FROM agreement_configs WHERE agreement_code = @c AND ok_version = @o AND status = 'ACTIVE'",
                ("c", code), ("o", ok));
            Assert.NotEqual(Guid.Empty, sourceId);
            var source = await CensusAsync(sourceId);
            var settings = await SettingKeysAsync(source);

            var (cloneId, version) = await EditorSaveSupport.CloneAndSaveAsync(admin, sourceId);
            await PublishOkAsync(admin, cloneId, version, "2026-11-02");
            var published = await CensusAsync(cloneId);
            Assert.Equal("ACTIVE", published.GetProperty("status").GetString());

            var otherKeys = settings.Where(k => k != "evening_rate").ToArray();
            compared = otherKeys.Length;
            foreach (var (key, text) in Differences(source, published, otherKeys))
                mismatches.Add($"{code}/{ok} {key}: {text}");

            var expectedRate = source.GetProperty("evening_rate").GetDecimal() + 0.05m;
            if (published.GetProperty("evening_rate").GetDecimal() != expectedRate)
                mismatches.Add($"{code}/{ok} evening_rate: expected {expectedRate}, stored {published.GetProperty("evening_rate").GetRawText()}");
        }

        Assert.True(mismatches.Count == 0,
            $"a clone saved with one changed rate and published must equal its source in the {compared} other settings; "
            + $"{mismatches.Count} mismatches:\n" + string.Join("\n", mismatches));
    }

    // ── Facts 2 and 3 ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// AC-3.9, clause 2. A clone of HK OK26 whose nine compliance and overtime-governance settings are set by SQL
    /// to 12.5, 11.5, TRUE, 4, FALSE, UDBETALING, TRUE, 25, TRUE (each differs from its default) is saved with the
    /// editor's request, <c>eveningRate</c> up by 0.05. It answers 200 and the row differs from before the save in
    /// <c>evening_rate</c> alone (<c>updated_at</c> and <c>version</c> excepted); the nine hold their set values.
    ///
    /// <para>
    /// <b>Kind: F.</b> Docker, CI-pending. <b>Red conditions</b> (the parent): all nine are back at their defaults
    /// (13.0, 11.0, FALSE, 17, TRUE, AFSPADSERING, FALSE, 0, FALSE): the five because the request type defaults each
    /// it does not carry, the four because the draft UPDATE writes the entity's defaults; the census names them.
    /// </para>
    /// </summary>
    [Fact]
    public async Task DraftOffDefaults_EditorSave_KeepsEveryComplianceAndGovernanceMember()
    {
        using var admin = AdminAt(Monday9Nov2026);
        var (id, version) = await CloneOffDefaultsDraftAsync(admin);
        var before = await CensusAsync(id);
        var (config, _) = await EditorSaveSupport.GetAsync(admin, id);

        await EditorSaveSupport.PutOkAsync(admin, id, version, EditorSaveSupport.RequestFrom(config, eveningRateRise: 0.05m));

        var after = await CensusAsync(id);
        AssertOnlyChanged(before, after, "evening_rate");
        AssertSettingsEqual(JsonDocument.Parse(OffDefaultsJson).RootElement, after, "the nine settings after the save");
    }

    /// <summary>
    /// AC-3.9, clause 3 (a sent value still replaces). On the off-defaults draft the editor's request plus
    /// <c>"maxDailyHours": 12</c> answers 200 and stores 12; no other setting changes.
    ///
    /// <para>
    /// <b>Kind: R on the replaced value</b> (the parent also stores 12), <b>F on the "every other setting is kept" leg</b>.
    /// Docker, CI-pending. <b>Red conditions</b> (the parent): the other eight settings of the nine are reset, so the
    /// census names them.
    /// </para>
    /// </summary>
    [Fact]
    public async Task EditorSave_SentComplianceValue_Replaces()
    {
        using var admin = AdminAt(Monday9Nov2026);
        var (id, version) = await CloneOffDefaultsDraftAsync(admin);
        var before = await CensusAsync(id);
        var (config, _) = await EditorSaveSupport.GetAsync(admin, id);
        var request = EditorSaveSupport.RequestFrom(config);
        request["maxDailyHours"] = 12;

        await EditorSaveSupport.PutOkAsync(admin, id, version, request);

        var after = await CensusAsync(id);
        AssertOnlyChanged(before, after, "max_daily_hours");
        Assert.Equal(12m, after.GetProperty("max_daily_hours").GetDecimal());
    }

    // ── Fact 4 ────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// AC-3.9, clause 3 (null keeps). On the off-defaults draft the editor's request plus
    /// <c>"minimumRestHours": null</c> answers 200 and the stored 11.5 is kept (as is every other setting).
    ///
    /// <para>
    /// <b>Kind: F.</b> Docker, CI-pending. <b>Red conditions</b> (the parent): 400, because the binder refuses null
    /// for a non-nullable member.
    /// </para>
    /// </summary>
    [Fact]
    public async Task EditorSave_NullComplianceMember_KeepsTheStoredValue()
    {
        using var admin = AdminAt(Monday9Nov2026);
        var (id, version) = await CloneOffDefaultsDraftAsync(admin);
        var before = await CensusAsync(id);
        var (config, _) = await EditorSaveSupport.GetAsync(admin, id);
        var request = EditorSaveSupport.RequestFrom(config);
        request["minimumRestHours"] = null;

        await EditorSaveSupport.PutOkAsync(admin, id, version, request);

        var after = await CensusAsync(id);
        Assert.Equal(11.5m, after.GetProperty("minimum_rest_hours").GetDecimal());
        AssertOnlyChanged(before, after);
    }

    /// <summary>
    /// AC-3.9, clause 3 (a description left out is kept). On a clone of HK OK26 the editor's request with
    /// <c>"description": null</c>, and again with the key removed, each answers 200 and the stored description is the
    /// seed's, "HK OK26 — Handels- og kontorfunktionærer".
    ///
    /// <para>
    /// <b>Kind: F.</b> Docker, CI-pending. <b>Red conditions</b> (the parent): the description is NULL after either
    /// save, because the builder takes the request's description as it is.
    /// </para>
    /// </summary>
    [Fact]
    public async Task EditorSave_NullOrAbsentDescription_KeepsTheStoredText()
    {
        using var admin = AdminAt(Monday9Nov2026);
        var (id, version) = await CloneHkOk26DraftAsync(admin);
        var (config, _) = await EditorSaveSupport.GetAsync(admin, id);
        Assert.Equal(HkOk26SeedDescription, config.GetProperty("description").GetString());

        var withNull = EditorSaveSupport.RequestFrom(config);
        withNull["description"] = null;
        version = await EditorSaveSupport.PutOkAsync(admin, id, version, withNull);
        Assert.Equal(HkOk26SeedDescription, await DescriptionAsync(id));

        var withoutKey = EditorSaveSupport.RequestFrom(config);
        withoutKey.Remove("description");
        await EditorSaveSupport.PutOkAsync(admin, id, version, withoutKey);
        Assert.Equal(HkOk26SeedDescription, await DescriptionAsync(id));
    }

    /// <summary>
    /// AC-3.9, clause 3 (an empty description stores empty). The editor's request with <c>"description": ""</c>
    /// answers 200 and stores "".
    ///
    /// <para>
    /// <b>Kind: R.</b> Docker, CI-pending. The parent also stores "".
    /// </para>
    /// </summary>
    [Fact]
    public async Task EditorSave_EmptyDescription_StoresEmpty()
    {
        using var admin = AdminAt(Monday9Nov2026);
        var (id, version) = await CloneHkOk26DraftAsync(admin);
        var (config, _) = await EditorSaveSupport.GetAsync(admin, id);
        var request = EditorSaveSupport.RequestFrom(config);
        request["description"] = "";

        await EditorSaveSupport.PutOkAsync(admin, id, version, request);

        Assert.Equal("", await DescriptionAsync(id));
    }

    // ── Fact 5 ────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// AC-3.9 (a create still defaults what it does not carry). The editor's create request (<c>emptyForm</c>'s 30
    /// keys, a test-unique agreement code, OK26) answers 201 and stores the nine settings at their defaults
    /// (13.0, 11.0, FALSE, 17, TRUE, AFSPADSERING, FALSE, 0, FALSE).
    ///
    /// <para>
    /// <b>Kind: R.</b> Docker, CI-pending. The parent stores the same defaults.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Create_EditorShape_StoresTheDefaults()
    {
        using var admin = AdminAt(Monday9Nov2026);
        var (id, _) = await CreateDraftAsync(admin, EditorSaveSupport.EmptyFormCreateBody(UniqueCode("S150K")));

        AssertSettingsEqual(JsonDocument.Parse(DefaultsJson).RootElement, await CensusAsync(id), "a create's nine settings");
    }

    // ── Fact 6 (the Docker leg; the two SEC-033 unit-level pins stay in SEC033AdminConfigValidationTests) ──

    /// <summary>
    /// AC-3.9, clause 3 (a sent invalid value is still refused, SEC-033). On the off-defaults draft the editor's
    /// request plus <c>"minimumRestHours": 0</c> answers 400 and the row (version included) is unchanged.
    ///
    /// <para>
    /// <b>Kind: R.</b> Docker, CI-pending. The parent also answers 400 with nothing written.
    /// </para>
    /// </summary>
    [Fact]
    public async Task EditorSave_SentMinimumRestZero_Refused400_NothingChanged()
    {
        using var admin = AdminAt(Monday9Nov2026);
        var (id, version) = await CloneOffDefaultsDraftAsync(admin);
        var before = await CensusAsync(id);
        var (config, _) = await EditorSaveSupport.GetAsync(admin, id);
        var request = EditorSaveSupport.RequestFrom(config);
        request["minimumRestHours"] = 0;

        using var response = await EditorSaveSupport.PutAsync(admin, id, version, request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertUnchanged(before, await CensusAsync(id));
    }

    // ── Fact 7 ────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// AC-3.9, clause 6 (the audit records the stored row). The off-defaults draft's save: the <c>UPDATED</c> row of
    /// <c>agreement_config_audit</c> has a <c>previous_data</c> naming the 38 settings, each equal to the draft's
    /// stored value before the save, and a <c>new_data</c> naming the 38, each equal to the stored row after it. The
    /// keys keep the server's spelling (the member names as written); each maps mechanically to its column
    /// (PascalCase to snake_case). The editor's create: its <c>CREATED</c> row's <c>new_data</c> names the 38, each
    /// equal to the created row (the defaults), and its <c>previous_data</c> is null.
    ///
    /// <para>
    /// <b>Kind: F.</b> Docker, CI-pending. <b>Red conditions</b> (the parent): <c>new_data</c> is the request, so
    /// neither row has the four overtime-governance keys (<c>DefaultCompensationModel</c>,
    /// <c>EmployeeCompensationChoice</c>, <c>MaxOvertimeHoursPerPeriod</c>, <c>OvertimeRequiresPreApproval</c>), the
    /// save's <c>new_data</c> holds the reset values, and its <c>previous_data</c> lacks the same four.
    /// </para>
    /// </summary>
    [Fact]
    public async Task EditorSave_AuditRows_RecordTheStoredRow()
    {
        using var admin = AdminAt(Monday9Nov2026);
        var problems = new List<string>();

        var (id, version) = await CloneOffDefaultsDraftAsync(admin);
        var before = await CensusAsync(id);
        var settings = await SettingKeysAsync(before);
        var (config, _) = await EditorSaveSupport.GetAsync(admin, id);
        await EditorSaveSupport.PutOkAsync(admin, id, version, EditorSaveSupport.RequestFrom(config, eveningRateRise: 0.05m));
        var after = await CensusAsync(id);

        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM agreement_config_audit WHERE config_id = @id AND action = 'UPDATED'", ("id", id)));
        var updated = await AuditRowAsync(id, "UPDATED");
        problems.AddRange(AuditDifferences(updated.GetProperty("previous"), before, settings, "UPDATED previous_data"));
        problems.AddRange(AuditDifferences(updated.GetProperty("new"), after, settings, "UPDATED new_data"));

        var (createdId, _) = await CreateDraftAsync(admin, EditorSaveSupport.EmptyFormCreateBody(UniqueCode("S150A")));
        var created = await CensusAsync(createdId);
        var createdAudit = await AuditRowAsync(createdId, "CREATED");
        Assert.Equal(JsonValueKind.Null, createdAudit.GetProperty("previous").ValueKind);
        problems.AddRange(AuditDifferences(createdAudit.GetProperty("new"), created, settings, "CREATED new_data"));

        Assert.True(problems.Count == 0,
            $"the audit rows must record the stored row, all {settings.Length} settings; {problems.Count} problems:\n"
            + string.Join("\n", problems));
    }

    // ── Fact 8 ────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// AC-3.9, clause 5 (a save naming another key is refused, SEC-034's rule; T98-4). Two legs on the off-defaults
    /// draft: the editor's request with <c>agreementCode</c> changed, then with <c>okVersion</c> changed. Each
    /// answers 409 with the ruled sentence; the draft's row (version included) is unchanged; there is no
    /// <c>UPDATED</c> audit row and no new <c>AgreementConfigUpdated</c> outbox row for the draft (counted by the stream
    /// <c>agreement-config-{id}</c>, with a positive control: the same count is 1 after a real save of another draft).
    ///
    /// <para>
    /// <b>Kind: F.</b> Docker, CI-pending. <b>Red conditions</b> (the parent): 200, and the audit row's
    /// <c>new_data</c> and the event name the body's key.
    /// </para>
    /// </summary>
    [Fact]
    public async Task EditorSave_DifferentKey_Refused409_NothingWritten()
    {
        using var admin = AdminAt(Monday9Nov2026);
        var (id, version) = await CloneOffDefaultsDraftAsync(admin);
        var before = await CensusAsync(id);
        var (config, _) = await EditorSaveSupport.GetAsync(admin, id);

        // Positive control (R-5a-186): the outbox query below counts 1 after a real save of another draft in this database,
        // so a count that stays put after the refused saves is a count that could have moved.
        var (controlId, controlVersion) = await CloneOffDefaultsDraftAsync(admin);
        var (controlConfig, _) = await EditorSaveSupport.GetAsync(admin, controlId);
        await EditorSaveSupport.PutOkAsync(admin, controlId, controlVersion, EditorSaveSupport.RequestFrom(controlConfig, eveningRateRise: 0.05m));
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @stream AND event_type = 'AgreementConfigUpdated'",
            ("stream", $"agreement-config-{controlId}")));
        var eventsBefore = await CountAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @stream AND event_type = 'AgreementConfigUpdated'",
            ("stream", $"agreement-config-{id}"));

        foreach (var (member, other) in new[] { ("agreementCode", "OTHERCODE"), ("okVersion", "OK24") })
        {
            var request = EditorSaveSupport.RequestFrom(config, eveningRateRise: 0.05m);
            request[member] = other;

            using var response = await EditorSaveSupport.PutAsync(admin, id, version, request);
            var text = await response.Content.ReadAsStringAsync();

            Assert.True(response.StatusCode == HttpStatusCode.Conflict,
                $"a save naming another {member} expected 409, got {(int)response.StatusCode}: {text}");
            Assert.Equal(
                "An agreement configuration's AgreementCode and OkVersion cannot change; clone it to the other key instead.",
                JsonDocument.Parse(text).RootElement.GetProperty("error").GetString());
            AssertUnchanged(before, await CensusAsync(id));
            Assert.Equal(0L, await CountAsync(
                "SELECT COUNT(*) FROM agreement_config_audit WHERE config_id = @id AND action = 'UPDATED'", ("id", id)));
            Assert.Equal(eventsBefore, await CountAsync(
                "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @stream AND event_type = 'AgreementConfigUpdated'",
                ("stream", $"agreement-config-{id}")));
        }
    }

    // ── Stale If-Match ────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// A save with a version that is no longer the stored one answers 412 and writes nothing (T98-3: the locked read's
    /// failure paths answer as before). The off-defaults draft is saved once with its first ETag (200), then again with
    /// the same first ETag: 412. The stored row equals the first save's result, and the draft has exactly one
    /// <c>UPDATED</c> audit row.
    ///
    /// <para>
    /// <b>Kind: R.</b> Docker, CI-pending. <b>Red conditions</b>: under the task-local mutation that drops the version
    /// check from <c>UpdateDraftAsync</c> (the <c>currentVersion != expectedVersion</c> test), the second save answers
    /// 200 and the 412 assertion fails.
    /// </para>
    /// </summary>
    [Fact]
    public async Task EditorSave_StaleIfMatch_Refused412_NothingWritten()
    {
        using var admin = AdminAt(Monday9Nov2026);
        var (id, firstVersion) = await CloneOffDefaultsDraftAsync(admin);
        var (config, _) = await EditorSaveSupport.GetAsync(admin, id);
        await EditorSaveSupport.PutOkAsync(admin, id, firstVersion, EditorSaveSupport.RequestFrom(config, eveningRateRise: 0.05m));
        var afterFirst = await CensusAsync(id);

        using var stale = await EditorSaveSupport.PutAsync(
            admin, id, firstVersion, EditorSaveSupport.RequestFrom(config, eveningRateRise: 0.10m));

        var text = await stale.Content.ReadAsStringAsync();
        Assert.True(stale.StatusCode == HttpStatusCode.PreconditionFailed,
            $"a save with a stale If-Match expected 412, got {(int)stale.StatusCode}: {text}");
        AssertUnchanged(afterFirst, await CensusAsync(id));
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM agreement_config_audit WHERE config_id = @id AND action = 'UPDATED'", ("id", id)));
    }

    // ── Helpers ───────────────────────────────────────────────────────────────────────────────

    private async Task<(Guid Id, long Version)> CloneHkOk26DraftAsync(HttpClient admin)
    {
        var sourceId = await ScalarAsync<Guid>(
            "SELECT config_id FROM agreement_configs WHERE agreement_code = 'HK' AND ok_version = 'OK26' AND status = 'ACTIVE'");
        return await EditorSaveSupport.CloneAsync(admin, sourceId);
    }

    /// <summary>A clone of HK OK26 whose nine compliance and overtime-governance settings are set by SQL, each off its default.</summary>
    private async Task<(Guid Id, long Version)> CloneOffDefaultsDraftAsync(HttpClient admin)
    {
        var (id, _) = await CloneHkOk26DraftAsync(admin);
        await ExecAsync(
            """
            UPDATE agreement_configs SET max_daily_hours = 12.5, minimum_rest_hours = 11.5,
                rest_period_derogation_allowed = TRUE, weekly_max_hours_reference_period = 4,
                voluntary_unsocial_hours_allowed = FALSE, default_compensation_model = 'UDBETALING',
                employee_compensation_choice = TRUE, max_overtime_hours_per_period = 25,
                overtime_requires_pre_approval = TRUE
            WHERE config_id = @id AND status = 'DRAFT'
            """,
            ("id", id));
        var (_, version) = await EditorSaveSupport.GetAsync(admin, id);
        return (id, version);
    }

    private Task<string?> DescriptionAsync(Guid id)
        => ScalarAsync<string>("SELECT description FROM agreement_configs WHERE config_id = @id", ("id", id));

    /// <summary>One row of <c>agreement_configs</c> as <c>to_jsonb</c>: every column, numbers keeping their stored scale.</summary>
    private async Task<JsonElement> CensusAsync(Guid id)
    {
        var text = await ScalarAsync<string>(
            "SELECT to_jsonb(t)::text FROM agreement_configs t WHERE config_id = @id", ("id", id));
        Assert.NotNull(text);
        return JsonDocument.Parse(text!).RootElement.Clone();
    }

    /// <summary>The audit row's two data members as <c>{"previous":…,"new":…}</c>.</summary>
    private async Task<JsonElement> AuditRowAsync(Guid id, string action)
    {
        var text = await ScalarAsync<string>(
            "SELECT jsonb_build_object('previous', previous_data, 'new', new_data)::text FROM agreement_config_audit WHERE config_id = @id AND action = @action",
            ("id", id), ("action", action));
        Assert.NotNull(text);
        return JsonDocument.Parse(text!).RootElement.Clone();
    }

    /// <summary>
    /// The compared keys: the table's columns minus <see cref="NotSettings"/>. They must equal the row's own keys
    /// minus the same list (a column the census missed would otherwise go uncompared) and include the nine.
    /// </summary>
    private async Task<string[]> SettingKeysAsync(JsonElement census)
    {
        var columns = await ScalarAsync<string>(
            "SELECT string_agg(column_name, ',' ORDER BY column_name) FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = 'agreement_configs'");
        var settings = columns!.Split(',').Except(NotSettings).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        var rowKeys = census.EnumerateObject().Select(p => p.Name).Except(NotSettings).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        Assert.Equal(settings, rowKeys);
        foreach (var nine in JsonDocument.Parse(DefaultsJson).RootElement.EnumerateObject())
            Assert.Contains(nine.Name, settings);
        Assert.Contains("evening_rate", settings);
        Assert.Contains("description", settings);
        return settings;
    }

    /// <summary>
    /// Asserts that <paramref name="after"/> differs from <paramref name="before"/> in exactly the
    /// <paramref name="changed"/> columns, every column but <c>updated_at</c> and <c>version</c> compared (so a column
    /// added later is compared by itself).
    /// </summary>
    private static void AssertOnlyChanged(JsonElement before, JsonElement after, params string[] changed)
        => AssertChange(before, after, new[] { "updated_at", "version" }, changed);

    /// <summary>Asserts that no column of the row changed, <c>updated_at</c> and <c>version</c> included (nothing was written).</summary>
    private static void AssertUnchanged(JsonElement before, JsonElement after)
        => AssertChange(before, after, Array.Empty<string>(), Array.Empty<string>());

    private static void AssertChange(JsonElement before, JsonElement after, string[] ignore, string[] changed)
    {
        var keys = before.EnumerateObject().Select(p => p.Name).Except(ignore).ToArray();
        var differences = Differences(before, after, keys);
        var actual = differences.Select(d => d.Key).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        var expected = changed.OrderBy(k => k, StringComparer.Ordinal).ToArray();
        Assert.True(actual.SequenceEqual(expected),
            $"expected the row to change in [{string.Join(", ", expected)}] alone; it changed in "
            + $"[{string.Join(", ", actual)}]:\n" + string.Join("\n", differences.Select(d => $"{d.Key}: {d.Text}")));
    }

    /// <summary>Asserts that every setting of <paramref name="expected"/> equals the row's.</summary>
    private static void AssertSettingsEqual(JsonElement expected, JsonElement row, string what)
    {
        var differences = Differences(row, expected, expected.EnumerateObject().Select(p => p.Name));
        Assert.True(differences.Count == 0,
            $"{what} must equal the expected values; mismatches (stored -> expected):\n"
            + string.Join("\n", differences.Select(d => $"{d.Key}: {d.Text}")));
    }

    /// <summary>The audit object's keys (PascalCase) mapped to columns must be exactly <paramref name="settings"/>, each value equal to the row's.</summary>
    private static List<string> AuditDifferences(JsonElement audit, JsonElement row, string[] settings, string what)
    {
        var problems = new List<string>();
        if (audit.ValueKind != JsonValueKind.Object)
        {
            problems.Add($"{what}: not an object ({audit.ValueKind})");
            return problems;
        }
        var byColumn = audit.EnumerateObject().ToDictionary(p => Snake(p.Name), p => p.Value, StringComparer.Ordinal);
        foreach (var missing in settings.Except(byColumn.Keys))
            problems.Add($"{what}: no key for {missing}");
        foreach (var extra in byColumn.Keys.Except(settings))
            problems.Add($"{what}: unexpected key {extra}");
        foreach (var key in settings.Where(byColumn.ContainsKey))
            if (!JsonValuesEqual(byColumn[key], row.GetProperty(key)))
                problems.Add($"{what}: {key} audit {byColumn[key].GetRawText()} but stored {row.GetProperty(key).GetRawText()}");
        return problems;
    }

    /// <summary>PascalCase member name to snake_case column name: <c>OkVersion</c> to <c>ok_version</c>.</summary>
    private static string Snake(string pascal) => Regex.Replace(pascal, "(?<!^)([A-Z])", "_$1").ToLowerInvariant();

    private static List<(string Key, string Text)> Differences(JsonElement left, JsonElement right, IEnumerable<string> keys)
    {
        var differences = new List<(string, string)>();
        foreach (var key in keys)
        {
            var l = left.GetProperty(key);
            var r = right.GetProperty(key);
            if (!JsonValuesEqual(l, r))
                differences.Add((key, $"{l.GetRawText()} -> {r.GetRawText()}"));
        }
        return differences;
    }

    /// <summary>Numbers by decimal value (37.0 equals 37.00); every other kind by kind and text.</summary>
    private static bool JsonValuesEqual(JsonElement x, JsonElement y)
    {
        if (x.ValueKind == JsonValueKind.Number && y.ValueKind == JsonValueKind.Number)
            return x.GetDecimal() == y.GetDecimal();
        if (x.ValueKind != y.ValueKind)
            return false;
        return x.ValueKind == JsonValueKind.String ? x.GetString() == y.GetString() : x.GetRawText() == y.GetRawText();
    }
}
