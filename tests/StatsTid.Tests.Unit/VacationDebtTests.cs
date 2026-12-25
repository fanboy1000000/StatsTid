using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit;

/// <summary>
/// S157 / TASK-15709 (plan contract K9; criterion 27) — the one rule for a vacation debt,
/// <c>VacationDebt</c>: the remainder is rounded to two decimals, half to even, before anyone
/// looks at its sign. Every case is a TERMINATION snapshot unless it says otherwise; planned days
/// do not count.
/// </summary>
public sealed class VacationDebtTests
{
    private const string Termination = "TERMINATION";

    private static VacationSettlementSnapshot Snapshot(decimal earned, decimal carried, decimal used, decimal planned) =>
        new()
        {
            Earned = earned,
            CarryoverIn = carried,
            Used = used,
            Planned = planned,
            AnnualQuota = 25m,
            CarryoverMax = 5m,
            ResetMonth = 9,
            OkVersion = "OK24",
        };

    /// <summary>
    /// 10 + 0 − used gives −0.004, −0.005 (both no debt: half to even rounds −0.005 to 0.00),
    /// −0.006 (0.01 owed). The settlement's state follows the rounded figure.
    /// <para><b>Red conditions (GATE, named mutation).</b> M28, the sign judged before rounding:
    /// at −0.004 the state is <c>Expected: "SETTLED", Actual: "PENDING_REVIEW"</c>. Rounding half
    /// away from zero: at −0.005 the remainder is <c>Expected: 0, Actual: -0.01</c>.</para>
    /// </summary>
    [Theory]
    [Trait("S157", "GATE")]
    [InlineData("10.004", "0", "0", "SETTLED", "0")]
    [InlineData("10.005", "0", "0", "SETTLED", "0")]
    [InlineData("10.006", "-0.01", "0.01", "PENDING_REVIEW", "0.01")]
    public void Rounding_ThenTheSign(
        string used, string remainder, string owed, string state, string flag)
    {
        var snapshot = Snapshot(earned: 10m, carried: 0m, used: Dec(used), planned: 0m);

        Assert.Equal(Dec(remainder), VacationDebt.Remainder(Termination, snapshot));
        Assert.Equal(Dec(owed), VacationDebt.DaysOwed(Termination, snapshot));
        var crystallized = VacationSettlementService.CrystallizeTermination(snapshot);
        Assert.Equal(state, crystallized.SettlementState);
        Assert.Equal(Dec(flag), crystallized.ForfeitFlagDays);
        Assert.Equal(0m, crystallized.CrystallizedDays);
    }

    /// <summary>
    /// Leaving year: 10 + 1 − 13 = −2, so 2 owed; the 3 planned days do not count.
    /// <para><b>Red conditions (GATE, named mutation).</b> M27, planned days counted:
    /// <c>Expected: -2, Actual: -5</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "GATE")]
    public void LeavingYear_PlannedDaysDoNotCount()
    {
        var snapshot = Snapshot(earned: 10m, carried: 1m, used: 13m, planned: 3m);

        Assert.Equal(-2m, VacationDebt.Remainder(Termination, snapshot));
        Assert.Equal(2m, VacationDebt.DaysOwed(Termination, snapshot));
    }

    /// <summary>
    /// 10 + 2 − 5 = 7 left: no debt.
    /// <para><b>Red conditions (GATE, named mutation).</b> <c>DaysOwed</c> answers the absolute
    /// value of the remainder: <c>Expected: 0, Actual: 7</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "GATE")]
    public void DaysLeft_NothingOwed()
    {
        var snapshot = Snapshot(earned: 10m, carried: 2m, used: 5m, planned: 3m);

        Assert.Equal(7m, VacationDebt.Remainder(Termination, snapshot));
        Assert.Equal(0m, VacationDebt.DaysOwed(Termination, snapshot));
    }

