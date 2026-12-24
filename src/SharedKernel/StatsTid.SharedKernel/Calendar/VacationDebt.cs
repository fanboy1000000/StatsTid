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
/// <b>Left to the caller:</b> whether the debt still stands. The snapshot never changes, so the answer is
/// the same after a waiver.
/// </para>
///
/// <para>Pure (ADR-002): no I/O, no clock, no ambient state.</para>
/// </summary>
public static class VacationDebt
{
    private const string TerminationTrigger = "TERMINATION";

    /// <summary>
    /// The days left (positive) or owed (negative), two decimals; null when this kind of row is not judged
    /// for a debt.
    /// </summary>
    public static decimal? Remainder(string trigger, VacationSettlementSnapshot s) =>
        string.Equals(trigger, TerminationTrigger, StringComparison.Ordinal)
            ? Math.Round(s.Earned + s.CarryoverIn - s.Used, 2, MidpointRounding.ToEven)
            : null;

    /// <summary>The days owed as a positive number; 0 when there is no debt.</summary>
    public static decimal DaysOwed(string trigger, VacationSettlementSnapshot s) =>
        Remainder(trigger, s) is { } remainder && remainder < 0m ? -remainder : 0m;
}
