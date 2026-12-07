using System.Net;
using static StatsTid.Tests.Regression.Payroll.FlexRecordingWorld;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S150 / TASK-15044-T (AC-2.10, AC-2.11; r3.1 REF:198-202, REF:301-308; C3-R1; R4, R5, R16; rulings R-D61, R-D62,
/// R-5a-139) - the stale-month refusal end to end: payroll compares every recorded month's flex-membership stretches with
/// the person's membership history as it is today, and refuses to calculate a later month, naming the earliest recorded
/// month that no longer matches, until HR corrects it.
///
/// <para>
/// <b>In plain language.</b> Every paid month records the flex-scheme membership it was paid on, as text
/// (<c>2026-02-01..2026-03-01 ON</c>: February's days plus the day after, on the scheme). If HR later changes that history,
/// the month's recorded balance may be wrong, so payroll stops before paying any later month and names the earliest such
/// month (<c>payroll-prior-month-stale</c>). HR recalculates it; the correction rewrites its text from today's history; the
/// next attempt names the next stale month, if any. These facts prove three things with real months: the right month is
/// named in each shape r3.1 lists; nothing is refused when only employment dates moved (a false alarm would stop pay for
/// nothing); and no month is named whose correction could not fix it (a dead end would stop pay for ever).
/// </para>
///
/// <para>
/// <b>By hand.</b> HK, fraction 1.0, 7.40 h on every working weekday unless named (no hours on a public holiday: 1 January,
/// 2, 3 and 6 April, 14 and 25 May 2026), no local profile (no cap). Flex settles monthly on 7.40 h per working day
/// (ADR-043 D1), so a month worked at 7.40 h a day closes where it opened, and an extra hour is +1.00. Months opening on
/// another day than Monday need the month before APPROVED (the opening week's check), so each fact approves it. 2026
/// weekdays used, each checked: Monday 29 December 2025; Monday 2, Tuesday 3, Tuesday 10, Sunday 15, Monday 16, Friday 20,
/// Monday 23 February; Tuesday 10 March; Monday 27 April; Tuesday 5 May; Monday 1, Tuesday 2, Wednesday 10, Monday 15,
/// Monday 22 June; Wednesday 1, Tuesday 14, Wednesday 15 July. A stretches text runs over the month's calendar days plus the
/// day after, from membership facts only (null = on), in the column's documented format.
/// </para>
///
/// <para>
/// <b>Inputs.</b> Membership through the HR-facts writer, exports and corrections through payroll's own routes (the real
/// Payroll host, the real Rule Engine), as <see cref="FlexRecordingWorld"/> does. By SQL, and why: the person, worked hours
/// and approvals (no writer in these hosts' scope), and the employment dates (no writer here sets
/// <c>users.employment_*_date</c> alone; an employment-date correction is that UPDATE). The writer refuses a person who has
/// left, so a leaver's membership is saved while they are still employed and the last day is set after.
/// </para>
///
/// <para>
/// <b>Kinds.</b> F: fails on master (<c>567cadb1</c>, where the walk compares links only and nothing compares stretches), the
/// production behaviour named in its docstring. R: holds on master; its RED is the named plan mutation (CI-M2).
/// Docker-gated: <b>CI-pending</b>, never locally green (run here only on a throwaway local PostgreSQL 16 cluster).
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class StaleMonthWalkTests : IClassFixture<FlexLedgerHostFixture>, IAsyncLifetime
{
    private static readonly DateOnly Dec25 = new(2025, 12, 1);
    private static readonly DateOnly Jan = new(2026, 1, 1);
    private static readonly DateOnly Feb = new(2026, 2, 1);
    private static readonly DateOnly Mar = new(2026, 3, 1);
    private static readonly DateOnly Apr = new(2026, 4, 1);
    private static readonly DateOnly May = new(2026, 5, 1);
    private static readonly DateOnly Jun = new(2026, 6, 1);
    private static readonly DateOnly Jul = new(2026, 7, 1);
    private static readonly DateOnly Aug = new(2026, 8, 1);

    /// <summary>The 2026 public holidays inside the months these facts use (<c>DanishCalendar</c>): no hours, no norm.</summary>
    private static readonly DateOnly[] Holidays =
    {
        new(2026, 1, 1), new(2026, 4, 2), new(2026, 4, 3), new(2026, 4, 6), new(2026, 5, 14), new(2026, 5, 25),
    };

    private readonly FlexLedgerHostFixture _fx;
    private FlexRecordingWorld _w = null!;

    public StaleMonthWalkTests(FlexLedgerHostFixture fx) => _fx = fx;

    public Task InitializeAsync()
    {
        _w = FlexRecordingWorld.Create(_fx);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _w.DisposeAsync();

    // ═════════════════════════════════════════════════════════════════════
    // AC-2.10: the undo (REF:301)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI; the name is contract).</b> AC-2.10, REF:301, in this order:
    /// <list type="number">
    ///   <item>HR records off from Monday 1 June. May is exported (<c>LEDGER_START</c> 0; 3.00 h extra on Tuesday 5 May,
    ///   so +3.00): its stretch ends on 31 May and the day after is off, so it holds the exit (31 May,
    ///   <c>LEFT_SCHEME</c>), forfeits 3.00 and closes at 0, on <c>2026-05-01..2026-05-31 ON; 2026-06-01..2026-06-01 OFF</c>.</item>
    ///   <item>HR saves "on" at the same date (the writer updates the row in place). The worklist lists May
    ///   (<c>EXPORTED_MONTH</c> 2026-05, trigger <c>HR_FACTS_CHANGE</c>).</item>
    ///   <item>June is calculated: May's text ends <c>06-01 OFF</c>, today's cut is <c>2026-05-01..2026-06-01 ON</c>, so June
    ///   refuses <c>payroll-prior-month-stale</c> naming 2026-05, and writes no June record.</item>
    ///   <item>May's correction restores the balance: closing 0 before, 3.00 after, no exit, <c>2026-05-01..2026-06-01 ON</c>.</item>
    ///   <item>June then chains it: <c>CHAINED</c> 3.00, delta 0, closing 3.00, <c>2026-06-01..2026-07-01 ON</c>.</item>
    /// </list>
    /// <para><b>Red conditions (F).</b> On master June's walk compares links only (May is S, never re-derived), so June
    /// exports 200 <c>CHAINED</c> 0 on May's forfeited closing: the 409 assertion fails.</para>
    /// </summary>
    [Fact]
    public async Task Undo_JuneNamesMay()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveMembershipAsync(p, Jun, onFlexScheme: false);
        await ApproveAsync(p, Apr, May, Jun);
        await HoursAsync(p, new DateOnly(2026, 4, 27), new DateOnly(2026, 6, 30), (new DateOnly(2026, 5, 5), 10.40m));

        Ok(await _w.ExportAsync(p, May), "May");
        var mayPaid = await _w.RequireRecordAsync(p, May);
        Assert.Equal(
            ((decimal?)0m, (decimal?)0m, "LEDGER_START", "LEFT_SCHEME", (DateOnly?)new DateOnly(2026, 5, 31), (decimal?)3.00m,
                "2026-05-01..2026-05-31 ON; 2026-06-01..2026-06-01 OFF"),
            (mayPaid.Opening, mayPaid.Closing, mayPaid.Provenance, mayPaid.ExitKind, mayPaid.ExitDate, mayPaid.ExitForfeitedHours,
                mayPaid.Stretches));

        await _w.SaveMembershipAsync(p, Jun, onFlexScheme: true);
        Assert.Contains(await _w.WorklistAsync(p),
            row => row is { Kind: "EXPORTED_MONTH", Year: 2026, Month: 5 } && row.Triggers.Contains("HR_FACTS_CHANGE"));

        FlexLedgerStaleChainHostTests.AssertStaleRefusal(await _w.ExportAsync(p, Jun), p.EmployeeId, "2026-05");
        Assert.Null(await _fx.ReadRecordAsync(p.EmployeeId, Jun));

        var correction = OkCorrection(await _w.RecalculateAsync(p, May), "May's correction");
        var mayCorrected = await _w.RequireRecordAsync(p, May);
        Assert.Equal(((decimal?)0m, (decimal?)3.00m), (correction.ClosingFlexBalanceBefore, correction.ClosingFlexBalanceAfter));
        Assert.Equal(((decimal?)3.00m, (string?)null, "2026-05-01..2026-06-01 ON"),
            (mayCorrected.Closing, mayCorrected.ExitKind, mayCorrected.Stretches));

        var june = Ok(await _w.ExportAsync(p, Jun), "June, after May's correction");
        Assert.Equal(((decimal?)3.00m, (decimal?)3.00m, "CHAINED", "2026-06-01..2026-07-01 ON"),
            (june.OpeningFlexBalance, june.ClosingFlexBalance, june.FlexProvenance, june.FlexMembershipStretches));
    }

    // ═════════════════════════════════════════════════════════════════════
    // AC-2.11: the walk (REF:302-308)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI).</b> REF:303, the simple case. February is exported first (<c>LEDGER_START</c>, all on:
    /// <c>2026-02-01..2026-03-01 ON</c>); then HR records off from Sunday 1 March. March is calculated: February's window
    /// today is <c>2026-02-01..2026-02-28 ON; 2026-03-01..2026-03-01 OFF</c>, so March refuses naming 2026-02. No dead end:
    /// February's correction rewrites its text, and March then exports.
    /// <para><b>Red conditions (F).</b> On master March's walk has nothing to compare (P is S, whose link is never re-derived),
    /// so March exports 200: the 409 assertion fails. M-28 (S left out) fails it the same way.</para>
    /// </summary>
    [Fact]
    public async Task Simple_FebruaryExported_OffFromFirstMarch_MarchNamesFebruary()
    {
        var p = await _w.NewPersonAsync();
        await ApproveAsync(p, Jan, Feb, Mar);
        await HoursAsync(p, new DateOnly(2026, 1, 26), new DateOnly(2026, 3, 31));
        Ok(await _w.ExportAsync(p, Feb), "February");
        Assert.Equal("2026-02-01..2026-03-01 ON", (await _w.RequireRecordAsync(p, Feb)).Stretches);

        await _w.SaveMembershipAsync(p, Mar, onFlexScheme: false);

        FlexLedgerStaleChainHostTests.AssertStaleRefusal(await _w.ExportAsync(p, Mar), p.EmployeeId, "2026-02");

        OkCorrection(await _w.RecalculateAsync(p, Feb), "February's correction");
        Assert.Equal("2026-02-01..2026-02-28 ON; 2026-03-01..2026-03-01 OFF", (await _w.RequireRecordAsync(p, Feb)).Stretches);
        Ok(await _w.ExportAsync(p, Mar), "March, after February's correction");
    }

    /// <summary>
    /// <b>F (CI).</b> REF:304, the deep case, and <b>M-26's fact</b> (R16): the ledger starts in January (S), so the change
    /// lands on months other than S. January, February, March and April are exported all on, each closing 0; then HR
    /// records off from Sunday 1 March. May (wholly off) is calculated, and then each named month is corrected in turn:
    /// <list type="number">
    ///   <item>May names <b>2026-02</b>: January's window (to 1 February) is unchanged; February's now ends
    ///   <c>2026-03-01..2026-03-01 OFF</c> where it recorded <c>…03-01 ON</c>.</item>
    ///   <item>After February's correction May names <b>2026-03</b> (March recorded all on, today all off).</item>
    ///   <item>After March's correction May names <b>2026-04</b>.</item>
    ///   <item>After April's correction May exports: <c>OFF_SCHEME</c>, <c>CHAINED</c> 0 to 0.</item>
    /// </list>
    /// <para><b>Red conditions (F).</b> On master every link holds (all closings 0), so May exports 200 at once: the first
    /// 409 assertion fails. M-26 (only P's stretches) compares April alone and names 2026-04 first (expected 2026-02). M-28
    /// leaves it green (S is January, whose window did not change).</para>
    /// </summary>
    [Fact]
    public async Task Deep_MarchAndAprilExported_OffFromFirstMarch_MayNamesFebruaryThenMarchThenApril()
    {
        var p = await _w.NewPersonAsync();
        await ApproveAsync(p, Dec25, Jan, Feb, Mar, Apr, May);
        await HoursAsync(p, new DateOnly(2025, 12, 29), new DateOnly(2026, 5, 31));
        foreach (var month in new[] { Jan, Feb, Mar, Apr })
            Ok(await _w.ExportAsync(p, month), month.ToString("yyyy-MM"));

        await _w.SaveMembershipAsync(p, Mar, onFlexScheme: false);

        FlexLedgerStaleChainHostTests.AssertStaleRefusal(await _w.ExportAsync(p, May), p.EmployeeId, "2026-02");
        OkCorrection(await _w.RecalculateAsync(p, Feb), "February's correction");
        FlexLedgerStaleChainHostTests.AssertStaleRefusal(await _w.ExportAsync(p, May), p.EmployeeId, "2026-03");
        OkCorrection(await _w.RecalculateAsync(p, Mar), "March's correction");
        FlexLedgerStaleChainHostTests.AssertStaleRefusal(await _w.ExportAsync(p, May), p.EmployeeId, "2026-04");
        OkCorrection(await _w.RecalculateAsync(p, Apr), "April's correction");

        var may = Ok(await _w.ExportAsync(p, May), "May, after the three corrections");
        Assert.Equal(((decimal?)0m, (decimal?)0m, "CHAINED", "OFF_SCHEME", "2026-05-01..2026-06-01 OFF"),
            (may.OpeningFlexBalance, may.ClosingFlexBalance, may.FlexProvenance, may.CapState, may.FlexMembershipStretches));
    }

    /// <summary>
    /// <b>F (CI).</b> REF:305, the late undo, and TASK-15044's deviation 2 end to end (the correction route walks too):
    /// <list type="number">
    ///   <item>HR records off from Monday 1 June. May is exported with the exit (31 May, <c>LEFT_SCHEME</c>, 3.00 forfeited,
    ///   closing 0), then June and July, both wholly off (<c>OFF_SCHEME</c>, <c>CHAINED</c> 0 to 0).</item>
    ///   <item>HR saves "on" at 1 June. May (S) recorded <c>…06-01 OFF</c>; today its window is all on.</item>
    ///   <item>August names <b>2026-05</b>, the earliest stale month (S included).</item>
    ///   <item>A correction of July, a recorded month, is refused the same way, naming 2026-05.</item>
    /// </list>
    /// <para><b>Red conditions (F).</b> On master the links all hold (0 to 0 throughout), so August exports 200 and July's
    /// correction answers 200: both 409 assertions fail.</para>
    /// </summary>
    [Fact]
    public async Task LateUndo_MayWithTheExit_JuneAndJulyExported_OnSavedAtFirstJune_AugustNamesMay()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveMembershipAsync(p, Jun, onFlexScheme: false);
        await ApproveAsync(p, Apr, May, Jun, Jul, Aug);
        await HoursAsync(p, new DateOnly(2026, 4, 27), new DateOnly(2026, 8, 31), (new DateOnly(2026, 5, 5), 10.40m));
        foreach (var month in new[] { May, Jun, Jul })
            Ok(await _w.ExportAsync(p, month), month.ToString("yyyy-MM"));
        var may = await _w.RequireRecordAsync(p, May);
        Assert.Equal(("LEFT_SCHEME", (decimal?)0m, "2026-05-01..2026-05-31 ON; 2026-06-01..2026-06-01 OFF"),
            (may.ExitKind, may.Closing, may.Stretches));

        await _w.SaveMembershipAsync(p, Jun, onFlexScheme: true);

        FlexLedgerStaleChainHostTests.AssertStaleRefusal(await _w.ExportAsync(p, Aug), p.EmployeeId, "2026-05");
        FlexLedgerStaleChainHostTests.AssertStaleRefusal(await _w.RecalculateAsync(p, Jul), p.EmployeeId, "2026-05");
    }

    /// <summary>
    /// <b>F (CI).</b> REF:306, interior and old, and <b>M-26's fact and unique red</b> (R16: the ledger starts in January,
    /// so the change lands on a month other than S). January is exported at 0; February earns +30.00 h in its first days
    /// (5.00 h extra on each of Monday 2 to Friday 6 and Monday 9 February), so February, March and April are exported at
    /// +30.00 (<c>CHAINED</c> 30 to 30 after February). Then, "in May", HR saves off from Tuesday 10 February and on from
    /// Friday 20 February. May is calculated:
    /// <list type="number">
    ///   <item>May names <b>2026-02</b> (its text is now <c>2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-19 OFF;
    ///   2026-02-20..2026-03-01 ON</c>).</item>
    ///   <item>February's correction settles the 9th: the first stretch earns +30.00 and ends in the exit (9 February,
    ///   <c>LEFT_SCHEME</c>), forfeiting 30.00; the second (20 to 28 February) accrues 0 from 0; closing 30.00 before, 0
    ///   after.</item>
    ///   <item>The later months are then named in order by their links: March (recorded <c>CHAINED</c> 30, now 0), then
    ///   April; after each correction May names the next; then May exports <c>CHAINED</c> 0.</item>
    /// </list>
    /// <para><b>Red conditions (F).</b> On master every link holds (February's closing is still 30), so May exports 200: the
    /// first 409 assertion fails. M-26 (only P's stretches: April's, unchanged) also lets May export 200. No other CI-M2
    /// mutation turns it red: S's window is unchanged (M-28), every month is employed (M-42), no month is wholly off
    /// (M-29), and no employment date is set (M-27).</para>
    /// </summary>
    [Fact]
    public async Task InteriorOld_FebruaryMarchAprilAtPlus30_OffTenthToNineteenthFebruary_MayNamesFebruary_ThenInOrder()
    {
        var p = await _w.NewPersonAsync();
        await ApproveAsync(p, Dec25, Jan, Feb, Mar, Apr, May);
        var plus5 = new[] { 2, 3, 4, 5, 6, 9 }.Select(d => (new DateOnly(2026, 2, d), 12.40m)).ToArray();
        await HoursAsync(p, new DateOnly(2025, 12, 29), new DateOnly(2026, 5, 31), plus5);
        foreach (var month in new[] { Jan, Feb, Mar, Apr })
            Ok(await _w.ExportAsync(p, month), month.ToString("yyyy-MM"));
        Assert.Equal((decimal?)30.00m, (await _w.RequireRecordAsync(p, Apr)).Closing); // non-vacuity: exported at +30

        await _w.SaveMembershipAsync(p, new DateOnly(2026, 2, 10), onFlexScheme: false);
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 2, 20), onFlexScheme: true);

        FlexLedgerStaleChainHostTests.AssertStaleRefusal(await _w.ExportAsync(p, May), p.EmployeeId, "2026-02");
        var february = OkCorrection(await _w.RecalculateAsync(p, Feb), "February's correction");
        var feb = await _w.RequireRecordAsync(p, Feb);
        Assert.Equal(((decimal?)30.00m, (decimal?)0m), (february.ClosingFlexBalanceBefore, february.ClosingFlexBalanceAfter));
        Assert.Equal(("LEFT_SCHEME", (DateOnly?)new DateOnly(2026, 2, 9), (decimal?)30.00m,
                "2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-19 OFF; 2026-02-20..2026-03-01 ON"),
            (feb.ExitKind, feb.ExitDate, feb.ExitForfeitedHours, feb.Stretches));

        FlexLedgerStaleChainHostTests.AssertStaleRefusal(await _w.ExportAsync(p, May), p.EmployeeId, "2026-03");
        OkCorrection(await _w.RecalculateAsync(p, Mar), "March's correction");
        FlexLedgerStaleChainHostTests.AssertStaleRefusal(await _w.ExportAsync(p, May), p.EmployeeId, "2026-04");
        OkCorrection(await _w.RecalculateAsync(p, Apr), "April's correction");

        var may = Ok(await _w.ExportAsync(p, May), "May, after the corrections");
        Assert.Equal(((decimal?)0m, "CHAINED"), (may.OpeningFlexBalance, may.FlexProvenance));
    }

    /// <summary>
    /// <b>R (CI; the name is contract); M-27's fact and unique red.</b> REF:307, no false refusal: an employment-date
    /// correction with unchanged membership refuses nothing. The person is hired on Thursday 5 February; HR has them off
    /// from Tuesday 10 February and on from Monday 16 February; 2.00 h extra on Monday 16 February. February (S) is exported:
    /// its text covers the days before the hire too, from membership alone:
    /// <c>2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-15 OFF; 2026-02-16..2026-03-01 ON</c>, closing +2.00. The hire is then
    /// corrected to Friday 20 February (the SQL update). March is calculated: today's history cuts February's window to the
    /// same text, so nothing is refused, and March opens <c>CHAINED</c> on February's recorded +2.00.
    /// <para><b>Red conditions (R).</b> Holds on master (nothing compares). M-27 (admission's timeline built with the
    /// employment dates: off before the hire) cuts February to <c>2026-02-01..2026-02-19 OFF; 2026-02-20..2026-03-01 ON</c>,
    /// so March refuses naming 2026-02 and the <c>Ok</c> fails. Unique: M-26 and M-28 compare nothing that changed, February
    /// is employed (M-42), and no month is wholly off (M-29).</para>
    /// </summary>
    [Fact]
    public async Task EmploymentDateCorrection_UnchangedMembership_RefusesNothing()
    {
        var p = await _w.NewPersonAsync(employmentStart: new DateOnly(2026, 2, 5));
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 2, 10), onFlexScheme: false);
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 2, 16), onFlexScheme: true);
        await ApproveAsync(p, Feb, Mar);
        await HoursAsync(p, new DateOnly(2026, 2, 5), new DateOnly(2026, 3, 31), (new DateOnly(2026, 2, 16), 9.40m));
        Ok(await _w.ExportAsync(p, Feb), "February");
        var feb = await _w.RequireRecordAsync(p, Feb);
        Assert.Equal(((decimal?)2.00m, "2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-15 OFF; 2026-02-16..2026-03-01 ON"),
            (feb.Closing, feb.Stretches));

        await _w.SetEmploymentWindowAsync(p, new DateOnly(2026, 2, 20), null);

        var march = Ok(await _w.ExportAsync(p, Mar), "March, after the hire date's correction");
        Assert.Equal(((decimal?)2.00m, "CHAINED"), (march.OpeningFlexBalance, march.FlexProvenance));
    }

    /// <summary>
    /// <b>F (CI; the name is contract); M-28's fact and unique red</b> (R16: the calculated month is S + 1, so M-26, which
    /// compares P = S, cannot produce it). June is S: exported all on, 3.00 h extra on Tuesday 2 June, closing +3.00,
    /// <c>2026-06-01..2026-07-01 ON</c>. HR then records a change inside June: off from Wednesday 10 June, on from Monday 15
    /// June. July (S + 1) is calculated: June's text today is <c>2026-06-01..2026-06-09 ON; 2026-06-10..2026-06-14 OFF;
    /// 2026-06-15..2026-07-01 ON</c>, so July names 2026-06. June's correction settles the exit (9 June, forfeiting 3.00,
    /// closing 0), and July then exports <c>CHAINED</c> 0.
    /// <para><b>Red conditions (F).</b> On master July's walk has nothing to compare (P is S), so July exports 200
    /// <c>CHAINED</c> 3.00: the 409 assertion fails. M-28 (S left out) fails it the same way; M-26, M-27, M-29 and M-42 leave
    /// it green.</para>
    /// </summary>
    [Fact]
    public async Task ChangeInsideLedgerStartMonth_NamesS()
    {
        var p = await _w.NewPersonAsync();
        await ApproveAsync(p, Jun, Jul);
        await HoursAsync(p, Jun, new DateOnly(2026, 7, 31), (new DateOnly(2026, 6, 2), 10.40m));
        Ok(await _w.ExportAsync(p, Jun), "June");

        await _w.SaveMembershipAsync(p, new DateOnly(2026, 6, 10), onFlexScheme: false);
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 6, 15), onFlexScheme: true);

        FlexLedgerStaleChainHostTests.AssertStaleRefusal(await _w.ExportAsync(p, Jul), p.EmployeeId, "2026-06");
        var june = OkCorrection(await _w.RecalculateAsync(p, Jun), "June's correction");
        Assert.Equal(((decimal?)3.00m, (decimal?)0m), (june.ClosingFlexBalanceBefore, june.ClosingFlexBalanceAfter));
        var july = Ok(await _w.ExportAsync(p, Jul), "July, after June's correction");
        Assert.Equal(((decimal?)0m, "CHAINED"), (july.OpeningFlexBalance, july.FlexProvenance));
    }

    /// <summary>
    /// <b>F (CI).</b> R4, Codex B2's case. The person is hired on Friday 20 February; HR has them off from Tuesday 10
    /// February and on from Sunday 15 February, all before the hire. February (S) is exported: its text holds the off
    /// interval before the hire, from membership alone (<c>2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-14 OFF;
    /// 2026-02-15..2026-03-01 ON</c>). <b>March refuses nothing</b> (it exports). Later HR changes February's membership: off
    /// from Monday 23 February, on from Sunday 1 March (March's window is unchanged). <b>March names February</b> (its
    /// correction is refused naming 2026-02); <b>February's correction clears it</b> (its text is rewritten to
    /// <c>…2026-02-15..2026-02-22 ON; 2026-02-23..2026-02-28 OFF; 2026-03-01..2026-03-01 ON</c>) and March's correction answers 200.
    /// <para><b>Red conditions (F).</b> On master the first two steps hold and the naming fails (March's correction answers
    /// 200: nothing compares February's text), so the 409 assertion fails. M-27 refuses the first March export (an employment-shaped February
    /// differs); M-28 lets March's correction through.</para>
    /// </summary>
    [Fact]
    public async Task HireOnTwentiethFebruary_OffTenthToFourteenth_MarchRefusesNothing_ALaterChangeNamesFebruary_ItsCorrectionClears()
    {
        var p = await _w.NewPersonAsync(employmentStart: new DateOnly(2026, 2, 20));
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 2, 10), onFlexScheme: false);
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 2, 15), onFlexScheme: true);
        await ApproveAsync(p, Feb, Mar);
        await HoursAsync(p, new DateOnly(2026, 2, 20), new DateOnly(2026, 3, 31));
        Ok(await _w.ExportAsync(p, Feb), "February");
        Assert.Equal("2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-14 OFF; 2026-02-15..2026-03-01 ON",
            (await _w.RequireRecordAsync(p, Feb)).Stretches);

        Ok(await _w.ExportAsync(p, Mar), "March: refuses nothing");

        await _w.SaveMembershipAsync(p, new DateOnly(2026, 2, 23), onFlexScheme: false);
        await _w.SaveMembershipAsync(p, Mar, onFlexScheme: true);

        FlexLedgerStaleChainHostTests.AssertStaleRefusal(await _w.RecalculateAsync(p, Mar), p.EmployeeId, "2026-02");
        OkCorrection(await _w.RecalculateAsync(p, Feb), "February's correction");
        Assert.Equal(
            "2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-14 OFF; 2026-02-15..2026-02-22 ON; 2026-02-23..2026-02-28 OFF; 2026-03-01..2026-03-01 ON",
            (await _w.RequireRecordAsync(p, Feb)).Stretches);
        OkCorrection(await _w.RecalculateAsync(p, Mar), "March's correction, after February's");
    }

    /// <summary>
    /// <b>F (CI).</b> R4, a mid-month leaver with a later membership change. June is S: exported all on, 2.00 h extra on
    /// Tuesday 2 June, closing +2.00. Later, while the person is still employed, HR saves off from Monday 15 June and on from
    /// Monday 22 June; then the person's last day is set to Wednesday 15 July. July, the leaving month, is calculated: June
    /// (the leaver's recorded month) is named, 2026-06. June's correction clears it (exit 14 June, <c>LEFT_SCHEME</c>,
    /// forfeiting 2.00; closing 0). July then exports: <c>CHAINED</c> 0; 11 employed weekdays, 1.50 h extra on Tuesday 14
    /// July, so +1.50, forfeited at the <c>LEAVER</c> exit on 15 July; closing 0; and its text covers the days after the last
    /// day, from membership alone: <c>2026-07-01..2026-08-01 ON</c>.
    /// <para><b>Red conditions (F).</b> On master July's walk has nothing to compare (P is S), so July exports 200 on June's
    /// recorded +2.00: the 409 assertion fails.</para>
    /// </summary>
    [Fact]
    public async Task MidMonthLeaver_ALaterChangeToItsRecordedMonth_IsNamed_ItsCorrectionClears()
    {
        var p = await _w.NewPersonAsync();
        await ApproveAsync(p, Jun, Jul);
        await HoursAsync(p, Jun, new DateOnly(2026, 7, 15), (new DateOnly(2026, 6, 2), 9.40m), (new DateOnly(2026, 7, 14), 8.90m));
        Ok(await _w.ExportAsync(p, Jun), "June");

        await _w.SaveMembershipAsync(p, new DateOnly(2026, 6, 15), onFlexScheme: false); // while employed
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 6, 22), onFlexScheme: true);
        await _w.SetEmploymentWindowAsync(p, null, new DateOnly(2026, 7, 15));

        FlexLedgerStaleChainHostTests.AssertStaleRefusal(await _w.ExportAsync(p, Jul), p.EmployeeId, "2026-06");
        var june = OkCorrection(await _w.RecalculateAsync(p, Jun), "June's correction");
        Assert.Equal(((decimal?)2.00m, (decimal?)0m), (june.ClosingFlexBalanceBefore, june.ClosingFlexBalanceAfter));

        var july = Ok(await _w.ExportAsync(p, Jul), "July, the leaving month");
        Assert.Equal(
            ((decimal?)0m, (decimal?)0m, "CHAINED", "LEAVER", (DateOnly?)new DateOnly(2026, 7, 15), (decimal?)1.50m, "2026-07-01..2026-08-01 ON"),
            (july.OpeningFlexBalance, july.ClosingFlexBalance, july.FlexProvenance, july.LastExitKind, july.LastExitDate,
                july.ExitForfeitedHours, july.FlexMembershipStretches));
    }

    /// <summary>
    /// <b>R (CI; the name is contract); no mutation claim</b> (M-38 is TASK-15013-T's, R16). R5: an HR-facts row that changes
    /// only the overtime regime is not a membership change. HR records on, regime <c>OVERTIME</c>, from Monday 1 June; June
    /// is exported (<c>2026-06-01..2026-07-01 ON</c>); HR then saves on, regime <c>EXEMPT</c>, from Wednesday 10 June. The
    /// resolved membership is unchanged, so June's text is unchanged and July refuses nothing: it exports <c>CHAINED</c> on
    /// June's closing.
    /// <para><b>Red conditions (R).</b> Holds on master. A timeline with one run per HR-facts row (M-38's shape) would cut
    /// June to two runs and refuse July.</para>
    /// </summary>
    [Fact]
    public async Task RegimeOnlyEdit_RefusesNothing()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveMembershipAsync(p, Jun, onFlexScheme: true, overtimeRegime: "OVERTIME");
        await ApproveAsync(p, Jun, Jul);
        await HoursAsync(p, Jun, new DateOnly(2026, 7, 31));
        Ok(await _w.ExportAsync(p, Jun), "June");
        Assert.Equal("2026-06-01..2026-07-01 ON", (await _w.RequireRecordAsync(p, Jun)).Stretches);

        await _w.SaveMembershipAsync(p, new DateOnly(2026, 6, 10), onFlexScheme: true, overtimeRegime: "EXEMPT");

        var july = Ok(await _w.ExportAsync(p, Jul), "July, after the regime-only edit");
        Assert.Equal(((decimal?)0m, "CHAINED"), (july.OpeningFlexBalance, july.FlexProvenance));
    }

    /// <summary>
    /// <b>R (CI; the name is contract); no mutation claim</b> (M-38 is TASK-15013-T's, R16). R5: a row whose membership
    /// answer is not recorded (null, resolved as on) followed by an explicit "on" is not a membership change. HR records the
    /// regime <c>OVERTIME</c> with no membership answer from Monday 1 June; June is exported
    /// (<c>2026-06-01..2026-07-01 ON</c>); HR then saves on, explicitly, from Wednesday 10 June. July refuses nothing.
    /// <para><b>Red conditions (R).</b> Holds on master. A timeline that told null from on (or made one run per row) would
    /// cut June differently and refuse July.</para>
    /// </summary>
    [Fact]
    public async Task NullToExplicitOn_RefusesNothing()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveMembershipAsync(p, Jun, onFlexScheme: null, overtimeRegime: "OVERTIME");
        await ApproveAsync(p, Jun, Jul);
        await HoursAsync(p, Jun, new DateOnly(2026, 7, 31));
        Ok(await _w.ExportAsync(p, Jun), "June");
        Assert.Equal("2026-06-01..2026-07-01 ON", (await _w.RequireRecordAsync(p, Jun)).Stretches);

        await _w.SaveMembershipAsync(p, new DateOnly(2026, 6, 10), onFlexScheme: true, overtimeRegime: "OVERTIME");

        var july = Ok(await _w.ExportAsync(p, Jul), "July, after null became an explicit on");
        Assert.Equal(((decimal?)0m, "CHAINED"), (july.OpeningFlexBalance, july.FlexProvenance));
    }

    /// <summary>
    /// <b>R (CI; the name is contract); M-42's fact and unique red</b> (the R5 trace). The fixture exports the month first,
    /// then saves the membership change and the date correction (R16):
    /// <list type="number">
    ///   <item>The person is hired on Sunday 1 February; 2.00 h extra on Tuesday 3 February. February (S) is exported
    ///   (<c>LEDGER_START</c> 0 to 2.00), then March (<c>CHAINED</c> 2.00 to 2.00).</item>
    ///   <item>HR saves off from Tuesday 10 February and on from Monday 16 February (a change inside February); then the
    ///   start date is corrected to Sunday 1 March, which leaves February with no EMPLOYED day.</item>
    ///   <item>April is calculated. February is not named: its correction would derive nothing (a dead end). Its successor,
    ///   March, is compared: its text is unchanged, and its link now gives <c>REHIRE</c> 0 (case 4c: P holds no EMPLOYED day)
    ///   against its recorded <c>CHAINED</c> 2.00, so April names <b>2026-03</b>.</item>
    ///   <item>March's correction is calculated per case 4c: <c>REHIRE</c>, opening 0. April then exports <c>CHAINED</c> 0.</item>
    /// </list>
    /// <para><b>Red conditions (R).</b> Holds on master (March is named by its link there too). M-42 (the stretch comparison
    /// also visits months with no EMPLOYED day) compares February's changed text and names 2026-02: the month assertion
    /// fails. Unique: M-26 and M-28 never reach February's text, M-27's employment-shaped cut leaves March's window as it is,
    /// and no month is wholly off (M-29).</para>
    /// </summary>
    [Fact]
    public async Task NoEmployedDayMonthWithMembershipChange_NotNamed_SuccessorCase4c()
    {
        var p = await _w.NewPersonAsync(employmentStart: Feb);
        await ApproveAsync(p, Feb, Mar, Apr);
        await HoursAsync(p, Feb, new DateOnly(2026, 4, 30), (new DateOnly(2026, 2, 3), 9.40m));
        Ok(await _w.ExportAsync(p, Feb), "February");
        Ok(await _w.ExportAsync(p, Mar), "March");

        await _w.SaveMembershipAsync(p, new DateOnly(2026, 2, 10), onFlexScheme: false);
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 2, 16), onFlexScheme: true);
        await _w.SetEmploymentWindowAsync(p, Mar, null);

        FlexLedgerStaleChainHostTests.AssertStaleRefusal(await _w.ExportAsync(p, Apr), p.EmployeeId, "2026-03");
        var march = OkCorrection(await _w.RecalculateAsync(p, Mar), "March's correction");
        Assert.Equal(((decimal?)0m, "REHIRE"), (march.OpeningFlexBalanceUsed, march.FlexProvenance));

        var april = Ok(await _w.ExportAsync(p, Apr), "April, after March's correction");
        Assert.Equal(((decimal?)0m, "CHAINED"), (april.OpeningFlexBalance, april.FlexProvenance));
    }

    // ═════════════════════════════════════════════════════════════════════
    // R-5a-139's carries (R-D61, R-D62)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI).</b> R-5a-139 carry 1: an off-scheme month chained from a non-zero closing. June is exported at +5.00 (5.00 h
    /// extra on Tuesday 2 June; <c>2026-06-01..2026-07-01 ON</c>); HR then takes the person off the scheme from Wednesday 1
    /// July; July is calculated before June is corrected. June's window today ends <c>2026-07-01..2026-07-01 OFF</c>, so July
    /// refuses <c>payroll-prior-month-stale</c> naming 2026-06, at admission: no July record, no new manifest, no new export
    /// event. After June's correction (exit 30 June, <c>LEFT_SCHEME</c>, forfeiting 5.00; closing 0) July exports
    /// <c>OFF_SCHEME</c>, <c>CHAINED</c> 0 to 0, <c>2026-07-01..2026-08-01 OFF</c>.
    /// <para><b>Red conditions (F).</b> On master (<c>567cadb1</c>) July opens <c>CHAINED</c> 5.00 while wholly off, and the CHECK
    /// <c>payroll_export_records_balances_paired</c> (<c>OFF_SCHEME</c> requires 0 and 0) refuses the insert: a raw 500, so the
    /// 409 assertion fails (quoted in TASK-15044-T's report from the local cluster).</para>
    /// </summary>
    [Fact]
    public async Task OffSchemeMonthChainedFromANonZeroClosing_JulyNamesJune_NothingWritten()
    {
        var p = await _w.NewPersonAsync();
        await ApproveAsync(p, Jun, Jul);
        await HoursAsync(p, Jun, new DateOnly(2026, 7, 31), (new DateOnly(2026, 6, 2), 12.40m));
        Ok(await _w.ExportAsync(p, Jun), "June");
        Assert.Equal((decimal?)5.00m, (await _w.RequireRecordAsync(p, Jun)).Closing);
        var manifests = await _fx.CountManifestsAsync(p.EmployeeId);
        var exports = await _fx.CountExportEventsAsync(p.EmployeeId);

        await _w.SaveMembershipAsync(p, Jul, onFlexScheme: false);

        FlexLedgerStaleChainHostTests.AssertStaleRefusal(await _w.ExportAsync(p, Jul), p.EmployeeId, "2026-06");
        Assert.Null(await _fx.ReadRecordAsync(p.EmployeeId, Jul));
        Assert.Equal((manifests, exports), (await _fx.CountManifestsAsync(p.EmployeeId), await _fx.CountExportEventsAsync(p.EmployeeId)));

        var june = OkCorrection(await _w.RecalculateAsync(p, Jun), "June's correction");
        Assert.Equal(((decimal?)5.00m, (decimal?)0m), (june.ClosingFlexBalanceBefore, june.ClosingFlexBalanceAfter));
        var july = Ok(await _w.ExportAsync(p, Jul), "July, after June's correction");
        Assert.Equal(((decimal?)0m, (decimal?)0m, "CHAINED", "OFF_SCHEME", "2026-07-01..2026-08-01 OFF"),
            (july.OpeningFlexBalance, july.ClosingFlexBalance, july.FlexProvenance, july.CapState, july.FlexMembershipStretches));
    }

    /// <summary>
    /// <b>F (CI).</b> R-5a-139 carry 2, the order of the two checks: a re-export of a recorded month whose earlier month is
    /// stale is refused <c>payroll-prior-month-stale</c> at admission, never answered 200 as a same-hash no-op. June and
    /// July are exported with no hours (no lines, so a re-export has the same content hash and would reach the flex compare:
    /// June <c>LEDGER_START</c> 0 to -162.80, July <c>CHAINED</c> -162.80). HR then has the person off from Monday 15 June
    /// and on from Monday 22 June (a change inside June; July's window is unchanged). July's re-export answers 409 naming
    /// 2026-06; July's record keeps its export id and there is still one July export event.
    /// <para><b>Red conditions (F).</b> On master nothing compares June's text, July's own outcome is unchanged (its opening
    /// is June's recorded closing, its text all on), so the re-export is the same-hash no-op: 200 with the original export
    /// id, and the 409 assertion fails.</para>
    /// </summary>
    [Fact]
    public async Task ReExportOfARecordedMonth_WithAStaleEarlierMonth_RefusedStale_NeverTheSameHashNoOp()
    {
        var p = await _w.NewPersonAsync();
        await ApproveAsync(p, Jun, Jul);
        Ok(await _w.ExportAsync(p, Jun), "June, no hours");
        Ok(await _w.ExportAsync(p, Jul), "July, no hours");
        var julyBefore = await _fx.RequireRecordAsync(p.EmployeeId, Jul);
        Assert.Empty(julyBefore.CurrentLines); // non-vacuity: no lines, so the re-export's hash is the same

        await _w.SaveMembershipAsync(p, new DateOnly(2026, 6, 15), onFlexScheme: false);
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 6, 22), onFlexScheme: true);

        FlexLedgerStaleChainHostTests.AssertStaleRefusal(await _w.ExportAsync(p, Jul), p.EmployeeId, "2026-06");
        Assert.Equal(julyBefore.ExportId, (await _fx.RequireRecordAsync(p.EmployeeId, Jul)).ExportId);
        Assert.Equal(2, await _fx.CountExportEventsAsync(p.EmployeeId));
    }

    // ─── helpers ──────────────────────────────────────────────────────────

    private async Task ApproveAsync(Person person, params DateOnly[] months)
    {
        foreach (var month in months)
            await _w.ApproveMonthAsync(person, month);
    }

    /// <summary>7.40 h on every weekday of [<paramref name="from"/>, <paramref name="to"/>] that is not a public holiday, or the
    /// hours given for a named day.</summary>
    private Task HoursAsync(Person person, DateOnly from, DateOnly to, params (DateOnly Day, decimal Hours)[] named) =>
        _w.SeedWeekdaysAsync(person, from, to, named.ToDictionary(n => n.Day, n => n.Hours), Holidays);
}
