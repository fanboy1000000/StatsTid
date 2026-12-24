using StatsTid.Backend.Api.Services;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S155 TASK-15507 (contract K6; consult 2's table "One day by hand"): the yearly overview's figure for one day on
/// the flex scheme. Every expected value is worked by hand from Skema's rule: worked hours at most up to the daily
/// cap, plus the customary credit and the absence the day has room for, minus the norm. GATE: needs
/// <see cref="DayDifference"/>.
/// </summary>
[Trait("S155", "GATE")]
public class DayDifferenceTests
{
    private const decimal Full = 7.40m;
    private static readonly DayCustom Closure = new(IsClosureDay: true, IsPaidDayOff: false, Hours: 0m);

    private static DayCustom PaidOff(decimal? hours) => new(IsClosureDay: false, IsPaidDayOff: true, Hours: hours);

    private static QuotaUseRow Absence(string type, decimal hours) => new(Guid.NewGuid(), type, hours, null);

    private static CountedHours? Day(
        decimal worked = 0m, decimal project = 0m, DayCustom custom = default, decimal? cap = null,
        bool acceptedBlank = false, decimal norm = Full, params QuotaUseRow[] absences) =>
        DayDifference.ForDay(
            norm: norm, planned: norm, custom: custom, dailyCap: cap, worked: worked, projectHours: project,
            absences: absences, acceptedBlank: acceptedBlank);

    /// <summary>Worked is clock time: project hours neither add work nor take the absence's room.</summary>
    [Fact]
    public void ClockTimeDecides_NotProjectHours()
    {
        Assert.Equal(new CountedHours(0.60m, 0m), Day(worked: 8.00m, project: 6.00m));
        Assert.Equal(new CountedHours(-2.00m, 1.40m),
            Day(worked: 4.00m, project: 6.00m, absences: Absence(AbsenceTypes.Vacation, 1.40m)));
        Assert.Equal(new CountedHours(0m, 3.40m),
            Day(worked: 4.00m, project: 6.00m, absences: Absence(AbsenceTypes.CareDay, Full)));
        Assert.Equal(new CountedHours(-7.40m, 0m), Day(project: 6.00m));
    }

    /// <summary>
    /// Cap 3.00, 4.00 h worked, a paid customary hour, 1.00 vacation and 5.00 unpaid leave on one day. The room is
    /// 7.40 - 4.00 = 3.40: custom 1.00, vacation 1.00, unpaid leave the last 1.40. So 3.00 + 2.00 - (7.40 - 1.40) =
    /// -1.00, and 3.40 counted for absence. Mutations: the cap left out gives 0.00; the capped 3.00 handed to the
    /// room gives 0.00 and 4.40; the leave's stored 5.00 gives +2.60.
    /// </summary>
    [Fact]
    public void ACapACreditAndAReduction_OnOneDay() =>
        Assert.Equal(new CountedHours(-1.00m, 3.40m),
            Day(worked: 4.00m, custom: PaidOff(1.00m), cap: 3.00m, absences:
            [
                Absence(AbsenceTypes.LeaveWithoutPay, 5.00m),
                Absence(AbsenceTypes.Vacation, 1.00m),
            ]));

    /// <summary>Empty days that count: a closure day, a paid day off that fills the day, an accepted blank day.</summary>
    [Fact]
    public void EmptyDaysThatCount()
    {
        Assert.Equal(new CountedHours(-7.40m, 0m), Day(custom: Closure));
        Assert.Equal(new CountedHours(0m, 7.40m), Day(custom: PaidOff(Full)));
        Assert.Equal(new CountedHours(-7.40m, 0m), Day(acceptedBlank: true));
    }

    /// <summary>Empty days that say nothing: a blank weekday, one with a part paid day off or one of unknown hours,
    /// and a weekend day.</summary>
    [Fact]
    public void EmptyDaysThatDoNotCount()
    {
        Assert.Null(Day());
        Assert.Null(Day(custom: PaidOff(3.70m)));
        Assert.Null(Day(custom: PaidOff(null)));
        Assert.Null(Day(norm: 0m));
    }

    /// <summary>Work on a weekend day (norm 0) counts whole.</summary>
    [Fact]
    public void WeekendWork_CountsWhole() =>
        Assert.Equal(new CountedHours(3.00m, 0m), Day(worked: 3.00m, norm: 0m));

    /// <summary>7 h 20 min is 7.33 worked before the day's sum: 7.33 - 7.40 = -0.07.</summary>
    [Fact]
    public void TheDayIsRoundedToTwoDecimals() =>
        Assert.Equal(new CountedHours(-0.07m, 0m), Day(worked: 440m / 60m));
}
