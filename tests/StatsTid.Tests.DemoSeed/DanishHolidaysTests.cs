using StatsTid.Tools.DemoSeed.Generation;
using StatsTid.Tools.DemoSeed.Model;

namespace StatsTid.Tests.DemoSeed;

/// <summary>
/// The demo generator's holiday list is the system's ONE holiday calendar (ADR-043 D9), and its expected workdays are
/// the send check's.
///
/// <para>The send check (<c>ApprovalEndpoints.ExecuteSendAsync</c>, coverage step 5d) expects a weekday that is not a
/// holiday of <c>DanishCalendar</c> and counts it covered when a whole paid <c>GIVEN_TO_ALL</c> custom applies; the
/// generator decides which days to register work on from <see cref="DanishHolidays"/>. Nothing but these tests checks
/// that the two agree.</para>
///
/// <para>The expected sets below are transcribed from the calendar's SPEC (ADR-043 D9): the ten søgnehelligdage, and
/// Store Bededag (the fourth Friday after Easter, Easter + 26) in a year before 2024; Grundlovsdag (5 June) is not
/// one. They are NOT read from <c>DanishCalendar</c>: a test that asked the calendar what it thought would go green
/// forever. The harmful drift direction is a day the generator calls a holiday and the send check does not (that
/// weekday becomes expected-but-unregistered and the month fails coverage), which is why set EQUALITY is asserted.</para>
/// </summary>
public sealed class DanishHolidaysTests
{
    // 2024 (Easter = March 31): the ten.
    private static readonly string[] Holidays2024 =
    {
        "2024-01-01", "2024-03-28", "2024-03-29", "2024-03-31", "2024-04-01", "2024-05-09",
        "2024-05-19", "2024-05-20", "2024-12-25", "2024-12-26",
    };

    // 2025 (Easter = April 20): the ten.
    // S150 DV-5: 2025-06-05 is gone. The old list took it from the retired holiday table;
    // Grundlovsdag is not a calendar holiday (the demo covers it with a paid custom instead).
    private static readonly string[] Holidays2025 =
    {
        "2025-01-01", "2025-04-17", "2025-04-18", "2025-04-20", "2025-04-21", "2025-05-29",
        "2025-06-08", "2025-06-09", "2025-12-25", "2025-12-26",
    };

    // 2026 (Easter = April 5): the ten. S150 DV-5: 2026-06-05 is gone.
    private static readonly string[] Holidays2026 =
    {
        "2026-01-01", "2026-04-02", "2026-04-03", "2026-04-05", "2026-04-06", "2026-05-14",
        "2026-05-24", "2026-05-25", "2026-12-25", "2026-12-26",
    };

    // S150 ADR-043 D9: a year before 2024 holds Store Bededag too. 2023 (Easter = April 9): the ten, and
    // Friday 2023-05-05 (Easter + 26).
    private static readonly string[] Holidays2023 =
    {
        "2023-01-01", "2023-04-06", "2023-04-07", "2023-04-09", "2023-04-10", "2023-05-05",
        "2023-05-18", "2023-05-28", "2023-05-29", "2023-12-25", "2023-12-26",
    };

    public static TheoryData<int, string[]> CalendarYears() => new()
    {
        { 2023, Holidays2023 },
        { 2024, Holidays2024 },
        { 2025, Holidays2025 },
        { 2026, Holidays2026 },
    };

