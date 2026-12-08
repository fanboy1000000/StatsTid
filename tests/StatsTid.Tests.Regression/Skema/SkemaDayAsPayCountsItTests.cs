using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StatsTid.Auth;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Contracts;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Payroll;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S150 TASK-15050-T (W2d; r3.1 P-3, S1-5, S1-6, S1-9, RQ-f; ADR-043 D1, D2, D9) - the Skema save and month read count a
/// day the way payroll does.
///
/// <para>
/// <b>In plain language.</b> Payroll has, since W2b and W2c, given a weekday public holiday no planned hours, credited a
/// paid customary day before any absence, shown an empty closure day's debit and kept days off the flex scheme out of
/// flex. TASK-15050 taught the Backend the same, so the save now refuses what pay would clip (paid absence on a holiday
/// or a whole paid customary day, and unpaid leave beyond the day's room), and the month read serves what the screen
/// needs to count each day as pay does: each day's planned hours, its customary day and closure flag, its flex
/// membership, and each saved absence's credited hours. A day's room for absence is
/// max(0, planned - round(worked, 2) - the custom's credit) (S1-5, RQ-f (a)).
/// </para>
///
/// <para>
/// <b>The world.</b> One database with the full <c>init.sql</c> per fact; the real Backend host with its clock fixed at
/// <b>Thursday 31 December 2026</b> (every date below is in the past; PAT-008: the host boots first, then anyone is
/// seeded); the saves go through the same host with the real entitlement rule behind the validate-entitlement stub
/// (<see cref="PaidAbsenceRuleStubFactory"/>, the Skema suites' convention). Each person is HK, OK26, 37 h, fraction
/// 1.0 unless named, in an organisation of their own (a custom and a local profile are keyed by organisation). Customs
/// go through the customs writer, membership through the HR-facts writer and office hours through the profile writer,
/// all as a GlobalAdmin; where a fact seeds by SQL it says what and why. Dates (each weekday checked): Thursday 14 May
/// 2026 (Kristi himmelfartsdag), Friday 15 May, Monday 18 May, Monday 25 May (2. pinsedag), Monday 1 June, Tuesday 9,
/// Wednesday 10 and Thursday 11 June, Saturday 20 June, Thursday 24 December 2026.
/// </para>
///
/// <para>
/// <b>Kinds.</b> F: fails on master <c>800dbf99</c> (each names the behaviour); N: names a member TASK-15050 creates
/// (<c>days</c>, <c>creditedHours</c>), proved by the named mutation. Docker-gated: <b>CI-pending</b> (CI-W2), run on a
/// throwaway local PostgreSQL 16 cluster as evidence only.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class SkemaDayAsPayCountsItTests : IAsyncLifetime
{
    private const string DevSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";
    private const string BoundKind = "paid-absence-day-bound";

    /// <summary>The host clock: Thursday 31 December 2026.</summary>
    private static readonly DateOnly Clock = new(2026, 12, 31);

    private static readonly DateOnly May1 = new(2026, 5, 1);
    private static readonly DateOnly May13 = new(2026, 5, 13);
    private static readonly DateOnly May14 = new(2026, 5, 14);
    private static readonly DateOnly May15 = new(2026, 5, 15);
    private static readonly DateOnly May18 = new(2026, 5, 18);
    private static readonly DateOnly May25 = new(2026, 5, 25);
    private static readonly DateOnly Jun1 = new(2026, 6, 1);
    private static readonly DateOnly Jun9 = new(2026, 6, 9);
    private static readonly DateOnly Jun10 = new(2026, 6, 10);
    private static readonly DateOnly Jun11 = new(2026, 6, 11);
    private static readonly DateOnly Jun20 = new(2026, 6, 20);
    private static readonly DateOnly Jun30 = new(2026, 6, 30);
    private static readonly DateOnly Dec24 = new(2026, 12, 24);

    // S150 R-5a-144: the seventh member, the day's flex daily credit cap.
    private static readonly string[] DayRowKeys =
        { "date", "plannedHours", "closureDay", "customaryDay", "customaryDayHours", "onFlexScheme", "flexDailyCreditCapHours" };

    private static readonly string[] AbsenceRowKeys = { "date", "absenceType", "hours", "feriedage", "creditedHours" };

    private static long _outboxSeq = 150_500_000;

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;
    private WebApplicationFactory<Program> _host = null!;
    private WebApplicationFactory<Program> _saveHost = null!;
    private HttpClient _admin = null!;
    private readonly Dictionary<string, long> _factsVersion = new(StringComparer.Ordinal);

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        _host = _factory.WithFixedToday(Clock);
        _ = _host.CreateClient(); // boots the seeders before anyone is seeded (PAT-008)
        _saveHost = _host.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IHttpClientFactory>(new PaidAbsenceRuleStubFactory())));
        _ = _saveHost.CreateClient();
        _admin = _host.CreateClient();
        _admin.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", FlexLedgerHostFixture.MintGlobalAdminToken());
    }

    public async Task DisposeAsync()
    {
        _admin?.Dispose();
        _saveHost?.Dispose();
        _host?.Dispose();
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    // ═════════════════════════════════════════════════════════════════════
    // RQ-f: the save refuses what pay would clip (facts 8-11, 7)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Fact 8 (RQ-f; S1-5; AC-2.15; the name is contract; <b>M-34's fact</b>), kind <b>F</b>. A <c>SICK_DAY</c> of 7.40 h on
    /// Thursday 14 May 2026, a weekday søgnehelligdag, is refused 422 with <c>kind</c> <c>paid-absence-day-bound</c>, and
    /// nothing is written.
    ///
    /// <para><b>Expected, derived from the spec.</b> S1-5: the planned-hours figure is 0 on a holiday, so the room is
    /// max(0, 0 - 0 - 0) = 0 and any paid absence breaches it ("paid absence on a holiday ... is refused, like a weekend"):
    /// plannedHours <b>0</b>, maxHours <b>0</b>, totalHours <b>7.40</b>. <c>SICK_DAY</c>, not <c>VACATION</c>: a
    /// quota type on a zero-hour day is refused earlier by the all-types cap's "non-working day" branch, so only a
    /// non-quota credit type reaches the bound.</para>
    ///
    /// <para><b>Red conditions.</b> F: on master the bound read the § 7 nr. 2 per-day norm, 7.40 on a holiday, and the
    /// all-types cap admits a <c>SICK_DAY</c> up to 7.4 h, so the save answers 200 and the 422 assertion fails. M-34 (the
    /// day bound reads the § 7 nr. 2 day on a holiday) does the same at the tip; this is M-34's unique red.</para>
    /// </summary>
    [Fact]
    public async Task PaidAbsenceOnHoliday_Refused()
    {
        var p = await NewPersonAsync();

        using var rsp = await SaveAsync(p, May14, absences: [("SICK_DAY", 7.40m, May14)]);

        var body = await AssertBoundRefusalAsync(rsp);
        Assert.Multiple(
            () => Assert.Equal(0m, body.GetProperty("plannedHours").GetDecimal()),
            () => Assert.Equal(0m, body.GetProperty("maxHours").GetDecimal()),
            () => Assert.Equal(7.40m, body.GetProperty("totalHours").GetDecimal()));
        Assert.Empty(await ReadCurrentAbsencesAsync(p, May14));
    }

    /// <summary>
    /// Fact 9 (RQ-f; AC-2.15; the name is AC-2.15's), kind <b>F</b>. A whole paid customary day given to everyone on
    /// Thursday 24 December 2026 (through the customs writer), then a <c>SICK_DAY</c> of 7.40 h that day: 422
    /// <c>paid-absence-day-bound</c>, nothing written.
    ///
    /// <para><b>Expected, derived from the spec.</b> RQ-f (a): the custom is the day's first claimant; planned 7.40, worked
    /// 0, so the custom is credited min(7.40, 7.40) = <b>7.40</b> and the room left is <b>0</b>.</para>
    ///
    /// <para><b>Red conditions.</b> F: on master the bound took no custom (room 7.40), so the save answers 200.</para>
    /// </summary>
    [Fact]
    public async Task PaidAbsenceOnFullyCreditedDay_Refused()
    {
        var p = await NewPersonAsync();
        await AddCustomAsync(p, WholePaidDay(Dec24));

        using var rsp = await SaveAsync(p, Dec24, absences: [("SICK_DAY", 7.40m, Dec24)]);

        var body = await AssertBoundRefusalAsync(rsp);
        Assert.Multiple(
            () => Assert.Equal(7.40m, body.GetProperty("plannedHours").GetDecimal()),
            () => Assert.Equal(7.40m, body.GetProperty("customaryDayCredit").GetDecimal()),
            () => Assert.Equal(0m, body.GetProperty("maxHours").GetDecimal()));
        Assert.Empty(await ReadCurrentAbsencesAsync(p, Dec24));
    }

    /// <summary>
    /// Fact 10 (S1-5: "the bound covers unpaid leave too"; Fable W1), kind <b>F</b>. On Wednesday 10 June 2026 (planned
    /// 7.40) 4.00 h of work is saved (08:00-12:00); then <c>LEAVE_WITHOUT_PAY</c> 3.70 h is refused 422
    /// <c>paid-absence-day-bound</c>, and 3.40 h is accepted.
    ///
    /// <para><b>Expected, derived from the spec.</b> All absence hours on a day are at most max(0, planned - worked -
    /// custom) = 7.40 - 4.00 - 0 = <b>3.40</b>: 3.70 breaches (maxHours 3.40, workedHours 4.00), 3.40 fits.</para>
    ///
    /// <para><b>Red conditions.</b> F: on master the bound summed the credit-class rows only, so unpaid leave took no room
    /// and the 3.70 save answers 200; the 422 assertion fails.</para>
    /// </summary>
    [Fact]
    public async Task UnpaidLeaveBeyondTheRoom_Refused()
    {
        var p = await NewPersonAsync();
        await AssertOkAsync(await SaveAsync(p, Jun10, workTime: [(Jun10, "08:00", "12:00")]), "the 4 h of work");

        using var over = await SaveAsync(p, Jun10, absences: [("LEAVE_WITHOUT_PAY", 3.70m, Jun10)]);
        var body = await AssertBoundRefusalAsync(over);
        Assert.Multiple(
            () => Assert.Equal(4.00m, body.GetProperty("workedHours").GetDecimal()),
            () => Assert.Equal(3.40m, body.GetProperty("maxHours").GetDecimal()));
        Assert.Empty(await ReadCurrentAbsencesAsync(p, Jun10));

        await AssertOkAsync(await SaveAsync(p, Jun10, absences: [("LEAVE_WITHOUT_PAY", 3.40m, Jun10)]), "unpaid leave at the room");
        Assert.Equal([("LEAVE_WITHOUT_PAY", 3.40m)], await ReadCurrentAbsencesAsync(p, Jun10));
    }

    /// <summary>
    /// Fact 11 (RQ-f; S1-9; ADR-043 D9, provisional item 15), kind <b>F</b>. A part-day paid customary day of part
    /// <c>HOURS</c>, 3.70 h, given to everyone, on Monday 1 June 2026 (through the customs writer): a <c>SICK_DAY</c> of
    /// 4.00 h is refused 422 <c>paid-absence-day-bound</c>, and one of 3.70 h is accepted.
    ///
    /// <para><b>Expected, derived from the spec.</b> The custom is credited 3.70 x 1.0 = 3.70 first, so the room is 7.40 -
    /// 0 - 3.70 = <b>3.70</b>: 4.00 breaches (customaryDayCredit 3.70, maxHours 3.70), 3.70 fits.</para>
    ///
    /// <para><b>Red conditions.</b> F: on master the bound took no custom (room 7.40), so the 4.00 save answers 200.</para>
    /// </summary>
    [Fact]
    public async Task PartDayCustom_SharesTheRoom_Sick370Accepted_Sick400Refused()
    {
        var p = await NewPersonAsync();
        await AddCustomAsync(p, new
        {
            singleDate = Iso(Jun1), kind = "PAID_DAY_OFF", part = "HOURS", partHours = 3.70m, paidMode = "GIVEN_TO_ALL",
            validFrom = "2026-01-01",
        });

        using var over = await SaveAsync(p, Jun1, absences: [("SICK_DAY", 4.00m, Jun1)]);
        var body = await AssertBoundRefusalAsync(over);
        Assert.Multiple(
            () => Assert.Equal(3.70m, body.GetProperty("customaryDayCredit").GetDecimal()),
            () => Assert.Equal(3.70m, body.GetProperty("maxHours").GetDecimal()));
        Assert.Empty(await ReadCurrentAbsencesAsync(p, Jun1));

        await AssertOkAsync(await SaveAsync(p, Jun1, absences: [("SICK_DAY", 3.70m, Jun1)]), "the sick day at the room");
        Assert.Equal([("SICK_DAY", 3.70m)], await ReadCurrentAbsencesAsync(p, Jun1));
    }

    /// <summary>
    /// Fact 7 (S1-5; ADR-043 D2, provisional item 14, R-D36), kind <b>F</b>. The person's organisation sets the credit basis
    /// <c>OFFICE_HOURS</c> with a Monday window of 08:00-15:30 (through the profile writer, from Wednesday 1 April 2026); the
    /// person's fraction is 0.5. On Monday 18 May 2026 the month read serves planned hours and <c>consumptionBasis</c>
    /// <b>3.75</b> and a <c>dailyNorm</c> of <b>3.70</b>; with 1.00 h worked (08:00-09:00) a <c>SICK_DAY</c> of 2.76 h is
    /// refused 422 <c>paid-absence-day-bound</c> (plannedHours 3.75, maxHours 2.75) and one of 2.75 h is accepted.
    ///
    /// <para><b>Expected, derived from the spec.</b> Provisional item 14: planned = round(450 min x 0.5 / 60, 2) = 3.75; the
    /// norm stays round(37 x 0.5 / 5, 2) = 3.70 (paid absence never changes the norm, D1); the room is 3.75 - 1.00 = 2.75.
    /// (The divisor's 3.75 is pinned in Unit, <c>ScreenParityTests.OfficeHoursMonday_HalfTime_PlannedAndDivisor375_NormStays370</c>.)</para>
    ///
    /// <para><b>Red conditions.</b> F: on master the planned figure was the norm share, 3.70: <c>consumptionBasis</c> reads
    /// 3.70 and the 2.75 save is refused (room 2.70), so those assertions fail.</para>
    /// </summary>
    [Fact]
    public async Task OfficeHoursMonday_PlannedAndBoundRead375_NormStays370()
    {
        var p = await NewPersonAsync(fraction: 0.500m);
        await SaveProfileAsync(p, new Dictionary<string, object?>
        {
            ["effectiveFrom"] = "2026-04-01",
            ["paidAbsenceCreditBasis"] = "OFFICE_HOURS",
            ["officeHoursMonStart"] = "08:00:00",
            ["officeHoursMonEnd"] = "15:30:00",
        });

        var month = await MonthAsync(p, 2026, 5);
        Assert.Multiple(
            () => Assert.Equal(3.75m, DayRow(month, May18).GetProperty("plannedHours").GetDecimal()),
            () => Assert.Equal(3.75m, HoursOn(month, "consumptionBasis", May18)),
            () => Assert.Equal(3.70m, HoursOn(month, "dailyNorm", May18)));

        await AssertOkAsync(await SaveAsync(p, May18, workTime: [(May18, "08:00", "09:00")]), "the 1 h of work");
        using var over = await SaveAsync(p, May18, absences: [("SICK_DAY", 2.76m, May18)]);
        var body = await AssertBoundRefusalAsync(over);
        Assert.Multiple(
            () => Assert.Equal(3.75m, body.GetProperty("plannedHours").GetDecimal()),
            () => Assert.Equal(2.75m, body.GetProperty("maxHours").GetDecimal()));
        await AssertOkAsync(await SaveAsync(p, May18, absences: [("SICK_DAY", 2.75m, May18)]), "the sick day at the room");
        Assert.Equal([("SICK_DAY", 2.75m)], await ReadCurrentAbsencesAsync(p, May18));
    }

    /// <summary>
    /// TASK-15050's worked day 3 and its refusal body (R-D64, the declared deviation "the refusal body gains
    /// <c>customaryDayCredit</c>"), kind <b>F</b>. A whole paid customary day given to everyone on Wednesday 10 June 2026
    /// and 3 h of work that day (08:00-11:00); then a <c>SICK_DAY</c> of 0.50 h is refused 422
    /// <c>paid-absence-day-bound</c>, the body naming the custom's credit.
    ///
    /// <para><b>Expected, derived from the spec.</b> RQ-f (a): planned 7.40, worked 3.00; the custom is credited min(7.40,
    /// 7.40 - 3.00) = <b>4.40</b>, leaving room <b>0</b>: customaryDayCredit 4.40, maxHours 0, workedHours 3.00,
    /// plannedHours 7.40.</para>
    ///
    /// <para><b>Red conditions.</b> F: on master the bound took no custom (room 7.40 - 3.00 = 4.40), so the 0.50 save
    /// answers 200.</para>
    /// </summary>
    [Fact]
    public async Task WholePaidCustomWithThreeHoursWorked_AnyAbsenceRefused_TheBodyNamesTheCustomCredit440()
    {
        var p = await NewPersonAsync();
        await AddCustomAsync(p, WholePaidDay(Jun10));
        await AssertOkAsync(await SaveAsync(p, Jun10, workTime: [(Jun10, "08:00", "11:00")]), "the 3 h of work");

        using var rsp = await SaveAsync(p, Jun10, absences: [("SICK_DAY", 0.50m, Jun10)]);

        var body = await AssertBoundRefusalAsync(rsp);
        Assert.Multiple(
            () => Assert.Equal(7.40m, body.GetProperty("plannedHours").GetDecimal()),
            () => Assert.Equal(3.00m, body.GetProperty("workedHours").GetDecimal()),
            () => Assert.Equal(4.40m, body.GetProperty("customaryDayCredit").GetDecimal()),
            () => Assert.Equal(0m, body.GetProperty("maxHours").GetDecimal()));
        Assert.Empty(await ReadCurrentAbsencesAsync(p, Jun10));
    }

    /// <summary>
    /// The child's-sick chain (R-D64, TASK-15050's declared deviation "a day whose paid custom fills the planned day is used
    /// up"; r3.1 S1-9, RQ-f), kind <b>F</b>. An HK person opted in to the child's sick days; a whole paid customary day given
    /// to everyone on Wednesday 10 June 2026. One save of <c>CHILD_SICK_DAY</c> on Tuesday 9 June and
    /// <c>CHILD_SICK_DAY_3</c> on Thursday 11 June (7.40 h each, OK26 gives three days) is accepted, and only those two rows
    /// are stored.
    ///
    /// <para><b>Expected, derived from the spec.</b> An illness counts calendar days (the § 14 remarks); a day with no room
    /// for paid absence before work needs no row, and since RQ-f a whole paid custom leaves none: 7.40 - 7.40 = 0. So 10 June
    /// is the illness's day 2 without a row (none could be saved there: the bound refuses it, fact 9's rule), and the spell
    /// 9-11 June is whole.</para>
    ///
    /// <para><b>Red conditions.</b> F: on master the chain counted only a zero-planned day as used up; 10 June had 7.40
    /// planned, so the save answers 422 <c>child-sick-chain</c> naming <c>CHILD_SICK_DAY_3</c>, and the 200 assertion
    /// fails.</para>
    /// </summary>
    [Fact]
    public async Task ChildSickSpell_AcrossAWholePaidCustom_Accepted_TheCustomDayIsUsedUp()
    {
        var p = await NewPersonAsync();
        await ExecAsync(
            """
            INSERT INTO employee_entitlement_eligibility (employee_id, entitlement_type, eligible, effective_from)
            VALUES (@e, 'CHILD_SICK', TRUE, '0001-01-01')
            """, ("e", p.EmployeeId)); // the opt-in has no writer in this host's scope (ADR-029: no row is ineligible)
        await AddCustomAsync(p, WholePaidDay(Jun10));

        await AssertOkAsync(
            await SaveAsync(p, Jun9, absences: [("CHILD_SICK_DAY", 7.40m, Jun9), ("CHILD_SICK_DAY_3", 7.40m, Jun11)]),
            "the spell across the custom");

        Assert.Equal([("CHILD_SICK_DAY", 7.40m)], await ReadCurrentAbsencesAsync(p, Jun9));
        Assert.Empty(await ReadCurrentAbsencesAsync(p, Jun10));
        Assert.Equal([("CHILD_SICK_DAY_3", 7.40m)], await ReadCurrentAbsencesAsync(p, Jun11));
    }

    /// <summary>
    /// S150 R-5a-142 item 1 (Codex Step 5a BLOCKER; S1-5 "the bound covers unpaid leave too", RQ-f; ADR-043 D2), kind
    /// <b>F</b>: the save may not accept unpaid leave that pay then allocates 0. An HK person at fraction 0.5
    /// saves a whole <c>CARE_DAY</c> of 3.70 h on Wednesday 10 June 2026; HR then back-dates the fraction to 1.0 from Monday
    /// 1 June through the profile writer (<c>PUT /api/admin/employee-profiles/{id}</c>, the real writer, which re-derives the
    /// day's quota use); the person posts <c>LEAVE_WITHOUT_PAY</c> 3.70 h on 10 June without re-posting the care day. That
    /// save is refused 422 <c>paid-absence-day-bound</c> with <c>maxHours</c> <b>0</b>, and nothing is written. The same
    /// leave on Thursday 11 June, a day with no care day, is accepted.
    ///
    /// <para><b>Expected, derived by hand from <c>DayAllocation</c>'s order</b> (paid codes with no quota, then quota codes,
    /// then the whole-day codes, which take all the room left, then unpaid leave, at most the room left):
    /// <list type="bullet">
    ///   <item><description><b>Step 1.</b> At 0.5 the day plans round(37 x 0.5 / 5, 2) = 3.70; the care day posted at
    ///   3.70 is the whole day (the full-day guard) and fits the room 3.70, so it is accepted.</description></item>
    ///   <item><description><b>Step 2.</b> From 1 June the fraction is 1.0: 10 June plans 37 / 5 = 7.40.</description></item>
    ///   <item><description><b>Step 3, 10 June.</b> Worked 0, no custom, room 7.40. The kept care day is a whole-day code,
    ///   so pay allocates it all the room, 7.40; unpaid leave comes last and gets min(3.70, 7.40 - 7.40) = 0. A posted row
    ///   pay would allocate below its stored hours breaches the bound: 422, and the room the leave has is <b>0</b>.
    ///   Summing stored hours instead (3.70 + 3.70 = 7.40 fits 7.40) would accept it.</description></item>
    ///   <item><description><b>11 June.</b> Room 7.40, nothing else on the day: the leave is allocated min(3.70, 7.40) =
    ///   3.70, its stored hours, so it is accepted.</description></item>
    /// </list></para>
    ///
    /// <para><b>Red conditions.</b> A bound that only sums the day's stored hours (3.70 kept + 3.70 posted = 7.40 against
    /// 7.40) answers 200, so the 422 assertion fails; the bound must also judge the day as the allocation sets it
    /// (15050-T/L-12 removes that check and turns this fact red).</para>
    /// </summary>
    [Fact]
    public async Task UnpaidLeaveBesideAKeptCareDay_AfterTheFractionIsRaised_Refused_MaxHoursZero() // S150 R-5a-142
    {
        var p = await NewPersonAsync(fraction: 0.500m);
        await AssertOkAsync(await SaveAsync(p, Jun10, absences: [("CARE_DAY", 3.70m, Jun10)]), "the whole care day at 0.5");

        await BackdateFractionAsync(p, Jun1, 1.000m);
        Assert.Equal(7.40m, DayRow(await MonthAsync(p, 2026, 6), Jun10).GetProperty("plannedHours").GetDecimal()); // the raise is in force

        await AssertOkAsync(await SaveAsync(p, Jun11, absences: [("LEAVE_WITHOUT_PAY", 3.70m, Jun11)]), "unpaid leave on a day with no care day");
        Assert.Equal([("LEAVE_WITHOUT_PAY", 3.70m)], await ReadCurrentAbsencesAsync(p, Jun11));

        using var beside = await SaveAsync(p, Jun10, absences: [("LEAVE_WITHOUT_PAY", 3.70m, Jun10)]);
        var body = await AssertBoundRefusalAsync(beside);
        Assert.Multiple(
            () => Assert.Equal(7.40m, body.GetProperty("plannedHours").GetDecimal()),
            () => Assert.Equal(0m, body.GetProperty("maxHours").GetDecimal()));
        Assert.Equal([("CARE_DAY", 3.70m)], await ReadCurrentAbsencesAsync(p, Jun10));
    }

    // ═════════════════════════════════════════════════════════════════════
    // The month read's served fields (fact 12; TASK-15050 contract 6; P-3)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Fact 12, the planned hours and the new members' shape (P-3; S1-5; ADR-040 D7; R-D64 "consumptionBasis equals
    /// days[].plannedHours"), kind <b>N</b> (<c>days</c>) with F parts. May 2026 for an HK full-timer whose
    /// <c>employment_start_date</c> is Monday 2 March 2020 (set by SQL: no writer in this host's scope sets it): 31
    /// <c>days</c> rows, each with exactly the seven members; on Thursday 14 and Monday 25 May (weekday søgnehelligdage)
    /// <c>plannedHours</c>, <c>dailyNorm</c> and <c>consumptionBasis</c> are <b>0</b>; on Wednesday 13 May they are
    /// <b>7.40</b>; on every day of the month <c>consumptionBasis</c> equals <c>days[].plannedHours</c>; with no custom and
    /// no HR facts every day has no closure, no custom (hours 0) and is on the scheme; and no employment date appears in
    /// <c>days</c>.
    ///
    /// <para><b>Expected, derived from the spec.</b> S1-5: planned is 0 on a holiday, 37 / 5 = 7.40 on a working day; D1:
    /// the norm is 0 on a weekday søgnehelligdag; P-3: the served planned figure is the one the bound and the divisor read;
    /// ADR-040 D7: no employee-facing member carries an employment date.</para>
    ///
    /// <para><b>Red conditions.</b> F: on master <c>dailyNorm</c> and <c>consumptionBasis</c> read 7.40 on 14 and 25 May.
    /// N: <c>days</c> does not exist before TASK-15050; 15050-T/L-5 (the month read serves the norm share as
    /// <c>plannedHours</c>) is not visible on this fixture (no office hours), so the planned member's own red is fact 7's
    /// (3.75 against 3.70).</para>
    /// </summary>
    [Fact]
    public async Task MonthRead_WeekdayHolidays_PlannedNormAndBasisZero_BasisEqualsPlannedEveryDay_NoEmploymentDate()
    {
        var p = await NewPersonAsync();
        await ExecAsync("UPDATE users SET employment_start_date = DATE '2020-03-02' WHERE user_id = @e", ("e", p.EmployeeId));

        var month = await MonthAsync(p, 2026, 5);

        var days = month.GetProperty("days").EnumerateArray().ToList();
        Assert.Equal(31, days.Count);
        foreach (var row in days)
            S118ContractAssert.AssertExactKeySet(row, DayRowKeys, "days row");
        Assert.DoesNotContain("2020-03-02", month.GetProperty("days").GetRawText());
        Assert.Multiple(
            () => Assert.Equal(0m, DayRow(month, May14).GetProperty("plannedHours").GetDecimal()),
            () => Assert.Equal(0m, HoursOn(month, "dailyNorm", May14)),
            () => Assert.Equal(0m, HoursOn(month, "consumptionBasis", May14)),
            () => Assert.Equal(0m, DayRow(month, May25).GetProperty("plannedHours").GetDecimal()),
            () => Assert.Equal(0m, HoursOn(month, "dailyNorm", May25)),
            () => Assert.Equal(0m, HoursOn(month, "consumptionBasis", May25)),
            () => Assert.Equal(7.40m, DayRow(month, May13).GetProperty("plannedHours").GetDecimal()),
            () => Assert.Equal(7.40m, HoursOn(month, "dailyNorm", May13)));
        for (var d = May1; d <= new DateOnly(2026, 5, 31); d = d.AddDays(1))
        {
            var row = DayRow(month, d);
            Assert.Equal(HoursOn(month, "consumptionBasis", d), row.GetProperty("plannedHours").GetDecimal());
            Assert.False(row.GetProperty("closureDay").GetBoolean());
            Assert.False(row.GetProperty("customaryDay").GetBoolean());
            Assert.Equal(0m, row.GetProperty("customaryDayHours").GetDecimal());
            Assert.True(row.GetProperty("onFlexScheme").GetBoolean());
        }
    }

    /// <summary>
    /// Fact 12, the closure flag (P-3 "closure days"; AC-2.16's served half), kind <b>N</b>. A whole <c>CLOSURE_DAY</c> on
    /// Friday 15 May 2026 (through the customs writer): the month read serves <c>closureDay</c> true on that day only, no
    /// paid custom there (customaryDay false, hours 0), and the day keeps its planned hours and norm, 7.40.
    ///
    /// <para><b>Expected, derived from the spec.</b> D-12.P6: a closure day earns nothing and its norm counts, so the screen
    /// can show the debit (-7.40 on an empty day; <c>ScreenParityTests.EmptyClosureDay_ScreenDifferenceMinus740_EqualsPayroll</c>).</para>
    ///
    /// <para><b>Red conditions.</b> N: 15050-T/L-6 (the month read never serves a closure day) gives <c>closureDay</c> false
    /// on 15 May.</para>
    /// </summary>
    [Fact]
    public async Task MonthRead_ClosureDay_IsFlagged_NothingCredited_TheNormCounts()
    {
        var p = await NewPersonAsync();
        await AddCustomAsync(p, new { singleDate = Iso(May15), kind = "CLOSURE_DAY", part = "WHOLE_DAY", validFrom = "2026-01-01" });

        var month = await MonthAsync(p, 2026, 5);

        var row = DayRow(month, May15);
        Assert.Multiple(
            () => Assert.True(row.GetProperty("closureDay").GetBoolean()),
            () => Assert.False(row.GetProperty("customaryDay").GetBoolean()),
            () => Assert.Equal(0m, row.GetProperty("customaryDayHours").GetDecimal()),
            () => Assert.Equal(7.40m, row.GetProperty("plannedHours").GetDecimal()),
            () => Assert.Equal(7.40m, HoursOn(month, "dailyNorm", May15)),
            () => Assert.Equal(
                [Iso(May15)],
                month.GetProperty("days").EnumerateArray()
                    .Where(d => d.GetProperty("closureDay").GetBoolean())
                    .Select(d => d.GetProperty("date").GetString()).ToList()));
    }

    /// <summary>
    /// Fact 12, the custom's hours unclipped (C3-R3; AC-2.17's served half), kind <b>N</b>. A whole paid customary day given
    /// to everyone on Wednesday 10 June 2026 (through the customs writer) and 3 h of work that day (08:00-11:00): the month
    /// read serves <c>customaryDay</c> true and <c>customaryDayHours</c> <b>7.40</b>, not the 4.40 the day's room lets it
    /// credit, with planned hours 7.40.
    ///
    /// <para><b>Expected, derived from the spec.</b> r3.1 P-3 (C3-R3): "The month read serves the custom's hours
    /// unclipped"; the screen computes the credit from the live work (so the credit rises when work is cleared).</para>
    ///
    /// <para><b>Red conditions.</b> N: 15050-T/L-7 (the month read serves the custom clipped by the day's room, min(hours,
    /// planned - worked)) gives 4.40.</para>
    /// </summary>
    [Fact]
    public async Task MonthRead_WholePaidCustomWithThreeHoursTyped_ServesItsHoursUnclipped740()
    {
        var p = await NewPersonAsync();
        await AddCustomAsync(p, WholePaidDay(Jun10));
        await AssertOkAsync(await SaveAsync(p, Jun10, workTime: [(Jun10, "08:00", "11:00")]), "the 3 h of work");

        var month = await MonthAsync(p, 2026, 6);

        var row = DayRow(month, Jun10);
        Assert.Multiple(
            () => Assert.True(row.GetProperty("customaryDay").GetBoolean()),
            () => Assert.False(row.GetProperty("closureDay").GetBoolean()),
            () => Assert.Equal(7.40m, row.GetProperty("customaryDayHours").GetDecimal()),
            () => Assert.Equal(7.40m, row.GetProperty("plannedHours").GetDecimal()));
    }

    /// <summary>
    /// Fact 12, membership per day, and fact 3's screen side from what is served (C3-R4; S1-6; AC-2.18), kind <b>N</b>. June
    /// 2026, 8.00 h worked on each of the 22 weekdays (time-entry projection rows by SQL, as the payroll host facts seed
    /// hours: no writer is the subject here); off the flex scheme from Wednesday 10 June and on again from Saturday 20 June
    /// (through the HR-facts writer). The month read serves <c>onFlexScheme</c> false on exactly 10-19 June (ten days, the
    /// weekend 13-14 included), and the screen's flex total over the served figures (each flagged day's served entries less
    /// its <c>dailyNorm</c>) is <b>+8.40</b>, payroll's flex delta for the month
    /// (<c>ScreenParityTests.IntraMonthMembership_ScreenFlexTotalPlus840_EqualsPayrollDelta</c>).
    ///
    /// <para><b>Expected, derived from the spec.</b> S1-6: an off-scheme day does not enter flex; on-scheme weekdays 1-5, 8,
    /// 9 and 22-26, 29, 30 = 14, each 8.00 - 7.40 = +0.60, total +8.40.</para>
    ///
    /// <para><b>Red conditions.</b> N: 15050-T/L-8 (the month read serves every day on the scheme) flags 10-19 June on and
    /// gives a total of 22 x 0.60 = +13.20.</para>
    /// </summary>
    [Fact]
    public async Task MonthRead_MembershipOffTenthToNineteenth_FlagsTheDays_FlexTotalPlus840()
    {
        var p = await NewPersonAsync();
        for (var d = Jun1; d <= Jun30; d = d.AddDays(1))
        {
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                await SeedHoursAsync(p, d, 8.00m);
        }
        await SaveMembershipAsync(p, Jun10, onFlexScheme: false);
        await SaveMembershipAsync(p, Jun20, onFlexScheme: true);

        var month = await MonthAsync(p, 2026, 6);

        var days = month.GetProperty("days").EnumerateArray().ToList();
        var offDays = days.Where(d => !d.GetProperty("onFlexScheme").GetBoolean())
            .Select(d => d.GetProperty("date").GetString()!).ToList();
        var worked = month.GetProperty("entries").EnumerateArray()
            .GroupBy(e => e.GetProperty("date").GetString()!)
            .ToDictionary(g => g.Key, g => g.Sum(e => e.GetProperty("hours").GetDecimal()));
        var flexTotal = days
            .Where(d => d.GetProperty("onFlexScheme").GetBoolean())
            .Sum(d => worked.GetValueOrDefault(d.GetProperty("date").GetString()!)
                - HoursOn(month, "dailyNorm", DateOnly.Parse(d.GetProperty("date").GetString()!, CultureInfo.InvariantCulture)));

        Assert.Multiple(
            () => Assert.Equal(
                Enumerable.Range(10, 10).Select(day => Iso(new DateOnly(2026, 6, day))).ToList(),
                offDays),
            () => Assert.Equal(22, worked.Count),
            () => Assert.Equal(8.40m, flexTotal));
    }

    /// <summary>
    /// Fact 12, a saved row's credited hours (P-3; DV-9; ADR-043 D2), kind <b>N</b>. A <c>VACATION</c> of 7.40 h saved on
    /// Wednesday 10 June 2026 at fraction 1.0; the dated profile's fraction then becomes 0.946 (by SQL: the served
    /// credited hours are computed when the month is read, from the stored row and the day's planned hours, so no
    /// writer's re-derivation is this fact's subject). The month read serves the row with <c>hours</c> 7.40 and
    /// <c>creditedHours</c> <b>7.00</b>, and the day's planned hours 7.00.
    ///
    /// <para><b>Expected, derived from the spec.</b> Planned = round(37 x 0.946 / 5, 2) = round(7.0004, 2) = 7.00; the row
    /// is allocated min(7.40, 7.00 - 0) = 7.00 (r3.1 P-1's register day, REF:274).</para>
    ///
    /// <para><b>Red conditions.</b> N: <c>creditedHours</c> does not exist before TASK-15050; 15050-T/L-9 (the month read
    /// serves a row's stored hours as its credited hours) gives 7.40.</para>
    /// </summary>
    [Fact]
    public async Task MonthRead_SavedVacationOnADayNowPlanned700_ServedCredited700()
    {
        var p = await NewPersonAsync();
        await AssertOkAsync(await SaveAsync(p, Jun10, absences: [("VACATION", 7.40m, Jun10)]), "the vacation day");
        await ExecAsync("UPDATE employee_profiles SET part_time_fraction = 0.946 WHERE employee_id = @e", ("e", p.EmployeeId));

        var month = await MonthAsync(p, 2026, 6);

        var vacation = Assert.Single(month.GetProperty("absences").EnumerateArray());
        S118ContractAssert.AssertExactKeySet(vacation, AbsenceRowKeys, "absences row");
        Assert.Multiple(
            () => Assert.Equal(Iso(Jun10), vacation.GetProperty("date").GetString()),
            () => Assert.Equal(7.40m, vacation.GetProperty("hours").GetDecimal()),
            () => Assert.Equal(7.00m, vacation.GetProperty("creditedHours").GetDecimal()),
            () => Assert.Equal(7.00m, DayRow(month, Jun10).GetProperty("plannedHours").GetDecimal()));
    }

    /// <summary>
    /// Fact 12, a clock-time custom with no window (W2d-4), kind <b>N</b>. A paid customary day given to everyone of part
    /// <c>FROM_TIME</c> 12:00 on Wednesday 10 June 2026, in an organisation with no office hours, seeded by SQL (from
    /// TASK-15051 the customs writer refuses such a custom, W2d-7, so the state a fact needs is written directly). The month
    /// read answers 200 and serves the day marked (<c>customaryDay</c> true) with <c>customaryDayHours</c> <b>null</b>;
    /// and a <c>SICK_DAY</c> of 7.40 h that day is accepted, the custom counting 0.
    ///
    /// <para><b>Expected, derived from the spec.</b> W2d-4: only the office-hours refusal of a <c>FROM_TIME</c> custom maps to
    /// "hours unknown"; the month read serves the custom marked with its hours null; the bound and the derivation treat an
    /// unknown custom as 0 credit, and neither fails.</para>
    ///
    /// <para><b>Red conditions.</b> N: 15050-T/L-10 (an unknown custom's hours served as 0) gives 0 where null is expected; a
    /// read that let the refusal through would answer 500.</para>
    /// </summary>
    [Fact]
    public async Task MonthRead_FromTimeCustomWithNoWindow_ServedMarkedHoursNull_AndTheSaveCountsItZero()
    {
        var p = await NewPersonAsync();
        await ExecAsync(
            """
            INSERT INTO customary_days (org_id, agreement_code, single_date, kind, part, part_from_time, paid_mode, status,
                                        valid_from, created_by)
            VALUES (@org, NULL, @d, 'PAID_DAY_OFF', 'FROM_TIME', TIME '12:00', 'GIVEN_TO_ALL', 'ACTIVE', DATE '2026-01-01', 'S150-TEST')
            """, ("org", p.OrgId), ("d", Jun10));

        var month = await MonthAsync(p, 2026, 6);

        var row = DayRow(month, Jun10);
        Assert.Multiple(
            () => Assert.True(row.GetProperty("customaryDay").GetBoolean()),
            () => Assert.False(row.GetProperty("closureDay").GetBoolean()),
            () => Assert.Equal(JsonValueKind.Null, row.GetProperty("customaryDayHours").ValueKind),
            () => Assert.Equal(7.40m, row.GetProperty("plannedHours").GetDecimal()));

        await AssertOkAsync(await SaveAsync(p, Jun10, absences: [("SICK_DAY", 7.40m, Jun10)]), "a sick day under an unknown custom");
        Assert.Equal([("SICK_DAY", 7.40m)], await ReadCurrentAbsencesAsync(p, Jun10));
    }

    /// <summary>
    /// Ruling T8's nuance (R-D64, TASK-15050's declared deviation "a record gap on a weekday holiday no longer fails the
    /// month"), kind <b>F</b>. The person's agreement-code rows leave Thursday 14 May 2026 uncovered (one ends on 14 May,
    /// exclusive, the next starts on 15 May; by SQL, a gap no writer makes on purpose). The month read for May answers
    /// 200, and 14 May serves planned hours, <c>dailyNorm</c> and <c>consumptionBasis</c> 0; the days either side keep
    /// 7.40.
    ///
    /// <para><b>Expected, derived from the spec.</b> A søgnehelligdag carries no norm and no planned hours (D1, S1-5), so no
    /// record is read for it; a gap on such a day is not a working-day gap, which alone fails the month (ruling T8).</para>
    ///
    /// <para><b>Red conditions.</b> F: on master the daily-norm rows read the record on every weekday, 14 May included, and
    /// the gap fails the month read, so the 200 assertion fails.</para>
    /// </summary>
    [Fact]
    public async Task MonthRead_RecordGapOnAWeekdayHoliday_Served200_TheHolidayZero()
    {
        var p = await NewPersonAsync();
        await ExecAsync(
            "UPDATE user_agreement_codes SET effective_to = DATE '2026-05-14' WHERE user_id = @e AND effective_to IS NULL",
            ("e", p.EmployeeId));
        await ExecAsync(
            """
            INSERT INTO user_agreement_codes (assignment_id, user_id, agreement_code, effective_from, effective_to, version)
            VALUES (gen_random_uuid(), @e, 'HK', DATE '2026-05-15', NULL, 1)
            """, ("e", p.EmployeeId));

        var month = await MonthAsync(p, 2026, 5);

        Assert.Multiple(
            () => Assert.Equal(0m, DayRow(month, May14).GetProperty("plannedHours").GetDecimal()),
            () => Assert.Equal(0m, HoursOn(month, "dailyNorm", May14)),
            () => Assert.Equal(0m, HoursOn(month, "consumptionBasis", May14)),
            () => Assert.Equal(7.40m, HoursOn(month, "dailyNorm", May13)),
            () => Assert.Equal(7.40m, HoursOn(month, "dailyNorm", May15)));
    }

    // ═════════════════════════════════════════════════════════════════════
    // The day's flex daily credit cap (S150 R-5a-144 items 3 and 6)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// S150 R-5a-144 item 3, kind <b>N</b> (<c>days[].flexDailyCreditCapHours</c>, which the fix creates). The person's
    /// organisation's HK OK26 local profile sets a daily flex credit cap of 13 h from Wednesday 1 April 2026 (through the
    /// profile writer). The month read for May 2026 serves <b>13.00</b> on every one of its 31 days: working days, the weekend
    /// (Saturday 16 May) and the søgnehelligdage (Thursday 14 May) alike.
    ///
    /// <para><b>Expected, derived from the spec.</b> R-5a-144 item 3: the cap comes from the day's own dated configuration
    /// (central, position, local; ADR-043 D12), the one payroll freezes for the day; payroll caps work on every flex-scheme
    /// day (FlexBalanceRule), weekend days and holidays included, so a day a record covers carries it.</para>
    ///
    /// <para><b>Red conditions.</b> N: 15050-T/L-14 (the cap always served null) fails every day's 13.00.</para>
    /// </summary>
    [Fact]
    public async Task MonthRead_DailyCreditCap13_ServedOnEveryCoveredDay_WeekendAndHolidayIncluded()
    {
        var p = await NewPersonAsync();
        await SaveProfileAsync(p, new Dictionary<string, object?>
        {
            ["effectiveFrom"] = "2026-04-01",
            ["flexDailyCreditCapHours"] = 13m,
        });

        var month = await MonthAsync(p, 2026, 5);

        var caps = CapsByDay(month);
        Assert.Multiple(
            () => Assert.Equal(31, caps.Count),
            () => Assert.All(caps, c => Assert.Equal(13.00m, c.Value)),
            () => Assert.Equal(13.00m, caps[May14]),                  // a søgnehelligdag
            () => Assert.Equal(13.00m, caps[new DateOnly(2026, 5, 16)])); // a Saturday
    }

    /// <summary>
    /// S150 R-5a-144 item 3, kind <b>N</b>. The same cap of 13 from Wednesday 1 April 2026, then a dated change through the
    /// profile writer (a later version, <c>If-Match</c> the first): a cap of 11 h from Wednesday 17 June 2026. The month read
    /// for June 2026 serves <b>13.00</b> on 1-16 June and <b>11.00</b> on 17-30 June.
    ///
    /// <para><b>Expected, derived from the spec.</b> Each day reads its own dated configuration (R-5a-144 item 3; ADR-043 D12;
    /// R-D30's keys), never the month-end one: the version in force on 16 June is the first (13), from 17 June the second
    /// (11). Both are at or above the 7.40 floor (R-D54).</para>
    ///
    /// <para><b>Red conditions.</b> N: 15050-T/L-13 (each day's cap taken from the month-end configuration) serves 11.00 on
    /// 1-16 June; 15050-T/L-14 (always null) serves null throughout.</para>
    /// </summary>
    [Fact]
    public async Task MonthRead_DailyCreditCapChangedMidMonth_OldBeforeNewFromItsDay()
    {
        var p = await NewPersonAsync();
        var version = await SaveProfileAsync(p, new Dictionary<string, object?>
        {
            ["effectiveFrom"] = "2026-04-01",
            ["flexDailyCreditCapHours"] = 13m,
        });
        await SupersedeProfileAsync(p, version, new Dictionary<string, object?>
        {
            ["effectiveFrom"] = "2026-06-17",
            ["flexDailyCreditCapHours"] = 11m,
        });

        var caps = CapsByDay(await MonthAsync(p, 2026, 6));

        Assert.Multiple(
            () => Assert.Equal(30, caps.Count),
            () => Assert.All(caps.Where(c => c.Key < new DateOnly(2026, 6, 17)), c => Assert.Equal(13.00m, c.Value)),
            () => Assert.All(caps.Where(c => c.Key >= new DateOnly(2026, 6, 17)), c => Assert.Equal(11.00m, c.Value)),
            () => Assert.Equal(13.00m, caps[new DateOnly(2026, 6, 16)]),
            () => Assert.Equal(11.00m, caps[new DateOnly(2026, 6, 17)]));
    }

    /// <summary>
    /// S150 R-5a-144 item 3, kind <b>N</b>. A person whose organisation has no local profile: no configured cap, so every day
    /// of June 2026 serves <c>flexDailyCreditCapHours</c> <b>null</b> (the member present, its value null).
    ///
    /// <para><b>Expected, derived from the spec.</b> R-5a-144 item 3: null when no cap is configured; the cap is a local
    /// profile setting (ADR-043 D6, the institution's own flex rules), and the central configuration sets none.</para>
    ///
    /// <para><b>Red conditions.</b> N: a read that served a figure where none is configured (0, or a default) fails the null
    /// assertion; the member missing fails the key lookup.</para>
    /// </summary>
    [Fact]
    public async Task MonthRead_NoDailyCreditCap_ServedNull()
    {
        var p = await NewPersonAsync();

        var month = await MonthAsync(p, 2026, 6);

        var rows = month.GetProperty("days").EnumerateArray().ToList();
        Assert.Equal(30, rows.Count);
        Assert.All(rows, r => Assert.Equal(JsonValueKind.Null, r.GetProperty("flexDailyCreditCapHours").ValueKind));
    }

    /// <summary>
    /// S150 R-5a-144 item 3, kind <b>N</b>. The cap of 13 from Wednesday 1 April 2026 (through the profile writer); the
    /// person's dated profile ends on Friday 19 June 2026 (its <c>effective_to</c> is Saturday 20 June, end-exclusive), set
    /// by SQL only to choose the date: the state is reachable, because HR's soft-delete closes a record at today
    /// (<c>EmployeeProfileRepository</c>'s close step) and a record starting mid-month leaves the days before it uncovered
    /// (the <c>ScreenMonthNormTests</c> precedent). The month read for June 2026 answers 200 and serves
    /// <b>13.00</b> on Friday 19 June and <b>null</b> on Saturday 20 and Monday 22 June, where the planned hours are null too.
    ///
    /// <para><b>Expected, derived from the spec.</b> R-5a-144 item 3: null where no dated profile covers the day; a day no
    /// record covers has no configuration of its own (ADR-023 D3: the screen renders, blank).</para>
    ///
    /// <para><b>Red conditions.</b> N: 15050-T/L-13 (the month-end configuration, which no record covers) serves null on 19
    /// June; 15050-T/L-14 (always null) too.</para>
    /// </summary>
    [Fact]
    public async Task MonthRead_DailyCreditCap_NullOnADayNoRecordCovers()
    {
        var p = await NewPersonAsync();
        await SaveProfileAsync(p, new Dictionary<string, object?>
        {
            ["effectiveFrom"] = "2026-04-01",
            ["flexDailyCreditCapHours"] = 13m,
        });
        await ExecAsync(
            "UPDATE employee_profiles SET effective_to = DATE '2026-06-20' WHERE employee_id = @e AND effective_to IS NULL",
            ("e", p.EmployeeId));

        var month = await MonthAsync(p, 2026, 6);

        var caps = CapsByDay(month);
        Assert.Multiple(
            () => Assert.Equal(13.00m, caps[new DateOnly(2026, 6, 19)]),
            () => Assert.Null(caps[Jun20]),
            () => Assert.Null(caps[new DateOnly(2026, 6, 22)]),
            () => Assert.Equal(JsonValueKind.Null, DayRow(month, new DateOnly(2026, 6, 22)).GetProperty("plannedHours").ValueKind));
    }

    /// <summary>Each day's served cap, by date (null where the member is null).</summary>
    private static Dictionary<DateOnly, decimal?> CapsByDay(JsonElement month) =>
        month.GetProperty("days").EnumerateArray().ToDictionary(
            d => DateOnly.Parse(d.GetProperty("date").GetString()!, CultureInfo.InvariantCulture),
            d => d.GetProperty("flexDailyCreditCapHours").ValueKind == JsonValueKind.Null
                ? (decimal?)null
                : d.GetProperty("flexDailyCreditCapHours").GetDecimal());

    // ═════════════════════════════════════════════════════════════════════
    // The world
    // ═════════════════════════════════════════════════════════════════════

    private sealed record Person(string EmployeeId, string OrgId);

    /// <summary>One HK OK26 person (fraction <paramref name="fraction"/>, record from 0001-01-01) in an organisation of their own.</summary>
    private async Task<Person> NewPersonAsync(decimal fraction = 1.000m)
    {
        var tag = Guid.NewGuid().ToString("N")[..10];
        var person = new Person("emp_s150_t50_" + tag, "S150T50_" + tag.ToUpperInvariant());
        await RegressionSeed.SeedEmployeeAsync(
            _harness.ConnectionString, person.EmployeeId, person.OrgId, "HK", "OK26", partTimeFraction: fraction);
        return person;
    }

    private static object WholePaidDay(DateOnly day) => new
    {
        singleDate = Iso(day), kind = "PAID_DAY_OFF", part = "WHOLE_DAY", paidMode = "GIVEN_TO_ALL", validFrom = "2026-01-01",
    };

    /// <summary>A customary day of the person's organisation through the customs writer; asserts 201.</summary>
    private async Task AddCustomAsync(Person person, object body)
    {
        using var rsp = await _admin.PostAsJsonAsync($"/api/config/{person.OrgId}/customary-days", body);
        var text = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.Created, $"customary day: expected 201, got {(int)rsp.StatusCode}: {text}");
    }

    /// <summary>The first save of the person's organisation's HK OK26 local profile through the profile writer; asserts 200.</summary>
    private Task<long> SaveProfileAsync(Person person, IDictionary<string, object?> body) =>
        PutProfileAsync(person, body, ifMatchVersion: null);

    /// <summary>A later dated version of the person's organisation's HK OK26 local profile through the profile writer
    /// (<c>If-Match</c> the current version); asserts 200 and returns the new version.</summary>
    private Task<long> SupersedeProfileAsync(Person person, long currentVersion, IDictionary<string, object?> body) =>
        PutProfileAsync(person, body, currentVersion);

    private async Task<long> PutProfileAsync(Person person, IDictionary<string, object?> body, long? ifMatchVersion)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/config/{person.OrgId}/profile/HK/OK26")
        {
            Content = JsonContent.Create(body),
        };
        if (ifMatchVersion is { } version)
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        else
            request.Headers.TryAddWithoutValidation("If-None-Match", "*");
        using var rsp = await _admin.SendAsync(request);
        var text = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.OK, $"profile save: expected 200, got {(int)rsp.StatusCode}: {text}");
        return long.Parse(rsp.Headers.ETag!.Tag.Trim('"'), CultureInfo.InvariantCulture);
    }

    /// <summary>One HR-facts save of the person's flex membership from <paramref name="from"/>; the first with
    /// <c>If-None-Match: *</c>, each later one with <c>If-Match</c> the version the previous answered; asserts 200.</summary>
    private async Task SaveMembershipAsync(Person person, DateOnly from, bool onFlexScheme)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/admin/employees/{person.EmployeeId}/hr-facts")
        {
            Content = JsonContent.Create(new { effectiveFrom = Iso(from), onFlexScheme }),
        };
        if (_factsVersion.TryGetValue(person.EmployeeId, out var version))
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        else
            request.Headers.TryAddWithoutValidation("If-None-Match", "*");
        using var rsp = await _admin.SendAsync(request);
        var text = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.OK, $"HR facts from {Iso(from)}: expected 200, got {(int)rsp.StatusCode}: {text}");
        _factsVersion[person.EmployeeId] = long.Parse(rsp.Headers.ETag!.Tag.Trim('"'), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A back-dated change of the person's part-time fraction from <paramref name="from"/> through the employee-profile writer
    /// (<c>PUT /api/admin/employee-profiles/{id}</c>, <c>If-Match</c> the profile's current version); asserts 200.
    /// </summary>
    private async Task BackdateFractionAsync(Person person, DateOnly from, decimal fraction)
    {
        using var current = await _admin.GetAsync($"/api/admin/employee-profiles/{person.EmployeeId}");
        var currentText = await current.Content.ReadAsStringAsync();
        Assert.True(current.StatusCode == HttpStatusCode.OK, $"profile read: expected 200, got {(int)current.StatusCode}: {currentText}");
        var version = JsonDocument.Parse(currentText).RootElement.GetProperty("version").GetInt64();

        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/admin/employee-profiles/{person.EmployeeId}")
        {
            Content = JsonContent.Create(new
            {
                effectiveFrom = Iso(from), partTimeFraction = fraction, position = (string?)null, employmentCategory = (string?)null,
            }),
        };
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        using var rsp = await _admin.SendAsync(request);
        var text = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.OK, $"profile back-date from {Iso(from)}: expected 200, got {(int)rsp.StatusCode}: {text}");
    }

    /// <summary>A time-entry projection row of <paramref name="hours"/> on <paramref name="date"/> (the payroll host facts' seed).</summary>
    private Task SeedHoursAsync(Person person, DateOnly date, decimal hours) =>
        ExecAsync(
            """
            INSERT INTO time_entries_projection
                (event_id, employee_id, date, hours, agreement_code, ok_version, voluntary_unsocial_hours, occurred_at, outbox_id)
            VALUES (gen_random_uuid(), @emp, @date, @hours, 'HK', 'OK26', FALSE, NOW(), @outbox)
            """,
            ("emp", person.EmployeeId), ("date", date), ("hours", hours), ("outbox", Interlocked.Increment(ref _outboxSeq)));

    /// <summary>One Skema save of the month of <paramref name="month"/> as the person: absences (code, hours, date) and
    /// work-time days (one interval each); either may be omitted.</summary>
    private Task<HttpResponseMessage> SaveAsync(
        Person person, DateOnly month,
        (string Type, decimal Hours, DateOnly Date)[]? absences = null,
        (DateOnly Date, string Start, string End)[]? workTime = null)
    {
        var request = new Dictionary<string, object> { ["year"] = month.Year, ["month"] = month.Month };
        if (absences is not null)
            request["absences"] = absences.Select(a => new { date = Iso(a.Date), absenceType = a.Type, hours = a.Hours }).ToArray();
        if (workTime is not null)
            request["workTime"] = workTime
                .Select(w => new { date = Iso(w.Date), intervals = new[] { new { start = w.Start, end = w.End } } })
                .ToArray();
        var client = EmployeeClient(_saveHost, person);
        return client.PostAsJsonAsync($"/api/skema/{person.EmployeeId}/save", request);
    }

    /// <summary>The Skema month read as the person; asserts 200.</summary>
    private async Task<JsonElement> MonthAsync(Person person, int year, int month)
    {
        using var client = EmployeeClient(_host, person);
        using var rsp = await client.GetAsync($"/api/skema/{person.EmployeeId}/month?year={year}&month={month}");
        var text = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.OK, $"the month read {year}-{month}: expected 200, got {(int)rsp.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private static HttpClient EmployeeClient(WebApplicationFactory<Program> host, Person person)
    {
        var client = host.CreateClient();
        var token = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = DevSigningKey,
            ExpirationMinutes = 60,
        }).GenerateToken(
            employeeId: person.EmployeeId, name: person.EmployeeId, role: StatsTidRoles.Employee, agreementCode: "HK",
            orgId: person.OrgId, scopes: new[] { new RoleScope(StatsTidRoles.Employee, person.OrgId, "ORG_ONLY") });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static JsonElement DayRow(JsonElement month, DateOnly day) =>
        month.GetProperty("days").EnumerateArray().Single(d => d.GetProperty("date").GetString() == Iso(day));

    private static decimal HoursOn(JsonElement month, string member, DateOnly day) =>
        month.GetProperty(member).EnumerateArray().Single(d => d.GetProperty("date").GetString() == Iso(day))
            .GetProperty("hours").GetDecimal();

    private static async Task AssertOkAsync(HttpResponseMessage rsp, string what)
    {
        using (rsp)
        {
            var text = await rsp.Content.ReadAsStringAsync();
            Assert.True(rsp.StatusCode == HttpStatusCode.OK, $"{what}: expected 200, got {(int)rsp.StatusCode}: {text}");
        }
    }

    private static async Task<JsonElement> AssertBoundRefusalAsync(HttpResponseMessage rsp)
    {
        var text = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.UnprocessableEntity,
            $"expected the day-bound 422, got {(int)rsp.StatusCode}: {text}");
        var body = JsonDocument.Parse(text).RootElement.Clone();
        Assert.Equal(BoundKind, body.GetProperty("kind").GetString());
        return body;
    }

    /// <summary>The current (not superseded) absence rows of the day, ordered by type.</summary>
    private async Task<(string Type, decimal Hours)[]> ReadCurrentAbsencesAsync(Person person, DateOnly date)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT absence_type, hours FROM absences_projection
            WHERE employee_id = @e AND date = @d AND superseded_by_outbox_id IS NULL
            ORDER BY absence_type
            """, conn);
        cmd.Parameters.AddWithValue("e", person.EmployeeId);
        cmd.Parameters.AddWithValue("d", date);
        var rows = new List<(string, decimal)>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            rows.Add((r.GetString(0), r.GetDecimal(1)));
        return rows.ToArray();
    }

    private async Task ExecAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // each sql is a literal at its call site; values flow through parameters (QUAL-073).
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        await cmd.ExecuteNonQueryAsync();
    }

    private static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
