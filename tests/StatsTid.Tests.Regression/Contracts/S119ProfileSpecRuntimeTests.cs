using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using StatsTid.Auth;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using Xunit.Sdk;

namespace StatsTid.Tests.Regression.Contracts;

/// <summary>
/// S119 / TASK-11902 — the per-route spec≡runtime gate for the LOCAL-AGREEMENT-PROFILE chain
/// drained in retrofit Pass 6 (TASK-11900): the flexible-precondition PUT (the program's FIRST
/// live <c>If-None-Match: *</c> surface — ADR-018 D7), the by-key GET (ETag fidelity
/// <c>"&lt;version&gt;"</c>), and the history GET (immutable rows — NO ETag), all on the ONE
/// shared 30-member <c>LocalAgreementProfileResponse</c> serving the THREE success sites.
///
/// <para><b>The create path IS the proof:</b> <c>local_agreement_profiles</c> has NO seed —
/// every profile in this class is born through the REAL <c>If-None-Match: *</c> PUT
/// (200 + ETag <c>"1"</c>), which simultaneously proves the first-create branch and
/// establishes the state every other fact reads.</para>
///
/// <para><b>ORDERING INDEPENDENCE (the Step-0b Reviewer W2 hard criterion):</b> xUnit
/// guarantees no <c>[Fact]</c> order, so EVERY fact self-creates its profile under its OWN
/// S119-prefixed org key (<c>S119PRF_*</c> — one org per fact, listed in
/// <see cref="SeedOrgsAsync"/>); no fact assumes a pre-existing profile. (Each fact also gets
/// a FRESH testcontainer via IAsyncLifetime, making independence structural twice over.)</para>
///
/// <para><b>The error-surface exclusion (the S118 rule, held):</b> the PUT's non-2xx bodies
/// are deliberately UNTYPED in the spec (the 412 <c>currentState</c> envelope included) — the
/// 428 and 412 facts pin STATUS + structural body presence only, never a declared schema.</para>
///
/// <para><b>Seed discipline (FAIL-002):</b> a FRESH testcontainer per test (the established
/// Contracts-suite harness — never the compose stack on :5432). Orgs <c>S119PRF_*</c> are
/// S119-fresh SQL INPUT rows; the profile key namespace is (<c>S119AGR</c>, <c>OKS119</c>) —
/// DISJOINT from the boot seeders (AC/HK/PROSA × OK24/OK26) and from the 9 repository-level
/// Config profile suites (which drive the repo directly under their own orgs). Actors
/// <c>s119p_gadmin</c>/<c>s119p_emp</c> are JWT-only. All profile writes go through the REAL
/// PUT. Matcher + Support + S118ContractAssert consumed AS-IS.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class S119ProfileSpecRuntimeTests : IAsyncLifetime
{
    private const string DevFallbackSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";
    private const string AdminActorId = "s119p_gadmin";
    private const string EmployeeActorId = "s119p_emp";
    private const string AgreementCode = "S119AGR";
    private const string OkVersion = "OKS119";

    /// <summary>The EXACT 30 camelCase members of <c>LocalAgreementProfileResponse</c> — the
    /// ONE shared record at all three success sites (PUT 200 / GET 200 / history rows).</summary>
    // S150 TASK-15041 (RQ-j): kind F (CI, Docker; not run locally). The retired local flex cap is no longer served; on the code before TASK-15041 the response still serves maxOvertimeHoursPerPeriod, so the exact-key-set assertion fails (the extra key is named).
    // S148 C-7: kind F (CI, Docker; not run locally). The retired flex carryover key is no longer served; on the code before C-7 the response still serves it, so the exact-key-set assertion fails (the extra key is named).
    // S148 C-4 (T16): kind F (CI, Docker; not run locally). Red conditions: on the code before TASK-14832 the response lacks the eighteen flex, office-hours and credit-basis settings, so AssertExactKeySet fails naming the first missing key (flexSettlementPeriod).
    private static readonly string[] ProfileKeys =
    {
        "profileId", "orgId", "agreementCode", "okVersion",
        "effectiveFrom", "effectiveTo",
        "weeklyNormHours",
        "maxOvertimeHoursPerPeriod", "overtimeRequiresPreApproval",
        "flexSettlementPeriod", "flexCapTestPeriod",
        "flexPlusCapHours", "flexMinusCapHours", "flexDailyCreditCapHours",
        "flexAboveCapAction", "flexLeavingAction",
        "officeHoursMonStart", "officeHoursMonEnd", "officeHoursTueStart", "officeHoursTueEnd",
        "officeHoursWedStart", "officeHoursWedEnd", "officeHoursThuStart", "officeHoursThuEnd",
        "officeHoursFriStart", "officeHoursFriEnd",
        "paidAbsenceCreditBasis",
        "createdBy", "createdAt", "version",
    };

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;
    private JsonElement _spec;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        _ = _factory.CreateClient(); // boot seeders
        await SeedOrgsAsync();
        _spec = SpecRuntimeTestSupport.LoadCommittedSpec();
    }

    public async Task DisposeAsync()
    {
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  Op 1 — PUT .../profile/... with If-None-Match: * (the FIRST-CREATE branch).
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary>The no-seed create path: <c>If-None-Match: *</c> PUT → 200 (the declared
    /// single success status — never a 201 on this op), matcher against the committed
    /// <c>LocalAgreementProfileResponse</c>, the EXACT 30-member key set, ETag <c>"1"</c>
    /// (the repo-assigned first version), <c>effectiveTo</c> PRESENT-and-null (the open
    /// profile), nulls preserved on the inherit-central members, and the actor echo.</summary>
    [Fact]
    public async Task CreatePut200_IfNoneMatchStar_FirstCreate_EtagOne()
    {
        const string org = "S119PRF_CRT";
        using var admin = AdminClient(org);
        using var response = await admin.SendAsync(S119ContractAssert.WithIfNoneMatchStar(
            SpecRuntimeTestSupport.JsonRequest(HttpMethod.Put, ProfilePath(org),
                ProfileBodyJson(Today(), maxOvertimeHoursPerPeriod: 30.0m))));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(200, (int)response.StatusCode); // the declared success — the create IS a 200 here

        var truth = SpecRuntimeMatcher.ResolveSuccessContract(_spec, ProfileSpecPath, "put");
        Assert.Equal(200, truth.StatusCode);
        SpecRuntimeMatcher.AssertSuccessMatches(_spec, truth, 200, body, "profile PUT 200 (first create)");

        var root = JsonDocument.Parse(body).RootElement;
        S118ContractAssert.AssertExactKeySet(root, ProfileKeys, "profile PUT 200 (first create)");
        Assert.Equal(org, root.GetProperty("orgId").GetString());
        Assert.Equal(AgreementCode, root.GetProperty("agreementCode").GetString());
        Assert.Equal(OkVersion, root.GetProperty("okVersion").GetString());
        Assert.Equal(1L, root.GetProperty("version").GetInt64());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("effectiveTo").ValueKind);      // open profile
        Assert.Equal(30.0m, root.GetProperty("maxOvertimeHoursPerPeriod").GetDecimal());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("weeklyNormHours").ValueKind);  // inherit-central null, PRESENT
        Assert.Equal(AdminActorId, root.GetProperty("createdBy").GetString());
        Assert.Equal(1L, S118ContractAssert.EtagVersion(response)); // ETag "1" — the version stamp
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  Op 2 — GET .../profile/... (ETag fidelity "<version>", not a constant).
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary>Self-create (v1) → in-place If-Match edit (v2) → GET: matcher + the 30-member
    /// key set, and ETag FIDELITY — the header is <c>"2"</c> equal to the body's
    /// <c>version</c>, proving <c>"&lt;version&gt;"</c> tracks the row rather than echoing a
    /// constant <c>"1"</c>. The MODIFIED branch's created_by/created_at preservation rides the
    /// same read (same profileId, same creator).</summary>
    [Fact]
    public async Task Get200_AfterInPlaceEdit_EtagTracksTheBodyVersion()
    {
        const string org = "S119PRF_GET";
        using var admin = AdminClient(org);
        var effectiveFrom = Today();
        var created = await CreateProfileAsync(admin, org, effectiveFrom, maxOvertimeHoursPerPeriod: 30.0m);
        await PutOkAsync(admin, org, ProfileBodyJson(effectiveFrom, maxOvertimeHoursPerPeriod: 40.0m), ifMatchVersion: 1);

        using var response = await admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Get, ProfilePath(org)));
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(200, (int)response.StatusCode);

        var truth = SpecRuntimeMatcher.ResolveSuccessContract(_spec, ProfileSpecPath, "get");
        SpecRuntimeMatcher.AssertSuccessMatches(_spec, truth, 200, body, "profile GET 200");

        var root = JsonDocument.Parse(body).RootElement;
        S118ContractAssert.AssertExactKeySet(root, ProfileKeys, "profile GET 200");
        Assert.Equal(2L, root.GetProperty("version").GetInt64());
        Assert.Equal(2L, S118ContractAssert.EtagVersion(response)); // ETag == body version, live at 2
        Assert.Equal(created.ProfileId, root.GetProperty("profileId").GetGuid()); // in-place: SAME row
        Assert.Equal(40.0m, root.GetProperty("maxOvertimeHoursPerPeriod").GetDecimal());
        Assert.Equal(AdminActorId, root.GetProperty("createdBy").GetString()); // preserved across the edit
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  Op 1b — PUT with If-Match (the UPDATE-IN-PLACE branch; version bump).
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary>Self-create (v1) → same-day If-Match <c>"1"</c> PUT: 200 through the matcher,
    /// the 30-member key set, version bumped to 2 with ETag <c>"2"</c>, the SAME profileId
    /// (MODIFIED in place, not a supersession), and the edited value round-tripped.</summary>
    [Fact]
    public async Task IfMatchPut200_InPlaceEdit_VersionBumpsOnTheSameRow()
    {
        const string org = "S119PRF_PUT";
        using var admin = AdminClient(org);
        var effectiveFrom = Today();
        var created = await CreateProfileAsync(admin, org, effectiveFrom, maxOvertimeHoursPerPeriod: 30.0m);

        using var response = await admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Put, ProfilePath(org),
            ProfileBodyJson(effectiveFrom, maxOvertimeHoursPerPeriod: 40.0m), ifMatchVersion: 1));
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(200, (int)response.StatusCode);

        var truth = SpecRuntimeMatcher.ResolveSuccessContract(_spec, ProfileSpecPath, "put");
        SpecRuntimeMatcher.AssertSuccessMatches(_spec, truth, 200, body, "profile PUT 200 (If-Match edit)");

        var root = JsonDocument.Parse(body).RootElement;
        S118ContractAssert.AssertExactKeySet(root, ProfileKeys, "profile PUT 200 (If-Match edit)");
        Assert.Equal(created.ProfileId, root.GetProperty("profileId").GetGuid()); // in-place, same row
        Assert.Equal(2L, root.GetProperty("version").GetInt64());
        Assert.Equal(40.0m, root.GetProperty("maxOvertimeHoursPerPeriod").GetDecimal());
        Assert.Equal(2L, S118ContractAssert.EtagVersion(response));
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  Op 3 — GET .../history (bare array of the SAME record; immutable ⇒ NO ETag).
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary>Self-create BACKDATED (today−14) → supersede via If-Match <c>"1"</c> at a later
    /// effectiveFrom (today) ⇒ close-then-insert. The history GET serves the CLOSED predecessor
    /// through the matcher (bare array of the shared 30-member record), with <c>effectiveTo</c>
    /// now POPULATED (the other nullable state, live) — and NO ETag header (history rows are
    /// immutable; the header's absence is the pin).</summary>
    [Fact]
    public async Task History_Get200_ClosedPredecessorRow_ListShape_NoEtagHeader()
    {
        const string org = "S119PRF_HIS";
        using var admin = AdminClient(org);
        var backdated = Today().AddDays(-14);
        var created = await CreateProfileAsync(admin, org, backdated, maxOvertimeHoursPerPeriod: 30.0m);
        await PutOkAsync(admin, org, ProfileBodyJson(Today(), maxOvertimeHoursPerPeriod: 40.0m), ifMatchVersion: 1); // supersede

        using var response = await admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Get, ProfilePath(org) + "/history"));
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(200, (int)response.StatusCode);

        var truth = SpecRuntimeMatcher.ResolveSuccessContract(_spec, ProfileSpecPath + "/history", "get");
        SpecRuntimeMatcher.AssertSuccessMatches(_spec, truth, 200, body, "profile history GET 200");

        Assert.Null(response.Headers.ETag); // immutable history — NO ETag, pinned

        var rows = JsonDocument.Parse(body).RootElement;
        Assert.Equal(1, rows.GetArrayLength());
        var closed = rows[0];
        S118ContractAssert.AssertExactKeySet(closed, ProfileKeys, "history row (closed predecessor)");
        Assert.Equal(created.ProfileId, closed.GetProperty("profileId").GetGuid());
        Assert.Equal(JsonValueKind.String, closed.GetProperty("effectiveTo").ValueKind); // POPULATED — closed
        Assert.Equal(30.0m, closed.GetProperty("maxOvertimeHoursPerPeriod").GetDecimal());          // the pre-supersession value
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  The composed error preconditions (statuses pinned; bodies deliberately untyped).
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary>A precondition-less PUT is 428 (ADR-018 D7 — exactly one of If-Match /
    /// If-None-Match must be supplied). The error body is deliberately UNTYPED in the spec
    /// (the S118 exclusion, held): only its structural presence is asserted — an
    /// <c>error</c> member exists; no declared schema is consulted.</summary>
    [Fact]
    public async Task Put428_WhenNoPreconditionHeaderSupplied()
    {
        const string org = "S119PRF_PRE";
        using var admin = AdminClient(org);
        using var response = await admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Put, ProfilePath(org), ProfileBodyJson(Today(), maxOvertimeHoursPerPeriod: 30.0m)));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(428, (int)response.StatusCode);
        var root = JsonDocument.Parse(body).RootElement;
        Assert.True(root.TryGetProperty("error", out _)); // structural presence only — body stays undeclared
    }

    /// <summary>The stale-precondition surface, composed AS THE FE DOES: (a) If-Match
    /// <c>"1"</c> after the row advanced to v2 ⇒ 412 with the version mismatch surfaced and a
    /// <c>currentState</c> narrowed STRUCTURALLY (version 2 visible — the FE's retry read),
    /// never against a declared schema (the exclusion boundary); (b) <c>If-None-Match: *</c>
    /// when a profile already exists ⇒ 412 (the create-collision half of the flexible
    /// precondition).</summary>
    [Fact]
    public async Task Put412_OnStaleIfMatch_AndOnIfNoneMatchStarCollision()
    {
        const string org = "S119PRF_STA";
        using var admin = AdminClient(org);
        var effectiveFrom = Today();
        await CreateProfileAsync(admin, org, effectiveFrom, maxOvertimeHoursPerPeriod: 30.0m);
        await PutOkAsync(admin, org, ProfileBodyJson(effectiveFrom, maxOvertimeHoursPerPeriod: 40.0m), ifMatchVersion: 1); // → v2

        // (a) stale If-Match "1" against v2.
        using (var stale = await admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Put, ProfilePath(org),
            ProfileBodyJson(effectiveFrom, maxOvertimeHoursPerPeriod: 50.0m), ifMatchVersion: 1)))
        {
            var body = await stale.Content.ReadAsStringAsync();
            Assert.Equal(412, (int)stale.StatusCode);
            var root = JsonDocument.Parse(body).RootElement;
            Assert.Equal(1L, root.GetProperty("expectedVersion").GetInt64());
            Assert.Equal(2L, root.GetProperty("actualVersion").GetInt64());
            // currentState: structural narrowing ONLY (no declared schema exists for this body).
            var current = root.GetProperty("currentState");
            Assert.Equal(JsonValueKind.Object, current.ValueKind);
            Assert.Equal(2L, current.GetProperty("version").GetInt64());
        }

        // (b) If-None-Match: * while a profile exists — the first-create precondition collides.
        using var collision = await admin.SendAsync(S119ContractAssert.WithIfNoneMatchStar(
            SpecRuntimeTestSupport.JsonRequest(HttpMethod.Put, ProfilePath(org),
                ProfileBodyJson(effectiveFrom, maxOvertimeHoursPerPeriod: 50.0m))));
        Assert.Equal(412, (int)collision.StatusCode);
    }

    /// <summary>The P7 per-op policy pin: the profile PUT is <c>LocalAdminOrAbove</c> — an
    /// EMPLOYEE actor (even with an ORG_ONLY scope covering the target org and a well-formed
    /// first-create precondition) is 403.</summary>
    [Fact]
    public async Task Put403_ForTheEmployeeActor_PolicyFloorPin()
    {
        const string org = "S119PRF_EMP";
        using var employee = EmployeeClient(org);
        using var response = await employee.SendAsync(S119ContractAssert.WithIfNoneMatchStar(
            SpecRuntimeTestSupport.JsonRequest(HttpMethod.Put, ProfilePath(org),
                ProfileBodyJson(Today(), maxOvertimeHoursPerPeriod: 30.0m))));
        Assert.Equal(403, (int)response.StatusCode);
    }

    // ─────────────────────────────── clients ───────────────────────────────

    private HttpClient AdminClient(string orgId)
        => SpecRuntimeTestSupport.CreateGlobalAdminClient(_factory, AdminActorId, orgId);

    private HttpClient EmployeeClient(string orgId)
    {
        var client = _factory.CreateClient();
        var tokenService = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = DevFallbackSigningKey,
            ExpirationMinutes = 60,
        });
        var token = tokenService.GenerateToken(
            employeeId: EmployeeActorId, name: EmployeeActorId, role: StatsTidRoles.Employee,
            agreementCode: "AC", orgId: orgId,
            scopes: new[] { new RoleScope(StatsTidRoles.Employee, orgId, "ORG_ONLY") });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    // ─────────────────────────────── paths / bodies / drives ───────────────────────────────

    private const string ProfileSpecPath = "/api/config/{orgId}/profile/{agreementCode}/{okVersion}";

    private static string ProfilePath(string orgId)
        => $"/api/config/{orgId}/profile/{AgreementCode}/{OkVersion}";

    /// <summary>
    /// S142 / TASK-14201 — the EUROPE/COPENHAGEN business day: the same calendar
    /// <c>ConfigEndpoints</c>' profile PUT now computes before calling
    /// <c>ProfileAlignmentValidator.ValidateEffectiveFromTemporality</c>. Both sides used to read
    /// the UTC day and so agreed only by coincidence; leaving this side on UTC would have reddened
    /// the eight call sites below — which assert 200/412/version-continuity and therefore all have
    /// to get PAST that gate — for the one-to-two hours each night between Danish and UTC midnight.
    ///
    /// <para><b>This is a FIXTURE, not an assertion.</b> Calling the same helper the product calls,
    /// against the same real clock, cannot disagree with it: a bug inside
    /// <c>CopenhagenBusinessDate</c> would pass here silently. The discriminating coverage is the
    /// clock-PINNED facts (<c>WithFixedInstant</c> + <c>BoundaryInstants</c> + LITERAL expected
    /// dates) and <c>Hosting/FixedInstantSeamTests.cs</c>.</para>
    ///
    /// <para>(The S142 test census names this endpoint <c>LocalAgreementProfileEndpoints.cs</c>.
    /// No such file exists; the route <c>/api/config/{orgId}/profile/…</c> is served by
    /// <c>ConfigEndpoints.cs</c> — production census row 14.)</para>
    /// </summary>
    private static DateOnly Today() => CopenhagenBusinessDate.Today(TimeProvider.System);

    // S150 TASK-15041 (RQ-j): the body's one member is maxOvertimeHoursPerPeriod; it was the retired maxFlexBalance.
    /// <summary>The PUT body: <c>effectiveFrom</c> (required) + <c>maxOvertimeHoursPerPeriod</c> only —
    /// the one overridable field with NO alignment policy (WeeklyNormHours is Monday-locked;
    /// keeping it null keeps every fact date-independent). Omitted members serve as
    /// inherit-central nulls on the response.</summary>
    // ════════════════════════════════════════════════════════════════════════════════
    // S142 / TASK-14201 — THE DISCRIMINATING FACT for production census row 14
    // (ConfigEndpoints' profile PUT → ProfileAlignmentValidator.ValidateEffectiveFromTemporality).
    //
    // WHAT IT PROVES, in one sentence: at an instant where Denmark has already turned the page to
    // a new day but Greenwich has not, this endpoint accepts the day on the Danish admin's own
    // wall calendar instead of calling it "in the future".
    //
    // WHY THIS GATE IS SHAPED DIFFERENTLY from the other three in this sprint. It is a STRICT
    // INEQUALITY — `effectiveFrom > today` → 400 EFFECTIVE_FROM_NOT_TODAY_OR_PAST — not an
    // equality check, so PAST dates stay legal. Moving it to the Copenhagen day therefore does not
    // relocate a refusal, it REMOVES one: the day the admin calls today stops being rejected. The
    // fact below asserts exactly that, plus the guard still being a guard (tomorrow is refused, and
    // the 400's `nearestValid` names the Danish day the admin should have used).
    //
    // WHY IT IS BUILT THIS WAY: the file's own Today() is read off the real clock and is therefore
    // a FIXTURE, not evidence. This fact PINS the server clock to an exact instant and states every
    // expected date as a LITERAL. WithFixedToday(DateOnly) is unusable — it pins UTC MIDNIGHT,
    // where the two calendars always agree, so nothing built on it can detect this bug. The instant
    // is 2026-07-15 22:30Z; Copenhagen is CEST (+02:00) so it is already 00:30 on the 16th there,
    // killing a no-conversion AND a hardcoded +01:00 implementation at once (see BoundaryInstants).
    //
    // WHY IT MINTS ITS OWN TOKEN instead of using AdminClient(): WithFixedInstant returns the base
    // WebApplicationFactory<Program>, while SpecRuntimeTestSupport.CreateGlobalAdminClient takes
    // the derived StatsTidWebApplicationFactory. Widening that shared signature mid-sprint would
    // touch a support file several concurrent tasks depend on, so the token is minted here instead.
    //
    // RED ON THE PRE-CHANGE CODE: with the endpoint on DateTime.UtcNow.Date the server's "today"
    // is 2026-07-15, so the Danish today (2026-07-16) is rejected 400 rather than accepted 200,
    // and the second half's `nearestValid` reads 2026-07-15. Docker-gated → CI-VERIFIED, not local.
    // ════════════════════════════════════════════════════════════════════════════════
    [Fact]
    public async Task ProfilePut_AtCopenhagenDayRollover_AcceptsTheDanishToday()
    {
        using var pinned = _factory.WithFixedInstant(
            BoundaryInstants.SummerEveningAlreadyTomorrowInCopenhagen);
        // PAT-008 boot order: the PINNED host boots before any HTTP call below.
        using var admin = BoundaryAdminClient(pinned);

        // (a) The DANISH calendar day is ACCEPTED — the whole point of the change.
        const string acceptOrg = "S142PRF_OK";
        using var acceptRsp = await admin.SendAsync(S119ContractAssert.WithIfNoneMatchStar(
            SpecRuntimeTestSupport.JsonRequest(HttpMethod.Put, ProfilePath(acceptOrg),
                BoundaryProfileBodyJson("2026-07-16"))));
        var acceptBody = await acceptRsp.Content.ReadAsStringAsync();
        Assert.Equal(200, (int)acceptRsp.StatusCode);
        Assert.Equal("2026-07-16",
            JsonDocument.Parse(acceptBody).RootElement.GetProperty("effectiveFrom").GetString());

        // (b) The guard is still a guard: the day AFTER the Danish today is refused, and the
        //     remediation hint names the Danish day — not the UTC one.
        const string refuseOrg = "S142PRF_NO";
        using var refuseRsp = await admin.SendAsync(S119ContractAssert.WithIfNoneMatchStar(
            SpecRuntimeTestSupport.JsonRequest(HttpMethod.Put, ProfilePath(refuseOrg),
                BoundaryProfileBodyJson("2026-07-17"))));
        Assert.Equal(400, (int)refuseRsp.StatusCode);
        var refuseRoot = JsonDocument.Parse(await refuseRsp.Content.ReadAsStringAsync()).RootElement;
        var field = refuseRoot.GetProperty("fields").EnumerateArray().Single();
        Assert.Equal("EffectiveFrom", field.GetProperty("field").GetString());
        Assert.Equal("EFFECTIVE_FROM_NOT_TODAY_OR_PAST", field.GetProperty("code").GetString());
        // nearestValid is serialised with DateOnly's round-trip "O" format (yyyy-MM-dd).
        Assert.Equal("2026-07-16",
            field.GetProperty("nearestValid").EnumerateArray().Single().GetString());
    }

    /// <summary>A profile body whose <c>effectiveFrom</c> is a LITERAL <c>yyyy-MM-dd</c> string —
    /// never derived from a clock, because a value the test computes the same way the product does
    /// proves only that the test agrees with itself.</summary>
    private static string BoundaryProfileBodyJson(string effectiveFrom)
        => $$"""
           { "effectiveFrom": "{{effectiveFrom}}", "maxOvertimeHoursPerPeriod": 30.0 }
           """;

    /// <summary>A GlobalAdmin client on an arbitrary (possibly clock-pinned) host. Mirrors
    /// <c>SpecRuntimeTestSupport.CreateGlobalAdminClient</c>, which cannot be reused here because
    /// it is typed to the derived factory; see the block comment above.</summary>
    private static HttpClient BoundaryAdminClient(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        var tokenService = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = DevFallbackSigningKey,
            ExpirationMinutes = 60,
        });
        var token = tokenService.GenerateToken(
            employeeId: AdminActorId, name: AdminActorId, role: StatsTidRoles.GlobalAdmin,
            agreementCode: "AC", orgId: "/",
            scopes: new[] { new RoleScope(StatsTidRoles.GlobalAdmin, "/", "GLOBAL") });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static string ProfileBodyJson(DateOnly effectiveFrom, decimal maxOvertimeHoursPerPeriod)
        => $$"""
           { "effectiveFrom": "{{effectiveFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}}",
             "maxOvertimeHoursPerPeriod": {{maxOvertimeHoursPerPeriod.ToString(CultureInfo.InvariantCulture)}} }
           """;

    /// <summary>Self-create the fact's OWN profile through the REAL <c>If-None-Match: *</c>
    /// PUT (no seed exists — the ordering-independence primitive); returns (profileId,
    /// ETag-version). Throws with the response body on any non-200.</summary>
    private async Task<(Guid ProfileId, long EtagVersion)> CreateProfileAsync(
        HttpClient client, string orgId, DateOnly effectiveFrom, decimal maxOvertimeHoursPerPeriod)
    {
        using var response = await client.SendAsync(S119ContractAssert.WithIfNoneMatchStar(
            SpecRuntimeTestSupport.JsonRequest(HttpMethod.Put, ProfilePath(orgId),
                ProfileBodyJson(effectiveFrom, maxOvertimeHoursPerPeriod))));
        var body = await response.Content.ReadAsStringAsync();
        if ((int)response.StatusCode != 200)
            throw new XunitException($"Profile first-create PUT for {orgId} returned {(int)response.StatusCode}: {body}");
        var root = JsonDocument.Parse(body).RootElement;
        return (root.GetProperty("profileId").GetGuid(), S118ContractAssert.EtagVersion(response));
    }

    private async Task PutOkAsync(HttpClient client, string orgId, string jsonBody, long ifMatchVersion)
    {
        using var response = await client.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Put, ProfilePath(orgId), jsonBody, ifMatchVersion: ifMatchVersion));
        var body = await response.Content.ReadAsStringAsync();
        if ((int)response.StatusCode != 200)
            throw new XunitException($"Profile If-Match PUT for {orgId} returned {(int)response.StatusCode}: {body}");
    }

    /// <summary>One S119 org INPUT row per fact (the ordering-independence org-key partition;
    /// the S117/S118 SQL org-seed precedent — orgs are input data, profiles are ONLY ever
    /// created through the real PUT).</summary>
    private async Task SeedOrgsAsync()
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO organizations (org_id, org_name, org_type, parent_org_id,
                                       materialized_path, agreement_code, ok_version) VALUES
                ('S119PRF_CRT', 'S119 Profil Org (create)',   'ORGANISATION', NULL, '/S119PRF_CRT/', 'AC', 'OK24'),
                ('S119PRF_GET', 'S119 Profil Org (get)',      'ORGANISATION', NULL, '/S119PRF_GET/', 'AC', 'OK24'),
                ('S119PRF_PUT', 'S119 Profil Org (edit)',     'ORGANISATION', NULL, '/S119PRF_PUT/', 'AC', 'OK24'),
                ('S119PRF_HIS', 'S119 Profil Org (history)',  'ORGANISATION', NULL, '/S119PRF_HIS/', 'AC', 'OK24'),
                ('S119PRF_PRE', 'S119 Profil Org (428)',      'ORGANISATION', NULL, '/S119PRF_PRE/', 'AC', 'OK24'),
                ('S119PRF_STA', 'S119 Profil Org (412)',      'ORGANISATION', NULL, '/S119PRF_STA/', 'AC', 'OK24'),
                ('S119PRF_EMP', 'S119 Profil Org (403)',      'ORGANISATION', NULL, '/S119PRF_EMP/', 'AC', 'OK24'),
                -- S142 / TASK-14201: two orgs for the Copenhagen-boundary fact, one per half
                -- (accepted Danish today / refused day-after). Own orgs so the fact stays
                -- ordering-independent like every other fact in this class.
                ('S142PRF_OK',  'S142 Profil Org (accept)',   'ORGANISATION', NULL, '/S142PRF_OK/',  'AC', 'OK24'),
                ('S142PRF_NO',  'S142 Profil Org (refuse)',   'ORGANISATION', NULL, '/S142PRF_NO/',  'AC', 'OK24')
            ON CONFLICT DO NOTHING
            """, conn);
        await cmd.ExecuteNonQueryAsync();
    }
}
