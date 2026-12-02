namespace StatsTid.SharedKernel.Calendar;

/// <summary>
/// The one Danish holiday calendar (ADR-043 D9): which dates are søgnehelligdage, the public holidays
/// that lower the working norm, and which dates carry a timed supplement window.
///
/// <para>
/// <b>Keyed by date, never by OK version.</b> A date is a holiday or not whatever agreement or OK
/// version a person is on. Store Bededag ended by law (Act 214 § 5), not by an agreement, so it is a
/// holiday on a date before 1 January 2024 and never after (ADR-043 D9; verified finding C1).
/// </para>
///
/// <para>
/// <b>The closed list of ten</b> (Statens arbejdstidsaftale 022-26, the remark to § 4 stk. 2):
/// Nytårsdag, Skærtorsdag, Langfredag, Påskedag, 2. Påskedag, Kristi Himmelfartsdag, Pinsedag,
/// 2. Pinsedag, Juledag and 2. Juledag. Grundlovsdag (5 June), 24 December, 31 December and 1 May are
/// not holidays: a paid day off on one of them is an institution's customary day (D9's third kind,
/// the customary-days table), never this calendar's.
/// </para>
///
/// <para>
/// <b>The two timed supplement windows</b> (D9's second kind; § 13): Grundlovsdag from 12:00 and
/// 24 December from 14:00, each to the end of the day. They lower no norm. No rule reads them while
/// the supplement waits for the placement fact (ADR-043 D7, stage 2).
/// </para>
///
/// <para>
/// Pure (ADR-002): no I/O, no clock, no ambient state; the same date always gives the same answer.
/// </para>
/// </summary>
public static class DanishCalendar
{
    /// <summary>The first year without Store Bededag as a public holiday (Act 214 § 5; ADR-043 D9).</summary>
    private const int StoreBededagAbolishedYear = 2024;

    private static readonly TimeOnly GrundlovsdagSupplementFrom = new(12, 0);
    private static readonly TimeOnly ChristmasEveSupplementFrom = new(14, 0);

    /// <summary>
    /// Easter Sunday of <paramref name="year"/> (the Gregorian computus, anonymous algorithm). Every
    /// moveable holiday is an offset from it.
    /// </summary>
    public static DateOnly ComputeEasterSunday(int year)
    {
        int a = year % 19;
        int b = year / 100;
        int c = year % 100;
        int d = b / 4;
        int e = b % 4;
        int f = (b + 8) / 25;
        int g = (b - f + 1) / 3;
        int h = (19 * a + b - d - g + 15) % 30;
        int i = c / 4;
        int k = c % 4;
        int l = (32 + 2 * e + 2 * i - h - k) % 7;
        int m = (a + 11 * h + 22 * l) / 451;
        int month = (h + l - 7 * m + 114) / 31;
        int day = (h + l - 7 * m + 114) % 31 + 1;

        return new DateOnly(year, month, day);
    }

    /// <summary>
    /// Every søgnehelligdag in <paramref name="year"/>, ordered by date, those on a weekend included:
    /// the ten, plus Store Bededag (Easter + 26) in a year before 2024.
    /// </summary>
    public static IReadOnlyList<(DateOnly Date, string Name)> HolidaysIn(int year)
    {
        var easter = ComputeEasterSunday(year);
        var holidays = new List<(DateOnly Date, string Name)>
        {
            (new DateOnly(year, 1, 1), "Nytaarsdag"),
            (easter.AddDays(-3), "Skaertorsdag"),
            (easter.AddDays(-2), "Langfredag"),
            (easter, "Paaskedag"),
            (easter.AddDays(1), "2. Paaskedag"),
            (easter.AddDays(39), "Kristi Himmelfartsdag"),
            (easter.AddDays(49), "Pinsedag"),
            (easter.AddDays(50), "2. Pinsedag"),
            (new DateOnly(year, 12, 25), "Juledag"),
            (new DateOnly(year, 12, 26), "2. Juledag"),
        };

        if (year < StoreBededagAbolishedYear)
            holidays.Add((easter.AddDays(26), "Store Bededag"));

        holidays.Sort((x, y) => x.Date.CompareTo(y.Date));
        return holidays;
    }

    /// <summary>True when <paramref name="date"/> is a søgnehelligdag (<see cref="HolidaysIn"/>).</summary>
    public static bool IsHoliday(DateOnly date) =>
        HolidaysIn(date.Year).Any(holiday => holiday.Date == date);

    /// <summary>
    /// True on a weekday that is not a søgnehelligdag: the days that carry the norm (ADR-043 D1).
    /// Customary days are not the calendar's, so a weekday 5 June is a working day here.
    /// </summary>
    public static bool IsWorkingDay(DateOnly date) =>
        DayNorm.IsWeekday(date) && !IsHoliday(date);

    /// <summary>
    /// The time of day from which <paramref name="date"/>'s timed supplement window runs to the end of
    /// the day: 12:00 on 5 June (Grundlovsdag), 14:00 on 24 December; null on every other date
    /// (ADR-043 D7, D9). The answer reads the date alone, so when the date is also a søgnehelligdag
    /// (5 June 2028 is 2. Pinsedag), a reader must let the holiday win.
    /// </summary>
    public static TimeOnly? SupplementWindowFrom(DateOnly date) => (date.Month, date.Day) switch
    {
        (6, 5) => GrundlovsdagSupplementFrom,
        (12, 24) => ChristmasEveSupplementFrom,
        _ => null,
    };
}
