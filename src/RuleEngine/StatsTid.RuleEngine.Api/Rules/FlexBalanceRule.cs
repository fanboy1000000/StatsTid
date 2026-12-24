using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Models;

namespace StatsTid.RuleEngine.Api.Rules;

/// <summary>
/// Flex settlement (ADR-043 D2, D6; refinement r3.1 S1-6 to S1-8): a pay period's flex is settled one
/// stretch on the flex scheme at a time, at each institution's own caps.
///
/// <para>
/// <b>Why.</b> There is no central state flex agreement (PAV 19.5.1), so there is no central cap: the caps
/// and what happens above them are each institution's own, set in its local profile (ADR-043 D6). Above a
/// plus cap the hours are forfeited and shown (V7: PAV 19.5.8, <i>"bortfalder som udgangspunkt"</i>),
/// unless the institution agreed to pay them 1:1; with no plus cap nothing is forfeited and the month says
/// "no flex cap configured". A minus cap is a line a leader is shown when it is crossed, never a deduction
/// (provisional item 11). Someone who leaves, or whom HR takes off the flex scheme, has the balance
/// settled on the last day on it: a positive balance forfeited and shown, a negative one recorded and
/// shown to HR, never deducted (provisional item 8); someone who comes back starts from 0.
/// </para>
///
/// <para><b>The rules encoded (<see cref="Settle"/>):</b></para>
/// <list type="bullet">
///   <item><description><b>Stretches.</b> A stretch is a maximal run of the period's evaluated days on the
///   scheme, in date order: an evaluated day off the scheme ends it; a day no piece covers is not
///   evaluated, so it neither ends nor breaks one. A period with no evaluated day on the scheme has no
///   stretch.</description></item>
///   <item><description><b>The daily credit cap.</b> On a day on the scheme, the hours worked count toward
///   flex at most up to that day's <c>FlexDailyCreditCapHours</c>; the hours above it are the day's
///   excess, summed over the period. A day off the scheme counts nothing and adds no excess. The per-day
///   reading is a provisional default (r3.1 Assumption 4).</description></item>
///   <item><description><b>Exits.</b> A stretch ends in an exit when its last day is the frozen
///   <c>SettlementCutoff</c>, the leaver's last employed day (<c>LEAVER</c>), or when the day after it is
///   off the scheme (<c>LEFT_SCHEME</c>, dated the last day on the scheme): the next evaluated day, or, for
///   a stretch ending on the period's last day, the caller's day-after value. <c>LEAVER</c> wins when both
///   apply. An absent day-after value is no exit at the period's end: there is nothing to exit
///   into.</description></item>
///   <item><description><b>Settle, cap test, exit, in that order</b> (r3.1 S1-6): the stretch's delta is
///   added to the balance it carries in; the cap test runs; at an exit the balance is then closed to 0, a
///   positive one forfeited and a negative one recorded as a deficit, and the next stretch accrues from 0.
///   Every stretch but the last is followed by an evaluated day off the scheme, so only the last can end
///   without an exit; it gets the month-end cap test.</description></item>
///   <item><description><b>The cap test</b> reads the configuration in force on its own day, the stretch's
///   last day. Above <c>FlexPlusCapHours</c> the excess of the whole balance is removed: forfeited
///   (<c>FORFEITED</c>), or, with the above-cap action <c>PAY_1_1</c>, paid as one <c>FLEX_PAYOUT</c> line
///   at rate 1.0 dated that day (<c>PAID_1_1</c>; R-D46 ruling 3). At or below it, <c>WITHIN_CAP</c>; with
///   no plus cap, nothing is removed (<c>NO_CAP_CONFIGURED</c>). So a new or lowered cap acts from its date
///   on the whole balance (a provisional default).</description></item>
///   <item><description><b>A manager's exception</b> (ADR-043 D6; HRP-029) is honoured by the month-end cap
///   test only, when its day carries <see cref="FlexDay.FlexCapException"/>: the test removes nothing.
///   Where it would have removed hours, its state is <c>EXCEPTION</c> and no <c>FLEX_PAYOUT</c> line is
///   written; where it would have removed none, its state is <c>WITHIN_CAP</c> or <c>NO_CAP_CONFIGURED</c>
///   as without one (R-D72 W2e-8). A cap test just before an exit runs exactly as without an exception,
///   so an exception never changes what an exit settles; a month with an exit and a return can therefore
///   hold hours removed by the earlier test and end in <c>EXCEPTION</c> (owner's answer to OQ-W2e-1, (b);
///   R-D73 item 3). The configuration is still checked at every test.</description></item>
///   <item><description><b>The minus cap</b> is measured once, at the month-end cap test, with that day's
///   <c>FlexMinusCapHours</c>: the breach is <c>max(0, −balance − minus cap)</c>, recorded and never
///   deducted. An exit's negative balance is its deficit, never a breach (R-D46 ruling 2).</description></item>
///   <item><description><b>The identity</b> (r3.1 "The record"): closing = opening + delta − removed −
///   exit-forfeited + exit-deficit, where delta is the on-scheme delta with the daily cap applied. Each
///   step moves the balance by exactly one of those terms, so it holds by construction.</description></item>
/// </list>
///
/// <para>
/// There is no central flex cap: it was retired in S150 (ADR-043 D6, RQ-j; TASK-15041), and a
/// <c>FLEX_PAYOUT</c> line exists only as the configured 1:1 cash action. Pure (ADR-002): no I/O, no
/// clock, no ambient state.
/// </para>
/// </summary>
public static class FlexBalanceRule
{
    public const string RuleId = "FLEX_BALANCE";

