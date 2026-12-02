using System.Text.Json;
using StatsTid.Tests.Regression.Contracts;
using StatsTid.Tests.Regression.TestSupport;
using Xunit;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S150 TASK-15023-T, AC-2.21 (DV-1, DV-5) - the send check (the check run when a month is sent for approval)
/// reads the holiday calendar <c>DanishCalendar</c> and counts a whole paid <c>GIVEN_TO_ALL</c> customary day as
/// covered. Each case sends one month through <c>POST /api/approval/send</c> with every other expected workday
/// covered by a full-day absence, so the one day under test decides the verdict. Docker-gated: <b>CI-pending</b>,
/// never locally green.
///
/// <para><b>Dates, each checked by hand.</b> June 2026 opens on Monday 1 June and holds 22 weekdays (1-5, 8-12,
/// 15-19, 22-26, 29-30); no holiday falls in it, so Friday 5 June is an ordinary working day. December 2026 opens on
/// Tuesday 1 December and holds 23 weekdays; Thursday 24 December is a working day, Friday 25 December is a holiday
/// (Juledag), so 22 are expected; 26 December is a Saturday. Easter 2027 is Sunday 28 March, so Thursday 25 March,
/// Friday 26 March and Monday 29 March 2027 are holidays. Monday 25 December 2028 is Juledag (1 January 2028 is a
/// Saturday). The dropped table held no row for 2027 or 2028.</para>
///
/// <para><b>Isolation.</b> A customary day belongs to an organisation, and the container is shared, so every case
/// owns its organisation (and, for the transfer and the MAO case, its pair or tree) as well as its employee; no
/// case's custom can cover another's day.</para>
///
/// <para><b>Which keys (R-D30, R-D22).</b> The organisation and agreement that decide a day are the ones in force on
/// that day (the dated profile); only that exact organisation's customs count, so a custom stored on a MAO covers no
/// one. A day with no profile, or a gap in the records, is refused by name, never a server error.</para>
/// </summary>
[Trait("Category", "Docker")]
[Collection("SendCommandMatrix")]
public sealed class SendCheckCalendarTests : SendCommandMatrixTestBase
{
    public SendCheckCalendarTests(SendCommandMatrixFixture fx) : base(fx) { }

    private static readonly DateOnly Jun5 = new(2026, 6, 5);     // Friday
    private static readonly DateOnly Jun10 = new(2026, 6, 10);   // Wednesday
    private static readonly DateOnly Jun12 = new(2026, 6, 12);   // Friday
    private static readonly DateOnly Jun15 = new(2026, 6, 15);   // Monday
    private static readonly DateOnly Dec24 = new(2026, 12, 24);  // Thursday
    private static readonly DateOnly Dec25 = new(2026, 12, 25);  // Friday, Juledag

    // ── Fact 1: 5 June is an ordinary working day ──────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>Kind F.</b> June 2026 with Friday 5 June empty and no custom: 422 coverage, <c>missingDays</c> exactly
    /// <c>["2026-06-05"]</c>, 21 of 22 expected days covered (Grundlovsdag is not a holiday: ADR-043 D9).
    /// <para><b>Red conditions.</b> Today the check reads the dropped holiday table
    /// (<c>ApprovalEndpoints.cs:2507</c>), which lists 5 June (<c>init.sql:403</c>), so 5 June is not expected and the
    /// month is sent (200); the 422 assertion fails.</para>
    /// </summary>
    [Fact]
    public async Task June5_EmptyWithNoCustom_Refused_NamingTheDay()
    {
        const string emp = "t15023_j5_none";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 6, Jun5);

