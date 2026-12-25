using StatsTid.SharedKernel.Calendar;

namespace StatsTid.Tests.Unit;

/// <summary>
/// Direct rows for <see cref="AccrualMath.EarnedToDate"/>: vacation counted by the day (S156, QUAL-308
/// and QUAL-360; REFINEMENT-s156-r3 C1 and C2, rulings 9 to 12). Every expected number is a literal
/// worked out by hand from the state's rule; no row asks the method for its own answer.
///
/// <para>The rule, per month of the earning year, over the days the person was employed in it:
/// vacation 2.08 for a whole month, else 0.07 x days (at most 2.08); any other type 0.42 x days /
/// days in the month; both x quota / 25 (vacation) or / 5 (others). Twelve whole months are exactly the
/// quota, the sum never exceeds it, only the twelve months from the year start count, and the total is
/// rounded once, to two decimals, ties to even.</para>
///
/// <para>A month counts when it has ended, on its last day; for a leaver, on the last employed day.</para>
/// </summary>
public class AccrualMathTests
{
    private const string Vacation = "VACATION";
    private const string SpecialHoliday = "SPECIAL_HOLIDAY";

    // The vacation year runs from 1 September; særlige feriedage are earned by calendar year.
    private static readonly DateOnly VacationYear = new(2025, 9, 1);
    private static readonly DateOnly Calendar2025 = new(2025, 1, 1);
    private static readonly DateOnly Calendar2026 = new(2026, 1, 1);

    private static decimal Earned(
        string type, decimal quota, DateOnly yearStart, DateOnly asOf,
        DateOnly? hired = null, DateOnly? lastDay = null)
        => AccrualMath.EarnedToDate(type, quota, yearStart, hired, asOf, lastDay);

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    // ── C-1: hired 31 March 2026, last day 1 May 2026 ──

    /// <summary>Red conditions: today 3 whole months (Mar to May) = 25 x 3/12 = 6.25.
    /// March 1 day 0.07, April whole 2.08, May 1 day 0.07 = 2.22.</summary>
    [Fact]
    [Trait("S156", "RED")]
    public void Vacation_HiredOnTheLastDayOfAMonth_LeftOnTheFirstDayOfAMonth_Is2Point22()
        => Assert.Equal(2.22m, Earned(Vacation, 25m, VacationYear, D(2026, 8, 31), D(2026, 3, 31), D(2026, 5, 1)));

    /// <summary>Red conditions: today 5 x 3/12 = 1.25. March 0.42 x 1/31 = 0.013548, April 0.42,
    /// May 0.013548; sum 0.447097, rounded 0.45.</summary>
    [Fact]
    [Trait("S156", "RED")]
    public void SpecialHoliday_TwoSingleDaysAndAWholeMonth_Is0Point45()
        => Assert.Equal(0.45m, Earned(SpecialHoliday, 5m, Calendar2026, D(2026, 12, 31), D(2026, 3, 31), D(2026, 5, 1)));

    // ── C-2: part months of vacation ──

    /// <summary>Red conditions: today 25/12 = 2.0833... . "Whole month" is tested first: 28 days x 0.07
    /// would give 1.96, the failure M2 ("whole month is not tested first") must produce.</summary>
    [Fact]
    [Trait("S156", "RED")]
    public void Vacation_AWholeFebruary_Is2Point08()
        => Assert.Equal(2.08m, Earned(Vacation, 25m, VacationYear, D(2026, 2, 28), hired: D(2026, 2, 1)));

    /// <summary>Red conditions: today 25/12 = 2.0833... . Hired 2 February: 27 days x 0.07 = 1.89.</summary>
    [Fact]
    [Trait("S156", "RED")]
    public void Vacation_TwentySevenDaysOfFebruary_Is1Point89()
        => Assert.Equal(1.89m, Earned(Vacation, 25m, VacationYear, D(2026, 2, 28), hired: D(2026, 2, 2)));