    /// <summary>The time type of the 1:1 cash line for hours above the plus cap.</summary>
    public const string PayoutTimeType = "FLEX_PAYOUT";

    // The cap state: the outcome of the period's last cap test, or OFF_SCHEME when the period holds no
    // evaluated day on the scheme (no test ran). EXCEPTION is a month-end test that kept hours above the plus
    // cap under a manager's exception (ADR-043 D6; R-D72 W2e-8, R-D73 item 3).
    public const string NoCapConfigured = "NO_CAP_CONFIGURED";
    public const string WithinCap = "WITHIN_CAP";
    public const string Forfeited = "FORFEITED";
    public const string PaidOneToOne = "PAID_1_1";
    public const string CapException = "EXCEPTION";
    public const string OffScheme = "OFF_SCHEME";

    // The exit kinds.
    public const string Leaver = "LEAVER";
    public const string LeftScheme = "LEFT_SCHEME";

    // The flex settings' admitted values (the local profile's CHECKs; PAY_1_1 by R-D46 ruling 3). Null is
    // each setting's default: the calendar month, forfeiture, and the leaving default of provisional item 8.
    public const string MonthPeriod = "MONTH";
    public const string ForfeitAction = "FORFEIT";
    public const string PayOneToOneAction = "PAY_1_1";
    public const string ForfeitPositiveRecordNegative = "FORFEIT_POSITIVE_RECORD_NEGATIVE";

