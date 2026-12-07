using static StatsTid.Tests.Regression.Payroll.FlexRecordingWorld;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S150 / TASK-15043-T (AC-2.6 the Docker half, AC-2.7, AC-2.8; r3.1 REF:192-197, REF:297-299, S1-6; ADR-043 D2, D6;
/// owner Q1 = A) - leaving the flex scheme, end to end: inside a month, twice in one month, across months with an off
/// month between, with a negative balance, and off from the first month.
///
/// <para>
/// <b>In plain language.</b> Leaving the flex scheme settles flex the way leaving the job does: on the last day on the
/// scheme a positive balance is forfeited and shown, a negative one is recorded for HR and never deducted, and the
/// balance is 0. Coming back starts from 0. A month can hold several such exits. A month spent wholly off the scheme is
/// still a flex record, holding 0, so the month after it chains that 0.
/// </para>
///
/// <para>
/// <b>By hand.</b> HK OK26, fraction 1.0, 7.40 h on every weekday unless named, no local profile (no cap) unless named.
/// June 2026: weekdays 1-5, 8-12, 15-19, 22-26, 29-30, no holiday. Each fact's derivation and identity
/// (closing = opening + delta - removed - forfeited + deficit) is in its docstring; an off-scheme day's hours, norm and
/// credits leave flex (S1-6), so only the on-scheme days' surplus moves the balance.
/// </para>
///
/// <para>
/// <b>Inputs.</b> Membership through the HR-facts writer (saves in date order), a minus cap through the profile writer;
/// hours, approvals and a seeded prior month by SQL (<see cref="FlexRecordingWorld"/>). Docker-gated:
/// <b>CI-pending</b>.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class SchemeExitTests : IClassFixture<FlexLedgerHostFixture>, IAsyncLifetime
{
    private static readonly DateOnly May = new(2026, 5, 1);
    private static readonly DateOnly Jun = new(2026, 6, 1);
    private static readonly DateOnly Jun30 = new(2026, 6, 30);
    private static readonly DateOnly Jul = new(2026, 7, 1);
    private static readonly DateOnly Aug = new(2026, 8, 1);

    private readonly FlexLedgerHostFixture _fx;
    private FlexRecordingWorld _w = null!;

    public SchemeExitTests(FlexLedgerHostFixture fx) => _fx = fx;

    public Task InitializeAsync()
    {
        _w = FlexRecordingWorld.Create(_fx);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _w.DisposeAsync();

    /// <summary>
    /// <b>F (CI; the name is contract).</b> AC-2.6, R1: May recorded at +10.00 (June opens <c>CHAINED</c> 10.00); HR records
    /// off from Wednesday 10 June and on from Saturday 20 June; 5.00 h extra on Monday 22 June. By hand: the first stretch
    /// (1-9 June) earns 0 and ends in an exit, <c>LEFT_SCHEME</c> dated 9 June, forfeiting <b>10.00</b>; the second
    /// (20-30 June) accrues from 0 and earns +5.00; closing <b>+5.00</b>, <c>NO_CAP_CONFIGURED</c> (the month-end test,
    /// no plus cap), no minus cap so breach null. Identity: 10 + 5 - 0 - 10 + 0 = 5. Stretches:
    /// <c>2026-06-01..2026-06-09 ON; 2026-06-10..2026-06-19 OFF; 2026-06-20..2026-07-01 ON</c>. One exit on the result and the
    /// export event: (9 June, <c>LEFT_SCHEME</c>, +10.00).
    /// <para><b>Red conditions (F).</b> On master payroll sends no membership, so the engine sees the whole month on: no exit,
    /// closing 10 + 5 = 15.00, and the record holds no exit (and no state, so the CHECK refuses it: the R-D53 window).
    /// Engine side: M-24 (CI-M2's) and TASK-15031-T's unit fact of the same name.</para>
    /// </summary>
    [Fact]
    public async Task IntraMonthOffOn_ClosesPlus5()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 6, 10), onFlexScheme: false);
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 6, 20), onFlexScheme: true);
        await _w.SeedLedgerMonthAsync(p, May, closing: 10m);
        await _w.ApproveMonthAsync(p, Jun);
        await _w.SeedWeekdaysAsync(p, Jun, Jun30, new Dictionary<DateOnly, decimal> { [new DateOnly(2026, 6, 22)] = 12.40m });

        var result = Ok(await _w.ExportAsync(p, Jun), "June");

        var expected = new Flex(
            10m, 5.00m, "CHAINED", "NO_CAP_CONFIGURED", 0m, "LEFT_SCHEME", new DateOnly(2026, 6, 9), 10.00m, 0m, null, 0m,
            "2026-06-01..2026-06-09 ON; 2026-06-10..2026-06-19 OFF; 2026-06-20..2026-07-01 ON");
        var record = await _w.RequireRecordAsync(p, Jun);
        var evt = await _w.ExportEventAsync(p, Jun);
        Assert.Multiple(
            () => Assert.Equal(expected, Of(result)),
            () => Assert.Equal(expected, Of(record)),
            () => Assert.Equal(new[] { ("2026-06-09", "LEFT_SCHEME", 10.00m) }, Exits(result)),
            () => Assert.Equal(new[] { ("2026-06-09", "LEFT_SCHEME", 10.00m) }, Exits(evt)));
        AssertMirrors(record, evt);
    }

    /// <summary>
    /// <b>F (CI).</b> AC-2.7: May recorded at +10.00; HR records off from Wednesday 10 June, on from Monday 15 June, off from
    /// Thursday 25 June to the month's end (and after); 3.00 h extra on Tuesday 23 June. By hand: stretch 1 (1-9 June) earns
    /// 0, exit (9 June, <c>LEFT_SCHEME</c>, +10.00); stretch 2 (15-24 June) accrues from 0 and earns +3.00, exit (24 June,
    /// <c>LEFT_SCHEME</c>, +3.00); nothing after. Forfeited <b>13.00</b>, deficit <b>0</b>, closing <b>0</b>; the record's
    /// last exit <c>LEFT_SCHEME</c>, 24 June; <c>NO_CAP_CONFIGURED</c>; breach null (the last stretch ended in an exit).
    /// Identity: 10 + 3 - 0 - 13 + 0 = 0. Both exits on the result, the export event AND, after a correction of June (no
    /// input changed), the correction event (NR-1: the events carry the list; the manifest holds inputs only).
    /// <para><b>Red conditions (F).</b> On master no membership is sent: no exit, closing 13.00, and neither event carries an
    /// exit list.</para>
    /// </summary>
    [Fact]
    public async Task TwoExits_DatedTheNinthAndTheTwentyFourth_OnTheResultAndBothEvents()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 6, 10), onFlexScheme: false);
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 6, 15), onFlexScheme: true);
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 6, 25), onFlexScheme: false);
        await _w.SeedLedgerMonthAsync(p, May, closing: 10m);
        await _w.ApproveMonthAsync(p, Jun);
        await _w.SeedWeekdaysAsync(p, Jun, Jun30, new Dictionary<DateOnly, decimal> { [new DateOnly(2026, 6, 23)] = 10.40m });

        var result = Ok(await _w.ExportAsync(p, Jun), "June");
        var correction = OkCorrection(await _w.RecalculateAsync(p, Jun), "June's correction");

        var twoExits = new[] { ("2026-06-09", "LEFT_SCHEME", 10.00m), ("2026-06-24", "LEFT_SCHEME", 3.00m) };
        var expected = new Flex(
            10m, 0m, "CHAINED", "NO_CAP_CONFIGURED", 0m, "LEFT_SCHEME", new DateOnly(2026, 6, 24), 13.00m, 0m, null, 0m,
            "2026-06-01..2026-06-09 ON; 2026-06-10..2026-06-14 OFF; 2026-06-15..2026-06-24 ON; 2026-06-25..2026-07-01 OFF");
        var record = await _w.RequireRecordAsync(p, Jun);
        var exportEvent = await _w.ExportEventAsync(p, Jun);
        var correctionEvent = await _w.LatestCorrectionEventAsync(p, Jun);
        Assert.Multiple(
            () => Assert.Equal(expected, Of(result)),
            () => Assert.Equal(expected, Of(record)),
            () => Assert.Equal(twoExits, Exits(result)),
            () => Assert.Equal(twoExits, Exits(exportEvent)),
            () => Assert.Equal(twoExits, Exits(correctionEvent)),
            () => Assert.Equal(((decimal?)0m, (decimal?)0m), (correction.ClosingFlexBalanceBefore, correction.ClosingFlexBalanceAfter)));
        AssertMirrors(record, exportEvent);
        AssertMirrors(record, correctionEvent, correction: true);
    }

    /// <summary>
    /// <b>F (CI).</b> AC-2.8, on -> off -> on across months, then a correction of the off month (O-2: off from the 1st of
    /// the middle month). HR records off from Wednesday 1 July and on from Saturday 1 August. By hand:
    /// <list type="bullet">
    ///   <item><b>June</b> (<c>LEDGER_START</c> 0; 4.00 h extra on Tuesday 2 June): the stretch ends on June's last day and
    ///   the day after is off, so the exit is June's: (30 June, <c>LEFT_SCHEME</c>, +4.00), forfeited 4.00, closing 0.
    ///   Identity 0 + 4 - 0 - 4 + 0 = 0. Stretches <c>2026-06-01..2026-06-30 ON; 2026-07-01..2026-07-01 OFF</c>.</item>
    ///   <item><b>July</b> (wholly off): a LEDGER record, <c>CHAINED</c> 0 to 0, <c>OFF_SCHEME</c>, removed 0, excess 0, no
    ///   exit, breach null. Stretches <c>2026-07-01..2026-07-31 OFF; 2026-08-01..2026-08-01 ON</c>.</item>
    ///   <item><b>August</b> (back on; 2.00 h extra on Monday 3 August): <c>CHAINED</c> 0 (July's 0), +2.00, closing 2.00,
    ///   <c>NO_CAP_CONFIGURED</c>. Stretches <c>2026-08-01..2026-09-01 ON</c>.</item>
    ///   <item><b>A correction of July</b> (Wednesday 15 July's hours changed from 7.40 to 9.40, a pay change only): July
    ///   still closes at 0 (before 0, after 0, <c>CHAINED</c>, opening used 0), its correction event says
    ///   <c>OFF_SCHEME</c> and mirrors the record, and all three records read exactly as before.</item>
    /// </list>
    /// <para><b>Red conditions (F).</b> On master no membership is sent: June has no exit and closes 4.00, July is an
    /// ordinary on month. M-29 (a wholly off month written as a raw record) turns July's assertions red here too.</para>
    /// </summary>
    [Fact]
    public async Task OnOffOn_AcrossMonths_ExitInJune_JulyOffSchemeZero_AugustChainsZero_CorrectionOfJulyKeepsAllThree()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveMembershipAsync(p, Jul, onFlexScheme: false);
        await _w.SaveMembershipAsync(p, Aug, onFlexScheme: true);
        foreach (var month in new[] { Jun, Jul, Aug })
            await _w.ApproveMonthAsync(p, month);
        await _w.SeedWeekdaysAsync(p, Jun, Jun30, new Dictionary<DateOnly, decimal> { [new DateOnly(2026, 6, 2)] = 11.40m });
        await _w.SeedWeekdaysAsync(p, Jul, new DateOnly(2026, 7, 31));
        await _w.SeedWeekdaysAsync(p, Aug, new DateOnly(2026, 8, 31), new Dictionary<DateOnly, decimal> { [new DateOnly(2026, 8, 3)] = 9.40m });

        Ok(await _w.ExportAsync(p, Jun), "June");
        Ok(await _w.ExportAsync(p, Jul), "July");
        Ok(await _w.ExportAsync(p, Aug), "August");

        var june = new Flex(
            0m, 0m, "LEDGER_START", "NO_CAP_CONFIGURED", 0m, "LEFT_SCHEME", Jun30, 4.00m, 0m, null, 0m,
            "2026-06-01..2026-06-30 ON; 2026-07-01..2026-07-01 OFF");
        var july = new Flex(
            0m, 0m, "CHAINED", "OFF_SCHEME", 0m, null, null, null, null, null, 0m,
            "2026-07-01..2026-07-31 OFF; 2026-08-01..2026-08-01 ON");
        var august = new Flex(
            0m, 2.00m, "CHAINED", "NO_CAP_CONFIGURED", 0m, null, null, null, null, null, 0m, "2026-08-01..2026-09-01 ON");
        var juneRecord = await _w.RequireRecordAsync(p, Jun);
        var julyRecord = await _w.RequireRecordAsync(p, Jul);
        var augustRecord = await _w.RequireRecordAsync(p, Aug);
        Assert.Multiple(
            () => Assert.Equal(june, Of(juneRecord)),
            () => Assert.Equal(july, Of(julyRecord)),
            () => Assert.Equal(august, Of(augustRecord)));
        AssertMirrors(juneRecord, await _w.ExportEventAsync(p, Jun));
        AssertMirrors(julyRecord, await _w.ExportEventAsync(p, Jul));

        await _w.ChangeHoursAsync(p, new DateOnly(2026, 7, 15), 9.40m);
        var correction = OkCorrection(await _w.RecalculateAsync(p, Jul), "July's correction");

        var juneAfter = await _w.RequireRecordAsync(p, Jun);
        var julyAfter = await _w.RequireRecordAsync(p, Jul);
        var augustAfter = await _w.RequireRecordAsync(p, Aug);
        Assert.Multiple(
            () => Assert.Equal(((decimal?)0m, (decimal?)0m, (decimal?)0m, (string?)"CHAINED"),
                (correction.OpeningFlexBalanceUsed, correction.ClosingFlexBalanceBefore, correction.ClosingFlexBalanceAfter, correction.FlexProvenance)),
            () => Assert.Equal(june, Of(juneAfter)),
            () => Assert.Equal(july, Of(julyAfter)),
            () => Assert.Equal(august, Of(augustAfter)));
        AssertMirrors(julyAfter, await _w.LatestCorrectionEventAsync(p, Jul), correction: true);
    }

    /// <summary>
    /// <b>F (CI).</b> AC-2.8, a negative balance at the exit is recorded as the deficit and never deducted (provisional item
    /// 8; R-D46 ruling 2: an exit never records a breach). June, <c>LEDGER_START</c> 0; 5.40 h instead of 7.40 on Monday 1
    /// to Friday 5 June (-10.00); the profile sets a minus cap of 5.00; HR records off from Wednesday 10 June (to the end).
    /// By hand: the stretch 1-9 June ends at -10.00 in an exit (9 June, <c>LEFT_SCHEME</c>, -10.00): forfeited 0, deficit
    /// <b>10.00</b>, closing <b>0</b>; breach <b>null</b> although the balance passed the minus cap (the last stretch ended
    /// in an exit, so no month-end test ran). Identity: 0 - 10 - 0 - 0 + 10 = 0. Stretches
    /// <c>2026-06-01..2026-06-09 ON; 2026-06-10..2026-07-01 OFF</c>.
    /// <para><b>Red conditions (F).</b> On master no membership is sent: no exit, closing -10.00 and breach 5.00 (the
    /// month-end test runs on the whole month).</para>
    /// </summary>
    [Fact]
    public async Task NegativeBalanceAtTheExit_RecordedAsTheDeficit_NeverDeducted_NoBreach()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveProfileAsync(p, "OK26", new DateOnly(2026, 4, 1), new Dictionary<string, object?> { ["flexMinusCapHours"] = 5.00m });
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 6, 10), onFlexScheme: false);
        await _w.ApproveMonthAsync(p, Jun);
        await _w.SeedWeekdaysAsync(p, Jun, Jun30,
            Enumerable.Range(1, 5).ToDictionary(d => new DateOnly(2026, 6, d), _ => 5.40m));

        var result = Ok(await _w.ExportAsync(p, Jun), "June");

        var expected = new Flex(
            0m, 0m, "LEDGER_START", "NO_CAP_CONFIGURED", 0m, "LEFT_SCHEME", new DateOnly(2026, 6, 9), 0m, 10.00m, null, 0m,
            "2026-06-01..2026-06-09 ON; 2026-06-10..2026-07-01 OFF");
        var record = await _w.RequireRecordAsync(p, Jun);
        var evt = await _w.ExportEventAsync(p, Jun);
        Assert.Multiple(
            () => Assert.Equal(expected, Of(result)),
            () => Assert.Equal(expected, Of(record)),
            () => Assert.Equal(new[] { ("2026-06-09", "LEFT_SCHEME", -10.00m) }, Exits(evt)));
        AssertMirrors(record, evt);
    }

    /// <summary>
    /// <b>F (CI).</b> AC-2.8, someone off the scheme from their first month (r3.1 "Off months": case 2): HR records off from
    /// Monday 1 June 2026, the ledger is empty. June is <c>LEDGER_START</c> 0 to 0, <c>OFF_SCHEME</c>, removed 0, excess 0,
    /// no exit, breach null, stretches <c>2026-06-01..2026-07-01 OFF</c>; its pay lines are unchanged (22 x 7.40 = 162.80
    /// normal hours on the record).
    /// <para><b>Red conditions (F).</b> On master no membership is sent, so June is an ordinary on month
    /// (<c>NO_CAP_CONFIGURED</c>, or no state at all in the window). M-29 turns it red too (a raw record).</para>
    /// </summary>
    [Fact]
    public async Task OffFromTheFirstMonth_LedgerStartZeroToZero_OffScheme()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveMembershipAsync(p, Jun, onFlexScheme: false);
        await _w.ApproveMonthAsync(p, Jun);
        await _w.SeedWeekdaysAsync(p, Jun, Jun30);

        var result = Ok(await _w.ExportAsync(p, Jun), "June");

        var expected = new Flex(0m, 0m, "LEDGER_START", "OFF_SCHEME", 0m, null, null, null, null, null, 0m, "2026-06-01..2026-07-01 OFF");
        var record = await _w.RequireRecordAsync(p, Jun);
        Assert.Multiple(
            () => Assert.Equal(expected, Of(result)),
            () => Assert.Equal(expected, Of(record)),
            () => Assert.Equal(162.80m, record.CurrentLines.Where(l => l.SourceTimeType == "NORMAL_HOURS").Sum(l => l.Hours)));
        AssertMirrors(record, await _w.ExportEventAsync(p, Jun));
    }

    /// <summary>
    /// <b>F (CI); M-29's fact (the name is contract; its unique red in CI-M2).</b> r3.1 "Off months": a month wholly off the
    /// scheme writes a LEDGER record by the usual link, and the month after it chains its 0. HR records off from Wednesday 1
    /// July and on from Saturday 1 August; June is at the norm (<c>LEDGER_START</c> 0, an exit dated 30 June with balance 0:
    /// forfeited 0, deficit 0, closing 0). July: <c>CHAINED</c>, opening 0 and closing 0 (both SET, not null),
    /// <c>OFF_SCHEME</c>, removed 0, excess 0, stretches <c>2026-07-01..2026-07-31 OFF; 2026-08-01..2026-08-01 ON</c>.
    /// August chains it: <c>CHAINED</c>, opening 0, closing 0 (at the norm), <c>NO_CAP_CONFIGURED</c>.
    /// <para><b>Red conditions.</b> F on master (no membership sent: July is an ordinary on month). <b>M-29</b> (the wholly
    /// off month's balances made null at <c>PayrollExportService.cs:372</c>, so July is written as a raw record) leaves
    /// July's opening, closing, provenance, cap state and stretches null; August, after a raw July, is then refused (409
    /// <c>payroll-prior-month-not-recorded</c>, naming July), so the August export's <c>Ok</c> fails first (observed on a local
    /// PostgreSQL 16 cluster; CI-M2 is the run of record).</para>
    /// </summary>
    [Fact]
    public async Task OffMonth_OffSchemeZeroZero_RejoinChains()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveMembershipAsync(p, Jul, onFlexScheme: false);
        await _w.SaveMembershipAsync(p, Aug, onFlexScheme: true);
        foreach (var month in new[] { Jun, Jul, Aug })
            await _w.ApproveMonthAsync(p, month);
        await _w.SeedWeekdaysAsync(p, Jun, new DateOnly(2026, 8, 31));

        Ok(await _w.ExportAsync(p, Jun), "June");
        var julyResult = Ok(await _w.ExportAsync(p, Jul), "July");
        var augustResult = Ok(await _w.ExportAsync(p, Aug), "August");

        var july = new Flex(
            0m, 0m, "CHAINED", "OFF_SCHEME", 0m, null, null, null, null, null, 0m,
            "2026-07-01..2026-07-31 OFF; 2026-08-01..2026-08-01 ON");
        var julyRecord = await _w.RequireRecordAsync(p, Jul);
        var augustRecord = await _w.RequireRecordAsync(p, Aug);
        Assert.Multiple(
            () => Assert.Equal(july, Of(julyRecord)),
            () => Assert.Equal(july, Of(julyResult)),
            () => Assert.Equal(
                new Flex(0m, 0m, "CHAINED", "NO_CAP_CONFIGURED", 0m, null, null, null, null, null, 0m, "2026-08-01..2026-09-01 ON"),
                Of(augustRecord)),
            () => Assert.Equal(((string?)"CHAINED", (decimal?)0m), (augustResult.FlexProvenance, augustResult.OpeningFlexBalance)));
        AssertMirrors(julyRecord, await _w.ExportEventAsync(p, Jul));
    }
}
