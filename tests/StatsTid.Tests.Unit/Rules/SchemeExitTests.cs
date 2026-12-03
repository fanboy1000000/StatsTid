using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Models;
using static StatsTid.Tests.Unit.Rules.FlexCases;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S150 TASK-15031-T (ADR-043 D6; r3.1 S1-6, S1-8, O-2, R1; REF:297-299, :309) - the exits: a person who leaves, or whom
/// HR takes off the flex scheme, has the balance closed to 0 on the last day on the scheme. A positive balance is
/// forfeited and shown; a negative one is recorded and shown to HR, never deducted. Someone who comes back starts from 0.
///
/// <para>
/// <b>Plain language.</b> Off from the 10th and on again from the 20th means two runs of days on the scheme (stretches).
/// The first ends in an exit on the 9th; the second starts at 0 and the month closes at whatever the second earned.
/// The fixtures and their hand derivations are in <see cref="FlexCases"/> (HK OK26, June 2026, 7.40 h on every
/// weekday unless a fixture says otherwise). The day after the month is the caller's frozen value
/// (<c>OnFlexSchemeDayAfter</c>); absent means "no exit at the month's end".
/// </para>
///
/// <para>
/// <b>Kind N</b> unless a fact says otherwise: every fact reads <c>Exits</c>, <c>ExitForfeitedHours</c>,
/// <c>ExitDeficitHours</c>, <c>CapState</c> or sends <c>OnFlexSchemeDayAfter</c>, which TASK-15031 created; each proves
/// its red by a named mutation at the wave gate, never by reverting the implementation (a compile error is not red).
/// <b>M-24</b> (the month-end cap test applied to the first stretch, so the first stretch gets no exit):
/// <c>IntraMonthOffOn_ClosesPlus5</c> closes 15.00 instead of 5.00. <b>15031-T/L-n</b>: see each fact.
/// </para>
/// </summary>
public sealed class SchemeExitTests
{
    /// <summary>
    /// <b>Kind N</b> (AC-2.6, the engine half; r3.1 REF:297, :193 "Within a month (R1)"; the name is contract). Opening
    /// +10.00; on the scheme 1-9 June, off 10-19, on again from 20 June; 12.40 h on Monday 22 June (extra 5.00). By hand:
    /// the first stretch (1-5, 8, 9: 7 weekdays) adds 0, so the balance at its end is +10.00; one exit, <c>LEFT_SCHEME</c>
    /// dated Tuesday 9 June (the last day on the scheme), forfeits 10.00, balance 0; the second stretch (22-26, 29, 30: 7
    /// weekdays) earns +5.00 from 0; closing <b>+5.00</b>; removed 0, forfeited 10.00, deficit 0, delta +5.00. The exit
    /// list is one entry (2026-06-09, LEFT_SCHEME, +10.00); with no cap the state is <c>NO_CAP_CONFIGURED</c>, with a
    /// plus cap of 37 it is <c>WITHIN_CAP</c> and every figure is the same. Identity: 10.00 + 5.00 - 0 - 10.00 + 0 = 5.00.
    /// Red conditions: <b>M-24</b> (the month-end cap test applied to the first stretch, which then ends with no exit and
    /// the month closes 10 + 5 = 15.00): the closing, the exit list and the forfeited sum fail.
    /// </summary>
    [Fact]
    public void IntraMonthOffOn_ClosesPlus5()
    {
        foreach (var (c, state) in new[] { (IntraMonthOffOn(), "NO_CAP_CONFIGURED"), (IntraMonthOffOn(Cfg(plus: 37m)), "WITHIN_CAP") })
        {
            var flex = c.Run().Flex;

            var exit = Assert.Single(flex.Exits);
            Assert.Multiple(
                () => Assert.Equal((D(9), "LEFT_SCHEME", 10.00m), (exit.Date, exit.Kind, exit.Balance)),
                () => Assert.Equal(10.00m, flex.ExitForfeitedHours),
                () => Assert.Equal(0m, flex.ExitDeficitHours),
                () => Assert.Equal("LEFT_SCHEME", flex.LastExitKind),
                () => Assert.Equal(D(9), flex.LastExitDate),
                () => Assert.Equal(0m, flex.CapRemovedHours),
                () => Assert.Equal(5.00m, flex.Delta),
                () => Assert.Equal(5.00m, flex.NewBalance),
                () => Assert.Equal(state, flex.CapState),
                () => Assert.Null(flex.MinusCapBreachHours),
                () => Assert.Equal(0m, flex.DailyCapExcessHours));
        }
    }

