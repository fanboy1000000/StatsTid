using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Models;
using static StatsTid.Tests.Unit.Rules.FlexCases;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S150 TASK-15031-T (ADR-043 D6; r3.1 S1-7, RQ-j; R-D46) - the caps. Above the institution's own plus cap the hours are
/// forfeited and shown, or paid 1:1 where the institution agreed it (<c>PAY_1_1</c>); with no cap nothing happens and the
/// month says "no flex cap configured". A minus cap is a line shown to a leader, never a deduction. The daily credit cap
/// limits how many worked hours count in one day. The central <c>MaxFlexBalance</c> is not read.
///
/// <para>
/// <b>Plain language.</b> The old rule cut every balance at a central 100 / 120 / 150 h and paid the rest out. The state
/// agreements set no such cap, so now each institution's local profile decides, and a month with no local cap simply
/// closes where the arithmetic puts it. The fixtures and their hand derivations are in <see cref="FlexCases"/> (HK OK26,
/// June 2026, 7.40 h on every weekday unless a fixture says otherwise).
/// </para>
///
/// <para>
/// <b>Kind N</b> unless a fact says otherwise: each reads <c>CapState</c>, <c>CapRemovedHours</c>,
/// <c>MinusCapBreachHours</c>, <c>DailyCapExcessHours</c> or <c>FlexPayouts</c>, members TASK-15031 created, and proves its red
/// by a named mutation at the wave gate, never by reverting. The task-local mutations are named in each fact.
/// </para>
/// </summary>
public sealed class FlexCapTests
{
    private const string AboveCapSentence = "The agreement configuration's FlexAboveCapAction must be FORFEIT, PAY_1_1 or none.";

    // ===========================================================================================
    // The plus cap (fact 7)
    // ===========================================================================================

    /// <summary>
    /// <b>Kind N</b> (S1-7, REF:185; ADR-043 D6). Opening +30.00; 9.40 h on each of Monday 1 - Friday 5 June (extra 2.00), so
    /// delta +10.00 and the raw balance 40.00. By hand:
    /// <list type="bullet">
    /// <item><description>cap 37, action null: <c>FORFEITED</c>, removed 3.00, closing <b>37.00</b>, no line (30 + 10 - 3 - 0 + 0 = 37);</description></item>
    /// <item><description>cap 37, action <c>FORFEIT</c> spelled out: the same;</description></item>
    /// <item><description>no cap: <c>NO_CAP_CONFIGURED</c>, removed 0, closing <b>40.00</b>;</description></item>
    /// <item><description>cap 50: <c>WITHIN_CAP</c>, removed 0, closing 40.00.</description></item>
    /// </list>
    /// Red conditions: 15031-T/L-3 is for the 1:1 fact; a core that clamps at the central 100 or ignores the local cap
    /// fails the first rows (closing 40.00 for a cap of 37).
    /// </summary>
    [Theory]
    [InlineData(37, null, "FORFEITED", 3, 37)]
    [InlineData(37, "FORFEIT", "FORFEITED", 3, 37)]
    [InlineData(null, null, "NO_CAP_CONFIGURED", 0, 40)]
    [InlineData(50, null, "WITHIN_CAP", 0, 40)]
    public void ThePlusCap_ForfeitsAboveIt_ElseSaysWhatHappened(int? cap, string? action, string state, int removed, int closing)
    {
        var flex = PlusCap("plus-cap", cap, action).Run();

        Assert.Multiple(
            () => Assert.Equal(state, flex.Flex.CapState),
            () => Assert.Equal((decimal)removed, flex.Flex.CapRemovedHours),
            () => Assert.Equal(10.00m, flex.Flex.Delta),
            () => Assert.Equal((decimal)closing, flex.Flex.NewBalance),
            () => Assert.Equal(0m, flex.Flex.ExcessForPayout),
            () => Assert.Empty(flex.FlexPayouts),
            () => Assert.Empty(flex.Flex.Exits));
    }

