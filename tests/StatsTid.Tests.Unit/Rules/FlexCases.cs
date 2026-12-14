using StatsTid.RuleEngine.Api.Contracts;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Shared;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S150 TASK-15031-T (ADR-043 D6; r3.1 S1-6 to S1-8) - the fixtures of the stretch-by-stretch flex facts, each with
/// the figures worked out BY HAND from the spec, never from a run of the code. <see cref="FlexStretchIdentityTests"/>,
/// <see cref="SchemeExitTests"/> and <see cref="FlexCapTests"/> all drive the engine through
/// <c>RuleRegistry.EvaluateTimeline</c> with these.
///
/// <para>
/// <b>The base fixture.</b> HK OK26, fraction 1.0, <b>June 2026</b>, period 1-30 June. June opens on Monday 1 June,
/// holds <b>22 weekdays</b> (1-5, 8-12, 15-19, 22-26, 29, 30) and no holiday. An entry of 7.40 h on every weekday, so
/// each weekday adds 0 to flex (the day's norm is 37.0 / 5 = 7.40). No plus cap, no minus cap, no daily cap. A day's
/// hours in a fixture are the day's TOTAL (the spec's "an extra 5.00 h" is written as 7.40 + 5.00 = 12.40).
/// </para>
/// </summary>
internal sealed record FlexCase(
    string Name,
    decimal Opening,
    IReadOnlyList<FlexCases.P> Pieces,
    bool? DayAfterOn,
    int? Cutoff,
    IReadOnlyDictionary<int, decimal> Hours,
    AgreementRuleConfig Config,
    decimal Delta,
    decimal Removed,
    decimal Forfeited,
    decimal Deficit,
    decimal Closing,
    bool HasExit) // written by hand per fixture: the month holds an exit (leaving the scheme or the job, a cutoff). The record's exit totals are null without one and 0 or more with one, a balance of exactly 0 included.
{
    /// <summary>The engine's answer to this fixture through the timeline entry.</summary>
    public TimelineCoreResult Run() => FlexCases.Evaluate(Opening, Pieces, DayAfterOn, Cutoff, Hours, Config);

    public override string ToString() => Name;
}

internal static class FlexCases
{
    public const string Emp = "EMP-15031T";

    /// <summary>A piece over June days [From, To] (day 0 is 31 May), on or off the scheme, with the config it carries.</summary>
    // S150 R-D72 W2e-1: FlexCapException is the manager's exception on the piece (null = absent).
    public sealed record P(int From, int To, bool On = true, AgreementRuleConfig? Config = null, bool? FlexCapException = null);

    public static DateOnly D(int juneDay) => new DateOnly(2026, 6, 1).AddDays(juneDay - 1);

    public static AgreementRuleConfig Central => EngineConfigRequests.Config("HK", "OK26");

    /// <summary>HK OK26 with the local flex settings given (the central config has none of them).</summary>
    public static AgreementRuleConfig Cfg(
        decimal? plus = null, decimal? minus = null, decimal? daily = null, string? action = null)
    {
        var config = Central;
        if (plus is not null) config = EngineConfigRequests.With(config, nameof(AgreementRuleConfig.FlexPlusCapHours), plus);
        if (minus is not null) config = EngineConfigRequests.With(config, nameof(AgreementRuleConfig.FlexMinusCapHours), minus);
        if (daily is not null) config = EngineConfigRequests.With(config, nameof(AgreementRuleConfig.FlexDailyCreditCapHours), daily);
        if (action is not null) config = EngineConfigRequests.With(config, nameof(AgreementRuleConfig.FlexAboveCapAction), action);
        return config;
    }