    /// <summary>
    /// <b>Kind N</b> (AC-2.7's engine half; REF:298). Opening +10.00; on 1-9, off 10-14, on 15-24, off 25-30, off the day
    /// after; 10.40 h on Tuesday 23 June (extra 3.00). By hand: exit 1 is dated 9 June, balance +10.00, forfeited
    /// 10.00; the second stretch (15-19, 22-24: 8 weekdays) earns +3.00 and its exit is dated Wednesday 24 June,
    /// forfeited 3.00; closing 0; forfeited 13.00, deficit 0, delta +3.00. The last exit is <c>LEFT_SCHEME</c> on 24
    /// June and the state is that of the last cap test, the one at the 24th: <c>NO_CAP_CONFIGURED</c>. Identity:
    /// 10.00 + 3.00 - 0 - 13.00 + 0 = 0. Red conditions: M-24 (the first stretch gets the month-end test and no exit,
    /// so its 10.00 carries into the second stretch): the exit list has one entry (24 June, +13.00) instead of two;
    /// 15031-T/L-1 (the forfeited sum not accumulated) gives 0 for the sum.
    /// </summary>
    [Fact]
    public void TwoExitsInOneMonth_BothListed_SumsAdded_LastExitOnTheRecord()
    {
        var flex = TwoExits().Run().Flex;

        Assert.Multiple(
            () => Assert.Equal(
                new[] { (D(9), "LEFT_SCHEME", 10.00m), (D(24), "LEFT_SCHEME", 3.00m) },
                flex.Exits.Select(e => (e.Date, e.Kind, e.Balance)).ToArray()),
            () => Assert.Equal(13.00m, flex.ExitForfeitedHours),
            () => Assert.Equal(0m, flex.ExitDeficitHours),
            () => Assert.Equal("LEFT_SCHEME", flex.LastExitKind),
            () => Assert.Equal(D(24), flex.LastExitDate),
            () => Assert.Equal("NO_CAP_CONFIGURED", flex.CapState),
            () => Assert.Equal(3.00m, flex.Delta),
            () => Assert.Equal(0m, flex.NewBalance));
    }

    /// <summary>
    /// <b>Kind N</b> (REF:299; M-23's fixture). Opening -8.00; on 1-9, off from 10 to the month's end, off the day after.
    /// By hand: one exit on 9 June at balance -8.00; the deficit is 8.00, recorded and never deducted; forfeited 0 (a sum
    /// that exists, since there is an exit); closing 0; no minus-cap breach (an exit records its deficit, never a breach,
    /// R-D46). Identity: -8.00 + 0 - 0 - 0 + 8.00 = 0. Red conditions: <b>M-23</b> (the deficit term's sign flipped)
    /// closes -16.00.
    /// </summary>
    [Fact]
    public void NegativeBalanceAtTheExit_IsRecordedAsDeficit_NeverDeducted()
    {
        var flex = NegativeAtExit().Run().Flex;

        var exit = Assert.Single(flex.Exits);
        Assert.Multiple(
            () => Assert.Equal((D(9), "LEFT_SCHEME", -8.00m), (exit.Date, exit.Kind, exit.Balance)),
            () => Assert.Equal(0m, flex.ExitForfeitedHours),
            () => Assert.Equal(8.00m, flex.ExitDeficitHours),
            () => Assert.Equal(0m, flex.NewBalance),
            () => Assert.Null(flex.MinusCapBreachHours));
    }