    /// <summary>
    /// <b>Kind N</b> (R-D46 ruling 3; the 1:1 action is <c>PAY_1_1</c>, the state <c>PAID_1_1</c>). The plus-cap fixture with
    /// cap 37 and the action <c>PAY_1_1</c>: raw balance 40.00, removed 3.00 and paid, state <c>PAID_1_1</c>, <b>one</b>
    /// <c>FLEX_PAYOUT</c> line of 3.00 h at rate 1.0 dated Tuesday 30 June (the cap test's day), <c>ExcessForPayout</c>
    /// 3.00, closing <b>37.00</b>. Identity: 30 + 10 - 3 - 0 + 0 = 37. Red conditions: 15031-T/L-3 (the 1:1 branch always
    /// forfeits): the state is <c>FORFEITED</c> and no line is returned.
    /// </summary>
    [Fact]
    public void PlusCapWithPay11_PaysTheExcessAsOneFlexPayoutLine()
    {
        var core = PlusCap("pay-1-1", 37m, "PAY_1_1").Run();

        var line = Assert.Single(core.FlexPayouts);
        Assert.Multiple(
            () => Assert.Equal("PAID_1_1", core.Flex.CapState),
            () => Assert.Equal(3.00m, core.Flex.CapRemovedHours),
            () => Assert.Equal(("FLEX_PAYOUT", 3.00m, 1.0m, D(30)), (line.TimeType, line.Hours, line.Rate, line.Date)),
            () => Assert.Equal(3.00m, core.Flex.ExcessForPayout),
            () => Assert.Equal(37.00m, core.Flex.NewBalance));
    }

    /// <summary>
    /// <b>Kind N</b> (accepted deviation 6 of TASK-15031 and R-D46 ruling 3: <c>FlexPayouts</c>, one line per paying cap test).
    /// Two paying cap tests in one month give two lines, each dated its own test's day. Opening +50.00, cap 37 with
    /// <c>PAY_1_1</c>; on 1-9, off 10-19, on from 20; 15.40 h on 22-26 June (+40.00 from 0). By hand: at the 9th the test
    /// removes 50 - 37 = 13.00 and pays it, then the exit forfeits 37.00; the second stretch reaches 0 + 40 = 40 and the
    /// month-end test removes 3.00 and pays it. Lines: (9 June, 13.00) and (30 June, 3.00), both rate 1.0;
    /// <c>ExcessForPayout</c> 16.00; removed 16.00; closing 37.00. Identity: 50 + 40 - 16 - 37 + 0 = 37. Red conditions:
    /// a core that emits only the month's last line gives one line of 3.00.
    /// </summary>
    [Fact]
    public void TwoPayingCapTests_GiveTwoLines_EachDatedItsOwnDay()
    {
        var core = TwoPayingTests().Run();

        Assert.Multiple(
            () => Assert.Equal(
                new[] { ("FLEX_PAYOUT", 13.00m, 1.0m, D(9)), ("FLEX_PAYOUT", 3.00m, 1.0m, D(30)) },
                core.FlexPayouts.Select(l => (l.TimeType, l.Hours, l.Rate, l.Date)).ToArray()),
            () => Assert.Equal(16.00m, core.Flex.ExcessForPayout),
            () => Assert.Equal(16.00m, core.Flex.CapRemovedHours),
            () => Assert.Equal(37.00m, core.Flex.ExitForfeitedHours),
            () => Assert.Equal("PAID_1_1", core.Flex.CapState),
            () => Assert.Equal(37.00m, core.Flex.NewBalance));
    }

