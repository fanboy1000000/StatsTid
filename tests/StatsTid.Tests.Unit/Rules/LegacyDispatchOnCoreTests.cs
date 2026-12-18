using StatsTid.Tests.Shared;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S145 / TASK-14506 — the LEGACY single-period entry points (<c>RuleRegistry.Evaluate</c>, behind
/// <c>POST /api/rules/evaluate</c>) run on the monthly core (R8, R34) — one arithmetic path, not two.
///
/// <para>
/// <b>Plain language.</b> A legacy call hands the engine one period and the hours for it, with no
/// earlier context. The core treats that period as the whole window and judges each of its days: the
/// norm row reports the calendar month's norm of those days (ADR-043 D1, a weekday søgnehelligdag carries
/// none) and overtime answers with no lines. A call for 1–30 September is therefore judged against its
/// 22 weekdays × 7.40 = 162.80 h, not against 37 h.
/// </para>
///
/// <para>
/// R34: every norm id goes through the core, but the three decomposed ids must keep their meaning even
/// when the employee's own config says otherwise. <c>NORM_CHECK_WEEKLY</c> always reports the month norm
/// even on an annual-activity config; <c>NORM_CHECK_ANNUAL</c> always uses days ÷ 365 even on a weekly
/// config; each result keeps its OWN rule id. <c>NORM_CHECK_37H</c> alone follows the config.
/// </para>
///
/// <para>
/// <b>Red conditions</b> (RED by MUTATION, never by reverting): 15073-T/L-3 makes the legacy dispatch pass
/// <c>ForcedNormMode = null</c> for every norm id (R34) and trips both forced-mode facts. The overtime facts
/// assert no line at all (S150).
/// </para>
/// </summary>
public sealed class LegacyDispatchOnCoreTests
{
    private const string Emp = "EMP-LEGACY";

    private static readonly DateOnly Sep1 = new(2026, 9, 1);
    private static readonly DateOnly Sep4 = new(2026, 9, 4);
    private static readonly DateOnly Sep6 = new(2026, 9, 6);
    private static readonly DateOnly Sep7 = new(2026, 9, 7);
    private static readonly DateOnly Sep13 = new(2026, 9, 13);
    private static readonly DateOnly Sep28 = new(2026, 9, 28);
    private static readonly DateOnly Sep30 = new(2026, 9, 30);

    private static EmploymentProfile Profile(string agreement, string? position = null) => new()
    {
        EmployeeId = Emp,
        AgreementCode = agreement,
        OkVersion = "OK26",
        EmploymentCategory = "Standard",
        PartTimeFraction = 1.0m,
        Position = position,
    };

    private static List<TimeEntry> WeekdayHours(
        string agreement, DateOnly from, DateOnly to, decimal perDay, params (DateOnly From, DateOnly To, decimal Hours)[] bands)
    {
        var entries = new List<TimeEntry>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                continue;
            var current = day;
            var hours = bands.Any(b => current >= b.From && current <= b.To)
                ? bands.First(b => current >= b.From && current <= b.To).Hours
                : perDay;
            entries.Add(new TimeEntry
            {
                EmployeeId = Emp,
                Date = day,
                Hours = hours,
                AgreementCode = agreement,
                OkVersion = "OK26",
            });
        }
        return entries;
    }

    /// <summary>
    /// A NON-WEEK-ALIGNED September call (1–30 September 2026, a Tuesday to a Wednesday), full-time HK.
    /// The opening partial week 1–6 September has four employed weekdays: norm 4 × 7.40 = 29.60, 50%
    /// threshold 29.60, 100% threshold 4 × 8.00 = 32.00. Worked 8 h on each of the four = 32.00 h →
    /// excess 2.40, all inside the 50% band → OVERTIME_50 2.40, dated Sunday 6 September (the week's
    /// settlement day), and nothing else — every other week is exactly at its norm. Judged against 37 h
    /// (MU-20) nothing would be paid; dated on the period's first day (MU-21) it would be 1 September.
    ///
    /// <para>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20, S1-3). Kind F (master returns OVERTIME_50 2.40 dated 6 September).
    /// By hand: the weekly arithmetic is gone, so no line; the same call's flex is September's month norm, 22 weekdays
    /// x 7.40 = 162.80 against 22 x 7.40 + 4 x 0.60 = 165.20 worked: +2.40 (the opening week's excess is flex). The
    /// flex route is not driven by this fact; the line assertion is the re-pin. Renamed from
    /// ..._OpeningPartialWeekNorm2960.
    /// </para>
    /// </summary>
    [Fact]
    public void Legacy_Evaluate_OvertimeCalc_NonAlignedSeptember_OpeningPartialWeek_PaysNoOvertime()
    {
        var entries = WeekdayHours("HK", Sep1, Sep30, 7.40m, (Sep1, Sep4, 8.00m));

        var result = new RuleRegistry().Evaluate("OVERTIME_CALC", Profile("HK"), entries, Sep1, Sep30, EngineConfigRequests.ConfigFor(Profile("HK")));

        Assert.True(result.Success);
        Assert.Equal("OVERTIME_CALC", result.RuleId);
        Assert.Empty(result.LineItems); // S150 TASK-15030-T: re-pinned (was one OVERTIME_50 line of 2.40 h dated 6 September)
    }

    /// <summary>
    /// The closing partial week of the same call: the period ends on Wednesday 30 September, so the week
    /// 28 Sep – 4 Oct is settled ON THE PERIOD'S LAST DAY (refinement :268), judged on its three in-period
    /// weekdays only: norm 3 × 7.40 = 22.20, 100% threshold 24.00. Worked 8 h on each = 24.00 h → excess
    /// 1.80 → OVERTIME_50 1.80, dated 30 September. (Together with the opening week: two lines, 6 and 30
    /// September.) RED by MU-21 (dated on the period's first day) and by any change that drops the
    /// closing partial week.
    ///
    /// <para>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20, S1-3). Kind F (master returns OVERTIME_50 2.40 dated 6 September and
    /// 1.80 dated 30 September). By hand: there is no weekly settlement, so neither a line on Sunday 6 September nor
    /// one on the period's last day; the 4.20 h above the norm (4 x 0.60 + 3 x 0.60) are flex. Renamed from
    /// ..._ClosingPartialWeekSettledOnPeriodEnd_Dated30Sep.
    /// </para>
    /// </summary>
    [Fact]
    public void Legacy_Evaluate_OvertimeCalc_NonAlignedSeptember_ClosingPartialWeek_PaysNoOvertime()
    {
        var entries = WeekdayHours("HK", Sep1, Sep30, 7.40m, (Sep1, Sep4, 8.00m), (Sep28, Sep30, 8.00m));

        var result = new RuleRegistry().Evaluate("OVERTIME_CALC", Profile("HK"), entries, Sep1, Sep30, EngineConfigRequests.ConfigFor(Profile("HK")));

        Assert.True(result.Success);
        Assert.Empty(result.LineItems); // S150 TASK-15030-T: re-pinned (was OVERTIME_50 2.40 dated 6 September and 1.80 dated 30 September)
    }

    /// <summary>
    /// R34 — an annual-activity config (AC_RESEARCH) called as <c>NORM_CHECK_WEEKLY</c> is forced to the
    /// month norm and tags the result <c>NORM_CHECK_WEEKLY</c>. One Monday–Sunday week, Monday 7 – Sunday 13
    /// September 2026 (no public holiday), 7.40 h on each weekday: the month norm is 5 × 7.40 = 37.00 and
    /// the actual 37.00. The legacy <c>NORM_CHECK_37H</c> on the same profile alone follows the config: the
    /// annual norm of the 7 days, 1924 × 7 ÷ 365 = 36.898630 (six decimals), under its own id. RED by 15073-T/L-3 (a
    /// null forced mode for every id reports the annual norm for WEEKLY).
    ///
    /// <para>
    /// S150 TASK-15073-T: re-pinned (the multi-week mode and the reported norm period are gone, so the
    /// fact's former "4-week config" is replaced by the config that differs by norm MODEL; the tag and the
    /// forcing are what it still pins). Kind R (the same figures held before TASK-15073; the assertion on the
    /// retired id's answer is removed with the id).
    /// </para>
    /// </summary>
    [Fact]
    public void Legacy_NormCheckWeekly_OnAnnualConfig_ForcesMonthNorm_TagsOwnId()
    {
        var profile = Profile("AC_RESEARCH");
        var entries = WeekdayHours("AC_RESEARCH", Sep7, Sep13, 7.40m);
        var registry = new RuleRegistry();

        var weekly = registry.Evaluate("NORM_CHECK_WEEKLY", profile, entries, Sep7, Sep13, EngineConfigRequests.ConfigFor(profile));
        Assert.True(weekly.Success);
        Assert.Equal("NORM_CHECK_WEEKLY", weekly.RuleId);
        Assert.Equal(37.00m, weekly.NormHoursTotal);
        Assert.Equal(37.00m, weekly.ActualHoursTotal);
        Assert.Equal(5, weekly.LineItems.Count(l => l.TimeType == "NORMAL_HOURS"));

        var legacy = registry.Evaluate("NORM_CHECK_37H", profile, entries, Sep7, Sep13, EngineConfigRequests.ConfigFor(profile));
        Assert.True(legacy.Success);
        Assert.Equal("NORM_CHECK_37H", legacy.RuleId);
        Assert.Equal(36.898630m, Math.Round(legacy.NormHoursTotal!.Value, 6));
        Assert.Equal(37.00m, legacy.ActualHoursTotal);
    }

    /// <summary>
    /// R34, the twin — a WEEKLY config (HK) called as <c>NORM_CHECK_ANNUAL</c> is forced into annual
    /// mode: days ÷ 365 of the annual norm (1924 × 73 ÷ 365 = 384.80 for the 73 days 1 September –
    /// 12 November; 73 = 365 ÷ 5, so the figure is exact), tagged
    /// <c>NORM_CHECK_ANNUAL</c>. The same HK profile under <c>NORM_CHECK_37H</c> stays a month norm: the 53
    /// weekdays of the 73 days (22 in September, 22 in October, 9 on 2–6 and 9–12 November; none is a
    /// søgnehelligdag) × 7.40 = 392.20. RED by 15073-T/L-3.
    /// S150 TASK-15073-T: re-pinned (the assertions on the reported norm period, null for the annual id and 1
    /// for the legacy id, are removed: the engine reports none; the legacy id's month norm 392.20 takes the
    /// place of the second). Kind R (53 weekdays at 7.40 held before TASK-15073 too; it stays to discriminate
    /// the two modes).
    /// </summary>
    [Fact]
    public void Legacy_NormCheckAnnual_OnWeeklyConfig_ForcesAnnualMode_TagsOwnId()
    {
        var profile = Profile("HK");
        var periodStart = Sep1;
        var periodEnd = new DateOnly(2026, 11, 12);
        Assert.Equal(73, periodEnd.DayNumber - periodStart.DayNumber + 1);
        var entries = WeekdayHours("HK", Sep1, Sep4, 7.40m);
        var registry = new RuleRegistry();

        var annual = registry.Evaluate("NORM_CHECK_ANNUAL", profile, entries, periodStart, periodEnd, EngineConfigRequests.ConfigFor(profile));
        Assert.True(annual.Success);
        Assert.Equal("NORM_CHECK_ANNUAL", annual.RuleId);
        Assert.Equal(384.80m, annual.NormHoursTotal);
        Assert.Equal(29.60m, annual.ActualHoursTotal); // the four entries, nothing else

        var legacy = registry.Evaluate("NORM_CHECK_37H", profile, entries, periodStart, periodEnd, EngineConfigRequests.ConfigFor(profile));
        Assert.True(legacy.Success);
        Assert.Equal("NORM_CHECK_37H", legacy.RuleId);
        Assert.Equal(392.20m, legacy.NormHoursTotal);
    }
}