    /// <summary>
    /// <b>Kind N</b> (S1-8; REF:188, :309). A leaver: employed and on the scheme to Wednesday 17 June, one piece 1-17 June,
    /// <c>SettlementCutoff</c> 17 June (the weekdays to the 17th are 1-5, 8-12 and 15-17, 13 of them, all at norm).
    /// By hand: opening +12.00 gives one exit, <c>LEAVER</c> dated 17 June, forfeited 12.00, closing 0; opening -6.00 gives
    /// a deficit of 6.00 and closing 0; the exit's signed balance is +12.00 and -6.00. With the day after the cutoff also
    /// off the scheme the kind is still <c>LEAVER</c>. Identities: 12 + 0 - 0 - 12 + 0 = 0; -6 + 0 - 0 - 0 + 6 = 0.
    /// Red conditions: 15031-T/L-14 (a core that ignores the cutoff for the exit) gives no exit and closes +12.00 / -6.00 (the stretch
    /// ends on the 17th with no later day, and the day after is not off).
    /// </summary>
    [Theory]
    [InlineData(12, null)]
    [InlineData(12, false)]
    [InlineData(-6, null)]
    public void ALeaver_ClosesToZeroOnTheLastDay_KindLeaver(int opening, bool? dayAfterOn)
    {
        var flex = Leaver(opening, dayAfterOn).Run().Flex;

        var exit = Assert.Single(flex.Exits);
        Assert.Multiple(
            () => Assert.Equal((D(17), "LEAVER", (decimal)opening), (exit.Date, exit.Kind, exit.Balance)),
            () => Assert.Equal("LEAVER", flex.LastExitKind),
            () => Assert.Equal(D(17), flex.LastExitDate),
            () => Assert.Equal(opening > 0 ? (decimal)opening : 0m, flex.ExitForfeitedHours),
            () => Assert.Equal(opening < 0 ? (decimal)-opening : 0m, flex.ExitDeficitHours),
            () => Assert.Equal(0m, flex.NewBalance));
    }

    /// <summary>
    /// <b>Kind N</b> (S1-8; the exit order, the leaver first). A leaver whose last day is also the month's end: one piece
    /// 1-30 June on the scheme, <c>SettlementCutoff</c> 30 June, the day after off the scheme, opening +4.00. Both the
    /// leaver's rule (the last day is the cutoff) and the scheme-leaver's rule (the day after the month is off) apply;
    /// the kind is <c>LEAVER</c>. By hand: forfeited 4.00, closing 0. Identity: 4 + 0 - 0 - 4 + 0 = 0. Red conditions:
    /// 15031-T/L-6 (the exit kinds checked in the other order, <c>LEFT_SCHEME</c> before <c>LEAVER</c>) gives
    /// <c>LEFT_SCHEME</c>.
    /// </summary>
    [Fact]
    public void LeaverAndSchemeLeaverTogether_IsLeaver()
    {
        var flex = Evaluate(4m, [new P(1, 30)], dayAfterOn: false, cutoff: 30, Hours()).Flex;

        var exit = Assert.Single(flex.Exits);
        Assert.Multiple(
            () => Assert.Equal((D(30), "LEAVER", 4.00m), (exit.Date, exit.Kind, exit.Balance)),
            () => Assert.Equal(4.00m, flex.ExitForfeitedHours),
            () => Assert.Equal(0m, flex.NewBalance));
    }

    /// <summary>
    /// <b>Kind N</b> (R-D50, decided: the cutoff is kept; its bound acts on its own). One piece on the scheme 1-30 June,
    /// <c>SettlementCutoff</c> Wednesday 17 June, an extra 9.00 h on Thursday 18 June (16.40 h that day), opening +12.00.
    /// By hand: no day after the cutoff counts, so the evaluated days end on the 17th and the worked hours are 13
    /// weekdays x 7.40 = <b>96.20</b>; delta 0; the stretch ends on the cutoff, so one <c>LEAVER</c> exit dated 17 June
    /// forfeits 12.00 and the month closes <b>0</b>. Without the bound the 18th would count (+9.00) and the stretch would
    /// run to the 30th, past the cutoff: no exit and a closing of 12 + 9 = 21.00. Identity: 12 + 0 - 0 - 12 + 0 = 0.
    /// Red conditions: 15031-T/L-7 (the bound <c>day &gt; cutoff</c> in <c>Timeline.PieceIndexOn</c> removed): evaluated
    /// days run to 30 June, no exit, closing 21.00.
    /// </summary>
    [Fact]
    public void TheCutoffBound_NoDayAfterTheLeaversLastDayCounts()
    {
        var core = Evaluate(12m, [new P(1, 30)], dayAfterOn: true, cutoff: 17, Hours((16.40m, [18])));

        var exit = Assert.Single(core.Flex.Exits);
        Assert.Multiple(
            () => Assert.Equal(D(17), core.FlexDays[^1].Day),
            () => Assert.Equal(96.20m, core.Flex.WorkedHours),
            () => Assert.Equal(0m, core.Flex.Delta),
            () => Assert.Equal((D(17), "LEAVER", 12.00m), (exit.Date, exit.Kind, exit.Balance)),
            () => Assert.Equal(12.00m, core.Flex.ExitForfeitedHours),
            () => Assert.Equal(0m, core.Flex.NewBalance));
    }

