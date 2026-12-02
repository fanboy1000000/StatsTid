using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.Calendar;

/// <summary>
/// S150 TASK-15021-T: pins for <c>PlannedHours.ForDay</c>, what a day of paid absence is worth
/// (r3.1 S1-5; ruling R-D36, ADR-043 D2 and provisional item 14). Weekly hours 37 throughout; Monday
/// 8 June 2026 and Friday 12 June 2026 are ordinary weekdays. Each value is derived by hand.
///
/// <para><b>Kind N</b> (names <c>PlannedHours</c>, created by TASK-15021). <b>Red conditions</b>, as each
/// task-local mutation was run:</para>
/// <list type="bullet">
///   <item>15021-T/L-1 (window not scaled): <c>OfficeHours_WindowScalesByFraction</c> (Expected 3,75, Actual
///   7,5), <c>RoundsOnce</c> (Expected 3,83, Actual 7,67), <c>RoundsHalfToEven</c>, <c>Window0800to1524</c>.</item>
///   <item>L-2 (a missing window gives 0): <c>OfficeHours_NullWindows…</c> and <c>…WeekdayWithNoWindow…</c>
///   (Expected 7,40, Actual 0).</item>
///   <item>L-3 (window read whenever set): both <c>Basis_IsTheSwitch…</c> rows (Expected 7,40, Actual 8,0).</item>
///   <item>L-4 (a holiday gives § 7 nr. 2, here: only weekends give 0): <c>HolidayAndWeekend_AreZero…</c>
///   (Expected 0, Actual 8,0).</item>
///   <item>L-5 (the old duration-only window check): <c>MalformedWindow_OffMinuteEndpoints…</c>
///   (08:00:30-16:00:30 not refused: Expected typeof(ArgumentException), no exception). Equal and inverted
///   windows stay refused by the old check, so those two cases are regression pins.</item>
///   <item>L-8 (unknown basis falls back to § 7 nr. 2): <c>UnknownBasis_OnWorkingDay…</c> (no exception).</item>
///   <item>L-9 (no window refusal at all): <c>MalformedWindow_Refuses_NamingTheWeekday</c> and, by reading,
///   <c>MalformedWindow_OffMinuteEndpoints…</c>'s first case (no exception; merge note, R-5a-120).</item>
///   <item>M-21 also turns <c>Friday5June2026_IsOrdinary_NotZero</c> red (Expected 7,40, Actual 0).</item>
/// </list>
/// </summary>
public class PlannedHoursTests
{
    private static readonly DateOnly Mon = new(2026, 6, 8);
    private static readonly DateOnly Fri = new(2026, 6, 12);
    private const string Oh = "OFFICE_HOURS";
    private const string P7 = "PARAGRAPH_7_NR_2";

    private static OfficeHoursWindow W(DayOfWeek d, int h1, int m1, int h2, int m2) =>
        new(d, new TimeOnly(h1, m1), new TimeOnly(h2, m2));

    private static decimal Hours(DateOnly day, decimal fraction, string? basis, params OfficeHoursWindow[] windows) =>
        PlannedHours.ForDay(day, 37m, fraction, basis, windows.Length == 0 ? null : windows);

    [Fact]
    public void Ordinary_Paragraph7Nr2()
    {
        // 37 x 1.0 / 5 = 7.40; 37 x 0.811 / 5 = 6.0014 -> 6.00.
        Assert.Equal(7.40m, Hours(Mon, 1.0m, null));
        Assert.Equal(6.00m, Hours(Mon, 0.811m, null));
    }

    [Fact]
    public void Friday5June2026_IsOrdinary_NotZero() =>
        Assert.Equal(7.40m, Hours(new DateOnly(2026, 6, 5), 1.0m, null));