    /// <summary>7.40 h on each June weekday, with the given days' totals replaced.</summary>
    public static Dictionary<int, decimal> Hours(params (decimal Hours, int[] Days)[] changes)
    {
        var hours = new Dictionary<int, decimal>();
        for (var day = 1; day <= 30; day++)
        {
            if (D(day).DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                hours[day] = 7.40m;
        }

        foreach (var (h, days) in changes)
        {
            foreach (var day in days)
            {
                if (!hours.ContainsKey(day))
                    throw new ArgumentException($"{D(day)} is not a weekday.");
                hours[day] = h;
            }
        }

        return hours;
    }

    public static int[] Days(params int[] days) => days;

    public static readonly int[] Jun1To5 = [1, 2, 3, 4, 5];
    public static readonly int[] Jun22To26 = [22, 23, 24, 25, 26];

    private static EvaluateTimelineRequest Request(
        decimal opening, IReadOnlyList<P> pieces, bool? dayAfterOn, int? cutoff, IReadOnlyDictionary<int, decimal> hours,
        AgreementRuleConfig defaultConfig)
    {
        var entries = new List<TimeEntry>();
        foreach (var piece in pieces)
        {
            for (var day = Math.Max(piece.From, 1); day <= Math.Min(piece.To, 30); day++)
            {
                if (hours.TryGetValue(day, out var h))
                {
                    entries.Add(new TimeEntry
                    {
                        EmployeeId = Emp,
                        Date = D(day),
                        Hours = h,
                        AgreementCode = "HK",
                        OkVersion = "OK26",
                    });
                }
            }
        }

        return new EvaluateTimelineRequest
        {
            EmployeeId = Emp,
            PeriodStart = D(1),
            PeriodEnd = D(30),
            SettlementCutoff = cutoff is { } c ? D(c) : null,
            Pieces = pieces.Select(p => new TimelinePieceRequest
            {
                From = D(p.From),
                To = D(p.To),
                PartTimeFraction = 1.0m,
                AgreementCode = "HK",
                Config = p.Config ?? defaultConfig,
                OnFlexScheme = p.On,
                FlexCapException = p.FlexCapException, // S150 R-D72 W2e-1
            }).ToList(),
            Entries = entries,
            Absences = [],
            PreviousFlexBalance = opening,
            OnFlexSchemeDayAfter = dayAfterOn,
        };
    }

    public static TimelineCoreResult Evaluate(
        decimal opening, IReadOnlyList<P> pieces, bool? dayAfterOn, int? cutoff, IReadOnlyDictionary<int, decimal> hours,
        AgreementRuleConfig? config = null) =>
        new RuleRegistry().EvaluateTimeline(Request(opening, pieces, dayAfterOn, cutoff, hours, config ?? Central)).Core;

    /// <summary>The same request, un-run: for the facts that expect a refusal.</summary>
    public static EvaluateTimelineRequest RequestFor(
        decimal opening, IReadOnlyList<P> pieces, bool? dayAfterOn, int? cutoff, IReadOnlyDictionary<int, decimal> hours,
        AgreementRuleConfig? config = null) =>
        Request(opening, pieces, dayAfterOn, cutoff, hours, config ?? Central);

    private static FlexCase Case(
        string name, decimal opening, P[] pieces, bool? dayAfterOn, Dictionary<int, decimal> hours, AgreementRuleConfig config,
        decimal delta, decimal removed, decimal forfeited, decimal deficit, decimal closing, int? cutoff = null, bool exit = false) =>
        new(name, opening, pieces, dayAfterOn, cutoff, hours, config, delta, removed, forfeited, deficit, closing, exit);

    private static readonly P[] AllOn = [new P(1, 30)];

    // ---- fact 2: intra-month on -> off -> on ----------------------------------------------------
    /// <summary>
    /// Opening +10.00; on 1-9 June, off 10-19, on from 20; 12.40 h on Monday 22 June (extra 5.00). The first stretch
    /// (1-5, 8, 9: 7 weekdays) adds 0; one exit, LEFT_SCHEME dated Tuesday 9 June, forfeits 10.00; the second stretch
    /// (22-26, 29, 30: 7 weekdays) earns +5.00 from 0. Delta +5.00, removed 0, forfeited 10.00, deficit 0, closing +5.00.
    /// </summary>
    public static FlexCase IntraMonthOffOn(AgreementRuleConfig? config = null) => Case(
        config is null ? "intra-month-off-on" : "intra-month-off-on-with-a-plus-cap-of-37", 10m,
        [new P(1, 9), new P(10, 19, false), new P(20, 30)], true, Hours((12.40m, [22])), config ?? Central,
        delta: 5m, removed: 0m, forfeited: 10m, deficit: 0m, closing: 5m, exit: true);

    // ---- fact 3: two exits ----------------------------------------------------------------------
    /// <summary>
    /// Opening +10.00; on 1-9, off 10-14, on 15-24, off 25-30, off the day after; 10.40 h on Tuesday 23 June (extra
    /// 3.00). Exit 1 dated 9 June forfeits 10.00; the second stretch (15-19, 22-24: 8 weekdays) earns +3.00 and its
    /// exit, dated Wednesday 24 June, forfeits 3.00. Delta +3.00, forfeited 13.00, closing 0.
    /// </summary>
    public static FlexCase TwoExits() => Case(
        "two-exits", 10m,
        [new P(1, 9), new P(10, 14, false), new P(15, 24), new P(25, 30, false)], false, Hours((10.40m, [23])), Central,
        delta: 3m, removed: 0m, forfeited: 13m, deficit: 0m, closing: 0m, exit: true);

    // ---- fact 4: a negative balance at the exit -------------------------------------------------
    /// <summary>Opening -8.00; on 1-9, off from 10 to the month's end, off the day after. One exit on 9 June at -8.00: deficit 8.00, closing 0.</summary>
    public static FlexCase NegativeAtExit() => Case(
        "negative-at-exit", -8m,
        [new P(1, 9), new P(10, 30, false)], false, Hours(), Central,
        delta: 0m, removed: 0m, forfeited: 0m, deficit: 8m, closing: 0m, exit: true);

    // ---- fact 5: the leaver ---------------------------------------------------------------------
    /// <summary>
    /// Employed and on the scheme to Wednesday 17 June: one piece 1-17 June, cutoff 17 June (13 weekdays). Opening
    /// +12.00: one LEAVER exit dated 17 June forfeits 12.00, closing 0; opening -6.00: deficit 6.00, closing 0; opening 0: the
    /// exit stands at exactly 0, so forfeited 0 and deficit 0 (served as 0, not null), closing 0.
    /// </summary>
    public static FlexCase Leaver(decimal opening, bool? dayAfterOn = null) => Case(
        $"leaver-opening-{opening}-day-after-{(dayAfterOn?.ToString() ?? "unknown")}", opening,
        [new P(1, 17)], dayAfterOn, Hours(), Central,
        delta: 0m, removed: 0m, forfeited: Math.Max(0m, opening), deficit: Math.Max(0m, -opening), closing: 0m, cutoff: 17, exit: true);

    // ---- fact 6: the month's end ----------------------------------------------------------------
    /// <summary>On the scheme all June, opening +4.00. Day after off: LEFT_SCHEME dated Tuesday 30 June forfeits 4.00, closing 0. Day after on: no exit, closing +4.00.</summary>
    public static FlexCase MonthEnd(bool dayAfterOn) => Case(
        dayAfterOn ? "month-end-day-after-on" : "month-end-day-after-off", 4m,
        AllOn, dayAfterOn, Hours(), Central,
        delta: 0m, removed: 0m, forfeited: dayAfterOn ? 0m : 4m, deficit: 0m, closing: dayAfterOn ? 4m : 0m, exit: !dayAfterOn);

    // ---- fact 7: the plus cap -------------------------------------------------------------------
    /// <summary>
    /// Opening +30.00; 9.40 h on each of Monday 1 - Friday 5 June (extra 2.00), so delta +10.00 and the raw balance 40.00.
    /// Cap 37 (action null): FORFEITED, removed 3.00, closing 37.00. No cap: closing 40.00. Cap 50: WITHIN_CAP, 40.00.
    /// Cap 37 with PAY_1_1: PAID_1_1, removed 3.00, one FLEX_PAYOUT of 3.00 h dated 30 June, closing 37.00.
    /// </summary>
    public static FlexCase PlusCap(string name, decimal? cap, string? action = null) => Case(
        name, 30m,
        AllOn, true, Hours((9.40m, Jun1To5)), Cfg(plus: cap, action: action),
        delta: 10m, removed: cap is { } c && 40m > c ? 40m - c : 0m, forfeited: 0m, deficit: 0m,
        closing: cap is { } c2 && 40m > c2 ? c2 : 40m);

    // ---- fact 8: settle, cap test, exit ---------------------------------------------------------
    /// <summary>Opening +50.00; cap 37; on 1-9, off from 10, off the day after. At the 9th the cap test removes 13.00, then the exit forfeits 37.00; closing 0.</summary>
    public static FlexCase CapThenExit() => Case(
        "cap-then-exit", 50m,
        [new P(1, 9), new P(10, 30, false)], false, Hours(), Cfg(plus: 37m),
        delta: 0m, removed: 13m, forfeited: 37m, deficit: 0m, closing: 0m, exit: true);

    /// <summary>
    /// Two paying cap tests in one month. Opening +50.00; cap 37 with PAY_1_1; on 1-9, off 10-19, on from 20; 15.40 h
    /// (extra 8.00) on each of 22-26 June, so the second stretch earns +40.00 from 0. At the 9th: balance 50, the test
    /// removes 13.00 and pays it (line dated 9 June), the exit forfeits 37.00, balance 0. At the month's end: 0 + 40 = 40,
    /// the test removes 3.00 and pays it (line dated 30 June), closing 37.00. Delta +40.00, removed 16.00, forfeited
    /// 37.00, deficit 0. Identity: 50 + 40 - 16 - 37 + 0 = 37.
    /// </summary>
    public static FlexCase TwoPayingTests() => Case(
        "two-paying-cap-tests", 50m,
        [new P(1, 9), new P(10, 19, false), new P(20, 30)], true, Hours((15.40m, Jun22To26)), Cfg(plus: 37m, action: "PAY_1_1"),
        delta: 40m, removed: 16m, forfeited: 37m, deficit: 0m, closing: 37m, exit: true);

    // ---- fact 9: the minus cap ------------------------------------------------------------------
    /// <summary>Opening -5.00; 5.40 h on Monday 1 - Friday 5 June (-2.00 a day), delta -10.00; closing -15.00, never deducted.</summary>
    public static FlexCase MinusCap(string name, decimal? minus) => Case(
        name, -5m,
        AllOn, true, Hours((5.40m, Jun1To5)), Cfg(minus: minus),
        delta: -10m, removed: 0m, forfeited: 0m, deficit: 0m, closing: -15m);

    /// <summary>Opening -18.00, minus cap 10; on 1-9, off from 10 to the end, on the day after. The exit on 9 June records a deficit of 18.00 (not a breach); closing 0.</summary>
    public static FlexCase ExitIsNotABreach() => Case(
        "exit-is-not-a-breach", -18m,
        [new P(1, 9), new P(10, 30, false)], true, Hours(), Cfg(minus: 10m),
        delta: 0m, removed: 0m, forfeited: 0m, deficit: 18m, closing: 0m, exit: true);

    /// <summary>
    /// Opening -18.00, minus cap 10; on 1-9, off 10-19, on from 20; 4.40 h (-3.00 a day) on 22-26 June, so the last
    /// stretch stands at -15.00. Deficit 18.00 (exit 9 June), breach 5.00, closing -15.00.
    /// </summary>
    public static FlexCase BreachNotSummed() => Case(
        "breach-not-summed", -18m,
        [new P(1, 9), new P(10, 19, false), new P(20, 30)], true, Hours((4.40m, Jun22To26)), Cfg(minus: 10m),
        delta: -15m, removed: 0m, forfeited: 0m, deficit: 18m, closing: -15m, exit: true);

    // ---- fact 10: the daily credit cap ----------------------------------------------------------
    /// <summary>Daily cap 10.00; 12.40 h on Monday 8 June. On the scheme the day counts 10.00 (excess 2.40): delta +2.60, closing +2.60.</summary>
    public static FlexCase DailyCapOnScheme() => Case(
        "daily-cap-on-scheme", 0m,
        AllOn, true, Hours((12.40m, [8])), Cfg(daily: 10m),
        delta: 2.60m, removed: 0m, forfeited: 0m, deficit: 0m, closing: 2.60m);

    /// <summary>The same day, but off the scheme 1-9 June: it counts nothing and adds no excess; the on-scheme days add 0; closing 0.</summary>
    public static FlexCase DailyCapOffScheme() => Case(
        "daily-cap-off-scheme", 0m,
        [new P(1, 9, false), new P(10, 30)], true, Hours((12.40m, [8])), Cfg(daily: 10m),
        delta: 0m, removed: 0m, forfeited: 0m, deficit: 0m, closing: 0m);

    // ---- fact 11: there is no central cap ----------------------------------------------------
    /// <summary>The central HK OK26 config (it once carried a cap of 100; none exists since S150 TASK-15041), no local cap; opening +95.00, delta +10.00: closing 105.00, no line.</summary>
    public static FlexCase CentralMaxNotRead() => Case(
        "central-max-not-read", 95m,
        AllOn, true, Hours((9.40m, Jun1To5)), Central,
        delta: 10m, removed: 0m, forfeited: 0m, deficit: 0m, closing: 105m);

    // ---- fact 12: a month wholly off the scheme -------------------------------------------------
    /// <summary>One piece 1-30 June off the scheme; the day after off; opening 0: OFF_SCHEME, no cap test, no exit, closing 0.</summary>
    public static FlexCase WhollyOff() => Case(
        "wholly-off", 0m,
        [new P(1, 30, false)], false, Hours(), Central,
        delta: 0m, removed: 0m, forfeited: 0m, deficit: 0m, closing: 0m);

    /// <summary>Every closing-and-identity fixture above; one theory runs them all (AC-2.4).</summary>
    public static IReadOnlyList<FlexCase> All() =>
    [
        IntraMonthOffOn(),
        IntraMonthOffOn(Cfg(plus: 37m)),
        TwoExits(),
        NegativeAtExit(),
        Leaver(12m),
        Leaver(-6m),
        Leaver(0m),
        Leaver(12m, dayAfterOn: false),
        MonthEnd(false),
        MonthEnd(true),
        PlusCap("plus-cap-37-forfeit", 37m),
        PlusCap("no-plus-cap", null),
        PlusCap("plus-cap-50-within", 50m),
        PlusCap("plus-cap-37-pay-1-1", 37m, "PAY_1_1"),
        CapThenExit(),
        TwoPayingTests(),
        MinusCap("minus-cap-10-breach", 10m),
        MinusCap("minus-cap-20-within", 20m),
        MinusCap("no-minus-cap", null),
        ExitIsNotABreach(),
        BreachNotSummed(),
        DailyCapOnScheme(),
        DailyCapOffScheme(),
        CentralMaxNotRead(),
        WhollyOff(),
    ];
}