    /// <summary>
    /// <b>Kind N</b> (O-2, REF:195; predicate (i) of cycle 2, REF:200). On the scheme all June, opening +4.00, the day after
    /// the month <b>off</b>: one exit, <c>LEFT_SCHEME</c>, dated Tuesday 30 June (the month's last day), forfeited 4.00,
    /// closing 0. So the next month, which opens off the scheme, follows a month that closed at 0: predicate (i), "M's first
    /// day off and P's closing not 0", cannot arise from a consistent history. Identity: 4 + 0 - 0 - 4 + 0 = 0. Red
    /// conditions: a core that does not read the day-after value (15031-T/L-8, the month-end exit dropped)
    /// closes +4.00 with no exit.
    /// </summary>
    [Fact]
    public void Predicate_i_DayAfterOff_ExitsOnLastDay_ClosesZero()
    {
        var flex = MonthEnd(dayAfterOn: false).Run().Flex;

        var exit = Assert.Single(flex.Exits);
        Assert.Multiple(
            () => Assert.Equal((D(30), "LEFT_SCHEME", 4.00m), (exit.Date, exit.Kind, exit.Balance)),
            () => Assert.Equal(4.00m, flex.ExitForfeitedHours),
            () => Assert.Equal(0m, flex.NewBalance));
    }

    /// <summary>
    /// <b>Kind N</b> (predicate (ii), REF:200). The same month with the day after <b>on</b>: no exit, closing +4.00. So a
    /// month that opens on the scheme never follows a last-day <c>LEFT_SCHEME</c> exit: predicate (ii), "M's first day on
    /// and P holding a LEFT_SCHEME exit dated its last day", cannot arise from a consistent history either. The exit
    /// members are null (the record's rule: exit kind, date and both sums are all null or all set). Identity: 4 + 0 - 0 -
    /// 0 + 0 = 4. Red conditions: 15031-T/L-8 reversed (the month-end exit unconditional) exits and closes 0.
    /// </summary>
    [Fact]
    public void Predicate_ii_DayAfterOn_NoExit()
    {
        var flex = MonthEnd(dayAfterOn: true).Run().Flex;

        Assert.Multiple(
            () => Assert.Empty(flex.Exits),
            () => Assert.Null(flex.ExitForfeitedHours),
            () => Assert.Null(flex.ExitDeficitHours),
            () => Assert.Null(flex.LastExitKind),
            () => Assert.Null(flex.LastExitDate),
            () => Assert.Equal(4.00m, flex.NewBalance));
    }

    /// <summary>
    /// <b>Kind N</b> (accepted deviation 1 of TASK-15031, R-D43). An absent day-after value (<c>null</c>) is "no exit at
    /// the period's end", not "off the scheme": the same month, opening +4.00, closes +4.00. By hand: no exit, closing 4.
    /// Red conditions: a core that reads null as off exits and closes 0.
    /// </summary>
    [Fact]
    public void AnAbsentDayAfterValue_IsNoExit()
    {
        var flex = Evaluate(4m, [new P(1, 30)], dayAfterOn: null, cutoff: null, Hours()).Flex;

        Assert.Multiple(
            () => Assert.Empty(flex.Exits),
            () => Assert.Equal(4.00m, flex.NewBalance));
    }

    /// <summary>
    /// <b>Kind N</b> (S1-6, REF:186, :197; r3.1 "Off months"). A month wholly off the scheme: one piece 1-30 June off, the
    /// day after off, opening 0. The state is <c>OFF_SCHEME</c>; no cap test and no exit, so removed 0, the exit members
    /// null, no breach; closing 0 (and an opening that is not 0 would stand, nothing is settled). Identity: 0 + 0 - 0 - 0
    /// + 0 = 0. Red conditions: 15031-T/L-12 (a month with no stretch reported as a cap test, <c>NO_CAP_CONFIGURED</c>).
    /// </summary>
    [Fact]
    public void AMonthWhollyOffTheScheme_IsOffScheme_NoCapTest_NoExit()
    {
        var flex = WhollyOff().Run().Flex;

        Assert.Multiple(
            () => Assert.Equal("OFF_SCHEME", flex.CapState),
            () => Assert.Equal(0m, flex.CapRemovedHours),
            () => Assert.Equal(0m, flex.DailyCapExcessHours),
            () => Assert.Empty(flex.Exits),
            () => Assert.Null(flex.ExitForfeitedHours),
            () => Assert.Null(flex.ExitDeficitHours),
            () => Assert.Null(flex.MinusCapBreachHours),
            () => Assert.Equal(0m, flex.Delta),
            () => Assert.Equal(0m, flex.NewBalance));
    }

