using StatsTid.Tests.Shared;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit;

public class FlexBalanceRuleTests
{
    private static EmploymentProfile CreateProfile(string agreement = "HK") => new()
    {
        EmployeeId = "EMP001",
        AgreementCode = agreement,
        OkVersion = "OK24",
        EmploymentCategory = "Standard",
        PartTimeFraction = 1.0m
    };

    private static TimeEntry CreateEntry(DateOnly date, decimal hours) => new()
    {
        EmployeeId = "EMP001",
        Date = date,
        Hours = hours,
        AgreementCode = "HK",
        OkVersion = "OK24"
    };

    private static readonly DateOnly Monday = new(2024, 4, 8);
    private static readonly DateOnly Sunday = Monday.AddDays(6);

    // The legacy single-period call put to the core: a one-piece timeline [periodStart, periodEnd] at the
    // profile's fraction, on the flex scheme, with NO settlement cutoff (the call is a stayer's; a cutoff
    // means "this person left on this day" and would close the balance in a LEAVER exit; the leaver's
    // facts are in FlexStretchIdentityTests and FlexCapTests). Flex is settled once, cap-tested on the period's last day at the
    // cap of the piece's config. Every period in this class is one Monday-Sunday week, so the per-day norm
    // sums to 37.00.
    // S150 TASK-15031-T: re-pinned (the helper sent periodEnd as the cutoff; now null, as
    // RuleRegistry.LegacyTimeline sends; the figures in this class are unchanged by it).
    private static FlexBalanceResult EvaluateFlex(
        EmploymentProfile profile,
        IReadOnlyList<TimeEntry> entries,
        IReadOnlyList<AbsenceEntry> absences,
        DateOnly periodStart,
        DateOnly periodEnd,
        AgreementRuleConfig config,
        decimal previousBalance) =>
        MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            profile.EmployeeId,
            periodStart,
            periodEnd,
            null,
            [new ResolvedPiece(periodStart, periodEnd, profile.PartTimeFraction, config)],
            entries,
            absences,
            previousBalance)).Flex;

    [Fact]
    public void ExactNorm_ZeroDelta()
    {
        var profile = CreateProfile();
        var config = EngineConfigRequests.Config("HK", "OK24");
        var entries = new List<TimeEntry>
        {
            CreateEntry(Monday, 7.4m),
            CreateEntry(Monday.AddDays(1), 7.4m),
            CreateEntry(Monday.AddDays(2), 7.4m),
            CreateEntry(Monday.AddDays(3), 7.4m),
            CreateEntry(Monday.AddDays(4), 7.4m),
        };

        var result = EvaluateFlex(profile, entries, new List<AbsenceEntry>(), Monday, Sunday, config, 0m);

        Assert.True(result.Success);
        Assert.Equal(0m, result.Delta);
        Assert.Equal(0m, result.NewBalance);
    }

    [Fact]
    public void OverNorm_PositiveDelta()
    {
        var profile = CreateProfile();
        var config = EngineConfigRequests.Config("HK", "OK24");
        var entries = new List<TimeEntry>
        {
            CreateEntry(Monday, 8m),
            CreateEntry(Monday.AddDays(1), 8m),
            CreateEntry(Monday.AddDays(2), 8m),
            CreateEntry(Monday.AddDays(3), 8m),
            CreateEntry(Monday.AddDays(4), 8m),
        };

        var result = EvaluateFlex(profile, entries, new List<AbsenceEntry>(), Monday, Sunday, config, 0m);

        Assert.Equal(3.0m, result.Delta);
        Assert.Equal(3.0m, result.NewBalance);
    }

    [Fact]
    public void UnderNorm_NegativeDelta()
    {
        var profile = CreateProfile();
        var config = EngineConfigRequests.Config("HK", "OK24");
        var entries = new List<TimeEntry>
        {
            CreateEntry(Monday, 7m),
            CreateEntry(Monday.AddDays(1), 7m),
            CreateEntry(Monday.AddDays(2), 7m),
            CreateEntry(Monday.AddDays(3), 7m),
            CreateEntry(Monday.AddDays(4), 7m),
        };

        var result = EvaluateFlex(profile, entries, new List<AbsenceEntry>(), Monday, Sunday, config, 10m);

        Assert.Equal(-2.0m, result.Delta);
        Assert.Equal(8.0m, result.NewBalance);
    }

    [Fact]
    public void VacationDay_GrantsNormCredit()
    {
        var profile = CreateProfile();
        var config = EngineConfigRequests.Config("HK", "OK24");
        // 4 work days + 1 vacation day
        var entries = new List<TimeEntry>
        {
            CreateEntry(Monday, 7.4m),
            CreateEntry(Monday.AddDays(1), 7.4m),
            CreateEntry(Monday.AddDays(2), 7.4m),
            CreateEntry(Monday.AddDays(3), 7.4m),
        };
        var absences = new List<AbsenceEntry>
        {
            new()
            {
                EmployeeId = "EMP001", Date = Monday.AddDays(4),
                AbsenceType = AbsenceTypes.Vacation, Hours = 7.4m,
                AgreementCode = "HK", OkVersion = "OK24"
            }
        };

        var result = EvaluateFlex(profile, entries, absences, Monday, Sunday, config, 0m);

        Assert.Equal(0m, result.Delta); // 29.6 + 7.4 = 37
    }

    /// <summary>
    /// S150 TASK-15031-T: re-pinned (was <c>ClampToMaxBalance</c>; r3.1 S1-7, ADR-043 D6, RQ-j: the central
    /// the central cap is gone). Kind F. HK OK24 (S150 TASK-15041: the compiled central cap no longer exists, it was 100; no local plus
    /// cap), opening 95, five days of 10 h in one week. By hand: delta 5 x (10 - 7.4) = +13.00, closing
    /// 95 + 13 = <b>108.00</b>, no hours paid, <c>NO_CAP_CONFIGURED</c>. Identity: 95 + 13 - 0 - 0 + 0 = 108.
    /// Red conditions: the old central clamp closes 100.00 and pays 8.00 h.
    /// </summary>
    [Fact]
    public void NoCentralCap_ClosesUnclamped() // S150 TASK-15041-T: renamed; the central cap member no longer exists
    {
        var profile = CreateProfile();
        var config = EngineConfigRequests.Config("HK", "OK24"); // S150 TASK-15041: no central cap exists (it was 100)
        var entries = new List<TimeEntry>
        {
            CreateEntry(Monday, 10m),
            CreateEntry(Monday.AddDays(1), 10m),
            CreateEntry(Monday.AddDays(2), 10m),
            CreateEntry(Monday.AddDays(3), 10m),
            CreateEntry(Monday.AddDays(4), 10m),
        };

        var result = EvaluateFlex(profile, entries, new List<AbsenceEntry>(), Monday, Sunday, config, 95m);

        Assert.Equal(13.0m, result.Delta);
        Assert.Equal(108.0m, result.NewBalance);
        Assert.Equal(0m, result.ExcessForPayout);
        Assert.Equal("NO_CAP_CONFIGURED", result.CapState);
    }

    [Fact]
    public void CarryoverPreviousBalance()
    {
        var profile = CreateProfile();
        var config = EngineConfigRequests.Config("HK", "OK24");
        var entries = new List<TimeEntry>
        {
            CreateEntry(Monday, 7.4m),
            CreateEntry(Monday.AddDays(1), 7.4m),
            CreateEntry(Monday.AddDays(2), 7.4m),
            CreateEntry(Monday.AddDays(3), 7.4m),
            CreateEntry(Monday.AddDays(4), 7.4m),
        };

        var result = EvaluateFlex(profile, entries, new List<AbsenceEntry>(), Monday, Sunday, config, 25.5m);

        Assert.Equal(0m, result.Delta);
        Assert.Equal(25.5m, result.NewBalance);
        Assert.Equal(25.5m, result.PreviousBalance);
    }

    [Fact]
    public void LeaveWithoutPay_ReducesNorm()
    {
        var profile = CreateProfile();
        var config = EngineConfigRequests.Config("HK", "OK24");
        // 3 work days + 1 day leave without pay
        var entries = new List<TimeEntry>
        {
            CreateEntry(Monday, 7.4m),
            CreateEntry(Monday.AddDays(1), 7.4m),
            CreateEntry(Monday.AddDays(2), 7.4m),
        };
        var absences = new List<AbsenceEntry>
        {
            new()
            {
                EmployeeId = "EMP001", Date = Monday.AddDays(3),
                AbsenceType = AbsenceTypes.LeaveWithoutPay, Hours = 7.4m,
                AgreementCode = "HK", OkVersion = "OK24"
            }
        };

        // Norm = 37 - 7.4 = 29.6, Worked = 22.2, No norm credit from unpaid leave
        var result = EvaluateFlex(profile, entries, absences, Monday, Sunday, config, 0m);

        Assert.Equal(-7.4m, result.Delta); // 22.2 - 29.6
    }

    /// <summary>
    /// S150 TASK-15031-T: re-pinned (was <c>AutoPayoutExcess_FlaggedCorrectly</c>; the automatic payout above a
    /// central cap is retired, ADR-043 D6). Kind F. AC OK24 (S150 TASK-15041: the compiled central cap no longer exists, it was 150; no local
    /// cap), opening 148, five days of 12 h. By hand: delta 5 x (12 - 7.4) = +23.00, closing 148 + 23 =
    /// <b>171.00</b>, nothing paid (<c>ExcessForPayout</c> 0). Identity: 148 + 23 - 0 - 0 + 0 = 171.
    /// Red conditions: the old rule closes 150.00 and flags 21.00 h for payout.
    /// </summary>
    [Fact]
    public void NoAutomaticPayout_AboveTheCentralCap_ClosesUnclamped()
    {
        var profile = CreateProfile("AC"); // S150 TASK-15041: no central cap exists (it was 150)
        var config = EngineConfigRequests.Config("AC", "OK24");
        var entries = new List<TimeEntry>
        {
            CreateEntry(Monday, 12m),
            CreateEntry(Monday.AddDays(1), 12m),
            CreateEntry(Monday.AddDays(2), 12m),
            CreateEntry(Monday.AddDays(3), 12m),
            CreateEntry(Monday.AddDays(4), 12m),
        };

        var result = EvaluateFlex(profile, entries, new List<AbsenceEntry>(), Monday, Sunday, config, 148m);

        Assert.Equal(171m, result.NewBalance);
        Assert.Equal(0m, result.ExcessForPayout);
    }

    // S150 TASK-15031-T: retired (the four GetPayoutLineItem_* facts: NoExcess_ReturnsNull,
    // WithExcess_ReturnsFlexPayoutItem, NegativeExcess_ReturnsNull, DateMatchesPeriodEnd). They tested the
    // helper that turned a clamp's excess into a FLEX_PAYOUT line; the helper is gone (ADR-043 D6, RQ-j).
    // The 1:1 line is now pinned in FlexCapTests (Plus cap 37 with PAY_1_1 pays one line).
}