    /// <summary>
    /// <b>Kind N</b> (S1-6, REF:184: settle, cap test, exit, in that order). Opening +50.00; plus cap 37; on 1-9 June, off
    /// from 10, off the day after. By hand: at the 9th the balance is 50 (delta 0); the cap test removes 13.00 and the
    /// balance is 37; the exit then forfeits 37.00 and the balance is 0. Closing <b>0</b>, state <c>FORFEITED</c>; the exit
    /// list is (2026-06-09, LEFT_SCHEME, +37.00), the balance after the cap test. Identity: 50 + 0 - 13 - 37 + 0 = 0. Red
    /// conditions: 15031-T/L-10 (the exit before the cap test): removed 0 and forfeited 50.00.
    /// </summary>
    [Fact]
    public void TheOrder_SettleCapTestExit_RemovedThenForfeited()
    {
        var flex = CapThenExit().Run().Flex;

        var exit = Assert.Single(flex.Exits);
        Assert.Multiple(
            () => Assert.Equal("FORFEITED", flex.CapState),
            () => Assert.Equal(13.00m, flex.CapRemovedHours),
            () => Assert.Equal(37.00m, flex.ExitForfeitedHours),
            () => Assert.Equal((D(9), "LEFT_SCHEME", 37.00m), (exit.Date, exit.Kind, exit.Balance)),
            () => Assert.Equal(0m, flex.NewBalance));
    }

    /// <summary>
    /// <b>Kind N</b> (ADR-043 D12; the cap test reads the configuration in force on its own day, so a cap set differently
    /// on either side of a change acts from its date). HK OK26, June 2026, two pieces on the scheme, opening +40.00, no work
    /// beyond norm, no exit. By hand: pieces 1-14 cap 50 and 15-30 cap 37: the test at 30 June reads 37, removes 3.00,
    /// <c>FORFEITED</c>, closing 37.00; the reverse (1-14 cap 37, 15-30 cap 50): reads 50, removes 0, <c>WITHIN_CAP</c>, closing
    /// 40.00. And the exit's own test: pieces 1-9 on cap 37, 10-19 off, 20-30 on cap 50: at the 9th the test reads 37
    /// and removes 3.00, the exit forfeits 37.00; the second stretch is 0, <c>WITHIN_CAP</c>; removed 3.00, forfeited 37.00,
    /// closing 0 (identity 40 + 0 - 3 - 37 + 0 = 0). Red conditions: 15031-T/L-2 (every cap test reads the first day's
    /// configuration): the first leg closes 40.00 and the second 37.00.
    /// </summary>
    [Fact]
    public void TheCapTestReadsItsOwnDaysConfiguration()
    {
        var cap37 = Cfg(plus: 37m);
        var cap50 = Cfg(plus: 50m);

        var later37 = Evaluate(40m, [new P(1, 14, Config: cap50), new P(15, 30, Config: cap37)], true, null, Hours()).Flex;
        var later50 = Evaluate(40m, [new P(1, 14, Config: cap37), new P(15, 30, Config: cap50)], true, null, Hours()).Flex;
        var exitTest = Evaluate(
            40m, [new P(1, 9, Config: cap37), new P(10, 19, false, cap50), new P(20, 30, Config: cap50)], true, null, Hours()).Flex;

        Assert.Multiple(
            () => Assert.Equal(("FORFEITED", 3.00m, 37.00m), (later37.CapState, later37.CapRemovedHours, later37.NewBalance)),
            () => Assert.Equal(("WITHIN_CAP", 0m, 40.00m), (later50.CapState, later50.CapRemovedHours, later50.NewBalance)),
            () => Assert.Equal(3.00m, exitTest.CapRemovedHours),
            () => Assert.Equal(37.00m, exitTest.ExitForfeitedHours),
            () => Assert.Equal("WITHIN_CAP", exitTest.CapState),
            () => Assert.Equal(0m, exitTest.NewBalance));
    }

