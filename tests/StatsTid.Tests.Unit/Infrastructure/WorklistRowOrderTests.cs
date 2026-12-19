using StatsTid.Infrastructure;

namespace StatsTid.Tests.Unit.Infrastructure;

/// <summary>
/// S150 TASK-15011-T (5a c2, R-5a-72) - the canonical order in which one transaction appends to an employee's settled-year worklist
/// rows: entitlement type by plain (ordinal) character order, then entitlement year ascending.
///
/// <para>
/// <b>In plain language.</b> A Skema save and a customary-day write both add lines to the same employee's worklist rows and share no
/// lock. If each took the rows in its own order they could each hold one row and wait for the other's, and the database would abort
/// one request. One shared order makes that impossible; this is the order. It must not depend on the machine's language settings (so a
/// capital Z sorts before a lowercase a, as character codes do), and the type decides before the year.
/// </para>
///
/// <para>
/// Expected values come from the ruling (type ordinal, then year), not from a run. Kind <b>N</b> (the comparer is a type the sprint
/// creates); each fact names its local mutation. The comparer under test is <c>WorklistRowOrder.SettledYears</c>.
/// </para>
/// </summary>
public sealed class WorklistRowOrderTests
{
    private static readonly IComparer<(string EntitlementType, int EntitlementYear)> Order = WorklistRowOrder.SettledYears;

    /// <summary>
    /// <b>N (Unit).</b> Ordinal, not language-aware: ("Z", 1) sorts before ("a", 1) (the character code of Z is below a's), and the
    /// reverse comparison is positive.
    /// <para><b>Red conditions (mutation <c>15011-T/L-22</c>).</b> The type compared with <c>StringComparison.InvariantCultureIgnoreCase</c>:
    /// "a" then "Z", so <c>Assert.True(Order.Compare(("Z", 1), ("a", 1)) &lt; 0)</c> fails.</para>
    /// </summary>
    [Fact]
    public void TheTypeIsComparedOrdinally_CapitalZBeforeLowercaseA()
    {
        Assert.True(Order.Compare(("Z", 1), ("a", 1)) < 0, "Z (code 90) must sort before a (code 97).");
        Assert.True(Order.Compare(("a", 1), ("Z", 1)) > 0);
    }

    /// <summary>
    /// <b>N (Unit).</b> Type first, then year: (SPECIAL_HOLIDAY, 2025) before (VACATION, 2023) (the type decides although its year is
    /// later), and (VACATION, 2023) before (VACATION, 2024). Equal pairs compare equal. Sorting [(VACATION, 2024), (SPECIAL_HOLIDAY, 2025),
    /// (VACATION, 2023)] gives [(SPECIAL_HOLIDAY, 2025), (VACATION, 2023), (VACATION, 2024)].
    /// <para><b>Red conditions (mutation <c>15011-T/L-23</c>).</b> Year compared before type: (VACATION, 2023) sorts before
    /// (SPECIAL_HOLIDAY, 2025), so the first comparison and the sorted sequence fail.</para>
    /// </summary>
    [Fact]
    public void TheTypeDecidesFirst_ThenTheYear()
    {
        Assert.True(Order.Compare(("SPECIAL_HOLIDAY", 2025), ("VACATION", 2023)) < 0);
        Assert.True(Order.Compare(("VACATION", 2023), ("VACATION", 2024)) < 0);
        Assert.Equal(0, Order.Compare(("VACATION", 2024), ("VACATION", 2024)));

        var sorted = new[] { ("VACATION", 2024), ("SPECIAL_HOLIDAY", 2025), ("VACATION", 2023) }.OrderBy(x => x, Order).ToArray();
        Assert.Equal(new[] { ("SPECIAL_HOLIDAY", 2025), ("VACATION", 2023), ("VACATION", 2024) }, sorted);
    }
}
