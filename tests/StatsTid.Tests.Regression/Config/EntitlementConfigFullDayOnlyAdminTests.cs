using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S73 / TASK-7301 — the ADMIN construction-enforcement pins for the full-day-only flag
/// (SPRINT-73 R2, the S68-B1 uniform-by-construction lesson; owner ruling D-A 2026-06-13).
/// WAF&lt;Program&gt; + admin-token pattern from <see cref="EntitlementConfigEndpointTests"/>.
///
/// <list type="bullet">
///   <item><b>POST/PUT doctrine (post-S121 / owner ruling #3)</b> — <c>fullDayOnly</c> is
///     binder-REQUIRED on every entitlement write DTO: an ABSENT flag is a 400 at the BINDER
///     (the request-side lie detector; nothing reaches the guard, nothing persists). A
///     PRESENT-but-false flag on a CARE_DAY/SENIOR_DAY write → the D-A guard's 422 (the
///     second enforcement layer on TOP of the DB CHECK); nothing persists. Type-scoped: a
///     CHILD_SICK write with an explicit false is untouched by the guard (CHILD_SICK stays
///     hours-based per D-A). Pre-S121 the flag was optional and absence fell through to the
///     guard as default-false — the silent-omission trap that shipped the S118 child
///     dead-end defect.</item>
///   <item><b>Version-survival (the BACKEND pin)</b> — an admin PUT editing an UNRELATED
///     field (description) produces a Case-B successor whose <c>full_day_only</c> persists
///     TRUE, end-to-end: response DTO, the new live DB row, AND the
///     <c>EntitlementConfigCreated</c> / <c>EntitlementConfigSuperseded</c> outbox payloads
///     (the R2 additive-nullable event extension).</item>
/// </list>
/// </summary>
// ─────────────────────────────────────────────────────────────────────────────────────────────
// S142 / TASK-14201 — every business-date "today" in this file is the EUROPE/COPENHAGEN day
// (CopenhagenBusinessDate), matching the same-day gate that BOTH endpoints exercised here
// (EntitlementConfigEndpoints and the sub-resource AgreementEntitlementEndpoints) now compute.
// Both sides used to read the UTC day and agreed only by coincidence; leaving this side on UTC
// would have replaced each expected status or error-body shape below with the differently-shaped
// same-day 422 for the one-to-two hours each night between Danish and UTC midnight.
//
// THESE READS ARE FIXTURES, NOT ASSERTIONS — the same helper on the same real clock cannot
// disagree with itself. The discriminating coverage is the clock-PINNED facts (WithFixedInstant +
// BoundaryInstants + LITERAL dates) and Hosting/FixedInstantSeamTests.cs.
//
// NOT TOUCHED: the `CreatedAt`/`UpdatedAt` fixture values further down are INSTANTS, not business
// dates. They stay UTC — moving an instant is what corrupts audit ordering.
// ─────────────────────────────────────────────────────────────────────────────────────────────
[Trait("Category", "Docker")]
public sealed class EntitlementConfigFullDayOnlyAdminTests : IAsyncLifetime
{
    private const string DevFallbackSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
    }

    public async Task DisposeAsync()
    {
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    // ════════════════════════════════════════════════════════════════════════
    // POST — flag false / absent → 422; flag true → 201 with the flag everywhere.
    // ════════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task Post_CareDay_FlagFalse_Returns422_NothingPersisted()
    {
        var client = AdminClient();
        var fakeOk = "OK_S73FDO_" + Guid.NewGuid().ToString("N").Substring(0, 8);

        var rsp = await client.PostAsJsonAsync("/api/admin/entitlement-configs",
            CareDayPostBody(fakeOk, fullDayOnly: false));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("CARE_DAY", body.GetProperty("entitlementType").GetString());
        Assert.False(body.GetProperty("suppliedFullDayOnly").GetBoolean());
        Assert.Equal(0, await CountRowsAsync(fakeOk));
    }

    /// <summary>SEMANTIC FLIP (S121 / TASK-12102, owner ruling #3): pre-S121 an ABSENT flag
    /// defaulted to false and fell through to the guard's 422 — the silent-omission trap. The
    /// flag is now binder-REQUIRED, so absence is a 400 at the BINDER with nothing persisted
    /// (the structural closure), and the guard's 422 concern is re-pinned via an EXPLICIT
    /// false body (the D-A rule intact behind the binder).</summary>
    [Fact]
    public async Task Post_SeniorDay_FlagAbsent_Returns400AtBinder_NothingPersisted_ExplicitFalseStillGuard422()
    {
        var client = AdminClient();
        var fakeOk = "OK_S73FDO_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        var today = CopenhagenBusinessDate.Today(TimeProvider.System);

        // The flag is deliberately ABSENT from the body — binder-400 (ruling #3), nothing
        // reaches the guard, nothing persists.
        var absentRsp = await client.PostAsJsonAsync("/api/admin/entitlement-configs", new
        {
            entitlementType = "SENIOR_DAY",
            agreementCode = "AC",
            okVersion = fakeOk,
            annualQuota = 2m,
            accrualModel = "IMMEDIATE",
            resetMonth = 1,
            carryoverMax = 0m,
            proRateByPartTime = false,
            isPerEpisode = false,
            minAge = (int?)62,
            description = "s73-absent-flag",
            effectiveFrom = today.ToString("yyyy-MM-dd"),
        });

        Assert.Equal(HttpStatusCode.BadRequest, absentRsp.StatusCode);
        Assert.Equal(0, await CountRowsAsync(fakeOk));

        // The guard-422 re-pin: the SAME body with an EXPLICIT false passes the binder and is
        // rejected by the D-A guard — 422 with the structured error, still nothing persisted.
        var explicitFalseRsp = await client.PostAsJsonAsync("/api/admin/entitlement-configs", new
        {
            entitlementType = "SENIOR_DAY",
            agreementCode = "AC",
            okVersion = fakeOk,
            annualQuota = 2m,
            accrualModel = "IMMEDIATE",
            resetMonth = 1,
            carryoverMax = 0m,
            proRateByPartTime = false,
            isPerEpisode = false,
            minAge = (int?)62,
            description = "s73-explicit-false-flag",
            fullDayOnly = false,
            effectiveFrom = today.ToString("yyyy-MM-dd"),
        });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, explicitFalseRsp.StatusCode);
        var body = await explicitFalseRsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("SENIOR_DAY", body.GetProperty("entitlementType").GetString());
        Assert.False(body.GetProperty("suppliedFullDayOnly").GetBoolean());
        Assert.Equal(0, await CountRowsAsync(fakeOk));
    }

    [Fact]
    public async Task Post_CareDay_FlagTrue_Created_FlagOnRowResponseAndEventPayload()
    {
        var client = AdminClient();
        var fakeOk = "OK_S73FDO_" + Guid.NewGuid().ToString("N").Substring(0, 8);

        var rsp = await client.PostAsJsonAsync("/api/admin/entitlement-configs",
            CareDayPostBody(fakeOk, fullDayOnly: true));

        Assert.Equal(HttpStatusCode.Created, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("fullDayOnly").GetBoolean()); // the response DTO serves it

        // The DB row carries TRUE.
        Assert.Equal(true, await ScalarAsync(
            "SELECT full_day_only FROM entitlement_configs WHERE ok_version = @p0", fakeOk));

        // The EntitlementConfigCreated outbox payload carries the additive-nullable field.
        var payloadFlag = await ScalarAsync(
            """
            SELECT event_payload ->> 'fullDayOnly' FROM outbox_events
            WHERE stream_id = @p0 AND event_type = 'EntitlementConfigCreated'
            """, $"entitlement-config-CARE_DAY-AC-{fakeOk}");
        Assert.Equal("true", (string?)payloadFlag);
    }

    /// <summary>Type-scoped: CHILD_SICK stays hours-based per D-A — a POST with an EXPLICIT
    /// false flag is not touched by the guard (201, row FALSE). Re-expressed in S121 /
    /// TASK-12102: the flag was absent pre-ruling-#3 (absence is now a binder-400 for EVERY
    /// type); the type-scoped-unguarded concern survives on the explicit-false form.</summary>
    [Fact]
    public async Task Post_ChildSick_ExplicitFalse_NotGuarded_CreatedWithFalse()
    {
        var client = AdminClient();
        var fakeOk = "OK_S73FDO_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        var today = CopenhagenBusinessDate.Today(TimeProvider.System);

        var rsp = await client.PostAsJsonAsync("/api/admin/entitlement-configs", new
        {
            entitlementType = "CHILD_SICK",
            agreementCode = "AC",
            okVersion = fakeOk,
            annualQuota = 1m,
            accrualModel = "IMMEDIATE",
            resetMonth = 1,
            carryoverMax = 0m,
            proRateByPartTime = false,
            isPerEpisode = true,
            minAge = (int?)null,
            description = "s73-child-sick-unguarded",
            fullDayOnly = false, // S121 ruling #3: binder-required; false is guard-legal for CHILD_SICK
            effectiveFrom = today.ToString("yyyy-MM-dd"),
        });

        Assert.Equal(HttpStatusCode.Created, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(body.GetProperty("fullDayOnly").GetBoolean());
    }

    // ════════════════════════════════════════════════════════════════════════
    // PUT — flag false/absent → 422; the unrelated-field VERSION-SURVIVAL pin.
    // ════════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task Put_CareDay_FlagFalse_Returns422_LiveRowUnchanged()
    {
        var client = AdminClient();
        var (configId, version) = await ReadSeededConfigAsync(client, "CARE_DAY", "PROSA", "OK26");
        var today = CopenhagenBusinessDate.Today(TimeProvider.System);

        var rsp = await PutAsync(client, configId, "CARE_DAY", "PROSA", "OK26",
            annualQuota: 2m, description: "s73-unrule-attempt",
            effectiveFrom: today, ifMatch: version, fullDayOnly: false, minAge: null);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("CARE_DAY", body.GetProperty("entitlementType").GetString());

        // The live seed row is untouched (still one open row, flag TRUE).
        Assert.Equal(true, await ScalarAsync(
            """
            SELECT full_day_only FROM entitlement_configs
            WHERE entitlement_type = 'CARE_DAY' AND agreement_code = 'PROSA'
              AND ok_version = 'OK26' AND effective_to IS NULL
            """));
    }

    /// <summary>
    /// The R2 BACKEND version-survival pin: an admin PUT editing an UNRELATED field
    /// (description only) on the seeded SENIOR_DAY/AC/OK24 row — with the editor's
    /// round-tripped <c>fullDayOnly: true</c> — produces a Case-B successor whose flag
    /// persists TRUE on the response, the new live row, AND both event payloads.
    /// </summary>
    [Fact]
    public async Task Put_UnrelatedFieldEdit_SuccessorKeepsFlagTrue_EndToEnd()
    {
        var client = AdminClient();
        var (configId, version) = await ReadSeededConfigAsync(client, "SENIOR_DAY", "AC", "OK24");
        var today = CopenhagenBusinessDate.Today(TimeProvider.System);

        var rsp = await PutAsync(client, configId, "SENIOR_DAY", "AC", "OK24",
            annualQuota: 2m, description: "s73-unrelated-field-edit",
            effectiveFrom: today, ifMatch: version, fullDayOnly: true, minAge: 62);

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("fullDayOnly").GetBoolean());
        Assert.Equal("s73-unrelated-field-edit", body.GetProperty("description").GetString());

        // The successor (live) row carries TRUE; the closed predecessor stays TRUE.
        Assert.Equal(true, await ScalarAsync(
            """
            SELECT full_day_only FROM entitlement_configs
            WHERE entitlement_type = 'SENIOR_DAY' AND agreement_code = 'AC'
              AND ok_version = 'OK24' AND effective_to IS NULL
            """));
        Assert.Equal(true, await ScalarAsync(
            """
            SELECT full_day_only FROM entitlement_configs
            WHERE entitlement_type = 'SENIOR_DAY' AND agreement_code = 'AC'
              AND ok_version = 'OK24' AND effective_to IS NOT NULL
            """));

        // Both dual-emission payloads carry the additive-nullable field (R2).
        var streamId = "entitlement-config-SENIOR_DAY-AC-OK24";
        Assert.Equal("true", (string?)await ScalarAsync(
            """
            SELECT event_payload ->> 'fullDayOnly' FROM outbox_events
            WHERE stream_id = @p0 AND event_type = 'EntitlementConfigCreated'
            ORDER BY outbox_id DESC LIMIT 1
            """, streamId));
        Assert.Equal("true", (string?)await ScalarAsync(
            """
            SELECT event_payload ->> 'fullDayOnly' FROM outbox_events
            WHERE stream_id = @p0 AND event_type = 'EntitlementConfigSuperseded'
            ORDER BY outbox_id DESC LIMIT 1
            """, streamId));
    }

    // ════════════════════════════════════════════════════════════════════════
    // M4(a) — the SECOND admin surface: /api/agreement-configs/{id}/entitlements
    //   (AgreementEntitlementEndpoints) shares the SAME FullDayOnlyGuard predicate.
    //   The two-surface invariant is pinned so a guard regression on one surface
    //   cannot pass green on the other (the wiring-drift class this sprint closes).
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>Second surface POST — a CARE_DAY child entitlement with the flag FALSE is
    /// rejected by the shared guard (which fires before any natural-key lock) → 422.</summary>
    [Fact]
    public async Task SubResource_Post_CareDay_FlagFalse_Returns422()
    {
        var client = AdminClient();
        var parentId = await SeedAgreementConfigAsync();

        var rsp = await client.PostAsJsonAsync(
            $"/api/agreement-configs/{parentId}/entitlements",
            ChildEntitlementBody("CARE_DAY", fullDayOnly: false));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("CARE_DAY", body.GetProperty("entitlementType").GetString());
        Assert.False(body.GetProperty("suppliedFullDayOnly").GetBoolean());
    }

    /// <summary>SEMANTIC FLIP (S121 / TASK-12102, owner ruling #3 — the same flip as the
    /// primary surface, on the CHILD surface that shipped the S118 dead-end): a SENIOR_DAY
    /// child POST with the flag ABSENT is now a 400 at the BINDER (pre-S121 the DTO defaulted
    /// it to false and the guard 422'd — the silent-omission trap), with nothing persisted;
    /// the guard-422 concern is re-pinned via an EXPLICIT false body.</summary>
    [Fact]
    public async Task SubResource_Post_SeniorDay_FlagAbsent_Returns400AtBinder_ExplicitFalseStillGuard422()
    {
        var client = AdminClient();
        var (parentId, code, _) = await SeedAgreementConfigWithCodeAsync();

        var absentRsp = await client.PostAsJsonAsync(
            $"/api/agreement-configs/{parentId}/entitlements", new
            {
                entitlementType = "SENIOR_DAY",
                annualQuota = 2m,
                accrualModel = "IMMEDIATE",
                resetMonth = 1,
                carryoverMax = 0m,
                proRateByPartTime = false,
                isPerEpisode = false,
                minAge = (int?)62,
                description = "s73-subresource-absent-flag",
                // fullDayOnly deliberately ABSENT → binder-400 (ruling #3).
            });

        Assert.Equal(HttpStatusCode.BadRequest, absentRsp.StatusCode);
        Assert.Equal(0L, await ScalarAsync(
            """
            SELECT COUNT(*) FROM entitlement_configs
            WHERE entitlement_type = 'SENIOR_DAY' AND agreement_code = @p0
            """, code));

        // The guard-422 re-pin on the child surface: explicit false passes the binder and is
        // rejected by the shared D-A guard.
        var explicitFalseRsp = await client.PostAsJsonAsync(
            $"/api/agreement-configs/{parentId}/entitlements", new
            {
                entitlementType = "SENIOR_DAY",
                annualQuota = 2m,
                accrualModel = "IMMEDIATE",
                resetMonth = 1,
                carryoverMax = 0m,
                proRateByPartTime = false,
                isPerEpisode = false,
                minAge = (int?)62,
                description = "s73-subresource-explicit-false-flag",
                fullDayOnly = false,
            });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, explicitFalseRsp.StatusCode);
        var body = await explicitFalseRsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("SENIOR_DAY", body.GetProperty("entitlementType").GetString());
        Assert.False(body.GetProperty("suppliedFullDayOnly").GetBoolean());
        Assert.Equal(0L, await ScalarAsync(
            """
            SELECT COUNT(*) FROM entitlement_configs
            WHERE entitlement_type = 'SENIOR_DAY' AND agreement_code = @p0
            """, code));
    }

    /// <summary>Second surface POST — a CARE_DAY child entitlement with the flag TRUE is
    /// created (201) and the live row carries full_day_only TRUE.</summary>
    [Fact]
    public async Task SubResource_Post_CareDay_FlagTrue_Created_RowCarriesTrue()
    {
        var client = AdminClient();
        var (parentId, code, version) = await SeedAgreementConfigWithCodeAsync();

        var rsp = await client.PostAsJsonAsync(
            $"/api/agreement-configs/{parentId}/entitlements",
            ChildEntitlementBody("CARE_DAY", fullDayOnly: true));

        Assert.Equal(HttpStatusCode.Created, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("fullDayOnly").GetBoolean());

        Assert.Equal(true, await ScalarAsync(
            """
            SELECT full_day_only FROM entitlement_configs
            WHERE entitlement_type = 'CARE_DAY' AND agreement_code = @p0
              AND ok_version = @p1 AND effective_to IS NULL
            """, code, version));
    }

    // ─── helpers ─────────────────────────────────────────────────────────────

    private static object ChildEntitlementBody(string entitlementType, bool fullDayOnly)
    {
        var today = CopenhagenBusinessDate.Today(TimeProvider.System);
        return new
        {
            entitlementType,
            annualQuota = 2m,
            accrualModel = "IMMEDIATE",
            resetMonth = 1,
            carryoverMax = 0m,
            proRateByPartTime = false,
            isPerEpisode = false,
            minAge = (int?)null,
            description = "s73-subresource-test",
            fullDayOnly,
            effectiveFrom = today.ToString("yyyy-MM-dd"),
        };
    }

    /// <summary>Seeds a single ACTIVE agreement config with a unique code (so siblingConfigs
    /// count is 1 — entitlements are editable) and returns its parent configId.</summary>
    private async Task<Guid> SeedAgreementConfigAsync()
        => (await SeedAgreementConfigWithCodeAsync()).ParentId;

    private async Task<(Guid ParentId, string Code, string OkVersion)> SeedAgreementConfigWithCodeAsync()
    {
        var repo = new AgreementConfigRepository(_harness.Factory);
        var code = "S73SUB_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        var entity = NewAgreementConfig(code);
        var parentId = await repo.CreateAsync(entity, "ACTIVE");
        return (parentId, code, entity.OkVersion);
    }

    private static AgreementConfigEntity NewAgreementConfig(string code) => new()
    {
        ConfigId = Guid.Empty,
        AgreementCode = code,
        OkVersion = "OK24",
        Status = AgreementConfigStatus.ACTIVE,
        WeeklyNormHours = 37m,
        NormPeriodWeeks = 1,
        NormModel = NormModel.WEEKLY_HOURS,
        AnnualNormHours = 1924m,
        MaxFlexBalance = 100m,
        HasOvertime = true,
        HasMerarbejde = false,
        OvertimeThreshold50 = 37m,
        OvertimeThreshold100 = 40m,
        EveningSupplementEnabled = false,
        NightSupplementEnabled = false,
        WeekendSupplementEnabled = false,
        HolidaySupplementEnabled = false,
        EveningStart = 17,
        EveningEnd = 23,
        NightStart = 23,
        NightEnd = 6,
        EveningRate = 1.25m,
        NightRate = 1.5m,
        WeekendSaturdayRate = 1.5m,
        WeekendSundayRate = 2m,
        HolidayRate = 2m,
        OnCallDutyEnabled = false,
        OnCallDutyRate = 0.33m,
        CallInWorkEnabled = false,
        CallInMinimumHours = 3m,
        CallInRate = 1m,
        TravelTimeEnabled = false,
        WorkingTravelRate = 1m,
        NonWorkingTravelRate = 0.5m,
        MaxDailyHours = 13m,
        MinimumRestHours = 11m,
        RestPeriodDerogationAllowed = false,
        WeeklyMaxHoursReferencePeriod = 17,
        VoluntaryUnsocialHoursAllowed = true,
        DefaultCompensationModel = "UDBETALING",
        EmployeeCompensationChoice = false,
        MaxOvertimeHoursPerPeriod = 0m,
        OvertimeRequiresPreApproval = false,
        CreatedBy = "s73-qa",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow,
        Description = "s73-subresource-parent",
    };

    private static object CareDayPostBody(string fakeOk, bool fullDayOnly)
    {
        var today = CopenhagenBusinessDate.Today(TimeProvider.System);
        return new
        {
            entitlementType = "CARE_DAY",
            agreementCode = "AC",
            okVersion = fakeOk,
            annualQuota = 2m,
            accrualModel = "IMMEDIATE",
            resetMonth = 1,
            carryoverMax = 0m,
            proRateByPartTime = false,
            isPerEpisode = false,
            minAge = (int?)null,
            description = "s73-full-day-only-admin-test",
            fullDayOnly,
            effectiveFrom = today.ToString("yyyy-MM-dd"),
        };
    }

    private static async Task<HttpResponseMessage> PutAsync(
        HttpClient client, Guid configId, string entitlementType, string agreementCode,
        string okVersion, decimal annualQuota, string? description, DateOnly effectiveFrom,
        long ifMatch, bool fullDayOnly, int? minAge)
    {
        var req = new HttpRequestMessage(HttpMethod.Put,
            $"/api/admin/entitlement-configs/{configId}")
        {
            Content = JsonContent.Create(new
            {
                entitlementType,
                agreementCode,
                okVersion,
                annualQuota,
                accrualModel = "IMMEDIATE",
                resetMonth = 1,
                carryoverMax = 0m,
                proRateByPartTime = false,
                isPerEpisode = false,
                minAge,
                description,
                fullDayOnly,
                effectiveFrom = effectiveFrom.ToString("yyyy-MM-dd"),
            }),
        };
        req.Headers.TryAddWithoutValidation("If-Match", $"\"{ifMatch}\"");
        return await client.SendAsync(req);
    }

    private static async Task<(Guid ConfigId, long Version)> ReadSeededConfigAsync(
        HttpClient client, string entitlementType, string agreementCode, string okVersion)
    {
        var rsp = await client.GetAsync("/api/admin/entitlement-configs");
        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        var arr = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        foreach (var item in arr.EnumerateArray())
        {
            if (item.GetProperty("entitlementType").GetString() == entitlementType
                && item.GetProperty("agreementCode").GetString() == agreementCode
                && item.GetProperty("okVersion").GetString() == okVersion)
            {
                // The list response itself serves the flag (R3 admin surface) — assert TRUE
                // for the D-A types right where we read the seed row.
                Assert.True(item.GetProperty("fullDayOnly").GetBoolean());
                return (item.GetProperty("configId").GetGuid(),
                        item.GetProperty("version").GetInt64());
            }
        }
        throw new InvalidOperationException(
            $"Could not find seeded config ({entitlementType}, {agreementCode}, {okVersion}).");
    }

    private async Task<int> CountRowsAsync(string okVersion)
    {
        return Convert.ToInt32(await ScalarAsync(
            "SELECT COUNT(*) FROM entitlement_configs WHERE ok_version = @p0", okVersion));
    }

    private async Task<object?> ScalarAsync(string sql, params object[] args)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        for (var i = 0; i < args.Length; i++)
            cmd.Parameters.AddWithValue("p" + i, args[i]);
        return await cmd.ExecuteScalarAsync();
    }

    private HttpClient AdminClient()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", MintAdminToken());
        return client;
    }

    // ═════════════════════════════════════════════════════════════════════════
    // S142 / TASK-14201 — THE DISCRIMINATING FACT for census rows 4/5/6
    // (AgreementEntitlementEndpoints — the SUB-RESOURCE admin surface).
    //
    // WHAT IT PROVES: at an instant where Denmark has already turned the page to a new day but
    // Greenwich has not, the child-entitlement surface calls the DANISH day "today" — it refuses
    // the stale UTC date and names the Danish one in the body the admin is shown. This surface
    // needs its own pin because it is a SEPARATE copy of the same-day gate: the two admin
    // surfaces were converted independently, so proving one says nothing about the other. That is
    // exactly the wiring-drift class this file already exists to guard (the S68-B1 lesson).
    //
    // WHY IT IS BUILT THIS WAY: every other "today" in this file is read off the real clock, which
    // makes it a fixture, not evidence. This fact PINS the server clock and states expected dates
    // as LITERALS. WithFixedToday(DateOnly) is unusable — it pins UTC MIDNIGHT, where the two
    // calendars always agree. The instant is 2026-07-15 22:30Z; Copenhagen is CEST (+02:00) so it
    // is already 00:30 on the 16th there, killing a no-conversion AND a hardcoded +01:00
    // implementation at once (see BoundaryInstants).
    //
    // RED ON THE PRE-CHANGE CODE: with the endpoint on DateTime.UtcNow.Date the server's "today"
    // is 2026-07-15, so the UTC-dated POST is ACCEPTED (201) rather than refused and the
    // Danish-dated one is refused. Docker-gated → CI-VERIFIED, not verified locally.
    // ═════════════════════════════════════════════════════════════════════════
    [Fact]
    public async Task SubResource_Post_AtCopenhagenDayRollover_TreatsTheDanishDayAsToday()
    {
        using var pinned = _factory.WithFixedInstant(
            BoundaryInstants.SummerEveningAlreadyTomorrowInCopenhagen);
        // PAT-008 boot order: the PINNED host boots before the fixture is seeded below, so the
        // startup seeders cannot re-run over it.
        var client = pinned.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", MintAdminToken());

        var (parentId, code, _) = await SeedAgreementConfigWithCodeAsync();

        // (a) The UTC calendar day is REFUSED, and the 422 names the DANISH day as today.
        var staleRsp = await client.PostAsJsonAsync(
            $"/api/agreement-configs/{parentId}/entitlements",
            BoundaryChildBody("2026-07-15"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, staleRsp.StatusCode);
        var staleBody = await staleRsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("2026-07-15", staleBody.GetProperty("suppliedEffectiveFrom").GetString());
        Assert.Equal("2026-07-16", staleBody.GetProperty("today").GetString());

        // (b) The DANISH calendar day is ACCEPTED and STORED on that day.
        var okRsp = await client.PostAsJsonAsync(
            $"/api/agreement-configs/{parentId}/entitlements",
            BoundaryChildBody("2026-07-16"));
        Assert.Equal(HttpStatusCode.Created, okRsp.StatusCode);

        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT effective_from FROM entitlement_configs
            WHERE entitlement_type = 'VACATION' AND agreement_code = @p0
            """, conn);
        cmd.Parameters.AddWithValue("p0", code);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(new DateOnly(2026, 7, 16), reader.GetFieldValue<DateOnly>(0));
    }

    /// <summary>A guard-legal child body whose only variable of interest is
    /// <paramref name="effectiveFrom"/>, sent as a LITERAL <c>yyyy-MM-dd</c> string rather than
    /// derived from a clock. VACATION with resetMonth 9 satisfies the statutory guard and is not
    /// a full-day-only forced type, so the same-day gate under test is the only thing that can
    /// reject the request.</summary>
    private static object BoundaryChildBody(string effectiveFrom) => new
    {
        entitlementType = "VACATION",
        annualQuota = 25m,
        accrualModel = "IMMEDIATE",
        resetMonth = 9,
        carryoverMax = 5m,
        proRateByPartTime = true,
        isPerEpisode = false,
        minAge = (int?)null,
        description = "s142-boundary",
        fullDayOnly = false,
        effectiveFrom,
    };

    private static string MintAdminToken()
    {
        var settings = new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = DevFallbackSigningKey,
            ExpirationMinutes = 60,
        };
        var tokenService = new JwtTokenService(settings);
        return tokenService.GenerateToken(
            employeeId: "ADMIN_S73_QA",
            name: "S73 QA Admin",
            role: StatsTidRoles.GlobalAdmin,
            agreementCode: "AC");
    }
}
