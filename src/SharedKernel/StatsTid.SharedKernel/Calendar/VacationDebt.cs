using StatsTid.SharedKernel.Models;

namespace StatsTid.SharedKernel.Calendar;

/// <summary>
/// The one rule for a vacation debt: whether a settled person took more vacation than they had, and by how
/// many days.
///
/// <para>
/// <b>Why.</b> The settlement stores the size of a debt in <c>forfeit_days</c>, the column that otherwise
/// holds days left and waiting for a decision. A reader that does not ask this rule shows a debt as
/// vacation left (QUAL-369).
/// </para>
///
/// <para>
/// <b>The rule.</b> The leaving year (<c>TERMINATION</c>): earned + carried in − used. Planned days do not
/// count: a day planned after the last day of employment cannot be taken. Any other kind of row is not
/// judged. The figure is rounded to two decimals, half to even, before anyone looks at its sign, so −0.005
/// is no debt and −0.006 is 0.01 owed. PostgreSQL rounds a half the other way: never repeat this in SQL.
/// </para>
///
/// <para>
/// <b>A finished vacation year</b> is judged on today's numbers with the same formula, settled or not, and
/// for everybody: <see cref="StateOf"/> says where the case stands.
/// </para>
///
/// <para>
/// <b>Left to the caller:</b> whether the debt still stands. The snapshot never changes, so the answer is
/// the same after a waiver.
/// </para>
///
/// <para>Pure (ADR-002): no I/O, no clock, no ambient state.</para>
/// </summary>
public static class VacationDebt
{
    public const string Waiting = "WAITING";
    public const string Changed = "CHANGED";
    public const string Claimed = "CLAIMED";
    public const string GivenUp = "GIVEN_UP";
    public const string Withdrawn = "WITHDRAWN";

    private const string TerminationTrigger = "TERMINATION";

    /// <summary>
    /// The days left (positive) or owed (negative), two decimals; null when this kind of row is not judged
    /// for a debt.
    /// </summary>
    public static decimal? Remainder(string trigger, VacationSettlementSnapshot s) =>
        string.Equals(trigger, TerminationTrigger, StringComparison.Ordinal)
            ? Remainder(s.Earned, s.CarryoverIn, s.Used)
            : null;

    /// <summary>The days owed as a positive number; 0 when there is no debt.</summary>
    public static decimal DaysOwed(string trigger, VacationSettlementSnapshot s) =>
        Remainder(trigger, s) is { } remainder && remainder < 0m ? -remainder : 0m;

    /// <summary>
    /// The days owed for a finished vacation year, as a positive number; 0 when there is no debt
    /// (TASK-15706). The three numbers are today's, unrounded.
    /// </summary>
    public static decimal DaysOwed(decimal earned, decimal broughtIn, decimal taken) =>
        Math.Max(0m, -Remainder(earned, broughtIn, taken));

    /// <summary>
    /// Where the case of a finished vacation year stands (TASK-15706), from today's numbers and the stored
    /// decision (null when there is none): <c>WAITING</c>, <c>CHANGED</c>, <c>CLAIMED</c>, <c>GIVEN_UP</c>,
    /// <c>WITHDRAWN</c>, or null when there is no case.
    /// </summary>
    public static string? StateOf(decimal earned, decimal broughtIn, decimal taken, VacationDebtDecision? decision)
    {
        var owes = DaysOwed(earned, broughtIn, taken) > 0m;
        if (decision is null)
            return owes ? Waiting : null;

        // Nothing owed: a claim that stands must be withdrawn; days given up need nothing more.
        if (!owes)
            return decision.Outcome switch
            {
                Claimed => Changed,
                Withdrawn => Withdrawn,
                _ => null,
            };

        // The days alone do not tell two debts apart, so all three numbers must be the same. A withdrawn
        // claim covers no debt.
        var sameNumbers = decision.Earned == earned && decision.BroughtIn == broughtIn && decision.Taken == taken;
        return sameNumbers && decision.Outcome != Withdrawn ? decision.Outcome : Changed;
    }

    /// <summary>The one formula, rounded before its sign is read.</summary>
    private static decimal Remainder(decimal earned, decimal broughtIn, decimal taken) =>
        Math.Round(earned + broughtIn - taken, 2, MidpointRounding.ToEven);
}

/// <summary>A stored decision as <see cref="VacationDebt.StateOf"/> sees it: the outcome (<c>CLAIMED</c>,
/// <c>GIVEN_UP</c> or <c>WITHDRAWN</c>) and the three numbers it was made on.</summary>
public sealed record VacationDebtDecision(string Outcome, decimal Earned, decimal BroughtIn, decimal Taken);