    /// <summary>
    /// Pure: settles a pay period's flex from its evaluated days, stretch by stretch (see the class
    /// remarks). <paramref name="days"/> are the period's evaluated days in date order, each with the
    /// configuration of the piece that holds it; <paramref name="periodEnd"/> is the period's last day,
    /// whose next day <paramref name="onFlexSchemeDayAfter"/> describes (null: not known, so no exit at the
    /// period's end); <paramref name="settlementCutoff"/> is a leaver's last employed day, else null.
    /// Returns the flex result and the 1:1 cash lines, one per paying cap test in date order (empty when
    /// none). With no evaluated day the opening balance stands, and no cap state is set.
    /// </summary>
    /// <exception cref="AgreementConfigRefusedException">A cap test's configuration holds a flex setting
    /// outside its admitted values; the fixed sentence names the setting.</exception>
    public static (FlexBalanceResult Flex, IReadOnlyList<CalculationLineItem> Payouts) Settle(
        string employeeId,
        decimal openingBalance,
        IReadOnlyList<(FlexDay Day, AgreementRuleConfig Config)> days,
        DateOnly periodEnd,
        DateOnly? settlementCutoff,
        bool? onFlexSchemeDayAfter)
    {
        ArgumentNullException.ThrowIfNull(days);

        // The on-scheme sums, with the daily credit cap applied, and the stretches they fall into.
        var worked = 0m;
        var credits = 0m;
        var effectiveNorm = 0m;
        var dailyCapExcess = 0m;
        var stretches = new List<Stretch>();
        Stretch? current = null;
        for (var i = 0; i < days.Count; i++)
        {
            var (day, config) = days[i];
            if (!day.OnFlexScheme)
            {
                current = null;
                continue;
            }

            var (counted, difference) = DayFlex.ForDay(
                worked: day.Worked,
                credits: day.Credits,
                norm: day.Norm,
                reduction: day.Reduction,
                dailyCap: config.FlexDailyCreditCapHours);
            dailyCapExcess += day.Worked - counted;
            worked += counted;
            credits += day.Credits;
            effectiveNorm += day.Norm - day.Reduction;

            if (current is null)
            {
                current = new Stretch();
                stretches.Add(current);
            }
            current.LastIndex = i;
            current.Delta += difference;
        }

        var delta = worked + credits - effectiveNorm;

        if (stretches.Count == 0)
        {
            // No evaluated day: the opening stands, with no state. Evaluated days, none on the scheme:
            // no cap test and no exit, OFF_SCHEME (r3.1 "Off months").
            var offScheme = days.Count > 0;
            return (new FlexBalanceResult
            {
                EmployeeId = employeeId,
                PreviousBalance = openingBalance,
                NewBalance = openingBalance,
                Delta = 0m,
                WorkedHours = 0m,
                AbsenceNormCredits = 0m,
                NormHours = 0m,
                ExcessForPayout = 0m,
                Success = true,
                CapState = offScheme ? OffScheme : null,
                CapRemovedHours = offScheme ? 0m : null,
                DailyCapExcessHours = offScheme ? 0m : null,
            }, []);
        }

        var balance = openingBalance;
        var removed = 0m;
        var forfeited = 0m;
        var deficit = 0m;
        decimal? breach = null;
        string? state = null; // every stretch has one cap test, so the last one sets it
        var exits = new List<FlexExit>();
        var payouts = new List<CalculationLineItem>();

        foreach (var stretch in stretches)
        {
            var (lastDay, config) = (days[stretch.LastIndex].Day.Day, days[stretch.LastIndex].Config);
            var exitKind =
                lastDay == settlementCutoff ? Leaver
                : stretch.LastIndex < days.Count - 1 ? LeftScheme // the next evaluated day is off the scheme
                : lastDay == periodEnd && onFlexSchemeDayAfter == false ? LeftScheme // the day after the period is off
                : null; // the last stretch, with no exit: the month-end cap test

            // Settle: the stretch's delta onto the balance it carries in (the opening, or 0 after an exit).
            balance += stretch.Delta;

            // Cap test, at the configuration in force on its day. Only the month-end test honours a manager's
            // exception; a test before an exit runs as without one (R-D73 item 3).
            var honoursException = exitKind is null && days[stretch.LastIndex].Day.FlexCapException;
            var (testRemoved, testState) = CapTest(balance, config, honoursException);
            balance -= testRemoved;
            removed += testRemoved;
            state = testState;
            if (testState == PaidOneToOne)
            {
                payouts.Add(new CalculationLineItem
                {
                    TimeType = PayoutTimeType,
                    Hours = testRemoved,
                    Rate = 1.0m,
                    Date = lastDay,
                });
            }

            if (exitKind is not null)
            {
                // Exit: the balance closes to 0. A positive balance is forfeited; a negative one is a
                // deficit, recorded and never deducted (provisional item 8).
                var exitForfeited = Math.Max(0m, balance);
                var exitDeficit = Math.Max(0m, -balance);
                exits.Add(new FlexExit { Date = lastDay, Kind = exitKind, Balance = balance });
                forfeited += exitForfeited;
                deficit += exitDeficit;
                balance = balance - exitForfeited + exitDeficit;
            }
            else if (config.FlexMinusCapHours is { } minusCap)
            {
                // The month-end cap test: the minus cap's breach, read once (R-D46 ruling 2).
                breach = Math.Max(0m, -balance - minusCap);
            }
        }

        return (new FlexBalanceResult
        {
            EmployeeId = employeeId,
            PreviousBalance = openingBalance,
            NewBalance = balance,
            Delta = delta,
            WorkedHours = worked,
            AbsenceNormCredits = credits,
            NormHours = effectiveNorm,
            ExcessForPayout = payouts.Sum(line => line.Hours),
            Success = true,
            CapState = state,
            CapRemovedHours = removed,
            Exits = exits,
            ExitForfeitedHours = exits.Count > 0 ? forfeited : null,
            ExitDeficitHours = exits.Count > 0 ? deficit : null,
            LastExitKind = exits.Count > 0 ? exits[^1].Kind : null,
            LastExitDate = exits.Count > 0 ? exits[^1].Date : null,
            MinusCapBreachHours = breach,
            DailyCapExcessHours = dailyCapExcess,
        }, payouts);
    }