        await AssertCoverage422CountsAsync(emp, org, 2026, 6, total: 22, missing: ["2026-06-05"]);
        Assert.False(await RowExistsAsync(emp, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30)));
    }

    /// <summary>
    /// <b>Kind R</b> (the first fact holds the 422; today this month also sends, from the table). June 2026 with
    /// Friday 5 June empty and a whole paid <c>GIVEN_TO_ALL</c> custom on 5 June, of the employee's organisation and
    /// every agreement: sent (<c>EMPLOYEE_APPROVED</c>).
    /// <para><b>Red conditions.</b> The check, once it reads the calendar, refuses 5 June unless the custom counts;
    /// dropping step 4b (<c>15023-T/L-1</c>) turns this 422.</para>
    /// </summary>
    [Fact]
    public async Task June5_EmptyWithWholePaidGivenToAllCustom_Sent()
    {
        const string emp = "t15023_j5_custom";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 6, Jun5);
        await SeedCustomAsync(org, Jun5);

        await AssertSentAsync(emp, org, 2026, 6);
    }

    /// <summary>
    /// <b>Kind F.</b> The 422's counts. June 2026 with 5 June covered by the custom and Wednesday 10 June empty:
    /// <c>missingDays</c> exactly <c>["2026-06-10"]</c>; the custom day counts in both <c>totalWorkdays</c> (22) and
    /// <c>coveredDays</c> (21).
    /// <para><b>Red conditions.</b> Today 5 June is a holiday, so <c>totalWorkdays</c> is 21 and <c>coveredDays</c>
    /// 20; the count assertions fail.</para>
    /// </summary>
    [Fact]
    public async Task CustomCoveredDay_CountsInTotalAndCovered_AndIsNotMissing()
    {
        const string emp = "t15023_counts";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 6, Jun5, Jun10);
        await SeedCustomAsync(org, Jun5);

        await AssertCoverage422CountsAsync(emp, org, 2026, 6, total: 22, missing: ["2026-06-10"]);
    }

    // ── Fact 2: 24 December, covered by the custom ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>Kind F.</b> December 2026 with Thursday 24 December empty (25 December, a holiday, empty too) and a whole
    /// paid <c>GIVEN_TO_ALL</c> custom on 24 December: sent.
    /// <para><b>Red conditions.</b> Today 24 December is an expected workday, the table holds no row for it and the
    /// check reads no customs, so the month is refused (422); the 200 assertion fails.</para>
    /// </summary>
    [Fact]
    public async Task December24_EmptyWithWholePaidGivenToAllCustom_Sent()
    {
        const string emp = "t15023_d24_custom";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 12, Dec24, Dec25);
        await SeedCustomAsync(org, Dec24);

        await AssertSentAsync(emp, org, 2026, 12);
    }

    /// <summary>
    /// <b>Kind R.</b> The same December without the custom: 422 naming 24 December only (25 December is a holiday and
    /// not expected); 21 of 22 covered.
    /// <para><b>Red conditions.</b> Treating 24 December as a holiday sends the month. A calendar that omits
    /// 25 December from the holidays also fails it: 25 December is then missing too, so the 422 names two days and the
    /// counts move (merge note, Fable 5a c2 NOTE 2).</para>
    /// </summary>
    [Fact]
    public async Task December24_EmptyWithoutCustom_Refused_NamingOnly24December()
    {
        const string emp = "t15023_d24_none";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 12, Dec24, Dec25);

        await AssertCoverage422CountsAsync(emp, org, 2026, 12, total: 22, missing: ["2026-12-24"]);
    }

    // ── Fact 3: what never covers a day (kind R; each its own fact) ────────────────────────────────────────────

    /// <summary><b>Kind R.</b> A closure day (<c>CLOSURE_DAY</c>) on 24 December covers nothing: 422 naming the day.
    /// A closure day's norm is debited by RQ-h in a later task, not covered here.
    /// <para><b>Red conditions.</b> The closure row fails two of the match's three tests: <c>Kind</c> and <c>PaidMode</c> (a closure has no paid mode). Dropping one of them alone still refuses; dropping both sends the month.</para></summary>
    [Fact]
    public async Task December24_ClosureDay_NotCovered()
    {
        const string emp = "t15023_d24_closure";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 12, Dec24, Dec25);
        await SeedCustomAsync(org, Dec24, kind: "CLOSURE_DAY", paidMode: null);

        await AssertCoverage422CountsAsync(emp, org, 2026, 12, total: 22, missing: ["2026-12-24"]);
    }

    /// <summary><b>Kind R.</b> A part day from 12:00 (<c>FROM_TIME</c>) covers nothing: 422 naming the day.
    /// <para><b>Red conditions.</b> Dropping the <c>Part</c> condition (<c>15023-T/L-5</c>) sends the month.</para></summary>
    [Fact]
    public async Task December24_PartDayFromTime_NotCovered()
    {
        const string emp = "t15023_d24_fromtime";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 12, Dec24, Dec25);
        await SeedCustomAsync(org, Dec24, part: "FROM_TIME", fromTime: new TimeOnly(12, 0));

        await AssertCoverage422CountsAsync(emp, org, 2026, 12, total: 22, missing: ["2026-12-24"]);
    }

    /// <summary><b>Kind R.</b> A part day of 3.70 hours (<c>HOURS</c>) covers nothing: 422 naming the day.
    /// <para><b>Red conditions.</b> Dropping the <c>Part</c> condition (<c>15023-T/L-5</c>) sends the month.</para></summary>
    [Fact]
    public async Task December24_PartDayHours_NotCovered()
    {
        const string emp = "t15023_d24_hours";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 12, Dec24, Dec25);
        await SeedCustomAsync(org, Dec24, part: "HOURS", hours: 3.70m);

        await AssertCoverage422CountsAsync(emp, org, 2026, 12, total: 22, missing: ["2026-12-24"]);
    }

    /// <summary><b>Kind R.</b> An <c>ON_REQUEST</c> whole-day custom (seeded by SQL: the writer refuses that value,
    /// R-D9) covers nothing: the day is off only for those who ask. 422 naming the day.
    /// <para><b>Red conditions.</b> Dropping the <c>PaidMode</c> condition sends the month.</para></summary>
    [Fact]
    public async Task December24_OnRequestCustom_NotCovered()
    {
        const string emp = "t15023_d24_onreq";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 12, Dec24, Dec25);
        await SeedCustomAsync(org, Dec24, paidMode: "ON_REQUEST");

        await AssertCoverage422CountsAsync(emp, org, 2026, 12, total: 22, missing: ["2026-12-24"]);
    }

    /// <summary><b>Kind R.</b> A <c>VOIDED</c> custom (a custom cancelled before it started) covers nothing.
    /// <para><b>Red conditions.</b> <c>IsVoided: false</c> in the mapping (<c>15023-T/L-2</c>) lets the voided row
    /// cover the day and sends the month.</para></summary>
    [Fact]
    public async Task December24_VoidedCustom_NotCovered()
    {
        const string emp = "t15023_d24_voided";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 12, Dec24, Dec25);
        await SeedCustomAsync(org, Dec24, status: "VOIDED");

        await AssertCoverage422CountsAsync(emp, org, 2026, 12, total: 22, missing: ["2026-12-24"]);
    }

    /// <summary><b>Kind R.</b> A custom scoped to another agreement (<c>AC</c>) does not cover an HK employee's day.
    /// <para><b>Red conditions.</b> A match that ignores the custom's agreement (the agreement test of <c>CustomaryDayPrecedence.Select</c>) sends the month.</para></summary>
    [Fact]
    public async Task December24_CustomOfAnotherAgreement_NotCovered()
    {
        const string emp = "t15023_d24_otheragr";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 12, Dec24, Dec25);
        await SeedCustomAsync(org, Dec24, agreementCode: "AC");

        await AssertCoverage422CountsAsync(emp, org, 2026, 12, total: 22, missing: ["2026-12-24"]);
    }

    /// <summary><b>Kind R.</b> Another organisation's custom (a sibling under the same MAO) does not cover the
    /// employee's day (R-D22: customs reach the exact organisation).
    /// <para><b>Red conditions.</b> Reading every organisation's customs sends the month.</para></summary>
    [Fact]
    public async Task December24_CustomOfAnotherOrganisation_NotCovered()
    {
        const string emp = "t15023_d24_otherorg";
        var org = await SeedOrgAndEmployeeAsync(emp);
        var sibling = "o_t15023_d24_otherorg_b";
        await SeedOrgAsync(sibling);
        await CoverMonthExceptAsync(emp, 2026, 12, Dec24, Dec25);
        await SeedCustomAsync(sibling, Dec24);

        await AssertCoverage422CountsAsync(emp, org, 2026, 12, total: 22, missing: ["2026-12-24"]);
    }

    /// <summary><b>Kind R.</b> A custom stored only on the parent MAO covers no one under it (R-D22).
    /// <para><b>Red conditions.</b> Reading the customs of the organisation's ancestors sends the month.</para></summary>
    [Fact]
    public async Task December24_CustomStoredOnlyOnTheMao_NotCovered()
    {
        const string emp = "t15023_d24_mao";
        const string mao = "m_t15023_d24_mao";
        await SeedOrgAsync(mao, parentId: null, type: "MAO");
        var org = await SeedOrgAndEmployeeAsync(emp, parentId: mao);
        await CoverMonthExceptAsync(emp, 2026, 12, Dec24, Dec25);
        await SeedCustomAsync(mao, Dec24);

        await AssertCoverage422CountsAsync(emp, org, 2026, 12, total: 22, missing: ["2026-12-24"]);
    }

    // ── Fact 4: a mid-month transfer (R-D30) ───────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>Kind F.</b> June 2026, the employee moves from organisation A to organisation B on Monday 15 June (A's row
    /// ends at 15 June, end-exclusive; B's starts there). Friday 12 June, the last weekday under A, is empty with A's
    /// custom; Monday 15 June, the first day under B, is empty with B's custom: sent. Each day uses the organisation
    /// in force on it, as payroll does.
    /// <para><b>Red conditions.</b> Today neither day is covered by anything (the check reads no customs): 422, the
    /// 200 assertion fails. After the change, <c>user.PrimaryOrgId</c> instead of the dated organisation
    /// (<c>15023-T/L-3</c>) looks up 12 June under B, finds no custom, and refuses it.</para>
    /// </summary>
    [Fact]
    public async Task Transfer_EachDayUsesTheOrganisationInForceOnIt_Sent()
    {
        const string emp = "t15023_transfer_ok";
        var (orgA, orgB) = await SeedTransferAsync(emp, "o_t15023_tr_ok_a", "o_t15023_tr_ok_b");
        await CoverMonthExceptAsync(emp, 2026, 6, Jun12, Jun15);
        await SeedCustomAsync(orgA, Jun12);
        await SeedCustomAsync(orgB, Jun15);

        await AssertSentAsync(emp, orgB, 2026, 6);
    }

    /// <summary>
    /// <b>Kind R.</b> The same transfer with the customs on the wrong sides: B's custom on 12 June (before B) and A's
    /// custom on 15 June (after A). Neither covers: 422 naming both days, 20 of 22 covered.
    /// <para><b>Red conditions.</b> <c>user.PrimaryOrgId</c> (B) instead of the dated organisation
    /// (<c>15023-T/L-3</c>) lets B's custom cover 12 June, so 12 June drops out of <c>missingDays</c>.</para>
    /// </summary>
    [Fact]
    public async Task Transfer_CustomsOnTheWrongSideOfTheTransfer_Refused()
    {
        const string emp = "t15023_transfer_wrong";
        var (orgA, orgB) = await SeedTransferAsync(emp, "o_t15023_tr_bad_a", "o_t15023_tr_bad_b");
        await CoverMonthExceptAsync(emp, 2026, 6, Jun12, Jun15);
        await SeedCustomAsync(orgB, Jun12);
        await SeedCustomAsync(orgA, Jun15);

        await AssertCoverage422CountsAsync(emp, orgB, 2026, 6, total: 22, missing: ["2026-06-12", "2026-06-15"]);
    }

    // ── A mid-month agreement change (R-D30: the agreement in force on the day) ───────────────────────────────

    /// <summary>
    /// <b>Kind F.</b> June 2026, the employee's agreement changes from HK to AC on Monday 15 June (the HK record ends
    /// at 15 June, end-exclusive; the AC record starts there). Friday 12 June is empty with an HK-scoped custom;
    /// Monday 15 June is empty with an AC-scoped custom: sent. Each day uses the agreement in force on it.
    /// <para><b>Red conditions.</b> Today the check reads no customs, so both days refuse (422). After the change, the
    /// agreement taken at the month's start (<c>15023-T/L-6</c>) is HK for both days, so the AC custom does not cover
    /// 15 June.</para>
    /// </summary>
    [Fact]
    public async Task AgreementChange_EachDayUsesTheAgreementInForceOnIt_Sent()
    {
        const string emp = "t15023_agrchange_ok";
        var org = await SeedAgreementChangeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 6, Jun12, Jun15);
        await SeedCustomAsync(org, Jun12, agreementCode: "HK");
        await SeedCustomAsync(org, Jun15, agreementCode: "AC");

        await AssertSentAsync(emp, org, 2026, 6);
    }

    /// <summary>
    /// <b>Kind R.</b> The same change with the customs on the wrong sides: an AC custom on 12 June (HK still applies)
    /// and an HK custom on 15 June (AC applies). Neither covers: 422 naming both days, 20 of 22 covered.
    /// <para><b>Red conditions.</b> The agreement taken at the month's start (<c>15023-T/L-6</c>) lets the HK custom
    /// cover 15 June, so 15 June drops out of <c>missingDays</c>.</para>
    /// </summary>
    [Fact]
    public async Task AgreementChange_CustomsOnTheWrongSideOfTheChange_Refused()
    {
        const string emp = "t15023_agrchange_bad";
        var org = await SeedAgreementChangeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 6, Jun12, Jun15);
        await SeedCustomAsync(org, Jun12, agreementCode: "AC");
        await SeedCustomAsync(org, Jun15, agreementCode: "HK");

        await AssertCoverage422CountsAsync(emp, org, 2026, 6, total: 22, missing: ["2026-06-12", "2026-06-15"]);
    }

    // ── The recurring form and a withdrawn custom ──────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>Kind R</b> (today the month sends from the table). A recurring custom (month 6, day 5, "5 June every year"),
    /// whole paid <c>GIVEN_TO_ALL</c>, covers an empty Friday 5 June 2026: sent.
    /// <para><b>Red conditions.</b> <c>RecurringDay: null</c> in the mapping (<c>15023-T/L-8</c>) means a recurring
    /// custom never matches, and the month is refused.</para>
    /// </summary>
    [Fact]
    public async Task June5_RecurringWholePaidGivenToAllCustom_Sent()
    {
        const string emp = "t15023_j5_recurring";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 6, Jun5);
        await SeedCustomAsync(org, date: null, recurring: (6, 5));

        await AssertSentAsync(emp, org, 2026, 6);
    }

    /// <summary>
    /// <b>Kind R.</b> A withdrawn custom covers nothing: a whole paid custom on 24 December 2026 valid from 1 January
    /// 2026 to 24 December 2026, the end being exclusive (so it no longer holds on the day): 422 naming the day.
    /// <para><b>Red conditions.</b> <c>ValidTo: null</c> in the mapping (<c>15023-T/L-7</c>) makes the custom open-ended,
    /// so it covers the day and the month is sent.</para>
    /// </summary>
    [Fact]
    public async Task December24_WithdrawnCustom_NotCovered()
    {
        const string emp = "t15023_d24_withdrawn";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 12, Dec24, Dec25);
        await SeedCustomAsync(org, Dec24, validTo: Dec24);

        await AssertCoverage422CountsAsync(emp, org, 2026, 12, total: 22, missing: ["2026-12-24"]);
    }

    // ── Fact 5: no record, no cover; never a server error ─────────────────────────────────────────────────────

    /// <summary>
    /// <b>Kind F.</b> No profile for the day: the employee's profile starts Wednesday 10 June, so Friday 5 June has
    /// none, although a whole paid custom exists for the organisation. The day is not covered: 422 naming it, not a
    /// 500.
    /// <para><b>Red conditions.</b> Today 5 June is a holiday and not expected, so the month sends (200); the 422
    /// assertion fails.</para>
    /// </summary>
    [Fact]
    public async Task NoProfileForTheDay_Refused422_NamingTheDay()
    {
        const string emp = "t15023_noprofile";
        var org = await SeedOrgAndEmployeeAsync(emp, profileFrom: Jun10);
        await CoverMonthExceptAsync(emp, 2026, 6, Jun5);
        await SeedCustomAsync(org, Jun5);

        await AssertCoverage422CountsAsync(emp, org, 2026, 6, total: 22, missing: ["2026-06-05"]);
    }

    /// <summary>
    /// <b>Kind F.</b> A gap in the records: the profile and the organisation cover 5 June but the agreement-code
    /// record starts Wednesday 10 June, so the dated profile read throws for 5 June. The day is not covered: 422
    /// naming it, not a 500.
    /// <para><b>Red conditions.</b> Today 5 June is a holiday and not expected, so the month sends (200). After the
    /// change, removing the <c>catch</c> (<c>15023-T/L-4</c>) lets the exception out as a 500.</para>
    /// </summary>
    [Fact]
    public async Task RecordGap_Refused422_NamingTheDay_NotAServerError()
    {
        const string emp = "t15023_recordgap";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await ExecAsync("UPDATE user_agreement_codes SET effective_from = @d WHERE user_id = @e", ("d", Jun10), ("e", emp));
        await CoverMonthExceptAsync(emp, 2026, 6, Jun5);
        await SeedCustomAsync(org, Jun5);

        await AssertCoverage422CountsAsync(emp, org, 2026, 6, total: 22, missing: ["2026-06-05"]);
    }

    // ── Fact 6: every year, not 2024-2026 ──────────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>Kind F.</b> December 2028 with Monday 25 December (Juledag) empty and everything else covered: sent. The
    /// calendar holds the holiday for every year.
    /// <para><b>Red conditions.</b> The dropped table held no 2028 row, so 25 December 2028 was an expected workday
    /// and the month was refused (422).</para>
    /// </summary>
    [Fact]
    public async Task HolidayOutside2024To2026_Juledag2028_EmptyDay_Sent()
    {
        const string emp = "t15023_juledag2028";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2028, 12, new DateOnly(2028, 12, 25));

        await AssertSentAsync(emp, org, 2028, 12);
    }

    /// <summary>
    /// <b>Kind F.</b> March 2027 with Skaertorsdag (Thursday 25 March), Langfredag (Friday 26 March) and
    /// 2. Paaskedag (Monday 29 March) empty: sent. Easter Sunday 2027 is 28 March.
    /// <para><b>Red conditions.</b> The dropped table held no 2027 row, so those three days were expected and the
    /// month was refused (422).</para>
    /// </summary>
    [Fact]
    public async Task EasterHolidays2027_EmptyDays_Sent()
    {
        const string emp = "t15023_easter2027";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2027, 3, new DateOnly(2027, 3, 25), new DateOnly(2027, 3, 26), new DateOnly(2027, 3, 29));

        await AssertSentAsync(emp, org, 2027, 3);
    }

    // ── Fact 7: the by-id adapter ──────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>Kind F.</b> The second adapter (<c>POST /api/approval/{periodId}/employee-approve</c>) runs the same check
    /// with its own injected services: a DRAFT December 2026 period, 24 December empty with the custom: sent.
    /// <para><b>Red conditions.</b> Today the by-id send refuses the month (24 December is expected and uncovered).</para>
    /// </summary>
    [Fact]
    public async Task EmployeeApprove_ByIdAdapter_December24WithCustom_Sent()
    {
        const string emp = "t15023_byid";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 12, Dec24, Dec25);
        await SeedCustomAsync(org, Dec24);
        var periodId = await SeedApprovalRowAsync(
            emp, "DRAFT", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), orgId: org, okVersion: "OK26");

        using var client = EmployeeClient(emp, org);
        var rsp = await PostEmployeeApproveAsync(client, periodId);

        await AssertOkEmployeeApprovedAsync(rsp);
    }

    // ── Helpers ────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Case-unique organisation (id <c>o_&lt;employee&gt;</c>) and an HK employee in it; the profile and the
    /// agreement-code record start at <paramref name="profileFrom"/> (the beginning of time by default).</summary>
    private async Task<string> SeedOrgAndEmployeeAsync(string emp, string? parentId = null, DateOnly? profileFrom = null)
    {
        var org = "o_" + emp;
        await SeedOrgAsync(org, parentId);
        await RegressionSeed.SeedEmployeeAsync(
            Fx.ConnectionString, emp, org, "HK", "OK24", effectiveFrom: profileFrom, ensureOrg: false);
        return org;
    }

    private Task SeedOrgAsync(string orgId, string? parentId = null, string type = "ORGANISATION") => ExecAsync(
        """
        INSERT INTO organizations (org_id, org_name, org_type, parent_org_id, materialized_path, agreement_code, ok_version)
        VALUES (@org, @org, @type, @parent, @path, 'HK', 'OK24')
        ON CONFLICT (org_id) DO NOTHING
        """,
        ("org", orgId), ("type", type), ("parent", (object?)parentId ?? DBNull.Value),
        ("path", parentId is null ? $"/{orgId}/" : $"/{parentId}/{orgId}/"));

    /// <summary>An employee who is in <paramref name="orgA"/> until Sunday 14 June 2026 and in <paramref name="orgB"/>
    /// from Monday 15 June (A's dated row ends at 15 June, end-exclusive; the live cache is B).</summary>
    private async Task<(string OrgA, string OrgB)> SeedTransferAsync(string emp, string orgA, string orgB)
    {
        await SeedOrgAsync(orgA);
        await SeedOrgAsync(orgB);
        await RegressionSeed.SeedEmployeeAsync(Fx.ConnectionString, emp, orgA, "HK", "OK24", ensureOrg: false);
        await ExecAsync("UPDATE user_organisations SET effective_to = @t WHERE user_id = @e AND effective_to IS NULL",
            ("t", Jun15), ("e", emp));
        await ExecAsync(
            """
            INSERT INTO user_organisations (assignment_id, user_id, org_id, effective_from, effective_to, version)
            VALUES (gen_random_uuid(), @e, @org, @t, NULL, 1)
            """, ("e", emp), ("org", orgB), ("t", Jun15));
        await ExecAsync("UPDATE users SET primary_org_id = @org WHERE user_id = @e", ("org", orgB), ("e", emp));
        return (orgA, orgB);
    }

    /// <summary>An HK employee whose agreement becomes AC on Monday 15 June 2026 (the HK record ends at 15 June,
    /// end-exclusive; an AC record starts there; the live cache is AC). One organisation throughout. Returns it.</summary>
    private async Task<string> SeedAgreementChangeAsync(string emp)
    {
        var org = await SeedOrgAndEmployeeAsync(emp);
        await ExecAsync("UPDATE user_agreement_codes SET effective_to = @t WHERE user_id = @e AND effective_to IS NULL",
            ("t", Jun15), ("e", emp));
        await ExecAsync(
            """
            INSERT INTO user_agreement_codes (assignment_id, user_id, agreement_code, effective_from, effective_to, version)
            VALUES (gen_random_uuid(), @e, 'AC', @t, NULL, 1)
            """, ("e", emp), ("t", Jun15));
        await ExecAsync("UPDATE users SET agreement_code = 'AC' WHERE user_id = @e", ("e", emp));
        return org;
    }

    /// <summary>A customary day on one date (default: whole day, paid, given to everyone, every agreement, active),
    /// valid from 1 January 2026, written by SQL as <c>CustomaryDayWriteTestBase.SeedCustomAsync</c> does.</summary>
    private Task SeedCustomAsync(
        string orgId, DateOnly? date, string kind = "PAID_DAY_OFF", string part = "WHOLE_DAY",
        string? paidMode = "GIVEN_TO_ALL", string status = "ACTIVE", string? agreementCode = null,
        TimeOnly? fromTime = null, decimal? hours = null, (int Month, int Day)? recurring = null,
        DateOnly? validTo = null) => ExecAsync(
        """
        INSERT INTO customary_days (custom_id, org_id, agreement_code, single_date, recurring_month, recurring_day,
                                    kind, part, part_from_time, part_hours, paid_mode, status, valid_from, valid_to, created_by)
        VALUES (gen_random_uuid(), @org, @agr, @sd, @rm, @rd, @kind, @part, @pft, @ph, @pm, @st, DATE '2026-01-01', @vt, 'S150-TEST')
        """,
        ("org", orgId), ("agr", (object?)agreementCode ?? DBNull.Value), ("sd", (object?)date ?? DBNull.Value),
        ("rm", recurring is { } r ? (object)(short)r.Month : DBNull.Value),
        ("rd", recurring is { } r2 ? (object)(short)r2.Day : DBNull.Value),
        ("vt", (object?)validTo ?? DBNull.Value), ("kind", kind), ("part", part),
        ("pft", (object?)fromTime ?? DBNull.Value), ("ph", (object?)hours ?? DBNull.Value),
        ("pm", (object?)paidMode ?? DBNull.Value), ("st", status));

    /// <summary>A full-day absence on every weekday of the month except <paramref name="gaps"/>; weekends are skipped
    /// (a zero-norm day is rejected by the product and skipped by revaluation, S138 / QUAL-153). Holidays are not
    /// skipped: an absence on a holiday changes no verdict, so no case depends on the calendar to build its month.</summary>
    private async Task CoverMonthExceptAsync(string emp, int year, int month, params DateOnly[] gaps)
    {
        for (var d = new DateOnly(year, month, 1); d.Month == month; d = d.AddDays(1))
        {
            if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || gaps.Contains(d))
                continue;
            await InsertAbsenceAsync(emp, d, "VACATION", 7.4m);
        }
    }

    private Task ExecAsync(string sql, params (string Name, object Value)[] ps) =>
        S120ContractAssert.ExecAsync(Fx.ConnectionString, sql, ps);

    private async Task AssertSentAsync(string emp, string org, int year, int month)
    {
        using var client = EmployeeClient(emp, org);
        await AssertOkEmployeeApprovedAsync(await PostSendAsync(client, emp, year, month));
    }

    /// <summary>The coverage 422 (no <c>kind</c>), with <c>missingDays</c> exactly <paramref name="missing"/>,
    /// <c>totalWorkdays</c> <paramref name="total"/> and <c>coveredDays</c> total minus the missing ones.</summary>
    private async Task AssertCoverage422CountsAsync(string emp, string org, int year, int month, int total, string[] missing)
    {
        using var client = EmployeeClient(emp, org);
        var rsp = await PostSendAsync(client, emp, year, month);
        await AssertCoverage422Async(rsp);
        var root = JsonDocument.Parse(await rsp.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(missing, root.GetProperty("missingDays").EnumerateArray().Select(e => e.GetString()).ToArray());
        Assert.Equal(total, root.GetProperty("totalWorkdays").GetInt32());
        Assert.Equal(total - missing.Length, root.GetProperty("coveredDays").GetInt32());
    }
}
