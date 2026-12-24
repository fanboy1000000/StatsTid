using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StatsTid.Tests.Regression.TestSupport;
using StatsTid.Auth;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;

namespace StatsTid.Tests.Regression.EmployeeProfile;

/// <summary>
/// S61 / TASK-6102 / ADR-030 — HTTP-level regression for the read-only accrual-curve endpoint
/// <c>GET /api/balance/{employeeId}/series?year={int}&amp;month={int}</c> (compute-on-read).
/// (Curve semantics updated S63 / TASK-6304 / ADR-031 — see the cumulative-accrual bullet.)
///
/// <para>Uses the WAF&lt;Program&gt; in-process harness (<see cref="StatsTidWebApplicationFactory"/>)
/// + per-test Postgres testcontainer, the same shape as
/// <see cref="EmployeeProfileLifecycleTests"/>. Unlike the Skema POST guards, the <c>/series</c>
/// endpoint never hops to the rule engine — it only reads <c>entitlement_configs</c>, the live
/// <c>users</c> row, the dated <c>user_agreement_codes</c>, and the dated
/// <c>employee_profiles</c> via the resolver — so NO rule-engine stub is required.</para>
///
/// <para>Pins (per the TASK-6106 validation criteria):</para>
/// <list type="bullet">
///   <item><description><b>Shape</b> — series contains ONLY VACATION + SPECIAL_HOLIDAY (the two
///   MONTHLY_ACCRUAL types); no IMMEDIATE types (CARE_DAY/CHILD_SICK/SENIOR_DAY). Each entry has
///   12 month-end points across the September ferieår; <c>annualQuota</c> /
///   <c>entitlementYear</c> / <c>ferieaarStart</c> correct.</description></item>
///   <item><description><b>Server-derived ferieår + month-end from params</b> — the curve depends
///   only on the <c>(year, month)</c> query (server-derived ferieår, server-built month-ends),
///   NOT on the wall clock. A request for a past month produces a past ferieår.</description></item>
///   <item><description><b>Reconciliation</b> — the point whose month == the requested month is
///   byte-identical to <c>/summary</c>'s <c>earned</c> for the same key.</description></item>
///   <item><description><b>Flat, fraction-INDEPENDENT accrual — trivially monotonic</b> (S63 /
///   TASK-6304 / ADR-031, supersedes the S62 ADR-030 D8 fraction-weighted model) — each point's
///   <c>earned</c> is counted by the day via <c>AccrualMath.EarnedToDate</c> (VACATION: 2.08 a
///   whole month, 0.07 a day in a part month, twelve whole months exactly 25), which takes no
///   fraction; the part-time fraction NEVER enters the day-count (Ferieloven §5 stk.1). Three consequences are pinned: the curve is <b>fraction-independent</b> — a
///   part-timer's 12 earned values are byte-identical to a full-timer's, so a mid-ferieår fraction
///   change does NOT bend the curve (the S62 boundary bend is GONE); it is
///   <b>selection-independent</b> — it does not depend on the requested month, so requesting Oct
///   2025 vs Mar 2026 yields IDENTICAL 12 earned values (only <c>isSelected</c> moves); and it is
///   <b>monotonic non-decreasing</b> — eleven steps of 2.08 and a last one of 2.12
///   (mid-ferieår hires start at 0 until the accrual start, ADR-030 D6, then only rise). The
///   selected point still reconciles byte-for-byte with <c>/summary</c>'s <c>earned</c>.
///   </description></item>
///   <item><description><b>Auth</b> — an Employee reading ANOTHER employee's series ⇒ 403; a
///   leader out of org scope ⇒ 403; in-scope ⇒ 200.</description></item>
///   <item><description><b>Profile-less graceful</b> — an employee with no employee_profiles row
///   ⇒ 200 (fraction-1.0 fallback), no 500 (ADR-023 D3).</description></item>
/// </list>
/// </summary>
[Trait("Category", "Docker")]
public sealed class BalanceSeriesTests : IAsyncLifetime
{
    private const string DevFallbackSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";

    // Seeded employee (init.sql): emp001, STY01 (/MIN01/STY01/), AC, OK24. The EmployeeProfileSeeder
    // + UserAgreementCodeBackfillSeeder backfill a live profile + agreement row at CreateClient time.
    private const string Emp001 = "emp001";
    private const string Emp001OrgId = "STY01";