    /// <summary>
    /// One cap test on <paramref name="balance"/> under <paramref name="config"/>: the hours removed above the
    /// plus cap and the state it leaves. When <paramref name="honoursException"/> is set, hours above the plus
    /// cap are kept (<c>EXCEPTION</c>); the other states are unchanged.
    /// </summary>
    private static (decimal Removed, string State) CapTest(
        decimal balance, AgreementRuleConfig config, bool honoursException)
    {
        CheckFlexSettings(config);

        if (config.FlexPlusCapHours is not { } plusCap)
            return (0m, NoCapConfigured);
        if (balance <= plusCap)
            return (0m, WithinCap);
        if (honoursException)
            return (0m, CapException);

        return (balance - plusCap, config.FlexAboveCapAction == PayOneToOneAction ? PaidOneToOne : Forfeited);
    }

    /// <summary>
    /// Refuses, by name, a flex setting the settlement cannot read: only the calendar month is a period
    /// (ADR-043 provisional item 19 holds the others for the expert), and each action admits its listed
    /// values. Null is each setting's default.
    /// </summary>
    private static void CheckFlexSettings(AgreementRuleConfig config)
    {
        if (config.FlexSettlementPeriod is not (null or MonthPeriod))
            throw new AgreementConfigRefusedException(
                "The agreement configuration's FlexSettlementPeriod must be MONTH or none.");
        if (config.FlexCapTestPeriod is not (null or MonthPeriod))
            throw new AgreementConfigRefusedException(
                "The agreement configuration's FlexCapTestPeriod must be MONTH or none.");
        if (config.FlexAboveCapAction is not (null or ForfeitAction or PayOneToOneAction))
            throw new AgreementConfigRefusedException(
                "The agreement configuration's FlexAboveCapAction must be FORFEIT, PAY_1_1 or none.");
        if (config.FlexLeavingAction is not (null or ForfeitPositiveRecordNegative))
            throw new AgreementConfigRefusedException(
                "The agreement configuration's FlexLeavingAction must be FORFEIT_POSITIVE_RECORD_NEGATIVE or none.");
    }

    /// <summary>A run of evaluated days on the scheme: the index of its last day, and its delta.</summary>
    private sealed class Stretch
    {
        public int LastIndex { get; set; }

        public decimal Delta { get; set; }
    }
}

