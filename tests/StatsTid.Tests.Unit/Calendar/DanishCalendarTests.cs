using StatsTid.SharedKernel.Calendar;

namespace StatsTid.Tests.Unit.Calendar;

/// <summary>
/// S150 TASK-15021-T: pins for <c>DanishCalendar</c>, the one holiday calendar, keyed by date (ADR-043 D9).
/// Replaces the retired old-list test class; each moved case says how it changed.
///
/// <para><b>Kind N</b> (names members TASK-15021 created). The ten dates are transcribed from ADR-043 D9's
/// list and the Easter offsets, never from a run. <b>Red conditions</b>, as each mutation was run:</para>
/// <list type="bullet">
///   <item>M-21 (<c>HolidaysIn</c> adds 5 June): the five <c>HolidaysIn_AreExactlyTheTenLiteralDates</c> rows
///   (2024: Actual [..., 20-05-2024, 05-06-2024, 25-12-2024, ...]), the three 5 June rows of
///   <c>GrundlovsdagChristmasEve…</c> (Expected False, Actual True), <c>Friday5June2026_IsAWorkingDay</c>
///   (Expected True, Actual False), <c>Holidays2024_AreTen</c> (Expected 10, Actual 11) and
///   <c>Holidays2023_AreEleven</c> (Expected 11, Actual 12). It does NOT turn the supplement-window facts
///   red: <c>SupplementWindowFrom</c> never reads <c>HolidaysIn</c>.</item>
///   <item>15021-T/L-7 (5 June's window returns null): <c>SupplementWindowFrom_5June12…</c> and
///   <c>Monday5June2028_IsPinsedag…</c> (Expected 12:00, Actual null).</item>
///   <item>15021-T/L-10 (Store Bededag also in 2024): <c>StoreBededagDate2024_IsNotAHoliday</c> (Expected
///   False, Actual True), <c>Holidays2024_AreTen</c> (Expected 10, Actual 11) and the 2024 row.</item>
///   <item>15021-T/L-11 (Store Bededag never added): <c>Holidays2023_AreEleven…</c> (Expected 11, Actual 10).</item>
/// </list>
/// </summary>
public class DanishCalendarTests
{
    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private static IEnumerable<DateOnly> Dates(int year) => DanishCalendar.HolidaysIn(year).Select(h => h.Date);

    // ---- Easter: KEPT from the retired old-list tests (2024, 2025, 2026 unchanged; 2023 and 2027 added) ----

    [Theory]
    [InlineData(2024, 3, 31)]
    [InlineData(2025, 4, 20)]
    [InlineData(2026, 4, 5)]
    [InlineData(2023, 4, 9)]
    [InlineData(2027, 3, 28)]
    public void EasterSunday_IsCorrect(int year, int month, int day) =>
        Assert.Equal(D(year, month, day), DanishCalendar.ComputeEasterSunday(year));

    // ---- Kept: Juledag ----

    [Fact]
    public void Juledag_IsHoliday() => Assert.True(DanishCalendar.IsHoliday(D(2024, 12, 25)));

    // ---- Kept, re-pointed ----

    [Fact]
    public void IsWorkingDay_WeekendIsNot_MondayIs()
    {
        // S150 ADR-043 D9: was Weekend_IsCorrectlyIdentified on the old list's IsWeekend; the calendar keeps no weekend member.
        Assert.False(DanishCalendar.IsWorkingDay(D(2024, 4, 6))); // Saturday
        Assert.False(DanishCalendar.IsWorkingDay(D(2024, 4, 7))); // Sunday
        Assert.True(DanishCalendar.IsWorkingDay(D(2024, 4, 8)));  // Monday
    }

    [Fact]
    public void IsWorkingDay_FullWeekWithoutHolidays_Counts5()
    {
        // S150 ADR-043 D9: was CountWorkingDays_FullWeek_Returns5; the calendar keeps no count, so count here. Mon 8 - Sun 14 April 2024.
        var count = Enumerable.Range(0, 7).Count(i => DanishCalendar.IsWorkingDay(D(2024, 4, 8).AddDays(i)));
        Assert.Equal(5, count);
    }

    // ---- Changed by D9 ----

    [Fact]
    public void Holidays2024_AreTen_NotEleven()
    {
        // S150 ADR-043 D9: was GetHolidays_OK24_Has11Holidays == 11; Grundlovsdag is gone, so ten.
        Assert.Equal(10, DanishCalendar.HolidaysIn(2024).Count);
    }

    [Fact]
    public void Holidays2023_AreEleven_StoreBededag5MayAmongThem()
    {
        // S150 ADR-043 D9: was GetHolidays_OK21_Has12Holidays_IncludesStoreBededag (2024, 12); keyed by date, 2023 holds eleven.
        // Easter 9 April 2023 + 26 = Friday 5 May 2023.
        var holidays = DanishCalendar.HolidaysIn(2023);
        Assert.Equal(11, holidays.Count);
        Assert.Contains(holidays, h => h.Name == "Store Bededag" && h.Date == D(2023, 5, 5));
        Assert.True(DanishCalendar.IsHoliday(D(2023, 5, 5)));
    }