    [Theory]
    [MemberData(nameof(CalendarYears))]
    public void DemoHolidays_EqualTheCalendarOfAdr043D9_Exactly(int year, string[] expectedDates)
    {
        var expected = expectedDates.Select(DateOnly.Parse).OrderBy(d => d).ToList();
        var actual = DanishHolidays.For(year).OrderBy(d => d).ToList();
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void IsExpectedWorkday_ExcludesWeekends_AndHolidays_AndAdmitsAPlainWeekday()
    {
        // A holiday that falls on a WEEKDAY — the case that actually matters. 2026-05-14 (Kristi
        // Himmelfartsdag) is a Thursday: the send check does not expect it, so the generator must not
        // register work on it.
        var kristiHimmelfart = new DateOnly(2026, 5, 14);
        Assert.Equal(DayOfWeek.Thursday, kristiHimmelfart.DayOfWeek);
        Assert.False(DanishHolidays.IsExpectedWorkday(kristiHimmelfart));

        Assert.False(DanishHolidays.IsExpectedWorkday(new DateOnly(2026, 5, 16))); // Saturday
        Assert.False(DanishHolidays.IsExpectedWorkday(new DateOnly(2026, 5, 17))); // Sunday
        Assert.True(DanishHolidays.IsExpectedWorkday(new DateOnly(2026, 5, 13)));  // plain Wednesday

        // S150 ADR-043 D9: Grundlovsdag, Friday 5 June 2026, is not a holiday: the calendar expects work, and the
        // demo's paid custom (below) is what keeps the generator off it.
        var grundlovsdag = new DateOnly(2026, 6, 5);
        Assert.Equal(DayOfWeek.Friday, grundlovsdag.DayOfWeek);
        Assert.True(DanishHolidays.IsExpectedWorkday(grundlovsdag));
    }

    [Fact]
    public void ComputedHolidays_ExtendBeyondTheSeededYears()
    {
        // 2027 is beyond any demo year; the calendar must still answer (Easter 2027 = March 28), so a
        // reference date rolled forward does not silently lose the holiday filter.
        var y2027 = DanishHolidays.For(2027);
        Assert.Contains(new DateOnly(2027, 3, 26), y2027); // Langfredag
        Assert.Contains(new DateOnly(2027, 3, 28), y2027); // Paaskedag
        Assert.Contains(new DateOnly(2027, 5, 6), y2027);  // Kristi Himmelfartsdag (Easter + 39)
        Assert.DoesNotContain(new DateOnly(2027, 6, 5), y2027); // S150 ADR-043 D9: Grundlovsdag is not a holiday
        Assert.Equal(10, y2027.Count); // S150 DV-5: ten (was eleven with the retired table's Grundlovsdag)
    }

    private static DemoCustomaryDay PaidRecurring(string org, int month, int day) => new()
    {
        OrgId = org, RecurringMonth = month, RecurringDay = day,
        Kind = "PAID_DAY_OFF", Part = "WHOLE_DAY", PaidMode = "GIVEN_TO_ALL", ValidFrom = "2025-01-01",
    };

    /// <summary>
    /// "The generator's expected workdays equal the send check's" (DV-5, BC-15). The send check expects a weekday that
    /// is not a calendar holiday and counts it covered when a whole paid GIVEN_TO_ALL custom of the person's
    /// organisation applies (AC-2.21); the demo registers work on exactly the other days. Days are spelled out from the
    /// spec: December 2025 (holidays 25, 26; custom 24), June 2026 (custom 5; Grundlovsdag is no holiday) and May 2026
    /// (Ascension Thursday 14 and Whit Monday 25 are holidays; Whit Sunday 24 is a Sunday).
    /// </summary>
    [Theory]
    [InlineData(2025, 12, new[] { 24, 25, 26 })]
    [InlineData(2026, 6, new[] { 5 })]
    [InlineData(2026, 5, new[] { 14, 25 })]
    public void DemoWorkdayRule_EqualsTheSendChecksExpectedWorkdays(int year, int month, int[] nonWorkWeekdays)
    {
        // The person's own organisation holds the two paid customs; another organisation's paid customs
        // (12 May, 10 December: plain weekdays) must change nothing.
        var rule = DanishHolidays.DemoWorkdayRule(
            new[]
            {
                PaidRecurring("STYX1", 6, 5), PaidRecurring("STYX1", 12, 24),
                PaidRecurring("OTHER", 5, 12), PaidRecurring("OTHER", 12, 10),
            }, "STYX1", "AC");

        for (var day = 1; day <= DateTime.DaysInMonth(year, month); day++)
        {
            var date = new DateOnly(year, month, day);
            var weekend = date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            var expected = !weekend && !nonWorkWeekdays.Contains(day);
            Assert.True(expected == rule(date), $"{date:yyyy-MM-dd}: the demo's rule says {rule(date)}, the send check expects work = {expected}");
        }
    }
}
