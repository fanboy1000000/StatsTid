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
/// S63 / TASK-6304 / ADR-031 — HTTP-level regression for the Skema POST seam
/// (<c>POST /api/skema/{id}/save</c>) Skema QUOTA-CAP behaviour under FLAT, fraction-independent
/// accrual. (Originally the S62 fraction-weighted accrual tests — rewritten in S63 when ADR-031
/// superseded ADR-030 D8: the earned day-count and the Skema caps are now INDEPENDENT of the
/// part-time fraction per Ferieloven §5 stk.1 — a 50% part-timer earns/caps exactly like a full-timer.)
/// Sibling of <see cref="StatsTid.Tests.Regression.Outbox.SkemaMonthlyAccrualGuardTests"/> (S60);
/// this file pins the two behaviours the MONTHLY_ACCRUAL cap exhibits:
///
/// <list type="bullet">
///   <item><description><b>Fail-closed</b> — a VACATION (MONTHLY_ACCRUAL) booking for an employee
///   with NO dated employment profile at the absence anchor is rejected
///   <c>422 employment_profile_missing</c> (NEVER a silent fraction-1.0). The surviving guard is the
///   ANCHOR profile-missing 422 (<c>GetByEmployeeIdAtAsync</c> under <c>fractionMatters</c>, which
///   stays TRUE for MONTHLY_ACCRUAL via <c>isMonthlyAccrual</c>); ADR-031 D4 removed the S62
///   empty-fraction-history fetch and its belt-and-suspenders 422 along with it — the anchor guard
///   is the sole (and sufficient — strict superset) fail-closed path.</description></item>
///   <item><description><b>Flat forskud cap is FRACTION-INDEPENDENT</b> — the VACATION forskud cap
///   = <c>EarnedToDate(type, annualQuota, …)</c> evaluated at the ferieår's LAST day (whole-ferieår
///   accruable; manager approval IS the §7 forskudsferie agreement). For a whole-ferieår employee
///   this is the FLAT annual 25 regardless of the part-time fraction, so a 50% part-timer may book
///   the full 25 — a booking the old (pre-ADR-031) fraction-scaled cap (≈12,5 for a 0,5 part-timer,
///   ≈16,67 for the full-then-half seed) would have REJECTED. A booking beyond the flat cap (26)
///   still 422s — the cap is bounded (no infinite forskud).</description></item>
/// </list>
///
/// <para>Determinism (priority #2/#4): a fully-PAST ferieår (2024: 1 Sep 2024 – 31 Aug 2025) and
/// fixed dated profile rows are seeded — never the wall clock. <c>employment_start_date</c> is left
/// NULL (full-ferieår assumption), so accrual starts at the ferieår start and the flat cap is the
/// whole annual 25.</para>
///
/// <para><b>Rule-engine stub.</b> The in-process WAF&lt;Program&gt; harness has no rule-engine
/// container, so — exactly as <see cref="StatsTid.Tests.Regression.Outbox.SkemaMonthlyAccrualGuardTests"/>
/// does — <see cref="IHttpClientFactory"/> is replaced by a stub that drives the REAL
/// <see cref="EntitlementValidationRule.Evaluate"/> over the <c>/api/rules/validate-entitlement</c>
/// seam. The per-type carryover-inclusive <c>BookableLimit</c> the Backend computes from the FLAT
/// <c>EarnedToDate</c> is therefore exercised end-to-end (this is NOT a new harness — it mirrors the
/// established Skema-Docker precedent). DB facts are seeded directly; assertions read
/// <c>absences_projection</c> back from the DB.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class SkemaAccrualCapTests : IAsyncLifetime
{
    private const string DevFallbackSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";

    // Fresh employees are created per-test in emp001's org (STY01, AC, OK24); a self-save means the
    // actor == the route id, so the bearer is minted for the same id we POST to.
    private const string OrgId = "STY01";

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        // CreateClient triggers Program.cs host build (seeders backfill the init.sql emp001 rows,
        // which we do not use here — every test below creates its own bare employee).
        _ = _factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    // ════════════════════════════════════════════════════════════════════════
    // Fail-closed — VACATION booking with NO dated profile at the anchor ⇒ 422.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// A VACATION (MONTHLY_ACCRUAL) booking for an employee with NO <c>employee_profiles</c> row at
    /// the absence anchor is rejected <c>422 employment_profile_missing</c> — the Skema seam
    /// fail-CLOSES rather than silently assuming a full-time 1.0 fraction. We seed a dated agreement
    /// code (so the resolver does not throw on a missing agreement row) but DELIBERATELY no profile
    /// row, isolating the missing-profile path. Nothing persists.
    ///
    /// <para>The fail-closed guard is the ANCHOR profile-missing 422
    /// (<c>GetByEmployeeIdAtAsync(employeeId, firstAbsenceDate)</c> under <c>fractionMatters</c>,
    /// which stays TRUE for VACATION via <c>isMonthlyAccrual</c>). Note (ADR-031 D4): even though
    /// the FLAT day-count no longer USES the fraction, the anchor profile is still required (the
    /// accrual-window guard) — the S62 empty-fraction-history fetch + its belt-and-suspenders 422
    /// were removed with the ADR-030 D8 fraction-history math, so this anchor guard is the SOLE
    /// (strict-superset, sufficient) fail-closed path; same <c>employment_profile_missing</c> 422
    /// shape.</para>
    /// </summary>
    [Fact]
    public async Task Vacation_NoDatedProfileAtAnchor_FailsClosed422_NothingPersisted()
    {
        // ORDER MATTERS (S63 Docker-backlog catch): build the stubbed client FIRST. Deriving a
        // factory via WithWebHostBuilder boots a fresh Program.cs host, and boot re-runs the S31
        // EmployeeProfileSeeder, which BACKFILLS an employee_profiles row (1.0 @ '0001-01-01') for
        // every user lacking one — creating the user before that boot silently destroys this test's
        // "no profile row" premise (the S62 original had this latent bug; it was never run —
        // Docker was down at the S62 and S63 closes).
        var httpClient = CreateRuleStubbedClient();

        var employeeId = await CreateUserAsync(OrgId, "AC");
        // Agreement code present (covers the anchor) but NO employee_profiles row at all.
        await SeedAgreementCodeAsync(employeeId, "AC",
            effectiveFrom: new DateOnly(1, 1, 1), effectiveTo: null);

        var client = CreateEmployeeClient(employeeId, httpClient);
        var date = new DateOnly(2024, 11, 4); // ferieår 2024
        var rsp = await PostAbsencesAsync(client, employeeId, 2024, 11,
            new[] { (date, "VACATION", 7.4m) });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("employment_profile_missing", body.GetProperty("error").GetString());
        Assert.Equal(0, await CountAbsenceRowsAsync(employeeId, date));
    }

    // ════════════════════════════════════════════════════════════════════════
    // Flat forskud cap — FRACTION-INDEPENDENT (ADR-031): a part-timer caps at
    // the SAME flat annual 25 as a full-timer (Ferieloven §5 stk.1).
    // ════════════════════════════════════════════════════════════════════════
    //
    // Scenario (deterministic, fully-past ferieår 2024 = 1 Sep 2024 … 31 Aug 2025):
    //   profile FULL-TIME [.., 2025-01-01) then 0.5 [2025-01-01, NULL); employment_start NULL.
    //   (The mid-ferieår fraction change is deliberately KEPT — a part-time fraction MUST be present
    //   at the anchor to PROVE the cap ignores it.)
    // VACATION forskud cap = EarnedToDate(VACATION, 25, ferieaarStart, NULL, ferieaarEnd, NULL) at 2025-08-31
    //   = 25 × 12/12 = 25 — the FLAT annual quota, INDEPENDENT of the 0.5 anchor fraction. So:
    //   • 25 days → ALLOWED (the full flat annual quota, 0 carryover). The old fraction-scaled cap
    //     would have rejected this (0.5 → ≈12,5 single-fraction; ≈16,67 the old ADR-030 D8 sum).
    //   • 26 days → REJECTED (26 > 25) — the flat cap is still bounded (no infinite forskud).

    /// <summary>
    /// 25 VACATION days for the full-time-then-half-time employee is ALLOWED: the FLAT forskud cap
    /// (the whole annual 25, fraction-independent — Ferieloven §5) admits the full annual quota even
    /// though a fraction-scaled cap at the 0,5 anchor terms (≈12,5 d) would REJECT it. The
    /// part-time fraction is seeded specifically to PROVE the cap ignores it (ADR-031 D1/D3). The
    /// booking persists (0 carryover, so 25 is exactly the cap — allowed at the boundary).
    /// </summary>
    [Fact]
    public async Task Vacation_FlatForskudCap_FractionIndependent_Allows25ForPartTimer()
    {
        var employeeId = await SeedFullThenHalfTimeEmployeeAsync();

        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());
        // 25 distinct VACATION days in the 2024 ferieår (Nov 2024 ⇒ entitlement_year 2024).
        var dates = DistinctDays(new DateOnly(2024, 11, 4), 25);
        var absences = dates.Select(d => (d, "VACATION", 7.4m)).ToArray();

        // S145 R-132: one save per month, in date order: 20 days in Nov, 5 in Dec; both 200 (20, then 25 = cap).
        var rsp = await PostAbsencesPerMonthAsync(client, employeeId, absences);

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);          // flat cap 25 ≥ 25 (boundary allow)
        Assert.Equal(1, await CountAbsenceRowsAsync(employeeId, dates[0]));
        Assert.Equal(25, await CountAbsenceRowsAsync(employeeId, dates));
    }

    /// <summary>
    /// 26 VACATION days for the same full-time-then-half-time employee is REJECTED <c>422</c>: 26
    /// exceeds the FLAT forskud cap (the whole annual 25, 0 carryover), proving the cap — though
    /// fraction-independent — is still BOUNDED (no infinite borrowing). The rejection is the
    /// quota-exceeded shape (NOT the profile-missing 422 — the part-time profile IS present at the
    /// anchor). Nothing from the refused monthly save persists. Together with the 25-day allow, this brackets the flat cap on BOTH
    /// sides.
    /// </summary>
    [Fact]
    public async Task Vacation_BeyondFlatForskudCap_Rejected422_NothingPersisted()
    {
        var employeeId = await SeedFullThenHalfTimeEmployeeAsync();

        var client = CreateEmployeeClient(employeeId, CreateRuleStubbedClient());
        var dates = DistinctDays(new DateOnly(2024, 11, 4), 26); // 26 > 25 flat cap
        var absences = dates.Select(d => (d, "VACATION", 7.4m)).ToArray();

        // S145 R-132: one save per month: 20 days in Nov (200), then 6 in Dec (20 + 6 = 26 > 25 ⇒ 422).
        var rsp = await PostAbsencesPerMonthAsync(client, employeeId, absences);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Entitlement quota exceeded", body.GetProperty("error").GetString());
        Assert.Equal(0, await CountAbsenceRowsAsync(employeeId, dates[20])); // S145 R-132: nothing from the refused (Dec) save persisted
    }

    // ════════════════════════════════════════════════════════════════════════
    // Vacation by the day (C-5, C-9, C-9a): the booking limit on literal figures.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// C-5 (QUAL-360), the booking. Hired 1 July 2025: on 1 December 2025 the særlige feriedage being
    /// taken belong to accrual year 2024, before the hire: the limit is 0 and one day is refused. From
    /// May 2026 accrual year 2025 holds July to December, 6 × 0.42 = 2.52: three days are refused and
    /// two and a half pass. The limit is 2.52 and not vacation's figure for the same person (25, the
    /// whole ferieår from 1 September 2025).
    ///
    /// <para>Red conditions: today's code counts the months from the hire date whatever the accrual year
    /// (December 2025 limit 2.50; May 2026 limit 4.58), so both refused bookings are accepted; the first
    /// assertion fails with "Expected: UnprocessableEntity, Actual: OK".</para>
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task SpecialHolidayHiredJuly2025_BookingLimit_ZeroInDecember2025_Then2Point52()
    {
        var httpClient = CreateRuleStubbedClient(); // first: its boot would backfill a profile row
        var employeeId = await SeedHiredAsync(new DateOnly(2025, 7, 1));
        var client = CreateEmployeeClient(employeeId, httpClient);
        const string special = "SPECIAL_HOLIDAY_ALLOWANCE";

        var december = await PostAbsencesAsync(client, employeeId, 2025, 12,
            new[] { (new DateOnly(2025, 12, 1), special, 7.4m) });
        var threeDays = await PostAbsencesAsync(client, employeeId, 2026, 5, new[]
        {
            (new DateOnly(2026, 5, 4), special, 7.4m),
            (new DateOnly(2026, 5, 5), special, 7.4m),
            (new DateOnly(2026, 5, 6), special, 7.4m),
        });
        var twoAndAHalf = await PostAbsencesAsync(client, employeeId, 2026, 5, new[]
        {
            (new DateOnly(2026, 5, 4), special, 7.4m),
            (new DateOnly(2026, 5, 5), special, 7.4m),
            (new DateOnly(2026, 5, 6), special, 3.7m),
        });

        await AssertQuotaRefusalAsync(december, "SPECIAL_HOLIDAY", remaining: 0m);
        await AssertQuotaRefusalAsync(threeDays, "SPECIAL_HOLIDAY", remaining: 2.52m);
        Assert.Equal(HttpStatusCode.OK, twoAndAHalf.StatusCode);
        Assert.Equal(3, await CountAbsenceRowsAsync(employeeId,
            new[] { new DateOnly(2026, 5, 4), new DateOnly(2026, 5, 5), new DateOnly(2026, 5, 6) }));
        Assert.Equal(0, await CountAbsenceRowsAsync(employeeId, new DateOnly(2025, 12, 1)));
    }

    /// <summary>
    /// C-9: a whole-year employee may still book all 25 vacation days from 1 September, the first day of
    /// the ferieår (the §7 forskudsferie agreement): 22 weekdays in September 2025 and 1 to 3 October.
    /// Mutation: the VACATION limit is read on the first absence date instead of the ferieår's last day;
    /// the September save is then refused ("an earlier monthly save must answer 200; got 422").
    /// </summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public async Task Vacation_WholeYearEmployee_Books25DaysFromFirstSeptember()
    {
        var httpClient = CreateRuleStubbedClient();
        var employeeId = await SeedHiredAsync(employmentStart: null);
        var client = CreateEmployeeClient(employeeId, httpClient);
        var dates = DistinctDays(new DateOnly(2025, 9, 1), 25);

        var rsp = await PostAbsencesPerMonthAsync(
            client, employeeId, dates.Select(d => (d, "VACATION", 7.4m)).ToArray());

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        Assert.Equal(new DateOnly(2025, 10, 3), dates[^1]);
        Assert.Equal(25, await CountAbsenceRowsAsync(employeeId, dates));
    }

    /// <summary>
    /// C-9a, the month's last day. Another type set to monthly earning, quota 4 on the calendar year
    /// (here CARE_DAY, reconfigured in this test's own database), employed since before 1 January 2026:
    /// on 31 March three whole months are 3 × 0.42 × 4 ÷ 5 = 1.008 ⇒ 1.01. A care day is whole, so the
    /// limit is bracketed with days already used: with 0.01 used, one day passes (1.00 left); with 0.02
    /// used, it is refused (0.99 left). The last day of a month reads the same under every answer to
    /// what a month not yet over is worth.
    ///
    /// <para>Red conditions: today's limit is 4 × 3 ÷ 12 = 1.00, so the first booking is refused
    /// ("Expected: OK, Actual: UnprocessableEntity") and the second reports "remaining" 0.98.</para>
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task OtherMonthlyType_On31March_LimitIs1Point01()
    {
        var httpClient = CreateRuleStubbedClient();
        await ExecuteAsync(
            """
            UPDATE entitlement_configs SET accrual_model = 'MONTHLY_ACCRUAL', annual_quota = 4
            WHERE entitlement_type = 'CARE_DAY' AND agreement_code = 'AC'
            """);
        var within = await SeedHiredAsync(employmentStart: null);
        var beyond = await SeedHiredAsync(employmentStart: null);
        await SeedUsedAsync(within, "CARE_DAY", 2026, totalQuota: 4m, used: 0.01m);
        await SeedUsedAsync(beyond, "CARE_DAY", 2026, totalQuota: 4m, used: 0.02m);
        var day = new DateOnly(2026, 3, 31);

        var withinRsp = await PostAbsencesAsync(
            CreateEmployeeClient(within, httpClient), within, 2026, 3, new[] { (day, "CARE_DAY", 7.4m) });
        var beyondRsp = await PostAbsencesAsync(
            CreateEmployeeClient(beyond, httpClient), beyond, 2026, 3, new[] { (day, "CARE_DAY", 7.4m) });

        Assert.Equal(HttpStatusCode.OK, withinRsp.StatusCode);
        Assert.Equal(1, await CountAbsenceRowsAsync(within, day));
        await AssertQuotaRefusalAsync(beyondRsp, "CARE_DAY", remaining: 0.99m);
        Assert.Equal(0, await CountAbsenceRowsAsync(beyond, day));
    }

    // ── Scenario seeding ──

    /// <summary>A full-time AC employee with a profile and agreement code over all of history.</summary>
    private async Task<string> SeedHiredAsync(DateOnly? employmentStart)
    {
        var employeeId = await CreateUserAsync(OrgId, "AC");
        await SeedAgreementCodeAsync(employeeId, "AC", effectiveFrom: new DateOnly(1, 1, 1), effectiveTo: null);
        await SeedProfileRowAsync(employeeId, fraction: 1.000m,
            effectiveFrom: new DateOnly(1, 1, 1), effectiveTo: null, version: 1);
        if (employmentStart is { } start)
            await ExecuteAsync("UPDATE users SET employment_start_date = @d WHERE user_id = @e",
                ("d", start), ("e", employeeId));
        return employeeId;
    }

    private Task SeedUsedAsync(string employeeId, string type, int year, decimal totalQuota, decimal used)
        => ExecuteAsync(
            """
            INSERT INTO entitlement_balances (employee_id, entitlement_type, entitlement_year, total_quota, used)
            VALUES (@e, @t, @y, @q, @u)
            """,
            ("e", employeeId), ("t", type), ("y", year), ("q", totalQuota), ("u", used));

    // Every caller passes a literal; values travel as parameters (CA2100).
    private async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // the command text is a literal at every call site; values are parameters
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        Assert.True(await cmd.ExecuteNonQueryAsync() > 0, "the seed statement changed no row");
    }

    private static async Task AssertQuotaRefusalAsync(HttpResponseMessage rsp, string type, decimal remaining)
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Entitlement quota exceeded", body.GetProperty("error").GetString());
        Assert.Equal(type, body.GetProperty("absenceType").GetString());
        Assert.Equal(remaining, body.GetProperty("remaining").GetDecimal());
    }

    /// <summary>
    /// Fresh employee with the deterministic full-time-then-half-time history used by the forskud-cap
    /// tests: full-time <c>[0001-01-01, 2025-01-01)</c> then 0,5 <c>[2025-01-01, NULL)</c>, plus a
    /// dated AC agreement code covering all of history. <c>employment_start_date</c> stays NULL. The
    /// 0,5 anchor fraction is intentional — the flat-cap tests assert the cap IGNORES it (ADR-031).
    /// </summary>
    private async Task<string> SeedFullThenHalfTimeEmployeeAsync()
    {
        var employeeId = await CreateUserAsync(OrgId, "AC");
        await SeedAgreementCodeAsync(employeeId, "AC",
            effectiveFrom: new DateOnly(1, 1, 1), effectiveTo: null);
        await SeedProfileRowAsync(employeeId, fraction: 1.000m,
            effectiveFrom: new DateOnly(1, 1, 1), effectiveTo: new DateOnly(2025, 1, 1), version: 1);
        await SeedProfileRowAsync(employeeId, fraction: 0.500m,
            effectiveFrom: new DateOnly(2025, 1, 1), effectiveTo: null, version: 2);
        return employeeId;
    }

    // ── HTTP helpers (mirror SkemaMonthlyAccrualGuardTests) ──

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

    /// <summary>
    /// N distinct WEEKDAY dates starting at <paramref name="start"/> (weekends skipped). Each
    /// absence row must sit on its own date (the per-day norm cap rejects &gt;7,4h on one date), so
    /// "book K vacation days" is K rows on K distinct dates — 1 row of 7,4h = 1 day.
    ///
    /// <para>
    /// <b>S66 / TASK-6607 / ADR-032 D3 — weekends excluded.</b> Pre-ADR-032 this stepped through
    /// CONSECUTIVE calendar days (incl. Sat/Sun), which the old flat-7,4 cap accepted. ADR-032 D3
    /// now rejects an entitlement-consuming VACATION row on a zero-norm (weekend) day with
    /// <c>422 "Entitlement absence on a non-working day"</c>. The forskud-cap tests are about the
    /// QUOTA cap (25 allowed / 26 rejected), NOT the weekend guard, so they must book WEEKDAYS only
    /// — otherwise a weekend row 422s for the wrong reason. Skipping weekends preserves these
    /// tests' INTENT (fraction-independent flat forskud cap) under the new D3 guard; the full-timer
    /// invariant they pin is unchanged. (Citation-gated rewrite per the S64 discipline.)
    /// </para>
    /// </summary>
    private static DateOnly[] DistinctDays(DateOnly start, int count)
    {
        var days = new DateOnly[count];
        var d = start;
        for (var i = 0; i < count; i++)
        {
            while (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                d = d.AddDays(1);
            days[i] = d;
            d = d.AddDays(1);
        }
        return days;
    }

    /// <summary>S145 R-132: one save per calendar month, in date order (a save is one month). Every save but
    /// the last must answer 200; the LAST response is returned.</summary>
    private static async Task<HttpResponseMessage> PostAbsencesPerMonthAsync(
        HttpClient client, string employeeId, (DateOnly Date, string Type, decimal Hours)[] absences)
    {
        HttpResponseMessage? last = null;
        foreach (var month in absences.GroupBy(a => (a.Date.Year, a.Date.Month)).OrderBy(g => g.Key))
        {
            if (last is not null)
                Assert.True(last.StatusCode == HttpStatusCode.OK,
                    $"S145 R-132: an earlier monthly save must answer 200; got {(int)last.StatusCode}: {await last.Content.ReadAsStringAsync()}");
            last = await PostAbsencesAsync(client, employeeId, month.Key.Year, month.Key.Month, month.ToArray());
        }
        return last!;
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

    // ── DB helpers ──

    /// <summary>
    /// Inserts a brand-new user via direct DB insert (NOT through AdminEndpoints POST, which would
    /// also create a profile row). The new user has NO employee_profiles / user_agreement_codes
    /// rows and NULL employment_start_date unless explicitly seeded. Returns the generated user id.
    /// </summary>
    private async Task<string> CreateUserAsync(string orgId, string agreementCode)
    {
        var userId = "emp_s63_skema_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO users (user_id, username, password_hash, display_name, email,
                               primary_org_id, agreement_code, ok_version, is_active)
            VALUES (@u, @u, 'dev-only', 'S63 Skema Accrual Cap Test User', NULL, @org, @ac, 'OK24', TRUE)
            """, conn);
        cmd.Parameters.AddWithValue("u", userId);
        cmd.Parameters.AddWithValue("org", orgId);
        cmd.Parameters.AddWithValue("ac", agreementCode);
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

    private async Task<int> CountAbsenceRowsAsync(string employeeId, DateOnly date)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM absences_projection WHERE employee_id = @e AND date = @d", conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("d", date);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    /// <summary>Count of absence rows across the whole set of dates (proves the full batch persisted).</summary>
    private async Task<int> CountAbsenceRowsAsync(string employeeId, DateOnly[] dates)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM absences_projection WHERE employee_id = @e AND date = ANY(@d)", conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("d", dates);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    // ── Token minting (mirrors the sibling Skema/EmployeeProfile regression suites) ──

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

    private sealed class RuleEngineStubFactory : IHttpClientFactory
    {
        // S73 / TASK-7300 (R1): the endpoints now resolve the NAMED RuleEngine client and use
        // RELATIVE request URIs; this stub replaces the whole factory, so it supplies the
        // BaseAddress the production registration sets (behavior-preserving fixture change).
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