    /// <summary>A leap year's February, hired on the 2nd: 28 of 29 days is not a whole month, 28 x 0.07 =
    /// 1.96. GUARD: mutation is a month length fixed at 28 days for February, giving 2.08.</summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public void Vacation_TwentyEightDaysOfALeapFebruary_Is1Point96()
        => Assert.Equal(1.96m, Earned(Vacation, 25m, D(2023, 9, 1), D(2024, 2, 29), hired: D(2024, 2, 2)));

    /// <summary>Hired 10 March, last day 20 March: 11 days x 0.07 = 0.77, read at the year's end. GUARD:
    /// mutation is counting from the month's first day (20 x 0.07 = 1.40) or to its last (22 x 0.07 = 1.54).</summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public void Vacation_HiredAndLeftInTheSameMonth_Is0Point77()
        => Assert.Equal(0.77m, Earned(Vacation, 25m, VacationYear, D(2026, 8, 31), D(2026, 3, 10), D(2026, 3, 20)));

    // ── the month that is not over ──

    /// <summary>
    /// Employed for the whole year, read on 15 October 2025: September 2.08, and nothing for October, which
    /// has not ended. Red conditions: a month that counts from its first day gives 4.16.
    /// </summary>
    [Fact]
    [Trait("S159", "RED")]
    public void AMonthUnderWay_DoesNotCount_2Point08On15October()
        => Assert.Equal(2.08m, Earned(Vacation, 25m, VacationYear, D(2025, 10, 15)));

    /// <summary>
    /// Vacation read inside a month that has not ended, or whose last day for the person has not come. A whole
    /// month 2.08; 1 to 20 October 20 x 0.07 = 1.40; 20 to 31 October 12 x 0.07 = 0.84. Red conditions: a month
    /// that counts from its first day gives 2.08, 4.16, 4.16, 6.24, 3.48, 0.84 and 0.84.
    /// </summary>
    [Theory]
    [Trait("S159", "RED")]
    [InlineData("2025-09-01", null, "2025-09-15", "0")]
    [InlineData("2025-09-01", null, "2025-10-14", "2.08")]
    [InlineData("2025-09-01", null, "2025-10-30", "2.08")]
    [InlineData("2025-09-01", null, "2025-11-01", "4.16")]
    [InlineData("2025-09-01", "2025-10-20", "2025-10-19", "2.08")]
    [InlineData("2025-10-20", null, "2025-10-15", "0")]
    [InlineData("2025-10-20", null, "2025-10-25", "0")]
    public void AMonthNotOver_GivesNothingYet(string hired, string? lastDay, string asOf, string expected)
        => AssertEarned(hired, lastDay, asOf, expected);

    /// <summary>
    /// The month counts ON its last day, and for a leaver on the last employed day, not at the calendar
    /// month's end. GUARD: mutations are a month that counts only from the day after (2.08, 4.16, 3.48 and
    /// 0.84 are missing their last month) and a leaver's last month that waits for the month's end (2.08 on
    /// 20 and 25 October).
    /// </summary>
    [Theory]
    [Trait("S159", "GUARD")]
    [InlineData("2025-09-01", null, "2025-09-30", "2.08")]
    [InlineData("2025-09-01", null, "2025-10-31", "4.16")]
    [InlineData("2025-09-01", "2025-10-20", "2025-10-20", "3.48")]
    [InlineData("2025-09-01", "2025-10-20", "2025-10-25", "3.48")]
    [InlineData("2025-10-20", null, "2025-10-31", "0.84")]
    public void AMonthCounts_OnItsLastDay(string hired, string? lastDay, string asOf, string expected)
        => AssertEarned(hired, lastDay, asOf, expected);