    /// <summary>
    /// <b>Kind F</b> (S1-7; RQ-j: the central <c>MaxFlexBalance</c> is not read). The central HK OK26 config, whose
    /// <c>MaxFlexBalance</c> is 100 (the premise, asserted), no local cap; opening +95.00; 9.40 h on 1-5 June (delta
    /// +10.00). Expected: closing <b>105.00</b>, <c>NO_CAP_CONFIGURED</c>, no <c>FLEX_PAYOUT</c> line, <c>ExcessForPayout</c> 0.
    /// Identity: 95 + 10 - 0 - 0 + 0 = 105. Red conditions (F): on the base (<c>a2c5b9a3</c>) the balance clamps at
    /// 100.00 and pays a <c>FLEX_PAYOUT</c> of 5.00 h (<c>FlexBalanceRule.cs</c> clamp), so the closing and the line fail;
    /// the report quotes the run on the base.
    /// </summary>
    [Fact]
    public void TheCentralMaxFlexBalance_IsNotRead_ClosesUnclamped_NoPayout()
    {
        Assert.Equal(100.0m, Central.MaxFlexBalance);

        var core = CentralMaxNotRead().Run();

        Assert.Multiple(
            () => Assert.Equal(105.00m, core.Flex.NewBalance),
            () => Assert.Equal("NO_CAP_CONFIGURED", core.Flex.CapState),
            () => Assert.Equal(0m, core.Flex.ExcessForPayout),
            () => Assert.Empty(core.FlexPayouts));
    }

    // ===========================================================================================
    // The minus cap (fact 9; R-D46 ruling 2)
    // ===========================================================================================

    /// <summary>
    /// <b>Kind N</b> (S1-7; R-D46 ruling 2: the breach is <c>max(0, -balance - minus cap)</c>, read once, at the month-end
    /// cap test of the last stretch; recorded, never deducted; null means not measured). Opening -5.00; 5.40 h instead of 7.40
    /// on Monday 1 - Friday 5 June, so delta -10.00. Closing -15.00 in every row. By hand:
    /// <list type="bullet">
    /// <item><description>minus cap 10: breach 15 - 10 = <b>5.00</b>;</description></item>
    /// <item><description>minus cap 20: within, breach <b>0</b> (not null: the test ran);</description></item>
    /// <item><description>no minus cap: breach <b>null</b>.</description></item>
    /// </list>
    /// The state is <c>NO_CAP_CONFIGURED</c> (no plus cap). Identity: -5 - 10 - 0 - 0 + 0 = -15. Red conditions:
    /// 15031-T/L-4 (a within-cap breach reported null instead of 0) fails the second row; a breach that is deducted gives
    /// a different closing.
    /// </summary>
    [Theory]
    [InlineData(10, 5.00)]
    [InlineData(20, 0.00)]
    [InlineData(null, null)]
    public void TheMinusCapBreach_IsMeasuredAtMonthEnd_ZeroWithin_NullWithoutACap(int? minusCap, double? breach)
    {
        var flex = MinusCap("minus-cap", minusCap).Run().Flex;
        decimal? expectedBreach = breach is { } b ? (decimal)b : null;

        Assert.Multiple(
            () => Assert.Equal(expectedBreach, flex.MinusCapBreachHours),
            () => Assert.Equal(-15.00m, flex.NewBalance),
            () => Assert.Equal("NO_CAP_CONFIGURED", flex.CapState),
            () => Assert.Empty(flex.Exits));
    }

    /// <summary>
    /// <b>Kind N</b> (R-D46 ruling 2: an exit is not a breach). Opening -18.00, minus cap 10; on 1-9 June, off from 10 June,
    /// on the day after. One exit on 9 June, deficit <b>18.00</b>, closing 0, breach <b>null</b> (the month-end test did not
    /// run: the last stretch ended in an exit). Identity: -18 + 0 - 0 - 0 + 18 = 0. Red conditions: a core that records an
    /// exit's negative balance as a breach reads 18 - 10 = 8.00.
    /// </summary>
    [Fact]
    public void AnExit_RecordsItsNegativeBalanceAsDeficit_NeverAsABreach()
    {
        var flex = ExitIsNotABreach().Run().Flex;

        Assert.Multiple(
            () => Assert.Equal(18.00m, flex.ExitDeficitHours),
            () => Assert.Equal(0m, flex.NewBalance),
            () => Assert.Null(flex.MinusCapBreachHours));
    }