    /// <summary>
    /// Any other kind of row is not judged, even when its figures would give a debt.
    /// <para><b>Red conditions (GATE, named mutation).</b> The trigger is ignored:
    /// <c>Expected: null, Actual: -2</c>. 15706 changes this for a leaver's earlier year.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "GATE")]
    public void YearEndRow_IsNotJudged()
    {
        var snapshot = Snapshot(earned: 10m, carried: 1m, used: 13m, planned: 0m) with
        {
            TerminationDate = new DateOnly(2025, 11, 30),
            DeferredDisposition = true,
        };

        Assert.Null(VacationDebt.Remainder("YEAR_END", snapshot));
        Assert.Equal(0m, VacationDebt.DaysOwed("YEAR_END", snapshot));
    }

    // ═══ TASK-15706: a finished year, on today's numbers ═══

    /// <summary>The one formula (REFINEMENT-15706-r3). Mette: 21.99 earned, 25 taken. Jonas: 22.88 / 25 and
    /// 5.21 / 10. Ali: 10.40 / 15. Days brought in count: 10 + 3 - 15 = 2.
    /// -0.005 is no debt (half to even), -0.006 is 0.01.
    /// <para><b>Red:</b> the signature throws; half away from zero gives 0.01 at -0.005.</para></summary>
    [Theory]
    [InlineData("21.99", "0", "25", "3.01")]
    [InlineData("22.88", "0", "25", "2.12")]
    [InlineData("5.21", "0", "10", "4.79")]
    [InlineData("10.40", "0", "15", "4.60")]
    [InlineData("10", "3", "15", "2")]
    [InlineData("10", "3", "12", "0")]
    [InlineData("25", "0", "25.005", "0")]
    [InlineData("25", "0", "25.006", "0.01")]
    public void FinishedYear_DaysOwed(string earned, string broughtIn, string taken, string owed) =>
        Assert.Equal(Dec(owed), VacationDebt.DaysOwed(Dec(earned), Dec(broughtIn), Dec(taken)));

    /// <summary>Every row of the state table. The decision, when there is one, was made on 21.99 / 0 / 25 (3.01).
    /// A withdrawn claim covers no debt; a given-up debt that is 0 now is no case; a claim at 0 is changed.
    /// <para><b>Red:</b> the signature throws; days compared instead of the three numbers; "given up" covering
    /// any debt.</para></summary>
    [Theory]
    // no debt now
    [InlineData("25", "0", "25", null, null)]
    [InlineData("25", "0", "25", "GIVEN_UP", null)]
    [InlineData("25", "0", "25", "CLAIMED", "CHANGED")]
    [InlineData("25", "0", "25", "WITHDRAWN", "WITHDRAWN")]
    // a debt, no decision
    [InlineData("21.99", "0", "25", null, "WAITING")]
    // a debt on the same three numbers
    [InlineData("21.99", "0", "25", "CLAIMED", "CLAIMED")]
    [InlineData("21.99", "0", "25", "GIVEN_UP", "GIVEN_UP")]
    // any other decision: larger, smaller, the same days on other numbers
    [InlineData("21.99", "0", "24", "GIVEN_UP", "CHANGED")]
    [InlineData("21.99", "0", "26", "CLAIMED", "CHANGED")]
    [InlineData("25", "0", "28.01", "GIVEN_UP", "CHANGED")]
    [InlineData("21.99", "1", "26", "GIVEN_UP", "CHANGED")]
    [InlineData("21.99", "0", "25", "WITHDRAWN", "CHANGED")]
    public void FinishedYear_State(string earned, string broughtIn, string taken, string? outcome, string? state)
    {
        var decision = outcome is null ? null : new VacationDebtDecision(outcome, 21.99m, 0m, 25m);

        Assert.Equal(state, VacationDebt.StateOf(Dec(earned), Dec(broughtIn), Dec(taken), decision));
    }

    private static decimal Dec(string value) =>
        decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
}
