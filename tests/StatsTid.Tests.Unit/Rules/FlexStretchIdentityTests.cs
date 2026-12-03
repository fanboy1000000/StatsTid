using StatsTid.Tests.Shared;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S150 TASK-15031-T (AC-2.4; r3.1 "The record" and REF:295) - the flex identity holds on every fixture.
///
/// <para>
/// <b>Plain language.</b> However a month's flex is settled (cut at a cap, closed by a leaver's or a scheme-leaver's
/// exit, a deficit recorded, or left alone), one sum must tie the opening balance to the closing one:
/// <c>closing = opening + delta - cap-removed - exit-forfeited + exit-deficit</c>. If a fixture's figures do not
/// satisfy it, the product is wrong, never the sum. This theory runs the sum on every fixture of the stretch facts
/// (<see cref="FlexCases.All"/>: the intra-month exit, two exits, a negative balance at the exit, the leaver, the
/// month's end, the cap outcomes, the minus cap, the daily cap, a month wholly off), and also checks each fixture's
/// hand-worked terms and closing, so a result that satisfies the sum by moving two terms the wrong way still fails.
/// </para>
///
/// <para>
/// <b>Kind N</b> (the facts read <c>CapRemovedHours</c>, <c>ExitForfeitedHours</c> and <c>ExitDeficitHours</c>, members
/// TASK-15031 created); each proves its red by a named mutation at the wave gate, never by reverting. <b>M-23</b> (the
/// exit-deficit term's sign flipped, <c>balance = balance - exitForfeited - exitDeficit</c>): the negative-exit fixture
/// closes -16.00 instead of 0 and the identity fails there (and on the leaver of -6.00, the exit-is-not-a-breach and
/// the breach-not-summed fixtures). <b>15031-T/L-1</b> (the forfeited sum not accumulated): the identity fails on every
/// fixture with a positive exit.
/// </para>
/// </summary>
public sealed class FlexStretchIdentityTests
{
    public static TheoryData<string> CaseNames()
    {
        var data = new TheoryData<string>();
        foreach (var c in FlexCases.All())
            data.Add(c.Name);
        return data;
    }

    /// <summary>
    /// <b>Kind N</b> (AC-2.4, the engine half; REF:295; the class and fact names are contract). For each fixture the
    /// result's own terms satisfy <c>closing = opening + delta - removed - exit-forfeited + exit-deficit</c> (a null
    /// term read as 0), and the terms and the closing equal the fixture's hand-worked figures. The hand derivations
    /// are in <see cref="FlexCases"/> (e.g. the intra-month fixture: 10.00 + 5.00 - 0 - 10.00 + 0 = 5.00; the negative
    /// exit: -8.00 + 0 - 0 - 0 + 8.00 = 0; the cap then exit: 50 + 0 - 13 - 37 + 0 = 0; the not-summed breach:
    /// -18 - 15 - 0 - 0 + 18 = -15). Red conditions: M-23 (the negative-exit fixture closes -16.00, the identity fails
    /// there); 15031-T/L-1 (the forfeited sum left at 0).
    /// </summary>
    [Theory]
    [MemberData(nameof(CaseNames))]
    public void TheIdentityHoldsOnEveryFixture(string name)
    {
        var c = FlexCases.All().Single(x => x.Name == name);

        var flex = c.Run().Flex;

        var removed = flex.CapRemovedHours ?? 0m;
        var forfeited = flex.ExitForfeitedHours ?? 0m;
        var deficit = flex.ExitDeficitHours ?? 0m;
        Assert.Multiple(
            () => Assert.Equal(c.Opening, flex.PreviousBalance),
            () => Assert.Equal(c.Opening + flex.Delta - removed - forfeited + deficit, flex.NewBalance),
            () => Assert.Equal(c.Delta, flex.Delta),
            () => Assert.Equal(c.Removed, removed),
            () => Assert.Equal(c.Forfeited, forfeited),
            () => Assert.Equal(c.Deficit, deficit),
            () => Assert.Equal(c.Closing, flex.NewBalance));
    }

    /// <summary>
    /// <b>Fixture self-check, not kind N</b> (no product mutation can turn it red; R-5a-130 item 3). Every fixture's hand-worked figures satisfy the identity themselves, so a failure
    /// of the theory above is the product's, never a slip in a fixture. The arithmetic of the spec's sum on the
    /// fixture table, with no engine call.
    /// </summary>
    [Fact]
    public void TheFixturesFiguresSatisfyTheSumThemselves()
    {
        foreach (var c in FlexCases.All())
            Assert.Equal(c.Closing, c.Opening + c.Delta - c.Removed - c.Forfeited + c.Deficit);
    }
}
