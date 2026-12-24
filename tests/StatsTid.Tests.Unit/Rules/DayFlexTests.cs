using System.Globalization;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Calendar;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S155 TASK-15511 (consult 2; Step 0b cycle 2, ruling 3): the shared one-day flex sum. Each value is
/// derived by hand from the rule: the hours worked count at most up to the daily cap, and the day's
/// difference is counted + credits − (norm − reduction).
/// </summary>
public class DayFlexTests
{
    private static DayFlexResult Day(
        decimal worked, decimal credits = 0m, decimal norm = 7.40m, decimal reduction = 0m, decimal? cap = null) =>
        DayFlex.ForDay(worked, credits, norm, reduction, cap);

    /// <summary>
    /// GATE (needs <c>DayFlex</c>). Cap 9.00: 10.50 h worked counts 9.00, so 9.00 − 7.40 = +1.60; at or
    /// below the cap every hour counts. Mutation M20 (the cap left out) counts 10.50 and gives +3.10.
    /// </summary>
    [Theory]
    [Trait("S155", "GATE")]
    [InlineData("10.50", "9.00", "1.60")]
    [InlineData("9.00", "9.00", "1.60")]
    [InlineData("8.00", "8.00", "0.60")]
    public void ADailyCap_LimitsTheHoursThatCount(string worked, string counted, string difference) =>
        Assert.Equal(new DayFlexResult(Dec(counted), Dec(difference)), Day(Dec(worked), cap: 9.00m));

    /// <summary>GATE. With no cap every hour counts: 10.50 − 7.40 = +3.10.</summary>
    [Fact]
    [Trait("S155", "GATE")]
    public void WithNoCap_EveryHourCounts() =>
        Assert.Equal(new DayFlexResult(10.50m, 3.10m), Day(10.50m));

    /// <summary>
    /// GATE. The cap is on worked hours, never on credits: 10.50 h worked and 2.00 credited under a cap of
    /// 9.00 give 9.00 + 2.00 − 7.40 = +3.60. Mutation: capping worked + credits gives +1.60.
    /// </summary>
    [Fact]
    [Trait("S155", "GATE")]
    public void TheCap_DoesNotLimitCredits() =>
        Assert.Equal(new DayFlexResult(9.00m, 3.60m), Day(10.50m, credits: 2.00m, cap: 9.00m));

    /// <summary>
    /// GATE. Unpaid leave lowers what the day owes: 4.00 h worked, 1.40 credited, norm 7.40 less 2.00 give
    /// 5.40 − 5.40 = 0. Mutation: the reduction left out gives −2.00; its sign turned gives −4.00.
    /// </summary>
    [Fact]
    [Trait("S155", "GATE")]
    public void AReduction_LowersTheNorm() =>
        Assert.Equal(new DayFlexResult(4.00m, 0m), Day(4.00m, credits: 1.40m, reduction: 2.00m));

    /// <summary>GATE. Nothing is rounded: 7.4049 h counts 7.4049 and gives +0.0049.</summary>
    [Fact]
    [Trait("S155", "GATE")]
    public void ADayOf74049Hours_IsNotRounded() =>
        Assert.Equal(new DayFlexResult(7.4049m, 0.0049m), Day(7.4049m));

    /// <summary>
    /// GUARD: passes before and after the sum was shared. One day, norm 7.40, worked 7.4049: the payroll
    /// settlement keeps every decimal, so the closing is 0.0049. Mutation: rounding the day to 2 decimals
    /// closes at 0.
    /// </summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public void Settle_KeepsADayOf74049Hours_Unrounded()
    {
        var day = new DateOnly(2026, 6, 30);

        var (flex, _) = FlexBalanceRule.Settle(
            "EMP-15511", 0m,
            [(new FlexDay(day, OnFlexScheme: true, Norm: 7.40m, Worked: 7.4049m, Credits: 0m, Reduction: 0m), FlexCases.Central)],
            day, settlementCutoff: null, onFlexSchemeDayAfter: true);

        Assert.Equal(7.4049m, flex.WorkedHours);
        Assert.Equal(0.0049m, flex.Delta);
        Assert.Equal(0.0049m, flex.NewBalance);
    }

    private static decimal Dec(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);
}
