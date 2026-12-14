using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Models;
using static StatsTid.Tests.Unit.Rules.FlexCases;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S150 TASK-15091-T (R-D72 W2e-1, W2e-8, W2e-13; R-D73 item 3 = OQ-W2e-1 (b); ADR-043 D6) - the engine half of a manager's
/// flex-cap exception, pinned from the SPEC (each figure worked by hand in the fact's remark, never read from a run).
///
/// <para>
/// <b>Plain language.</b> A manager may decide that, for one person and one month, the hours above the flex cap stand. The
/// owner ruled that only the <b>month-end</b> cap test honours it: the test of the last stretch on the scheme, when that
/// stretch ends with no exit. A cap test just before someone leaves runs as if there were no exception (leaving is a
/// different rule, ADR-043 provisional item 8), so an exception can never hold back a 1:1 cash payment that the exit would
/// then forfeit. The month says <c>EXCEPTION</c> only where the exception kept hours; within the cap or with no cap it keeps
/// its ordinary state. A request whose pieces disagree about the exception is refused. A request without the member
/// behaves exactly as before. Fixtures are in <see cref="FlexCases"/> (HK OK26, June 2026, 7.40 h on every weekday).
/// </para>
///
/// <para>
/// <b>Kinds.</b> A fact that sets <c>FlexCapException</c> is N (the member does not exist at the stack's base): its red is a
/// named <c>15091-T/L-n</c> mutation at the wave gate, never a revert. The facts that read the pieces without the member
/// (the control rows) are R. Each fact names which cap test of the month the exception reaches.
/// </para>
/// </summary>
public sealed class FlexCapExceptionRuleTests
{
    private const string AboveCapSentence = "The agreement configuration's FlexAboveCapAction must be FORFEIT, PAY_1_1 or none.";
    private const string DisagreeSentence = "Every piece holding a day of the period must carry the same FlexCapException.";

    /// <summary>The case with the exception set to <paramref name="value"/> on every piece.</summary>
    private static FlexCase With(FlexCase c, bool? value) =>
        c with { Pieces = c.Pieces.Select(p => p with { FlexCapException = value }).ToList() };

    private static readonly (string, decimal, decimal, DateOnly)[] NoLines = [];

    private static void AssertIdentity(decimal opening, FlexBalanceResult f) =>
        Assert.Equal(f.NewBalance, opening + f.Delta - (f.CapRemovedHours ?? 0m) - (f.ExitForfeitedHours ?? 0m) + (f.ExitDeficitHours ?? 0m));

    // ===========================================================================================
    // Fact 1a, 1b, 1e: the month-end test (the only one that honours the exception)
    // ===========================================================================================

