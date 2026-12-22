using StatsTid.Backend.Api;
using StatsTid.Backend.Api.Services;

namespace StatsTid.Tests.Unit.Validation;

/// <summary>
/// S152 / TASK-15210-T (plan C3, AC-6 and AC-9): the shared clock-time parser. A readable period is <c>HH:mm</c>
/// with optional seconds at both ends and an end after the start; a day is its whole seconds summed and rounded
/// once to two decimals.
///
/// <para>GATE: <see cref="WorkClock"/> is created by TASK-15210.</para>
/// </summary>
[Trait("S152", "GATE")]
public sealed class WorkClockTests
{
    private static readonly (string Start, string End)[] ThreePeriodsOf1h00m12s =
    {
        ("08:00:00", "09:00:12"), ("10:00:00", "11:00:12"), ("12:00:00", "13:00:12"),
    };

    /// <summary>
    /// AC-9: 3 x 3612 s = 10 836 s = 3,01 h.
    ///
    /// <para><b>Red conditions</b> (mutation): round each period instead of the day; the result is 3,00.</para>
    /// </summary>
    [Fact]
    public void DayHours_SumsSecondsAndRoundsOnce()
    {
        Assert.Equal(3.01m, WorkClock.DayHours(ThreePeriodsOf1h00m12s));
    }

    /// <summary>
    /// AC-9: against 3,01 project hours the day is balanced, against 3,00 it is not (the difference 0,01 is
    /// above the 0,005 tolerance).
    ///
    /// <para><b>Red conditions</b> (mutation): round each period instead of the day; both verdicts flip.</para>
    /// </summary>
    [Fact]
    public void TheDayRoundedOnce_Balances301_AndNot300()
    {
        var worked = WorkClock.DayHours(ThreePeriodsOf1h00m12s);

        Assert.True(AllocationBalance.Evaluate(worked, 3.01m).IsBalanced);
        Assert.False(AllocationBalance.Evaluate(worked, 3.00m).IsBalanced);
    }

    /// <summary>
    /// <b>Red conditions</b> (mutation): refuse the optional seconds, or count them wrong; the true result or the
    /// seconds fail.
    /// </summary>
    [Theory]
    [InlineData("08:00", "09:00", 3600)]
    [InlineData("08:00:00", "09:00:12", 3612)]
    [InlineData("00:00", "23:59:59", 86399)]
    [InlineData("08:00", "08:00:01", 1)]
    public void TryReadInterval_ReadsAReadablePeriod(string start, string end, int expected)
    {
        Assert.True(WorkClock.TryReadInterval(start, end, out var seconds));
        Assert.Equal(expected, seconds);
    }

    /// <summary>
    /// <b>Red conditions</b> (mutation): accept a value that is not <c>HH:mm</c> or an end not after the start
    /// (the lax reading: split on ':' and parse whole numbers); the false result fails.
    /// </summary>
    [Theory]
    [InlineData("8:5", "12:00")]
    [InlineData("8:00", "12:00")]
    [InlineData("08:5", "12:00")]
    [InlineData(" 08:00", "12:00")]
    [InlineData("08:00", "25:00")]
    [InlineData("08:00", "24:00")]
    [InlineData("08:00", "12:60")]
    [InlineData("08:00", "12:00:60")]
    [InlineData("08:00", "12:00:00.5")]
    [InlineData("ab:cd", "12:00")]
    [InlineData("08:00", "12")]
    [InlineData("", "12:00")]
    [InlineData(null, "12:00")]
    [InlineData("08:00", null)]
    [InlineData("12:00", "12:00")]
    [InlineData("12:00", "09:00")]
    public void TryReadInterval_RefusesAnUnreadablePeriod(string? start, string? end)
    {
        Assert.False(WorkClock.TryReadInterval(start, end, out _));
    }
}