    /// <summary>
    /// <b>Kind N</b> (R-D46 ruling 2: read once, not summed). Opening -18.00, minus cap 10; on 1-9, off 10-19, on from 20;
    /// 4.40 h instead of 7.40 on 22-26 June (-3.00 a day), so the last stretch stands at -15.00. Deficit <b>18.00</b> (the
    /// exit on 9 June), breach <b>5.00</b> (15 - 10, at the month-end test only), closing <b>-15.00</b>. Identity: -18 - 15 -
    /// 0 - 0 + 18 = -15. Red conditions: 15031-T/L-11 (the breach measured at every cap test and summed) reads (18 - 10) +
    /// (15 - 10) = 13.00.
    /// </summary>
    [Fact]
    public void TheMinusCapBreach_IsNotSummedAcrossStretches()
    {
        var flex = BreachNotSummed().Run().Flex;

        Assert.Multiple(
            () => Assert.Equal(18.00m, flex.ExitDeficitHours),
            () => Assert.Equal(5.00m, flex.MinusCapBreachHours),
            () => Assert.Equal(-15.00m, flex.NewBalance));
    }

    /// <summary>
    /// <b>Kind N</b> (R-5a-130 item 2; ADR-043 D12: the minus cap of the month-end test is the one in force that day, the last
    /// stretch's last day). The minus-cap fixture (opening -5.00; 5.40 h on 1-5 June; closing -15.00) with two pieces on the
    /// scheme. By hand: minus cap 20 on 1-14 and 10 on 15-30: the test at 30 June reads 10, breach 15 - 10 = <b>5.00</b>;
    /// reversed (10 on 1-14, 20 on 15-30): reads 20, breach max(0, 15 - 20) = <b>0</b>. Closing -15.00 in both. Identity: -5 -
    /// 10 - 0 - 0 + 0 = -15. Red conditions: 15031-T/L-15 (the breach reads the first day's <c>FlexMinusCapHours</c>) gives
    /// 0 and 5.00, the legs inverted.
    /// </summary>
    [Fact]
    public void TheMinusCapReadsItsOwnDaysConfiguration()
    {
        var hours = Hours((5.40m, Jun1To5));
        var later10 = Evaluate(-5m, [new P(1, 14, Config: Cfg(minus: 20m)), new P(15, 30, Config: Cfg(minus: 10m))], true, null, hours).Flex;
        var later20 = Evaluate(-5m, [new P(1, 14, Config: Cfg(minus: 10m)), new P(15, 30, Config: Cfg(minus: 20m))], true, null, hours).Flex;

        Assert.Multiple(
            () => Assert.Equal(5.00m, later10.MinusCapBreachHours),
            () => Assert.Equal(-15.00m, later10.NewBalance),
            () => Assert.Equal(0m, later20.MinusCapBreachHours),
            () => Assert.Equal(-15.00m, later20.NewBalance));
    }

    // ===========================================================================================
    // The daily credit cap (fact 10)
    // ===========================================================================================

    /// <summary>
    /// <b>Kind N</b> (S1-7; r3.1 Assumption 4, the per-day reading provisional). A daily cap of 10.00 and 12.40 h worked on
    /// Monday 8 June. On the scheme: that day counts 10.00, the excess is <b>2.40</b>; the worked hours that count are
    /// 21 x 7.40 + 10.00 = 165.40; delta 165.40 - 162.80 = <b>+2.60</b>; closing +2.60 (opening 0). Off the scheme (off 1-9
    /// June, on from 10): the day counts nothing and adds <b>no excess</b> (0, not null); the on-scheme days (3 + 5 + 5 +
    /// 2 = 15 weekdays x 7.40 = 111.00) add 0, so delta 0 and closing 0. Identity: 0 + 2.60 - 0 - 0 + 0 = 2.60; 0 + 0 - 0
    /// - 0 + 0 = 0. Red conditions: 15031-T/L-5 (the daily cap ignored) gives excess 0 and delta +5.00 on the scheme.
    /// </summary>
    [Fact]
    public void TheDailyCreditCap_CapsAnOnSchemeDay_AndIgnoresAnOffSchemeDay()
    {
        var on = DailyCapOnScheme().Run().Flex;
        var off = DailyCapOffScheme().Run().Flex;

        Assert.Multiple(
            () => Assert.Equal(2.40m, on.DailyCapExcessHours),
            () => Assert.Equal(165.40m, on.WorkedHours),
            () => Assert.Equal(2.60m, on.Delta),
            () => Assert.Equal(2.60m, on.NewBalance),
            () => Assert.Equal(0m, off.DailyCapExcessHours),
            () => Assert.Equal(111.00m, off.WorkedHours),
            () => Assert.Equal(0m, off.Delta),
            () => Assert.Equal(0m, off.NewBalance));
    }

