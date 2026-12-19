using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Infrastructure;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.Tests.Shared;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Security;
using StatsTid.SharedKernel.Segmentation;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;
using Testcontainers.PostgreSql;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S145 / TASK-14514 — the calculation pins for the payroll core across month boundaries, at PCS level
/// (<see cref="PeriodCalculationService"/>) over an IN-PROCESS REAL Rule Engine, a REAL Postgres and the REAL
/// <see cref="ProjectionHoursReader"/> over seeded projection rows. Twelve facts, WP1..WP12 of the plan's fact key
/// (the class keeps its S145 name; since S150 TASK-15030 and TASK-15070 no week is settled and a month is calculated on its
/// own days). Each fact seeds the previous month APPROVED, a seeding no calculation asks for any more.
///
/// <para>
/// <b>The story, in plain language.</b> S145 made payroll judge week by week (Monday-Sunday); the owner has since ruled
/// the month the unit (ADR-043: the norm is the calendar month's, hours above it are flex). Each weekday carries its own
/// norm from that day's contract (Q2 = A), a month is calculated on its own days only (the day before the month is read,
/// for a night shift that crosses midnight, but no piece covers it), and each part of a month is judged under its own
/// configuration. These facts pin that through the whole payroll path: the hours payroll reads for itself, the pieces it
/// sends the engine, the engine's arithmetic and the wage lines.
/// </para>
///
/// <para>
/// <b>Written from the spec, before the code existed.</b> These pins use the types TASK-14508 / 14511 created
/// (<c>IRecordedHoursReader</c>, <c>ProjectionHoursReader</c>) and the PCS signature without hours; re-spawn 1 reconciled
/// the names with the merged code, and no expected value changed. Docker-gated: CI-verified (all 12 facts of this class were also run locally on a throwaway PostgreSQL 16 cluster, S150 TASK-15073-T; CI is the run of record).
/// </para>
///
/// <para>
/// <b>Fixture conditions (plan § "Fixture conditions the table relies on").</b>
/// C-W1: WP1-WP7 assert overtime / merarbejde lines (amount, date, key), pieces,
/// the pieces' configurations and refusals; WP11 asserts flex payouts and balances; none of them asserts a
/// <c>NORMAL_HOURS</c> line or the norm total (WP8, WP9 and WP10 do). Payroll sends no piece before the month, so the S145
/// mutation MD-42 (the engine starts the month at the first piece payroll sends) changes none of these facts; no MD-42 red is claimed.
/// C-W2: every day WP11 seeds outside September's own days (31 August and the October days) and every September day it does not name carries exactly the day norm;
/// 28-30 September are September days in September's piece (22.20 h) that October never sends.
/// C-W3: the same for WP8, WP9 and WP11: the day before the month (31 August) carries exactly the day norm.
/// C-W4: the request profile equals the dated record; only WP12's is stale.
/// C-W5: WP6 and WP7's closing week (28 September - 4 October) carries exactly the day norm.
/// C-W6: WP9 compares with its own no-position-change twin, calculated in the same fact.
/// C-W7: hours are read through the real <see cref="ProjectionHoursReader"/> over seeded rows; the engine is the
/// in-process real one.
/// </para>
///
/// <para>
/// <b>Calendar facts used throughout</b> (2026): Tuesday 1 September; Monday 31 August is the day before
/// September (payroll reads it, no piece covers it); Sundays 2, 16, 30 August, 6, 20, 27 September, 4, 18, 25 October, 5 April; Wednesday
/// 30 September; Monday 27 July opens August's week; 1 April is a Wednesday (OK24 to OK26). A full-time HK
/// weekday is 7.40 h (norm and 50% threshold) and 8.00 h (100% threshold); a Monday-Sunday week is 37.00 /
/// 37.00 / 40.00. HK pays hours between the norm and the 100% threshold as <c>OVERTIME_50</c> and hours above
/// as <c>OVERTIME_100</c>; AC pays the whole excess as <c>MERARBEJDE</c>.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class WeeklyPayrollTests : IAsyncLifetime
{
    private const string ImageTag = "postgres:16-alpine";
    private const string OrgId = "STY_S145_WEEKLYPAY";
    private const decimal DayNorm = 7.4m;

    private PostgreSqlContainer _container = null!;
    private DbConnectionFactory _db = null!;
    private PostgresEventStore _store = null!;
    private RuleEngineHost _engine = null!;
    private long _outboxSeq = 5000;

    private static readonly IReadOnlyList<RuleClassification> LiveSet = new RuleRegistry().GetAll();

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder(ImageTag)
            .WithDatabase("statstid_test")
            .WithUsername("statstid")
            .WithPassword("statstid_test")
            .Build();
        await _container.StartAsync();

        var cs = _container.GetConnectionString();

        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(cs);
        _db = new DbConnectionFactory(cs);
        // S146 R-24: the enqueue-capable store (the manifest moves onto the outbox in S146).
        _store = new PostgresEventStore(_db, new StatsTid.Infrastructure.Outbox.OutboxServiceContext("payroll"));
        await TestFixtures.SeedWageTypeMappingsAsync(_db);
        _engine = new RuleEngineHost();
    }

    public async Task DisposeAsync()
    {
        if (_engine is not null)
            await _engine.DisposeAsync();
        if (_container is not null)
            await _container.DisposeAsync();
    }

    // ═════════════════════════════════════════════════════════════════════
    // WP1 — closing week, F1
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// WP1 (refinement "Closing week and tail crossing", :583-585). Full-time HK, no absences. 31 August and every
    /// September weekday at the day norm 7.40 h, except 28-30 September at 9 h each; October's weekdays at norm
    /// (1-2 October 7.40 h each). August and September APPROVED. The closing week Monday 28 September - Sunday 4
    /// October holds 3 x 9 + 2 x 7.40 = 41.80 h against the norm 37.00 and the 100% threshold 40.00.
    /// <list type="bullet">
    /// <item><b>September pays nothing</b> for that week: its Sunday (4 October) lies in October (Q3 = F1), so no
    /// <c>OVERTIME_50</c> / <c>OVERTIME_100</c> / <c>MERARBEJDE</c> line is dated in September at all.</item>
    /// <item><b>October pays</b> exactly <c>OVERTIME_50</c> 3.00 (41.80 over 37.00, capped at the 40.00 - 37.00 =
    /// 3.00 band) and <c>OVERTIME_100</c> 1.80 (41.80 - 40.00), both dated Sunday 4 October, and the same two
    /// export lines (<c>SLS_0210</c> 3.00, <c>SLS_0220</c> 1.80).</item>
    /// </list>
    /// Non-vacuity (not a <c>NORMAL_HOURS</c> assertion, C-W1): the September engine request carries the 28-30
    /// September entries at 9.00, so "pays nothing" is not the trivial result of an empty read.
    ///
    /// <para>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20, S1-3: the engine settles no week and writes no overtime line; every
    /// hour above the month's norm is flex). Docker-gated, CI-pending. By hand: September has 22 weekdays and no holiday,
    /// norm 22 x 7.40 = 162.80; the entries are at norm except 28-30 September at 9.00, so the month's flex is
    /// 3 x (9.00 - 7.40) = <b>+4.80</b> (31 August is the day before the month: read, never sent, and counted in no figure); no overtime line and no
    /// SLS_0210 / SLS_0220 export in either month. October holds 1-2 October at 7.40 and every other weekday at norm: flex
    /// <b>0.00</b>, the closing days are September's. Opening 0 for both (no ledger record). The non-vacuity assertion
    /// (the 28 September entry read at 9.00) is kept. Renamed from
    /// TwoMonths_ClosingWeek_SeptemberPaysNothing_OctoberPays300And180_Dated4Oct.
    /// </para>
    ///
    /// Red conditions (Docker-gated, CI-verified):
    /// (0) on master the host-less PCS signature and the readers do not exist: compile-RED, not evidence.
    /// <para>
    /// <b>Which S145 mutations still reach this fact (S150 TASK-15030; the MD-n are S145's and are not in S150's CI-M runs).</b>
    /// None of the two below does. The engine is sent no day before the month and settles no week, so the facts that made them red
    /// are gone; what the fact observes now is each month's own flex, from its own days.
    /// </para>
    /// <para>
    /// (1) mutation MD-20 (<c>ProjectionHoursReader.ReadCurrentAsync</c> starts at the first day of
    /// <c>toInclusive</c>'s month): October never reads 28-30 September, the week holds 14.80 h and the exact
    /// October-lines assertion trips (expected 3.00 + 1.80 dated 4 October, got none). (S145; no longer reached since S150 TASK-15030): 28-30 September are
    /// September days, read for September, and enter no October figure, so October's lines (none) and
    /// flex (0.00) are the same with or without them.
    /// (2) mutation MD-43 (the cutoff derivation returns the last piece day, <c>periodEnd</c> for a stayer):
    /// September then settles the closing week on Wednesday 30 September with a cutoff of 30 September and pays
    /// 1.80 + 3.00 dated 30 September, so the "September pays nothing" assertion trips. (S145; no longer reached since S150 TASK-15030): a stayer's cutoff
    /// of 30 September is the period's last day, which bounds nothing, and no line is paid either way.
    /// </para>
    /// </summary>
    [Fact]
    public async Task TwoMonths_ClosingWeek_PaysNoOvertime_SeptemberFlexPlus480_OctoberZero()
    {
        const string emp = "EMP-S145-WP1";
        await SeedEmployeeAsync(emp, "HK");
        await SeedApprovedAsync(emp, "HK", Aug01, Aug31);
        await SeedApprovedAsync(emp, "HK", Sep01, Sep30);
        await SeedWeekdaysAsync(emp, "HK", Aug31, Oct30, d =>
            d >= Sep28 && d <= Sep30 ? 9.0m : DayNorm);

        var september = await CalculateAsync(emp, ProfileOf(emp, "HK", 1.0m), Sep01, Sep30);
        var october = await CalculateAsync(emp, ProfileOf(emp, "HK", 1.0m), Oct01, Oct31);

        Assert.Multiple(
            () => Assert.Empty(OvertimeLines(september.Result)),
            () => Assert.Contains(
                september.Recorder.Timeline.Single().EntryHours(),
                e => e.Date == Sep28 && e.Hours == 9.0m),
            () => Assert.Empty(OvertimeLines(october.Result)), // S150 TASK-15030-T: re-pinned (was OVERTIME_50 3.00 + OVERTIME_100 1.80 dated 4 October)
            () => Assert.Empty(ExportedOvertime(september.Result)),
            () => Assert.Empty(ExportedOvertime(october.Result)), // S150 TASK-15030-T: re-pinned (was SLS_0210 3.00 + SLS_0220 1.80)
            () => Assert.Equal(4.80m, september.Recorder.Timeline.Single().FlexNewBalance()),
            () => Assert.Equal(0.00m, october.Recorder.Timeline.Single().FlexNewBalance()));
    }

    // ═════════════════════════════════════════════════════════════════════
    // WP2 — tail crossing, F1
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// WP2 (refinement :585). The tail-crossing twin of WP1: 28 September - 2 October worked 8 h each (40.00 h),
    /// the rest at norm. September pays nothing for the week (its Sunday is 4 October). October pays exactly
    /// <c>OVERTIME_50</c> 3.00 dated 4 October (40.00 - 37.00 = 3.00; 40.00 is not above the 100% threshold, so no
    /// <c>OVERTIME_100</c>).
    ///
    /// <para>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20, S1-3). Docker-gated, CI-pending. By hand: no overtime line in either
    /// month. September's flex is 3 x (8.00 - 7.40) = <b>+1.80</b> (28-30 September); October's is 2 x 0.60 =
    /// <b>+1.20</b> (1-2 October); the other weekdays are at norm and neither month has a weekday holiday. Opening 0.
    /// Renamed from TwoMonths_TailCrossing_OctoberPays300_Dated4Oct.
    /// </para>
    ///
    /// Red conditions (Docker-gated, CI-verified): neither S145 mutation below still reaches this fact (S150 TASK-15030:
    /// the engine is sent no day before the month and settles no week; the MD-n are S145's and not in S150's CI-M runs).
    /// Mutation MD-20 (28-30 September never read, the week holds 16.00 h, October pays nothing) (S145; no longer reached since S150 TASK-15030): those are
    /// September days, read for September, and enter no October figure. Mutation MD-43 (September settles
    /// the week on 30 September with a cutoff: 3 x 8.00 = 24.00 h against 22.20 and a 100% threshold of 24.00 pays 1.80
    /// dated 30 September, so the "September pays nothing" assertion trips) (S145; no longer reached since S150 TASK-15030): a stayer's cutoff is the period's last
    /// day and changes no figure. What the fact does catch: a month that drops or double-counts its own days, through
    /// the exact +1.80 and +1.20.
    /// </summary>
    [Fact]
    public async Task TwoMonths_TailCrossing_PaysNoOvertime_SeptemberPlus180_OctoberPlus120()
    {
        const string emp = "EMP-S145-WP2";
        await SeedEmployeeAsync(emp, "HK");
        await SeedApprovedAsync(emp, "HK", Aug01, Aug31);
        await SeedApprovedAsync(emp, "HK", Sep01, Sep30);
        await SeedWeekdaysAsync(emp, "HK", Aug31, Oct30, d =>
            d >= Sep28 && d <= Oct02 ? 8.0m : DayNorm);

        var september = await CalculateAsync(emp, ProfileOf(emp, "HK", 1.0m), Sep01, Sep30);
        var october = await CalculateAsync(emp, ProfileOf(emp, "HK", 1.0m), Oct01, Oct31);

        Assert.Multiple(
            () => Assert.Empty(OvertimeLines(september.Result)),
            () => Assert.Empty(OvertimeLines(october.Result)), // S150 TASK-15030-T: re-pinned (was OVERTIME_50 3.00 dated 4 October)
            () => Assert.Equal(1.80m, september.Recorder.Timeline.Single().FlexNewBalance()),
            () => Assert.Equal(1.20m, october.Recorder.Timeline.Single().FlexNewBalance()));
    }

    // ═════════════════════════════════════════════════════════════════════
    // WP3 — no duplicate, no gap
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// WP3 (refinement "No duplicate, no gap", :596). July, August and September APPROVED (a seeding no calculation asks for any more).
    /// August, September and October are calculated in sequence. The weekly hours are
    /// distinct per week so a duplicate or a gap changes a figure:
    /// <code>
    /// week (Mon-Sun)     per-day h   total   OT50   OT100   settled by (Sunday)
    /// 27 Jul - 2 Aug        8.0       40.0   3.00   0.00    August  (2 Aug)
    /// 10 - 16 Aug           8.2       41.0   3.00   1.00    August  (16 Aug)
    /// 24 - 30 Aug           7.8       39.0   2.00   0.00    August  (30 Aug)
    /// 31 Aug - 6 Sep        8.0       40.0   3.00   0.00    September (6 Sep)
    /// 14 - 20 Sep           9.0       45.0   3.00   5.00    September (20 Sep)
    /// 28 Sep - 4 Oct   3x9.0 + 2x7.4  41.8   3.00   1.80    October (4 Oct)
    /// 12 - 18 Oct           8.4       42.0   3.00   2.00    October (18 Oct)
    /// </code>
    /// Every other week is at norm (37.00: nothing). 26-30 October is worked at 9.0 h (45.00 h): that week's
    /// Sunday is 1 November, so October must NOT pay it (it would add 3.00 + 5.00). The overtime lines of each
    /// month are exactly those of the weeks whose Sunday lies in it, dated that Sunday; together they equal the
    /// sum of the weekly excesses (OT50 20.00, OT100 9.80), computed independently below from the seeded hours.
    ///
    /// <para>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20, S1-3; no overtime line, no weekly settlement). Docker-gated,
    /// CI-pending. The table above is the weekly premise and is kept as the seed's description. What still holds is the
    /// guarantee its title names: every surplus hour lands in exactly one month's flex, none twice and none lost.
    /// By hand, a day's surplus is its hours minus 7.40 and a month's flex is the sum over its weekdays (no weekday
    /// holiday falls in July-October 2026; opening 0 for each month, no ledger record):
    /// <b>August +6.60</b> (10-14 August 5 x 0.80 = 4.00, 24-28 August 5 x 0.40 = 2.00, Monday 31 August 0.60);
    /// <b>September +15.20</b> (1-4 September 4 x 0.60 = 2.40, 14-18 September 5 x 1.60 = 8.00, 28-30 September
    /// 3 x 1.60 = 4.80); <b>October +13.00</b> (12-16 October 5 x 1.00 = 5.00, 26-30 October 5 x 1.60 = 8.00; 1-2
    /// October are at norm). The sum is <b>34.80</b>, and the 27-31 July week (+3.00) is July's, so August opens
    /// without it. No month carries an overtime line. Renamed from
    /// AugustToOctober_NoDuplicateNoGap_OvertimeEqualsWeeklyExcessOfSettledWeeks.
    /// </para>
    ///
    /// Red conditions (Docker-gated, CI-verified): neither S145 mutation below still reaches this fact (S150 TASK-15030:
    /// the engine is sent no day before the month and settles no week; the MD-n are S145's and not in S150's CI-M runs).
    /// Mutation MD-20 (August never reads 27-31 July, so the first week holds 0 h and its 3.00 vanishes, and October
    /// never reads 28-30 September) (S145; no longer reached since S150 TASK-15030): 27-31 July is July's, 28-30 September is September's, and no month reads a day
    /// outside itself. Mutation MD-43 (the cutoff is the last piece day, so each month settles the week crossing its end
    /// early and the next month settles nothing for it: the September and August lists change) (S145; no longer reached since S150 TASK-15030): no month settles
    /// a week. What the fact does catch: any month that reads another month's day or skips its own, through the three
    /// monthly figures and their sum 34.80.
    /// </summary>
    [Fact]
    public async Task AugustToOctober_NoDuplicateNoGap_EachSurplusHourLandsInOneMonthsFlex()
    {
        const string emp = "EMP-S145-WP3";
        await SeedEmployeeAsync(emp, "HK");
        await SeedApprovedAsync(emp, "HK", Jul01, Jul31);
        await SeedApprovedAsync(emp, "HK", Aug01, Aug31);
        await SeedApprovedAsync(emp, "HK", Sep01, Sep30);

        var perDayByMonday = new Dictionary<DateOnly, decimal>
        {
            [Jul27] = 8.0m, [Aug10] = 8.2m, [Aug24] = 7.8m, [Aug31] = 8.0m,
            [Sep14] = 9.0m, [Oct12] = 8.4m, [Oct26] = 9.0m,
        };
        decimal HoursFor(DateOnly d)
        {
            if (d >= Sep28 && d <= Sep30)
                return 9.0m;
            var monday = d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
            return perDayByMonday.TryGetValue(monday, out var h) ? h : DayNorm;
        }

        await SeedWeekdaysAsync(emp, "HK", Jul27, Oct30, HoursFor);

        var august = await CalculateAsync(emp, ProfileOf(emp, "HK", 1.0m), Aug01, Aug31);
        var september = await CalculateAsync(emp, ProfileOf(emp, "HK", 1.0m), Sep01, Sep30);
        var october = await CalculateAsync(emp, ProfileOf(emp, "HK", 1.0m), Oct01, Oct31);

        // S150 TASK-15030-T: re-pinned. Independent derivation: a month's flex is the sum, over its seeded weekdays, of hours - 7.40.
        decimal SurplusOf(DateOnly from, DateOnly to)
        {
            var sum = 0m;
            for (var d = from; d <= to && d <= Oct30; d = d.AddDays(1))
            {
                if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                    sum += HoursFor(d) - DayNorm;
            }
            return sum;
        }
        var expectedAugust = SurplusOf(Aug01, Aug31);
        var expectedSeptember = SurplusOf(Sep01, Sep30);
        var expectedOctober = SurplusOf(Oct01, Oct31);
        var flexAugust = august.Recorder.Timeline.Single().FlexNewBalance();
        var flexSeptember = september.Recorder.Timeline.Single().FlexNewBalance();
        var flexOctober = october.Recorder.Timeline.Single().FlexNewBalance();

        Assert.Multiple(
            // S150 TASK-15030-T: re-pinned (was the weekly OVERTIME_50 / OVERTIME_100 lists of each month): no month carries a line.
            () => Assert.Empty(OvertimeLines(august.Result)),
            () => Assert.Empty(OvertimeLines(september.Result)),
            () => Assert.Empty(OvertimeLines(october.Result)),
            () => Assert.Equal(6.60m, expectedAugust),
            () => Assert.Equal(15.20m, expectedSeptember),
            () => Assert.Equal(13.00m, expectedOctober),
            () => Assert.Equal(expectedAugust, flexAugust),
            () => Assert.Equal(expectedSeptember, flexSeptember),
            () => Assert.Equal(expectedOctober, flexOctober),
            // No duplicate, no gap: the three months together hold exactly the surplus of 3 August - 30 October.
            () => Assert.Equal(34.80m, flexAugust + flexSeptember + flexOctober));
    }

    // ═════════════════════════════════════════════════════════════════════
    // WP4 — leaver (R41)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// WP4 (ruling R41; the leaver case of refinement Q3). The same September hours as WP1 (31 August and the rest
    /// at norm; 28-30 September 9 h each), but the employment window ends <b>Wednesday 30 September</b>
    /// (<c>users.employment_end_date</c>). The employee's last employed day is the settlement day of their last
    /// week, so <b>September pays the closing week</b>, dated 30 September: covered days 28, 29, 30 September, norm
    /// 3 x 7.40 = 22.20 (and 50% threshold 22.20), 100% threshold 3 x 8.00 = 24.00, worked 3 x 9 = 27.00, hence
    /// <c>OVERTIME_50</c> min(27.00 - 22.20, 24.00 - 22.20) = 1.80 and <c>OVERTIME_100</c> 27.00 - 24.00 = 3.00.
    /// October evaluates nothing for that week (the cutoff, 30 September, precedes October): no overtime line and
    /// the calculation succeeds. This is the case where the frozen cutoff is the ONLY thing that tells a leaver
    /// from a stayer: WP1's stayer pays nothing in September for the same week.
    ///
    /// <para>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20, S1-3: no weekly settlement, so no leaver's-week line). Docker-gated,
    /// CI-pending. By hand: no overtime line in either month. September's flex is 3 x (9.00 - 7.40) = <b>+4.80</b>
    /// (norm 22 x 7.40, every day through 30 September is employed); October evaluates nothing for an employee whose
    /// window ended on 30 September. [Retired by S150 TASK-15031-T, see the paragraph below: the cutoff now changes the
    /// closing, a stayer +4.80 and a leaver 0.] The frozen cutoff still tells a leaver from a stayer, but no longer through a
    /// line: both give +4.80 here. Renamed from Leaver_LastDayWed30Sep_SeptemberPaysClosingWeek_Dated30Sep.
    /// </para>
    ///
    /// <para>
    /// S150 TASK-15031-T: re-pinned (r3.1 S1-8, ADR-043 D6; R-D50, R-D51's concrete Docker census; kind F, Docker,
    /// CI-pending). The window ends 30 September, so payroll sends the frozen cutoff 30 September and the stretch
    /// that ends on it is the <c>LEAVER</c> exit: the +4.80 h are forfeited and shown, and September closes at
    /// <b>0</b>, not +4.80. By hand: no ledger record exists, so the opening is 0 (LEDGER_START); delta 3 x (9.00 -
    /// 7.40) = +4.80; no cap, so nothing is removed; one exit, <c>LEAVER</c> dated 2026-09-30 at balance +4.80;
    /// forfeited 4.80, deficit 0. Identity: 0 + 4.80 - 0 - 4.80 + 0 = 0. The cutoff now changes a figure, so this fact
    /// observes it: with the cutoff always null (MD-52) the exit is missing and the month closes +4.80. Renamed from
    /// Leaver_LastDayWed30Sep_PaysNoOvertime_SeptemberFlexPlus480 (the prefix, which ReplayFrozenInputsTests cites, is kept).
    /// </para>
    ///
    /// Red conditions (Docker-gated, CI-verified): mutation MD-52 (the cutoff derivation is always null, even for a
    /// leaver): September settles nothing for the closing week (its Sunday is 4 October) and the exact
    /// September-lines assertion trips (expected 1.80 + 3.00 dated 30 September, got none). (S145; no longer reached since S150 TASK-15030): this leaver's
    /// window ends on the period's last day, so the cutoff equals the period end and a stayer gets the same +4.80, with
    /// or without it. MD-43 does not reach this fact (for a leaver the last piece day equals the window end).
    /// <b>Where the leaver's cutoff is observed now:</b> payroll's derivation (the window's inclusive last day, null when it
    /// is after the period) is pinned end to end at the request, by <c>EmploymentEdgesTimelineTests.
    /// EmploymentEdges_LeaverTue29Sep_SeptemberEndsOnLastDay_OctoberEvaluatesNothing</c> (EE2: the September request carries
    /// 2026-09-29, and so does every October request; MD-52 trips its cutoff assertions). No fact observes the cutoff
    /// changing a figure, because none can: payroll's pieces already end on the last employed day, the core evaluates
    /// only days a piece covers, and the cutoff is a second bound on the same days (TASK-15031 carries the
    /// observation into its exit work).
    /// </summary>
    [Fact]
    public async Task Leaver_LastDayWed30Sep_PaysNoOvertime_SeptemberClosesAtZero_Forfeits480()
    {
        const string emp = "EMP-S145-WP4";
        await SeedEmployeeAsync(emp, "HK");
        await SetEmploymentWindowAsync(emp, start: null, end: Sep30);
        await SeedApprovedAsync(emp, "HK", Aug01, Aug31);
        await SeedApprovedAsync(emp, "HK", Sep01, Sep30);
        await SeedWeekdaysAsync(emp, "HK", Aug31, Sep30, d =>
            d >= Sep28 && d <= Sep30 ? 9.0m : DayNorm);

        var september = await CalculateAsync(emp, ProfileOf(emp, "HK", 1.0m), Sep01, Sep30);
        var october = await CalculateAsync(emp, ProfileOf(emp, "HK", 1.0m), Oct01, Oct31);

        Assert.Multiple(
            () => Assert.Empty(OvertimeLines(september.Result)), // S150 TASK-15030-T: re-pinned (was OVERTIME_50 1.80 + OVERTIME_100 3.00 dated 30 September)
            // S150 TASK-15031-T: re-pinned (was +4.80): the LEAVER exit closes the balance to 0 and records the 4.80 forfeited.
            () => Assert.Equal(0.00m, september.Recorder.Timeline.Single().FlexNewBalance()),
            () => Assert.Equal("LEAVER", september.Recorder.Timeline.Single().FlexJson().GetProperty("lastExitKind").GetString()),
            () => Assert.Equal("2026-09-30", september.Recorder.Timeline.Single().FlexJson().GetProperty("lastExitDate").GetString()),
            () => Assert.Equal(4.80m, september.Recorder.Timeline.Single().FlexJson().GetProperty("exitForfeitedHours").GetDecimal()),
            () => Assert.Equal(0m, september.Recorder.Timeline.Single().FlexJson().GetProperty("exitDeficitHours").GetDecimal()),
            () => Assert.Equal(
                new[] { ("2026-09-30", "LEAVER", 4.80m) },
                september.Recorder.Timeline.Single().FlexJson().GetProperty("exits").EnumerateArray()
                    .Select(e => (e.GetProperty("date").GetString()!, e.GetProperty("kind").GetString()!, e.GetProperty("balance").GetDecimal()))
                    .ToArray()),
            () => Assert.Empty(OvertimeLines(october.Result)));
    }

    // ═════════════════════════════════════════════════════════════════════
    // WP5 — OK boundary
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// WP5 (refinement "OK-boundary week", :602-606; MD-39's observation point). April 2026, full-time HK, March
    /// APPROVED. April's first day, 1 April, is the OK24 to OK26 boundary: a month is calculated on its own days, so the
    /// whole of April is OK26 and no day of March (OK24) is sent to the engine. 30 March - 3 April worked 8 h each (the
    /// seeded March hours are read, 31 March being the day before the month, but no piece covers them), the rest of
    /// April at norm.
    ///
    /// <para>
    /// S150 TASK-15070: re-pinned and renamed from <c>OkBoundary_April2026_NoOvertime_Plus2400_OK26Key_ContextCarries30And31March</c>
    /// (kind F, Docker, CI-pending). The context days are gone: on <c>0bd46dfa</c> the timeline request carried 30-31 March
    /// as OK24 context pieces and entries, so the "no entry before April", "first piece starts on 1 April" and "every piece
    /// is OK26" assertions failed. Kept: no overtime line, every April NORMAL_HOURS export line carries the OK26 code
    /// SLS_0110 (the OK24 mapping is given a distinct code, SLS_0110_OK24, so an OK24 key would show), and the flex.
    /// </para>
    ///
    /// <para>
    /// By hand: April has 22 weekdays, of which 2 April (Skaerthorsdag), 3 April (Langfredag) and 6 April (2. Paaskedag) are
    /// holidays, so the norm is 19 x 7.40 = <b>140.60</b>; worked 1-3 April at 8.00 = 24.00 plus the 19 weekdays 6-30 April
    /// at 7.40 = 140.60, so <b>164.60</b>; flex <b>+24.00</b> (the seeded work on the three holidays counts as worked and
    /// lowers no norm; 30-31 March count in no figure).
    /// </para>
    ///
    /// Red conditions (Docker-gated, CI-verified): a payroll that resolved one config for the whole timeline from the first
    /// piece (the MD-39 shape) would still resolve OK26 here, so that mutation does not reach this fact (the OK24 half of
    /// this fact retired with the context pieces). A payroll that again sent the days before the month fails the
    /// <c>Assert.DoesNotContain(Mar30, entryDates)</c>, <c>Assert.DoesNotContain(Mar31, entryDates)</c> and first-piece
    /// assertions.
    /// </summary>
    [Fact]
    public async Task OkBoundary_April2026_NoOvertime_Plus2400_OK26Key_NoMarchDayReachesTheEngine()
    {
        const string emp = "EMP-S145-WP5";
        await SeedEmployeeAsync(emp, "HK");
        await SeedApprovedAsync(emp, "HK", Mar01, Mar31);
        await SeedWeekdaysAsync(emp, "HK", Mar30, Apr30, d => d <= Apr03 ? 8.0m : DayNorm);
        // S150 TASK-15030-T: the premise of the OK26-key assertion below is that the OK24 row exists and was renamed.
        Assert.Equal(1, await ExecuteAsync(
            "UPDATE wage_type_mappings SET wage_type = 'SLS_0110_OK24' " +
            "WHERE time_type = 'NORMAL_HOURS' AND ok_version = 'OK24' AND agreement_code = 'HK' AND position = ''"));

        var april = await CalculateAsync(emp, ProfileOf(emp, "HK", 1.0m), Apr01, Apr30);

        var call = april.Recorder.Timeline.Single();
        var configVersions = call.PieceConfigOkVersions();
        var entryDates = call.EntryHours().Select(e => e.Date).ToList();

        Assert.Multiple(
            () => Assert.Empty(OvertimeLines(april.Result)), // S150 TASK-15030-T: re-pinned (was OVERTIME_50 3.00 dated 5 April)
            () => Assert.Empty(ExportedOvertime(april.Result)), // S150 TASK-15030-T: re-pinned (was SLS_0210 3.00 under the OK26 key)
            // S150 TASK-15030-T: re-pinned, the OK26-key half, on the NORMAL_HOURS lines that remain (every one is dated in April).
            () => Assert.Contains(april.Result.ExportLines, l => l.SourceTimeType == "NORMAL_HOURS"),
            () => Assert.All(
                april.Result.ExportLines.Where(l => l.SourceTimeType == "NORMAL_HOURS"),
                l => Assert.Equal("SLS_0110", l.WageType)),
            () => Assert.Equal(24.00m, april.Recorder.Timeline.Single().FlexNewBalance()),
            () => Assert.DoesNotContain(Mar30, entryDates), // S150 TASK-15070: was Assert.Contains (a context day)
            () => Assert.DoesNotContain(Mar31, entryDates), // S150 TASK-15070: was Assert.Contains (a context day)
            () => Assert.Equal(Apr01, call.Pieces().Min(p => p.From)), // S150 TASK-15070: was Mar30
            // S148 T15 (NR-P10): every piece carries the OK version of its own days; the whole of April is OK26 (S150 TASK-15070: no OK24 context piece).
            () => Assert.All(configVersions, v => Assert.Equal("OK26", v.OkVersion)),
            () => Assert.Equal("OK26", configVersions.Single(v => v.From <= Apr01 && Apr01 <= v.To).OkVersion));
    }

    // ═════════════════════════════════════════════════════════════════════
    // WP5b — a month recorded before the weekly model retired still replays (W3-8)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// WP5b (kind R; W3-8). <b>A month recorded before TASK-15070 still replays to the same pay.</b> Its frozen pieces include a
    /// CONTEXT piece before the period (the pre-W3 shape, a month's opening week read as context). Real in-process Rule Engine,
    /// real Postgres, at PCS level (the lowest level that replays a stored manifest with the real engine).
    ///
    /// <para>
    /// Fixture: full-time HK, October 2026 (22 weekdays, 22 x 7.40 = <b>162.80</b>); every weekday at 7.40 h except Wednesday
    /// 30 September at <b>9.00 h</b> (the day before October, read by payroll but sent nowhere in a fresh calculation). October is
    /// calculated fresh. The stored manifest's proof is then rewritten, by hand, to the pre-W3 shape: a piece for 28-30 September
    /// (a copy of October's first piece) in front of it, with its own configuration run (a copy of October's first run), as a
    /// month's opening week was frozen.
    /// The manifest is replayed. Expected, by hand: the replay SENDS the pieces exactly as recorded (two pieces, the first
    /// 28-30 September), and returns the same pay lines and the same closing as the fresh calculation: October's own days are
    /// unchanged, so the export lines are the 22 NORMAL_HOURS lines of 7.40 h (162.80), the norm row is 162.80 against 162.80, the
    /// flex opening and closing are both 0 (no ledger record exists; delta 0.00). A 9.00 h on 30 September counts nowhere: the
    /// engine reads the days before the period for nothing.
    /// </para>
    ///
    /// <para>
    /// Marker decision (W3-8): the marker stays <c>monthly-norm-v1</c> because a month recorded before the retirement replays to
    /// the same pay. This fact is the condition pinned. Red conditions: a replay that dropped the pre-period piece sends one
    /// piece and fails the piece assertion (observed under task-local mutation <c>15070-T/L-3</c>, a replay that skips the pieces
    /// ending before the period). An engine or payroll that counted the 9.00 h on 30 September (+1.60 h) would change the norm
    /// row's actual hours (164.40) and the flex closing and fail the equality assertions (argued, not run).
    /// </para>
    /// </summary>
    [Fact]
    public async Task Replay_OfAManifestWithAPieceBeforeThePeriod_SendsItUnchanged_PayLinesAndClosingEqualFresh()
    {
        const string emp = "EMP-S150-15070T-REPLAY";
        await SeedEmployeeAsync(emp, "HK");
        await SeedWeekdaysAsync(emp, "HK", Sep30, Oct31, d => d == Sep30 ? 9.0m : DayNorm);

        var fresh = await CalculateAsync(emp, ProfileOf(emp, "HK", 1.0m), Oct01, Oct31);
        var manifestId = fresh.Result.RuleResults.First().ManifestId;
        Assert.NotEqual(Guid.Empty, manifestId);
        var freshPieces = fresh.Recorder.Timeline.Single().Pieces();
        Assert.Equal(new[] { (Oct01, Oct31) }, freshPieces.Select(p => (p.From, p.To)).ToArray()); // a fresh month has no piece before it

        // The pre-W3 shape, built by hand: a context piece for 28-30 September in front, with a configuration run of its own. (Every piece's <c>OnFlexScheme</c> is sent; only <c>OnFlexSchemeDayAfter</c> comes from the last piece. The hand-built piece is a copy of October's first piece, so its own <c>OnFlexScheme</c> is true like October's; that equal value is why it changes no figure.)
        await using (var conn = _db.Create())
        {
            await conn.OpenAsync();
            string stored;
            await using (var read = new NpgsqlCommand("SELECT plan_inputs_jsonb::text FROM segment_manifests WHERE manifest_id = @id", conn))
            {
                read.Parameters.AddWithValue("id", manifestId);
                stored = (string)(await read.ExecuteScalarAsync())!;
            }
            var node = System.Text.Json.Nodes.JsonNode.Parse(stored)!.AsObject();
            var pieces = node["pieces"]!.AsArray();
            var context = System.Text.Json.Nodes.JsonNode.Parse(pieces[0]!.ToJsonString())!.AsObject();
            context["from"] = "2026-09-28";
            context["to"] = "2026-09-30";
            pieces.Insert(0, context);
            var runs = node["configRuns"]!.AsArray();
            var contextRun = System.Text.Json.Nodes.JsonNode.Parse(runs[0]!.ToJsonString())!.AsObject();
            contextRun["from"] = "2026-09-28";
            contextRun["to"] = "2026-09-30";
            runs.Insert(0, contextRun);
            await using var write = new NpgsqlCommand(
                "UPDATE segment_manifests SET plan_inputs_jsonb = @json::jsonb WHERE manifest_id = @id", conn);
            write.Parameters.AddWithValue("id", manifestId);
            write.Parameters.AddWithValue("json", node.ToJsonString());
            Assert.Equal(1, await write.ExecuteNonQueryAsync());
        }

        var recorder = new RecordingHandler(_engine.Server.CreateHandler());
        var replay = await BuildPcs(recorder).ReplayAsync(manifestId, authorizationHeader: "Bearer " + MintGlobalAdminToken());

        Assert.True(replay.Success, replay.ErrorMessage);
        var replayCall = Assert.Single(recorder.Timeline);
        var sent = replayCall.Pieces();
        Assert.Multiple(
            // The 9.00 h entry of 30 September is read and frozen; a fresh calculation sends it nowhere (no piece covers it) and the
            // replay, whose hand-built piece does cover it, sends it exactly as recorded. The engine half (days before the period change
            // no figure) is TASK-15073-T's fact 1h; the equality assertions below show the pay is the same.
            () => Assert.DoesNotContain(fresh.Recorder.Timeline.Single().EntryHours(), e => e.Date < Oct01),
            () => Assert.Equal(new[] { (Sep30, 9.0m) }, replayCall.EntryHours().Where(e => e.Date < Oct01).ToArray()), // exactly one entry before the month: the one 30 September row seeded
            () => Assert.Equal(new[] { (Sep28, Sep30), (Oct01, Oct31) }, sent.Select(p => (p.From, p.To)).ToArray()),
            () => Assert.Equal(
                Segmentation.ReplayTestKit.Canonical(fresh.Result, withManifestIds: false),
                Segmentation.ReplayTestKit.Canonical(replay, withManifestIds: false)),
            () => Assert.Equal(
                fresh.Result.ExportLines.OrderBy(l => l.PeriodStart).ThenBy(l => l.WageType).ThenBy(l => l.Hours).Select(l => (l.WageType, l.Hours, l.PeriodStart, l.PeriodEnd)).ToList(),
                replay.ExportLines.OrderBy(l => l.PeriodStart).ThenBy(l => l.WageType).ThenBy(l => l.Hours).Select(l => (l.WageType, l.Hours, l.PeriodStart, l.PeriodEnd)).ToList()),
            () => Assert.Equal<(decimal?, decimal?)>((0m, 0m), (replay.OpeningFlexBalance, replay.ClosingFlexBalance)),
            () => Assert.Equal<(decimal?, decimal?)>((fresh.Result.OpeningFlexBalance, fresh.Result.ClosingFlexBalance), (replay.OpeningFlexBalance, replay.ClosingFlexBalance)),
            () => Assert.Equal(162.80m, replay.RuleResults.Single(r => r.RuleId == "NORM_CHECK_37H").NormHoursTotal),
            () => Assert.Equal(162.80m, replay.RuleResults.Single(r => r.RuleId == "NORM_CHECK_37H").ActualHoursTotal));
    }

    // ═════════════════════════════════════════════════════════════════════
    // WP6 / WP7 — a fraction change dated on the month's first day (Q2)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// WP6 (refinement "Opening-week fraction change", :607). Full-time HK becomes 30 h (fraction 0.811)
    /// effective <b>Tuesday 1 September</b>: the change falls ON the period start, so September is one segment and
    /// the planner does not refuse it. August APPROVED (a seeding no calculation asks for any more). 1-4 September
    /// are worked 8 h per weekday; Monday 31 August (the day before the month, read, sent nowhere) is seeded at 8 h too;
    /// 1-4 September are at 0.811 (norm 6.00: 37 x 0.811 / 5 = 6.0014). Every other September day is worked at its
    /// day norm 6.00. (S145's overtime figures for that week, 2.56 and 6.04 dated 6 September, retired with the week.)
    ///
    /// <para>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20, S1-3). Docker-gated, CI-pending. By hand: no overtime line. Monday 31
    /// August is no day of September, so September's norm is 22 x 6.00 = 132.00 (each day 7.40 x 0.811 = 6.0014, 6.00);
    /// worked 1-4 September 4 x 8.00 + 18 x 6.00 = 140.00; flex <b>+8.00</b>. Renamed from
    /// OpeningWeekFractionChange_Tue1Sep_OneSegmentMonth_Pays256And604_Dated6Sep.
    /// </para>
    ///
    /// What the fact pins now: a month whose only part is at fraction 0.811 from its first day gives flex +8.00 (a part at 1.0 would
    /// norm every day at 7.40 and give -22.80). The per-piece fraction pin, a mid-month change judged part by part (147.40 across
    /// a profile change), is <c>SplitMonthHostTests.CalculateAndExport_September_FractionChangeWed16Sep_PaysNoOvertime_RealEngine</c>
    /// (<c>SplitMonthHostTests.cs:164</c>). No mutation was run for this fact in S150; S145's MD-41 and MD-20 named a 31 August
    /// context piece that no longer exists and are not claimed.
    /// </summary>
    [Fact]
    public async Task OpeningWeekFractionChange_Tue1Sep_OneSegmentMonth_NoOvertime_FlexPlus800()
    {
        const string emp = "EMP-S145-WP6";
        await SeedEmployeeAsync(emp, "HK");
        await SupersedeProfileAsync(emp, fraction: 0.811m, position: null, effectiveFrom: Sep01);
        await SeedApprovedAsync(emp, "HK", Aug01, Aug31);
        await SeedWeekdaysAsync(emp, "HK", Aug31, Sep30, d =>
            d <= Sep04 ? 8.0m : 6.00m);

        var september = await CalculateAsync(emp, ProfileOf(emp, "HK", 0.811m), Sep01, Sep30);

        Assert.Multiple(
            () => Assert.Empty(OvertimeLines(september.Result)), // S150 TASK-15030-T: re-pinned (was OVERTIME_50 2.56 + OVERTIME_100 6.04 dated 6 September)
            () => Assert.Equal(8.00m, september.Recorder.Timeline.Single().FlexNewBalance()));
    }

    /// <summary>
    /// WP7 (refinement :607, "AC: 8.60 merarbejde"). The AC twin of WP6: the same fraction change and hours. AC
    /// paid the whole excess over the norm as <c>MERARBEJDE</c> (S145: 40.00 - 31.40 = <b>8.60</b>, dated 6 September, and
    /// nothing else); that week-based figure retired with the week.
    ///
    /// <para>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20). Docker-gated, CI-pending. By hand: no merarbejde line; the same month
    /// as WP6 for AC, so flex <b>+8.00</b> (norm 132.00, worked 140.00). Renamed from
    /// OpeningWeekFractionChange_Tue1Sep_AC_Merarbejde860.
    /// </para>
    ///
    /// Red conditions: as WP6 (the AC twin; a single part at 0.811 gives +8.00; no mutation run in S150; S145's MD-41 and MD-20
    /// are not claimed: they named a 31 August context piece that no longer exists).
    /// </summary>
    [Fact]
    public async Task OpeningWeekFractionChange_Tue1Sep_AC_NoMerarbejde_FlexPlus800()
    {
        const string emp = "EMP-S145-WP7";
        await SeedEmployeeAsync(emp, "AC");
        await SupersedeProfileAsync(emp, fraction: 0.811m, position: null, effectiveFrom: Sep01);
        await SeedApprovedAsync(emp, "AC", Aug01, Aug31);
        await SeedWeekdaysAsync(emp, "AC", Aug31, Sep30, d =>
            d <= Sep04 ? 8.0m : 6.00m);

        var september = await CalculateAsync(emp, ProfileOf(emp, "AC", 0.811m), Sep01, Sep30);

        Assert.Multiple(
            () => Assert.Empty(OvertimeLines(september.Result)), // S150 TASK-15030-T: re-pinned (was MERARBEJDE 8.60 dated 6 September)
            () => Assert.Equal(8.00m, september.Recorder.Timeline.Single().FlexNewBalance()));
    }

    // ═════════════════════════════════════════════════════════════════════
    // WP8 / WP9 / WP10 — the window contract (R6)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// WP8 (R6 table; refinement "Window contract", :608-612). September 2026, full-time HK, August APPROVED, every
    /// weekday INCLUDING Monday 31 August at exactly 7.40 h (C-W3). The norm figures cover the month's OWN days
    /// only: <c>NormHoursTotal</c> and <c>ActualHoursTotal</c> 22 x 7.40 = <b>162.80</b>, one <c>NORMAL_HOURS</c>
    /// line per September entry (the 22 September weekdays) and <b>none for 31 August</b>.
    ///
    /// What the fact pins now: payroll sends no piece before September (31 August is read, never sent), so the month's lines and
    /// totals are its own 22 days. S145's MD-42 (the engine starts the month at the first piece payroll sends) changes nothing here any
    /// more, so no MD-42 red is claimed. The engine half (days before the period accepted and read by nothing) is TASK-15073-T's fact
    /// 1h; the replay fact above (a piece before the period, <c>WeeklyPayrollTests.cs:515</c>) is the argued payroll-level candidate
    /// (argued, not run).
    /// </summary>
    [Fact]
    public async Task WindowContract_September_NormTotal16280_NoNormalHoursFor31Aug()
    {
        const string emp = "EMP-S145-WP8";
        await SeedEmployeeAsync(emp, "HK");
        await SeedApprovedAsync(emp, "HK", Aug01, Aug31);
        await SeedWeekdaysAsync(emp, "HK", Aug31, Sep30, _ => DayNorm);

        var september = await CalculateAsync(emp, ProfileOf(emp, "HK", 1.0m), Sep01, Sep30);

        var normal = LineItemsOf(september.Result, "NORMAL_HOURS");
        var norm = september.Result.RuleResults.Single(r => r.RuleId == "NORM_CHECK_37H");
        Assert.Multiple(
            () => Assert.Equal(
                Weekdays(Sep01, Sep30).ToList(),
                normal.Select(l => l.Date).OrderBy(d => d).ToList()),
            () => Assert.DoesNotContain(Aug31, normal.Select(l => l.Date)),
            () => Assert.Equal(162.80m, normal.Sum(l => l.Hours)),
            () => Assert.Equal(162.80m, norm.NormHoursTotal),
            () => Assert.Equal(162.80m, norm.ActualHoursTotal));
    }

    /// <summary>
    /// WP9 (R6 table; refinement :610, :612; N7), re-pinned. <b>Each part of a month is judged under its own
    /// position's configuration.</b> The fixture is <b>AC</b> with a position override it creates itself: an AC / OK26
    /// <c>SPECIALIST</c> override with <c>weekly_norm_hours</c> 35.0, in force from Monday 31 August 2026 (a Monday, on
    /// or before the change). The employee's position becomes <c>SPECIALIST</c> effective Wednesday 16 September, in
    /// the middle of the month, so the month has two segments. The twin (a second AC employee with the same hours, no
    /// position, calculated in the same fact, C-W6) is on the agreement's 37.0 h all month. Every day is worked at
    /// exactly 7.40 h (C-W3), so the actual hours and each wage type's total exported hours of the two employees are
    /// identical ("no export line change"; the changed employee's lines carry two period ranges, one per segment).
    /// <list type="bullet">
    /// <item>By hand, the norm row of 30 days of September 2026 (22 weekdays, no public holiday): 1-15 September hold 11
    /// weekdays (1-4, 7-11, 14-15) at 37.0 / 5 = 7.40 = 81.40; 16-30 September hold 11 weekdays (16-18, 21-25, 28-30) at
    /// 35.0 / 5 = 7.00 = 77.00. The changed employee's norm is 81.40 + 77.00 = <b>158.40</b>; the twin's is 22 x 7.40 =
    /// <b>162.80</b>; the difference is 11 x 0.40 = <b>4.40</b>.</item>
    /// </list>
    ///
    /// <para>
    /// S150 TASK-15073-T: re-pinned (the engine reports no norm period, so the fact can no longer read a week's
    /// governing Sunday or the period's reported length; its subject that survives is the per-position configuration).
    /// The assertions on the reported norm period are removed. Payroll resolves each piece's configuration through
    /// the production lookup (<c>ConfigResolutionService</c> over the fixture's database), because the compiled
    /// lookup the other facts use never reads the override row.
    /// Kind R, observed: on a local PostgreSQL 16 cluster the fact is green at this tip and green on the code before
    /// TASK-15073 (September 2026 holds no public holiday, so the month norm and the old weekday sum agree: 158.40 and
    /// 162.80). CI is the run of record.
    /// </para>
    ///
    /// Red condition, observed locally in a detached worktree: mutation MD-39 (the timeline takes one configuration
    /// from its first piece, here <c>pieces[0].Position</c> in <c>ResolvePieceConfigsAsync</c>; the first piece carries
    /// no position) gives the changed employee 162.80, and the assertions fail with <c>Expected: 158,40  Actual: 162,80</c>
    /// and <c>Expected: 4,40  Actual: 0,00</c>. The changed employee's own export lines are asserted part by part:
    /// 1-15 and 16-30 September each hold 11 weekdays at 7.40 h, so 11 NORMAL_HOURS lines of 7.40 h and 7.40 amount
    /// (rate 1.0), 81.40 h and 81.40 amount per part, on SLS_0110. Observed red under a one-day shift of the segment
    /// boundary (the profile change date read one day late): the parts become 1-16 (12 lines, 88.80) and 17-30 (10
    /// lines, 74.00), Expected: [(1-9, 15-9, ..., 11, 81,40, 81,40), (16-9, 30-9, ..., 11, 81,40, 81,40)]  Actual:
    /// [(1-9, 16-9, ..., 12, 88,80, 88,80), (17-9, 30-9, ..., 10, 74,00, 74,00)]. S145's MD-42 changes nothing here any more (payroll sends no
    /// piece before the month); no MD-42 red is claimed. The surviving fact WP5 pins April's pieces under the OK26 configuration; it was not run
    /// under a mutation.
    /// </summary>
    [Fact]
    public async Task WindowContract_PositionChangeWed16Sep_EachPartUnderItsOwnPositionsConfig_NoExportLineChange()
    {
        const string changed = "EMP-S145-WP9-CHG";
        const string twin = "EMP-S145-WP9-TWIN";
        const string position = "SPECIALIST"; // no seeded AC / OK26 override, so the fact owns the key
        await SeedOwnPositionOverrideAsync(); // AC / OK26 / SPECIALIST, weekly norm 35.0, from Monday 31 August 2026
        await SeedEmployeeAsync(changed, "AC");
        await SupersedeProfileAsync(changed, fraction: 1.0m, position: position, effectiveFrom: new DateOnly(2026, 9, 16));
        await SeedEmployeeAsync(twin, "AC");
        foreach (var emp in new[] { changed, twin })
        {
            await SeedApprovedAsync(emp, "AC", Aug01, Aug31);
            await SeedWeekdaysAsync(emp, "AC", Aug31, Sep30, _ => DayNorm);
        }

        var changedRun = await CalculateAsync(changed, ProfileOf(changed, "AC", 1.0m, position), Sep01, Sep30, productionConfigLookup: true);
        var twinRun = await CalculateAsync(twin, ProfileOf(twin, "AC", 1.0m), Sep01, Sep30, productionConfigLookup: true);

        // A position change splits the month into two segments, so the changed employee's lines carry two period
        // ranges; what must not change is each wage type's total hours.
        static List<(string?, string, decimal)> Exported(PeriodCalculationResult r) =>
            r.ExportLines
                .GroupBy(l => (l.SourceTimeType, l.WageType))
                .Select(g => (g.Key.SourceTimeType, g.Key.WageType, g.Sum(l => l.Hours)))
                .OrderBy(l => l.Item1, StringComparer.Ordinal).ThenBy(l => l.Item2, StringComparer.Ordinal)
                .ToList();
        static CalculationResult NormRow(PeriodCalculationResult r) => r.RuleResults.Single(x => x.RuleId == "NORM_CHECK_37H");

        Assert.Multiple(
            () => Assert.Equal(158.40m, NormRow(changedRun.Result).NormHoursTotal),
            () => Assert.Equal(162.80m, NormRow(twinRun.Result).NormHoursTotal),
            () => Assert.Equal(4.40m, NormRow(twinRun.Result).NormHoursTotal - NormRow(changedRun.Result).NormHoursTotal),
            () => Assert.Equal(162.80m, NormRow(changedRun.Result).ActualHoursTotal),
            () => Assert.NotEmpty(twinRun.Result.ExportLines),
            () => Assert.Equal(Exported(twinRun.Result), Exported(changedRun.Result)),
            // The changed employee's own lines, part by part: 1-15 and 16-30 September each hold 11 weekdays at 7.40 h on
            // the NORMAL_HOURS rate 1.0, so 11 lines of 7.40 h and 7.40 amount, 81.40 h and 81.40 amount in each part, on
            // the OK26 normal-hours wage type SLS_0110, and nothing else is exported.
            () => Assert.Equal(
                [(Sep01, Sep15, "NORMAL_HOURS", "SLS_0110", 11, 81.40m, 81.40m),
                 (Sep16, Sep30, "NORMAL_HOURS", "SLS_0110", 11, 81.40m, 81.40m)],
                changedRun.Result.ExportLines
                    .GroupBy(l => (l.PeriodStart, l.PeriodEnd, l.SourceTimeType, l.WageType))
                    .OrderBy(g => g.Key.PeriodStart)
                    .Select(g => (g.Key.PeriodStart, g.Key.PeriodEnd, g.Key.SourceTimeType, g.Key.WageType, g.Count(), g.Sum(l => l.Hours), g.Sum(l => l.Amount)))
                    .ToList()),
            () => Assert.All(changedRun.Result.ExportLines, l => Assert.Equal(7.40m, l.Hours)),
            () => Assert.All(changedRun.Result.ExportLines, l => Assert.Equal(7.40m, l.Amount)));
    }

    /// <summary>
    /// An ACTIVE AC / OK26 SPECIALIST position override, weekly norm 35.0 from Monday 31 August 2026, created by SQL, head and its dated version (the
    /// compiled and seeded overrides carry none that the monthly core reads for pay). Both statements are
    /// compile-time constants with the values inlined, never user input.
    /// </summary>
    private async Task SeedOwnPositionOverrideAsync()
    {
        Assert.Equal(1, await ExecuteAsync(
            "INSERT INTO position_override_configs (override_id, agreement_code, ok_version, position_code, status, " +
            "weekly_norm_hours, created_by, description, applies_from) VALUES " +
            "('9a4d2b50-0a3e-4b1c-8d6f-5b7c1e2f3a49', 'AC', 'OK26', 'SPECIALIST', 'ACTIVE', 35.0, 'tester', " +
            "'WP9: the fixture''s own weekly-norm override', '2026-08-31')"));
        Assert.Equal(1, await ExecuteAsync(
            "INSERT INTO position_override_config_versions (override_id, applies_from, state, weekly_norm_hours, recorded_by) " +
            "VALUES ('9a4d2b50-0a3e-4b1c-8d6f-5b7c1e2f3a49', '2026-08-31', 'ACTIVE', 35.0, 'tester')"));
    }

    /// <summary>
    /// WP10 (R6 table; refinement :611). An AC_RESEARCH September keeps its days / 365 total: annual-activity norm
    /// 1924 h x 30 September days / 365 = 57720 / 365 = <b>158.136986</b> (to six decimals; 31 August is the day before the month:
    /// read, never sent, and NOT counted: 31 days would give 163.40). <c>ActualHoursTotal</c> 22 x 7.40 = 162.80, and no
    /// overtime or merarbejde line is paid (the annual mode is not judged by weekday norms). August APPROVED; every
    /// weekday at 7.40 h.
    ///
    /// What the fact pins now: the 30-day total, because payroll sends no piece before September. S145's MD-42 (the core starts at
    /// the first piece payroll sends) changes nothing here any more, so no MD-42 red is claimed; an engine that counted 31 August would
    /// need payroll to send it (the replay fact at <c>:515</c> and TASK-15073-T's fact 1h, argued, not run). MU-10 covers the
    /// arithmetic at Unit level.
    /// </summary>
    [Fact]
    public async Task WindowContract_AcResearch_AnnualTotalKept()
    {
        const string emp = "EMP-S145-WP10";
        await SeedEmployeeAsync(emp, "AC_RESEARCH");
        await SeedApprovedAsync(emp, "AC_RESEARCH", Aug01, Aug31);
        await SeedWeekdaysAsync(emp, "AC_RESEARCH", Aug31, Sep30, _ => DayNorm);

        var september = await CalculateAsync(emp, ProfileOf(emp, "AC_RESEARCH", 1.0m), Sep01, Sep30);

        var norm = september.Result.RuleResults.Single(r => r.RuleId == "NORM_CHECK_37H");
        Assert.Multiple(
            () => Assert.Equal(158.136986m, Math.Round(norm.NormHoursTotal!.Value, 6)),
            () => Assert.Equal(162.80m, norm.ActualHoursTotal),
            () => Assert.Empty(OvertimeLines(september.Result)));
    }

    // ═════════════════════════════════════════════════════════════════════
    // WP11 — flex across two months
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// WP11 (refinement "Flex (Stage A part, R9)", :617). Full-time HK, August and September APPROVED. September
    /// is worked at norm + 10 h: 9.0 h per weekday on 14-18 September (+8.00) and 7.8 h per weekday on 21-25
    /// September (+2.00); every other day (31 August, the day before the month, and the September days not named; 28-30 September are September
    /// days in September's piece, C-W2), at exactly the day norm 7.40. Opening balance 95.
    /// <list type="bullet">
    /// <item>September: delta = worked 172.80 - norm 162.80 = +10.00; 95 + 10 = 105 exceeds the HK cap 100, so
    /// <c>NewBalance</c> is <b>100.00</b> and exactly one <c>FLEX_PAYOUT</c> of <b>5.00</b> is paid, dated 30
    /// September. (Today September would pay out 130.8: the month judged against one week.)</item>
    /// <item>October, fed the 100.00 and worked at norm: no <c>FLEX_PAYOUT</c> and the balance stays 100.00.</item>
    /// </list>
    /// S150 TASK-15031-T: re-pinned (r3.1 S1-7, ADR-043 D6, RQ-j: the central 100 h cap and the automatic payout are
    /// retired; kind F, Docker, CI-pending). The profile here has no local plus cap, so the month closes where the
    /// arithmetic puts it and the engine says "no flex cap configured". By hand: delta +10.00 as above; 95 + 10 -
    /// 0 - 0 + 0 = <b>105.00</b>, no <c>FLEX_PAYOUT</c> line. October, fed the recorded 105 (the seed below) and worked
    /// at norm: delta 0, closing 105.00, no line. The two paragraphs above describe the retired clamp. Renamed from
    /// Flex_TwoMonths_SeptemberPaysOut500Dated30Sep_OctoberFed100_NoPayout.
    /// The balance is read from the engine's own timeline response (<c>flex.newBalance</c>), which is what the next
    /// month is fed.
    ///
    /// Red conditions (Docker-gated, CI-verified): mutation MD-29 (the per-plan lane's opening flex is 0): the
    /// engine receives 0 instead of 95, so 0 + 10 = 10 stays under the cap: no payout, <c>NewBalance</c> 10.00, and
    /// the payout and balance assertions trip.
    /// </summary>
    [Fact]
    public async Task Flex_TwoMonths_NoCentralCap_SeptemberCloses105_NoPayout_OctoberFed105()
    {
        const string emp = "EMP-S145-WP11";
        await SeedEmployeeAsync(emp, "HK");
        await SeedApprovedAsync(emp, "HK", Aug01, Aug31);
        await SeedApprovedAsync(emp, "HK", Sep01, Sep30);
        await SeedWeekdaysAsync(emp, "HK", Aug31, Oct30, d =>
            d >= Sep14 && d <= Sep18 ? 9.0m
            : d >= Sep21 && d <= Sep25 ? 7.8m
            : DayNorm);

        // S146 R-14: no caller hands in an opening. August closed at 95 (employed, so September chains to it,
        // case 4a); September closed at 105 (S150 TASK-15031-T: re-pinned from the capped 100), which October is fed by the
        // ledger in the same way (a recorded September, so October is not refused 'prior month not recorded').
        await FlexLedgerSeed.SeedAsync(_container.GetConnectionString(), emp, Aug01, closing: 95m);
        var september = await CalculateAsync(emp, ProfileOf(emp, "HK", 1.0m), Sep01, Sep30);
        await FlexLedgerSeed.SeedAsync(
            _container.GetConnectionString(), emp, Sep01, closing: 105m, opening: 95m,
            provenance: FlexLedgerOpening.Chained);
        var october = await CalculateAsync(emp, ProfileOf(emp, "HK", 1.0m), Oct01, Oct31);

        Assert.Multiple(
            // S150 TASK-15031-T: re-pinned (was one FLEX_PAYOUT of 5.00 dated 30 September, closing 100.00).
            () => Assert.Empty(LineItemsOf(september.Result, "FLEX_PAYOUT")),
            () => Assert.Equal(105.00m, september.Recorder.Timeline.Single().FlexNewBalance()),
            () => Assert.Empty(LineItemsOf(october.Result, "FLEX_PAYOUT")),
            () => Assert.Equal(105.00m, october.Recorder.Timeline.Single().FlexNewBalance()));
    }

    // ═════════════════════════════════════════════════════════════════════
    // WP12 — the dated key (QUAL-150)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// WP12 (refinement "Dated key (QUAL-150)", :630-634). June 2026 starts on a Monday, so no hours before the month are
    /// involved. The request body carries a STALE position
    /// (<c>STALE_POS</c>); the employee's dated record (<c>employee_profiles</c>) says <c>DATED_POS</c>. A
    /// position-specific wage-type row exists for the dated position only (<c>NORMAL_HOURS</c> to
    /// <c>SLS_0110_DATEDPOS</c>); the generic row <c>SLS_0110</c> is what a lookup under the stale position falls
    /// back to. Expected: the five NORMAL_HOURS export lines (1-5 June, 7.40 h each) map under the dated record's
    /// position, so every one carries <c>SLS_0110_DATEDPOS</c>.
    ///
    /// Red conditions (Docker-gated, CI-verified): mutation MD-30 (the <c>WtmNaturalKey</c> hydrator returns the
    /// request profile's key for every segment): the lookup runs under <c>STALE_POS</c>, finds no row, falls back
    /// to <c>SLS_0110</c>, and the wage-type assertion trips. (On master the key is hydrated once from the request
    /// profile, which is exactly this behaviour.)
    /// </summary>
    [Fact]
    public async Task DatedKey_StaleBodyPosition_MapsWithDatedRecordPosition()
    {
        const string emp = "EMP-S145-WP12";
        await SeedEmployeeAsync(emp, "HK", position: "DATED_POS");
        await ExecuteAsync(
            """
            INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, position, description, effective_from)
            VALUES ('NORMAL_HOURS', 'SLS_0110_DATEDPOS', 'OK26', 'HK', 'DATED_POS', 'S145 WP12 dated-position row', DATE '2020-01-01')
            ON CONFLICT DO NOTHING
            """);
        await SeedWeekdaysAsync(emp, "HK", Jun01, Jun05, _ => DayNorm);

        var june = await CalculateAsync(emp, ProfileOf(emp, "HK", 1.0m, "STALE_POS"), Jun01, Jun30);

        var normalExport = june.Result.ExportLines.Where(l => l.SourceTimeType == "NORMAL_HOURS").ToList();
        Assert.Multiple(
            () => Assert.Equal(5, normalExport.Count),
            () => Assert.All(normalExport, l => Assert.Equal("SLS_0110_DATEDPOS", l.WageType)));
    }

    // ═════════════════════════════════════════════════════════════════════
    // Calculation harness
    // ═════════════════════════════════════════════════════════════════════

    private sealed record MonthRun(PeriodCalculationResult Result, RecordingHandler Recorder);

    /// <summary>One PCS built per calculation over a fresh recording wrapper of the in-process real engine, so a
    /// fact reads exactly the timeline calls its own calculation made. The signature carries NO hours (R14): PCS
    /// reads them itself through the registered reader.</summary>
    private async Task<MonthRun> CalculateAsync(
        string employeeId,
        EmploymentProfile profile,
        DateOnly periodStart,
        DateOnly periodEnd,
        bool productionConfigLookup = false)
    {
        var recorder = new RecordingHandler(_engine.Server.CreateHandler());
        var pcs = BuildPcs(recorder, productionConfigLookup);
#pragma warning disable CS0618 // The planless shim IS the surviving production path (/calculate-and-export).
        var outcome = await pcs.CalculateWithOutcomeAsync(
            profile, periodStart, periodEnd,
            authorizationHeader: "Bearer " + MintGlobalAdminToken());
#pragma warning restore CS0618
        Assert.True(outcome.Result.Success, $"{employeeId} {periodStart:yyyy-MM}: {outcome.Result.ErrorMessage}");
        return new MonthRun(outcome.Result, recorder);
    }

    /// <summary>The production DI shape, hand-built: every optional dependency the Payroll host registers, the REAL
    /// hours reader and the REAL approval adapter (R26, R25).</summary>
    private PeriodCalculationService BuildPcs(HttpMessageHandler engineHandler, bool productionConfigLookup = false)
    {
        var wtmRepo = new WageTypeMappingRepository(_db);
        var mappingService = new PayrollMappingService(_db, NullLogger<PayrollMappingService>.Instance, wtmRepo);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ServiceUrls:RuleEngine"] = "http://rule-engine.test" })
            .Build();
        var agreementCodes = new UserAgreementCodeRepository(_db);

        return new PeriodCalculationService(
            new SingleClientFactory(engineHandler),
            mappingService,
            new PostgresSegmentManifestStore(_db, _store, _store),
            configuration,
            NullLogger<PeriodCalculationService>.Instance,
            classificationProvider: new LiveClassifications(),
            localAgreementProfileRepo: null,
            profileResolver: new EmploymentProfileResolver(_db, agreementCodes),
            employmentWindowResolver: new EmploymentWindowResolver(_db),
            employeeProfileRepo: new EmployeeProfileRepository(_db),
            userAgreementCodeRepo: agreementCodes,
            hoursReader: new ProjectionHoursReader(_db,
                new TimeEntryProjectionRepository(_db), new AbsenceProjectionRepository(_db)),
            // S148 TASK-14822-T: not about transfers; a fake answering "no transfer dates" (the service refuses a plan without an organisation reader).
            organisationHistoryReader: new Segmentation.TestFixtures.NoTransferDates(),
            // S150 TASK-15013-T (R-D16): not about membership or customs; fakes answering "no HR-facts rows" (on the scheme) and "no customs" (the service refuses a plan without these readers).
            employeeHrFactsReader: new Segmentation.TestFixtures.NoHrFactsRows(),
            // S150 TASK-15061-T (R-D82): a Docker fixture: the production reader over the fixture's database (the table is in init.sql; no row means no exception).
            flexCapExceptionReader: new PostgresFlexCapExceptionReader(_db),
            customaryDayReader: new Segmentation.TestFixtures.NoCustoms(),
            // S148 TASK-14828-T: not about configurations; a fake answering the compiled config (the service refuses a calculation without a lookup).
            // S150 TASK-15073-T: WP9 alone asks for the production lookup (ConfigResolutionService over the fixture's database), because it is about what payroll reads from the database.
            configLookup: productionConfigLookup
                ? new ConfigResolutionService(
                    new AgreementConfigRepository(_db),
                    new LocalConfigurationRepository(_db),
                    new PositionOverrideRepository(_db),
                    new LocalAgreementProfileRepository(_db),
                    NullLogger<ConfigResolutionService>.Instance)
                : new StatsTid.Tests.Shared.EngineConfigRequests.CompiledLookup(),
            // S146 R-14: the production reader over payroll_export_records (the full schema is applied); a fact that
            // needs a non-zero opening seeds a ledger record with FlexLedgerSeed, the rest read an empty ledger.
            flexLedgerReader: new PostgresFlexLedgerReader(_db));
    }

    // ═════════════════════════════════════════════════════════════════════
    // Reading results
    // ═════════════════════════════════════════════════════════════════════

    private static List<CalculationLineItem> LineItemsOf(PeriodCalculationResult result, string timeType) =>
        result.RuleResults.SelectMany(r => r.LineItems).Where(li => li.TimeType == timeType).ToList();

    /// <summary>Every overtime / merarbejde line, ordered by time type (ordinal) then date.</summary>
    private static List<(string TimeType, decimal Hours, DateOnly Date)> OvertimeLines(PeriodCalculationResult result) =>
        result.RuleResults
            .SelectMany(r => r.LineItems)
            .Where(li => li.TimeType is "OVERTIME_50" or "OVERTIME_100" or "MERARBEJDE")
            .OrderBy(li => li.TimeType, StringComparer.Ordinal).ThenBy(li => li.Date)
            .Select(li => (li.TimeType, li.Hours, li.Date))
            .ToList();

    /// <summary>The export lines that carry overtime: (wage type, hours), ordered by wage type.</summary>
    private static List<(string WageType, decimal Hours)> ExportedOvertime(PeriodCalculationResult result) =>
        result.ExportLines
            .Where(l => l.SourceTimeType is "OVERTIME_50" or "OVERTIME_100")
            .OrderBy(l => l.WageType, StringComparer.Ordinal)
            .Select(l => (l.WageType, l.Hours))
            .ToList();

    // ═════════════════════════════════════════════════════════════════════
    // Dates
    // ═════════════════════════════════════════════════════════════════════

    private static readonly DateOnly Mar01 = new(2026, 3, 1);
    private static readonly DateOnly Mar30 = new(2026, 3, 30);
    private static readonly DateOnly Mar31 = new(2026, 3, 31);
    private static readonly DateOnly Apr01 = new(2026, 4, 1);
    private static readonly DateOnly Apr03 = new(2026, 4, 3);
    private static readonly DateOnly Apr05 = new(2026, 4, 5);
    private static readonly DateOnly Apr30 = new(2026, 4, 30);
    private static readonly DateOnly Jun01 = new(2026, 6, 1);
    private static readonly DateOnly Jun05 = new(2026, 6, 5);
    private static readonly DateOnly Jun30 = new(2026, 6, 30);
    private static readonly DateOnly Jul01 = new(2026, 7, 1);
    private static readonly DateOnly Jul27 = new(2026, 7, 27);
    private static readonly DateOnly Jul31 = new(2026, 7, 31);
    private static readonly DateOnly Aug01 = new(2026, 8, 1);
    private static readonly DateOnly Aug02 = new(2026, 8, 2);
    private static readonly DateOnly Aug10 = new(2026, 8, 10);
    private static readonly DateOnly Aug16 = new(2026, 8, 16);
    private static readonly DateOnly Aug24 = new(2026, 8, 24);
    private static readonly DateOnly Aug30 = new(2026, 8, 30);
    private static readonly DateOnly Aug31 = new(2026, 8, 31);
    private static readonly DateOnly Sep01 = new(2026, 9, 1);
    private static readonly DateOnly Sep04 = new(2026, 9, 4);
    private static readonly DateOnly Sep15 = new(2026, 9, 15);
    private static readonly DateOnly Sep16 = new(2026, 9, 16);
    private static readonly DateOnly Sep06 = new(2026, 9, 6);
    private static readonly DateOnly Sep14 = new(2026, 9, 14);
    private static readonly DateOnly Sep18 = new(2026, 9, 18);
    private static readonly DateOnly Sep20 = new(2026, 9, 20);
    private static readonly DateOnly Sep21 = new(2026, 9, 21);
    private static readonly DateOnly Sep25 = new(2026, 9, 25);
    private static readonly DateOnly Sep28 = new(2026, 9, 28);
    private static readonly DateOnly Sep30 = new(2026, 9, 30);
    private static readonly DateOnly Oct01 = new(2026, 10, 1);
    private static readonly DateOnly Oct02 = new(2026, 10, 2);
    private static readonly DateOnly Oct04 = new(2026, 10, 4);
    private static readonly DateOnly Oct12 = new(2026, 10, 12);
    private static readonly DateOnly Oct18 = new(2026, 10, 18);
    private static readonly DateOnly Oct25 = new(2026, 10, 25);
    private static readonly DateOnly Oct26 = new(2026, 10, 26);
    private static readonly DateOnly Oct30 = new(2026, 10, 30);
    private static readonly DateOnly Oct31 = new(2026, 10, 31);

    private static IEnumerable<DateOnly> Weekdays(DateOnly from, DateOnly to)
    {
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                continue;
            yield return d;
        }
    }

    // ═════════════════════════════════════════════════════════════════════
    // Seeding
    // ═════════════════════════════════════════════════════════════════════

    private static EmploymentProfile ProfileOf(string employeeId, string agreementCode, decimal fraction, string? position = null) => new()
    {
        EmployeeId = employeeId,
        AgreementCode = agreementCode,
        OkVersion = "OK26",
        EmploymentCategory = "Standard",
        PartTimeFraction = fraction,
        Position = position,
        OrgId = OrgId,
    };

    /// <summary>users + employee_profiles + user_agreement_codes with the history-covering '0001-01-01' rows (the
    /// dated record equals the request profile, C-W4) + the organization.</summary>
    private async Task SeedEmployeeAsync(string employeeId, string agreementCode, string? position = null)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await RegressionSeed.SeedEmployeeAsync(
            conn, employeeId, OrgId, agreementCode, "OK26", partTimeFraction: 1.0m, position: position);
    }

    private async Task SetEmploymentWindowAsync(string employeeId, DateOnly? start, DateOnly? end)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "UPDATE users SET employment_start_date = @s, employment_end_date = @e WHERE user_id = @id", conn);
        cmd.Parameters.AddWithValue("id", employeeId);
        cmd.Parameters.AddWithValue("s", (object?)start ?? DBNull.Value);
        cmd.Parameters.AddWithValue("e", (object?)end ?? DBNull.Value);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }

    /// <summary>Closes the live profile row at <paramref name="effectiveFrom"/> (end-exclusive) and inserts the
    /// successor with the new fraction and position.</summary>
    private async Task SupersedeProfileAsync(string employeeId, decimal fraction, string? position, DateOnly effectiveFrom)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using (var close = new NpgsqlCommand(
            "UPDATE employee_profiles SET effective_to = @from WHERE employee_id = @id AND effective_to IS NULL", conn, tx))
        {
            close.Parameters.AddWithValue("id", employeeId);
            close.Parameters.AddWithValue("from", effectiveFrom);
            Assert.Equal(1, await close.ExecuteNonQueryAsync());
        }
        await using (var insert = new NpgsqlCommand(
            """
            INSERT INTO employee_profiles (
                profile_id, employee_id, part_time_fraction, position,
                effective_from, effective_to, version, employment_category)
            VALUES (gen_random_uuid(), @id, @fraction, @position, @from, NULL, 1,
                    (SELECT u.employment_category FROM users u WHERE u.user_id = @id))
            """, conn, tx))
        {
            insert.Parameters.AddWithValue("id", employeeId);
            insert.Parameters.AddWithValue("fraction", fraction);
            insert.Parameters.AddWithValue("position", (object?)position ?? DBNull.Value);
            insert.Parameters.AddWithValue("from", effectiveFrom);
            Assert.Equal(1, await insert.ExecuteNonQueryAsync());
        }
        await tx.CommitAsync();
    }

    /// <summary>An APPROVED monthly approval period (R26: the previous month, seeded at repository level).</summary>
    private async Task SeedApprovedAsync(string employeeId, string agreementCode, DateOnly periodStart, DateOnly periodEnd)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO approval_periods (
                period_id, employee_id, org_id, period_start, period_end, period_type, status,
                submitted_at, submitted_by, approved_by, approved_at, agreement_code, ok_version)
            VALUES (
                gen_random_uuid(), @emp, @org, @start, @end, 'MONTHLY', 'APPROVED',
                NOW(), @emp, 'ROOT-S145', NOW(), @agreement, 'OK26')
            """, conn);
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("org", OrgId);
        cmd.Parameters.AddWithValue("start", periodStart);
        cmd.Parameters.AddWithValue("end", periodEnd);
        cmd.Parameters.AddWithValue("agreement", agreementCode);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }

    /// <summary>One RAW time-entry projection row per WEEKDAY in [from, to]: one registration for the day, no task,
    /// the S145 columns left to their defaults (a current TIME_POST row).</summary>
    private async Task SeedWeekdaysAsync(
        string employeeId, string agreementCode, DateOnly from, DateOnly to, Func<DateOnly, decimal> hoursFor)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        foreach (var date in Weekdays(from, to))
        {
            await using var cmd = new NpgsqlCommand(
                """
                INSERT INTO time_entries_projection
                    (event_id, employee_id, date, hours, agreement_code, ok_version,
                     voluntary_unsocial_hours, occurred_at, outbox_id)
                VALUES
                    (gen_random_uuid(), @emp, @date, @hours, @agreement, 'OK26', FALSE, NOW(), @outbox)
                """, conn);
            cmd.Parameters.AddWithValue("emp", employeeId);
            cmd.Parameters.AddWithValue("date", date);
            cmd.Parameters.AddWithValue("hours", hoursFor(date));
            cmd.Parameters.AddWithValue("agreement", agreementCode);
            cmd.Parameters.AddWithValue("outbox", _outboxSeq++);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }
    }

    private async Task<int> ExecuteAsync(string sql)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): every caller passes a compile-time test constant
        // (WP5's mapping update, WP9's two override inserts, WP12's mapping row) — never user input.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        return await cmd.ExecuteNonQueryAsync();
    }

    // ═════════════════════════════════════════════════════════════════════
    // The in-process real engine, with a recording wrapper
    // ═════════════════════════════════════════════════════════════════════

    private static string MintGlobalAdminToken()
    {
        var tokenService = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = PayrollHostFactory.DevSigningKey,
            ExpirationMinutes = 60,
        });
        return tokenService.GenerateToken(
            employeeId: "ROOT-S145",
            name: "ROOT-S145",
            role: StatsTidRoles.GlobalAdmin,
            agreementCode: "AC",
            orgId: null,
            scopes: new[] { new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL") });
    }

    /// <summary>The REAL Rule Engine hosted in-process (copied from <c>PayrollHostFactory</c>'s private twin: the
    /// house idiom for a private fixture). JWT settings go into host configuration so the bearer token PCS forwards
    /// validates against the dev key.</summary>
    private sealed class RuleEngineHost : WebApplicationFactory<RuleRegistry>
    {
        protected override IHost CreateHost(IHostBuilder builder)
        {
            builder.ConfigureHostConfiguration(cfg => cfg.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Jwt:SigningKey"] = PayrollHostFactory.DevSigningKey,
                    ["Jwt:Issuer"] = "statstid",
                    ["Jwt:Audience"] = "statstid",
                }));
            return base.CreateHost(builder);
        }
    }

    /// <summary>One <c>/api/rules/evaluate-timeline</c> call: the request and the response exactly as sent and
    /// received (the real engine's own answer).</summary>
    private sealed record TimelineCall(string RequestJson, string ResponseJson)
    {
        public sealed record Piece(DateOnly From, DateOnly To, decimal PartTimeFraction, string AgreementCode, string? Position);

        public IReadOnlyList<(DateOnly Date, decimal Hours)> EntryHours()
        {
            using var doc = JsonDocument.Parse(RequestJson);
            return doc.RootElement.GetProperty("entries").EnumerateArray()
                .Select(e => (DateOnly.Parse(e.GetProperty("date").GetString()!, CultureInfo.InvariantCulture), e.GetProperty("hours").GetDecimal()))
                .ToList();
        }

        public IReadOnlyList<Piece> Pieces()
        {
            using var doc = JsonDocument.Parse(RequestJson);
            return doc.RootElement.GetProperty("pieces").EnumerateArray()
                .Select(p => new Piece(
                    DateOnly.Parse(p.GetProperty("from").GetString()!, CultureInfo.InvariantCulture),
                    DateOnly.Parse(p.GetProperty("to").GetString()!, CultureInfo.InvariantCulture),
                    p.GetProperty("partTimeFraction").GetDecimal(),
                    p.GetProperty("agreementCode").GetString()!,
                    p.TryGetProperty("position", out var pos) && pos.ValueKind == JsonValueKind.String ? pos.GetString() : null))
                .ToList();
        }

        /// <summary>Each request piece's dates and its <c>config.okVersion</c> (the configuration payroll sent with it).</summary>
        public IReadOnlyList<(DateOnly From, DateOnly To, string OkVersion)> PieceConfigOkVersions()
        {
            using var doc = JsonDocument.Parse(RequestJson);
            return doc.RootElement.GetProperty("pieces").EnumerateArray()
                .Select(p => (
                    DateOnly.Parse(p.GetProperty("from").GetString()!, CultureInfo.InvariantCulture),
                    DateOnly.Parse(p.GetProperty("to").GetString()!, CultureInfo.InvariantCulture),
                    p.GetProperty("config").GetProperty("okVersion").GetString()!))
                .ToList();
        }

        public decimal FlexNewBalance()
        {
            using var doc = JsonDocument.Parse(ResponseJson);
            return doc.RootElement.GetProperty("flex").GetProperty("newBalance").GetDecimal();
        }

        /// <summary>The engine's <c>flex</c> block as answered (S150 TASK-15031-T: the exit members, read by WP4).</summary>
        public JsonElement FlexJson()
        {
            using var doc = JsonDocument.Parse(ResponseJson);
            return doc.RootElement.GetProperty("flex").Clone();
        }
    }

    /// <summary>Forwards every call to the real engine and keeps the timeline calls. The per-plan lane makes ONE
    /// timeline call per calculation; the facts read it as the observation point of what PCS sent and what the
    /// engine resolved.</summary>
    private sealed class RecordingHandler : DelegatingHandler
    {
        private readonly List<TimelineCall> _timeline = new();

        public RecordingHandler(HttpMessageHandler inner) : base(inner) { }

        public IReadOnlyList<TimelineCall> Timeline
        {
            get { lock (_timeline) return _timeline.ToList(); }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var isTimeline = request.RequestUri?.AbsolutePath.EndsWith("/api/rules/evaluate-timeline", StringComparison.Ordinal) == true;
            var requestJson = isTimeline && request.Content is not null
                ? await request.Content.ReadAsStringAsync(cancellationToken)
                : null;

            var response = await base.SendAsync(request, cancellationToken);

            if (isTimeline && response.StatusCode == HttpStatusCode.OK)
            {
                await response.Content.LoadIntoBufferAsync();
                var responseJson = await response.Content.ReadAsStringAsync(cancellationToken);
                lock (_timeline) _timeline.Add(new TimelineCall(requestJson ?? "{}", responseJson));
            }
            return response;
        }
    }

    private sealed class SingleClientFactory : IHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;
        public SingleClientFactory(HttpMessageHandler handler) => _handler = handler;
        public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
    }

    private sealed class LiveClassifications : IRuleClassificationProvider
    {
        public IReadOnlyList<RuleClassification> GetClassifications() => LiveSet;
    }
}
