using StatsTid.Tests.Shared;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit;

public class OvertimeRuleTests
{
    private static EmploymentProfile CreateProfile(string agreement, decimal partTime = 1.0m) => new()
    {
        EmployeeId = "EMP001",
        AgreementCode = agreement,
        OkVersion = "OK24",
        EmploymentCategory = "Standard",
        PartTimeFraction = partTime
    };

    private static TimeEntry CreateEntry(DateOnly date, decimal hours) => new()
    {
        EmployeeId = "EMP001",
        Date = date,
        Hours = hours,
        AgreementCode = "AC",
        OkVersion = "OK24"
    };

    private static readonly DateOnly Monday = new(2024, 4, 8);
    private static readonly DateOnly Friday = Monday.AddDays(4);
    private static readonly DateOnly Sunday = Monday.AddDays(6);

    // S145 TASK-14505-T: OvertimeRule.Evaluate (one period judged against ONE week's norm) was
    // retired by R8. The same question is now put to the weekly core as a legacy call: a one-piece
    // timeline [periodStart, periodEnd] at the profile's fraction, with the settlement cutoff on the
    // period's last day. Every period in this class is exactly one Monday-Sunday week, so the per-day
    // norm and thresholds sum to the old weekly figures (full-time: 37.00 / 37.00 / 40.00) and no
    // expected value below changes.
    // S150 TASK-15031-T: re-pinned (the helper sent the period end as the settlement cutoff, which now means "this person left on this day" and closes the balance in a LEAVER exit; this is a stayer's fact, so it sends none; no figure of this class changes).
    private static CalculationResult EvaluateOvertime(
        EmploymentProfile profile,
        IReadOnlyList<TimeEntry> entries,
        DateOnly periodStart,
        DateOnly periodEnd,
        AgreementRuleConfig config) =>
        MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            profile.EmployeeId,
            periodStart,
            periodEnd,
            null,
            [new ResolvedPiece(periodStart, periodEnd, profile.PartTimeFraction, config)],
            entries,
            [],
            0m)).Overtime;

    // S150 TASK-15030-T: the same week on the monthly core, whole result, so a re-pinned fact also pins where the hours went.
    private static TimelineCoreResult EvaluateCore(
        EmploymentProfile profile, IReadOnlyList<TimeEntry> entries, DateOnly periodStart, DateOnly periodEnd, AgreementRuleConfig config) =>
        MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            profile.EmployeeId, periodStart, periodEnd, null,
            [new ResolvedPiece(periodStart, periodEnd, profile.PartTimeFraction, config)], entries, [], 0m));

    /// <summary>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20, S1-3: the weekly overtime and merarbejde rules stop; every hour above
    /// the norm is flex). Kind F (the no-line assertion fails on master, which returns a MERARBEJDE line of 3.0 h). By
    /// hand: 5 x 8 = 40.00 h against the week's norm 5 x 7.40 = 37.00 h: no line, and flex delta +3.00.
    /// </summary>
    [Fact]
    public void AC_ExcessHours_ProducesNoMerarbejde_TheyAreFlex()
    {
        var profile = CreateProfile("AC");
        var config = EngineConfigRequests.Config("AC", "OK24");
        // 40 hours in one week = 3 hours excess
        var entries = new List<TimeEntry>
        {
            CreateEntry(Monday, 8m),
            CreateEntry(Monday.AddDays(1), 8m),
            CreateEntry(Monday.AddDays(2), 8m),
            CreateEntry(Monday.AddDays(3), 8m),
            CreateEntry(Friday, 8m),
        };

        var core = EvaluateCore(profile, entries, Monday, Sunday, config);

        Assert.True(core.Overtime.Success);
        Assert.Empty(core.Overtime.LineItems); // S150 TASK-15030-T: re-pinned (no merarbejde line; the 3.00 h are flex)
        Assert.Equal(3.00m, core.Flex.Delta);
    }

    [Fact]
    public void AC_NeverProducesOvertime50()
    {
        var profile = CreateProfile("AC");
        var config = EngineConfigRequests.Config("AC", "OK24");
        var entries = new List<TimeEntry>
        {
            CreateEntry(Monday, 10m),
            CreateEntry(Monday.AddDays(1), 10m),
            CreateEntry(Monday.AddDays(2), 10m),
            CreateEntry(Monday.AddDays(3), 10m),
            CreateEntry(Friday, 10m),
        };

        var result = EvaluateOvertime(profile, entries, Monday, Sunday, config);

        Assert.DoesNotContain(result.LineItems, li => li.TimeType == OvertimeTypes.Overtime50);
        Assert.DoesNotContain(result.LineItems, li => li.TimeType == OvertimeTypes.Overtime100);
    }

    /// <summary>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20: no weekly overtime tier). Kind F (master returns OVERTIME_50 1.0 h).
    /// By hand: 5 x 7.6 = 38.00 h against 37.00 h: no line, flex delta +1.00.
    /// </summary>
    [Fact]
    public void HK_38Hours_ProducesNoOvertime_TheHourIsFlex()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");
        var entries = new List<TimeEntry>
        {
            CreateEntry(Monday, 7.6m),
            CreateEntry(Monday.AddDays(1), 7.6m),
            CreateEntry(Monday.AddDays(2), 7.6m),
            CreateEntry(Monday.AddDays(3), 7.6m),
            CreateEntry(Friday, 7.6m),
        };

        var core = EvaluateCore(profile, entries, Monday, Sunday, config);

        Assert.True(core.Overtime.Success);
        Assert.Empty(core.Overtime.LineItems); // S150 TASK-15030-T: re-pinned (no OVERTIME_50 line; the hour is flex)
        Assert.Equal(1.00m, core.Flex.Delta);
    }

    /// <summary>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20). Kind F (master returns OVERTIME_50 3.0 h and OVERTIME_100 2.0 h).
    /// By hand: 5 x 8.4 = 42.00 h against 37.00 h: no line at either tier, flex delta +5.00.
    /// </summary>
    [Fact]
    public void HK_42Hours_ProducesNoOvertimeAtEitherTier_TheyAreFlex()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");
        var entries = new List<TimeEntry>
        {
            CreateEntry(Monday, 8.4m),
            CreateEntry(Monday.AddDays(1), 8.4m),
            CreateEntry(Monday.AddDays(2), 8.4m),
            CreateEntry(Monday.AddDays(3), 8.4m),
            CreateEntry(Friday, 8.4m),
        };

        var core = EvaluateCore(profile, entries, Monday, Sunday, config);

        Assert.True(core.Overtime.Success);
        Assert.Empty(core.Overtime.LineItems); // S150 TASK-15030-T: re-pinned (no OVERTIME_50 or OVERTIME_100 line)
        Assert.Equal(5.00m, core.Flex.Delta);
    }

    [Fact]
    public void HK_BelowNorm_NoOvertime()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");
        var entries = new List<TimeEntry>
        {
            CreateEntry(Monday, 7.0m),
            CreateEntry(Monday.AddDays(1), 7.0m),
            CreateEntry(Monday.AddDays(2), 7.0m),
        };

        var result = EvaluateOvertime(profile, entries, Monday, Sunday, config);

        Assert.True(result.Success);
        Assert.Empty(result.LineItems);
    }

    /// <summary>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20: the same flex rule for every agreement). Kind F (master returns
    /// OVERTIME_50). By hand: 5 x 7.8 = 39.00 h against 37.00 h: no line, flex delta +2.00, the same as HK gets.
    /// </summary>
    [Fact]
    public void PROSA_Overtime_SameAsHK()
    {
        var profile = CreateProfile("PROSA");
        var config = EngineConfigRequests.Config("PROSA", "OK24");
        var entries = new List<TimeEntry>
        {
            CreateEntry(Monday, 7.8m),
            CreateEntry(Monday.AddDays(1), 7.8m),
            CreateEntry(Monday.AddDays(2), 7.8m),
            CreateEntry(Monday.AddDays(3), 7.8m),
            CreateEntry(Friday, 7.8m),
        };

        var core = EvaluateCore(profile, entries, Monday, Sunday, config);

        Assert.True(core.Overtime.Success);
        Assert.Empty(core.Overtime.LineItems); // S150 TASK-15030-T: re-pinned (no overtime line for PROSA either)
        Assert.Equal(2.00m, core.Flex.Delta);
    }

    /// <summary>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20). Kind F (master returns OVERTIME_50 1.5 h). By hand: a half-timer's
    /// norm is 5 x 3.70 = 18.50 h; 5 x 4 = 20.00 h worked: no line, flex delta +1.50.
    /// </summary>
    [Fact]
    public void PartTime50_ProRatedThresholds()
    {
        var profile = CreateProfile("HK", partTime: 0.5m);
        var config = EngineConfigRequests.Config("HK", "OK24");
        // Part-time norm = 18.5h, threshold50=18.5, threshold100=20
        // 20h work = 1.5h overtime50
        var entries = new List<TimeEntry>
        {
            CreateEntry(Monday, 4m),
            CreateEntry(Monday.AddDays(1), 4m),
            CreateEntry(Monday.AddDays(2), 4m),
            CreateEntry(Monday.AddDays(3), 4m),
            CreateEntry(Friday, 4m),
        };

        var core = EvaluateCore(profile, entries, Monday, Sunday, config);

        Assert.True(core.Overtime.Success);
        Assert.Empty(core.Overtime.LineItems); // S150 TASK-15030-T: re-pinned (no overtime line; the 1.50 h are flex)
        Assert.Equal(1.50m, core.Flex.Delta);
    }

    [Fact]
    public void ExactlyAtNorm_NoOvertime()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");
        var entries = new List<TimeEntry>
        {
            CreateEntry(Monday, 7.4m),
            CreateEntry(Monday.AddDays(1), 7.4m),
            CreateEntry(Monday.AddDays(2), 7.4m),
            CreateEntry(Monday.AddDays(3), 7.4m),
            CreateEntry(Friday, 7.4m),
        };

        var result = EvaluateOvertime(profile, entries, Monday, Sunday, config);

        Assert.True(result.Success);
        Assert.Empty(result.LineItems);
    }

    [Fact]
    public void HK_NeverProducesMerarbejde()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");
        var entries = new List<TimeEntry>
        {
            CreateEntry(Monday, 10m),
            CreateEntry(Monday.AddDays(1), 10m),
            CreateEntry(Monday.AddDays(2), 10m),
            CreateEntry(Monday.AddDays(3), 10m),
            CreateEntry(Friday, 10m),
        };

        var result = EvaluateOvertime(profile, entries, Monday, Sunday, config);

        Assert.DoesNotContain(result.LineItems, li => li.TimeType == OvertimeTypes.Merarbejde);
    }

    [Fact]
    public void AC_ExactlyAtNorm_NoMerarbejde()
    {
        var profile = CreateProfile("AC");
        var config = EngineConfigRequests.Config("AC", "OK24");
        var entries = new List<TimeEntry>
        {
            CreateEntry(Monday, 7.4m),
            CreateEntry(Monday.AddDays(1), 7.4m),
            CreateEntry(Monday.AddDays(2), 7.4m),
            CreateEntry(Monday.AddDays(3), 7.4m),
            CreateEntry(Friday, 7.4m),
        };

        var result = EvaluateOvertime(profile, entries, Monday, Sunday, config);

        Assert.True(result.Success);
        Assert.Empty(result.LineItems);
    }
}