    /// <summary>
    /// <b>Kind N</b> (R-5a-130 item 2; each day reads its own configuration's daily cap). Daily cap 10.00 on 1-14 June and none
    /// on 15-30 June, on the scheme all month. 12.40 h on Monday 8 June (first piece): counts 10.00, excess <b>2.40</b>, delta
    /// +2.60. The same 12.40 h on Monday 22 June (second piece, no cap): counts in full, excess <b>0</b> (not null), delta
    /// +5.00, worked 22 x 7.40 + 5.00 = 167.80. Closing equals delta (opening 0). Red conditions: 15031-T/L-16 (the daily cap
    /// read from the first day's configuration) gives 2.40 on 22 June.
    /// </summary>
    [Fact]
    public void TheDailyCapReadsItsOwnDaysConfiguration()
    {
        var pieces = new[] { new P(1, 14, Config: Cfg(daily: 10m)), new P(15, 30) };
        var early = Evaluate(0m, pieces, true, null, Hours((12.40m, [8]))).Flex;
        var late = Evaluate(0m, pieces, true, null, Hours((12.40m, [22]))).Flex;

        Assert.Multiple(
            () => Assert.Equal(2.40m, early.DailyCapExcessHours),
            () => Assert.Equal(2.60m, early.Delta),
            () => Assert.Equal(0m, late.DailyCapExcessHours),
            () => Assert.Equal(167.80m, late.WorkedHours),
            () => Assert.Equal(5.00m, late.Delta),
            () => Assert.Equal(5.00m, late.NewBalance));
    }

    // ===========================================================================================
    // The four settings are refused by name, at a cap test (accepted deviations 8 of TASK-15031, R-D51)
    // ===========================================================================================

    /// <summary>
    /// <b>Kind N</b> (R-D51: the four setting refusals, each sentence by name). A cap test whose configuration holds a flex
    /// setting the settlement cannot read raises <c>AgreementConfigRefusedException</c> with the fixed, value-free
    /// sentence (the routes answer it 400; <c>MonthlyCoreRouteTests</c> pins the routes). The settings: a settlement period or a cap-test
    /// period other than <c>MONTH</c>; an above-cap action other than <c>FORFEIT</c> or <c>PAY_1_1</c> (so <c>PAYOUT</c>,
    /// which is not in the vocabulary, is refused); a leaving action other than <c>FORFEIT_POSITIVE_RECORD_NEGATIVE</c>.
    /// The sentences are the spec's fixed texts as TASK-15031 declared them. Red conditions: 15031-T/L-13 (the check removed from the cap test): a core without the check
    /// runs and answers.
    /// </summary>
    [Theory]
    [InlineData(nameof(AgreementRuleConfig.FlexSettlementPeriod), "WEEK",
        "The agreement configuration's FlexSettlementPeriod must be MONTH or none.")]
    [InlineData(nameof(AgreementRuleConfig.FlexCapTestPeriod), "YEAR",
        "The agreement configuration's FlexCapTestPeriod must be MONTH or none.")]
    [InlineData(nameof(AgreementRuleConfig.FlexAboveCapAction), "PAYOUT", AboveCapSentence)]
    [InlineData(nameof(AgreementRuleConfig.FlexLeavingAction), "PAY_NEGATIVE",
        "The agreement configuration's FlexLeavingAction must be FORFEIT_POSITIVE_RECORD_NEGATIVE or none.")]
    public void ABadFlexSetting_IsRefusedByName_AtTheCapTest(string setting, string value, string sentence)
    {
        var config = StatsTid.Tests.Shared.EngineConfigRequests.With(Central, setting, value);

        var ex = Assert.Throws<AgreementConfigRefusedException>(() => Evaluate(0m, [new P(1, 30)], null, null, Hours(), config));

        Assert.Equal(sentence, ex.Message);
    }