    [Fact]
    public void HolidayAndWeekend_AreZero_BeforeWindowAndBasis()
    {
        // Thursday 2 April 2026 (Skaertorsdag) with a Thursday window under OFFICE_HOURS; Saturday 6 June 2026. (L-4's red.)
        Assert.Equal(0m, Hours(new DateOnly(2026, 4, 2), 1.0m, Oh, W(DayOfWeek.Thursday, 8, 0, 16, 0)));
        Assert.Equal(0m, Hours(new DateOnly(2026, 4, 2), 1.0m, null));
        Assert.Equal(0m, Hours(new DateOnly(2026, 6, 6), 1.0m, Oh, W(DayOfWeek.Saturday, 8, 0, 16, 0)));
    }

    [Fact]
    public void OfficeHours_Window0800to1524_Is7_40_AtFullTime_And6_00_At0_811()
    {
        // 444 min x 1.0 / 60 = 7.40; 444 x 0.811 / 60 = 6.0014 -> 6.00 (= DayNorm.ForWeekday(37, 0.811)).
        var w = W(DayOfWeek.Monday, 8, 0, 15, 24);
        Assert.Equal(7.40m, Hours(Mon, 1.0m, Oh, w));
        Assert.Equal(6.00m, Hours(Mon, 0.811m, Oh, w));
        Assert.Equal(DayNorm.ForWeekday(37m, 0.811m), Hours(Mon, 0.811m, Oh, w));
    }

    [Fact]
    public void OfficeHours_WindowScalesByFraction()
    {
        // 450 min: 450 x 0.5 / 60 = 3.75; at 1.0 = 7.50. (L-1's red.)
        var w = W(DayOfWeek.Monday, 8, 0, 15, 30);
        Assert.Equal(3.75m, Hours(Mon, 0.5m, Oh, w));
        Assert.Equal(7.50m, Hours(Mon, 1.0m, Oh, w));
        // Monday 480 min: 4.00 / 8.00. Friday 300 min: 2.50 / 5.00.
        Assert.Equal(4.00m, Hours(Mon, 0.5m, Oh, W(DayOfWeek.Monday, 8, 0, 16, 0)));
        Assert.Equal(8.00m, Hours(Mon, 1.0m, Oh, W(DayOfWeek.Monday, 8, 0, 16, 0)));
        Assert.Equal(2.50m, Hours(Fri, 0.5m, Oh, W(DayOfWeek.Friday, 8, 0, 13, 0)));
        Assert.Equal(5.00m, Hours(Fri, 1.0m, Oh, W(DayOfWeek.Friday, 8, 0, 13, 0)));
    }

    [Fact]
    public void OfficeHours_RoundsOnce_FromMinutes()
    {
        // 460 min x 0.5 / 60 = 3.8333 -> 3.83. Rounding the window to 7.67 first gives 3.835 -> 3.84: wrong.
        Assert.Equal(3.83m, Hours(Mon, 0.5m, Oh, W(DayOfWeek.Monday, 8, 0, 15, 40)));
    }

    [Fact]
    public void OfficeHours_RoundsHalfToEven()
    {
        // 300 min x 0.813 / 60 = 4.065 exactly -> half to even = 4.06, not 4.07.
        Assert.Equal(4.06m, Hours(Fri, 0.813m, Oh, W(DayOfWeek.Friday, 8, 0, 13, 0)));
    }

    [Fact]
    public void OfficeHours_WeekdayWithNoWindow_FallsBackToParagraph7Nr2()
    {
        // Windows Monday to Thursday only; Friday 12 June 2026. (L-2's red: 0.)
        var mon2thu = new[]
        {
            W(DayOfWeek.Monday, 8, 0, 16, 0), W(DayOfWeek.Tuesday, 8, 0, 16, 0),
            W(DayOfWeek.Wednesday, 8, 0, 16, 0), W(DayOfWeek.Thursday, 8, 0, 16, 0),
        };
        Assert.Equal(7.40m, Hours(Fri, 1.0m, Oh, mon2thu));
        Assert.Equal(3.70m, Hours(Fri, 0.5m, Oh, mon2thu));
        Assert.Equal(6.00m, Hours(Fri, 0.811m, Oh, mon2thu));
    }