    /// <summary>
    /// <b>Kind N</b> (accepted deviation 7 of TASK-15031). An empty month, where no piece covers a day of the period (the
    /// piece lies in the week before it): nothing was evaluated, so membership is not known and no cap state is set
    /// (null, not <c>OFF_SCHEME</c>); the closing equals the opening (7.00), the delta is 0, the exit list is empty, and
    /// the removed hours and the daily excess are null. Red conditions: a result that reports <c>OFF_SCHEME</c> or 0 for
    /// the removed hours.
    /// </summary>
    [Fact]
    public void AnEmptyMonth_HasNoCapState_ClosingEqualsOpening()
    {
        var core = Evaluate(7m, [new P(-6, 0)], dayAfterOn: false, cutoff: null, Hours());

        Assert.Multiple(
            () => Assert.Empty(core.FlexDays),
            () => Assert.Null(core.Flex.CapState),
            () => Assert.Null(core.Flex.CapRemovedHours),
            () => Assert.Null(core.Flex.DailyCapExcessHours),
            () => Assert.Empty(core.Flex.Exits),
            () => Assert.Null(core.Flex.ExitForfeitedHours),
            () => Assert.Equal(0m, core.Flex.Delta),
            () => Assert.Equal(7m, core.Flex.NewBalance));
    }

    /// <summary>
    /// <b>Kind N</b> (accepted deviation 10 of TASK-15031: the exit sums are null when the month has no exit; the removed
    /// hours and the daily excess are 0, not null, whenever a state is set). The central-cap fixture (opening +95.00, no
    /// exit): <c>Exits</c> empty, forfeited, deficit, last kind and last date null; <c>CapRemovedHours</c> and
    /// <c>DailyCapExcessHours</c> exactly 0. Red conditions: a result that sets the exit sums to 0 with no exit, or
    /// leaves the removed hours null.
    /// </summary>
    [Fact]
    public void WithNoExit_TheExitMembersAreNull_ButRemovedAndExcessAreZero()
    {
        var flex = CentralMaxNotRead().Run().Flex;

        Assert.Multiple(
            () => Assert.Empty(flex.Exits),
            () => Assert.Null(flex.ExitForfeitedHours),
            () => Assert.Null(flex.ExitDeficitHours),
            () => Assert.Null(flex.LastExitKind),
            () => Assert.Null(flex.LastExitDate),
            () => Assert.Equal(0m, flex.CapRemovedHours),
            () => Assert.Equal(0m, flex.DailyCapExcessHours));
    }

    /// <summary>
    /// <b>Kind N</b> (accepted deviation 5 of TASK-15031). <c>RuleRegistry.EvaluateFlexBalanceWithPayout</c>, the legacy
    /// single-period call, sends no settlement cutoff: the call is no leaver's, so it never reads as a <c>LEAVER</c>
    /// exit and the balance is not closed to 0. HK OK26, 1-30 June, opening +95.00, 9.40 h on Monday 1 - Friday 5 June
    /// (delta +10.00): closing <b>105.00</b>, no exit, no payout line (no cap is configured). Identity: 95 + 10 - 0 - 0 +
    /// 0 = 105. Red conditions: 15031-T/L-9 (<c>LegacyTimeline</c> sends <c>periodEnd</c> as the cutoff again): a
    /// <c>LEAVER</c> exit dated 30 June forfeits 105.00 and the call closes 0.
    /// </summary>
    [Fact]
    public void TheLegacySingleCall_SendsNoCutoff_NeverReadsAsALeaver()
    {
        var request = RequestFor(95m, [new P(1, 30)], dayAfterOn: null, cutoff: null, Hours((9.40m, Jun1To5)));
        var profile = new EmploymentProfile
        {
            EmployeeId = Emp,
            AgreementCode = "HK",
            OkVersion = "OK26",
            EmploymentCategory = "Standard",
            PartTimeFraction = 1.0m,
        };

        var (flex, payouts, _) = new RuleRegistry().EvaluateFlexBalanceWithPayout(
            profile, request.Entries, [], D(1), D(30), 95m, Central);

        Assert.Multiple(
            () => Assert.True(flex.Success),
            () => Assert.Empty(flex.Exits),
            () => Assert.Null(flex.LastExitKind),
            () => Assert.Equal(10.00m, flex.Delta),
            () => Assert.Equal(105.00m, flex.NewBalance),
            () => Assert.Empty(payouts));
    }
}