    [Fact]
    public void StoreBededagDate2024_IsNotAHoliday()
    {
        // S150 ADR-043 D9: was StoreBededag_RemovedUnderOK24; StoreBededag_PresentBeforeOK24 is retired (26 April 2024 is not a holiday under any version).
        Assert.False(DanishCalendar.IsHoliday(D(2024, 4, 26)));
        Assert.DoesNotContain(DanishCalendar.HolidaysIn(2024), h => h.Name == "Store Bededag");
    }

    // ---- New ----

    public static IEnumerable<object[]> TheTen() => new[]
    {
        // Nytaarsdag, Skaertorsdag (E-3), Langfredag (E-2), Paaskedag (E), 2. Paaskedag (E+1),
        // Kristi Himmelfart (E+39), Pinsedag (E+49), 2. Pinsedag (E+50), Juledag, 2. Juledag.
        new object[] { 2024, new[] { D(2024,1,1), D(2024,3,28), D(2024,3,29), D(2024,3,31), D(2024,4,1), D(2024,5,9),  D(2024,5,19), D(2024,5,20), D(2024,12,25), D(2024,12,26) } },
        new object[] { 2025, new[] { D(2025,1,1), D(2025,4,17), D(2025,4,18), D(2025,4,20), D(2025,4,21), D(2025,5,29), D(2025,6,8),  D(2025,6,9),  D(2025,12,25), D(2025,12,26) } },
        new object[] { 2026, new[] { D(2026,1,1), D(2026,4,2),  D(2026,4,3),  D(2026,4,5),  D(2026,4,6),  D(2026,5,14), D(2026,5,24), D(2026,5,25), D(2026,12,25), D(2026,12,26) } },
        // 2028: Easter Sunday 16 April; Kristi Himmelfart 25 May; Pinsedag Sunday 4 June, 2. Pinsedag Monday 5 June (S150 R-5a-118).
        new object[] { 2028, new[] { D(2028,1,1), D(2028,4,13), D(2028,4,14), D(2028,4,16), D(2028,4,17), D(2028,5,25), D(2028,6,4),  D(2028,6,5),  D(2028,12,25), D(2028,12,26) } },
        new object[] { 2027, new[] { D(2027,1,1), D(2027,3,25), D(2027,3,26), D(2027,3,28), D(2027,3,29), D(2027,5,6),  D(2027,5,16), D(2027,5,17), D(2027,12,25), D(2027,12,26) } },
    };

    [Theory]
    [MemberData(nameof(TheTen))]
    public void HolidaysIn_AreExactlyTheTenLiteralDates(int year, DateOnly[] expected)
    {
        // Each date by hand from Easter and the offsets; also proves "exactly ten" per year from 2024.
        Assert.Equal(expected, Dates(year).ToArray());
        Assert.Equal(10, DanishCalendar.HolidaysIn(year).Count);
    }

    [Theory]
    [InlineData(2024, 6, 5)]
    [InlineData(2025, 6, 5)]
    [InlineData(2026, 6, 5)]
    [InlineData(2026, 12, 24)]
    [InlineData(2026, 12, 31)]
    [InlineData(2026, 5, 1)]
    [InlineData(2025, 5, 1)]
    public void GrundlovsdagChristmasEveNewYearsEveAndMayDay_AreNotHolidays(int y, int m, int d)
    {
        Assert.False(DanishCalendar.IsHoliday(D(y, m, d)));
        Assert.DoesNotContain(D(y, m, d), Dates(y));
    }

    [Fact]
    public void Friday5June2026_IsAWorkingDay() => Assert.True(DanishCalendar.IsWorkingDay(D(2026, 6, 5)));

    [Fact]
    public void Skaertorsdag2026_IsAHolidayAndNotAWorkingDay()
    {
        Assert.True(DanishCalendar.IsHoliday(D(2026, 4, 2)));
        Assert.False(DanishCalendar.IsWorkingDay(D(2026, 4, 2)));
    }

    [Fact]
    public void Monday5June2028_IsPinsedag_AHoliday_AndStillHasTheNoonWindow()
    {
        // S150 R-5a-118: Easter 2028 is 16 April, so Easter + 50 = Monday 5 June 2028 is a holiday and not a working day.
        Assert.True(DanishCalendar.IsHoliday(D(2028, 6, 5)));
        Assert.False(DanishCalendar.IsWorkingDay(D(2028, 6, 5)));
        // SupplementWindowFrom reads the date alone (its doc: "a reader must let the holiday win"), so 12:00 stays.
        Assert.Equal(new TimeOnly(12, 0), DanishCalendar.SupplementWindowFrom(D(2028, 6, 5)));
    }

    [Fact]
    public void SupplementWindowFrom_5June12_24December14_NoOtherDate()
    {
        Assert.Equal(new TimeOnly(12, 0), DanishCalendar.SupplementWindowFrom(D(2026, 6, 5)));
        Assert.Equal(new TimeOnly(14, 0), DanishCalendar.SupplementWindowFrom(D(2026, 12, 24)));
        Assert.Null(DanishCalendar.SupplementWindowFrom(D(2026, 12, 31)));
        Assert.Null(DanishCalendar.SupplementWindowFrom(D(2026, 5, 1)));
        Assert.Null(DanishCalendar.SupplementWindowFrom(D(2026, 6, 4)));
    }
}
