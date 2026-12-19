using StatsTid.Tools.DemoSeed.Generation;
using StatsTid.Tools.DemoSeed.Model;

namespace StatsTid.Tests.DemoSeed;

/// <summary>
/// S150 TASK-15022-T — the demo generator's move pass, driven directly (AC-2.19; r3.1 REF:179, N-C and N-4).
///
/// <para>A pick the picker landed on a day the demo does not work moves to the NEXT FREE NON-BOUNDARY WORKING day
/// of the month, wrapping to the month's earliest such day; "free" is neither an original pick nor an earlier move;
/// when none is free, generation fails by name. Every expected day below is derived from that rule on the December
/// 2025 calendar, never from a run: Monday 1 December opens the month; Wednesday 24 December is a whole paid custom
/// in the demo and Thursday 25 and Friday 26 are holidays; 27 and 28 are the weekend; Monday 29 and Tuesday 30 are
/// working days; Wednesday 31 is the last day (a boundary); Tuesday 2 December is the first non-boundary weekday.</para>
///
/// <para>Kind: N (names <c>DemoGenerator.MoveOffDaysOff</c> and <c>DanishHolidays.DemoWorkdayRule</c>, which
/// TASK-15022 creates). Red conditions are proved by the named mutations in the TASK-15022-T report (M-18 for
/// <see cref="MovePass_NeverLandsOnAnOriginalPick"/>), never by reverting the implementation.</para>
/// </summary>
public sealed class MovePassTests
{
    private const string Employee = "demo_styx1_0099";

    private static DateOnly Dec(int day) => new(2025, 12, day);

    /// <summary>The demo's day rule for December 2025, from the spec's days: a weekday that is not the custom
    /// (24 December) and not a holiday (25, 26 December).</summary>
    private static bool DecemberWorkday(DateOnly d)
        => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)
           && d.Day is not (24 or 25 or 26);

    private static IReadOnlyList<DateOnly> Move(params int[] pickDays)
        => DemoGenerator.MoveOffDaysOff(Employee, 2025, 12, pickDays.Select(Dec).ToList(), DecemberWorkday);

    [Fact]
    public void MovePass_NeverLandsOnAnOriginalPick()
    {
        // 25 Dec (a holiday) wants the next free working day: 26 is a holiday, 27/28 the weekend, 29 is an
        // ORIGINAL PICK (it stays), 30 is free, 31 is the last day. So Tuesday 30 December.
        Assert.Equal(new[] { Dec(30), Dec(29) }, Move(25, 29));
    }

    [Fact]
    public void MovePass_AnEarlierMoveBlocksALaterOne()
    {
        // 25 -> Monday 29 (first free). 26 -> 29 is now an earlier move's, so Tuesday 30.
        Assert.Equal(new[] { Dec(29), Dec(30) }, Move(25, 26));
    }

    [Fact]
    public void MovePass_WrapsToTheMonthsEarliestFreeNonBoundaryDay()
    {
        // 26 Dec: 27/28 weekend, 29 and 30 original picks, 31 the last day -> nothing after it; it wraps to the
        // month's earliest free non-boundary working day. 1 December is the first day (a boundary), so Tuesday 2.
        Assert.Equal(new[] { Dec(2), Dec(29), Dec(30) }, Move(26, 29, 30));
    }

    [Fact]
    public void MovePass_AWorkingPickStays_AndTheOrderIsKept()
    {
        // Monday 22 and Wednesday 10 December are working days: nothing moves, order preserved.
        Assert.Equal(new[] { Dec(22), Dec(10) }, Move(22, 10));
    }

    [Fact]
    public void MovePass_NoFreeDay_FailsByName()
    {
        // Only 29 and 30 December are working days here and both are picks: the 25th has nowhere to go.
        var ex = Assert.Throws<InvalidOperationException>(() => DemoGenerator.MoveOffDaysOff(
            Employee, 2025, 12, new[] { Dec(25), Dec(29), Dec(30) },
            d => d.Day is 29 or 30));

        Assert.Contains(Employee, ex.Message, StringComparison.Ordinal);
        Assert.Contains("2025-12", ex.Message, StringComparison.Ordinal);
        Assert.Contains("2025-12-25", ex.Message, StringComparison.Ordinal);
    }

    private static DemoCustomaryDay Custom(string org, string kind, string? paidMode,
        int? month = null, int? day = null, string? single = null) => new()
    {
        OrgId = org, RecurringMonth = month, RecurringDay = day, SingleDate = single,
        Kind = kind, Part = "WHOLE_DAY", PaidMode = paidMode, ValidFrom = "2025-01-01",
    };

    [Fact]
    public void MovePass_AClosureDayIsAWorkingDay_NotMovedOffAndAValidTarget()
    {
        // RQ-h: a closure day is not paid, so it is a working day. Monday 29 December is a closure day here.
        var rule = DanishHolidays.DemoWorkdayRule(
            new[]
            {
                Custom("STYX1", "PAID_DAY_OFF", "GIVEN_TO_ALL", month: 12, day: 24),
                Custom("STYX1", "CLOSURE_DAY", null, single: "2025-12-29"),
            }, "STYX1", "AC");

        Assert.True(rule(Dec(29)));
        Assert.False(rule(Dec(24)));

        // An absence ON the closure day is not moved; the 25th MAY land on it (29 is the next free working day).
        var onClosure = new[] { Dec(29) };
        Assert.Equal(onClosure, DemoGenerator.MoveOffDaysOff(Employee, 2025, 12, onClosure, rule));
        Assert.Equal(new[] { Dec(29) }, DemoGenerator.MoveOffDaysOff(Employee, 2025, 12, new[] { Dec(25) }, rule));
    }

    [Fact]
    public void DemoWorkdayRule_OnlyAWholePaidGivenToAllCustomOfThePersonsOwnOrgRemovesAWorkday()
    {
        var rule = DanishHolidays.DemoWorkdayRule(
            new[]
            {
                Custom("STYX1", "PAID_DAY_OFF", "GIVEN_TO_ALL", month: 6, day: 5),
                Custom("OTHER", "PAID_DAY_OFF", "GIVEN_TO_ALL", month: 6, day: 10), // another org's custom
            }, "STYX1", "AC");

        Assert.False(rule(new DateOnly(2026, 6, 5)));   // Friday, the person's own paid custom
        Assert.True(rule(new DateOnly(2026, 6, 10)));   // Wednesday, another organisation's custom
        Assert.False(rule(new DateOnly(2026, 6, 6)));   // Saturday
        Assert.False(rule(new DateOnly(2026, 5, 14)));  // Kristi Himmelfartsdag, Thursday: a calendar holiday
        Assert.True(rule(new DateOnly(2026, 6, 8)));    // Monday
    }
}
