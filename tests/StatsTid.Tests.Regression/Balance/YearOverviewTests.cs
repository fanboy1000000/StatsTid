using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Backend.Api.Services;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Balance;

/// <summary>
/// S65 / TASK-6504 / ADR-030 D9 — Docker-gated regression suite for the new read-only
/// <c>GET /api/balance/{employeeId}/year-overview?year=YYYY</c> endpoint.
///
/// <para>
/// Covers all 11 areas specified in SPRINT-65.md TASK-6504 §Description:
/// <list type="number">
///   <item><description><b>Auth</b> — self-200; foreign-employee 403; leader-with-scope 200;
///   leader/local-admin OUT-of-scope 403 (mirrors BalanceSeriesTests).</description></item>
///   <item><description><b>Skema reconciliation (marquee)</b> — seeded work-time rows →
///   <c>months[m].diff</c> matches the GET /month per-day diff sum for the same
///   month.</description></item>
///   <item><description><b>Day-equivalents</b> — 3.7 h VACATION absence → <c>afholdt = 0.5</c>
///   and saldo drops 0.5, not 1.</description></item>
///   <item><description><b>Consumption reconciliation</b> — absence dates ≤ today ↔ used,
///   dates > today ↔ planned, whole year ↔ used + planned; seed constraint (no future absences
///   in the current month).</description></item>
///   <item><description><b>Absence-type mapping pin</b> — SPECIAL_HOLIDAY_ALLOWANCE appears in
///   the SPECIAL_HOLIDAY/Feriefridage row; asserted via the shared
///   <c>EntitlementMapping.AbsenceToEntitlementType</c> map.</description></item>
///   <item><description><b>Straddle</b> — absences in March (ferieår Y−1) and October (ferieår Y)
///   count against their own ferieår; Sep saldo shows the reset sawtooth.</description></item>
///   <item><description><b>Disposition (expiring-beyond-cap) determinism (ADR-030 D9 as
///   amended)</b> — two identical requests byte-equal; formula verified (expiring = max(0, raw −
///   cap)); cap-0 type → full remainder expires; value only at boundaryMonth=12; computed at model
///   boundary (not December).</description></item>
///   <item><description><b>OK-version straddle</b> — year spanning the 2026-04-01 cutover
///   resolves per-day norms per-side; entitlement config anchors at entitlement-year start;
///   expiring carryoverMax anchored at closed-ferieår start.</description></item>
///   <item><description><b>Future months</b> — diff null after today; planned absence appears in
///   afholdt.</description></item>
///   <item><description><b>ANNUAL_ACTIVITY</b> — academic profile → normHours every month from the
///   configured weekly hours, as pay counts them (S150 W2d-2; was null every month).</description></item>
///   <item><description><b>Graceful</b> — profile-less employee → 200 with nulls, never
///   500.</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Today seam (TASK-6502 Step-0b Reviewer NOTE).</b> All today-dependent assertions override
/// <see cref="TimeProvider"/> in the WAF test host to a fixed <see cref="FixedTimeProvider"/>.
/// No wall-clock-dependent expected values appear anywhere.
/// </para>
///
/// <para>
/// <b>NOTE (Step-0b Reviewer W4 / OQ-1).</b> <c>saldo</c> (Sep–Dec includes <c>carryoverIn</c>)
/// and the disposition <c>expiring</c> (displayed Dec, ADR-030 D9 as amended) are independent
/// projections of the same closed ferieår at its boundary — NOT additive. No saldo−expiring
/// reconciliation assertion is written — it would not hold by design.
/// </para>
///
/// <para>
/// Boot-order lesson (S63): <see cref="TestFixtures.DockerHarness.StartAsync"/> + schema apply +
/// <see cref="StatsTidWebApplicationFactory.CreateClient"/> boot re-runs Program.cs seeders
/// including the S31 <see cref="EmployeeProfileSeeder"/> which backfills a profile row for every
/// user lacking one. Absent-state fixtures (e.g. profile-less employee for test 11) MUST be
/// created AFTER the last host boot (<see cref="InitializeAsync"/> calls CreateClient once; the
/// profile-less user is seeded in the test body).
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class YearOverviewTests : IAsyncLifetime
{
    private const string DevFallbackSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";

    // init.sql seed employee: emp001, STY01 (/MIN01/STY01/), AC, OK24.
    private const string Emp001 = "emp001";
    private const string Emp001OrgId = "STY01";

    // Fixed "today" used in all today-dependent tests. Chosen to be:
    //   - well within 2026 so the year under test (2026) is the CURRENT calendar year
    //   - on a date where the OK version is OK26 (≥ 2026-04-01)
    //   - mid-year so past months AND future months both exist in the 2026 year
    // 2026-06-15 (Monday) satisfies all three. Tests that specifically straddle the
    // 2026-04-01 OK cutover use a different year-under-test (2026) with this same today.
    private static readonly DateOnly FixedToday = new(2026, 6, 15);

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        // CreateClient triggers Program.cs host build → seeders backfill emp001 profile +
        // agreement-code rows. Absent-state fixtures must be seeded AFTER this point.
        _ = _factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    // ════════════════════════════════════════════════════════════════════════
    // 1. Auth — self 200; foreign-employee 403; in-scope leader 200;
    //           out-of-scope leader 403; out-of-scope local-admin 403.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// An Employee reading their OWN year-overview → 200 (self-access allowed).
    /// </summary>
    [Fact]
    public async Task Auth_EmployeeSelf_Returns200()
    {
        var client = MakeFixedTodayClient(EmployeeBearerToken(Emp001, Emp001OrgId));
        var rsp = await client.GetAsync($"/api/balance/{Emp001}/year-overview?year=2025");
        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
    }

    /// <summary>
    /// An Employee reading a DIFFERENT employee's year-overview → 403 (employee-self gate).
    /// </summary>
    [Fact]
    public async Task Auth_EmployeeForeignEmployee_Returns403()
    {
        // emp002 token (different employee) reading emp001's year-overview.
        var client = MakeFixedTodayClient(EmployeeBearerToken("emp002", Emp001OrgId));
        var rsp = await client.GetAsync($"/api/balance/{Emp001}/year-overview?year=2025");
        Assert.Equal(HttpStatusCode.Forbidden, rsp.StatusCode);
    }

    /// <summary>
    /// A leader scoped to emp001's org (STY01 / ORG_ONLY, S93 flat role-scope) → 200 (in-scope access).
    /// </summary>
    [Fact]
    public async Task Auth_LeaderInScope_Returns200()
    {
        var client = MakeFixedTodayClient(LeaderBearerToken("mgr_yo_is", Emp001OrgId));
        var rsp = await client.GetAsync($"/api/balance/{Emp001}/year-overview?year=2025");
        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
    }

    /// <summary>
    /// A leader scoped to a DISJOINT org (STY05 / ORG_ONLY, S93 flat role-scope) reading emp001
    /// whose primary org is STY01 → 403 (out-of-scope negative branch, Step-0b Codex W3).
    /// </summary>
    [Fact]
    public async Task Auth_LeaderOutOfScope_Returns403()
    {
        // STY05 is /MIN02/STY05/ (disjoint from /MIN01/STY01/).
        var client = MakeFixedTodayClient(LeaderBearerToken("mgr_yo_oos", "STY05"));
        var rsp = await client.GetAsync($"/api/balance/{Emp001}/year-overview?year=2025");
        Assert.Equal(HttpStatusCode.Forbidden, rsp.StatusCode);
    }

    /// <summary>
    /// A LocalAdmin scoped to a DISJOINT org (STY05) reading emp001 (STY01) → 403.
    /// The out-of-scope negative branch applies to LocalAdmin as well as leaders
    /// (Step-0b Codex W3: all non-Employee actors go through OrgScopeValidator).
    /// </summary>
    [Fact]
    public async Task Auth_LocalAdminOutOfScope_Returns403()
    {
        var client = MakeFixedTodayClient(LocalAdminBearerToken("ladm_yo_oos", "STY05"));
        var rsp = await client.GetAsync($"/api/balance/{Emp001}/year-overview?year=2025");
        Assert.Equal(HttpStatusCode.Forbidden, rsp.StatusCode);
    }

    // ════════════════════════════════════════════════════════════════════════
    // 2. Skema reconciliation (marquee) — months[m].diff == Skema GET /month diff.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>Cross-seam drift-proof (marquee).</b> Seed a work_time_projection row for each of the 20
    /// weekdays of a PAST month (Feb 2025), each 08:00-15:30 (7,5 h; 150 h in all), for emp001 and assert that the year-overview <c>months[1].diff</c>
    /// (February) equals the diff RECONSTRUCTED from the SEPARATE Skema endpoint
    /// (GET /api/skema/{id}/month?year=2025&amp;month=2). The Skema <c>/month</c> response does not
    /// emit a per-day <c>diff</c> directly (the FE computes it) — it exposes the raw
    /// <c>workTime</c> rows (intervals) and the <c>dailyNorm</c> array, both produced
    /// by the SAME shared <see cref="StatsTid.Backend.Api.Services.DailyNormCalculator"/> +
    /// interval-sum the year-overview uses. We sum the Skema seam's own worked hours and per-day
    /// norms and assert the year-overview's month diff matches. This is a genuine cross-seam
    /// equality (NOT a tautology against the year-overview's own fields): if either seam's date
    /// range, norm rounding, or aggregation drifted, the two would disagree.
    /// </summary>
    [Fact]
    public async Task SkemaReconciliation_WorkedHours_DiffMatchesSkemaGet()
    {
        // Seed emp001 with a work_time_projection row for Feb 2025 (a fully-past month).
        // Feb 2025: 20 weekdays × 7.4 h/day = 148 h norm; we seed 150 h worked.
        // S148 S0-5: manual hours are retired and 150 h cannot be one day of clock time, so the 150 h
        // is the 20 weekdays of February 2025 (Mon 3 - Fri 28 Feb), each 08:00-15:30 (7,5 h).
        for (var day = new DateOnly(2025, 2, 3); day.Month == 2; day = day.AddDays(1))
        {
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            await SeedWorkTimeRowAsync(Emp001, day, "08:00", "15:30");
        }

        // today = 2026-06-15, year under test = 2025 (a fully past year → diff always non-null).
        var client = MakeFixedTodayClient(EmployeeBearerToken(Emp001, Emp001OrgId));
        var yearBody = await GetYearOverviewAsync(client, Emp001, 2025);

        var months = yearBody.GetProperty("months").EnumerateArray().ToList();
        Assert.Equal(12, months.Count);

        // February (index 1) from the YEAR-OVERVIEW seam.
        var febMonth = months[1]; // index 1 = February
        Assert.Equal(2, febMonth.GetProperty("month").GetInt32());
        Assert.Equal(JsonValueKind.Number, febMonth.GetProperty("diff").ValueKind); // past month → non-null
        var yearOverviewDiff = febMonth.GetProperty("diff").GetDecimal();

        // ── Reconstruct the SAME month's diff from the SKEMA seam (route per SkemaEndpoints.cs:132,
        //    int year + int month query params, EmployeeOrAbove). ──
        var skemaMonth = await GetSkemaMonthAsync(client, Emp001, 2025, 2);

        // Skema worked = Σ over workTime rows of the positive-duration interval hours, then rounded to
        // 2dp, the same sum the year overview takes. Our seed is 20 days × 7,5 h = 150 h.
        var skemaWorked = Math.Round(
            skemaMonth.GetProperty("workTime").EnumerateArray()
                .Sum(w => SumSkemaIntervalHours(w.GetProperty("intervals"))),
            2);

        // Skema norm = Σ over the dailyNorm array of each day's hours (weekends 0; any null day would
        // make the year-overview month null too — not the case for a full past weekday month). Same
        // aggregation as BalanceEndpoints.cs:646-648.
        var skemaNorm = Math.Round(
            skemaMonth.GetProperty("dailyNorm").EnumerateArray()
                .Sum(n => n.GetProperty("hours").ValueKind == JsonValueKind.Null
                    ? 0m
                    : n.GetProperty("hours").GetDecimal()),
            2);

        var skemaDiff = Math.Round(skemaWorked - skemaNorm, 2);

        // The cross-seam assertion: the two independently-served seams agree on the month diff.
        Assert.Equal(skemaDiff, yearOverviewDiff);

        // Belt-and-braces: the year-overview's own worked/norm also equal the Skema seam's
        // (proves it is the SAME underlying data, not merely a coincidentally-equal diff).
        Assert.Equal(skemaWorked, febMonth.GetProperty("workedHours").GetDecimal());
        Assert.Equal(skemaNorm, febMonth.GetProperty("normHours").GetDecimal());
    }

    // ════════════════════════════════════════════════════════════════════════
    // 3. Day-equivalents — 3.7 h VACATION absence → afholdt = 0.5, saldo drops 0.5.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// A 3.7-hour VACATION absence (= 0.5 day at StandardDayHours = 7.4 h) seeded in March
    /// 2025 (a past month, ferieår 2024 = Sep 2024 – Aug 2025) contributes <c>afholdt = 0.5</c>
    /// (NOT 1) to the VACATION category's March slot and reduces saldo by 0.5 relative to a
    /// baseline with no absences. Cites EntitlementMapping.StandardDayHours (= 7.4m) and the
    /// same math as SkemaEndpoints.cs:738/:1076.
    /// </summary>
    [Fact]
    public async Task DayEquivalents_HalfDayVacation_AffoldtIsZeroPointFive_SaldoDropsHalfDay()
    {
        // Fresh employee in STY01 / AC / OK24.  Employment start = null → whole-ferieår accrual.
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC", "OK24");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, Emp001OrgId, "AC", "OK24");

        // Seed a 3.7 h VACATION absence on 2025-03-10 (ferieår 2024: Sep 2024–Aug 2025).
        // Absence date ≤ today (2026-06-15) → contributes to "used".
        await SeedAbsenceProjectionRowAsync(
            employeeId, new DateOnly(2025, 3, 10), "VACATION", hours: 3.7m);

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, Emp001OrgId));
        var body = await GetYearOverviewAsync(client, employeeId, 2025);

        var vacation = GetCategory(body, "VACATION");

        // afholdt[2] = March (month index 2, 0-based).
        // 3.7 / 7.4 = 0.5 day-equivalent.
        var marchAfholdt = vacation.GetProperty("afholdt").EnumerateArray().ToList()[2].GetDecimal();
        Assert.Equal(0.5m, marchAfholdt);

        // saldo[2] = earned at 2025-03-31 + carryoverIn(0) − cumulativeAfholdt(this type)
        // cumulativeAfholdt in ferieår 2024 through March-end = 0.5
        var marchSaldo = vacation.GetProperty("saldo").EnumerateArray().ToList()[2].GetDecimal();

        // The saldo without any absence for the same employee (same quota, month-end asOf):
        // earned at 2025-03-31 for ferieår 2024 (started 2024-09-01) = 7 whole months × 2.08 = 14.56.
        // cumulativeAfholdt through March = 0.5 (only absence is March 3.7h); saldo = 14.56 − 0.5.
        // A literal, not a call to AccrualMath: at least one saldo row is worked out by hand.
        Assert.Equal(14.06m, marchSaldo);
    }

    /// <summary>
    /// S66 / TASK-6607 / ADR-032 D1+D2 — the year-overview <c>afholdt</c> sums the RECORDED
    /// <c>feriedage</c>, NOT a re-derived <c>hours/7.4</c>. A half-timer's natural full day is
    /// 3.7h, whose RECORDED feriedage under D1 is 1.0 (3.7 ÷ fullDayHours(3.7)). Seeding that row
    /// with an explicit feriedage = 1.0 must surface <c>afholdt = 1.0</c> in March — NOT the 0.5
    /// that the pre-S66 <c>3.7/7.4</c> re-derivation would have produced. This discriminates
    /// "sums recorded feriedage" from "re-derives from hours" (TASK-6605).
    /// </summary>
    [Fact]
    public async Task DayEquivalents_RecordedFeriedage_IsSummed_NotRederivedFromHours()
    {
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC", "OK24");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, Emp001OrgId, "AC", "OK24");

        // A 3.7h VACATION row whose RECORDED feriedage is the ADR-032 D1 value 1.0 (half-timer's
        // full day), explicitly passed (overriding the hours/7.4 default of 0.5).
        await SeedAbsenceProjectionRowAsync(
            employeeId, new DateOnly(2025, 3, 10), "VACATION", hours: 3.7m, feriedage: 1.0m);

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, Emp001OrgId));
        var body = await GetYearOverviewAsync(client, employeeId, 2025);

        var vacation = GetCategory(body, "VACATION");
        var marchAfholdt = vacation.GetProperty("afholdt").EnumerateArray().ToList()[2].GetDecimal();
        Assert.Equal(1.0m, marchAfholdt); // recorded 1.0, NOT the re-derived 3.7/7.4 = 0.5
    }

    // ════════════════════════════════════════════════════════════════════════
    // 4. Consumption reconciliation — used/planned split by ABSENCE DATE.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Seeds VACATION absences in PAST months and a FUTURE month of 2026 (no future absences in the
    /// current month, per the Step-0b cycle-2 seed constraint) AND seeds the matching
    /// <c>entitlement_balances</c> row with the <c>used</c>/<c>planned</c> a correctly-maintained
    /// balance WOULD hold for this exact date-split. Asserts the spec's three equalities
    /// (TASK-6504.4):
    ///   (a) Σ afholdt for past + current months == <c>used</c>;
    ///   (b) Σ afholdt for future months == <c>planned</c>;
    ///   (c) whole-year Σ afholdt == <c>used + planned</c>.
    /// <para>
    /// <b>Route taken (Step-5a WARNING 2): seeded-balance proxy, NOT the real save flow.</b> The
    /// year-overview endpoint exposes only the per-month <c>afholdt</c> day-equivalent TOTALS — it
    /// does not surface a per-category <c>used</c>/<c>planned</c> field, and the real
    /// consumption-maintenance path is the Skema <c>/save</c> POST behind quota + approval-state
    /// machinery (disproportionate for this read-only assertion). So we seed the
    /// <c>entitlement_balances</c> row's <c>used</c>/<c>planned</c> ourselves, chosen CONSISTENT
    /// with the date split (past+current day-equivalents → <c>used</c>; future → <c>planned</c>),
    /// and assert the response's afholdt monthly totals reconcile to those quantities. This is a
    /// totals-consistency proxy for the underlying date-based split, not a system-maintained
    /// round-trip.
    /// </para>
    /// Fixed today = 2026-06-15 (current month = June 2026).
    /// </summary>
    [Fact]
    public async Task ConsumptionReconciliation_UsedPlannnedSplit_ByAbsenceDate()
    {
        // Fixed today = 2026-06-15. Seed past months Jan/Feb and a future month Aug.
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC", "OK24");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, Emp001OrgId, "AC", "OK24");

        // Past absences (≤ 2026-06-15): Jan 2026 + Feb 2026.
        // Ferieår for VACATION: Sep 2025 – Aug 2026 (resetMonth = 9, year 2025 for months < Sep).
        // Both Jan and Feb sit inside ferieår 2025.
        await SeedAbsenceProjectionRowAsync(
            employeeId, new DateOnly(2026, 1, 10), "VACATION", hours: 7.4m); // 1 day, past
        await SeedAbsenceProjectionRowAsync(
            employeeId, new DateOnly(2026, 2, 20), "VACATION", hours: 7.4m); // 1 day, past
        // Future absence (> 2026-06-15): Aug 2026 (same ferieår 2025).
        // Aug is NOT the current month (Jun), satisfying the seed constraint.
        await SeedAbsenceProjectionRowAsync(
            employeeId, new DateOnly(2026, 8, 5), "VACATION", hours: 7.4m); // 1 day, future

        // Seed the entitlement_balances row for the ferieår containing all three absences
        // (ferieår 2025 = Sep 2025 – Aug 2026 → entitlement_year 2025). used/planned are chosen to
        // EQUAL the date-split day-equivalents above: 2 past-dated days → used = 2; 1 future-dated
        // day → planned = 1. (This is the quantity a correct system-maintained balance holds for
        // this absence pattern; see the route note in the summary.)
        const decimal expectedUsed = 2m;     // Jan + Feb (dates ≤ today)
        const decimal expectedPlanned = 1m;  // Aug (date > today)
        await SeedEntitlementBalanceAsync(
            employeeId, "VACATION", entitlementYear: 2025,
            used: expectedUsed, planned: expectedPlanned, carryoverIn: 0m);

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, Emp001OrgId));
        var body = await GetYearOverviewAsync(client, employeeId, 2026);

        var vacation = GetCategory(body, "VACATION");
        var afholdtArray = vacation.GetProperty("afholdt").EnumerateArray()
            .Select(e => e.GetDecimal()).ToList();

        // (a) Σ afholdt for months whose dates ≤ today (Jan–Jun, today's month inclusive) == used.
        // Only Jan (index 0) and Feb (index 1) carry day-equivalents.
        var usedFromAfholdt = afholdtArray.Take(6).Sum();
        Assert.Equal(expectedUsed, usedFromAfholdt);

        // (b) Σ afholdt for months whose dates > today (Jul–Dec) == planned.
        // Only Aug (index 7) carries a day-equivalent.
        var plannedFromAfholdt = afholdtArray.Skip(6).Sum();
        Assert.Equal(expectedPlanned, plannedFromAfholdt);

        // (c) whole-year Σ afholdt == used + planned.
        Assert.Equal(expectedUsed + expectedPlanned, afholdtArray.Sum());
        Assert.Equal(3m, afholdtArray.Sum()); // 2 + 1 = 3 total
    }

    // ════════════════════════════════════════════════════════════════════════
    // 5. Absence-type mapping pin — SPECIAL_HOLIDAY_ALLOWANCE → SPECIAL_HOLIDAY row.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// A seeded <c>SPECIAL_HOLIDAY_ALLOWANCE</c> absence appears in the
    /// <c>SPECIAL_HOLIDAY</c>/Feriefridage row's <c>afholdt</c>, NOT in the VACATION row.
    /// Assert uses the shared <c>EntitlementMapping.AbsenceToEntitlementType</c> map to look
    /// up the expected target type rather than a re-derived literal (Step-0b Codex W1).
    /// </summary>
    [Fact]
    public async Task AbsenceTypeMapping_SpecialHolidayAllowance_LandsInFeriefridage()
    {
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC", "OK24");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, Emp001OrgId, "AC", "OK24");

        // SPECIAL_HOLIDAY_ALLOWANCE is the raw absence_type written to absences_projection.
        // Via the shared map it resolves to SPECIAL_HOLIDAY (Feriefridage).
        await SeedAbsenceProjectionRowAsync(
            employeeId, new DateOnly(2025, 3, 12), "SPECIAL_HOLIDAY_ALLOWANCE", hours: 7.4m);

        // Confirm the expected mapping: SPECIAL_HOLIDAY_ALLOWANCE → SPECIAL_HOLIDAY (Feriefridage).
        // EntitlementMapping is internal to StatsTid.Backend.Api; the value "SPECIAL_HOLIDAY" is
        // documented at src/Backend/StatsTid.Backend.Api/Services/EntitlementMapping.cs:46.
        // The test asserts the ENDPOINT BEHAVIOR proves the map is applied correctly — the response
        // must show afholdt in the SPECIAL_HOLIDAY row, not in VACATION. We do NOT re-derive the
        // map here; the assertion below is the behavioral evidence of the shared-map application.
        const string ExpectedEntitlementType = "SPECIAL_HOLIDAY"; // from EntitlementMapping.cs:46

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, Emp001OrgId));
        var body = await GetYearOverviewAsync(client, employeeId, 2025);

        // The SPECIAL_HOLIDAY row's March slot must have 1 day-equivalent (7.4 / 7.4 = 1.0).
        var specialHoliday = GetCategory(body, ExpectedEntitlementType);
        var marchAfholdt = specialHoliday.GetProperty("afholdt").EnumerateArray().ToList()[2].GetDecimal();
        Assert.Equal(1.0m, marchAfholdt);

        // The VACATION row's March slot must have 0 (no misrouting).
        var vacation = GetCategory(body, "VACATION");
        var vacMarchAfholdt = vacation.GetProperty("afholdt").EnumerateArray().ToList()[2].GetDecimal();
        Assert.Equal(0m, vacMarchAfholdt);
    }

    // ════════════════════════════════════════════════════════════════════════
    // 6. Straddle — absences in March (ferieår Y-1) and October (ferieår Y) count
    //    against their own ferieår; Sep saldo shows the reset sawtooth.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>Ferieår straddle + reset sawtooth.</b>
    /// For VACATION (resetMonth = 9):
    /// <list type="bullet">
    ///   <item><description>A March 2025 absence belongs to ferieår 2024 (Sep 2024–Aug 2025);
    ///   it reduces saldo in months Jan–Aug (Jan–Aug accumulate from Sep 2024).</description></item>
    ///   <item><description>An October 2025 absence belongs to ferieår 2025 (Sep 2025–Aug 2026);
    ///   it reduces saldo in months Sep–Dec (the saldo chain restarts from Sep).</description></item>
    ///   <item><description>September saldo shows the reset sawtooth: the saldo resets at
    ///   Sep (a new ferieår starts, clearing prior cumulative afholdt from the old
    ///   ferieår).</description></item>
    ///   <item><description>A carryoverIn > 0 in the September ferieår is threaded
    ///   into saldo correctly.</description></item>
    /// </list>
    /// </summary>
    [Fact]
    public async Task Straddle_AbsencesInDifferentFerieaar_CountAgainstCorrectFerieaar_SepShowsReset()
    {
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC", "OK24");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, Emp001OrgId, "AC", "OK24");

        // Absence in ferieår 2024 (Mar 2025): date ≤ 2026-06-15 (past) → 1 day VACATION.
        await SeedAbsenceProjectionRowAsync(
            employeeId, new DateOnly(2025, 3, 15), "VACATION", hours: 7.4m);

        // Absence in ferieår 2025 (Oct 2025): date ≤ 2026-06-15 (past) → 1 day VACATION.
        await SeedAbsenceProjectionRowAsync(
            employeeId, new DateOnly(2025, 10, 1), "VACATION", hours: 7.4m);

        // carryoverIn = 3 for ferieår 2025 (seed directly into entitlement_balances).
        // Ferieår 2025 → entitlement_year = 2025 (Sep 2025 – Aug 2026).
        await SeedEntitlementBalanceAsync(
            employeeId, "VACATION", entitlementYear: 2025, used: 1m, planned: 0m, carryoverIn: 3m);

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, Emp001OrgId));
        var body = await GetYearOverviewAsync(client, employeeId, 2025);

        var vacation = GetCategory(body, "VACATION");
        var saldoArray = vacation.GetProperty("saldo").EnumerateArray()
            .Select(e => e.ValueKind == JsonValueKind.Null ? (decimal?)null : e.GetDecimal())
            .ToList();

        // Ferieår 2024 side (months Jan–Aug of 2025 calendar year, indexes 0–7).
        // Mar (index 2): cumulative afholdt in ferieår 2024 through 2025-03-31 = 1.0.
        // earnedToDate at 2025-03-31 for ferieår 2024 (start 2024-09-01, quota 25, null employment) =
        //   7 × 2.08 = 14.56.
        var marSaldo = saldoArray[2]; // March = index 2
        var expectedMarSaldo = ExpectedMonthlyAccrualSaldo(
            entitlementType: "VACATION",
            annualQuota: 25m, ferieaarStart: new DateOnly(2024, 9, 1), employmentStart: null,
            monthEnd: new DateOnly(2025, 3, 31), carryoverIn: 0m, cumulativeAfholdt: 1.0m);
        Assert.Equal(expectedMarSaldo, marSaldo);

        // August (index 7): same ferieår 2024; 12 months → earned = 25; afholdt = 1 (Mar).
        var augSaldo = saldoArray[7]; // August = index 7
        var expectedAugSaldo = ExpectedMonthlyAccrualSaldo(
            entitlementType: "VACATION",
            annualQuota: 25m, ferieaarStart: new DateOnly(2024, 9, 1), employmentStart: null,
            monthEnd: new DateOnly(2025, 8, 31), carryoverIn: 0m, cumulativeAfholdt: 1.0m);
        Assert.Equal(expectedAugSaldo, augSaldo);

        // September (index 8): ferieår 2025 RESETS. The sawtooth: saldo restarts from Sep 2025.
        // Ferieår 2025 starts 2025-09-01. Earned at Sep-end (1 month) + carryoverIn(3) − cumAfholdt(0).
        // Oct absence date is 2025-10-01 which is AFTER Sep 2025 end (2025-09-30). So cumAfholdt
        // through Sep-end = 0.
        var sepSaldo = saldoArray[8]; // September = index 8
        var expectedSepSaldo = ExpectedMonthlyAccrualSaldo(
            entitlementType: "VACATION",
            annualQuota: 25m, ferieaarStart: new DateOnly(2025, 9, 1), employmentStart: null,
            monthEnd: new DateOnly(2025, 9, 30), carryoverIn: 3m, cumulativeAfholdt: 0m);
        Assert.Equal(expectedSepSaldo, sepSaldo);

        // October (index 9): ferieår 2025; 2 months earned + carryoverIn(3) − cumAfholdt(1).
        var octSaldo = saldoArray[9]; // October = index 9
        var expectedOctSaldo = ExpectedMonthlyAccrualSaldo(
            entitlementType: "VACATION",
            annualQuota: 25m, ferieaarStart: new DateOnly(2025, 9, 1), employmentStart: null,
            monthEnd: new DateOnly(2025, 10, 31), carryoverIn: 3m, cumulativeAfholdt: 1.0m);
        Assert.Equal(expectedOctSaldo, octSaldo);

        // Straddle assertion: the Oct absence did NOT affect Mar saldo (separate ferieår).
        // And the Mar absence did NOT affect Sep saldo chain.
        // Verify Mar saldo is not affected by Oct absence.
        Assert.Equal(expectedMarSaldo, marSaldo); // unchanged from before Oct booking
    }

    // ════════════════════════════════════════════════════════════════════════
    // 7. Disposition (expiring-beyond-cap) determinism — ADR-030 D9 as amended.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Two identical requests for the year-overview return BYTE-EQUAL responses (determinism
    /// property, priority #2). The endpoint is a pure function of (employeeId, year, today,
    /// projections); the only non-projection input — server <c>today</c> — is pinned by the
    /// fixed <see cref="TimeProvider"/>, so the entire serialized body must be character-for-
    /// character identical across two requests. This asserts on the FULL raw response strings
    /// (Step-5a BLOCKER 1: deserializing + comparing one decimal field is not a byte-equality
    /// proof — JSON property ordering, number formatting, and every other field must also be
    /// stable).
    /// </summary>
    [Fact]
    public async Task Expiring_TwoIdenticalRequests_ByteEqual()
    {
        var client = MakeFixedTodayClient(EmployeeBearerToken(Emp001, Emp001OrgId));

        var url = $"/api/balance/{Emp001}/year-overview?year=2025";
        var rsp1 = await client.GetAsync(url);
        var rsp2 = await client.GetAsync(url);
        rsp1.EnsureSuccessStatusCode();
        rsp2.EnsureSuccessStatusCode();

        var rawBody1 = await rsp1.Content.ReadAsStringAsync();
        var rawBody2 = await rsp2.Content.ReadAsStringAsync();

        // The PRIMARY requirement: the two FULL raw bodies are exactly equal (byte/char identical).
        Assert.Equal(rawBody1, rawBody2);

        // Retained field-level cross-check (the determinism property the test was named for):
        // VACATION expiring is identical across the two responses.
        using var doc1 = JsonDocument.Parse(rawBody1);
        using var doc2 = JsonDocument.Parse(rawBody2);
        var vac1 = GetCategory(doc1.RootElement, "VACATION").GetProperty("expiring").GetDecimal();
        var vac2 = GetCategory(doc2.RootElement, "VACATION").GetProperty("expiring").GetDecimal();
        Assert.Equal(vac1, vac2);
    }

    /// <summary>
    /// <b>Disposition formula verification — cap-0 type now emits a REAL expiring value
    /// (ADR-030 D9 as amended).</b>
    /// Formula: <c>max(0, (earnedAtBoundary + carryoverIn − used − planned) − carryoverMax)</c> —
    /// the amount BEYOND the cap. The pre-amendment test pinned "cap-0 ⇒ transferable always 0";
    /// the amendment INVERTS this (citation-gated: ADR-030 D9 as amended): a cap-0 category whose
    /// boundary remainder is positive now reports that FULL remainder as expiring (SPECIAL_HOLIDAY
    /// → godtgørelse-bound; CARE_DAY → lapsing).
    /// <list type="bullet">
    ///   <item><description><b>SPECIAL_HOLIDAY</b> (quota 5, MONTHLY_ACCRUAL, S80/D11 CALENDAR
    ///   accrual): for the selected year 2025 the closed accrual year whose 30-Apr boundary falls in
    ///   2025 is 2023 (boundary 2025-04-30), accrual start 2023-01-01, earnedAtBoundary = full 12
    ///   months = 5; raw = 5 − 0 = 5; expiring = max(0, 5 − 0) = <b>5</b>. (The expiring VALUE is
    ///   boundary-date-invariant: EarnedToDate counts at most 12 months, so the D11 geometry change keeps
    ///   the value 5; only the closed accrual year + boundary date move.)</description></item>
    ///   <item><description><b>CARE_DAY</b> (quota 2, IMMEDIATE, resetMonth 1, carryoverMax 0):
    ///   closed boundary ferieår = 2025 (calendar), IMMEDIATE ⇒ earnedAtBoundary = full quota = 2;
    ///   raw = 2 − 0 = 2; expiring = max(0, 2 − 0) = <b>2</b>.</description></item>
    /// </list>
    /// </summary>
    [Fact]
    public async Task Expiring_Cap0Type_EmitsBeyondCapRemainder_PerD9Amended()
    {
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC", "OK24");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, Emp001OrgId, "AC", "OK24");

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, Emp001OrgId));
        var body = await GetYearOverviewAsync(client, employeeId, 2025);

        // SPECIAL_HOLIDAY (carryoverMax = 0, MONTHLY_ACCRUAL): the full boundary remainder expires
        // (converts to the 2½% godtgørelse). raw = 5 > cap 0 ⇒ expiring = 5 EXACTLY.
        var shExpiring = GetCategory(body, "SPECIAL_HOLIDAY")
            .GetProperty("expiring").GetDecimal();
        // S80 / TASK-8001 (D11): SPECIAL_HOLIDAY's closed accrual year for selected-year 2025 is 2023
        // (calendar accrual, boundary 30 Apr 2025). The expiring VALUE is unchanged (5) because
        // EarnedToDate counts at most 12 months — the geometry change moves the dates, not the value.
        var expectedSh = ExpectedExpiring(
            entitlementType: "SPECIAL_HOLIDAY",
            annualQuota: 5m, closedFerieaarStart: new DateOnly(2023, 1, 1), employmentStart: null,
            boundaryDate: new DateOnly(2025, 4, 30),
            carryoverIn: 0m, used: 0m, planned: 0m, carryoverMax: 0m);
        Assert.Equal(5m, expectedSh);            // sanity: full quota expires past the 0 cap
        Assert.Equal(expectedSh, shExpiring);    // endpoint reports the full beyond-cap remainder

        // CARE_DAY (carryoverMax = 0, IMMEDIATE, calendar year): full quota earned up-front;
        // raw = 2 > cap 0 ⇒ expiring = 2 EXACTLY. (IMMEDIATE earns the full quota at the boundary,
        // identical to EarnedToDate over a full calendar ferieår, so the helper is exact here too.)
        var careDayExpiring = GetCategory(body, "CARE_DAY")
            .GetProperty("expiring").GetDecimal();
        var expectedCare = ExpectedExpiring(
            entitlementType: "CARE_DAY",
            annualQuota: 2m, closedFerieaarStart: new DateOnly(2025, 1, 1), employmentStart: null,
            boundaryDate: new DateOnly(2025, 12, 31),
            carryoverIn: 0m, used: 0m, planned: 0m, carryoverMax: 0m);
        Assert.Equal(2m, expectedCare);          // sanity: full quota expires past the 0 cap
        Assert.Equal(expectedCare, careDayExpiring);
    }

    /// <summary>
    /// <b>Disposition formula — BELOW-cap branch ⇒ expiring = 0 (boundary-zero pin).</b>
    /// VACATION is the only type with a non-zero <c>carryoverMax</c> (5m,
    /// DefaultEntitlementConfigs.cs:74), so it is the only type whose disposition can take EITHER
    /// branch (raw ≤ cap ⇒ 0; raw &gt; cap ⇒ positive). Here we drive the <c>raw</c> operand BELOW
    /// the cap by seeding the CLOSED boundary ferieår's <c>entitlement_balances</c> row with a large
    /// <c>used</c>: nothing leaves the balance, so NOTHING expires.
    /// <list type="bullet">
    ///   <item><description>Selected year = 2025 ⇒ closed boundary ferieår = 2024
    ///   (Sep 2024 – Aug 2025); the handler reads the <c>entitlement_year = 2024</c> balance row
    ///   (<c>closedEntYear = year-1</c> for ResetMonth-9 types).</description></item>
    ///   <item><description><c>earnedAtBoundary</c> at 2025-08-31 = full 12 months = 25 (real
    ///   AccrualMath).</description></item>
    ///   <item><description>seed used = 22, planned = 0, carryoverIn = 0 ⇒ raw = 25 − 22 = 3 ≤ 5 ⇒
    ///   expiring = max(0, 3 − 5) = <b>0</b> (the old capped-transferable was 3; the complement is
    ///   0).</description></item>
    /// </list>
    /// Asserts the exact below-cap disposition (0) — the boundary-zero half of the two-branch pin.
    /// The closed-ferieår year-key is the highest-risk wiring in the endpoint — seeding the SAME
    /// (employee, type, year-1) row the handler reads pins it.
    /// </summary>
    [Fact]
    public async Task Expiring_BelowCap_IsZero()
    {
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC", "OK24");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, Emp001OrgId, "AC", "OK24");

        // Closed boundary ferieår for selected year 2025 = ferieår 2024 → entitlement_year 2024.
        // used = 22 drives raw (25 − 22 = 3) below the carryoverMax of 5 ⇒ nothing expires.
        await SeedEntitlementBalanceAsync(
            employeeId, "VACATION", entitlementYear: 2024, used: 22m, planned: 0m, carryoverIn: 0m);

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, Emp001OrgId));
        var body = await GetYearOverviewAsync(client, employeeId, 2025);

        var expiring = GetCategory(body, "VACATION").GetProperty("expiring").GetDecimal();

        // earnedAtBoundary via the REAL AccrualMath at the closed ferieår 2024 boundary (2025-08-31);
        // carryoverMax = 5. raw = 25 − 22 = 3 ≤ 5 ⇒ expiring = max(0, 3 − 5) = 0.
        var expected = ExpectedExpiring(
            entitlementType: "VACATION",
            annualQuota: 25m, closedFerieaarStart: new DateOnly(2024, 9, 1), employmentStart: null,
            boundaryDate: new DateOnly(2025, 8, 31),
            carryoverIn: 0m, used: 22m, planned: 0m, carryoverMax: 5m);
        Assert.Equal(0m, expected);          // sanity: raw under the cap ⇒ nothing expires
        Assert.Equal(expected, expiring);    // endpoint reports 0 for the below-cap case
    }

    /// <summary>
    /// <b>Disposition formula — ABOVE-cap branch pinned with the EXACT non-trivial expiring value.</b>
    /// Same closed-ferieår wiring as the below-cap test, but operands push <c>raw</c> ABOVE the cap
    /// so a positive remainder expires: seed used = planned = carryoverIn = 0 ⇒
    /// raw = earnedAtBoundary(25) &gt; 5 ⇒ expiring = max(0, 25 − 5) = <b>20</b>. This is the
    /// VACATION identity max(0, raw − cap) ≡ max(0, 20 − used) = the Feriefonden-lost figure
    /// (25 − used − 5 = 20 − used = 20 here). Asserts the exact above-cap value (NOT just &gt;= 0).
    /// Together with the below-cap test, BOTH branches of the disposition are pinned to exact
    /// expected values (Step-5a BLOCKER 2; the positive-expiring discriminating pin).
    /// </summary>
    [Fact]
    public async Task Expiring_AboveCap_EqualsRemainderBeyondCap()
    {
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC", "OK24");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, Emp001OrgId, "AC", "OK24");

        // Seed the closed ferieår 2024 row with all-zero operands so raw = earnedAtBoundary (25),
        // which exceeds the carryoverMax of 5 by 20. (A seed is written so the above-cap case is
        // explicit and does not depend on the no-row default also yielding zeros.)
        await SeedEntitlementBalanceAsync(
            employeeId, "VACATION", entitlementYear: 2024, used: 0m, planned: 0m, carryoverIn: 0m);

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, Emp001OrgId));
        var body = await GetYearOverviewAsync(client, employeeId, 2025);

        var expiring = GetCategory(body, "VACATION").GetProperty("expiring").GetDecimal();

        // raw = 25 > cap 5 ⇒ expiring = max(0, 25 − 5) = 20 (the Feriefonden-lost figure).
        var expected = ExpectedExpiring(
            entitlementType: "VACATION",
            annualQuota: 25m, closedFerieaarStart: new DateOnly(2024, 9, 1), employmentStart: null,
            boundaryDate: new DateOnly(2025, 8, 31),
            carryoverIn: 0m, used: 0m, planned: 0m, carryoverMax: 5m);
        Assert.Equal(20m, expected);         // sanity: 25 − 5 = 20 expires beyond the cap
        Assert.Equal(expected, expiring);    // endpoint reports the exact beyond-cap remainder
    }

    /// <summary>
    /// <b>Mid-ferieår-hire VACATION expiring</b> (S80 / TASK-8001). Hired 1 January 2025 in ferieår 2024
    /// (Sep 2024 – Aug 2025): January to August are eight whole months, 8 × 2.08 = 16.64;
    /// expiring = 16.64 − cap 5 = <b>11.64</b>. The method counts only the twelve months from the
    /// ferieår start, so a later as-of (the §21 boundary, 31 December) reads the same 16.64; this row
    /// does not separate the two dates.
    ///
    /// <para>Red conditions: today's code counts quota × months ÷ 12: "Expected: 11.64, Actual: 11.67".</para>
    /// </summary>
    [Fact]
    public async Task Expiring_MidFerieaarHireVacation_CountsFromTheHire_11Point64()
    {
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC", "OK24");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, Emp001OrgId, "AC", "OK24");

        // Mid-ferieår hire: 1 Jan 2025 falls INSIDE ferieår 2024 (Sep 2024 – Aug 2025) ⇒ 8 whole
        // months earned by the 31-Aug-2025 accrual end.
        await SetEmploymentStartDateAsync(employeeId, new DateOnly(2025, 1, 1));

        // Closed boundary ferieår for selected year 2025 = ferieår 2024 → entitlement_year 2024.
        // All-zero operands so raw = earnedAtBoundary; carryoverMax = 5 (the VACATION config).
        await SeedEntitlementBalanceAsync(
            employeeId, "VACATION", entitlementYear: 2024, used: 0m, planned: 0m, carryoverIn: 0m);

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, Emp001OrgId));
        var body = await GetYearOverviewAsync(client, employeeId, 2025);

        var expiring = GetCategory(body, "VACATION").GetProperty("expiring").GetDecimal();

        // 8 × 2.08 = 16.64, less the carryover cap 5.
        Assert.Equal(11.64m, expiring);
    }

    /// <summary>
    /// "Expiring" for særlige feriedage with a part month (S156, QUAL-308). Selected year 2025 closes
    /// earning year 2023 (its taking window ends 30 April 2025). Hired 15 June 2023: June 16 of 30 days,
    /// 0.42 × 16 / 30 = 0.224; July to December 6 × 0.42 = 2.52; together 2.744, rounded <b>2.74</b>.
    /// Nothing is carried over (cap 0) and nothing is used, so all of it expires.
    ///
    /// <para>GUARD. Mutation: pass VACATION as the type at the call, which gives 0.07 × 16 × 5/25 = 0.224
    /// plus 6 × 2.08 × 5/25 = 2.496, rounded 2.72.</para>
    /// </summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public async Task Expiring_SpecialHolidayWithAPartMonth_Is2Point74()
    {
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC", "OK24");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, Emp001OrgId, "AC", "OK24");
        await SetEmploymentStartDateAsync(employeeId, new DateOnly(2023, 6, 15));

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, Emp001OrgId));
        var body = await GetYearOverviewAsync(client, employeeId, 2025);

        Assert.Equal(2.74m, GetCategory(body, "SPECIAL_HOLIDAY").GetProperty("expiring").GetDecimal());
    }

    /// <summary>
    /// <b>S80 / TASK-8001 (BLOCKER 2) — the SPECIAL_HOLIDAY saldo subtracts afholdt keyed to the
    /// RESOLVED accrual year (its taking window), NOT a raw date range anchored at the accrual
    /// start.</b>
    ///
    /// <para>A single SPECIAL_HOLIDAY booking on 4 Mar 2025 belongs to accrual year 2023 (Jan–Apr T →
    /// accrual T−2; its taking window is 1 May 2024 – 30 Apr 2025). The year-overview saldo matrix for
    /// the selected year 2025 renders DIFFERENT accrual years in different months (the taking-window
    /// mapping): the Nov-2025 slot is accrual year 2024 (May–Dec T → T−1), the Mar-2025 slot is accrual
    /// year 2023 (Jan–Apr T → T−2). So the SAME response pins both halves:</para>
    /// <list type="bullet">
    ///   <item><description><b>Nov 2025 (accrual 2024):</b> the Mar-2025 booking must NOT reduce it
    ///   (it is a 2023 booking). Post-fix afholdt window = [TakingStart 1 May 2025, 30 Nov 2025] EXCLUDES
    ///   4 Mar 2025 ⇒ saldo = earned 5 − 0 = <b>5</b>. PRE-FIX the window was [AccrualStart 1 Jan 2024,
    ///   30 Nov 2025], which WRONGLY includes 4 Mar 2025 ⇒ saldo = 5 − 1 = <b>4</b> (the split-brain).
    ///   This slot is the discriminator: RED (4) on commit 2ddd6b5, GREEN (5) on the fix.</description></item>
    ///   <item><description><b>Mar 2025 (accrual 2023):</b> the Mar-2025 booking DOES reduce it. Post-fix
    ///   window = [TakingStart 1 May 2024, 31 Mar 2025] INCLUDES 4 Mar 2025 ⇒ saldo = 5 − 1 = <b>4</b>.
    ///   (This holds pre- and post-fix; it pins that the booking is correctly attributed to 2023.)</description></item>
    /// </list>
    /// <para>No SPECIAL_HOLIDAY balance row is seeded ⇒ carryoverIn = 0; quota 5, carryoverMax 0
    /// (the DefaultEntitlementConfigs SPECIAL_HOLIDAY config). The booking is recorded as 1,0 feriedage
    /// (a full-timer 7,4h day, ADR-032 D1 norm-based).</para>
    /// </summary>
    [Fact]
    public async Task SpecialHolidaySaldo_BookingKeyedToResolvedAccrualYear_NotRawDateRange()
    {
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC", "OK24");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, Emp001OrgId, "AC", "OK24");

        // One SPECIAL_HOLIDAY booking on 4 Mar 2025 ⇒ accrual year 2023 (Jan–Apr 2025 → T−2),
        // taking window 1 May 2024 – 30 Apr 2025. The absence_type SPECIAL_HOLIDAY_ALLOWANCE maps to
        // entitlement type SPECIAL_HOLIDAY (EntitlementMapping). 7,4h ⇒ 1,0 feriedage (full-timer day).
        await SeedAbsenceProjectionRowAsync(
            employeeId, new DateOnly(2025, 3, 4), "SPECIAL_HOLIDAY_ALLOWANCE", hours: 7.4m, feriedage: 1.0m);

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, Emp001OrgId));
        var body = await GetYearOverviewAsync(client, employeeId, 2025);

        var saldo = GetCategory(body, "SPECIAL_HOLIDAY")
            .GetProperty("saldo").EnumerateArray().ToList();

        // index 10 = November 2025 ⇒ accrual year 2024. The Mar-2025 (accrual-2023) booking must NOT
        // reduce it. Post-fix: 5. Pre-fix split-brain: 4 (the date-range subtraction double-counts it).
        Assert.Equal(5m, saldo[10].GetDecimal());

        // index 2 = March 2025 ⇒ accrual year 2023. The Mar-2025 booking DOES reduce it ⇒ 5 − 1 = 4.
        Assert.Equal(4m, saldo[2].GetDecimal());
    }

    // ════════════════════════════════════════════════════════════════════════
    // 7b. S81 / TASK-8102 (R2) — YearOverview per-month reset_month re-derivation
    //     (the Step-7a BLOCKER fix). YearOverview must derive each month's consumed
    //     entitlement year from the OPERATION-DATE key's reset_month — matching the
    //     three R2-corrected consumers (Skema validation, /summary, /series) — NOT a
    //     single today/live-key reset_month. RED on the pre-fix single-resetMonth code.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>RED on the pre-S81-fix code (the single today-key <c>resetMonth = liveConfig.ResetMonth</c>
    /// fed to <see cref="EntitlementPeriodResolver.Resolve"/> for ALL 12 months).</b>
    ///
    /// <para>A history-changed CARE_DAY employee whose <c>reset_month</c> DIVERGES across OK versions:
    /// live OK26 (CARE_DAY OK26 <c>reset_month</c> = 1, seed) while the OK24 CARE_DAY <c>reset_month</c>
    /// is mutated to 7 (reachable — CARE_DAY's <c>reset_month</c> is unconstrained across OK versions;
    /// only VACATION is schema-pinned to 9). Viewing calendar year 2026: the early months
    /// (Jan–Mar, monthEnd ≤ 2026-03-31) resolve operation-date OK24 (<c>reset_month</c> 7), while
    /// Apr–Dec resolve OK26 (<c>reset_month</c> 1). For March 2026 (monthEnd 2026-03-31) the two keys
    /// disagree on the consumed entitlement year:</para>
    /// <list type="bullet">
    ///   <item><description><b>POST-fix (R2 op-date key OK24 ⇒ reset_month 7):</b> March (3) &lt; 7 ⇒
    ///   entitlement year <b>2025</b>, accrual start 2025-07-01. saldo reads the
    ///   <c>entitlement_year = 2025</c> balance row.</description></item>
    ///   <item><description><b>PRE-fix (today-key liveConfig OK26 ⇒ reset_month 1):</b> March (3) ≥ 1 ⇒
    ///   entitlement year <b>2026</b>. saldo reads the <c>entitlement_year = 2026</c> row.</description></item>
    /// </list>
    /// <para>CARE_DAY is IMMEDIATE (full quota 2 earned up-front, independent of which year-start the
    /// dated config read anchors at, so <c>earned</c> = 2 in both branches), so the discriminator is
    /// WHICH <c>entitlement_year</c> row supplies <c>carryoverIn</c>. We seed a CARE_DAY balance row at
    /// the op-date-key year 2025 with a distinctive <c>carryover_in = 3</c> and NO row at 2026 (⇒ 0):</para>
    /// <list type="bullet">
    ///   <item><description><b>POST-fix:</b> March saldo = earned(2) + carryoverIn(3, from the 2025 row)
    ///   − afholdt(0) = <b>5</b>.</description></item>
    ///   <item><description><b>PRE-fix (RED):</b> March saldo = earned(2) + carryoverIn(0, no 2026 row)
    ///   − afholdt(0) = <b>2</b>.</description></item>
    /// </list>
    /// <para>5 ≠ 2 ⇒ this test FAILS (observed 2) on the pre-fix single-resetMonth code and PASSES (5)
    /// on the per-month op-date re-derivation — pinning that YearOverview keys each month to the SAME
    /// entitlement year the balance / <c>/summary</c> / validation use (closing the split-brain). The
    /// COMMON no-divergence employee (op-date key reset_month == today-key) is byte-identical and is
    /// already covered by every existing test in this suite (all single-OK / single-agreement).</para>
    /// </summary>
    [Fact]
    public async Task PerMonthResetMonth_DerivedFromOperationDateKey_NotTodayKey()
    {
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC", "OK26");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, Emp001OrgId, "AC", "OK24");
        // Live OK26 (the today key, 2026-06-15): CARE_DAY OK26 reset_month stays the seed value 1.
        await SetUserOkVersionAsync(employeeId, "OK26");
        // Mutate the open CARE_DAY OK24 (operation-date key for early 2026) reset_month to 7 — the
        // divergence. CARE_DAY reset_month is unconstrained across OK versions (only VACATION is
        // schema-pinned to 9), so this is a reachable production state after an OK change.
        await SetOpenEntitlementResetMonthAsync("CARE_DAY", "AC", "OK24", 7);

        // Seed the CARE_DAY balance at the OPERATION-DATE-key year (2025) with a distinctive
        // carryover_in. No row at 2026 ⇒ the pre-fix today-key (reset_month 1) derivation reads 0.
        await SeedEntitlementBalanceAsync(
            employeeId, "CARE_DAY", entitlementYear: 2025, used: 0m, planned: 0m, carryoverIn: 3m);

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, Emp001OrgId));
        var body = await GetYearOverviewAsync(client, employeeId, 2026);

        var careDay = GetCategory(body, "CARE_DAY");
        var marchSaldo = careDay.GetProperty("saldo").EnumerateArray().ToList()[2].GetDecimal();

        // POST-fix: March keys to entitlement_year 2025 (op-date OK24 reset_month 7 ⇒ 2025) ⇒
        // earned(2, IMMEDIATE full quota) + carryoverIn(3, the 2025 row) − afholdt(0) = 5.
        // PRE-fix (RED): March keys to 2026 (today OK26 reset_month 1) ⇒ 2 + 0 − 0 = 2.
        Assert.Equal(5m, marchSaldo);

        // Cross-check the OTHER half of the divergence: a LATE month (Nov 2026, monthEnd 2026-11-30 ⇒
        // op-date OK26 reset_month 1) keys to entitlement_year 2026 (no row ⇒ carryoverIn 0), so its
        // saldo is the bare immediate quota 2 — proving the per-month derivation flips at the OK
        // boundary (Jan–Mar → OK24/7 → 2025; Apr–Dec → OK26/1 → 2026), not a single fixed key.
        var novSaldo = careDay.GetProperty("saldo").EnumerateArray().ToList()[10].GetDecimal();
        Assert.Equal(2m, novSaldo);

        // Closed-year EXPIRING keying (Step-7a cycle-2 BLOCKER residual fix): the disposition
        // projection's closed entitlement-year must ALSO derive from the op-date key, not the
        // today/live key. Jan-1-2026 ⇒ OK24 / reset_month 7 ⇒ the ferieår closing in 2026 is 2025
        // (boundary 30 Jun 2026). CARE_DAY is IMMEDIATE (earnedAtBoundary = quota 2), carryoverMax 0,
        // and the 2025 closed balance carries carryoverIn 3 ⇒ expiring = max(0, 2 + 3 − 0 − 0 − 0) = 5.
        // PRE-fix (today OK26 / reset_month 1 ⇒ closed year 2026, no balance row): max(0, 2 + 0) = 2.
        // So 5 ≠ 2 ⇒ this assertion is RED on the pre-fix closed-year code (which still branched on the
        // today-key resetMonth), pinning the closed-year disposition to the same op-date-key year the
        // per-month saldo + the balance use.
        var careDayExpiring = careDay.GetProperty("expiring").GetDecimal();
        Assert.Equal(5m, careDayExpiring);
    }

    /// <summary>
    /// <b>boundaryMonth = 12 for ALL categories (OQ-1 RESOLVED).</b>
    /// The disposition (expiring-beyond-cap) display anchor is December for every category per the
    /// owner-ratified resolution of OQ-1 (31 Dec per Ferielov §21 stk.2; display only, computation
    /// still at the type's model boundary).
    /// </summary>
    [Fact]
    public async Task Expiring_BoundaryMonthIsTwelveForAllCategories()
    {
        var client = MakeFixedTodayClient(EmployeeBearerToken(Emp001, Emp001OrgId));
        var body = await GetYearOverviewAsync(client, Emp001, 2025);

        foreach (var cat in body.GetProperty("categories").EnumerateArray())
        {
            var type = cat.GetProperty("type").GetString();
            var boundaryMonth = cat.GetProperty("boundaryMonth").GetInt32();
            Assert.Equal(12, boundaryMonth); // OQ-1 resolved: December for ALL types
        }
    }

    /// <summary>
    /// <b>Disposition computed at the MODEL BOUNDARY (not December) — assertion via a
    /// post-August absence.</b>
    /// Seeds a VACATION absence in September 2025 (ferieår Y = 2025, which starts Sep 2025).
    /// The CLOSED boundary ferieår for year 2025 is ferieår Y−1 = 2024 (Sep 2024 – Aug 2025).
    /// The Sep 2025 absence belongs to ferieår 2025 (NOT ferieår 2024), so it does NOT change
    /// the expiring value for year 2025 (which uses the closed ferieår 2024 balances). However,
    /// it DOES appear in the Dec 2025 saldo (ferieår 2025, Sep–Dec portion). This discriminates
    /// compute-at-model-boundary from compute-at-December (Step-0b cycle-2 Reviewer confirmation).
    /// </summary>
    [Fact]
    public async Task Expiring_ComputedAtModelBoundary_NotDecember_PostAugustAbsenceDoesNotChangeExpiring()
    {
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC", "OK24");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, Emp001OrgId, "AC", "OK24");

        // Absence in Sep 2025 → belongs to ferieår 2025 (starts Sep 2025).
        // The closed boundary ferieår for year=2025 is ferieår 2024 (Sep 2024 – Aug 2025).
        await SeedAbsenceProjectionRowAsync(
            employeeId, new DateOnly(2025, 9, 10), "VACATION", hours: 7.4m); // 1 day, past

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, Emp001OrgId));
        var body = await GetYearOverviewAsync(client, employeeId, 2025);

        var vacation = GetCategory(body, "VACATION");

        // Expiring uses the CLOSED ferieår 2024 balances (Sep 2024 – Aug 2025).
        // The Sep 2025 absence is in ferieår 2025, so closedUsed/closedPlanned = 0.
        // expiring = max(0, (earnedAtBoundary + 0 − 0 − 0) − carryoverMax).
        // earnedAtBoundary at 2025-08-31 (31 Aug of selected year for resetMonth-9):
        //   = EarnedToDate(VACATION, 25, 2024-09-01, null, 2025-08-31, null) = 25 (full 12 months).
        // expiring = max(0, 25 − carryoverMax). Exact value depends on carryoverMax from config;
        // the key assertion is that it is NOT affected by the Sep 2025 absence.
        var expiring = vacation.GetProperty("expiring").GetDecimal();

        // Dec saldo (index 11): ferieår 2025 (Sep 2025–Aug 2026). Sep absence IS counted.
        // saldo[11] at Dec-end = earned(12 months of ferieår 2025) + carryoverIn(0) −
        //   cumulativeAfholdt(type in ferieår 2025 through Dec) = earned − 1.
        var decSaldo = vacation.GetProperty("saldo").EnumerateArray().ToList()[11].GetDecimal();
        var earnedFerieaar2025Dec = AccrualMath.EarnedToDate(
            "VACATION", 25m, new DateOnly(2025, 9, 1), null, new DateOnly(2025, 12, 31), employmentEnd: null);
        // cumAfholdt through Dec-end for ferieår 2025 = 1 (Sep absence).
        var expectedDecSaldo = ExpectedMonthlyAccrualSaldo(
            entitlementType: "VACATION",
            annualQuota: 25m, ferieaarStart: new DateOnly(2025, 9, 1), employmentStart: null,
            monthEnd: new DateOnly(2025, 12, 31), carryoverIn: 0m, cumulativeAfholdt: 1.0m);
        Assert.Equal(expectedDecSaldo, decSaldo);

        // The Sep 2025 absence does NOT change the expiring value (which uses the CLOSED ferieår
        // 2024 balances). No closed-ferieår-2024 balance row is seeded here ⇒ closedUsed =
        // closedPlanned = closedCarryoverIn = 0, and earnedAtBoundary(2025-08-31, ferieår 2024) =
        // 25 (full 12 months). raw = 25 > carryoverMax 5 ⇒ expiring = max(0, 25 − 5) = 20 EXACTLY.
        // Asserting the exact value (not >= 0) is what proves compute-at-model-boundary: a Sep-2025
        // (ferieår 2025) absence cannot perturb a value sourced entirely from ferieår 2024.
        var expectedExpiring = ExpectedExpiring(
            entitlementType: "VACATION",
            annualQuota: 25m, closedFerieaarStart: new DateOnly(2024, 9, 1), employmentStart: null,
            boundaryDate: new DateOnly(2025, 8, 31),
            carryoverIn: 0m, used: 0m, planned: 0m, carryoverMax: 5m);
        Assert.Equal(20m, expectedExpiring); // sanity: 25 − 5 = 20 expires beyond the cap
        Assert.Equal(expectedExpiring, expiring);

        // And the Dec saldo (ferieår 2025) DID drop because of the same Sep absence — the two
        // ferieår are independent (straddle), confirming the discrimination.
        Assert.True(decSaldo < earnedFerieaar2025Dec,
            $"decSaldo {decSaldo} should be less than earnedFerieaar2025Dec {earnedFerieaar2025Dec} because of the Sep 2025 absence");
    }

    // ════════════════════════════════════════════════════════════════════════
    // 8. OK-version straddle — 2026-04-01 OK24→OK26 cutover.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// A request for year 2026 spans the 2026-04-01 OK24→OK26 cutover. DailyNormCalculator calls
    /// <c>OkVersionResolver.ResolveVersion(day)</c> PER DAY (DailyNormCalculator.cs:103), so days
    /// before April resolve OK24 and days from April resolve OK26.
    ///
    /// <para><b>Discrimination route (Step-5a BLOCKER 3): LOCAL org-scoped config override
    /// (ADR-017), NOT a global DB seed.</b> CentralAgreementConfigs defines AC/OK24 and AC/OK26 as
    /// value-IDENTICAL (WeeklyNormHours 37.0 both sides), and the global <c>entitlement_configs</c>
    /// / <c>agreement_configs</c> rows are keyed by (agreement_code, ok_version) ONLY — seeding a
    /// different AC/OK26 row there would contaminate every other test (the S64 shared-DB-row
    /// lesson). Instead we attach TWO <c>local_agreement_profiles</c> rows to a DEDICATED org node
    /// (<c>STY_OKDISC</c>, used by no other test) that this test's employee alone belongs to — one
    /// for OK24 (weekly_norm 30) and one for OK26 (weekly_norm 35). <c>ConfigResolutionService</c>
    /// overlays the org+agreement+ok-keyed profile (LocalAgreementProfileRepository.cs:68-86), so
    /// the per-weekday norm DIFFERS across the cutover and we can assert DIFFERENT EXACT values on
    /// each side. If the endpoint resolved OK once for the whole year (instead of per day), both
    /// months would pick the same profile and the per-weekday rate would be identical — the
    /// distinct-rate assertion below would fail.</para>
    ///
    /// <para>Also asserts that the VACATION entitlement-config reads anchor at the entitlement-year
    /// START, not today's OK (the saldo/expiring values below).</para>
    ///
    /// <para>S150 R-D64 re-pin (ADR-043 D1): each month sums its working days, a weekday søgnehelligdag counting 0, so
    /// January 2026 reads 21 x 6.00 = <b>126.00</b> (Nytårsdag, Thursday 1 January) and May 2026 19 x 7.00 = <b>133.00</b>
    /// (Thursday 14 and Monday 25 May). Red conditions: F on master <c>800dbf99</c>, which counted every weekday (132.00 and
    /// 147.00).</para>
    /// </summary>
    [Fact]
    public async Task OkVersionStraddle_2026Cutover_NormHoursPerSideCorrect_EntitlementConfigAnchorsAtYearStart()
    {
        // Dedicated org node — referenced by NO other test, so the local profiles below cannot
        // contaminate any other employee's config resolution.
        const string okDiscOrgId = "STY_OKDISC";
        const decimal ok24WeeklyNorm = 30.00m; // OK24-side local override
        const decimal ok26WeeklyNorm = 35.00m; // OK26-side local override (distinct from OK24)

        // Fresh full-time employee whose primary_org_id is the dedicated org (DailyNormCalculator
        // resolves config for profile.OrgId == users.primary_org_id, EmploymentProfileResolver.cs:151/180).
        var employeeId = await CreateEmployeeAsync(okDiscOrgId, "AC", "OK24");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, okDiscOrgId, "AC", "OK24");

        // Two org-scoped local agreement profiles, one per OK version, with DISTINCT weekly norms.
        // Partial-unique index is (org_id, agreement_code, ok_version) WHERE effective_to IS NULL
        // (init.sql:741-743) → OK24 + OK26 are distinct open rows, both allowed.
        await SeedLocalAgreementProfileAsync(okDiscOrgId, "AC", "OK24", ok24WeeklyNorm);
        await SeedLocalAgreementProfileAsync(okDiscOrgId, "AC", "OK26", ok26WeeklyNorm);

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, okDiscOrgId));
        var body = await GetYearOverviewAsync(client, employeeId, 2026);

        var months = body.GetProperty("months").EnumerateArray().ToList();

        // Per-weekday norm = Round(weeklyNorm × fraction(1.0) / 5, 2) (DailyNormCalculator.cs:121).
        var ok24DailyNorm = Math.Round(ok24WeeklyNorm * 1.0m / 5m, 2); // 30/5 = 6.00
        var ok26DailyNorm = Math.Round(ok26WeeklyNorm * 1.0m / 5m, 2); // 35/5 = 7.00
        Assert.NotEqual(ok24DailyNorm, ok26DailyNorm); // sanity: the two sides are genuinely distinct

        // S150 R-D64 (ADR-043 D1): a weekday søgnehelligdag counts 0, so each month sums its WORKING days (was: every
        // weekday). January 2026 has 22 weekdays less Nytårsdag (Thursday 1 January) = 21; May 2026 has 21 weekdays less
        // Kristi himmelfartsdag (Thursday 14 May) and 2. pinsedag (Monday 25 May) = 19.
        const int janWorkingDays = 21;
        const int mayWorkingDays = 19;

        // January 2026 (index 0): every day < 2026-04-01 → OK24 → 6.00/working day.
        var janMonth = months[0];
        Assert.Equal(1, janMonth.GetProperty("month").GetInt32());
        var janNorm = janMonth.GetProperty("normHours").GetDecimal();
        Assert.Equal(126.00m, janNorm); // OK24-side EXACT value: 21 x 6.00 (S150 R-D64; was 22 x 6.00)

        // May 2026 (index 4): every day ≥ 2026-04-01 → OK26 → 7.00/working day.
        var mayMonth = months[4];
        Assert.Equal(5, mayMonth.GetProperty("month").GetInt32());
        var mayNorm = mayMonth.GetProperty("normHours").GetDecimal();
        Assert.Equal(133.00m, mayNorm); // OK26-side EXACT value: 19 x 7.00 (S150 R-D64; was 21 x 7.00)

        // The discriminating cross-check: the two sides resolved DIFFERENT per-day rates
        // (6.00 vs 7.00). Normalize out the differing working-day counts to compare the rates directly.
        var janPerWeekday = janNorm / janWorkingDays; // S150 R-D64: per working day (was per weekday)
        var mayPerWeekday = mayNorm / mayWorkingDays;
        Assert.Equal(ok24DailyNorm, janPerWeekday);
        Assert.Equal(ok26DailyNorm, mayPerWeekday);
        Assert.NotEqual(janPerWeekday, mayPerWeekday); // per-day OK resolution genuinely discriminated

        // ── Entitlement-config anchoring (unchanged behavior, now asserted on exact values) ──
        // VACATION ferieår for Jan–Aug 2026 = ferieår 2025 (start 2025-09-01 → OkVersion OK24).
        // No absences, no carryover, full-time. Jan saldo = EarnedToDate at 2026-01-31 for ferieår
        // 2025 (5 months: Sep,Oct,Nov,Dec,Jan), via the REAL AccrualMath (wiring only).
        var vacation = GetCategory(body, "VACATION");
        var janSaldo = vacation.GetProperty("saldo").EnumerateArray().ToList()[0].GetDecimal();
        var expectedJanSaldo = ExpectedMonthlyAccrualSaldo(
            entitlementType: "VACATION",
            annualQuota: 25m, ferieaarStart: new DateOnly(2025, 9, 1), employmentStart: null,
            monthEnd: new DateOnly(2026, 1, 31), carryoverIn: 0m, cumulativeAfholdt: 0m);
        Assert.Equal(expectedJanSaldo, janSaldo);

        // expiring: closed boundary ferieår = 2024 (start 2024-09-01 → OK24), boundary 2025-08-31.
        // No closed-ferieår-2024 balance row seeded ⇒ all-zero operands ⇒ raw = 25 > carryoverMax 5
        // ⇒ expiring = max(0, 25 − 5) = 20 EXACTLY. carryoverMax is read from the OK24-era config
        // (Step-0b cycle-2 Reviewer NOTE: anchored at the closed ferieår start, NOT today's OK26).
        var vacExpiring = vacation.GetProperty("expiring").GetDecimal();
        var expectedExpiring = ExpectedExpiring(
            entitlementType: "VACATION",
            annualQuota: 25m, closedFerieaarStart: new DateOnly(2024, 9, 1), employmentStart: null,
            boundaryDate: new DateOnly(2025, 8, 31),
            carryoverIn: 0m, used: 0m, planned: 0m, carryoverMax: 5m);
        Assert.Equal(20m, expectedExpiring);
        Assert.Equal(expectedExpiring, vacExpiring);

        // HONEST GAP (Step-5a BLOCKER 3): the expiring carryoverMax is sourced from the GLOBAL
        // entitlement_configs row (keyed by agreement_code + ok_version only — NOT org-scoped), and
        // AC/OK24 vs AC/OK26 are value-identical placeholders (both carryoverMax = 5,
        // DefaultEntitlementConfigs.cs:74). The local-profile override above only steers
        // weekly_norm_hours, NOT entitlement quotas/carryoverMax. So this test pins the
        // year-start-anchored carryoverMax VALUE (5) but cannot make it OK24-vs-OK26-DISCRIMINATING
        // without contaminating the global config — that sub-claim is a documented limitation,
        // reported to the Orchestrator. The per-day NORM discrimination above IS exact and real.
    }

    // ════════════════════════════════════════════════════════════════════════
    // 9. Future months — diff null; planned absence appears in afholdt.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// For months AFTER today (2026-06-15), <c>diff</c> is <c>null</c>. A planned future
    /// absence seeded for August 2026 appears in <c>afholdt[7]</c> (August, index 7).
    /// </summary>
    [Fact]
    public async Task FutureMonths_DiffIsNull_PlannedAbsenceAppearsInAfholdt()
    {
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC", "OK24");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, Emp001OrgId, "AC", "OK24");

        // Future absence in August 2026 (date > 2026-06-15, NOT in the current month June).
        await SeedAbsenceProjectionRowAsync(
            employeeId, new DateOnly(2026, 8, 10), "VACATION", hours: 7.4m);

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, Emp001OrgId));
        var body = await GetYearOverviewAsync(client, employeeId, 2026);

        var months = body.GetProperty("months").EnumerateArray().ToList();

        // July 2026 (index 6): future month → diff must be null.
        var julMonth = months[6];
        Assert.Equal(7, julMonth.GetProperty("month").GetInt32());
        Assert.Equal(JsonValueKind.Null, julMonth.GetProperty("diff").ValueKind);

        // August 2026 (index 7): future month → diff null; afholdt has 1 day-equivalent.
        var augMonth = months[7];
        Assert.Equal(8, augMonth.GetProperty("month").GetInt32());
        Assert.Equal(JsonValueKind.Null, augMonth.GetProperty("diff").ValueKind);

        // The planned VACATION absence for August shows in afholdt.
        var vacation = GetCategory(body, "VACATION");
        var augAfholdt = vacation.GetProperty("afholdt").EnumerateArray().ToList()[7].GetDecimal(); // index 7 = Aug
        Assert.Equal(1.0m, augAfholdt);
    }

    // ════════════════════════════════════════════════════════════════════════
    // 10. ANNUAL_ACTIVITY — academic profile → normHours every month, as pay counts them.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// S150 R-D64 re-pin (W2d-2; ADR-043 D1 and provisional item 4; RQ-d), kind <b>F</b>. An employee whose resolved
    /// employment profile resolves to <c>NormModel.ANNUAL_ACTIVITY</c> (academic) gets a <c>normHours</c> on every
    /// month of the 2025 year-overview: the one month-norm function every norm model reads, from the configuration's own
    /// weekly hours (<c>AC_RESEARCH/OK24</c> seeds 37.0, so 37 x 1.0 / 5 = 7.40 a working day), 0 on a weekday
    /// søgnehelligdag. Before W2d an academic day had no norm and every month served null.
    /// <c>ConfigResolutionService.ResolveAsync</c> reads the dated, published <c>agreement_configs</c> row and has no
    /// fallback to the compiled table (an unknown pair is refused by name, S148 TASK-14825); init.sql seeds
    /// <c>AC_RESEARCH/OK24</c> in force from <c>0001-01-01</c>, so it resolves to <c>ANNUAL_ACTIVITY</c> without any
    /// test-side seed; all of 2025 is OK24.
    ///
    /// <para><b>Expected, derived from the spec</b> (working days = weekdays less the weekday søgnehelligdage of 2025,
    /// Easter Sunday 20 April 2025): January 23 - 1 (Nytårsdag) = 22 → 162.80; February 20 → 148.00; March 21 → 155.40;
    /// April 22 - 3 (17, 18 and 21 April) = 19 → 140.60; May 22 - 1 (Kristi himmelfartsdag 29 May) = 21 → 155.40; June
    /// 21 - 1 (2. pinsedag 9 June) = 20 → 148.00 (ADR-043's worked example); July 23 → 170.20; August 21 → 155.40;
    /// September 22 → 162.80; October 23 → 170.20; November 20 → 148.00; December 23 - 2 (25 and 26 December) = 21 →
    /// 155.40. Grundlovsdag, 24 and 31 December are working days (D9).</para>
    ///
    /// <para><b>Red conditions.</b> F: on master <c>800dbf99</c> every month serves null (the academic exception), so every
    /// month's assertion fails.</para>
    /// </summary>
    [Fact]
    public async Task AnnualActivity_AcademicProfile_NormHoursEveryMonth_AsPayCountsThem() // S150 R-D64: renamed from AnnualActivity_AcademicProfile_NormHoursNullAllMonths
    {
        // AC_RESEARCH maps to NormModel.ANNUAL_ACTIVITY in CentralAgreementConfigs.cs:205.
        // ConfigResolutionService reads the published agreement_configs row for "AC_RESEARCH/OK24", which
        // init.sql seeds from 0001-01-01 (it does not fall back to the compiled table). The entitlement-config
        // seed is separate (EntitlementConfigSeeder seeds only AC/HK/PROSA per DefaultEntitlementConfigs.cs:12).
        // This gives us ANNUAL_ACTIVITY without modifying src/.
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC_RESEARCH", "OK24");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, Emp001OrgId, "AC_RESEARCH", "OK24");

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, Emp001OrgId));
        var body = await GetYearOverviewAsync(client, employeeId, 2025);

        // S150 R-D64 (W2d-2): every month has a norm, the working days at 7.40 (was: null on all 12 months).
        var monthList = body.GetProperty("months").EnumerateArray().ToList();
        Assert.Equal(12, monthList.Count);
        Assert.Equal(
            new decimal?[]
            {
                162.80m, 148.00m, 155.40m, 140.60m, 155.40m, 148.00m,
                170.20m, 155.40m, 162.80m, 170.20m, 148.00m, 155.40m,
            },
            monthList.Select(m => m.GetProperty("normHours").ValueKind == JsonValueKind.Null
                ? (decimal?)null
                : m.GetProperty("normHours").GetDecimal()).ToArray());
    }

    // ════════════════════════════════════════════════════════════════════════
    // 11. Graceful — profile-less employee → 200 with nulls, never 500.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// An employee with NO <c>employee_profiles</c> row (the graceful path per ADR-023 D3):
    /// the year-overview returns 200 with <c>weeklyNormHours: null</c>, <c>normHours: null</c>
    /// on every month (no profile = no norm), and no 500. The profile-less user is created
    /// AFTER the last host boot to avoid the S31 EmployeeProfileSeeder backfilling a row.
    ///
    /// <para><b>Boot-order lesson (S63).</b> <c>WithWebHostBuilder</c> creates a derived factory
    /// that re-runs Program.cs seeders (including EmployeeProfileSeeder) on its own
    /// <c>CreateClient()</c> call. We therefore: (1) create the fixed-today WAF via
    /// <c>WithWebHostBuilder</c> and call <c>CreateClient()</c> on it first (running the seeder);
    /// (2) insert the profile-less user AFTER that boot (so the seeder has already run and cannot
    /// backfill this newly-created user).</para>
    /// </summary>
    [Fact]
    public async Task Graceful_ProfilelessEmployee_Returns200WithNulls_Never500()
    {
        // Step 1: Build the fixed-today WAF and boot the host FIRST (runs EmployeeProfileSeeder).
        // After CreateClient() the seeder has run and will not run again for this factory instance.
        var derivedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(FixedToday));
            });
        });
        // Boot the derived host (runs EmployeeProfileSeeder for any existing users).
        _ = derivedFactory.CreateClient();

        // Step 2: Create the profile-less user AFTER the last host boot.
        // This is the boot-order pattern from S63: the seeder has already run for this factory,
        // so it will NOT backfill a profile for this newly-created user.
        var employeeId = "emp_s65_t11_" + Guid.NewGuid().ToString("N")[..8];
        await InsertBareUserAsync(employeeId, Emp001OrgId, "AC", "OK24");

        // Step 3: Make the request (no new host boot — CreateClient() on an already-booted WAF).
        var client = derivedFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", EmployeeBearerToken(employeeId, Emp001OrgId));

        var rsp = await client.GetAsync(
            $"/api/balance/{employeeId}/year-overview?year=2025");

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();

        // header.weeklyNormHours should be null (no profile → no merged config norm).
        var weeklyNormHours = body.GetProperty("header").GetProperty("weeklyNormHours");
        Assert.Equal(JsonValueKind.Null, weeklyNormHours.ValueKind);

        // All 12 months should have normHours: null (no profile → null per day → null aggregate).
        var monthList = body.GetProperty("months").EnumerateArray().ToList();
        Assert.Equal(12, monthList.Count);
        var nullNormCount = monthList.Count(m =>
            m.GetProperty("normHours").ValueKind == JsonValueKind.Null);
        Assert.Equal(12, nullNormCount);
    }

    // ════════════════════════════════════════════════════════════════════════
    // 12. Step-7a C1 pin — per-ferieår DATED agreement-code valuation.
    //     A historical ferieår must be valued with the agreement the employee held
    //     AT THAT FERIEÅR'S START, not today's agreement (BalanceEndpoints.cs:667-721,
    //     "S65 Step-7a fix: per-ferieår dated agreement-code anchoring").
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>Step-7a C1 (Codex P1) regression pin — the dated agreement-code operand of the
    /// entitlement-config reads.</b> An employee who changes agreement BETWEEN the two ferieår a
    /// single year-overview spans must value each ferieår against the agreement in effect at THAT
    /// ferieår's start — never against today's agreement.
    ///
    /// <para><b>Route taken: (c) — pin the MECHANISM with a SAFELY-SCOPED dated config row, using a
    /// FICTITIOUS agreement code.</b> Routes (a) and (b) and the (c)-with-AC_TEACHING variant were
    /// all checked AGAINST THE LIVE SEEDED DB and ruled out:
    /// <list type="bullet">
    ///   <item><description>(a) is non-discriminating: ALL VACATION configs in the DB are quota 25 +
    ///   carryoverMax 5 across EVERY seeded agreement code — AC/HK/PROSA AND the AC variants
    ///   AC_RESEARCH/AC_TEACHING (init.sql:1423-1428 + 1465-1468). Switching between any two SEEDED
    ///   codes changes no observable VACATION saldo/expiring. (CHILD_SICK is the only quota that
    ///   varies by agreement, and it is NOT a year-overview category — YearOverviewCategoryTypes,
    ///   BalanceEndpoints.cs:520-521.) OK24 vs OK26 are value-identical too.</description></item>
    ///   <item><description>(b) is non-discriminating: AC_RESEARCH/AC_TEACHING DO have seeded
    ///   entitlement_configs in this DB (init.sql:1460-1484 — the S37 "AC variants mirror AC base
    ///   values" absorption), all quota 25, so an academic ferieår values identically to AC — the
    ///   fallback chain never even fires, and there is nothing to discriminate.</description></item>
    ///   <item><description>(c)-via-AC_TEACHING is UNSAFE: AC_TEACHING's live (open) VACATION row
    ///   already exists (quota 25) and other tests read it; giving it a distinct historical value
    ///   would require closing/superseding that shared open row — the S64 shared-state
    ///   contamination this constraint forbids.</description></item>
    /// </list>
    /// So we seed a dated <c>entitlement_configs</c> row for a FICTITIOUS agreement code
    /// (<c>PIN_DATED_AC</c>) present NOWHERE else — not in entitlement_configs, not in
    /// <c>CentralAgreementConfigs</c>, not in any other test. A NEW
    /// <c>(VACATION, PIN_DATED_AC, OK24)</c> row is purely ADDITIVE (cannot collide on any
    /// natural-key index, init.sql:1368-1374) and idempotent (ON CONFLICT on the open partial index
    /// → DO UPDATE to the same values), NOT contamination.</para>
    ///
    /// <para><b>Norm-path safety (why the fictitious code does not 500).</b> The entitlement-config
    /// read path (<c>ResolveDatedConfigAsync</c>, BalanceEndpoints.cs:710-721) reads the
    /// <c>entitlement_configs</c> table DIRECTLY and tolerates ANY agreement code. But the per-month
    /// <c>normHours</c> path (<c>DailyNormCalculator</c> → <c>ConfigResolutionService.ResolveAsync</c>)
    /// would be REFUSED by name (<c>NoConfigInForceException</c>, the Backend's 500 <c>config_not_in_force</c>)
    /// for an agreement code with no published <c>agreement_configs</c> version in force
    /// — but ONLY when a dated employee_profiles row covers the day (DailyNormCalculator.cs:93-101:
    /// no profile ⇒ null norm, no ResolveAsync call). So this employee's <c>employee_profiles</c> row
    /// covers ONLY <c>[2026-06-01, ∞)</c> (today + the later ferieår under AC); the earlier months
    /// (Jan–May 2026, under the fictitious code) have NO profile ⇒ null norms ⇒ ResolveAsync is never
    /// invoked for the fictitious code ⇒ no 500. The header likewise skips ResolveAsync when today's
    /// profile resolves (it does — AC from 2026-06-01). saldo/expiring are independent of norms.</para>
    ///
    /// <para><b>Why this discriminates (pre-fix-fails argument).</b> Selected year = 2026.
    /// For VACATION (resetMonth 9) the year spans TWO ferieår:
    /// <list type="bullet">
    ///   <item><description>Jan–Aug 2026 → ferieår 2025 (start 2025-09-01, OK24).</description></item>
    ///   <item><description>Sep–Dec 2026 → ferieår 2026 (start 2026-09-01, OK26).</description></item>
    /// </list>
    /// The employee held <c>PIN_DATED_AC</c> for <c>[0001-01-01, 2026-06-01)</c> and <c>AC</c> from
    /// <c>2026-06-01</c> (the live row covering today 2026-06-15 ⇒ <c>todayAgreementCode = AC</c>).
    /// The EARLIER ferieår (2025) starts under PIN_DATED_AC; the LATER ferieår (2026) starts under AC.
    /// <list type="bullet">
    ///   <item><description><b>Post-fix:</b> the Jan-2026 saldo (ferieår 2025) resolves the agreement
    ///   at 2025-09-01 = PIN_DATED_AC, the dated read HITS the seeded PIN_DATED_AC row (quota 40), and
    ///   the saldo is 5 whole months × 2.08 × 40/25 = <b>16.64</b>.</description></item>
    ///   <item><description><b>Pre-fix (todayAgreementCode = AC for every ferieår):</b> the same slot
    ///   would read <c>(VACATION, AC, OK24)</c> (quota 25) ⇒ 5 × 2.08 = 10.40 — a DIFFERENT value.
    ///   The exact-equality assertion on 16.64 fails under the pre-fix behavior.</description></item>
    ///   <item><description>The LATER ferieår (Dec-2026 saldo) resolves the agreement at 2026-09-01 = AC
    ///   (quota 25) ⇒ 4 × 2.08 = <b>8.32</b> — confirming the current ferieår
    ///   still reflects the NEW agreement.</description></item>
    /// </list>
    /// Expiring for 2026 (closed boundary ferieår = 2025, start 2025-09-01, boundary 2026-08-31)
    /// likewise anchors at PIN_DATED_AC: earnedAtBoundary = full 12 months = 40, raw = 40 >
    /// PIN_DATED_AC carryoverMax (10) ⇒ expiring = max(0, 40 − 10) = <b>30</b> EXACTLY. Pre-fix would
    /// use AC's carryoverMax (5) ⇒ max(0, 40 − 5) = 35 — so expiring independently discriminates too.</para>
    /// </summary>
    [Fact]
    public async Task DatedAgreement_HistoricalFerieaarValuesAgainstThatYearsAgreement_NotTodaysAgreement()
    {
        // Fictitious agreement code present NOWHERE else (entitlement_configs / CentralAgreementConfigs
        // / any other test) — a NEW (VACATION, <code>, OK24) row is purely additive, never contamination.
        const string pinAgreement = "PIN_DATED_AC";
        // Distinct VACATION config — quota + carryoverMax both differ from AC's (25 / 5).
        const decimal pinQuota = 40m;        // vs AC's 25 (init.sql:1423)
        const decimal pinCarryoverMax = 10m; // vs AC's 5  (init.sql:1423)
        var switchDate = new DateOnly(2026, 6, 1);

        // Bare user (ok_version OK24 → liveConfig reads (type, AC, OK24); agreement_code cache = AC).
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC", "OK24");

        // employee_profiles covers ONLY [switchDate, ∞): today + the later (AC) ferieår resolve norms
        // under AC; the earlier (fictitious-code) months have NO profile ⇒ null norms ⇒ the
        // ConfigResolutionService path is never invoked for the fictitious code (no refusal). See the
        // norm-path-safety note in the summary.
        await SeedEmployeeProfileRowAsync(employeeId, fraction: 1.000m,
            effectiveFrom: switchDate, effectiveTo: null, version: 1);

        // Dated agreement-code HISTORY: PIN_DATED_AC up to switchDate (end-exclusive), AC from then.
        //   GetByUserIdAtAsync(2025-09-01) → PIN_DATED_AC  (earlier ferieår start)
        //   GetByUserIdAtAsync(2026-09-01) → AC            (later ferieår start)
        //   GetByUserIdAtAsync(2026-06-15) → AC            (today ⇒ todayAgreementCode = AC)
        await SeedAgreementCodeRowAsync(employeeId, pinAgreement,
            effectiveFrom: new DateOnly(1, 1, 1), effectiveTo: switchDate);
        await SeedAgreementCodeRowAsync(employeeId, "AC",
            effectiveFrom: switchDate, effectiveTo: null);

        // Seed the discriminating PIN_DATED_AC VACATION config at OK24 (the OK version the endpoint
        // resolves at the 2025-09-01 ferieår start: OkVersionResolver < 2026-04-01 ⇒ OK24).
        await SeedDatedEntitlementConfigAsync(
            entitlementType: "VACATION", agreementCode: pinAgreement, okVersion: "OK24",
            annualQuota: pinQuota, accrualModel: "MONTHLY_ACCRUAL", resetMonth: 9,
            carryoverMax: pinCarryoverMax, effectiveFrom: new DateOnly(1, 1, 1));

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, Emp001OrgId));
        var body = await GetYearOverviewAsync(client, employeeId, 2026);

        var vacation = GetCategory(body, "VACATION");
        var saldo = vacation.GetProperty("saldo").EnumerateArray().ToList();

        // ── EARLIER ferieår 2025 (Jan 2026, index 0): valued against PIN_DATED_AC (quota 40). ──
        // earned = 5 whole months (Sep..Jan) × 2.08 × 40/25 = 16.64.
        var janSaldo = saldo[0].GetDecimal();
        var expectedJanSaldo = ExpectedMonthlyAccrualSaldo(
            entitlementType: "VACATION",
            annualQuota: pinQuota, ferieaarStart: new DateOnly(2025, 9, 1),
            employmentStart: null, monthEnd: new DateOnly(2026, 1, 31),
            carryoverIn: 0m, cumulativeAfholdt: 0m);
        Assert.Equal(16.64m, expectedJanSaldo);   // sanity: PIN_DATED_AC quota → 16.64
        Assert.Equal(expectedJanSaldo, janSaldo);  // endpoint valued the earlier ferieår at PIN_DATED_AC

        // Pre-fix-fails guard: today's-agreement (AC, quota 25) would have produced a DIFFERENT
        // value (10.40). Asserting they differ proves the assertion above is genuinely
        // discriminating (not a value both code paths happen to agree on).
        var preFixWouldBe = ExpectedMonthlyAccrualSaldo(
            entitlementType: "VACATION",
            annualQuota: 25m, ferieaarStart: new DateOnly(2025, 9, 1),
            employmentStart: null, monthEnd: new DateOnly(2026, 1, 31),
            carryoverIn: 0m, cumulativeAfholdt: 0m);
        Assert.Equal(10.40m, preFixWouldBe);
        Assert.NotEqual(preFixWouldBe, janSaldo);

        // ── LATER ferieår 2026 (Dec 2026, index 11): valued against AC (quota 25, the NEW agreement). ──
        // earned = 4 whole months (Sep..Dec) × 2.08 = 8.32.
        var decSaldo = saldo[11].GetDecimal();
        var expectedDecSaldo = ExpectedMonthlyAccrualSaldo(
            entitlementType: "VACATION",
            annualQuota: 25m, ferieaarStart: new DateOnly(2026, 9, 1),
            employmentStart: null, monthEnd: new DateOnly(2026, 12, 31),
            carryoverIn: 0m, cumulativeAfholdt: 0m);
        Assert.Equal(8.32m, expectedDecSaldo);    // sanity: AC quota → 8.32
        Assert.Equal(expectedDecSaldo, decSaldo);  // current ferieår reflects the NEW agreement

        // ── Expiring for 2026: closed boundary ferieår 2025 anchors at PIN_DATED_AC. ──
        // earnedAtBoundary = EarnedToDate(VACATION, 40, 2025-09-01, null, 2026-08-31, null) = 40 (full 12 months);
        // raw = 40 > carryoverMax 10 ⇒ expiring = max(0, 40 − 10) = 30 (using PIN_DATED_AC's cap 10,
        // NOT AC's 5).
        var expiring = vacation.GetProperty("expiring").GetDecimal();
        var expectedExpiring = ExpectedExpiring(
            entitlementType: "VACATION",
            annualQuota: pinQuota, closedFerieaarStart: new DateOnly(2025, 9, 1),
            employmentStart: null, boundaryDate: new DateOnly(2026, 8, 31),
            carryoverIn: 0m, used: 0m, planned: 0m, carryoverMax: pinCarryoverMax);
        Assert.Equal(30m, expectedExpiring);        // sanity: 40 − PIN_DATED_AC cap 10 = 30
        Assert.Equal(expectedExpiring, expiring);
        Assert.NotEqual(35m, expiring);             // pre-fix would use AC's cap 5 ⇒ 40 − 5 = 35
    }

    // ════════════════════════════════════════════════════════════════════════
    // 13. Step-7a R-W1 pin — GRACEFUL categories contract (no entitlement config).
    //     An employee whose agreement/OK has NO entitlement config for the four
    //     categories gets all-null saldo + zero afholdt + expiring 0 + boundaryMonth 12,
    //     and 200 (never 500) — the contract the FE's dash-guard renders
    //     (graceful empty branch; contract saldo = (number|null)[]).
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>Step-7a R-W1 (convergent Codex + Reviewer) regression pin — the graceful empty-config
    /// contract.</b> For EVERY one of the four year-overview categories whose
    /// <c>(type, agreement, ok)</c> has NO open <c>entitlement_configs</c> row, the handler takes the
    /// graceful empty branch: the response is 200 (never 500) and each
    /// category carries <c>saldo</c> = 12 JSON nulls, <c>afholdt</c> = 12 zeros, <c>expiring</c> = 0,
    /// and <c>boundaryMonth</c> = 12. This pins the exact shape the FE's new null-saldo dash-guard
    /// renders (the contract now documents <c>saldo</c> as <c>(number|null)[]</c>).
    ///
    /// <para><b>Why a FICTITIOUS, PROFILE-LESS employee — and NOT AC_RESEARCH.</b> The task's
    /// motivating example (academic AC_RESEARCH) does NOT reach this branch in the live seeded DB:
    /// AC_RESEARCH (and AC_TEACHING) HAVE seeded entitlement_configs (init.sql:1460-1484 — the S37
    /// "AC variants mirror AC base values" absorption, all quota 25), so <c>liveConfig</c> is NON-null
    /// for them and they compute real saldo (verified empirically — AC_RESEARCH VACATION saldo comes
    /// back as the quota-25 accrual curve, not nulls). The ONLY way to reach the graceful branch is an
    /// agreement code with no entitlement_configs row at all. Such a code is necessarily also absent
    /// from <c>CentralAgreementConfigs</c>, so the employee MUST be profile-less: otherwise the per-day
    /// norm path (<c>DailyNormCalculator</c> → <c>ConfigResolutionService.ResolveAsync</c>) would be REFUSED by
    /// name (<c>NoConfigInForceException</c>) on the unknown code and the endpoint would answer the named 500
    /// <c>config_not_in_force</c>. With NO <c>employee_profiles</c> row, the norm path returns null per day
    /// without ever calling ResolveAsync (DailyNormCalculator.cs:93-101) and the header skips
    /// ResolveAsync (it is gated on a non-null today-profile, BalanceEndpoints.cs:593) — so the unknown
    /// agreement never reaches a config lookup that could throw, and the response is a clean 200. This
    /// is the EXACT graceful contract (no-config → empty categories + 200) the R-W1 dash-guard renders;
    /// the profile-less + unknown-agreement employee is its faithful, reachable representative.</para>
    ///
    /// <para><b>Boot-order (S63).</b> Same pattern as the profile-less Graceful test: build + boot the
    /// fixed-today derived host FIRST (runs EmployeeProfileSeeder), THEN insert the bare user (no
    /// employee_profiles, no user_agreement_codes) so the seeder cannot backfill it. <c>todayAgreementCode</c>
    /// falls back to <c>users.agreement_code</c> (the fictitious code) since no user_agreement_codes
    /// row covers today (BalanceEndpoints.cs:576-578).</para>
    /// </summary>
    [Fact]
    public async Task Graceful_NoEntitlementConfigForAgreement_AllCategoriesNullSaldoZeroAfholdtExpiring0_Never500()
    {
        // Fictitious agreement code with NO entitlement_configs (and no CentralAgreementConfigs) →
        // every category hits the graceful empty branch.
        const string noConfigAgreement = "PIN_NOCONFIG_AC";

        // Boot the fixed-today derived host FIRST (EmployeeProfileSeeder runs for existing users).
        var derivedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(FixedToday));
            });
        });
        _ = derivedFactory.CreateClient();

        // Insert the bare, profile-less user AFTER the boot (no employee_profiles, no
        // user_agreement_codes rows). agreement_code cache = the fictitious code ⇒ todayAgreementCode
        // falls back to it ⇒ liveConfig null for every category.
        var employeeId = "emp_s65_t13_" + Guid.NewGuid().ToString("N")[..8];
        await InsertBareUserAsync(employeeId, Emp001OrgId, noConfigAgreement, "OK24");

        var client = derivedFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", EmployeeBearerToken(employeeId, Emp001OrgId));

        // 200, never 500 — assert on the raw status before parsing.
        var rsp = await client.GetAsync($"/api/balance/{employeeId}/year-overview?year=2026");
        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();

        // All FOUR categories must be present and each must carry the graceful empty shape.
        var categories = body.GetProperty("categories").EnumerateArray().ToList();
        var seenTypes = categories.Select(c => c.GetProperty("type").GetString()).ToList();
        foreach (var expectedType in new[] { "VACATION", "SPECIAL_HOLIDAY", "CARE_DAY", "SENIOR_DAY" })
            Assert.Contains(expectedType, seenTypes);
        Assert.Equal(4, categories.Count);

        foreach (var cat in categories)
        {
            // saldo = 12 JSON nulls (the (number|null)[] contract under no config).
            var saldo = cat.GetProperty("saldo").EnumerateArray().ToList();
            Assert.Equal(12, saldo.Count);
            Assert.All(saldo, e => Assert.Equal(JsonValueKind.Null, e.ValueKind));

            // afholdt = 12 zeros.
            var afholdt = cat.GetProperty("afholdt").EnumerateArray().ToList();
            Assert.Equal(12, afholdt.Count);
            Assert.All(afholdt, e => Assert.Equal(0m, e.GetDecimal()));

            // expiring = 0; boundaryMonth = 12 (OQ-1 resolved, even on the empty branch).
            Assert.Equal(0m, cat.GetProperty("expiring").GetDecimal());
            Assert.Equal(12, cat.GetProperty("boundaryMonth").GetInt32());
        }
    }

    // ════════════════════════════════════════════════════════════════════════
    // 14. Step-7a cycle-2 C2-1 pin — historical-agreement VALUATION survives a
    //     configless TODAY agreement.
    //     An employee who moved FROM a CONFIGURED agreement TO a CONFIGLESS one keeps
    //     their valid historical year values instead of an all-empty matrix — but ONLY
    //     for the per-type categories whose historical agreement HAS a config (per-type,
    //     not blanket). Pins BalanceEndpoints.cs:732-754 ("S65 Step-7a cycle-2 fix C2-1
    //     — historical-agreement resolution BEFORE the graceful empty branch").
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>Step-7a cycle-2 C2-1 regression pin — the historical-agreement resolution that runs
    /// BEFORE the graceful empty-config branch.</b> When TODAY's agreement has NO entitlement
    /// config for a type, the handler — before giving up to the empty branch — resolves the
    /// agreement in effect at the SELECTED YEAR's Jan-1; if it DIFFERS from today's AND that
    /// historical agreement HAS an open config for the type, it uses that as the category's
    /// <c>liveConfig</c> (ResetMonth discovery + the <c>ResolveDatedConfigAsync</c> fallback
    /// terminal). Result: an employee who moved FROM a configured agreement TO a configless one
    /// keeps the valid historical-ferieår values instead of an all-empty matrix.
    ///
    /// <para><b>Scenario.</b> Selected year = 2026, fixed today = 2026-06-15. Agreement history:
    /// the FICTITIOUS CONFIGURED code <c>PIN_DATED_AC</c> (quota 40, carryoverMax 10 — the SAME
    /// additive open <c>(VACATION, PIN_DATED_AC, OK24)</c> row the C1 pin seeds; reused here, not a
    /// new code) for <c>[0001-01-01, 2026-06-01)</c>, then a NEW FICTITIOUS CONFIGLESS code
    /// <c>PIN_C21_NOCONF</c> (present NOWHERE else — no entitlement_configs, no
    /// CentralAgreementConfigs, no other test) for <c>[2026-06-01, ∞)</c> covering today. So
    /// <c>todayAgreementCode = PIN_C21_NOCONF</c> ⇒ <c>liveConfig</c> from
    /// <c>GetCurrentOpenAsync(type, PIN_C21_NOCONF, OK24)</c> is NULL for ALL four categories.</para>
    ///
    /// <para><b>Profile-less by design (norm-path 500-avoidance).</b> The employee has NO
    /// <c>employee_profiles</c> row at all (boot-order pattern: boot the fixed-today derived host
    /// FIRST so EmployeeProfileSeeder + UserAgreementCodeBackfillSeeder run only for pre-existing
    /// users, THEN insert the bare user). With no profile, the per-day norm path
    /// (<c>DailyNormCalculator</c> → <c>ConfigResolutionService.ResolveAsync</c>) returns null per
    /// day WITHOUT calling ResolveAsync (DailyNormCalculator.cs:93-101), and the header skips
    /// ResolveAsync (gated on a non-null today-profile, BalanceEndpoints.cs:593). So neither
    /// fictitious code (both absent from agreement_configs + CentralAgreementConfigs) ever reaches
    /// a config lookup that would throw → clean 200. saldo/expiring are norm-INDEPENDENT.
    /// Because the bare user is inserted AFTER the last host boot, no backfilled
    /// <c>[0001-01-01, ∞)</c> user_agreement_codes row shadows the explicit dated history below.</para>
    ///
    /// <para><b>Why this discriminates (pre-fix-fails argument).</b> For VACATION (resetMonth 9)
    /// year 2026 spans TWO ferieår: Jan–Aug 2026 → ferieår 2025 (start 2025-09-01, OK24);
    /// Sep–Dec 2026 → ferieår 2026.
    /// <list type="bullet">
    ///   <item><description><b>Post-fix:</b> liveConfig is null (PIN_C21_NOCONF has no VACATION
    ///   config), so the C2-1 block resolves the agreement at 2026-01-01 = PIN_DATED_AC (≠ today's
    ///   PIN_C21_NOCONF) and adopts the open PIN_DATED_AC VACATION config (quota 40). The Jan-2026
    ///   slot (ferieår 2025, ferieaarStart 2025-09-01) then resolves its dated config under
    ///   PIN_DATED_AC and the saldo is 5 whole months × 2.08 × 40/25 = <b>16.64</b> (NOT null).</description></item>
    ///   <item><description><b>Pre-fix:</b> liveConfig null ⇒ the handler took the graceful empty
    ///   branch IMMEDIATELY for VACATION ⇒ <c>saldo</c> = 12 JSON nulls ⇒ <c>saldo[0]</c> would be
    ///   NULL. The <c>Assert.NotNull</c> below (saldo[0] is a JSON number, not null) is ITSELF the
    ///   pre-fix-fails discriminator: under the pre-fix behavior it would be JSON null and both the
    ///   NotNull guard and the exact-16.64 equality fail.</description></item>
    /// </list>
    /// </para>
    ///
    /// <para><b>Per-type, NOT blanket (point (c)).</b> The other three categories (SPECIAL_HOLIDAY,
    /// CARE_DAY, SENIOR_DAY) have NO PIN_DATED_AC config seeded, so their <c>altLive</c> lookup
    /// (<c>GetCurrentOpenAsync(type, PIN_DATED_AC, OK24)</c>) returns null and they STILL take the
    /// graceful empty branch (all-null saldo). This proves the fix is gated per-type on whether the
    /// historical agreement has a config for THAT type — it does not blanket-switch every category
    /// to the historical agreement.</para>
    /// </summary>
    [Fact]
    public async Task HistoricalAgreementValuationSurvivesConfiglessTodayAgreement_PerType_Not500()
    {
        // The CONFIGURED historical code — reuse the SAME fictitious code + values the C1 pin seeds
        // (additive open (VACATION, PIN_DATED_AC, OK24) row, idempotent). quota 40 / carryoverMax 10.
        const string configuredAgreement = "PIN_DATED_AC";
        const decimal pinQuota = 40m;
        const decimal pinCarryoverMax = 10m;
        // The CONFIGLESS today code — a NEW fictitious code present NOWHERE else (verified by grep:
        // not in entitlement_configs / CentralAgreementConfigs / any other test). No config for ANY
        // type ⇒ liveConfig null for all four categories ⇒ exercises the C2-1 fix block.
        const string configlessAgreement = "PIN_C21_NOCONF";
        var switchDate = new DateOnly(2026, 6, 1); // mid-selected-year; today (2026-06-15) is AFTER it

        // ── Boot-order (S63): boot the fixed-today derived host FIRST so EmployeeProfileSeeder AND
        // UserAgreementCodeBackfillSeeder run only for pre-existing users; the bare user inserted
        // afterwards is therefore profile-less AND carries ONLY the explicit dated agreement-code
        // history seeded below (no backfilled [0001-01-01, ∞) row to shadow it). ──
        var derivedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(FixedToday));
            });
        });
        _ = derivedFactory.CreateClient();

        // Bare, profile-less user inserted AFTER the boot. ok_version OK24 (liveConfig + the
        // historical-agreement fallback both read at OK24, matching the seeded PIN_DATED_AC config).
        // agreement_code cache = the configless code (today resolves to it via the dated row below).
        var employeeId = "emp_s65_t14_" + Guid.NewGuid().ToString("N")[..8];
        await InsertBareUserAsync(employeeId, Emp001OrgId, configlessAgreement, "OK24");

        // Dated agreement-code HISTORY (end-exclusive [from, to)):
        //   GetByUserIdAtAsync(2026-01-01) → PIN_DATED_AC    (selected-year Jan-1 ⇒ yearStartAgreement)
        //   GetByUserIdAtAsync(2025-09-01) → PIN_DATED_AC    (Jan-2026 slot's ferieår 2025 start)
        //   GetByUserIdAtAsync(2026-06-15) → PIN_C21_NOCONF  (today ⇒ todayAgreementCode, CONFIGLESS)
        await SeedAgreementCodeRowAsync(employeeId, configuredAgreement,
            effectiveFrom: new DateOnly(1, 1, 1), effectiveTo: switchDate);
        await SeedAgreementCodeRowAsync(employeeId, configlessAgreement,
            effectiveFrom: switchDate, effectiveTo: null);

        // The discriminating PIN_DATED_AC VACATION config at OK24 (resolved at the 2025-09-01
        // ferieår start: OkVersionResolver < 2026-04-01 ⇒ OK24). Seeded ONLY for VACATION → the
        // other three categories have no PIN_DATED_AC config and stay on the empty branch (point c).
        await SeedDatedEntitlementConfigAsync(
            entitlementType: "VACATION", agreementCode: configuredAgreement, okVersion: "OK24",
            annualQuota: pinQuota, accrualModel: "MONTHLY_ACCRUAL", resetMonth: 9,
            carryoverMax: pinCarryoverMax, effectiveFrom: new DateOnly(1, 1, 1));

        var client = derivedFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", EmployeeBearerToken(employeeId, Emp001OrgId));

        // (c) status 200 — never 500 (assert on the raw status before parsing).
        var rsp = await client.GetAsync($"/api/balance/{employeeId}/year-overview?year=2026");
        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();

        // ── (a)+(b) VACATION does NOT take the empty branch: a month inside the PIN_DATED_AC-
        // configured historical ferieår has a NON-null saldo equal to the exact quota-40 figure. ──
        var vacation = GetCategory(body, "VACATION");
        var vacSaldo = vacation.GetProperty("saldo").EnumerateArray().ToList();

        // (b) PRE-FIX-FAILS DISCRIMINATOR. Pre-fix, liveConfig(today=PIN_C21_NOCONF)=null ⇒ the
        // graceful empty branch fires for VACATION ⇒ saldo = 12 JSON nulls ⇒ saldo[0] would be JSON
        // null. Asserting saldo[0] is a JSON NUMBER (not null) is the pre-fix-fails check itself.
        var janSaldoElement = vacSaldo[0]; // January 2026 (ferieår 2025, ferieaarStart 2025-09-01)
        Assert.Equal(JsonValueKind.Number, janSaldoElement.ValueKind); // pre-fix: would be Null

        // (a) EXACT value via the REAL AccrualMath under the PIN_DATED_AC quota (40):
        // earned = 5 whole months (Sep..Jan) × 2.08 × 40/25 = 16.64.
        var janSaldo = janSaldoElement.GetDecimal();
        var expectedJanSaldo = ExpectedMonthlyAccrualSaldo(
            entitlementType: "VACATION",
            annualQuota: pinQuota, ferieaarStart: new DateOnly(2025, 9, 1),
            employmentStart: null, monthEnd: new DateOnly(2026, 1, 31),
            carryoverIn: 0m, cumulativeAfholdt: 0m);
        Assert.Equal(16.64m, expectedJanSaldo);    // sanity: PIN_DATED_AC quota → 16.64
        Assert.Equal(expectedJanSaldo, janSaldo);   // VACATION valued against the historical agreement

        // ── (c) The OTHER three categories — NO PIN_DATED_AC config seeded for them — STILL take the
        // graceful empty branch (all-null saldo). Proves the fix is per-type, not blanket. ──
        foreach (var emptyType in new[] { "SPECIAL_HOLIDAY", "CARE_DAY", "SENIOR_DAY" })
        {
            var cat = GetCategory(body, emptyType);
            var saldo = cat.GetProperty("saldo").EnumerateArray().ToList();
            Assert.Equal(12, saldo.Count);
            Assert.All(saldo, e => Assert.Equal(JsonValueKind.Null, e.ValueKind)); // empty branch
            // afholdt all zero + expiring 0 (the graceful empty shape) reinforce per-type gating.
            Assert.All(
                cat.GetProperty("afholdt").EnumerateArray(),
                e => Assert.Equal(0m, e.GetDecimal()));
            Assert.Equal(0m, cat.GetProperty("expiring").GetDecimal());
        }
    }

    // ════════════════════════════════════════════════════════════════════════
    // 15. S123 / TASK-12302 — SENIOR_DAY eligibility gating + the fullDayNormHours
    //     header scalar.
    //     The reported cross-tier bug: an age-ineligible employee's Årsoversigt showed an
    //     accrued SENIOR_DAY saldo in the grid while the tile blanked. The handler now
    //     EXCLUDES the SENIOR_DAY category for the age-ineligible (the tile was already
    //     gated on the SAME today-anchored flag), so tile and grid AGREE. The new
    //     header.fullDayNormHours is the FE's authoritative days↔hours conversion scalar.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>Eligible-senior path (byte-unchanged).</b> An AC employee old enough for the AC
    /// SENIOR_DAY <c>min_age=62</c> gate as of the fixed today (2026-06-15) keeps the SENIOR_DAY
    /// grid category AND a non-null senior tile: the eligibility gating skips ONLY the ineligible,
    /// leaving the eligible path (grid row + tile + IMMEDIATE full-quota accrual = 2) intact.
    /// </summary>
    [Fact]
    public async Task EligibilityGating_EligibleSenior_SeniorDayCategoryPresent_AndTileNonNull()
    {
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC", "OK24");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, Emp001OrgId, "AC", "OK24");
        // Born 1960-01-01 → age 66 as of 2026-06-15 ≥ the AC SENIOR_DAY min_age 62 ⇒ eligible.
        await SetBirthDateAsync(employeeId, new DateOnly(1960, 1, 1));

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, Emp001OrgId));
        var body = await GetYearOverviewAsync(client, employeeId, 2026);

        // Grid: the SENIOR_DAY category is PRESENT (all four categories emitted).
        var types = body.GetProperty("categories").EnumerateArray()
            .Select(c => c.GetProperty("type").GetString()).ToList();
        Assert.Contains("SENIOR_DAY", types);
        Assert.Equal(4, types.Count);

        // Tiles: the eligible affordance is TRUE and the remaining is the AC SENIOR_DAY IMMEDIATE
        // full-quota accrual (2) — NON-null (the eligible path is unchanged).
        var tiles = body.GetProperty("tiles");
        Assert.True(tiles.GetProperty("seniorDayEligible").GetBoolean());
        var remaining = tiles.GetProperty("seniorDayRemaining");
        Assert.Equal(JsonValueKind.Number, remaining.ValueKind);
        Assert.Equal(2m, remaining.GetDecimal());
    }

    /// <summary>
    /// <b>Ineligible-senior path (the fix).</b> An AC employee who cannot reach the SENIOR_DAY
    /// <c>min_age=62</c> gate — either NO birth_date at all (the reported admin01 repro) or a
    /// too-young DOB — gets NO SENIOR_DAY grid category AND a null senior tile. Tile and grid now
    /// AGREE (the reproduced inconsistency is gone); the other three UNIVERSAL categories
    /// (VACATION/SPECIAL_HOLIDAY/CARE_DAY) are unaffected.
    /// </summary>
    [Theory]
    [InlineData(false, 0)]     // no birth_date at all — cannot reach min_age 62 (admin01 repro)
    [InlineData(true, 1990)]   // born 1990-01-01 → age 36 as of 2026-06-15, below the min_age 62 gate
    public async Task EligibilityGating_IneligibleSenior_SeniorDayCategoryAbsent_AndTileNull(
        bool hasBirthDate, int birthYear)
    {
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC", "OK24");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, Emp001OrgId, "AC", "OK24");
        if (hasBirthDate)
            await SetBirthDateAsync(employeeId, new DateOnly(birthYear, 1, 1));
        // else: RegressionSeed leaves birth_date NULL (the admin01 case).

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, Emp001OrgId));
        var body = await GetYearOverviewAsync(client, employeeId, 2026);

        // Grid: the SENIOR_DAY category is OMITTED — the accrued senior saldo no longer appears
        // for the age-ineligible. The three universal categories remain, in their fixed order.
        var types = body.GetProperty("categories").EnumerateArray()
            .Select(c => c.GetProperty("type").GetString()).ToList();
        Assert.DoesNotContain("SENIOR_DAY", types);
        Assert.Equal(new[] { "VACATION", "SPECIAL_HOLIDAY", "CARE_DAY" }, types);

        // Tiles: the eligible affordance is FALSE and the remaining is blanked (null) — tile and
        // grid AGREE (the reported bug is fixed).
        var tiles = body.GetProperty("tiles");
        Assert.False(tiles.GetProperty("seniorDayEligible").GetBoolean());
        Assert.Equal(JsonValueKind.Null, tiles.GetProperty("seniorDayRemaining").ValueKind);
    }

    /// <summary>
    /// <b>header.fullDayNormHours — the authoritative weekday full-day norm.</b> For a 0.5
    /// part-time AC employee the header carries <c>fullDayNormHours</c> equal to the SAME value
    /// the production <see cref="DailyNormCalculator.ComputeWeekdayNormAtAsync"/> path yields
    /// (<c>Round(WeeklyNorm × fraction / 5, 2)</c> — 37 × 0.5 / 5 = 3.7 for AC). The expected value
    /// is computed via that exact production seam (resolved from the fixed-today host), never a
    /// test-local norm replica.
    /// </summary>
    [Fact]
    public async Task FullDayNormHours_PartTimeEmployee_EqualsWeekdayNorm()
    {
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC", "OK24");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, Emp001OrgId, "AC", "OK24",
            partTimeFraction: 0.5m);

        // Build the fixed-today host so BOTH the HTTP call AND the expected-norm computation ride
        // the same 2026-06-15 clock + the same real testcontainer DB.
        var derivedFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(FixedToday))));
        var client = derivedFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", EmployeeBearerToken(employeeId, Emp001OrgId));

        // The authoritative expected value — the SAME production seam the handler calls.
        var calculator = derivedFactory.Services
            .GetRequiredService<StatsTid.Backend.Api.Services.DailyNormCalculator>();
        var expectedNorm = await calculator.ComputeWeekdayNormAtAsync(employeeId, FixedToday, Emp001OrgId);
        Assert.NotNull(expectedNorm);
        Assert.Equal(3.7m, expectedNorm!.Value); // sanity: 37 (AC weekly norm) × 0.5 / 5 = 3.7

        var body = await GetYearOverviewAsync(client, employeeId, 2026);
        var fullDayNormHours = body.GetProperty("header").GetProperty("fullDayNormHours");
        Assert.Equal(JsonValueKind.Number, fullDayNormHours.ValueKind);
        Assert.Equal(expectedNorm.Value, fullDayNormHours.GetDecimal());
    }

    // ════════════════════════════════════════════════════════════════════════
    // Vacation by the day (C-5): the yearly table on literal figures.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// C-5 (QUAL-360), the yearly table. Hired 1 July 2025: December 2025 and April 2026 belong to
    /// accrual year 2024 (before the hire) ⇒ 0; May 2026 opens accrual year 2025, July to December,
    /// 6 × 0.42 = 2.52. Vacation in May 2026 is 9 whole months × 2.08 = 18.72, a different figure.
    ///
    /// <para>Red conditions: today's code counts the months from the hire date whatever the accrual
    /// year: December 2025 "Expected: 0, Actual: 2.50"; April 2026 "Actual: 4.17"; May 2026
    /// "Actual: 4.58".</para>
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task SpecialHolidayHiredJuly2025_YearlyTable_ZeroBeforeMay2026_Then2Point52()
    {
        var employeeId = await CreateEmployeeAsync(Emp001OrgId, "AC", "OK24");
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, employeeId, Emp001OrgId, "AC", "OK24");
        await SetEmploymentStartDateAsync(employeeId, new DateOnly(2025, 7, 1));

        var client = MakeFixedTodayClient(EmployeeBearerToken(employeeId, Emp001OrgId));
        var year2025 = await GetYearOverviewAsync(client, employeeId, 2025);
        var year2026 = await GetYearOverviewAsync(client, employeeId, 2026);

        var special2025 = GetCategory(year2025, "SPECIAL_HOLIDAY").GetProperty("saldo").EnumerateArray().ToList();
        var special2026 = GetCategory(year2026, "SPECIAL_HOLIDAY").GetProperty("saldo").EnumerateArray().ToList();
        var vacation2026 = GetCategory(year2026, "VACATION").GetProperty("saldo").EnumerateArray().ToList();

        Assert.Multiple(
            () => Assert.Equal(0m, special2025[11].GetDecimal()),
            () => Assert.Equal(0m, special2026[3].GetDecimal()),
            () => Assert.Equal(2.52m, special2026[4].GetDecimal()),
            () => Assert.Equal(18.72m, vacation2026[4].GetDecimal()));
    }

    // ════════════════════════════════════════════════════════════════════════
    // Helpers — HTTP clients with fixed TimeProvider.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Creates an <see cref="HttpClient"/> whose bearer token is pre-set and whose
    /// <see cref="TimeProvider"/> is overridden to <see cref="FixedTimeProvider"/> returning
    /// <see cref="FixedToday"/>. This is the ONLY mechanism for injecting today in tests —
    /// no wall-clock-dependent expected values are acceptable (TASK-6504 NOTE).
    /// </summary>
    private HttpClient MakeFixedTodayClient(string bearerToken)
    {
        // Override the TimeProvider singleton with a fixed provider in the WebApplicationFactory
        // test host (TASK-6502 established TimeProvider.System as the default; the year-overview
        // handler derives today from it). Tests override here per the Step-0b Reviewer NOTE.
        var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                // Replace the singleton TimeProvider with a fixed-today provider.
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(FixedToday));
            });
        });
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", bearerToken);
        return client;
    }

    private static async Task<JsonElement> GetYearOverviewAsync(
        HttpClient client, string employeeId, int year)
    {
        var rsp = await client.GetAsync(
            $"/api/balance/{employeeId}/year-overview?year={year}");
        rsp.EnsureSuccessStatusCode();
        return await rsp.Content.ReadFromJsonAsync<JsonElement>();
    }

    /// <summary>
    /// GET the Skema monthly spreadsheet for cross-seam reconciliation. Route + query shape per
    /// SkemaEndpoints.cs:132 (<c>/api/skema/{employeeId}/month</c>, <c>int year</c> + <c>int month</c>,
    /// auth <c>EmployeeOrAbove</c>).
    /// </summary>
    private static async Task<JsonElement> GetSkemaMonthAsync(
        HttpClient client, string employeeId, int year, int month)
    {
        var rsp = await client.GetAsync(
            $"/api/skema/{employeeId}/month?year={year}&month={month}");
        rsp.EnsureSuccessStatusCode();
        return await rsp.Content.ReadFromJsonAsync<JsonElement>();
    }

    /// <summary>One day's worked hours from a Skema <c>workTime</c> row's <c>intervals</c>, by the Backend's own
    /// <see cref="WorkClock.DayHours"/>: the fact compares the two routes, not two readings of a clock time.</summary>
    private static decimal SumSkemaIntervalHours(JsonElement intervals) =>
        WorkClock.DayHours(intervals.EnumerateArray()
            .Select(i => (i.GetProperty("start").GetString()!, i.GetProperty("end").GetString()!)));

    private static JsonElement GetCategory(JsonElement body, string type)
    {
        return body.GetProperty("categories").EnumerateArray()
            .Single(c => c.GetProperty("type").GetString() == type);
    }

    // ════════════════════════════════════════════════════════════════════════
    // Helpers — expected-value math via the REAL production AccrualMath.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// WIRING ONLY (it calls the method under test, so it passes whatever the formula is; the literal
    /// rows in this class are what pin the numbers).
    /// Expected end-of-month <c>saldo[m]</c> for a MONTHLY_ACCRUAL type, computed the EXACT way
    /// the endpoint does (BalanceEndpoints.cs:722-728):
    /// <c>Math.Round(AccrualMath.EarnedToDate(type, quota, ferieaarStart, employmentStart, monthEnd, null)
    ///   + carryoverIn − cumulativeAfholdt, 2)</c>.
    /// The earned term is the UNROUNDED real <see cref="AccrualMath.EarnedToDate"/> (the rounding is
    /// applied ONCE, to the whole sum — matching the handler; a test-local replica that rounded the
    /// earned term first could diverge by a cent on fractional quotas). VACATION quota = 25
    /// (DefaultEntitlementConfigs.cs:71); there is no fraction (ADR-031).
    /// </summary>
    private static decimal ExpectedMonthlyAccrualSaldo(
        string entitlementType, decimal annualQuota, DateOnly ferieaarStart, DateOnly? employmentStart,
        DateOnly monthEnd, decimal carryoverIn, decimal cumulativeAfholdt)
        => Math.Round(
            AccrualMath.EarnedToDate(entitlementType, annualQuota, ferieaarStart, employmentStart, monthEnd, employmentEnd: null)
            + carryoverIn - cumulativeAfholdt, 2);

    /// <summary>
    /// WIRING ONLY, as above. Expected <c>expiring</c> (ADR-030 D9 as amended — period-end disposition projection) for a
    /// MONTHLY_ACCRUAL type, computed the EXACT way the endpoint does (BalanceEndpoints.cs):
    /// <c>Math.Round(Math.Max(0, (earnedAtBoundary + carryoverIn − used − planned) − carryoverMax),
    ///   2)</c> — the amount BEYOND the carryover cap (the complement of the old capped-transferable),
    /// where <c>earnedAtBoundary</c> is the UNROUNDED real <see cref="AccrualMath.EarnedToDate"/> at
    /// the closed-ferieår model boundary.
    /// </summary>
    private static decimal ExpectedExpiring(
        string entitlementType, decimal annualQuota, DateOnly closedFerieaarStart, DateOnly? employmentStart,
        DateOnly boundaryDate, decimal carryoverIn, decimal used, decimal planned, decimal carryoverMax)
    {
        var earnedAtBoundary = AccrualMath.EarnedToDate(
            entitlementType, annualQuota, closedFerieaarStart, employmentStart, boundaryDate, employmentEnd: null);
        var raw = earnedAtBoundary + carryoverIn - used - planned;
        return Math.Round(Math.Max(0m, raw - carryoverMax), 2);
    }

    // ════════════════════════════════════════════════════════════════════════
    // Helpers — token minting (mirrors BalanceSeriesTests).
    // ════════════════════════════════════════════════════════════════════════

    private static string EmployeeBearerToken(string actorId, string orgId)
    {
        var svc = new JwtTokenService(DevJwtSettings());
        return svc.GenerateToken(
            employeeId: actorId,
            name: actorId,
            role: StatsTidRoles.Employee,
            agreementCode: "AC",
            orgId: orgId,
            scopes: new[] { new RoleScope(StatsTidRoles.Employee, orgId, "ORG_ONLY") });
    }

    private static string LeaderBearerToken(string actorId, string scopeOrgId)
    {
        var svc = new JwtTokenService(DevJwtSettings());
        return svc.GenerateToken(
            employeeId: actorId,
            name: actorId,
            role: StatsTidRoles.LocalLeader,
            agreementCode: "AC",
            orgId: scopeOrgId,
            scopes: new[] { new RoleScope(StatsTidRoles.LocalLeader, scopeOrgId, "ORG_ONLY") });
    }

    private static string LocalAdminBearerToken(string actorId, string scopeOrgId)
    {
        var svc = new JwtTokenService(DevJwtSettings());
        return svc.GenerateToken(
            employeeId: actorId,
            name: actorId,
            role: StatsTidRoles.LocalAdmin,
            agreementCode: "AC",
            orgId: scopeOrgId,
            scopes: new[] { new RoleScope(StatsTidRoles.LocalAdmin, scopeOrgId, "ORG_ONLY") });
    }

    private static JwtSettings DevJwtSettings() => new()
    {
        Issuer = "statstid",
        Audience = "statstid",
        SigningKey = DevFallbackSigningKey,
        ExpirationMinutes = 60,
    };

    // ════════════════════════════════════════════════════════════════════════
    // Helpers — DB seeding.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Inserts a brand-new user row WITHOUT creating employee_profiles or user_agreement_codes
    /// rows (the absent-state fixture, used by test 11). Returns the user id.
    /// MUST be called AFTER the last CreateClient() (host boot) to avoid the S31
    /// EmployeeProfileSeeder backfilling a profile row (S63 boot-order lesson).
    /// </summary>
    private async Task InsertBareUserAsync(string userId, string orgId, string agreementCode, string okVersion)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();

        // Ensure the org row exists (EmployeeProfileSeeder requires primary_org_id FK).
        await using (var orgCmd = new NpgsqlCommand(
            """
            INSERT INTO organizations (org_id, org_name, org_type, parent_org_id,
                                       materialized_path, agreement_code, ok_version)
            VALUES (@orgId, @orgName, 'ORGANISATION', NULL, @path, @ac, @ok)
            ON CONFLICT (org_id) DO NOTHING
            """, conn))
        {
            orgCmd.Parameters.AddWithValue("orgId", orgId);
            orgCmd.Parameters.AddWithValue("orgName", $"{orgId} Test Org");
            orgCmd.Parameters.AddWithValue("path", $"/{orgId}/");
            orgCmd.Parameters.AddWithValue("ac", agreementCode);
            orgCmd.Parameters.AddWithValue("ok", okVersion);
            await orgCmd.ExecuteNonQueryAsync();
        }

        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO users (user_id, username, password_hash, display_name, email,
                               primary_org_id, agreement_code, ok_version, is_active)
            VALUES (@u, @u, 'dev-only', @displayName, NULL, @org, @ac, @ok, TRUE)
            ON CONFLICT (user_id) DO NOTHING
            """, conn);
        cmd.Parameters.AddWithValue("u", userId);
        cmd.Parameters.AddWithValue("displayName", $"S65 Graceful Test {userId}");
        cmd.Parameters.AddWithValue("org", orgId);
        cmd.Parameters.AddWithValue("ac", agreementCode);
        cmd.Parameters.AddWithValue("ok", okVersion);
        await cmd.ExecuteNonQueryAsync();

        // The dated organisation row (0001-01-01, NR-P7). "Bare" means no profile and no agreement code.
        await RegressionSeed.SeedOrganisationRowAsync(conn, userId, orgId);
    }

    /// <summary>
    /// Creates a fresh user id and inserts a bare users row (no profiles or agreement-code rows).
    /// Callers must then call <see cref="RegressionSeed.SeedEmployeeAsync"/> separately if they
    /// need the full resolver-required triple. Used to generate a unique id for per-test employees.
    /// </summary>
    private async Task<string> CreateEmployeeAsync(string orgId, string agreementCode, string okVersion)
    {
        var userId = "emp_s65_t" + Guid.NewGuid().ToString("N")[..8];
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();

        // Ensure org row exists (same upsert as RegressionSeed).
        await using (var orgCmd = new NpgsqlCommand(
            """
            INSERT INTO organizations (org_id, org_name, org_type, parent_org_id,
                                       materialized_path, agreement_code, ok_version)
            VALUES (@orgId, @orgName, 'ORGANISATION', NULL, @path, @ac, @ok)
            ON CONFLICT (org_id) DO NOTHING
            """, conn))
        {
            orgCmd.Parameters.AddWithValue("orgId", orgId);
            orgCmd.Parameters.AddWithValue("orgName", $"{orgId} Test Org");
            orgCmd.Parameters.AddWithValue("path", $"/{orgId}/");
            orgCmd.Parameters.AddWithValue("ac", agreementCode);
            orgCmd.Parameters.AddWithValue("ok", okVersion);
            await orgCmd.ExecuteNonQueryAsync();
        }

        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO users (user_id, username, password_hash, display_name, email,
                               primary_org_id, agreement_code, ok_version, is_active)
            VALUES (@u, @u, 'dev-only', @displayName, NULL, @org, @ac, @ok, TRUE)
            ON CONFLICT (user_id) DO NOTHING
            """, conn);
        cmd.Parameters.AddWithValue("u", userId);
        cmd.Parameters.AddWithValue("displayName", $"S65 Test {userId}");
        cmd.Parameters.AddWithValue("org", orgId);
        cmd.Parameters.AddWithValue("ac", agreementCode);
        cmd.Parameters.AddWithValue("ok", okVersion);
        await cmd.ExecuteNonQueryAsync();

        await RegressionSeed.SeedOrganisationRowAsync(conn, userId, orgId);

        return userId;
    }

    /// <summary>
    /// Inserts a single row into <c>absences_projection</c> for the given employee / date /
    /// absence_type / hours. Citation: absences_projection schema at
    /// tests/StatsTid.Tests.Regression/Outbox/ProjectionSchemaTestFixture.cs (now incl. feriedage).
    ///
    /// <para>
    /// <b>S66 / TASK-6607 / ADR-032 D2 — feriedage population.</b> The year-overview
    /// <c>afholdt</c>/<c>saldo</c> reads now SUM the recorded <c>absences_projection.feriedage</c>
    /// column (BalanceEndpoints, TASK-6605) instead of re-deriving <c>hours/7.4</c>. So the seed
    /// MUST populate <c>feriedage</c>. The <paramref name="feriedage"/> parameter DEFAULTS to
    /// <c>null</c> ⇒ <c>ROUND(hours/7.4, 4)</c> (the backfill convention the endpoint falls back to
    /// for null rows), which is byte-identical to the pre-S66 re-derivation — so EVERY existing
    /// full-timer call site (7.4h ⇒ 1.0, 3.7h ⇒ 0.5) is preserved unchanged. New call sites pass an
    /// explicit ADR-032 D1 norm-based value (e.g. a half-timer's 7.4h day ⇒ 2.0).
    /// </para>
    /// </summary>
    private async Task SeedAbsenceProjectionRowAsync(
        string employeeId, DateOnly date, string absenceType, decimal hours, decimal? feriedage = null)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();

        // ADR-032 D2: default feriedage = the backfill convention ROUND(hours/7.4, 4) (preserves
        // every pre-S66 call site byte-for-byte). Computed test-side so the SQL stays parameterized.
        var resolvedFeriedage = feriedage ?? Math.Round(hours / 7.4m, 4, MidpointRounding.AwayFromZero);

        // Citation comments outside the raw SQL string (S64 lesson: comments inside raw strings
        // are sent to Postgres and cause 42601 syntax errors).
        // absences_projection schema: ProjectionSchemaTestFixture.cs (event_id, employee_id, date,
        // absence_type, hours, feriedage, agreement_code, ok_version are required/written here).
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO absences_projection
                (event_id, employee_id, date, absence_type, hours, feriedage,
                 agreement_code, ok_version, occurred_at, actor_id, actor_role, outbox_id)
            VALUES
                (gen_random_uuid(), @emp, @date, @type, @hours, @feriedage,
                 'AC', 'OK24', NOW(), 'test-seed', 'Employee', -1)
            ON CONFLICT (event_id) DO NOTHING
            """, conn);
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("date", date);
        cmd.Parameters.AddWithValue("type", absenceType);
        cmd.Parameters.AddWithValue("hours", hours);
        cmd.Parameters.AddWithValue("feriedage", resolvedFeriedage);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Inserts (or upserts) a single row into <c>work_time_projection</c> for the given employee
    /// / date, holding one clock interval (start-end). Schema: <c>init.sql</c> (the test copy is
    /// tests/StatsTid.Tests.Regression/Outbox/ProjectionSchemaTestFixture.cs:109-125).
    /// </summary>
    private async Task SeedWorkTimeRowAsync(
        string employeeId, DateOnly date, string start, string end)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();

        // Primary key is (employee_id, date) → ON CONFLICT upsert.
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO work_time_projection
                (employee_id, date, intervals, occurred_at, actor_id, actor_role, outbox_id)
            VALUES
                (@emp, @date, @intervals::jsonb, NOW(), 'test-seed', 'Employee', -1)
            ON CONFLICT (employee_id, date)
                DO UPDATE SET intervals = EXCLUDED.intervals
            """, conn);
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("date", date);
        cmd.Parameters.AddWithValue("intervals", $$"""[{"start":"{{start}}","end":"{{end}}"}]""");
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Upserts a row in <c>entitlement_balances</c> for the given employee / type / year.
    /// Used to seed carryoverIn, used, planned values for straddle and disposition (expiring) tests.
    /// Citation: entitlement_balances schema at ProjectionSchemaTestFixture.cs:85-99.
    /// </summary>
    private async Task SeedEntitlementBalanceAsync(
        string employeeId, string entitlementType, int entitlementYear,
        decimal used, decimal planned, decimal carryoverIn)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();

        // Citation: entitlement_balances schema at ProjectionSchemaTestFixture.cs:85-99.
        // Unique on (employee_id, entitlement_type, entitlement_year) — upsert with ON CONFLICT.
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO entitlement_balances
                (balance_id, employee_id, entitlement_type, entitlement_year,
                 total_quota, used, planned, carryover_in, updated_at)
            VALUES
                (gen_random_uuid(), @emp, @type, @year,
                 25, @used, @planned, @carryover, NOW())
            ON CONFLICT (employee_id, entitlement_type, entitlement_year)
                DO UPDATE SET used = EXCLUDED.used, planned = EXCLUDED.planned,
                              carryover_in = EXCLUDED.carryover_in,
                              updated_at = NOW()
            """, conn);
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("type", entitlementType);
        cmd.Parameters.AddWithValue("year", entitlementYear);
        cmd.Parameters.AddWithValue("used", used);
        cmd.Parameters.AddWithValue("planned", planned);
        cmd.Parameters.AddWithValue("carryover", carryoverIn);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Sets <c>users.employment_start_date</c> (the HR-managed hire date the accrual seams thread as
    /// <c>employmentStart</c> into <see cref="AccrualMath.EarnedToDate"/>). Used by the mid-ferieår-hire
    /// BLOCKER-1 test to drive a partial-year accrual where the accrual-window end (31 Aug) and the §21
    /// 31-Dec settlement boundary yield DIFFERENT earned-at-boundary values. Citation:
    /// <c>users.employment_start_date</c> column at init.sql:2656 (S60/ADR-030, NULLABLE DATE).
    /// DIRECT-SQL fixture helper, name coincidence only — NOT a caller of the (S136 Step-5a
    /// DELETED) <c>UserRepository.SetEmploymentStartDateAsync</c>; the repository method had no
    /// test callers.
    /// </summary>
    private async Task SetEmploymentStartDateAsync(string employeeId, DateOnly employmentStart)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "UPDATE users SET employment_start_date = @d WHERE user_id = @u", conn);
        cmd.Parameters.AddWithValue("d", employmentStart);
        cmd.Parameters.AddWithValue("u", employeeId);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// S123 / TASK-12302 — sets <c>users.birth_date</c> (the DOB the SENIOR_DAY age gate reads via
    /// <c>AgeAsOf</c> + the config <c>min_age</c>). Used by the eligibility-gating tests to drive an
    /// eligible (old-enough) vs ineligible (too-young) senior; the ineligible-null case simply
    /// omits this call (RegressionSeed leaves birth_date NULL). Citation:
    /// <c>users.birth_date</c> NULLABLE DATE column at init.sql (S59 / ADR-029).
    /// </summary>
    private async Task SetBirthDateAsync(string employeeId, DateOnly birthDate)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "UPDATE users SET birth_date = @d WHERE user_id = @u", conn);
        cmd.Parameters.AddWithValue("d", birthDate);
        cmd.Parameters.AddWithValue("u", employeeId);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// S81 / TASK-8102 (R2) — sets <c>users.ok_version</c> (the LIVE / today OK version). Used by the
    /// per-month reset_month re-derivation test to make the today key (liveConfig) and the early-2026
    /// operation-date key resolve to DIFFERENT OK versions. Mirrors
    /// <c>DatedQuotaAnchorTests.SetUserOkVersionAsync</c>.
    /// </summary>
    private async Task SetUserOkVersionAsync(string employeeId, string okVersion)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "UPDATE users SET ok_version = @ok WHERE user_id = @e", conn);
        cmd.Parameters.AddWithValue("ok", okVersion);
        cmd.Parameters.AddWithValue("e", employeeId);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// S81 / TASK-8102 (R2) — mutates <c>reset_month</c> on the OPEN (<c>effective_to IS NULL</c>) seed
    /// <c>entitlement_configs</c> row for a (type, agreement, ok) natural key, NO supersession (ADR-021
    /// D5 preserved — this edits the existing key in place, the divergence the divergent-reset_month
    /// state produces in production after an OK change). Mirrors
    /// <c>DatedQuotaAnchorTests.SetEntitlementColumnAsync</c>; the affected-count sentinel catches seed
    /// drift (the open row MUST exist — DefaultEntitlementConfigs seeds 5 types × 3 agreements × 2 OK).
    /// </summary>
    private async Task SetOpenEntitlementResetMonthAsync(
        string entitlementType, string agreementCode, string okVersion, int resetMonth)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            UPDATE entitlement_configs SET reset_month = @v
            WHERE entitlement_type = @t AND agreement_code = @a AND ok_version = @ok AND effective_to IS NULL
            """, conn);
        cmd.Parameters.AddWithValue("v", resetMonth);
        cmd.Parameters.AddWithValue("t", entitlementType);
        cmd.Parameters.AddWithValue("a", agreementCode);
        cmd.Parameters.AddWithValue("ok", okVersion);
        var affected = await cmd.ExecuteNonQueryAsync();
        Assert.Equal(1, affected);
    }

    /// <summary>
    /// Inserts one OPEN (effective_to NULL) <c>local_agreement_profiles</c> row overriding
    /// <c>weekly_norm_hours</c> for the (org, agreement, ok_version) scope (ADR-017 local profile;
    /// ConfigResolutionService overlays it on the central config). <c>effective_from</c> is the
    /// history-covering <c>'0001-01-01'</c> anchor so every date in any year-under-test is covered.
    /// Used by the OK-version-straddle test to make per-day OK resolution produce DIFFERENT
    /// per-side norms WITHOUT touching any global config row (no cross-test contamination).
    /// Citation: local_agreement_profiles schema at init.sql:723-743 (partial-unique index keyed
    /// (org_id, agreement_code, ok_version) WHERE effective_to IS NULL → one open row per OK version).
    /// </summary>
    private async Task SeedLocalAgreementProfileAsync(
        string orgId, string agreementCode, string okVersion, decimal weeklyNormHours)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();

        // The org row must exist first (org_id FK). Upsert it (idempotent).
        await using (var orgCmd = new NpgsqlCommand(
            """
            INSERT INTO organizations (org_id, org_name, org_type, parent_org_id,
                                       materialized_path, agreement_code, ok_version)
            VALUES (@orgId, @orgName, 'ORGANISATION', NULL, @path, @ac, @ok)
            ON CONFLICT (org_id) DO NOTHING
            """, conn))
        {
            orgCmd.Parameters.AddWithValue("orgId", orgId);
            orgCmd.Parameters.AddWithValue("orgName", $"{orgId} Test Org");
            orgCmd.Parameters.AddWithValue("path", $"/{orgId}/");
            orgCmd.Parameters.AddWithValue("ac", agreementCode);
            orgCmd.Parameters.AddWithValue("ok", okVersion);
            await orgCmd.ExecuteNonQueryAsync();
        }

        // Citation comments OUTSIDE the raw SQL string (S64 lesson). created_by is NOT NULL.
        // effective_from is the '0001-01-01' history-covering anchor. ON CONFLICT on the active
        // partial-unique index keeps the seed idempotent per OK version.
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO local_agreement_profiles
                (profile_id, org_id, agreement_code, ok_version,
                 effective_from, effective_to, weekly_norm_hours, created_by, created_at)
            VALUES
                (gen_random_uuid(), @orgId, @ac, @ok,
                 DATE '0001-01-01', NULL, @weekly, 'test-seed', NOW())
            ON CONFLICT (org_id, agreement_code, ok_version) WHERE effective_to IS NULL
                DO UPDATE SET weekly_norm_hours = EXCLUDED.weekly_norm_hours
            """, conn);
        cmd.Parameters.AddWithValue("orgId", orgId);
        cmd.Parameters.AddWithValue("ac", agreementCode);
        cmd.Parameters.AddWithValue("ok", okVersion);
        cmd.Parameters.AddWithValue("weekly", weeklyNormHours);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Inserts (idempotently) one dated <c>employee_profiles</c> row. Mirrors
    /// <c>BalanceSeriesTests.SeedProfileRowAsync</c> shape; used by the Step-7a C1 dated-agreement
    /// pin to give its employee a full-history full-time profile (so the response is fully
    /// populated + 200). Citation: employee_profiles schema at init.sql (Phase 4d). The
    /// <c>(employee_id, effective_from)</c> history is the natural key the resolver reads; ON
    /// CONFLICT DO NOTHING keeps the run-twice seed idempotent.
    /// </summary>
    private async Task SeedEmployeeProfileRowAsync(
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
            ON CONFLICT (employee_id, effective_from) DO NOTHING
            """, conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("f", fraction);
        cmd.Parameters.AddWithValue("from", effectiveFrom);
        cmd.Parameters.AddWithValue("to", (object?)effectiveTo ?? DBNull.Value);
        cmd.Parameters.AddWithValue("v", version);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Inserts (idempotently) one dated <c>user_agreement_codes</c> row. Mirrors the established
    /// <c>BalanceSeriesTests.SeedAgreementCodeAsync</c> / <c>SkemaAccrualCapTests</c> helper exactly,
    /// including its <c>ON CONFLICT (user_id, effective_from) DO UPDATE</c> upsert (the history
    /// unique index, init.sql:563-564) so the run-twice suite stays green. Used by the Step-7a C1
    /// pin to build an agreement-code history that CHANGES between two ferieår: the dated read
    /// <see cref="UserAgreementCodeRepository.GetByUserIdAtAsync"/> applies the end-exclusive
    /// <c>[effective_from, effective_to)</c> predicate (UserAgreementCodeRepository.cs:84-90).
    /// </summary>
    private async Task SeedAgreementCodeRowAsync(
        string employeeId, string agreementCode, DateOnly effectiveFrom, DateOnly? effectiveTo)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO user_agreement_codes
                (assignment_id, user_id, agreement_code, effective_from, effective_to, version)
            VALUES (gen_random_uuid(), @u, @a, @from, @to, 1)
            ON CONFLICT (user_id, effective_from) DO UPDATE
                SET agreement_code = EXCLUDED.agreement_code, effective_to = EXCLUDED.effective_to
            """, conn);
        cmd.Parameters.AddWithValue("u", employeeId);
        cmd.Parameters.AddWithValue("a", agreementCode);
        cmd.Parameters.AddWithValue("from", effectiveFrom);
        cmd.Parameters.AddWithValue("to", (object?)effectiveTo ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Inserts (idempotently) one dated, OPEN <c>entitlement_configs</c> row for the Step-7a C1 pin.
    /// SAFELY SCOPED to a FICTITIOUS agreement code present nowhere else (entitlement_configs /
    /// CentralAgreementConfigs / any other test), so a NEW natural-key row CANNOT collide with any
    /// row another test reads (the S64 shared-state lesson). The seeded row is always OPEN
    /// (<c>effective_to NULL</c>), so the ON CONFLICT target is the OPEN partial-unique index
    /// (entitlement_type, agreement_code, ok_version) WHERE effective_to IS NULL (init.sql:1368-1370)
    /// — mirrors <see cref="SeedLocalAgreementProfileAsync"/>. On re-run that index matches the prior
    /// open row → DO UPDATE to the same values keeps the seed additive + idempotent. (Targeting the
    /// history index (…, effective_from) instead would mis-fire on the SECOND run: an identical open
    /// row violates BOTH indexes and Postgres reports the open partial index first.) version defaults
    /// to 1. Citation comments are OUTSIDE the raw SQL string (S64 42601 lesson).
    /// </summary>
    private async Task SeedDatedEntitlementConfigAsync(
        string entitlementType, string agreementCode, string okVersion,
        decimal annualQuota, string accrualModel, int resetMonth, decimal carryoverMax,
        DateOnly effectiveFrom)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO entitlement_configs
                (config_id, entitlement_type, agreement_code, ok_version,
                 annual_quota, accrual_model, reset_month, carryover_max,
                 pro_rate_by_part_time, is_per_episode, min_age, description,
                 effective_from, effective_to, version)
            VALUES
                (gen_random_uuid(), @type, @ac, @ok,
                 @quota, @accrual, @reset, @carryover,
                 FALSE, FALSE, NULL, @description,
                 @from, NULL, 1)
            ON CONFLICT (entitlement_type, agreement_code, ok_version) WHERE effective_to IS NULL
                DO UPDATE SET annual_quota = EXCLUDED.annual_quota,
                    accrual_model = EXCLUDED.accrual_model,
                    reset_month = EXCLUDED.reset_month,
                    carryover_max = EXCLUDED.carryover_max
            """, conn);
        cmd.Parameters.AddWithValue("type", entitlementType);
        cmd.Parameters.AddWithValue("ac", agreementCode);
        cmd.Parameters.AddWithValue("ok", okVersion);
        cmd.Parameters.AddWithValue("quota", annualQuota);
        cmd.Parameters.AddWithValue("accrual", accrualModel);
        cmd.Parameters.AddWithValue("reset", resetMonth);
        cmd.Parameters.AddWithValue("carryover", carryoverMax);
        cmd.Parameters.AddWithValue("description", $"Step-7a C1 pin — {agreementCode} {entitlementType}");
        cmd.Parameters.AddWithValue("from", effectiveFrom);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Counts Mon–Fri weekdays in the given calendar month (mirrors the endpoint's weekend-=0
    /// per-day norm rule). Returned as a decimal for direct use in exact norm-hours arithmetic.
    /// </summary>
    private static decimal CountWeekdays(int year, int month)
    {
        var days = DateTime.DaysInMonth(year, month);
        var count = 0;
        for (var d = new DateOnly(year, month, 1); d <= new DateOnly(year, month, days); d = d.AddDays(1))
        {
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                count++;
        }
        return count;
    }
}

// ════════════════════════════════════════════════════════════════════════
// Fixed TimeProvider — overrides TimeProvider.System in the WAF test host.
// ════════════════════════════════════════════════════════════════════════

