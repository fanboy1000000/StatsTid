using StatsTid.SharedKernel.Calendar;
using Xunit;

namespace StatsTid.Tests.Regression.TestSupport;

/// <summary>
/// The fixtures that cover "every weekday" of a month rely on that month holding no holiday, because the
/// send check expects every weekday that is not a holiday in <see cref="DanishCalendar"/> (ADR-043 D9).
/// This asserts that premise on the same calendar, so it holds for the month the fixture names.
/// </summary>
internal static class CalendarAssert
{
    /// <summary>Fails naming the first holiday in <paramref name="from"/>..<paramref name="to"/> (inclusive), if any.</summary>
    public static void NoHoliday(DateOnly from, DateOnly to)
    {
        for (var d = from; d <= to; d = d.AddDays(1))
            Assert.False(DanishCalendar.IsHoliday(d), $"{d:yyyy-MM-dd} is a holiday in DanishCalendar; the fixture's month must hold none.");
    }
}