    // VACATION + SPECIAL_HOLIDAY reset in September (reset_month 9). A request for Oct 2025 (>= 9)
    // resolves to ferieår 2025 (1 Sep 2025); a request for Mar 2026 (< 9) also resolves to 2025.
    // We query a fully-PAST ferieår so all 12 month-ends are historical and wall-clock-independent.
    private const int QueryYear = 2025;
    private const int QueryMonth = 10; // October 2025 → ferieår 2025

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        // The leaver job is off: it would switch the C-8 leaver off mid-test (wall clock).
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString, withoutLeaverJob: true);
        // CreateClient triggers Program.cs host build → seeders backfill emp001's live profile +
        // agreement-code rows.
        _ = _factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    // ════════════════════════════════════════════════════════════════════════
    // Shape — MONTHLY_ACCRUAL-only, 12 September-ferieår month-end points.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// The series contains EXACTLY the two MONTHLY_ACCRUAL types (VACATION + SPECIAL_HOLIDAY) and
    /// no IMMEDIATE types. Each entry carries 12 points whose <c>monthEnd</c> dates are the
    /// month-ends of the September 2025 ferieår (Sep 2025 … Aug 2026), with the correct
    /// <c>annualQuota</c> / <c>entitlementYear</c> / <c>ferieaarStart</c>.
    /// </summary>
    [Fact]
    public async Task Series_ContainsOnlyMonthlyAccrualTypes_With12SeptemberFerieaarPoints()
    {
        var client = EmployeeClient(Emp001);

        var body = await GetSeriesAsync(client, Emp001, QueryYear, QueryMonth);
        var series = body.GetProperty("series").EnumerateArray().ToList();

        var types = series.Select(s => s.GetProperty("type").GetString()).ToHashSet();
        Assert.Equal(new HashSet<string?> { "VACATION", "SPECIAL_HOLIDAY" }, types);
        // Explicitly assert the IMMEDIATE types are absent.
        Assert.DoesNotContain("CARE_DAY", types);
        Assert.DoesNotContain("CHILD_SICK", types);
        Assert.DoesNotContain("SENIOR_DAY", types);

        foreach (var entry in series)
        {
            var type = entry.GetProperty("type").GetString();

            // S80 / TASK-8001 (ADR-033 Slice 2, R1/R2 — D11): the two MONTHLY_ACCRUAL types now have
            // DIFFERENT geometries. VACATION keeps the Sep–Aug ferieår (reset_month 9); SPECIAL_HOLIDAY
            // accrues on the CALENDAR year (Cirkulære 021-24 §12) and is TAKEN the following May–Apr,
            // so an Oct-2025 query resolves SPECIAL_HOLIDAY to ACCRUAL year 2024 (the May–Dec head of
            // its taking window maps to T−1), and the curve renders that 2024 Jan–Dec accrual.
            DateOnly accrualStart;
            int expectedEntYear;
            if (type == "VACATION")
            {
                accrualStart = new DateOnly(2025, 9, 1);
                expectedEntYear = 2025;
            }
            else // SPECIAL_HOLIDAY
            {
                accrualStart = new DateOnly(2024, 1, 1);
                expectedEntYear = 2024;
            }

            Assert.Equal(accrualStart.ToString("yyyy-MM-dd"), entry.GetProperty("ferieaarStart").GetString());
            Assert.Equal(expectedEntYear, entry.GetProperty("entitlementYear").GetInt32());

            var expectedQuota = type == "VACATION" ? 25m : 5m;
            Assert.Equal(expectedQuota, entry.GetProperty("annualQuota").GetDecimal());

            var points = entry.GetProperty("points").EnumerateArray().ToList();
            Assert.Equal(12, points.Count);

            // The 12 month-ends are exactly the accrual months from accrualStart, each on its true last day.
            var expectedMonthEnds = Enumerable.Range(0, 12)
                .Select(i => accrualStart.AddMonths(i))
                .Select(d => (string?)new DateOnly(d.Year, d.Month, DateTime.DaysInMonth(d.Year, d.Month))
                    .ToString("yyyy-MM-dd"))
                .ToList();
            var actualMonthEnds = points.Select(p => p.GetProperty("monthEnd").GetString()).ToList();
            Assert.Equal(expectedMonthEnds, actualMonthEnds);

            // The selected ("now") point is the requested month (October 2025) WHEN it falls inside the
            // curve. For VACATION (Sep 2025–Aug 2026 curve) Oct 2025 is point 2 ⇒ exactly one selected.
            // For SPECIAL_HOLIDAY the curve is the 2024 ACCRUAL year, which does NOT contain Oct 2025 —
            // the query is in the taking window, after accrual completed — so NO point is selected (the
            // curve shows when the days were EARNED, not when you query). Both are correct under D11.
            var selected = points.Where(p => p.GetProperty("isSelected").GetBoolean()).ToList();
            if (type == "VACATION")
            {
                Assert.Single(selected);
                Assert.Equal("2025-10-31", selected[0].GetProperty("monthEnd").GetString());
            }
            else
            {
                Assert.Empty(selected); // SPECIAL_HOLIDAY: Oct 2025 is outside the 2024 accrual curve.
            }
        }
    }

    /// <summary>
    /// The curve is a pure function of the <c>(year, month)</c> query, NOT the wall clock. Two
    /// requests for two different past months that both resolve to the SAME September ferieår
    /// (Oct 2025 and Mar 2026 both → ferieår 2025) return identical <c>earned</c> values per
    /// month-end — only the <c>isSelected</c> flag moves. This is the determinism property
    /// (priority #2/#4): re-deriving the curve never depends on "today".
    /// </summary>
    [Fact]
    public async Task Series_DerivedFromQueryParams_NotWallClock_SameFerieaarSameCurve()
    {
        var client = EmployeeClient(Emp001);

        var octBody = await GetSeriesAsync(client, Emp001, 2025, 10); // ferieår 2025, now = Oct
        var marBody = await GetSeriesAsync(client, Emp001, 2026, 3);  // ferieår 2025, now = Mar

        var octVac = VacationPoints(octBody);
        var marVac = VacationPoints(marBody);

        // Same ferieår window ⇒ same 12 month-ends and same earned values.
        Assert.Equal(
            octVac.Select(p => p.GetProperty("monthEnd").GetString()),
            marVac.Select(p => p.GetProperty("monthEnd").GetString()));
        Assert.Equal(
            octVac.Select(p => p.GetProperty("earned").GetDecimal()),
            marVac.Select(p => p.GetProperty("earned").GetDecimal()));

        // Only the selected point differs (Oct vs Mar).
        Assert.Equal("2025-10-31",
            octVac.Single(p => p.GetProperty("isSelected").GetBoolean()).GetProperty("monthEnd").GetString());
        Assert.Equal("2026-03-31",
            marVac.Single(p => p.GetProperty("isSelected").GetBoolean()).GetProperty("monthEnd").GetString());
    }

    // ════════════════════════════════════════════════════════════════════════
    // Reconciliation — the selected point == /summary's earned for the same key.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// The series point at the requested month is byte-identical to <c>/summary</c>'s VACATION
    /// <c>earned</c> for the same <c>(employeeId, year, month)</c> — the two seams share the same
    /// month-end as-of, the same dated profile, the same <see cref="AccrualMath"/> call, and the
    /// same <c>Math.Round(., 2)</c>. We call BOTH endpoints and assert equality.
    /// </summary>
    [Fact]
    public async Task Series_SelectedPoint_ReconcilesWith_SummaryEarned()
    {
        var client = EmployeeClient(Emp001);

        var seriesBody = await GetSeriesAsync(client, Emp001, QueryYear, QueryMonth);
        var selectedEarned = VacationPoints(seriesBody)
            .Single(p => p.GetProperty("isSelected").GetBoolean())
            .GetProperty("earned").GetDecimal();

        var summaryRsp = await client.GetAsync(
            $"/api/balance/{Emp001}/summary?year={QueryYear}&month={QueryMonth}");
        summaryRsp.EnsureSuccessStatusCode();
        var summaryBody = await summaryRsp.Content.ReadFromJsonAsync<JsonElement>();
        var summaryVacationEarned = summaryBody.GetProperty("entitlements").EnumerateArray()
            .Single(e => e.GetProperty("type").GetString() == "VACATION")
            .GetProperty("earned").GetDecimal();

        Assert.Equal(summaryVacationEarned, selectedEarned);
    }

    /// <summary>
    /// S63 / TASK-6304 / ADR-031 — fraction-INDEPENDENCE at the <c>/summary</c> seam: a CONSTANT
    /// 50%-time employee's <c>earned</c> for VACATION (and SPECIAL_HOLIDAY) is byte-identical to the
    /// FULL-TIME flat expectation — i.e. exactly what
    /// an otherwise-identical full-time employee would get. This is the direct part-time==full-time
    /// proof at the summary seam (Ferieloven §5 stk.1: the day-count never scales by fraction). The
    /// <c>/series</c> == full-time case is covered by
    /// <see cref="Series_MidFerieaarPartTimeChange_CurveIsFlat_FractionIndependent_AndSelectionIndependent"/>
    /// and <see cref="Series_SelectedPoint_FractionChangeSeed_DoesNotBendEitherSeam_ReconcilesWith_SummaryEarned"/>.
    /// </summary>
    [Fact]
    public async Task Summary_HalfTimeEmployee_EarnedEqualsFullTimeFlat_FractionIndependent()
    {
        // Fresh employee seeded at a CONSTANT 0.5 fraction across all of history (whole-ferieår),
        // employment_start NULL ⇒ accrual starts at the ferieår start.
        var employeeId = await CreateUserAsync(orgId: Emp001OrgId, agreementCode: "AC");
        await SeedAgreementCodeAsync(employeeId, "AC", effectiveFrom: new DateOnly(1, 1, 1), effectiveTo: null);
        await SeedProfileRowAsync(employeeId, fraction: 0.500m,
            effectiveFrom: new DateOnly(1, 1, 1), effectiveTo: null, version: 1);

        var client = EmployeeClient(employeeId);

        // October 2025 = month 2 of the September 2025 ferieår for VACATION ⇒ full-time flat earned
        // = Sep + Oct, 2 × 2.08 = 4.16. S80 / TASK-8001 (D11): SPECIAL_HOLIDAY now accrues on the CALENDAR year and
        // is TAKEN the following May–Apr, so the Oct-2025 query resolves it to ACCRUAL year 2024, which
        // is FULLY accrued by Oct 2025 (12+ months from 1 Jan 2024) ⇒ earned = full 5 d. The
        // fraction-INDEPENDENCE proof still holds (5, not 0.5×5).
        var vacationEarned = await GetSummaryEarnedAsync(client, employeeId, QueryYear, QueryMonth, "VACATION");
        var specialEarned = await GetSummaryEarnedAsync(client, employeeId, QueryYear, QueryMonth, "SPECIAL_HOLIDAY");

        Assert.Equal(4.16m, vacationEarned);                         // == full-time, NOT 0.5×
        Assert.Equal(5m, specialEarned);                             // fully accrued (accrual year 2024), == full-time
    }

    /// <summary>
    /// S63 / ADR-031 — a mid-ferieår fraction-change seed bends NEITHER seam. The existing base
    /// reconciliation test covers only the constant-fraction emp001; this one seeds the superseded
    /// employee (full-time [.., 2026-01-01) then 0.5 [2026-01-01, NULL)) and asserts that BOTH
    /// <c>/series</c> (the SELECTED point for a month AFTER the change, Mar 2026) AND <c>/summary</c>
    /// for the SAME <c>(employee, 2026, 3)</c> are FRACTION-INDEPENDENT: each equals the FULL-TIME
    /// flat figure (the 0.5 from January does not discount either surface), and the two reconcile
    /// byte-identically (both call <c>AccrualMath.EarnedToDate</c> with no fraction,
    /// the same month-end as-of, and the same display rounding, so they cannot diverge).
    /// </summary>
    [Fact]
    public async Task Series_SelectedPoint_FractionChangeSeed_DoesNotBendEitherSeam_ReconcilesWith_SummaryEarned()
    {
        var employeeId = await CreateUserAsync(orgId: Emp001OrgId, agreementCode: "AC");
        await SeedAgreementCodeAsync(employeeId, "AC", effectiveFrom: new DateOnly(1, 1, 1), effectiveTo: null);
        await SeedProfileRowAsync(employeeId, fraction: 1.000m,
            effectiveFrom: new DateOnly(1, 1, 1), effectiveTo: new DateOnly(2026, 1, 1), version: 1);
        await SeedProfileRowAsync(employeeId, fraction: 0.500m,
            effectiveFrom: new DateOnly(2026, 1, 1), effectiveTo: null, version: 2);

        var client = EmployeeClient(employeeId);

        // Mar 2026 month-end (2026-03-31) sits AFTER the fraction drop. Under ADR-031 the flat
        // day-count ignores the 0.5 — neither seam bends, so both equal the full-time figure.
        var seriesBody = await GetSeriesAsync(client, employeeId, 2026, 3);
        var selectedEarned = VacationPoints(seriesBody)
            .Single(p => p.GetProperty("isSelected").GetBoolean())
            .GetProperty("earned").GetDecimal();

        var summaryVacationEarned = await GetSummaryVacationEarnedAsync(client, employeeId, 2026, 3);

        // Mar 2026 = month 7 of the September 2025 ferieår (Sep,Oct,Nov,Dec,Jan,Feb,Mar) ⇒ the
        // full-time flat earned = 7 × 2.08. The fraction change does NOT bend it.
        const decimal fullTimeFlat = 14.56m;
        Assert.Equal(fullTimeFlat, selectedEarned);    // /series ignores the fraction
        Assert.Equal(fullTimeFlat, summaryVacationEarned); // /summary ignores the fraction
        Assert.Equal(summaryVacationEarned, selectedEarned); // and they reconcile byte-for-byte
    }

    /// <summary>
    /// S63 / ADR-031 — DETERMINISM / replay: a later fraction change must NOT retroactively alter
    /// <c>earned</c> for an EARLIER as-of. For the superseded employee (full-time [.., 2026-01-01)
    /// then 0.5 [2026-01-01, NULL)) the selected point for Dec 2025 (month-end 2025-12-31) is the
    /// flat 4-accrual-month value — Sep..Dec = 4 whole months — <c>4 × 2.08 = 8.32</c>. Under
    /// ADR-031 this holds for BOTH reasons: the as-of clamps months-elapsed to 4 (the Jan→Aug months
    /// are after this as-of), AND the flat day-count ignores the part-time fraction entirely, so the
    /// later 0.5 supersession could not have discounted the past even at a later as-of.
    /// </summary>
    [Fact]
    public async Task Series_PastAsOf_UnaffectedByLaterFractionChange_DeterministicReplay()
    {
        var employeeId = await CreateUserAsync(orgId: Emp001OrgId, agreementCode: "AC");
        await SeedAgreementCodeAsync(employeeId, "AC", effectiveFrom: new DateOnly(1, 1, 1), effectiveTo: null);
        await SeedProfileRowAsync(employeeId, fraction: 1.000m,
            effectiveFrom: new DateOnly(1, 1, 1), effectiveTo: new DateOnly(2026, 1, 1), version: 1);
        await SeedProfileRowAsync(employeeId, fraction: 0.500m,
            effectiveFrom: new DateOnly(2026, 1, 1), effectiveTo: null, version: 2);

        var client = EmployeeClient(employeeId);

        // Dec 2025 → ferieår 2025; selected month-end 2025-12-31 is month 4 (Sep,Oct,Nov,Dec) at 1.0.
        var seriesBody = await GetSeriesAsync(client, employeeId, 2025, 12);
        var decEarned = VacationPoints(seriesBody)
            .Single(p => p.GetProperty("isSelected").GetBoolean())
            .GetProperty("earned").GetDecimal();

        // Full-time cumulative through Dec (4 months) — the later 0.5 does NOT discount the past.
        Assert.Equal(8.32m, decEarned); // 4 × 2.08
    }

    // ════════════════════════════════════════════════════════════════════════
    // Flat, fraction-INDEPENDENT accrual (S63 / ADR-031, supersedes ADR-030 D8) —
    // the curve is eleven steps of 2.08 and a last one of 2.12 regardless of any mid-ferieår
    // part-time change; selection-INDEPENDENT and trivially monotonic. A
    // part-timer's curve is byte-identical to a full-timer's (Ferieloven §5).
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Seed a fresh employee with a DATED part-time supersession mid-ferieår: full-time
    /// (fraction 1.0) for [ferieår start, 1 Jan 2026), then half-time (0.5) from 1 Jan 2026.
    /// Under FLAT, fraction-independent accrual (S63 / ADR-031, which SUPERSEDES the S62 ADR-030 D8
    /// per-month fraction-weighting) point n is n × 2.08 and the twelfth is exactly 25
    /// (<c>AccrualMath.EarnedToDate</c> takes no fraction) — the
    /// part-time fraction NEVER enters the day-count (Ferieloven §5 stk.1). Two properties hold:
    ///
    /// <list type="bullet">
    ///   <item><description><b>Curve is FLAT — no bend</b> — the 12-point curve is identical to a
    ///   full-timer's. The S62 Dec→Jan "bend" at the fraction boundary is GONE — the mid-ferieår 0.5
    ///   supersession does not change a single point. We assert the twelve literals a full-time
    ///   employee would get.</description></item>
    ///   <item><description><b>Selection-independent</b> — the curve does not depend on the requested
    ///   month at all. Requesting Oct 2025 vs Mar 2026 yields IDENTICAL 12 <c>earned</c> values;
    ///   only <c>isSelected</c> moves.</description></item>
    /// </list>
    /// </summary>
    [Fact]
    public async Task Series_MidFerieaarPartTimeChange_CurveIsFlat_FractionIndependent_AndSelectionIndependent()
    {
        // Fresh employee in emp001's org (STY01, AC, OK24) with NO seeded profile/agreement rows.
        var employeeId = await CreateUserAsync(orgId: Emp001OrgId, agreementCode: "AC");

        // Dated agreement code covering the WHOLE ferieår (so the resolver does not fail-loud on a
        // missing user_agreement_codes row — it would otherwise throw EmployeeProfileNotFoundException
        // and the endpoint would gracefully fall back to fraction 1.0, masking the seeded fraction).
        await SeedAgreementCodeAsync(employeeId, "AC", effectiveFrom: new DateOnly(1, 1, 1), effectiveTo: null);

        // Predecessor profile: full-time [0001-01-01, 2026-01-01).
        await SeedProfileRowAsync(employeeId, fraction: 1.000m,
            effectiveFrom: new DateOnly(1, 1, 1), effectiveTo: new DateOnly(2026, 1, 1), version: 1);
        // Successor (live) profile: half-time [2026-01-01, NULL). Under ADR-031 this 0.5 does NOT
        // bend the curve — the flat day-count ignores it; it is seeded to PROVE that independence.
        await SeedProfileRowAsync(employeeId, fraction: 0.500m,
            effectiveFrom: new DateOnly(2026, 1, 1), effectiveTo: null, version: 2);

        var client = EmployeeClient(employeeId);

        // ── Selection-independence: Oct 2025 (full-time side) and Mar 2026 (half-time side) yield
        //    IDENTICAL earned curves. Only the isSelected flag differs. ──
        var octBody = await GetSeriesAsync(client, employeeId, 2025, 10);
        var marBody = await GetSeriesAsync(client, employeeId, 2026, 3);
        var octEarned = VacationPoints(octBody).Select(p => p.GetProperty("earned").GetDecimal()).ToList();
        var marEarned = VacationPoints(marBody).Select(p => p.GetProperty("earned").GetDecimal()).ToList();
        Assert.Equal(12, octEarned.Count);
        Assert.Equal(octEarned, marEarned); // selection-independent

        // Confirm the selected month differs even though the earned curve does not.
        Assert.Equal("2025-10-31",
            VacationPoints(octBody).Single(p => p.GetProperty("isSelected").GetBoolean()).GetProperty("monthEnd").GetString());
        Assert.Equal("2026-03-31",
            VacationPoints(marBody).Single(p => p.GetProperty("isSelected").GetBoolean()).GetProperty("monthEnd").GetString());

        // ── Flat truth: the full-time curve. Point n = n × 2.08 for n up to 11; twelve whole months
        //    are exactly the quota, 25. The 0.5 supersession from index 4 (January) does NOT discount
        //    any point — no bend (ADR-031). ──
        Assert.Equal(
            new[] { 2.08m, 4.16m, 6.24m, 8.32m, 10.40m, 12.48m, 14.56m, 16.64m, 18.72m, 20.80m, 22.88m, 25.00m },
            octEarned);
        AssertMonotonicNonDecreasing(octEarned);
    }

    /// <summary>
    /// Regression guard for the S61 Step-7a BLOCKER: the accrual curve must be MONOTONIC
    /// non-decreasing for EVERY MONTHLY_ACCRUAL series, regardless of any mid-ferieår part-time
    /// change. The original per-point-fraction implementation produced a DROP (e.g. full-time
    /// Sep–Dec then 0.5 from Jan: Dec ≈ 8.33 then Jan ≈ 5.21). We seed exactly that supersession
    /// and assert no point is below its predecessor for every type in the series.
    ///
    /// <para>History note: S61 first restored monotonicity by projecting ONE (selected-month)
    /// fraction across all 12 points; S62 / ADR-030 D8 replaced that with cumulative per-month
    /// fraction-weighted accrual (monotonic by construction but with a boundary bend). S63 / ADR-031
    /// SUPERSEDED both with the FLAT, fraction-independent day-count (ADR-031; counted by the day,
    /// with no fraction input): non-negative steps, so the curve is monotonic
    /// trivially and has NO bend at the fraction boundary — the part-timer's curve == a full-timer's.
    /// This invariant therefore still holds (now even more strongly), so this guard is unchanged.</para>
    /// </summary>
    [Fact]
    public async Task Series_PartTimeDropMidFerieaar_CurveIsMonotonicNonDecreasing()
    {
        var employeeId = await CreateUserAsync(orgId: Emp001OrgId, agreementCode: "AC");
        await SeedAgreementCodeAsync(employeeId, "AC", effectiveFrom: new DateOnly(1, 1, 1), effectiveTo: null);
        // Full-time [.., 2026-01-01), then HALF-time [2026-01-01, NULL) — a mid-ferieår DROP in
        // terms that the old per-point model turned into a dropping (non-monotonic) curve.
        await SeedProfileRowAsync(employeeId, fraction: 1.000m,
            effectiveFrom: new DateOnly(1, 1, 1), effectiveTo: new DateOnly(2026, 1, 1), version: 1);
        await SeedProfileRowAsync(employeeId, fraction: 0.500m,
            effectiveFrom: new DateOnly(2026, 1, 1), effectiveTo: null, version: 2);

        var client = EmployeeClient(employeeId);
        // Request a month-end in the LATER (half-time) regime — the side on which the old model
        // produced the drop relative to the earlier full-time months.
        var body = await GetSeriesAsync(client, employeeId, 2026, 3);

        foreach (var entry in body.GetProperty("series").EnumerateArray())
        {
            var earned = entry.GetProperty("points").EnumerateArray()
                .Select(p => p.GetProperty("earned").GetDecimal()).ToList();
            Assert.Equal(12, earned.Count);
            AssertMonotonicNonDecreasing(earned);
        }
    }

    /// <summary>Asserts <c>points[i+1] &gt;= points[i]</c> for the whole curve (accrued vacation
    /// must never decrease — the S61 Step-7a invariant).</summary>
    private static void AssertMonotonicNonDecreasing(IReadOnlyList<decimal> earned)
    {
        for (var i = 1; i < earned.Count; i++)
            Assert.True(earned[i] >= earned[i - 1],
                $"Curve must be monotonic non-decreasing, but earned[{i}]={earned[i]} < earned[{i - 1}]={earned[i - 1]}.");
    }

    // ════════════════════════════════════════════════════════════════════════
    // Auth — self-only for Employee; org-scope for leaders.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>An Employee reading ANOTHER employee's series ⇒ 403 (employee-self equality).</summary>
    [Fact]
    public async Task Series_EmployeeReadingAnotherEmployee_Forbidden403()
    {
        // emp002 token reading emp001's series.
        var otherEmployee = EmployeeClient("emp002");
        var rsp = await otherEmployee.GetAsync(
            $"/api/balance/{Emp001}/series?year={QueryYear}&month={QueryMonth}");
        Assert.Equal(HttpStatusCode.Forbidden, rsp.StatusCode);
    }

    /// <summary>
    /// A leader scoped to a DISJOINT org subtree (STY05 = /MIN02/STY05/) reading emp001
    /// (/MIN01/STY01/) ⇒ 403 (OrgScopeValidator: scope does not cover target org).
    /// </summary>
    [Fact]
    public async Task Series_LeaderOutOfOrgScope_Forbidden403()
    {
        var outOfScopeLeader = LeaderClient("mgr_oos", scopeOrg: "STY05");
        var rsp = await outOfScopeLeader.GetAsync(
            $"/api/balance/{Emp001}/series?year={QueryYear}&month={QueryMonth}");
        Assert.Equal(HttpStatusCode.Forbidden, rsp.StatusCode);
    }

    /// <summary>
    /// A leader scoped to STY01 (= emp001's org, /MIN01/STY01/) with ORG_ONLY (S93 flat role-scope) ⇒ 200,
    /// and gets the same MONTHLY_ACCRUAL-only shape.
    /// </summary>
    [Fact]
    public async Task Series_LeaderInOrgScope_Allowed200()
    {
        var inScopeLeader = LeaderClient("mgr_is", scopeOrg: Emp001OrgId);
        var rsp = await inScopeLeader.GetAsync(
            $"/api/balance/{Emp001}/series?year={QueryYear}&month={QueryMonth}");
        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);

        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        var types = body.GetProperty("series").EnumerateArray()
            .Select(s => s.GetProperty("type").GetString()).ToHashSet();
        Assert.Equal(new HashSet<string?> { "VACATION", "SPECIAL_HOLIDAY" }, types);
    }

    // ════════════════════════════════════════════════════════════════════════
    // Profile-less graceful — no employee_profiles row ⇒ 200 (fraction 1.0), no 500.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// An employee with NO <c>employee_profiles</c> row at all: the resolver returns null at every
    /// point and the endpoint falls back to fraction 1.0 (ADR-023 D3 graceful), returning 200 with
    /// a full-time curve — never a 500. The selected point equals the full-time earned-to-date.
    /// </summary>
    [Fact]
    public async Task Series_ProfilelessEmployee_FallsBackToFractionOne_Returns200()
    {
        // Fresh employee with NO profile row (and no agreement-code row either — the resolver
        // returns null on the missing employee_profiles JOIN BEFORE the agreement-code lookup,
        // so this is the clean "no dated profile" graceful path, fraction 1.0).
        var employeeId = await CreateUserAsync(orgId: Emp001OrgId, agreementCode: "AC");

        var client = EmployeeClient(employeeId);
        var rsp = await client.GetAsync(
            $"/api/balance/{employeeId}/series?year={QueryYear}&month={QueryMonth}");
        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);

        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        var selectedEarned = VacationPoints(body)
            .Single(p => p.GetProperty("isSelected").GetBoolean())
            .GetProperty("earned").GetDecimal();

        // October = month 2 of the ferieår ⇒ full-time earned = 2 × 2.08.
        Assert.Equal(4.16m, selectedEarned);
    }

    // ════════════════════════════════════════════════════════════════════════
    // Vacation by the day (C-5, C-8): the card and the curve on literal figures.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// C-5 (QUAL-360), card and curve. Hired 1 July 2025: særlige feriedage earned in calendar 2025 are
    /// taken from 1 May 2026. Before May 2026 the taking period belongs to accrual year 2024, before the
    /// hire: 0. From May 2026 accrual year 2025 holds July to December, 6 × 0.42 = 2.52. The vacation
    /// card in the same month reads 9 whole months (September to May) × 2.08 = 18.72, a different figure.
    ///
    /// <para>Red conditions: today's code counts the months from the hire date, whatever the accrual year:
    /// December 2025 "Expected: 0, Actual: 2.50"; April 2026 "Actual: 4.17"; May 2026 "Actual: 4.58";
    /// the curve differs from August on (0.83 for 0.84, the last point 2.50 for 2.52).</para>
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task SpecialHolidayHiredJuly2025_CardAndCurve_ZeroBeforeMay2026_Then2Point52()
    {
        var employeeId = await SeedWindowedEmployeeAsync(start: new DateOnly(2025, 7, 1), end: null);
        var client = FixedClockClient(employeeId);

        var december = await GetSummaryEarnedAsync(client, employeeId, 2025, 12, "SPECIAL_HOLIDAY");
        var april = await GetSummaryEarnedAsync(client, employeeId, 2026, 4, "SPECIAL_HOLIDAY");
        var may = await GetSummaryEarnedAsync(client, employeeId, 2026, 5, "SPECIAL_HOLIDAY");
        var mayVacation = await GetSummaryEarnedAsync(client, employeeId, 2026, 5, "VACATION");

        var seriesBody = await GetSeriesAsync(client, employeeId, 2026, 5);
        var specialHoliday = seriesBody.GetProperty("series").EnumerateArray()
            .Single(s => s.GetProperty("type").GetString() == "SPECIAL_HOLIDAY");
        var curve = specialHoliday.GetProperty("points").EnumerateArray()
            .Select(p => p.GetProperty("earned").GetDecimal()).ToArray();

        Assert.Multiple(
            () => Assert.Equal(0m, december),
            () => Assert.Equal(0m, april),
            () => Assert.Equal(2.52m, may),
            () => Assert.Equal(18.72m, mayVacation),
            () => Assert.Equal(2025, specialHoliday.GetProperty("entitlementYear").GetInt32()),
            // Calendar 2025: nothing January to June, then n × 0.42.
            () => Assert.Equal(
                new[] { 0m, 0m, 0m, 0m, 0m, 0m, 0.42m, 0.84m, 1.26m, 1.68m, 2.10m, 2.52m }, curve));
    }

    /// <summary>
    /// C-8 with C-1 (QUAL-308): the card, the curve, the yearly table and the tile give the same earned
    /// number for the same person and date. The number is the settlement's too (C-7a's debt is
    /// 5 − 2.22 = 2.78).
    ///
    /// <list type="bullet">
    ///   <item><description>Hired 31 March 2026, last day 1 May 2026: 31 March 1 × 0.07 = 0.07, April whole
    ///   2.08, 1 May 1 × 0.07 = 0.07: 2.22 from May; 2.15 at the end of April.</description></item>
    ///   <item><description>Hired 15 March 2026, still employed: 15 to 31 March 17 × 0.07 = 1.19, April
    ///   2.08, May 2.08: 3.27 at the end of April, 5.35 at the end of May.</description></item>
    /// </list>
    /// The clock is 15 June 2026: the leaver's last day has passed, so the month-under-way question does
    /// not reach any figure here. No row for the hired-only person reads June.
    ///
    /// <para>Red conditions: today's code counts whole months, quota × months ÷ 12: the leaver's May card
    /// "Expected: 2.22, Actual: 6.25", the hired person's "Expected: 5.35, Actual: 6.25".</para>
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task PartMonths_CardCurveYearlyTableAndTile_GiveTheSameHandCountedNumber()
    {
        var leaver = await SeedWindowedEmployeeAsync(start: new DateOnly(2026, 3, 31), end: new DateOnly(2026, 5, 1));
        var hired = await SeedWindowedEmployeeAsync(start: new DateOnly(2026, 3, 15), end: null);

        var leaverClient = FixedClockClient(leaver);
        var leaverApril = await GetSummaryEarnedAsync(leaverClient, leaver, 2026, 4, "VACATION");
        var leaverMay = await GetSummaryEarnedAsync(leaverClient, leaver, 2026, 5, "VACATION");
        var leaverCurve = VacationPoints(await GetSeriesAsync(leaverClient, leaver, 2026, 5))
            .Select(p => p.GetProperty("earned").GetDecimal()).ToArray();
        var leaverYear = await GetYearOverviewAsync(leaverClient, leaver);

        var hiredClient = FixedClockClient(hired);
        var hiredApril = await GetSummaryEarnedAsync(hiredClient, hired, 2026, 4, "VACATION");
        var hiredMay = await GetSummaryEarnedAsync(hiredClient, hired, 2026, 5, "VACATION");
        var hiredCurve = VacationPoints(await GetSeriesAsync(hiredClient, hired, 2026, 5))
            .Select(p => p.GetProperty("earned").GetDecimal()).ToArray();
        var hiredYear = await GetYearOverviewAsync(hiredClient, hired);

        Assert.Multiple(
            () => Assert.Equal(2.15m, leaverApril),
            () => Assert.Equal(2.22m, leaverMay),
            // Ferieår 2025, Sep..Aug: nothing before March, then 0.07, 2.15, 2.22 and the plateau.
            () => Assert.Equal(
                new[] { 0m, 0m, 0m, 0m, 0m, 0m, 0.07m, 2.15m, 2.22m, 2.22m, 2.22m, 2.22m }, leaverCurve),
            // Calendar 2026: Jan..Aug are ferieår 2025; Sep..Dec are ferieår 2026, after the last day.
            () => Assert.Equal(
                new[] { 0m, 0m, 0.07m, 2.15m, 2.22m, 2.22m, 2.22m, 2.22m, 0m, 0m, 0m, 0m },
                VacationSaldo(leaverYear)),
            () => Assert.Equal(2.22m, leaverYear.GetProperty("tiles").GetProperty("ferieRemaining").GetDecimal()),
            () => Assert.Equal(3.27m, hiredApril),
            () => Assert.Equal(5.35m, hiredMay),
            () => Assert.Equal(new[] { 1.19m, 3.27m, 5.35m }, hiredCurve[6..9]), // Mar, Apr, May
            () => Assert.Equal(new[] { 1.19m, 3.27m, 5.35m }, VacationSaldo(hiredYear)[2..5]));
    }

    private static decimal[] VacationSaldo(JsonElement yearOverview) =>
        yearOverview.GetProperty("categories").EnumerateArray()
            .Single(c => c.GetProperty("type").GetString() == "VACATION")
            .GetProperty("saldo").EnumerateArray().Select(s => s.GetDecimal()).ToArray();

    private static async Task<JsonElement> GetYearOverviewAsync(HttpClient client, string employeeId)
    {
        var rsp = await client.GetAsync($"/api/balance/{employeeId}/year-overview?year=2026");
        rsp.EnsureSuccessStatusCode();
        return await rsp.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<string> SeedWindowedEmployeeAsync(DateOnly start, DateOnly? end)
    {
        var employeeId = "emp_s156_series_" + Guid.NewGuid().ToString("N")[..8];
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, employeeId, Emp001OrgId, "AC", "OK24");
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "UPDATE users SET employment_start_date = @s, employment_end_date = @e WHERE user_id = @id", conn);
        cmd.Parameters.AddWithValue("s", start);
        cmd.Parameters.AddWithValue("e", (object?)end ?? DBNull.Value);
        cmd.Parameters.AddWithValue("id", employeeId);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        return employeeId;
    }

    private HttpClient FixedClockClient(string employeeId)
    {
        var client = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<TimeProvider>(new FixedTimeProvider(new DateOnly(2026, 6, 15))))).CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", MintEmployeeToken(employeeId, Emp001OrgId));
        return client;
    }

    // ── HTTP helpers ──

    private static async Task<JsonElement> GetSeriesAsync(
        HttpClient client, string employeeId, int year, int month)
    {
        var rsp = await client.GetAsync($"/api/balance/{employeeId}/series?year={year}&month={month}");
        rsp.EnsureSuccessStatusCode();
        return await rsp.Content.ReadFromJsonAsync<JsonElement>();
    }

    /// <summary><c>/summary</c>'s VACATION <c>earned</c> for the given key (the reconciliation oracle).</summary>
    private static Task<decimal> GetSummaryVacationEarnedAsync(
        HttpClient client, string employeeId, int year, int month) =>
        GetSummaryEarnedAsync(client, employeeId, year, month, "VACATION");

    /// <summary><c>/summary</c>'s <c>earned</c> for the given entitlement <paramref name="type"/> and key.</summary>
    private static async Task<decimal> GetSummaryEarnedAsync(
        HttpClient client, string employeeId, int year, int month, string type)
    {
        var rsp = await client.GetAsync($"/api/balance/{employeeId}/summary?year={year}&month={month}");
        rsp.EnsureSuccessStatusCode();
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("entitlements").EnumerateArray()
            .Single(e => e.GetProperty("type").GetString() == type)
            .GetProperty("earned").GetDecimal();
    }

    /// <summary>The VACATION entry's 12 points (the curve under most assertions).</summary>
    private static List<JsonElement> VacationPoints(JsonElement seriesBody) =>
        seriesBody.GetProperty("series").EnumerateArray()
            .Single(s => s.GetProperty("type").GetString() == "VACATION")
            .GetProperty("points").EnumerateArray().ToList();

    private HttpClient EmployeeClient(string employeeId)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", MintEmployeeToken(employeeId, Emp001OrgId));
        return client;
    }

    private HttpClient LeaderClient(string leaderId, string scopeOrg)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", MintLeaderToken(leaderId, scopeOrg));
        return client;
    }

    // ── DB seeding helpers (direct access via the harness) ──

    /// <summary>
    /// Inserts a brand-new user via direct DB insert (NOT through AdminEndpoints POST, which would
    /// also create a profile row). The new user has NO employee_profiles / user_agreement_codes
    /// rows unless explicitly seeded by the caller. Returns the generated user id.
    /// </summary>
    private async Task<string> CreateUserAsync(string orgId, string agreementCode)
    {
        var userId = "emp_s61_series_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO users (user_id, username, password_hash, display_name, email,
                               primary_org_id, agreement_code, ok_version, is_active)
            VALUES (@u, @u, 'dev-only', 'S61 Series Test User', NULL, @org, @ac, 'OK24', TRUE)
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

    private static string MintLeaderToken(string actorId, string scopeOrgId)
    {
        var tokenService = new JwtTokenService(DevSettings());
        return tokenService.GenerateToken(
            employeeId: actorId,
            name: actorId,
            role: StatsTidRoles.LocalLeader,
            agreementCode: "AC",
            orgId: scopeOrgId,
            scopes: new[] { new RoleScope(StatsTidRoles.LocalLeader, scopeOrgId, "ORG_ONLY") });
    }

    private static JwtSettings DevSettings() => new()
    {
        Issuer = "statstid",
        Audience = "statstid",
        SigningKey = DevFallbackSigningKey,
        ExpirationMinutes = 60,
    };
}