/// <summary>
/// A pay period's flex result (<see cref="FlexBalanceRule.Settle"/>). <see cref="NewBalance"/> is the
/// closing payroll records (r3.1 S1-6), and closing = <see cref="PreviousBalance"/> + <see cref="Delta"/> −
/// <see cref="CapRemovedHours"/> − <see cref="ExitForfeitedHours"/> + <see cref="ExitDeficitHours"/>, a
/// null read as 0. The members after <see cref="Success"/> are optional, so a result built without them
/// reads as "not settled".
/// </summary>
public sealed class FlexBalanceResult
{
    public required string EmployeeId { get; init; }

    /// <summary>The opening balance.</summary>
    public required decimal PreviousBalance { get; init; }

    /// <summary>The closing balance: after every cap test and exit; never clamped to a central cap.</summary>
    public required decimal NewBalance { get; init; }

    /// <summary>The on-scheme delta, the daily credit cap applied: <c>WorkedHours + AbsenceNormCredits − NormHours</c>.</summary>
    public required decimal Delta { get; init; }

    /// <summary>The hours worked on the scheme that count toward flex: each day's at most its daily credit cap.</summary>
    public required decimal WorkedHours { get; init; }

    /// <summary>The on-scheme credits: customary days' and paid absences' allocated hours.</summary>
    public required decimal AbsenceNormCredits { get; init; }

    /// <summary>The on-scheme effective norm: the month norm's days minus unpaid leave's allocated hours.</summary>
    public required decimal NormHours { get; init; }

    /// <summary>
    /// The hours paid 1:1 by the configured cash action (<c>PAY_1_1</c>), summed over the period's paying
    /// cap tests: the hours of the <c>FLEX_PAYOUT</c> lines. 0 when none. Never a payout of hours above a
    /// central cap, which no longer exists (retired in S150, TASK-15041).
    /// </summary>
    public required decimal ExcessForPayout { get; init; }

    public required bool Success { get; init; }

    /// <summary>
    /// The outcome of the period's last cap test: <c>NO_CAP_CONFIGURED</c>, <c>WITHIN_CAP</c>,
    /// <c>FORFEITED</c>, <c>PAID_1_1</c> or <c>EXCEPTION</c> (the month-end test kept hours above the plus cap
    /// under a manager's exception; an earlier test before an exit may still have removed some, so
    /// <see cref="CapRemovedHours"/> can be above 0); <c>OFF_SCHEME</c> when the period holds evaluated days
    /// but none on the scheme. Null when no day was evaluated.
    /// </summary>
    public string? CapState { get; init; }

    /// <summary>The hours removed above the plus cap, summed over every cap test. Null when <see cref="CapState"/> is.</summary>
    public decimal? CapRemovedHours { get; init; }

    /// <summary>The period's exits in date order, each with its balance after its cap test, signed. Empty when none.</summary>
    public IReadOnlyList<FlexExit> Exits { get; init; } = [];

    /// <summary>The positive balances the exits closed, summed (≥ 0). Null when the period holds no exit.</summary>
    public decimal? ExitForfeitedHours { get; init; }

    /// <summary>The negative balances the exits closed, as a sum of hours owed (≥ 0), never deducted. Null when the period holds no exit.</summary>
    public decimal? ExitDeficitHours { get; init; }

    /// <summary>The last exit's kind (<c>LEAVER</c> or <c>LEFT_SCHEME</c>). Null when the period holds no exit.</summary>
    public string? LastExitKind { get; init; }

    /// <summary>The last exit's date. Null when the period holds no exit.</summary>
    public DateOnly? LastExitDate { get; init; }

    /// <summary>
    /// How far the balance at the month-end cap test lies below the minus cap: <c>max(0, −balance − minus
    /// cap)</c>, recorded, never deducted. 0 when the test ran and the balance was within the cap; null
    /// when no month-end test ran (the last stretch ended in an exit, or no day was on the scheme) or that
    /// day's configuration sets no minus cap.
    /// </summary>
    public decimal? MinusCapBreachHours { get; init; }

    /// <summary>The hours worked on the scheme above each day's daily credit cap, summed. Null when <see cref="CapState"/> is.</summary>
    public decimal? DailyCapExcessHours { get; init; }
}