    /// <summary>
    /// <b>Kind N</b> (the other half of "refused at a cap test"). A bad setting on a month that holds no cap test (wholly
    /// off the scheme, so <c>OFF_SCHEME</c>) is not refused: nothing read it. And each setting's admitted values
    /// (<c>MONTH</c>, <c>FORFEIT</c>, <c>PAY_1_1</c>, <c>FORFEIT_POSITIVE_RECORD_NEGATIVE</c>) are accepted at a cap
    /// test. Red conditions: a core that checks the settings up front refuses the off month; one that rejects an admitted
    /// value throws on the second part.
    /// </summary>
    [Fact]
    public void ASettingIsReadAtACapTest_AdmittedValuesPass_AnOffMonthReadsNothing()
    {
        var bad = StatsTid.Tests.Shared.EngineConfigRequests.With(Central, nameof(AgreementRuleConfig.FlexAboveCapAction), "PAYOUT");
        var off = Evaluate(0m, [new P(1, 30, false)], false, null, Hours(), bad).Flex;

        var admitted = Central;
        foreach (var (name, value) in new[]
                 {
                     (nameof(AgreementRuleConfig.FlexSettlementPeriod), "MONTH"),
                     (nameof(AgreementRuleConfig.FlexCapTestPeriod), "MONTH"),
                     (nameof(AgreementRuleConfig.FlexAboveCapAction), "PAY_1_1"),
                     (nameof(AgreementRuleConfig.FlexLeavingAction), "FORFEIT_POSITIVE_RECORD_NEGATIVE"),
                 })
            admitted = StatsTid.Tests.Shared.EngineConfigRequests.With(admitted, name, value);
        var ran = Evaluate(0m, [new P(1, 30)], null, null, Hours(), admitted).Flex;

        Assert.Multiple(
            () => Assert.Equal("OFF_SCHEME", off.CapState),
            () => Assert.Equal("NO_CAP_CONFIGURED", ran.CapState));
    }

    /// <summary>
    /// <b>Kind N</b> (accepted deviation 8's consequence, R-D51). Every route runs the flex settlement, so a bad flex setting
    /// is refused also on the legacy norm and overtime entry points: <c>RuleRegistry.EvaluateTimeRule</c> for
    /// <c>OVERTIME_CALC</c> and <c>NORM_CHECK_37H</c> throws <c>AgreementConfigRefusedException</c> with the
    /// <c>FlexAboveCapAction</c> sentence (the routes answer 400). Red conditions: a core that settles flex only for
    /// the flex result answers the norm and overtime calls.
    /// </summary>
    [Theory]
    [InlineData("OVERTIME_CALC")]
    [InlineData("NORM_CHECK_37H")]
    public void ABadFlexSetting_IsRefusedOnTheLegacyNormAndOvertimeEntryPointsToo(string ruleId)
    {
        var bad = StatsTid.Tests.Shared.EngineConfigRequests.With(Central, nameof(AgreementRuleConfig.FlexAboveCapAction), "PAYOUT");
        var profile = new EmploymentProfile
        {
            EmployeeId = Emp,
            AgreementCode = "HK",
            OkVersion = "OK26",
            EmploymentCategory = "Standard",
            PartTimeFraction = 1.0m,
        };

        var ex = Assert.Throws<AgreementConfigRefusedException>(
            () => new RuleRegistry().EvaluateTimeRule(ruleId, profile, [], D(1), D(30), bad));

        Assert.Equal(AboveCapSentence, ex.Message);
    }
}