    private static void AssertEarned(string hired, string? lastDay, string asOf, string expected)
        => Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            Earned(Vacation, 25m, VacationYear, DateOnly.Parse(asOf), DateOnly.Parse(hired),
                lastDay is null ? null : DateOnly.Parse(lastDay)));

    /// <summary>
    /// The date shown beside the number, vacation year 2025. It is the end of the person's last credited month;
    /// from the last employed day on it is the date read (ADR-040 D7), which on that day is the leaving date;
    /// null when nothing is credited. Red conditions: a date taken from the calendar gives a date in the null rows, and a
    /// leaving date shown gives 2025-10-20 for 25 October.
    /// </summary>
    [Theory]
    [Trait("S159", "RED")]
    [InlineData("2025-09-01", null, "2025-09-15", null)]
    [InlineData("2025-09-01", null, "2025-09-30", "2025-09-30")]
    [InlineData("2025-09-01", null, "2025-10-15", "2025-09-30")]
    [InlineData("2025-09-01", null, "2025-10-31", "2025-10-31")]
    [InlineData(null, null, "2026-08-31", "2026-08-31")]
    [InlineData("2025-10-20", null, "2025-10-25", null)]
    [InlineData("2025-10-20", null, "2025-11-05", "2025-10-31")]
    [InlineData("2025-09-01", "2025-10-20", "2025-10-19", "2025-09-30")]
    [InlineData("2025-09-01", "2025-10-20", "2025-10-20", "2025-10-20")]
    [InlineData("2025-09-01", "2025-10-20", "2025-10-25", "2025-10-25")]
    [InlineData("2025-09-01", "2025-10-31", "2025-12-15", "2025-12-15")]
    [InlineData("2024-01-01", "2025-06-30", "2025-10-15", null)]
    public void EarnedThrough_IsThePersonsOwnDate(string? hired, string? lastDay, string asOf, string? expected)
    {
        static DateOnly? Date(string? text) => text is null ? null : DateOnly.Parse(text);
        Assert.Equal(Date(expected),
            AccrualMath.EarnedThrough(VacationYear, Date(hired), DateOnly.Parse(asOf), Date(lastDay)));
    }

    /// <summary>Another monthly type follows the same rule while its earning year runs: read on 15 October,
    /// nine whole months, 9 x 0.42 = 3.78. Red conditions: 4.20.</summary>
    [Fact]
    [Trait("S159", "RED")]
    public void SpecialHoliday_InsideTheEarningYear_AMonthUnderWayDoesNotCount()
        => Assert.Equal(3.78m, Earned(SpecialHoliday, 5m, Calendar2025, D(2025, 10, 15)));

    /// <summary>
    /// Særlige feriedage are taken after their earning year, so a date inside a month gives the whole year's
    /// figure: hired 1 July 2025, 6 x 0.42 = 2.52. GUARD: mutation is judging the earning year's months by the
    /// day of the month read.
    /// </summary>
    [Theory]
    [Trait("S159", "GUARD")]
    [InlineData(2026, 5, 6)]
    [InlineData(2026, 5, 15)]
    [InlineData(2027, 4, 14)]
    public void SpecialHoliday_InsideAMonthOfTheTakingPeriod_IsTheWholeEarningYear(int y, int m, int d)
        => Assert.Equal(2.52m, Earned(SpecialHoliday, 5m, Calendar2025, D(y, m, d), hired: D(2025, 7, 1)));

    /// <summary>Red conditions: today 25/12 = 2.0833... . Hired 2 March: 30 of 31 days is
    /// 30 x 0.07 = 2.10, held at 2.08.</summary>
    [Fact]
    [Trait("S156", "RED")]
    public void Vacation_ThirtyOfThirtyOneDays_IsCappedAtAWholeMonth()
        => Assert.Equal(2.08m, Earned(Vacation, 25m, VacationYear, D(2026, 3, 31), hired: D(2026, 3, 2)));

    /// <summary>Red conditions: today 25/12 = 2.0833... . Hired 15 March: 17 days x 0.07 = 1.19.</summary>
    [Fact]
    [Trait("S156", "RED")]
    public void Vacation_HiredThe15th_TheMonthAloneIs1Point19()
        => Assert.Equal(1.19m, Earned(Vacation, 25m, VacationYear, D(2026, 3, 31), hired: D(2026, 3, 15)));

    /// <summary>Red conditions: today 25 x 7/12 = 14.5833... . Sep to Feb 6 x 2.08 = 12.48, March 1 to 15
    /// 15 x 0.07 = 1.05; 13.53.</summary>
    [Fact]
    [Trait("S156", "RED")]
    public void Vacation_FromSeptemberToTheLastDay15March_Is13Point53()
        => Assert.Equal(13.53m, Earned(Vacation, 25m, VacationYear, D(2026, 3, 15), lastDay: D(2026, 3, 15)));

    /// <summary>Red conditions: today 25 x 11/12 = 22.9166... . 11 x 2.08 = 22.88.</summary>
    [Fact]
    [Trait("S156", "RED")]
    public void Vacation_ElevenWholeMonths_Is22Point88()
        => Assert.Equal(22.88m, Earned(Vacation, 25m, VacationYear, D(2026, 7, 31)));

    /// <summary>GUARD: passes today. Mutation: sum 12 x 2.08 = 24.96 instead of giving twelve whole months
    /// the whole quota.</summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public void Vacation_TwelveWholeMonths_IsExactlyTheQuota()
        => Assert.Equal(25m, Earned(Vacation, 25m, VacationYear, D(2026, 8, 31)));

    /// <summary>Red conditions: today 25 (12 months). Hired 2 September: September 29 days x 0.07 = 2.03,
    /// plus 11 x 2.08 = 22.88; 24.91. A year that has a part month is not "twelve whole months".</summary>
    [Fact]
    [Trait("S156", "RED")]
    public void Vacation_AYearWithOneDayMissing_Is24Point91_NotTheFullQuota()
        => Assert.Equal(24.91m, Earned(Vacation, 25m, VacationYear, D(2026, 8, 31), hired: D(2025, 9, 2)));

    /// <summary>Month by month, employed for the whole year, read at each month's end. Red conditions:
    /// today k x 25/12 (2.0833..., 4.1666..., ...).</summary>
    [Theory]
    [Trait("S156", "RED")]
    [InlineData(2025, 9, 30, "2.08")]
    [InlineData(2025, 10, 31, "4.16")]
    [InlineData(2025, 11, 30, "6.24")]
    [InlineData(2025, 12, 31, "8.32")]
    [InlineData(2026, 1, 31, "10.40")]
    [InlineData(2026, 2, 28, "12.48")]
    [InlineData(2026, 3, 31, "14.56")]
    [InlineData(2026, 4, 30, "16.64")]
    [InlineData(2026, 5, 31, "18.72")]
    [InlineData(2026, 6, 30, "20.80")]
    [InlineData(2026, 7, 31, "22.88")]
    public void Vacation_AtEachMonthEnd_Is2Point08PerMonth(int y, int m, int d, string expected)
        => Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            Earned(Vacation, 25m, VacationYear, D(y, m, d)));

    // ── C-3: særlige feriedage ──

    /// <summary>Red conditions: today 5/12 = 0.41666... . Hired 10 October: 22 of 31 days,
    /// 0.42 x 22/31 = 0.298, rounded 0.30.</summary>
    [Fact]
    [Trait("S156", "RED")]
    public void SpecialHoliday_HiredThe10th_TheMonthAloneIs0Point30()
        => Assert.Equal(0.30m, Earned(SpecialHoliday, 5m, Calendar2025, D(2025, 10, 31), hired: D(2025, 10, 10)));

    /// <summary>Red conditions: today 5 x 7/12 = 2.9166... . June to December, 7 x 0.42 = 2.94.</summary>
    [Fact]
    [Trait("S156", "RED")]
    public void SpecialHoliday_SevenWholeMonths_Is2Point94()
        => Assert.Equal(2.94m, Earned(SpecialHoliday, 5m, Calendar2025, D(2025, 12, 31), hired: D(2025, 6, 1)));

    /// <summary>GUARD: passes today (12 months of 5/12). Mutation: drop the cap at the quota, giving
    /// January 0.42 x 30/31 = 0.406452 plus 11 x 0.42 = 4.62, together 5.03.</summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public void SpecialHoliday_HiredThe2ndOfJanuary_NeverExceedsTheQuotaOf5()
        => Assert.Equal(5m, Earned(SpecialHoliday, 5m, Calendar2025, D(2025, 12, 31), hired: D(2025, 1, 2)));

    /// <summary>Red conditions: today 5 x 11/12 = 4.5833... . Hired 26 February 2026: February 3 of 28 days
    /// 0.42 x 3/28 = 0.045, plus 10 x 0.42 = 4.2, total 4.245; a tie goes to the even digit, 4.24
    /// (away from zero would give 4.25, the failure M4 must produce).</summary>
    [Fact]
    [Trait("S156", "RED")]
    public void SpecialHoliday_ATie_RoundsToEven_4Point24()
        => Assert.Equal(4.24m, Earned(SpecialHoliday, 5m, Calendar2026, D(2026, 12, 31), hired: D(2026, 2, 26)));

    // ── C-5: only the twelve months of the earning year count (the method's own row) ──

    /// <summary>Red conditions: today 11 months from July 2025 to May 2026 = 5 x 11/12 = 4.5833... .
    /// Earning year 2025, hired 1 July: July to December, 6 x 0.42 = 2.52, also when read in May 2026.
    /// M3 ("the year's end is not a limit") gives 4.62 here.</summary>
    [Fact]
    [Trait("S156", "RED")]
    public void SpecialHoliday_ReadAfterTheEarningYear_CountsOnlyThatYearsMonths_2Point52()
        => Assert.Equal(2.52m, Earned(SpecialHoliday, 5m, Calendar2025, D(2026, 5, 31), hired: D(2025, 7, 1)));

    // ── C-6: another quota than 25 or 5 (a default, ruling 12: no agreement has one today) ──

    /// <summary>Red conditions: today quota x months / 12 (vacation 30: one month is 2.5 exactly, so that
    /// row passes today; 30 x 11/12 = 27.50). Vacation 30: a month 2.496, a day 0.084; vacation 20: 1.664
    /// and 0.056. Each total rounded once.</summary>
    [Theory]
    [Trait("S156", "RED")]
    // one whole month (September), 2.496 and 1.664
    [InlineData(30, 2025, 9, 1, 2025, 9, 30, "2.50")]
    [InlineData(20, 2025, 9, 1, 2025, 9, 30, "1.66")]
    // 10 days (21 to 30 April): 10 x 0.084 and 10 x 0.056
    [InlineData(30, 2026, 4, 21, 2026, 4, 30, "0.84")]
    [InlineData(20, 2026, 4, 21, 2026, 4, 30, "0.56")]
    // eleven whole months: 27.456 and 18.304
    [InlineData(30, 2025, 9, 1, 2026, 7, 31, "27.46")]
    [InlineData(20, 2025, 9, 1, 2026, 7, 31, "18.30")]
    public void Vacation_AnotherQuota_ScalesByQuotaOver25(
        int quota, int hy, int hm, int hd, int ay, int am, int ad, string expected)
        => Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            Earned(Vacation, quota, VacationYear, D(ay, am, ad), hired: D(hy, hm, hd)));

    /// <summary>Red conditions: today 6 x months / 12 (one month 0.50 passes today; the 15-day row gives
    /// 0.50, eleven months 5.50). Quota 6: a month 0.504, half of April (15 of 30 days) 0.252, eleven
    /// months 5.544.</summary>
    [Theory]
    [Trait("S156", "RED")]
    [InlineData(2026, 1, 1, 2026, 1, 31, "0.50")]
    [InlineData(2026, 4, 16, 2026, 4, 30, "0.25")]
    [InlineData(2026, 1, 1, 2026, 11, 30, "5.54")]
    public void SpecialHoliday_QuotaOf6_ScalesByQuotaOver5(
        int hy, int hm, int hd, int ay, int am, int ad, string expected)
        => Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            Earned(SpecialHoliday, 6m, Calendar2026, D(ay, am, ad), hired: D(hy, hm, hd)));

    /// <summary>GUARD: passes today. Mutation: scale by the month count only, or cap at the wrong quota;
    /// twelve whole months are exactly the quota for every quota.</summary>
    [Theory]
    [Trait("S156", "GUARD")]
    [InlineData(Vacation, 30, 2025, 9, 2026, 8, 31)]
    [InlineData(Vacation, 20, 2025, 9, 2026, 8, 31)]
    [InlineData(SpecialHoliday, 6, 2025, 1, 2025, 12, 31)]
    public void TwelveWholeMonths_IsExactlyAnyQuota(
        string type, int quota, int startYear, int startMonth, int ay, int am, int ad)
        => Assert.Equal((decimal)quota, Earned(type, quota, D(startYear, startMonth, 1), D(ay, am, ad)));

    /// <summary>Red conditions: today 5 x months / 12 for the SPECIAL_HOLIDAY rows (0.41666..., 4.5833...).
    /// Quota 5: a month 0.42, eleven months 4.62.</summary>
    [Theory]
    [Trait("S156", "RED")]
    [InlineData(1, "0.42")]
    [InlineData(11, "4.62")]
    public void SpecialHoliday_WholeMonths_Are0Point42Each(int months, string expected)
    {
        var asOf = Calendar2025.AddMonths(months).AddDays(-1);
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            Earned(SpecialHoliday, 5m, Calendar2025, asOf));
    }

    /// <summary>Another monthly-earning type follows the særlige pattern, scaled the same way (ruling 13,
    /// C2). Red conditions: today 4 x 3/12 = 1. Quota 4, calendar year, three whole months:
    /// 3 x 0.42 x 4/5 = 1.008, rounded 1.01.</summary>
    [Fact]
    [Trait("S156", "RED")]
    public void AnotherMonthlyType_EarnsTheShareOfTheMonth_Scaled_1Point01AtEndOfMarch()
        => Assert.Equal(1.01m, Earned("CARE_DAY", 4m, Calendar2026, D(2026, 3, 31)));

    /// <summary>GUARD: passes today. Mutation: divide by the quota instead of multiplying, or drop the
    /// zero case.</summary>
    [Theory]
    [Trait("S156", "GUARD")]
    [InlineData(Vacation)]
    [InlineData(SpecialHoliday)]
    public void QuotaZero_IsZero(string type)
        => Assert.Equal(0m, Earned(type, 0m, Calendar2025, D(2025, 12, 31)));

    // ── hire and leaver edges ──

    /// <summary>A missing hire date means a full year (ruling 10). GUARD: mutation is returning 0 (fail
    /// closed) for a null hire date.</summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public void NullHireDate_AssumesTheWholeYear()
        => Assert.Equal(25m, Earned(Vacation, 25m, VacationYear, D(2026, 8, 31)));

    /// <summary>Red conditions: today 25 x 4/12 = 8.333... . Hired 1 November, read end of February:
    /// Nov to Feb 4 x 2.08 = 8.32.</summary>
    [Fact]
    [Trait("S156", "RED")]
    public void HiredDuringTheYear_CountsFromTheHire()
        => Assert.Equal(8.32m, Earned(Vacation, 25m, VacationYear, D(2026, 2, 28), hired: D(2025, 11, 1)));

    /// <summary>Red conditions: today 25/12 = 2.0833... . A hire before the year starts the count at the
    /// year's start: September alone, 2.08.</summary>
    [Fact]
    [Trait("S156", "RED")]
    public void HiredBeforeTheYear_CountsFromTheYearStart()
        => Assert.Equal(2.08m, Earned(Vacation, 25m, VacationYear, D(2025, 9, 30), hired: D(2024, 3, 1)));

    /// <summary>GUARD: passes today. Mutation: count a person before the hire or before the year.</summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public void HireAfterTheDateRead_OrDateBeforeTheYear_IsZero()
    {
        Assert.Equal(0m, Earned(Vacation, 25m, VacationYear, D(2026, 2, 28), hired: D(2026, 6, 1)));
        Assert.Equal(0m, Earned(Vacation, 25m, VacationYear, D(2025, 8, 31)));
    }

    /// <summary>GUARD: passes today (12 months, capped). Mutation: keep counting past the year's end.</summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public void ReadLongAfterTheYear_IsTheQuota_NeverMore()
        => Assert.Equal(25m, Earned(Vacation, 25m, VacationYear, D(2027, 3, 31)));

    /// <summary>Red conditions: today 25 x 7/12 = 14.5833... . Nothing is earned after the last day
    /// (ADR-040 D9): 6 x 2.08 = 12.48 plus 15 x 0.07 = 1.05, the same 13.53 at every later date.</summary>
    [Theory]
    [Trait("S156", "RED")]
    [InlineData(2026, 3, 31)]
    [InlineData(2026, 4, 30)]
    [InlineData(2026, 6, 30)]
    [InlineData(2026, 8, 31)]
    [InlineData(2027, 1, 31)]
    public void ReadAfterTheLastDay_StaysAtTheLastDaysValue(int y, int m, int d)
        => Assert.Equal(13.53m, Earned(Vacation, 25m, VacationYear, D(y, m, d), lastDay: D(2026, 3, 15)));

    /// <summary>A month before the leaving month is untouched by the last day. GUARD: passes today.
    /// Mutation: cap the read at the last day even when the date read is earlier.</summary>
    [Theory]
    [Trait("S156", "GUARD")]
    [InlineData(2025, 9, 30)]
    [InlineData(2026, 1, 31)]
    [InlineData(2026, 2, 28)]
    public void MonthsBeforeTheLeavingMonth_AreTheSameWithAndWithoutALastDay(int y, int m, int d)
        => Assert.Equal(
            Earned(Vacation, 25m, VacationYear, D(y, m, d)),
            Earned(Vacation, 25m, VacationYear, D(y, m, d), lastDay: D(2026, 3, 15)));

    /// <summary>GUARD: passes today. Mutation: count months for a person who had left before the year, or
    /// whose last day is before the hire.</summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public void LeftBeforeTheYear_OrBeforeTheHire_IsZero()
    {
        Assert.Equal(0m, Earned(Vacation, 25m, VacationYear, D(2026, 2, 28), lastDay: D(2025, 6, 30)));
        Assert.Equal(0m, Earned(Vacation, 25m, VacationYear, D(2026, 8, 31), D(2026, 2, 1), D(2025, 12, 31)));
    }

    /// <summary>Red conditions: today 25 x 4/12 = 8.333... . Hired 1 November, last day 15 February:
    /// Nov to Jan 3 x 2.08 = 6.24 plus 15 x 0.07 = 1.05; 7.29.</summary>
    [Fact]
    [Trait("S156", "RED")]
    public void HiredAndLeftDuringTheYear_IsHireToLastDay_7Point29()
        => Assert.Equal(7.29m, Earned(Vacation, 25m, VacationYear, D(2026, 8, 31), D(2025, 11, 1), D(2026, 2, 15)));

    /// <summary>Same arguments, same answer (pure function). Red conditions: today 25 x 4/12 = 8.333... .
    /// Oct to Jan 4 x 2.08 = 8.32.</summary>
    [Fact]
    [Trait("S156", "RED")]
    public void RepeatedCalls_GiveTheSameHandCountedAnswer()
    {
        decimal Read() => Earned(Vacation, 25m, VacationYear, D(2026, 1, 31), hired: D(2025, 10, 1));
        Assert.Equal(8.32m, Read());
        Assert.Equal(8.32m, Read());
    }
}
