using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StatsTid.Tests.Regression.TestSupport;
using StatsTid.Auth;
using StatsTid.RuleEngine.Api.Contracts;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S73 / TASK-7301 — the FULL-DAY-ONLY guard matrix + the R3 served-contract pins (SPRINT-73
/// R2/R3; owner ruling D-A 2026-06-13: CARE_DAY + SENIOR_DAY registrations must equal the
/// day's ADR-032 consumption basis EXACTLY). Reuses the
/// <see cref="Adr032ConsumptionPinTests"/> scaffold verbatim (rule-stub WAF + direct-seed +
/// projection/balance read-back).
///
/// <para><b>The guard matrix (R2):</b> exact-basis 200 (+ consumes exactly 1.0 recorded
/// feriedage per ADR-032 D2); under 422 <c>absence_full_day_only</c> carrying
/// <c>requiredHours</c>; over 422 (the pre-existing D3 norm-cap fires first — the OUTCOME is
/// rejection with either typed error); an ANNUAL_ACTIVITY academic (exact basis, its planned day from the
/// configured weekly hours × fraction ÷ 5 like everyone's since S150 W2d-2: 37 × fraction ÷ 5 → 200); the dated-read case (a fraction change mid-month: each day's
/// required value follows the dated basis); zero-norm days stay covered by the existing D3
/// 422 (pinned unchanged).</para>
///
/// <para><b>The D-A consequence pins:</b> a full omsorgsdag + ANY other same-day absence →
/// the total-cap 422 (the existing per-day cap totals ALL absence types, so a full day is the
/// day's ONLY absence); a full omsorgsdag + same-day WORK hours (project entries + work time)
/// → 422 (the paid-absence day bound, ADR-043 D2: care and senior days are full-day only, so
/// they go only on a day with no work).</para>
///
/// <para><b>The R3 pins:</b> the month GET serves <c>fullDayOnly</c> on BOTH absence-type DTO
/// surfaces (the catalog — <c>absenceTypes</c> + <c>catalogs.absenceTypes</c> — AND the
/// visible-row <c>rowPreferences.absenceTypes</c> items) and the per-day dated
/// <c>consumptionBasis: [{date, hours|null}]</c> array; the served==guard IDENTITY test
/// drives both the served array and a guard rejection from ONE fixture and asserts the served
/// value equals the guard's <c>requiredHours</c> (the S72-B1 cross-surface-drift class).</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class SkemaFullDayOnlyGuardTests : IAsyncLifetime
{
    private const string DevFallbackSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";
    private const string OrgId = "STY01";

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        await ProjectSeed.EnsureAsync(_harness.ConnectionString, OrgId, "S73P");
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        // Boot ONCE so the S31 profile seeder runs now; tests create their users AFTER this
        // boot and own their profile rows (the S63 boot-order lesson).
        _ = _factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    // Weekday/weekend anchors (the Adr032ConsumptionPinTests convention): 2025-01-06 is a
    // Monday; 2025-01-11 a Saturday. The mid-March pair brackets the dated fraction change.
    private static readonly DateOnly Monday = new(2025, 1, 6);
    private static readonly DateOnly Saturday = new(2025, 1, 11);
    private static readonly DateOnly FractionSwitch = new(2025, 3, 16);   // profile boundary
    private static readonly DateOnly MondayBeforeSwitch = new(2025, 3, 10); // fraction 1.0 → basis 7.4
    private static readonly DateOnly MondayAfterSwitch = new(2025, 3, 17);  // fraction 0.5 → basis 3.7

    // ════════════════════════════════════════════════════════════════════════
    // 1. The guard matrix (R2).
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>Exact basis: a half-timer's CARE_DAY at exactly 3.7h (= the day's ADR-032
    /// basis) is allowed and consumes EXACTLY 1.0 recorded feriedag (ADR-032 D2).</summary>
    [Fact]
    public async Task FullDay_ExactBasis_Allowed200_ConsumesExactlyOneFeriedag()
    {
        var employeeId = await SeedEmployeeAsync(fraction: 0.500m);
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        var rsp = await PostAbsencesAsync(client, employeeId, Monday.Year, Monday.Month,
            new[] { (Monday, "CARE_DAY", 3.7m) });

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal(1.0m, await ReadFeriedageAsync(employeeId, Monday));
        var used = await ReadUsedAsync(employeeId, "CARE_DAY", 2025);
        Assert.Equal(1.0m, used);
    }

    /// <summary>Under the basis: a partial CARE_DAY (1.85h on a 3.7h-basis day) is rejected
    /// with the typed 422 {error, absenceType, date, requiredHours}; nothing persists.</summary>
    [Fact]
    public async Task FullDay_UnderBasis_Rejected422_TypedErrorCarriesRequiredHours()
    {
        var employeeId = await SeedEmployeeAsync(fraction: 0.500m);
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        var rsp = await PostAbsencesAsync(client, employeeId, Monday.Year, Monday.Month,
            new[] { (Monday, "CARE_DAY", 1.85m) });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("absence_full_day_only", body.GetProperty("error").GetString());
        Assert.Equal("CARE_DAY", body.GetProperty("absenceType").GetString());
        Assert.Equal("2025-01-06", body.GetProperty("date").GetString());
        Assert.Equal(3.7m, body.GetProperty("requiredHours").GetDecimal());
        Assert.Equal(0, await CountAbsenceRowsAsync(employeeId, Monday));
    }

    /// <summary>Over the basis: 7.4h on a 3.7h-basis day. The pre-existing D3 norm-cap fires
    /// first (total > norm) — the pinned OUTCOME is rejection with EITHER typed error and
    /// nothing persisted.</summary>
    [Fact]
    public async Task FullDay_OverBasis_RejectedWithEitherTypedError_NothingPersisted()
    {
        var employeeId = await SeedEmployeeAsync(fraction: 0.500m);
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        var rsp = await PostAbsencesAsync(client, employeeId, Monday.Year, Monday.Month,
            new[] { (Monday, "CARE_DAY", 7.4m) });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        var error = body.GetProperty("error").GetString();
        Assert.True(
            error is "absence_full_day_only" or "Total absence hours exceed norm day",
            $"Expected one of the two typed rejections, got '{error}'.");
        Assert.Equal(0, await CountAbsenceRowsAsync(employeeId, Monday));
    }

    /// <summary>SENIOR_DAY is full-day gated too: an eligible (age 65) full-timer's PARTIAL
    /// senior day is rejected with the typed 422 (requiredHours = 7.4).</summary>
    [Fact]
    public async Task FullDay_SeniorDayPartial_Rejected422_TypedError()
    {
        var employeeId = await SeedEmployeeAsync(fraction: 1.000m, birthDate: new DateOnly(1960, 1, 1));
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        var rsp = await PostAbsencesAsync(client, employeeId, Monday.Year, Monday.Month,
            new[] { (Monday, "SENIOR_DAY", 3.7m) });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("absence_full_day_only", body.GetProperty("error").GetString());
        Assert.Equal("SENIOR_DAY", body.GetProperty("absenceType").GetString());
        Assert.Equal(7.4m, body.GetProperty("requiredHours").GetDecimal());
        Assert.Equal(0, await CountAbsenceRowsAsync(employeeId, Monday));
    }

    /// <summary>
    /// S147 TIDY-3-T (row 8a) - kind F, Docker, CI-pending. The 422's Danish <c>message</c> writes the required hours
    /// with a decimal comma and keeps the number's scale: "(7,40 timer)" (the served requiredHours is 7.40m: NUMERIC(4,3) fraction 1.000 x 37.00 / 5 rounded to 2 dp), and the date as dd-MM-yyyy.
    ///
    /// <para><b>Red conditions (F).</b> The <c>Assert.EndsWith</c> fails on master, whose body said "(7.40 timer)": the
    /// sentence was interpolated under the current culture. The host runs in-process under <c>WebApplicationFactory</c>,
    /// so the culture at stake is the CI runner's (invariant or en-US), not a container's. Caveat: on a da-DK machine
    /// this fact would pass on master.</para>
    /// </summary>
    [Fact]
    public async Task FullDay_Rejection422_MessageWritesHoursWithDecimalComma()
    {
        var employeeId = await SeedEmployeeAsync(fraction: 1.000m, birthDate: new DateOnly(1960, 1, 1));
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        var rsp = await PostAbsencesAsync(client, employeeId, Monday.Year, Monday.Month,
            new[] { (Monday, "SENIOR_DAY", 3.7m) });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        var message = body.GetProperty("message").GetString();
        Assert.EndsWith(" kan kun registreres som hel dag (7,40 timer) den 06-01-2025.", message);
        Assert.DoesNotContain("7.4", message);
    }

    /// <summary>An ANNUAL_ACTIVITY academic's basis (R2): an AC_RESEARCH half-timer's planned day is the
    /// configured weekly hours × fraction ÷ 5 (S150 W2d-2), 37 × 0.5 ÷ 5 = 3.7; the exact value is allowed and
    /// consumes 1.0 feriedag. Academics keep their omsorgsdage.</summary>
    [Fact]
    public async Task FullDay_AcademicFallback_Exact74TimesFraction_Allowed200()
    {
        var employeeId = await SeedEmployeeAsync(fraction: 0.500m, agreementCode: "AC_RESEARCH");
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        var rsp = await PostAbsencesAsync(client, employeeId, Monday.Year, Monday.Month,
            new[] { (Monday, "CARE_DAY", 3.7m) });

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal(1.0m, await ReadFeriedageAsync(employeeId, Monday));
    }

    /// <summary>The academic UNDER case rejects with requiredHours = the 7.4 × fraction
    /// fallback (NOT a weekday norm — AC_RESEARCH has none).</summary>
    [Fact]
    public async Task FullDay_AcademicFallback_UnderBasis_Rejected422()
    {
        var employeeId = await SeedEmployeeAsync(fraction: 0.500m, agreementCode: "AC_RESEARCH");
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        var rsp = await PostAbsencesAsync(client, employeeId, Monday.Year, Monday.Month,
            new[] { (Monday, "CARE_DAY", 2.0m) });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("absence_full_day_only", body.GetProperty("error").GetString());
        Assert.Equal(3.7m, body.GetProperty("requiredHours").GetDecimal());
    }

    /// <summary>The DATED-read pin: a fraction change mid-month (1.0 → 0.5 at 2025-03-16)
    /// makes each day's required value follow the DATED basis — one save carrying the exact
    /// old-basis day (7.4 on Mar 10) AND the exact new-basis day (3.7 on Mar 17) succeeds,
    /// each consuming exactly 1.0 feriedag.</summary>
    [Fact]
    public async Task FullDay_DatedBasis_FractionChangeMidMonth_ExactPerDayValues_Allowed()
    {
        var employeeId = await SeedFractionSwitchEmployeeAsync();
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        var rsp = await PostAbsencesAsync(client, employeeId, 2025, 3, new[]
        {
            (MondayBeforeSwitch, "CARE_DAY", 7.4m), // dated fraction 1.0 ⇒ basis 7.4
            (MondayAfterSwitch, "CARE_DAY", 3.7m),  // dated fraction 0.5 ⇒ basis 3.7
        });

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal(1.0m, await ReadFeriedageAsync(employeeId, MondayBeforeSwitch));
        Assert.Equal(1.0m, await ReadFeriedageAsync(employeeId, MondayAfterSwitch));
    }

    /// <summary>The DATED-read rejection side: the NEW basis (3.7) on the OLD-fraction day is
    /// under that day's dated basis (7.4) → typed 422 with requiredHours 7.4; the OLD basis
    /// (7.4) on the NEW-fraction day exceeds that day's norm → rejected (either typed error).</summary>
    [Fact]
    public async Task FullDay_DatedBasis_WrongDaysValue_RejectedPerDatedBasis()
    {
        var employeeId = await SeedFractionSwitchEmployeeAsync();
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        // New-basis hours on the old-fraction day: under 7.4 → the typed full-day 422.
        var underRsp = await PostAbsencesAsync(client, employeeId, 2025, 3,
            new[] { (MondayBeforeSwitch, "CARE_DAY", 3.7m) });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, underRsp.StatusCode);
        var underBody = await underRsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("absence_full_day_only", underBody.GetProperty("error").GetString());
        Assert.Equal(7.4m, underBody.GetProperty("requiredHours").GetDecimal());

        // Old-basis hours on the new-fraction day: over 3.7 → rejection (norm-cap may fire first).
        var overRsp = await PostAbsencesAsync(client, employeeId, 2025, 3,
            new[] { (MondayAfterSwitch, "CARE_DAY", 7.4m) });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, overRsp.StatusCode);
        var overBody = await overRsp.Content.ReadFromJsonAsync<JsonElement>();
        var overError = overBody.GetProperty("error").GetString();
        Assert.True(
            overError is "absence_full_day_only" or "Total absence hours exceed norm day",
            $"Expected one of the two typed rejections, got '{overError}'.");

        Assert.Equal(0, await CountAbsenceRowsAsync(employeeId, MondayBeforeSwitch));
        Assert.Equal(0, await CountAbsenceRowsAsync(employeeId, MondayAfterSwitch));
    }

    /// <summary>Zero-norm days stay covered by the EXISTING D3 422 (pinned unchanged): a
    /// CARE_DAY on a Saturday rejects with the non-working-day error, not the full-day one.</summary>
    [Fact]
    public async Task FullDay_ZeroNormDay_ExistingNonWorkingDay422_Unchanged()
    {
        var employeeId = await SeedEmployeeAsync(fraction: 1.000m);
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        var rsp = await PostAbsencesAsync(client, employeeId, Saturday.Year, Saturday.Month,
            new[] { (Saturday, "CARE_DAY", 7.4m) });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Entitlement absence on a non-working day", body.GetProperty("error").GetString());
        Assert.Equal(0, await CountAbsenceRowsAsync(employeeId, Saturday));
    }

    /// <summary>H1 — the rounded full-day value must be BOOKABLE. An academic on fraction
    /// 0.335 has the engine's day 37 × 0.335 / 5 = 2.4790 → 2.48 (<c>DayNorm.ForWeekday</c>, half to
    /// even; 2.479 is no midpoint, so the rounding mode does not decide it). The
    /// full-day rule + the served consumptionBasis both use 2.48; pre-fix the D3 per-day cap
    /// compared against the RAW 2.4790, so the exact full day (2.48) was UNBOOKABLE. The cap
    /// now uses the SAME rounded basis: 2.48 → 200 (consumes 1.0 feriedag); 2.49 (above the
    /// rounded basis) → 422.</summary>
    [Fact]
    public async Task FullDay_RoundedAcademicBasis_ExactRoundedValueBookable_OverRejected()
    {
        var employeeId = await SeedEmployeeAsync(fraction: 0.335m, agreementCode: "AC_RESEARCH");
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        // The served per-day basis IS the rounded value (the R3 identity, AwayFromZero 2-dec).
        var month = await GetMonthAsync(employeeId, Monday.Year, Monday.Month);
        var served = month.GetProperty("consumptionBasis").EnumerateArray()
            .Single(e => e.GetProperty("date").GetString() == "2025-01-06")
            .GetProperty("hours").GetDecimal();
        Assert.Equal(2.48m, served); // DayNorm.ForWeekday(37, 0.335): 2.4790 rounded to 2 dp (no midpoint)

        // The exact rounded full day is bookable (pre-fix the raw 2.4790 D3 cap rejected it).
        var okRsp = await PostAbsencesAsync(client, employeeId, Monday.Year, Monday.Month,
            new[] { (Monday, "CARE_DAY", 2.48m) });
        Assert.Equal(HttpStatusCode.OK, okRsp.StatusCode);
        Assert.Equal(1, await CountAbsenceRowsAsync(employeeId, Monday)); // persisted (was 422 pre-fix)
        // S73 Step-7a B1 — the booking records EXACTLY 1.0 feriedag (not 2.48 / 2.479 = 1.0004):
        // the full-day consumption divisor is the SAME rounded basis the guard required.
        Assert.Equal(1.0m, await ReadFeriedageAsync(employeeId, Monday));

        // 2.49 (above the rounded basis) is rejected (the D3 cap fires at the rounded value).
        var overEmployeeId = await SeedEmployeeAsync(fraction: 0.335m, agreementCode: "AC_RESEARCH");
        var overClient = CreateEmployeeClient(overEmployeeId, CreateRuleStubbedClient());
        var overRsp = await PostAbsencesAsync(overClient, overEmployeeId, Monday.Year, Monday.Month,
            new[] { (Monday, "CARE_DAY", 2.49m) });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, overRsp.StatusCode);
        Assert.Equal(0, await CountAbsenceRowsAsync(overEmployeeId, Monday));
    }

    /// <summary>S73 Step-7a B1 — TWO full-day CARE_DAY bookings by a NON-clean-fraction academic
    /// (fraction 0.335 → basis 2.479 → RoundBasis 2.48) in the SAME year each consume EXACTLY
    /// 1.0 feriedag, so the running total is 2.0 — NOT 2.0008. The CARE_DAY annual quota is 2
    /// days; pre-fix the 1.0004-per-booking drift breached the quota on the SECOND booking
    /// (2.0008 &gt; 2.0 → a spurious quota 422). Post-fix both succeed (2.0 ≤ 2.0).</summary>
    [Fact]
    public async Task FullDay_RoundedBasis_TwoBookingsSameYear_DoNotBreachQuota()
    {
        var employeeId = await SeedEmployeeAsync(fraction: 0.335m, agreementCode: "AC_RESEARCH");
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        // Two distinct weekdays in the SAME entitlement year (2025) — Mon 2025-01-06 + Tue 2025-01-07.
        var tuesday = new DateOnly(2025, 1, 7);

        var firstRsp = await PostAbsencesAsync(client, employeeId, Monday.Year, Monday.Month,
            new[] { (Monday, "CARE_DAY", 2.48m) });
        Assert.Equal(HttpStatusCode.OK, firstRsp.StatusCode);
        Assert.Equal(1.0m, await ReadFeriedageAsync(employeeId, Monday));

        // The SECOND full day must NOT trip the 2-day quota (it would at 1.0004 + 1.0004 = 2.0008).
        var secondRsp = await PostAbsencesAsync(client, employeeId, tuesday.Year, tuesday.Month,
            new[] { (tuesday, "CARE_DAY", 2.48m) });
        Assert.Equal(HttpStatusCode.OK, secondRsp.StatusCode); // 200, not a quota 422
        Assert.Equal(1.0m, await ReadFeriedageAsync(employeeId, tuesday));

        // The recorded usage is exactly 2.0 days, at the quota cap.
        Assert.Equal(2.0m, await ReadUsedAsync(employeeId, "CARE_DAY", 2025));
    }

    /// <summary>An OK26-current employee (live ok_version OK26) books a part-day CARE_DAY on a March-2026 (OK24-dated)
    /// Monday on AC, whose OK26 CARE_DAY config row this fixture closes. CARE_DAY is whole-day by the owner's ruling D-A
    /// on every date (R-5a-35, R-5a-37), so the partial day is refused whichever OK version's config the guard reads: it
    /// proves the typed 422 and <c>requiredHours</c> 7.4 across the OK24/OK26 gap, not the guard's OK-version read. That
    /// read is judged by <see cref="FullDay_CrossOkVersion_VacationFlagOnOk24Only_GuardReadsTheAbsenceDatedConfig"/>, whose
    /// type is whole-day by the dated flag alone.
    ///
    /// <para><b>Kind: R</b> (a regression pin: a part-day CARE_DAY was refused with the typed 422 and <c>requiredHours</c> 7.4
    /// before S150 and still is; it names nothing this sprint creates). <b>Red conditions:</b> the full-day guard no longer
    /// refuses a part-day CARE_DAY on this date: the save answers 200, or another error replaces <c>absence_full_day_only</c>,
    /// or <c>requiredHours</c> is not 7.4 (37 / 5). Neither <c>15003-T/L-6</c> (the code clause removed, the dated flag kept)
    /// nor <c>15006/L-1</c> (the live OK version read) turns it red: AC's OK24 CARE_DAY row, which stays open, carries
    /// <c>full_day_only</c> TRUE by the CHECK <c>entitlement_configs_full_day_only_types</c>, so the day is whole by the flag
    /// as well as by the code. Of the refusal itself, only a mutation removing BOTH the code clause and the flag read would
    /// redden it; a mutation of the day basis reddens the 7.4 assertion.</para></summary>
    [Fact]
    public async Task FullDay_CareDayPartDay_OnAnOk24DateOfAnOk26Employee_Refused422_RequiredHours74()
    {
        // AC's OK26 CARE_DAY entitlement config is closed, so a read at the live (OK26) version finds nothing;
        // the OK24 row (full_day_only TRUE) remains. The day is refused by the code either way.
        await CloseCareDayConfigAsync(agreementCode: "AC", okVersion: "OK26");

        // OK26-live, full-time employee on AC, covering March 2026.
        var employeeId = await SeedCrossOkEmployeeAsync("AC");
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        var march = new DateOnly(2026, 3, 9); // a Monday in the OK24-dated window
        var rsp = await PostAbsencesAsync(client, employeeId, 2026, 3,
            new[] { (march, "CARE_DAY", 2.0m) }); // partial; full-time basis is 7.4

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("absence_full_day_only", body.GetProperty("error").GetString());
        Assert.Equal(7.4m, body.GetProperty("requiredHours").GetDecimal());
        Assert.Equal(0, await CountAbsenceRowsAsync(employeeId, march));
    }

    /// <summary>
    /// R-5a-46, the guard's OK-version discriminator (kind R, an existing guard behaviour kept; it names nothing this sprint creates; mutation <c>15006/L-1</c>). VACATION is whole-day by its config
    /// flag alone, never by code (the CHECK <c>entitlement_configs_full_day_only_types</c> allows the flag on it). The fixture
    /// sets <c>full_day_only</c> TRUE on AC's OK24 VACATION row ONLY; the OK26 row keeps FALSE. An OK26-live employee posts a
    /// part-day VACATION of 3.7 h on Monday 9 March 2026, a date <c>OkVersionResolver</c> puts in OK24 (the OK26 era starts
    /// 1 April 2026); the full-time day is 37 / 5 = 7.4 h. Read at the absence's OK version (OK24) the flag is TRUE, so the
    /// save is refused 422 <c>absence_full_day_only</c> for VACATION with <c>requiredHours</c> 7.4, and nothing is written.
    /// <b>Red conditions (15006/L-1):</b> a guard that reads the live <c>user.OkVersion</c> (OK26) instead sees FALSE, the part
    /// day is no whole day and the save answers 200. The mutation must replace the read at BOTH sites, the pre-transaction
    /// guard (<c>SkemaEndpoints.cs</c> ~:1394) and the in-lock indices (~:1568): the in-lock re-check (B3) judges the same
    /// predicate and would otherwise still refuse with the same body.
    /// </summary>
    [Fact]
    public async Task FullDay_CrossOkVersion_VacationFlagOnOk24Only_GuardReadsTheAbsenceDatedConfig()
    {
        await ExecAsync(
            """
            UPDATE entitlement_configs SET full_day_only = TRUE
            WHERE entitlement_type = 'VACATION' AND agreement_code = 'AC' AND ok_version = 'OK24' AND effective_to IS NULL
            """);
        var employeeId = await SeedCrossOkEmployeeAsync("AC"); // live OK26
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        var march = new DateOnly(2026, 3, 9); // a Monday, dated OK24
        Assert.Equal(DayOfWeek.Monday, march.DayOfWeek);
        var rsp = await PostAbsencesAsync(client, employeeId, 2026, 3, new[] { (march, "VACATION", 3.7m) });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("absence_full_day_only", body.GetProperty("error").GetString());
        Assert.Equal("VACATION", body.GetProperty("absenceType").GetString());
        Assert.Equal(7.4m, body.GetProperty("requiredHours").GetDecimal());
        Assert.Equal(0, await CountAbsenceRowsAsync(employeeId, march));
    }

    // ── S150 R-5a-35, R-5a-37: a care or senior day is whole-day on every date, config or no config ──

    /// <summary>Fixture: AC's open CARE_DAY configs (both OK versions) start in 2099, so no DATED config covers any date the
    /// facts book on. It equals an admin's soft-delete of the config only on the dated read the full-day guard makes: after a
    /// soft-delete no open row exists at all, while here the live open read still finds the 2099 rows, so the quota check is not
    /// skipped (see <see cref="FullDay_CareDayConfigSoftDeleted_PartDayCareDay_Rejected422_NothingWritten"/>).</summary>
    private Task NoDatedCareDayConfigCoversTheDateAsync() => ExecAsync(
        """
        UPDATE entitlement_configs SET effective_from = DATE '2099-01-01'
        WHERE entitlement_type = 'CARE_DAY' AND agreement_code = 'AC' AND effective_to IS NULL
        """);

    /// <summary>
    /// R-5a-37 (kind F on <c>6adadc0a</c>; mutation <c>15003-T/L-6</c>, <c>IsWholeDay</c> returns the dated flag only). No dated CARE_DAY config
    /// covers Monday 6 January 2025, so the day is whole by the owner's ruling D-A alone: a part-day CARE_DAY of 3.7 h on the full-time day
    /// of 7.4 h is refused 422 <c>absence_full_day_only</c> with <c>requiredHours</c> 7.4 and nothing is written. Red conditions: with the code
    /// clause removed, the missing config reads as "not whole-day" and the part day is saved (200).
    /// </summary>
    [Fact]
    public async Task FullDay_NoDatedConfigCoversTheDate_PartDayCareDay_Rejected422_NothingWritten()
    {
        var employeeId = await SeedEmployeeAsync(fraction: 1.000m);
        await NoDatedCareDayConfigCoversTheDateAsync();
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        var rsp = await PostAbsencesAsync(client, employeeId, Monday.Year, Monday.Month,
            new[] { (Monday, "CARE_DAY", 3.7m) });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("absence_full_day_only", body.GetProperty("error").GetString());
        Assert.Equal(7.4m, body.GetProperty("requiredHours").GetDecimal());
        Assert.Equal(0, await CountAbsenceRowsAsync(employeeId, Monday));
    }

    /// <summary>
    /// R-5a-46 (kind R; mutation <c>15003-T/L-6</c>, <c>IsWholeDay</c> returns the dated flag only). The soft-delete state itself: AC's CARE_DAY
    /// configs are closed (no open row at all, so the quota check is skipped), and a part-day CARE_DAY of 3.7 h on the full-time day of
    /// 7.4 h (Monday 6 January 2025) is still refused 422 <c>absence_full_day_only</c> with <c>requiredHours</c> 7.4: the day is whole by
    /// the code. Nothing is written. Red conditions: with the code clause removed the missing config reads as "not whole-day" and the part
    /// day is saved.
    /// </summary>
    [Fact]
    public async Task FullDay_CareDayConfigSoftDeleted_PartDayCareDay_Rejected422_NothingWritten()
    {
        var employeeId = await SeedEmployeeAsync(fraction: 1.000m);
        await CloseCareDayConfigAsync(agreementCode: "AC", okVersion: "OK24");
        await CloseCareDayConfigAsync(agreementCode: "AC", okVersion: "OK26");
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        var rsp = await PostAbsencesAsync(client, employeeId, Monday.Year, Monday.Month,
            new[] { (Monday, "CARE_DAY", 3.7m) });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("absence_full_day_only", body.GetProperty("error").GetString());
        Assert.Equal(7.4m, body.GetProperty("requiredHours").GetDecimal());
        Assert.Equal(0, await CountAbsenceRowsAsync(employeeId, Monday));
    }

    /// <summary>
    /// R-5a-37 (kind R). On the same fixture the whole day, CARE_DAY 7.4 h on the 7.4 h day, is a 200 and records 1.0 (the derivation counts a whole-day
    /// code 1.0 by the code, never by the flag).
    /// </summary>
    [Fact]
    public async Task FullDay_NoDatedConfigCoversTheDate_WholeCareDay_Accepted_RecordsOne()
    {
        var employeeId = await SeedEmployeeAsync(fraction: 1.000m);
        await NoDatedCareDayConfigCoversTheDateAsync();
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        var rsp = await PostAbsencesAsync(client, employeeId, Monday.Year, Monday.Month,
            new[] { (Monday, "CARE_DAY", 7.4m) });

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal(1.0m, await ReadFeriedageAsync(employeeId, Monday));
    }

    /// <summary>
    /// R-5a-37 (kind F; mutation <c>15003-T/L-6</c>). On the same fixture the month GET serves <c>fullDayOnly</c> true for CARE_DAY
    /// on the catalogue (the legacy <c>absenceTypes</c> and <c>catalogs.absenceTypes</c>), as the guard judges it. SENIOR_DAY is not
    /// asserted: it is listed only for an eligible employee, and this fact does not seed one. Red conditions: the code clause removed
    /// serves false for CARE_DAY here.
    /// </summary>
    [Fact]
    public async Task MonthGet_NoDatedConfigCoversTheDate_ServesFullDayOnlyForCareDay()
    {
        var employeeId = await SeedEmployeeAsync(fraction: 1.000m);
        await NoDatedCareDayConfigCoversTheDateAsync();

        var body = await GetMonthAsync(employeeId, Monday.Year, Monday.Month);

        AssertTypeFlag(body.GetProperty("absenceTypes"), "CARE_DAY", expected: true);
        AssertTypeFlag(body.GetProperty("catalogs").GetProperty("absenceTypes"), "CARE_DAY", expected: true);
    }

    // ════════════════════════════════════════════════════════════════════════
    // 2. The D-A consequence pins.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>D-A consequence 1 (the ratified arithmetic): a FULL CARE_DAY plus ANY other
    /// same-day absence exceeds the all-types per-day cap → the total-cap 422; nothing
    /// persists. A full omsorgsdag is the day's ONLY absence.</summary>
    [Fact]
    public async Task FullDayPlusOtherSameDayAbsence_TotalCap422_NothingPersisted()
    {
        var employeeId = await SeedEmployeeAsync(fraction: 1.000m);
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        var rsp = await PostAbsencesAsync(client, employeeId, Monday.Year, Monday.Month, new[]
        {
            (Monday, "CARE_DAY", 7.4m),
            (Monday, "SICK_DAY", 1.0m),
        });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Total absence hours exceed norm day", body.GetProperty("error").GetString());
        Assert.Equal(0, await CountAbsenceRowsAsync(employeeId, Monday));
    }

    /// <summary>ADR-043 D2 (S0-7): a FULL CARE_DAY (7,4) plus same-day WORK hours (a 4,0 h project
    /// entry AND an 08:00-12:00 work-time registration) breaks the paid-absence day bound
    /// (7,4 &gt; 7,4 - 4,0) ⇒ 422 with <c>kind</c> "paid-absence-day-bound". The whole save rolls
    /// back: no absence, entry or work-time row. (S73 D-A's clause "same-day work hours remain
    /// legal" is retired by the owner's ruling, 2026-11-10.)
    ///
    /// <para>Kind: F. Red conditions: on the base code the work rows never enter the absence cap, so
    /// the save answers 200 and the 422 assertion trips.</para></summary>
    [Fact]
    public async Task FullDayPlusSameDayWorkHours_Refused422()
    {
        var employeeId = await SeedEmployeeAsync(fraction: 1.000m);
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        var request = new
        {
            year = Monday.Year,
            month = Monday.Month,
            absences = new[]
            {
                new { date = Monday.ToString("yyyy-MM-dd"), absenceType = "CARE_DAY", hours = 7.4m },
            },
            entries = new[]
            {
                new { date = Monday.ToString("yyyy-MM-dd"), projectCode = "S73P", hours = 4.0m },
            },
            workTime = new[]
            {
                new
                {
                    date = Monday.ToString("yyyy-MM-dd"),
                    intervals = new[] { new { start = "08:00", end = "12:00" } },
                },
            },
        };
        var rsp = await client.PostAsJsonAsync($"/api/skema/{employeeId}/save", request);

        // S148 S0-7 (ADR-043 D2; owner Q1 2026-11-10): was 200 + 1,0 feriedag.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("paid-absence-day-bound", body.GetProperty("kind").GetString());
        Assert.Equal(0, await CountAbsenceRowsAsync(employeeId, Monday));
        Assert.Equal(0L, Convert.ToInt64(await ScalarAsync(
            "SELECT COUNT(*) FROM time_entries_projection WHERE employee_id = @p0 AND date = @p1",
            employeeId, Monday)));
        Assert.Equal(0L, Convert.ToInt64(await ScalarAsync(
            "SELECT COUNT(*) FROM work_time_projection WHERE employee_id = @p0 AND date = @p1",
            employeeId, Monday)));
    }

    // ════════════════════════════════════════════════════════════════════════
    // 3. The R3 served-contract pins.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>R3 both-surfaces field pin: the month GET serves fullDayOnly on the CATALOG
    /// surfaces (the legacy `absenceTypes` + `catalogs.absenceTypes` — one computation, two
    /// projections) AND on the visible-row `rowPreferences.absenceTypes` items (configured
    /// container). TRUE for CARE_DAY/SENIOR_DAY, FALSE for VACATION.</summary>
    [Fact]
    public async Task MonthGet_ServesFullDayOnly_OnCatalogAndVisibleRowSurfaces()
    {
        var employeeId = await SeedEmployeeAsync(fraction: 1.000m, birthDate: new DateOnly(1960, 1, 1));
        await ExecAsync("INSERT INTO user_skema_preferences (employee_id) VALUES (@p0)", employeeId);
        await ExecAsync(
            """
            INSERT INTO user_absence_selections (employee_id, absence_type, sort_order)
            VALUES (@p0, 'CARE_DAY', 0), (@p0, 'VACATION', 1)
            """, employeeId);

        var body = await GetMonthAsync(employeeId, Monday.Year, Monday.Month);

        // Catalog surface 1 — the legacy absenceTypes field.
        AssertTypeFlag(body.GetProperty("absenceTypes"), "CARE_DAY", expected: true);
        AssertTypeFlag(body.GetProperty("absenceTypes"), "SENIOR_DAY", expected: true);
        AssertTypeFlag(body.GetProperty("absenceTypes"), "VACATION", expected: false);

        // Catalog surface 2 — catalogs.absenceTypes (must agree with surface 1 by construction).
        var catalogTypes = body.GetProperty("catalogs").GetProperty("absenceTypes");
        AssertTypeFlag(catalogTypes, "CARE_DAY", expected: true);
        AssertTypeFlag(catalogTypes, "SENIOR_DAY", expected: true);
        AssertTypeFlag(catalogTypes, "VACATION", expected: false);

        // Visible-row surface — rowPreferences.absenceTypes (configured container).
        var visible = body.GetProperty("rowPreferences").GetProperty("absenceTypes");
        AssertTypeFlag(visible, "CARE_DAY", expected: true);
        AssertTypeFlag(visible, "VACATION", expected: false);
    }

    /// <summary>R3 consumptionBasis pin: one entry per day of the viewed month, derived from
    /// the SAME calculator path the guard uses — weekday 3.7 (half-time), weekend 0, and NULL
    /// for days no dated profile covers (a profile starting mid-month).</summary>
    [Fact]
    public async Task MonthGet_ServesPerDayConsumptionBasis_WeekdayWeekendAndNullCases()
    {
        // Half-timer whose profile STARTS 2025-01-15 — days before it serve null.
        var employeeId = await CreateUserAsync(OrgId, "AC", "OK24", birthDate: null);
        await SeedAgreementCodeAsync(employeeId, "AC", new DateOnly(1, 1, 1), null);
        await SeedProfileRowAsync(employeeId, 0.500m, new DateOnly(2025, 1, 15), null, 1);

        var body = await GetMonthAsync(employeeId, 2025, 1);

        var basis = body.GetProperty("consumptionBasis").EnumerateArray().ToList();
        Assert.Equal(31, basis.Count); // every day of January, in order

        var byDate = basis.ToDictionary(
            e => e.GetProperty("date").GetString()!,
            e => e.GetProperty("hours"));

        // Before the dated profile: null (no invented value — R3/R5 fail-closed server-side).
        Assert.Equal(JsonValueKind.Null, byDate["2025-01-06"].ValueKind);
        // Covered weekday: the real half-time norm.
        Assert.Equal(3.7m, byDate["2025-01-20"].GetDecimal());
        // Covered weekend: 0 (the same ADR-032 D3 path the guard uses).
        Assert.Equal(0m, byDate["2025-01-18"].GetDecimal());
    }

    /// <summary>The R3 served==guard IDENTITY pin: ONE fixture (an 0.8-fraction employee,
    /// basis 37 × 0.8 ÷ 5 = 5.92) drives BOTH surfaces — the GET's served
    /// consumptionBasis[date] and a partial-save guard rejection — and asserts the served
    /// value EQUALS the guard's requiredHours; the served value itself is then bookable.</summary>
    [Fact]
    public async Task ServedConsumptionBasis_EqualsGuardRequiredHours_OneFixture()
    {
        var employeeId = await SeedEmployeeAsync(fraction: 0.800m);
        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());

        // Surface 1 — the served per-day basis for the anchor Monday.
        var month = await GetMonthAsync(employeeId, Monday.Year, Monday.Month);
        var served = month.GetProperty("consumptionBasis").EnumerateArray()
            .Single(e => e.GetProperty("date").GetString() == "2025-01-06")
            .GetProperty("hours").GetDecimal();
        Assert.Equal(5.92m, served); // 37 × 0.8 ÷ 5

        // Surface 2 — a partial CARE_DAY on the same day: the guard's requiredHours must be
        // the SAME value the GET served (the identity).
        var rejectRsp = await PostAbsencesAsync(client, employeeId, Monday.Year, Monday.Month,
            new[] { (Monday, "CARE_DAY", 2.0m) });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejectRsp.StatusCode);
        var rejectBody = await rejectRsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("absence_full_day_only", rejectBody.GetProperty("error").GetString());
        Assert.Equal(served, rejectBody.GetProperty("requiredHours").GetDecimal());

        // And the served value IS bookable (the FE snap writes exactly this number).
        var okRsp = await PostAbsencesAsync(client, employeeId, Monday.Year, Monday.Month,
            new[] { (Monday, "CARE_DAY", served) });
        Assert.Equal(HttpStatusCode.OK, okRsp.StatusCode);
        Assert.Equal(1.0m, await ReadFeriedageAsync(employeeId, Monday));
    }

    // ── assertion helpers ──

    private static void AssertTypeFlag(JsonElement typeArray, string type, bool expected)
    {
        var item = typeArray.EnumerateArray()
            .Single(e => e.GetProperty("type").GetString() == type);
        Assert.Equal(expected, item.GetProperty("fullDayOnly").GetBoolean());
    }

    // ── scenario seeding (mirrors Adr032ConsumptionPinTests) ──

    /// <summary>Fresh employee: users row (+ optional birth_date), an OPEN dated agreement
    /// row and an OPEN dated profile row from '0001-01-01' at the given fraction.</summary>
    private async Task<string> SeedEmployeeAsync(
        decimal fraction, string agreementCode = "AC", DateOnly? birthDate = null)
    {
        var employeeId = await CreateUserAsync(OrgId, agreementCode, "OK24", birthDate);
        await SeedAgreementCodeAsync(employeeId, agreementCode, new DateOnly(1, 1, 1), null);
        await SeedProfileRowAsync(employeeId, fraction, new DateOnly(1, 1, 1), null, 1);
        return employeeId;
    }

    /// <summary>The dated-read fixture: 1.0 fraction up to (exclusive) 2025-03-16, 0.5 from
    /// then on — the per-day basis flips 7.4 → 3.7 mid-March.</summary>
    private async Task<string> SeedFractionSwitchEmployeeAsync()
    {
        var employeeId = await CreateUserAsync(OrgId, "AC", "OK24", birthDate: null);
        await SeedAgreementCodeAsync(employeeId, "AC", new DateOnly(1, 1, 1), null);
        await SeedProfileRowAsync(employeeId, 1.000m, new DateOnly(1, 1, 1), FractionSwitch, 1);
        await SeedProfileRowAsync(employeeId, 0.500m, FractionSwitch, null, 1);
        return employeeId;
    }

    /// <summary>H2 fixture: an OK26-live, full-time employee on a custom agreement, with an
    /// OPEN dated agreement row and an OPEN dated profile row covering March 2026.</summary>
    private async Task<string> SeedCrossOkEmployeeAsync(string agreementCode)
    {
        var employeeId = await CreateUserAsync(OrgId, agreementCode, "OK26", birthDate: null);
        await SeedAgreementCodeAsync(employeeId, agreementCode, new DateOnly(1, 1, 1), null);
        await SeedProfileRowAsync(employeeId, 1.000m, new DateOnly(1, 1, 1), null, 1);
        return employeeId;
    }

    /// <summary>H2 fixture: closes the seeded CARE_DAY entitlement config for the given
    /// agreement + OK version (stamps effective_to to a sentinel before any real date) so both
    /// the live (GetCurrentOpenAsync) and dated (GetByTypeAtAsync) reads at that OK version
    /// return null. The OTHER OK version's CARE_DAY row is left untouched (a caller closes both to leave none).</summary>
    private async Task CloseCareDayConfigAsync(string agreementCode, string okVersion)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            UPDATE entitlement_configs SET effective_to = DATE '0001-01-02'
            WHERE entitlement_type = 'CARE_DAY' AND agreement_code = @ac AND ok_version = @ok
              AND effective_to IS NULL
            """, conn);
        cmd.Parameters.AddWithValue("ac", agreementCode);
        cmd.Parameters.AddWithValue("ok", okVersion);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<string> CreateUserAsync(
        string orgId, string agreementCode, string okVersion, DateOnly? birthDate)
    {
        var userId = "emp_s73_fdo_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO users (user_id, username, password_hash, display_name, email,
                               primary_org_id, agreement_code, ok_version, is_active, birth_date)
            VALUES (@u, @u, 'dev-only', 'S73 Full-Day-Only Pin User', NULL, @org, @ac, @ok, TRUE, @dob)
            """, conn);
        cmd.Parameters.AddWithValue("u", userId);
        cmd.Parameters.AddWithValue("org", orgId);
        cmd.Parameters.AddWithValue("ac", agreementCode);
        cmd.Parameters.AddWithValue("ok", okVersion);
        cmd.Parameters.AddWithValue("dob", (object?)birthDate ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
        await RegressionSeed.SeedOrganisationRowAsync(conn, userId, orgId);
        return userId;
    }

    private async Task SeedProfileRowAsync(
        string employeeId, decimal fraction, DateOnly effectiveFrom, DateOnly? effectiveTo, long version)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO employee_profiles
                (profile_id, employee_id, part_time_fraction, effective_from, effective_to, version,
                 employment_category)
            VALUES (gen_random_uuid(), @e, @f, @from, @to, @v,
                    (SELECT u.employment_category FROM users u WHERE u.user_id = @e))
            ON CONFLICT (employee_id, effective_from) DO UPDATE SET part_time_fraction = EXCLUDED.part_time_fraction
            """, conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("f", fraction);
        cmd.Parameters.AddWithValue("from", effectiveFrom);
        cmd.Parameters.AddWithValue("to", (object?)effectiveTo ?? DBNull.Value);
        cmd.Parameters.AddWithValue("v", version);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task SeedAgreementCodeAsync(
        string employeeId, string agreementCode, DateOnly effectiveFrom, DateOnly? effectiveTo)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO user_agreement_codes
                (assignment_id, user_id, agreement_code, effective_from, effective_to, version)
            VALUES (gen_random_uuid(), @u, @a, @from, @to, 1)
            ON CONFLICT (user_id, effective_from) DO UPDATE SET agreement_code = EXCLUDED.agreement_code
            """, conn);
        cmd.Parameters.AddWithValue("u", employeeId);
        cmd.Parameters.AddWithValue("a", agreementCode);
        cmd.Parameters.AddWithValue("from", effectiveFrom);
        cmd.Parameters.AddWithValue("to", (object?)effectiveTo ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    // ── HTTP helpers (mirror Adr032ConsumptionPinTests) ──

    private HttpClient CreateRuleStubbedClient()
    {
        var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IHttpClientFactory>(new RuleEngineStubFactory());
            });
        });
        return factory.CreateClient();
    }

    private static HttpClient CreateEmployeeClient(string employeeId, HttpClient client)
    {
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", MintEmployeeToken(employeeId, OrgId));
        return client;
    }

    private async Task<JsonElement> GetMonthAsync(string employeeId, int year, int month)
    {
        var client = CreateEmployeeClient(employeeId, _factory.CreateClient());
        var rsp = await client.GetAsync($"/api/skema/{employeeId}/month?year={year}&month={month}");
        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        return await rsp.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<HttpResponseMessage> PostAbsencesAsync(
        HttpClient client, string employeeId, int year, int month,
        (DateOnly Date, string Type, decimal Hours)[] absences)
    {
        var request = new
        {
            year,
            month,
            absences = absences.Select(a => new
            {
                date = a.Date.ToString("yyyy-MM-dd"),
                absenceType = a.Type,
                hours = a.Hours,
            }).ToArray(),
        };
        return await client.PostAsJsonAsync($"/api/skema/{employeeId}/save", request);
    }

    // ── DB read-back helpers ──

    private async Task<int> CountAbsenceRowsAsync(string employeeId, DateOnly date)
    {
        return Convert.ToInt32(await ScalarAsync(
            "SELECT COUNT(*) FROM absences_projection WHERE employee_id = @p0 AND date = @p1",
            employeeId, date));
    }

    private async Task<decimal> ReadFeriedageAsync(string employeeId, DateOnly date)
    {
        var result = await ScalarAsync(
            "SELECT feriedage FROM absences_projection WHERE employee_id = @p0 AND date = @p1",
            employeeId, date);
        Assert.NotNull(result);
        Assert.IsNotType<DBNull>(result);
        return (decimal)result!;
    }

    private async Task<decimal> ReadUsedAsync(string employeeId, string entitlementType, int year)
    {
        var result = await ScalarAsync(
            """
            SELECT used FROM entitlement_balances
            WHERE employee_id = @p0 AND entitlement_type = @p1 AND entitlement_year = @p2
            """, employeeId, entitlementType, year);
        Assert.NotNull(result);
        return (decimal)result!;
    }

    private async Task ExecAsync(string sql, params object[] args)
        => await ScalarAsync(sql, args);

    private async Task<object?> ScalarAsync(string sql, params object[] args)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        for (var i = 0; i < args.Length; i++)
            cmd.Parameters.AddWithValue("p" + i, args[i]);
        return await cmd.ExecuteScalarAsync();
    }

    // ── Token minting ──

    private static string MintEmployeeToken(string actorId, string orgId)
    {
        var tokenService = new JwtTokenService(DevSettings());
        return tokenService.GenerateToken(
            employeeId: actorId,
            name: actorId,
            role: StatsTidRoles.Employee,
            agreementCode: "AC",
            orgId: orgId,
            scopes: new[] { new RoleScope(StatsTidRoles.Employee, orgId, "ORG_ONLY") });
    }

    private static JwtSettings DevSettings() => new()
    {
        Issuer = "statstid",
        Audience = "statstid",
        SigningKey = DevFallbackSigningKey,
        ExpirationMinutes = 60,
    };

    // ── Rule-engine stub: drives the REAL EntitlementValidationRule over the HTTP seam ──
    // (the Adr032ConsumptionPinTests / SkemaMonthlyAccrualGuardTests convention; the stub
    // replaces the whole factory, so it supplies the BaseAddress the production named-client
    // registration sets — TASK-7300 relative-URI cutover.)

    private sealed class RuleEngineStubFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new RuleEngineStubHandler(), disposeHandler: false)
        {
            BaseAddress = new Uri("http://rule-engine:8080"),
        };
    }

    private sealed class RuleEngineStubHandler : HttpMessageHandler
    {
        private static readonly JsonSerializerOptions Camel = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;
            if (!path.EndsWith("/api/rules/validate-entitlement", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.NotFound);

            var json = await request.Content!.ReadAsStringAsync(cancellationToken);
            var req = JsonSerializer.Deserialize<ValidateEntitlementRequest>(json, Camel)!;
            var result = EntitlementValidationRule.Evaluate(req);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(result, Camel), Encoding.UTF8, "application/json"),
            };
        }
    }
}