    /// <summary>
    /// <b>Kind N</b> (W2e-1 item 2 / R-D73 item 3: the MONTH-END test honours the exception). Opening +30.00; 9.40 h on
    /// Monday 1 - Friday 5 June (extra 2.00 a day), delta +10.00, raw balance 40.00, plus cap 37, on the scheme to the end of
    /// the month, no exit. By hand, with the exception on every piece, for both an institution that forfeits and one that pays
    /// 1:1: the test would have removed 3.00, so it removes <b>0</b>; state <c>EXCEPTION</c>; <b>no</b> <c>FLEX_PAYOUT</c>
    /// line, <c>ExcessForPayout</c> 0; closing <b>40.00</b>. Identity: 30 + 10 - 0 - 0 + 0 = 40. (Without the exception:
    /// <c>FORFEITED</c> or <c>PAID_1_1</c>, removed 3.00, closing 37.00.) Red conditions: 15091-T/L-3 (the exception never honoured)
    /// reads removed 3.00 and closing 37.00, with state <c>FORFEITED</c> (null) or <c>PAID_1_1</c> (<c>PAY_1_1</c>); L-11 (hours
    /// removed under the state) reads removed 3.00; L-2 reads state <c>FORFEITED</c> or <c>PAID_1_1</c> as L-3 does. L-1 leaves
    /// these rows unchanged (the exit facts catch it).
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("PAY_1_1")]
    public void MonthEndTest_AboveTheCap_RemovesNothing_StateException_NoCashLine(string? action)
    {
        var core = With(PlusCap("exception-month-end", 37m, action), true).Run();

        Assert.Multiple(
            () => Assert.Equal("EXCEPTION", core.Flex.CapState),
            () => Assert.Equal(0m, core.Flex.CapRemovedHours),
            () => Assert.Equal(10.00m, core.Flex.Delta),
            () => Assert.Equal(40.00m, core.Flex.NewBalance),
            () => Assert.Equal(0m, core.Flex.ExcessForPayout),
            () => Assert.Empty(core.FlexPayouts),
            () => Assert.Empty(core.Flex.Exits),
            () => Assert.Null(core.Flex.ExitForfeitedHours),
            () => Assert.Null(core.Flex.ExitDeficitHours));
        AssertIdentity(30m, core.Flex);
    }

    /// <summary>
    /// <b>Kind N</b> (W2e-8: <c>EXCEPTION</c> names a test where hours were KEPT). The same month with the exception, where the
    /// test would have removed nothing: cap 50 gives <c>WITHIN_CAP</c>; no cap gives <c>NO_CAP_CONFIGURED</c>; removed 0,
    /// closing <b>40.00</b>, no line, in both. An exception that keeps nothing changes nothing. Red conditions:
    /// 15091-T/L-4 (the state <c>EXCEPTION</c> wherever the exception is set) reads <c>EXCEPTION</c> in both rows.
    /// </summary>
    [Theory]
    [InlineData(50, "WITHIN_CAP")]
    [InlineData(null, "NO_CAP_CONFIGURED")]
    public void MonthEndTest_WithNothingToRemove_KeepsItsOrdinaryState(int? cap, string state)
    {
        var core = With(PlusCap("exception-nothing-to-remove", cap), true).Run();

        Assert.Multiple(
            () => Assert.Equal(state, core.Flex.CapState),
            () => Assert.Equal(0m, core.Flex.CapRemovedHours),
            () => Assert.Equal(40.00m, core.Flex.NewBalance),
            () => Assert.Empty(core.FlexPayouts));
    }

    /// <summary>
    /// <b>Kind N</b> (W2e-1 item 2: "the minus-cap breach is still measured"; R-D73 item 2: fact 1f's state is
    /// <c>NO_CAP_CONFIGURED</c>, the fixture carrying no plus cap). Opening -5.00; 5.40 h on 1-5 June (-2.00 a day), delta
    /// -10.00, closing -15.00; minus cap 10, exception on every piece. By hand: breach 15 - 10 = <b>5.00</b>, removed 0,
    /// state <c>NO_CAP_CONFIGURED</c> (nothing would be removed, so today's state stands), closing -15.00, no exit.
    /// Identity: -5 - 10 - 0 - 0 + 0 = -15. Red conditions: 15091-T/L-4 reads <c>EXCEPTION</c> for the state; a core that
    /// skips the breach under an exception reads null.
    /// </summary>
    [Fact]
    public void MinusCapBreach_IsStillMeasured_InAnExceptionMonth()
    {
        var flex = With(MinusCap("exception-minus-cap", 10m), true).Run().Flex;

        Assert.Multiple(
            () => Assert.Equal(5.00m, flex.MinusCapBreachHours),
            () => Assert.Equal("NO_CAP_CONFIGURED", flex.CapState),
            () => Assert.Equal(0m, flex.CapRemovedHours),
            () => Assert.Equal(-15.00m, flex.NewBalance),
            () => Assert.Empty(flex.Exits));
        AssertIdentity(-5m, flex);
    }

    /// <summary>
    /// <b>Kind N</b> (W2e-1 item 2: the breach is still measured; here in a month whose state is <c>EXCEPTION</c>). The
    /// plus-cap fixture (opening +30.00, delta +10.00, balance 40.00, plus cap 37) with a minus cap of 10 and the exception
    /// on every piece. By hand: the exception kept 3.00, so state <c>EXCEPTION</c>, removed 0, closing <b>40.00</b>; the
    /// breach is max(0, -40 - 10) = <b>0, not null</b> (a measured month with nothing over the minus cap reads 0).
    /// Red conditions: 15091-T/L-14 (the breach skipped when the state is <c>EXCEPTION</c>) reads null.
    /// </summary>
    [Fact]
    public void MinusCapBreach_IsZeroNotNull_InAnExceptionMonthThatKeptHours()
    {
        var c = PlusCap("exception-plus-and-minus-cap", 37m);
        var flex = With(c with { Config = Cfg(plus: 37m, minus: 10m) }, true).Run().Flex;

        Assert.Multiple(
            () => Assert.Equal("EXCEPTION", flex.CapState),
            () => Assert.Equal(0m, flex.CapRemovedHours),
            () => Assert.Equal(40.00m, flex.NewBalance),
            () => Assert.Equal(0m, flex.MinusCapBreachHours));
    }

    // ===========================================================================================
    // Fact 1c, 1d: a test just before an exit runs as without an exception
    // ===========================================================================================

    /// <summary>
    /// <b>Kind N</b> (R-D73 item 3: a cap test of a stretch that ends in an exit runs exactly as without an exception).
    /// Opening +50.00, plus cap 37, 7.40 h every weekday (delta 0). Three scenarios, each with the exception on every piece
    /// (six rows); a control row without the exception (member null) exists for four of the six combinations
    /// (<c>left-scheme-9th</c> with either action, <c>left-scheme-last-day</c> and <c>leaver-17th</c> with <c>PAY_1_1</c>), with
    /// the same expected values as its exception row: the stretch ends in an exit, so the test at the exit's day
    /// removes 50 - 37 = <b>13.00</b> and the exit forfeits the 37.00 left; closing <b>0</b>, delta 0, deficit 0.
    /// <list type="bullet">
    /// <item><description><c>left-scheme-9th</c>: on 1-9 June, off from the 10th, off the day after: exit LEFT_SCHEME dated 9 June.</description></item>
    /// <item><description><c>left-scheme-last-day</c>: on all June, off the day after: exit LEFT_SCHEME dated 30 June (the month's last day).</description></item>
    /// <item><description><c>leaver-17th</c>: piece 1-17 June, cutoff 17 June: exit LEAVER dated 17 June.</description></item>
    /// </list>
    /// Forfeit institution: <c>FORFEITED</c>, no line, <c>ExcessForPayout</c> 0. <c>PAY_1_1</c> institution:
    /// <c>PAID_1_1</c>, one <c>FLEX_PAYOUT</c> of 13.00 h at 1.0 dated the exit's day, <c>ExcessForPayout</c> 13.00. The
    /// exit's balance is the one after the test, 37.00. Identity: 50 + 0 - 13 - 37 + 0 = 0. Red conditions:
    /// 15091-T/L-1 (the test before an exit honours the exception, option (a)) turns every exception row to <c>EXCEPTION</c>,
    /// removed 0, forfeited 50.00, no line.
    /// </summary>
    [Theory]
    [InlineData("left-scheme-9th", null, true)]
    [InlineData("left-scheme-9th", "PAY_1_1", true)]
    [InlineData("left-scheme-last-day", null, true)]
    [InlineData("left-scheme-last-day", "PAY_1_1", true)]
    [InlineData("leaver-17th", null, true)]
    [InlineData("leaver-17th", "PAY_1_1", true)]
    [InlineData("left-scheme-9th", null, null)]
    [InlineData("left-scheme-9th", "PAY_1_1", null)]
    [InlineData("left-scheme-last-day", "PAY_1_1", null)]
    [InlineData("leaver-17th", "PAY_1_1", null)]
    public void TestBeforeAnExit_IsUnchangedByTheException(string scenario, string? action, bool? exception)
    {
        var (pieces, dayAfter, cutoff, exitDay, exitKind) = scenario switch
        {
            "left-scheme-9th" => (new List<P> { new(1, 9), new(10, 30, false) }, (bool?)false, (int?)null, 9, "LEFT_SCHEME"),
            "left-scheme-last-day" => (new List<P> { new(1, 30) }, (bool?)false, (int?)null, 30, "LEFT_SCHEME"),
            "leaver-17th" => (new List<P> { new(1, 17) }, (bool?)null, (int?)17, 17, "LEAVER"),
            _ => throw new ArgumentException(scenario),
        };
        var withException = pieces.Select(p => p with { FlexCapException = exception }).ToList();

        var core = Evaluate(50m, withException, dayAfter, cutoff, Hours(), Cfg(plus: 37m, action: action));

        var exit = Assert.Single(core.Flex.Exits);
        Assert.Multiple(
            () => Assert.Equal(action is null ? "FORFEITED" : "PAID_1_1", core.Flex.CapState),
            () => Assert.Equal(13.00m, core.Flex.CapRemovedHours),
            () => Assert.Equal(37.00m, core.Flex.ExitForfeitedHours),
            () => Assert.Equal(0m, core.Flex.ExitDeficitHours),
            () => Assert.Equal(0m, core.Flex.Delta),
            () => Assert.Equal(0m, core.Flex.NewBalance),
            () => Assert.Equal((D(exitDay), exitKind, 37.00m), (exit.Date, exit.Kind, exit.Balance)),
            () => Assert.Equal(action is null ? 0m : 13.00m, core.Flex.ExcessForPayout),
            () => Assert.Equal(
                action is null ? NoLines : new[] { ("FLEX_PAYOUT", 13.00m, 1.0m, D(exitDay)) },
                core.FlexPayouts.Select(l => (l.TimeType, l.Hours, l.Rate, l.Date)).ToArray()));
        AssertIdentity(50m, core.Flex);
    }

    /// <summary>
    /// <b>Kind N</b> (R-D73 item 3: "a month with an exit and a rejoin can hold removed hours from the earlier test and
    /// <c>EXCEPTION</c> from the month-end test"). The <c>TwoPayingTests</c> fixture's month with the exception on every
    /// piece: opening +50.00, plus cap 37; on 1-9, off 10-19, on from 20; 15.40 h (extra 8.00) on 22-26 June, so the second
    /// stretch earns +40.00 from 0. By hand: at the 9th the exit's test is NOT excepted: removes 13.00 (50 - 37), the exit
    /// forfeits 37.00, balance 0. At the month's end the balance is 0 + 40 = 40 and the test is excepted: it would have
    /// removed 3.00, so it removes 0 and says <c>EXCEPTION</c>. Delta +40.00, removed <b>13.00</b>, exit-forfeited 37.00,
    /// closing <b>40.00</b>, one exit (9 June, LEFT_SCHEME, +37.00). Forfeit institution: no line. <c>PAY_1_1</c>: <b>one</b>
    /// line, 13.00 h dated 9 June (none at 30 June), <c>ExcessForPayout</c> 13.00. Identity: 50 + 40 - 13 - 37 + 0 = 40.
    /// (Without the exception, <c>TwoPayingTests</c>: removed 16.00, closing 37.00.) Red conditions: 15091-T/L-2 (the
    /// exception at the exit test only) reads forfeited 50.00 (the exit test is excepted, removing 0) and a total removed of
    /// 3.00, not 0 (the month-end test is then not excepted and removes 3.00 from 40.00); L-3 (never honoured) and
    /// L-11 (hours removed under the state) read removed 16.00 and closing 37.00; L-1 and L-12 fail the exit rows.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("PAY_1_1")]
    public void ExitThenRejoin_PreExitTestRemoves_MonthEndTestSaysException(string? action)
    {
        var pieces = new List<P> { new(1, 9), new(10, 19, false), new(20, 30) }
            .Select(p => p with { FlexCapException = true }).ToList();

        var core = Evaluate(50m, pieces, true, null, Hours((15.40m, Jun22To26)), Cfg(plus: 37m, action: action));

        var exit = Assert.Single(core.Flex.Exits);
        Assert.Multiple(
            () => Assert.Equal("EXCEPTION", core.Flex.CapState),
            () => Assert.Equal(13.00m, core.Flex.CapRemovedHours),
            () => Assert.Equal(37.00m, core.Flex.ExitForfeitedHours),
            () => Assert.Equal(0m, core.Flex.ExitDeficitHours),
            () => Assert.Equal(40.00m, core.Flex.Delta),
            () => Assert.Equal(40.00m, core.Flex.NewBalance),
            () => Assert.Equal((D(9), "LEFT_SCHEME", 37.00m), (exit.Date, exit.Kind, exit.Balance)),
            () => Assert.Equal(action is null ? 0m : 13.00m, core.Flex.ExcessForPayout),
            () => Assert.Equal(
                action is null ? NoLines : new[] { ("FLEX_PAYOUT", 13.00m, 1.0m, D(9)) },
                core.FlexPayouts.Select(l => (l.TimeType, l.Hours, l.Rate, l.Date)).ToArray()));
        AssertIdentity(50m, core.Flex);
    }

    // ===========================================================================================
    // Fact 2: a period whose pieces disagree is refused (W2e-13)
    // ===========================================================================================

    private static List<P> Split(bool? first, bool? second) =>
        [new P(1, 9, FlexCapException: first), new P(10, 30, FlexCapException: second)];

    private static TimelineEvaluation Run(IReadOnlyList<P> pieces) =>
        new RuleRegistry().EvaluateTimeline(
            RequestFor(30m, pieces, true, null, Hours((9.40m, Jun1To5)), Cfg(plus: 37m)));

    /// <summary>
    /// <b>Kind N</b> (W2e-13; R-D73 item 4: the comparison is by meaning, true against not-true). The plus-cap fixture (opening
    /// +30.00, cap 37, balance 40.00) split into two pieces, 1-9 and 10-30 June, both on the scheme. The pieces holding a day
    /// of the period must agree: true on one and null on the other, true and false, and the reverse order, are each
    /// <b>refused</b> with <c>TimelineInputException</c> and the fixed sentence. Red conditions: 15091-T/L-5 (the pieces are
    /// not compared) returns a result for all four rows.
    /// </summary>
    [Theory]
    [InlineData(true, null)]
    [InlineData(true, false)]
    [InlineData(null, true)]
    [InlineData(false, true)]
    public void PiecesThatDisagreeByMeaning_AreRefused(bool? first, bool? second)
    {
        var ex = Assert.Throws<TimelineInputException>(() => Run(Split(first, second)));

        Assert.Equal(DisagreeSentence, ex.Message);
    }

    /// <summary>
    /// <b>Kind N</b> (W2e-13; R-D73 item 4). Pieces that agree by meaning are accepted. By hand: false on one and null on the
    /// other both mean no exception, so the month is today's <c>FORFEITED</c>, removed 3.00, closing <b>37.00</b>; true on
    /// both is the exception: <c>EXCEPTION</c>, removed 0, closing <b>40.00</b>. Red conditions: 15091-T/L-6 (raw values
    /// compared, so false against null differ) refuses the first two rows.
    /// </summary>
    [Theory]
    [InlineData(false, null, "FORFEITED", 3, 37)]
    [InlineData(null, false, "FORFEITED", 3, 37)]
    [InlineData(true, true, "EXCEPTION", 0, 40)]
    public void PiecesThatAgreeByMeaning_AreAccepted(bool? first, bool? second, string state, int removed, int closing)
    {
        var flex = Run(Split(first, second)).Core.Flex;

        Assert.Multiple(
            () => Assert.Equal(state, flex.CapState),
            () => Assert.Equal((decimal)removed, flex.CapRemovedHours),
            () => Assert.Equal((decimal)closing, flex.NewBalance));
    }

    /// <summary>
    /// <b>Kind N</b> (W2e-13: "context pieces are not compared"; W2e-16: no exception on a context piece). A context piece
    /// over Monday 25 - Sunday 31 May 2026 (<c>P(-6, 0)</c>, before the period) never decides the month. By hand: context
    /// without the member then June true is accepted and reads the exception (<c>EXCEPTION</c>, removed 0, closing
    /// <b>40.00</b>); context true then June without the member is accepted and reads no exception (<c>FORFEITED</c>, removed
    /// 3.00, closing <b>37.00</b>). Red conditions: 15091-T/L-7 (context pieces compared too) refuses both rows.
    /// </summary>
    [Theory]
    [InlineData(null, true, "EXCEPTION", 0, 40)]
    [InlineData(true, null, "FORFEITED", 3, 37)]
    public void AContextPiece_IsNotCompared(bool? context, bool? june, string state, int removed, int closing)
    {
        var flex = Run([new P(-6, 0, FlexCapException: context), new P(1, 30, FlexCapException: june)]).Core.Flex;

        Assert.Multiple(
            () => Assert.Equal(state, flex.CapState),
            () => Assert.Equal((decimal)removed, flex.CapRemovedHours),
            () => Assert.Equal((decimal)closing, flex.NewBalance));
    }

    /// <summary>
    /// <b>Kind N</b> (W2e-13: only pieces holding a day of the period are compared). A piece wholly after the period, here
    /// 1-31 July (<c>P(31, 61)</c>), never decides the month. By hand, the plus-cap fixture (balance 40.00, cap 37): June true
    /// with the July piece null is accepted and reads the exception (<c>EXCEPTION</c>, removed 0, closing <b>40.00</b>); June
    /// without the member with the July piece true is accepted and reads no exception (<c>FORFEITED</c>, removed 3.00,
    /// closing <b>37.00</b>). Red conditions: 15091-T/L-13 (the comparison without <c>piece.From &lt;= request.PeriodEnd</c>)
    /// refuses both rows; L-7 (neither half of the filter) also does.
    /// </summary>
    [Theory]
    [InlineData(true, null, "EXCEPTION", 0, 40)]
    [InlineData(null, true, "FORFEITED", 3, 37)]
    public void APieceWhollyAfterThePeriod_IsNotCompared(bool? june, bool? after, string state, int removed, int closing)
    {
        var flex = Run([new P(1, 30, FlexCapException: june), new P(31, 61, FlexCapException: after)]).Core.Flex;

        Assert.Multiple(
            () => Assert.Equal(state, flex.CapState),
            () => Assert.Equal((decimal)removed, flex.CapRemovedHours),
            () => Assert.Equal((decimal)closing, flex.NewBalance));
    }

    // ===========================================================================================
    // Fact 3: a request without the member is today's result
    // ===========================================================================================

    /// <summary>
    /// <b>Kind R</b> (W2e-1 item 4: the marker is unchanged, a request without the member gets exactly today's result). Every
    /// fixture of <see cref="FlexCases.All"/> with no piece naming the member: each case's delta, removed and closing equal its
    /// own hand values (the remarks in <see cref="FlexCases"/>), the exit totals equal them where the fixture has an exit and
    /// are null where it has none (the exit flag is written by hand per fixture; <c>Leaver(0m)</c> is an exit at a balance of
    /// exactly 0 and serves forfeited 0 and deficit 0, not null), the state is never <c>EXCEPTION</c>,
    /// and the evaluation model stays <c>monthly-norm-v1</c>. Red conditions: this passes on the stack's base; a core whose
    /// absence of the member changed any figure fails.
    /// </summary>
    [Fact]
    public void WithoutTheMember_EveryFixtureIsToday_MarkerUnchanged()
    {
        foreach (var c in All())
        {
            var evaluation = new RuleRegistry().EvaluateTimeline(
                RequestFor(c.Opening, c.Pieces, c.DayAfterOn, c.Cutoff, c.Hours, c.Config));
            var f = evaluation.Core.Flex;

            Assert.Equal("monthly-norm-v1", evaluation.EvaluationModel);
            AssertToday(c, f);
        }
    }

    /// <summary>
    /// <b>Kind N</b> for the false row (it names the member) and <b>Kind R</b> for the null row, the absent run being <see cref="WithoutTheMember_EveryFixtureIsToday_MarkerUnchanged"/>'s
    /// (Kind R): the same twenty-five fixtures with <c>FlexCapException</c> null on every piece, and with it false. Null and
    /// false both mean no exception, so each run equals the same fixture's run with the member absent, field by field:
    /// <c>CapState</c>, <c>CapRemovedHours</c>, <c>ExitForfeitedHours</c> and <c>ExitDeficitHours</c> (null stays null, not 0),
    /// <c>MinusCapBreachHours</c>, <c>NewBalance</c>, <c>Delta</c>, and every payout line's date and hours. For
    /// <c>plus-cap-37-forfeit</c> that is removed 3.00 and closing 37.00 (not 0 and 40.00). Red conditions: 15091-T/L-8 (false
    /// read as an exception) reads state <c>EXCEPTION</c>, removed 0 and closing 40.00 in the false form of
    /// <c>plus-cap-37-forfeit</c> and the other month-end cases above their cap. The payout-line comparison is not
    /// mutation-proven: L-8 stops the loop at <c>plus-cap-37-forfeit</c>, which has no line, so no mutation reaches
    /// <c>plus-cap-37-pay-1-1</c> here. <b>The null row (<c>asFalse: false</c>) is Kind R:</b> it builds the same request as the
    /// member-absent run (a null member and an absent one are the same C# value), so it shows only that the engine is
    /// deterministic and no change to the engine can turn it red. Null is pinned by hand in
    /// <see cref="WithoutTheMember_EveryFixtureIsToday_MarkerUnchanged"/> and <see cref="PiecesThatAgreeByMeaning_AreAccepted"/>;
    /// the absent-key request at the route is TASK-15061-T's.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NullOrFalse_IsNoException_EveryFixtureIsToday(bool asFalse)
    {
        var form = asFalse ? "false" : "null";
        foreach (var c in All())
        {
            var absent = c.Run();
            var run = With(c, asFalse ? false : null).Run();
            var (a, r) = (absent.Flex, run.Flex);

            Assert.Multiple(
                () => AssertSame(c, form, "state", a.CapState, r.CapState),
                () => AssertSame(c, form, "removed", a.CapRemovedHours, r.CapRemovedHours),
                () => AssertSame(c, form, "forfeited", a.ExitForfeitedHours, r.ExitForfeitedHours),
                () => AssertSame(c, form, "deficit", a.ExitDeficitHours, r.ExitDeficitHours),
                () => AssertSame(c, form, "breach", a.MinusCapBreachHours, r.MinusCapBreachHours),
                () => AssertSame(c, form, "closing", a.NewBalance, r.NewBalance),
                () => AssertSame(c, form, "delta", a.Delta, r.Delta),
                () => AssertSame(c, form, "lines",
                    string.Join(";", absent.FlexPayouts.Select(l => $"{l.Date:yyyy-MM-dd}:{l.Hours}")),
                    string.Join(";", run.FlexPayouts.Select(l => $"{l.Date:yyyy-MM-dd}:{l.Hours}"))));
        }
    }

    private static void AssertSame<T>(FlexCase c, string form, string field, T absent, T actual) =>
        Assert.True(EqualityComparer<T>.Default.Equals(absent, actual),
            $"{c.Name} ({form}): {field} {actual?.ToString() ?? "null"}, with the member absent {absent?.ToString() ?? "null"}");

    private static void AssertToday(FlexCase c, FlexBalanceResult f) =>
        Assert.Multiple(
            () => Assert.True(f.CapState != "EXCEPTION", $"{c.Name}: state {f.CapState}"),
            () => AssertHand(c, "delta", c.Delta, f.Delta),
            () => AssertHand(c, "removed", c.Removed, f.CapRemovedHours),
            () => AssertHand(c, "forfeited", c.HasExit ? c.Forfeited : null, f.ExitForfeitedHours),
            () => AssertHand(c, "deficit", c.HasExit ? c.Deficit : null, f.ExitDeficitHours),
            () => AssertHand(c, "closing", c.Closing, f.NewBalance));

    private static void AssertHand(FlexCase c, string field, decimal? hand, decimal? actual) =>
        Assert.True(hand == actual, $"{c.Name}: {field} {actual?.ToString() ?? "null"}, hand {hand?.ToString() ?? "null"}");

    // ===========================================================================================
    // Fact 4: the edges
    // ===========================================================================================

    /// <summary>
    /// <b>Kind N</b> (W2e-1 item 2: "<c>OFF_SCHEME</c> ... unchanged"). <c>WhollyOff()</c> (one piece 1-30 June off the
    /// scheme, opening 0) with the exception on its piece: no cap test ran, so <c>OFF_SCHEME</c>, removed 0, closing 0, no
    /// exit, no line. Red conditions: 15091-T/L-9 (a cap state set from the exception before the scheme check) reads
    /// <c>EXCEPTION</c>.
    /// </summary>
    [Fact]
    public void AnOffSchemeExceptionMonth_ReadsOffScheme()
    {
        var core = With(WhollyOff(), true).Run();

        Assert.Multiple(
            () => Assert.Equal("OFF_SCHEME", core.Flex.CapState),
            () => Assert.Equal(0m, core.Flex.CapRemovedHours),
            () => Assert.Equal(0m, core.Flex.NewBalance),
            () => Assert.Empty(core.Flex.Exits),
            () => Assert.Empty(core.FlexPayouts));
    }

    /// <summary>
    /// <b>Kind N</b> (W2e-1 item 2: "<c>CheckFlexSettings</c> still runs"; R-D51's refusal). The plus-cap month above the cap
    /// (balance 40.00, cap 37) with the exception and the unreadable above-cap action <c>PAYOUT</c> is refused with the
    /// same fixed sentence as without the exception. Red conditions: 15091-T/L-10 (the exception returns before the setting
    /// check) returns <c>EXCEPTION</c>.
    /// </summary>
    [Fact]
    public void AnUnreadableFlexSetting_IsStillRefused_InAnExceptionMonth()
    {
        var bad = StatsTid.Tests.Shared.EngineConfigRequests.With(
            Cfg(plus: 37m), nameof(AgreementRuleConfig.FlexAboveCapAction), "PAYOUT");

        var ex = Assert.Throws<AgreementConfigRefusedException>(() =>
            Evaluate(30m, [new P(1, 30, FlexCapException: true)], true, null, Hours((9.40m, Jun1To5)), bad));

        Assert.Equal(AboveCapSentence, ex.Message);
    }
}