    [Fact]
    public void OfficeHours_NullWindows_Is7_40_NoException() =>
        Assert.Equal(7.40m, PlannedHours.ForDay(Mon, 37m, 1.0m, Oh, null));

    [Theory]
    [InlineData(null)]
    [InlineData(P7)]
    public void Basis_IsTheSwitch_WindowIgnoredWhenNotOfficeHours(string? basis) =>
        // Monday 08:00-16:00 is set; basis null or PARAGRAPH_7_NR_2 gives 7.40, not 8.00. (L-3's red.)
        Assert.Equal(7.40m, Hours(Mon, 1.0m, basis, W(DayOfWeek.Monday, 8, 0, 16, 0)));

    [Fact]
    public void UnknownBasis_OnWorkingDay_RefusesNamingTheValue_OnWeekendGivesZero()
    {
        var ex = Assert.Throws<ArgumentException>(() => Hours(Mon, 1.0m, "BOGUS"));
        Assert.Equal("paidAbsenceCreditBasis", ex.ParamName);
        Assert.Contains("BOGUS", ex.Message);
        // Saturday 6 June 2026: 0 before the basis is read (R-D38).
        Assert.Equal(0m, Hours(new DateOnly(2026, 6, 6), 1.0m, "BOGUS"));
    }

    private static void AssertRefused(OfficeHoursWindow window)
    {
        var ex = Assert.Throws<ArgumentException>(() => Hours(Mon, 1.0m, Oh, window));
        Assert.Equal("officeHours", ex.ParamName);
        Assert.Contains("Monday", ex.Message);
    }

    [Fact]
    public void MalformedWindow_OffMinuteEndpoints_EqualEnds_Refuse_NamingTheWeekday()
    {
        // S150 R-5a-118. 08:00:30-16:00:30 spans whole minutes (480) but neither endpoint is on one.
        AssertRefused(new OfficeHoursWindow(DayOfWeek.Monday, new TimeOnly(8, 0, 30), new TimeOnly(16, 0, 30)));
        // An endpoint off by half a second, with a whole-minute duration: 08:00:00.5-16:00:00.5.
        AssertRefused(new OfficeHoursWindow(DayOfWeek.Monday, new TimeOnly(8, 0, 0, 500), new TimeOnly(16, 0, 0, 500)));
        // Only the end off by half a second.
        AssertRefused(new OfficeHoursWindow(DayOfWeek.Monday, new TimeOnly(8, 0), new TimeOnly(16, 0, 0, 500)));
        // Equal start and end: it does not end after it starts.
        AssertRefused(new OfficeHoursWindow(DayOfWeek.Monday, new TimeOnly(8, 0), new TimeOnly(8, 0)));
        // Inverted.
        AssertRefused(new OfficeHoursWindow(DayOfWeek.Monday, new TimeOnly(16, 0), new TimeOnly(8, 0)));
    }

    [Fact]
    public void MalformedWindow_Refuses_NamingTheWeekday()
    {
        // Inverted: 16:00-08:00.
        var inverted = Assert.Throws<ArgumentException>(() => Hours(Mon, 1.0m, Oh, W(DayOfWeek.Monday, 16, 0, 8, 0)));
        Assert.Equal("officeHours", inverted.ParamName);
        Assert.Contains("Monday", inverted.Message);
        // Not whole minutes: 08:00:30-16:00.
        var seconds = new OfficeHoursWindow(DayOfWeek.Monday, new TimeOnly(8, 0, 30), new TimeOnly(16, 0));
        var ex = Assert.Throws<ArgumentException>(() => Hours(Mon, 1.0m, Oh, seconds));
        Assert.Equal("officeHours", ex.ParamName);
        Assert.Contains("Monday", ex.Message);
    }
}
