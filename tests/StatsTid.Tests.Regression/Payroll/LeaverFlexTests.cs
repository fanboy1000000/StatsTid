using static StatsTid.Tests.Regression.Payroll.FlexRecordingWorld;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S150 / TASK-15043-T (AC-2.12; r3.1 S1-8, REF:188, REF:309; ADR-043 D6; R-D50 the cutoff kept; R-5a-69 as ruled by
/// R-D53 ruling 5) - a leaver's flex, end to end: the leaving month closes at 0 with ONE <c>LEAVER</c> exit at the frozen
/// cutoff, also when HR takes the person off the scheme from the next 1st, and a rehire opens at 0.
///
/// <para>
/// <b>In plain language.</b> When someone leaves, their flex is settled on their last day: a positive balance is
/// forfeited and shown, a negative one recorded for HR, and the balance is 0. If HR also takes them off the flex scheme
/// from the next month's 1st, that must not read as a second exit: leaving the job comes first. Someone who comes back
/// starts from 0.
/// </para>
///
/// <para>
/// <b>Inputs.</b> Membership through the HR-facts writer; the employment window, hours, approvals and a seeded prior
/// month by SQL (<see cref="FlexRecordingWorld"/>). Single-spell storage holds one employment spell
/// (<c>FlexLedgerOpening.cs:82-83</c>), so a rehire is expressed the way the storage allows: after the leaving month is
/// paid, the person's one spell is moved to start on the 1st of the next month, so the leaving month holds no employed day
/// and the rehire month opens <c>REHIRE</c> 0 (R-14 case 4c; the pattern of
/// <c>FlexLedgerHostTests.Recalculate_MonthLostEveryEmployedDay_KeepsTripleAndNamesNextMonth</c>). A rehire inside the
/// leaving month is unreachable (r3.1 S1-8). Docker-gated: <b>CI-pending</b>.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class LeaverFlexTests : IClassFixture<FlexLedgerHostFixture>, IAsyncLifetime
{
    private static readonly DateOnly Jan = new(2026, 1, 1);
    private static readonly DateOnly Feb = new(2026, 2, 1);
    private static readonly DateOnly Mar = new(2026, 3, 1);
    private static readonly DateOnly May = new(2026, 5, 1);
    private static readonly DateOnly Jun = new(2026, 6, 1);
    private static readonly DateOnly Jul = new(2026, 7, 1);

    private readonly FlexLedgerHostFixture _fx;
    private FlexRecordingWorld _w = null!;

    public LeaverFlexTests(FlexLedgerHostFixture fx) => _fx = fx;

    public Task InitializeAsync()
    {
        _w = FlexRecordingWorld.Create(_fx);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _w.DisposeAsync();

    /// <summary>
    /// <b>F (CI).</b> AC-2.12, a mid-month leaver: last day Wednesday 17 June 2026 (the frozen cutoff); May recorded at
    /// +12.00 (June opens <c>CHAINED</c> 12.00); 7.40 h on the 13 weekdays 1-17 June and 2.00 h extra on Tuesday 16 June.
    /// By hand: delta +2.00 (no day after the cutoff counts), balance 14.00, the stretch ends on the cutoff: one exit
    /// (17 June, <c>LEAVER</c>, +14.00), forfeited 14.00, closing <b>0</b>; <c>NO_CAP_CONFIGURED</c>; breach null.
    /// Identity: 12 + 2 - 0 - 14 + 0 = 0. Stretches <c>2026-06-01..2026-07-01 ON</c> (membership, never employment).
    /// <para><b>Red conditions (F).</b> On master payroll records no exit: the record's <c>flex_exit_kind</c> and the event's
    /// exit list are null (and the closing is the engine's 0 only if the export is not refused by the R-D53 window).</para>
    /// </summary>
    [Fact]
    public async Task Leaver_MidMonth_ClosesAtZero_TheLeaverExitAtTheFrozenCutoff()
    {
        var p = await _w.NewPersonAsync(employmentEnd: new DateOnly(2026, 6, 17));
        await _w.SeedLedgerMonthAsync(p, May, closing: 12m);
        await _w.ApproveMonthAsync(p, Jun);
        await _w.SeedWeekdaysAsync(p, Jun, new DateOnly(2026, 6, 17), new Dictionary<DateOnly, decimal> { [new DateOnly(2026, 6, 16)] = 9.40m });

        var result = Ok(await _w.ExportAsync(p, Jun), "June");

        var expected = new Flex(
            12m, 0m, "CHAINED", "NO_CAP_CONFIGURED", 0m, "LEAVER", new DateOnly(2026, 6, 17), 14.00m, 0m, null, 0m,
            "2026-06-01..2026-07-01 ON");
        var record = await _w.RequireRecordAsync(p, Jun);
        var evt = await _w.ExportEventAsync(p, Jun);
        Assert.Multiple(
            () => Assert.Equal(expected, Of(result)),
            () => Assert.Equal(expected, Of(record)),
            () => Assert.Equal(new[] { ("2026-06-17", "LEAVER", 14.00m) }, Exits(evt)));
        AssertMirrors(record, evt);
    }

    /// <summary>
    /// <b>F (CI).</b> AC-2.12, the rehire: the leaving month is June (last day Wednesday 17 June, <c>LEDGER_START</c>, at the
    /// norm: exit (17 June, <c>LEAVER</c>, 0), closing 0). The person's one spell then moves to start on Wednesday 1 July
    /// (class remarks), so June holds no employed day. July (7.40 h every weekday, 1.00 h extra on Thursday 2 July) opens
    /// <c>REHIRE</c> <b>0</b> and closes 1.00, <c>NO_CAP_CONFIGURED</c>, stretches <c>2026-07-01..2026-08-01 ON</c>.
    /// Identity: 0 + 1 - 0 - 0 + 0 = 1.
    /// <para><b>Red conditions (F).</b> On master the June export of a tracked month is refused by the paired CHECK (no cap
    /// state: the R-D53 window), so the first <c>Ok</c> fails; an opening that chained June's closing would read
    /// <c>CHAINED</c>.</para>
    /// </summary>
    [Fact]
    public async Task Rehire_TheMonthAfterTheLeavingMonth_OpensAtZero()
    {
        var p = await _w.NewPersonAsync(employmentEnd: new DateOnly(2026, 6, 17));
        await _w.ApproveMonthAsync(p, Jun);
        await _w.ApproveMonthAsync(p, Jul);
        await _w.SeedWeekdaysAsync(p, Jun, new DateOnly(2026, 6, 17));
        var june = Ok(await _w.ExportAsync(p, Jun), "June");
        Assert.Equal(((string?)"LEAVER", (decimal?)0m), (june.LastExitKind, june.ClosingFlexBalance)); // the leaving month, as above

        await _w.SetEmploymentWindowAsync(p, Jul, null); // the rehire spell (single-spell storage)
        await _w.SeedWeekdaysAsync(p, Jul, new DateOnly(2026, 7, 31), new Dictionary<DateOnly, decimal> { [new DateOnly(2026, 7, 2)] = 8.40m });
        var july = Ok(await _w.ExportAsync(p, Jul), "July");

        var expected = new Flex(0m, 1.00m, "REHIRE", "NO_CAP_CONFIGURED", 0m, null, null, null, null, null, 0m, "2026-07-01..2026-08-01 ON");
        var record = await _w.RequireRecordAsync(p, Jul);
        Assert.Multiple(
            () => Assert.Equal(expected, Of(july)),
            () => Assert.Equal(expected, Of(record)));
        AssertMirrors(record, await _w.ExportEventAsync(p, Jul));
    }

    /// <summary>
    /// <b>F (CI); R-5a-69 end to end, as R-D53 ruling 5 sets it.</b> A leaver on Friday 20 February 2026 (HK OK24, fraction
    /// 1.0, no local plus cap, February the first ledger month), HR facts off the scheme from 1 March. 7.40 h on each of the
    /// 15 weekdays 2-20 February plus 6.00 h extra on Tuesday 10 February: worked 117.00, norm to the 20th 15 x 7.40 =
    /// 111.00, delta +6.00. Expected record: <c>LEDGER_START</c>, opening 0, closing <b>0</b>; <c>NO_CAP_CONFIGURED</c>,
    /// removed 0; ONE exit, <c>LEAVER</c>, 2026-02-20, forfeited <b>6.00</b>, deficit 0; breach null; stretches
    /// <c>2026-02-01..2026-02-28 ON; 2026-03-01..2026-03-01 OFF</c>. The export event's exit list holds exactly one entry
    /// (20 February, <c>LEAVER</c>, 6.00). Identity: 0 + 6 - 0 - 6 + 0 = 0. The off-change is saved through the HR-facts writer while the person
    /// is still employed, before the employment end is set: the writer refuses any save for a person whose employment has
    /// ended (403, "Target employee not found", at its scope check), which ruling 5 asks to report.
    /// <para><b>Red conditions (F).</b> On master no exit is recorded (and the tracked export is refused by the R-D53 window);
    /// a payroll that turned the day-after value into a second exit would list two. The engine half is TASK-15031-T's
    /// <c>ALeaver_ClosesToZeroOnTheLastDay_KindLeaver(12, false)</c>.</para>
    /// </summary>
    [Fact]
    public async Task Leaver20February_OffTheSchemeFrom1March_OneLeaverExit()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveMembershipAsync(p, Mar, onFlexScheme: false); // while employed: the writer refuses a person who has left
        await _w.SetEmploymentWindowAsync(p, null, new DateOnly(2026, 2, 20));
        await _w.ApproveMonthAsync(p, Jan);
        await _w.ApproveMonthAsync(p, Feb);
        await _w.SeedWeekdaysAsync(p, Feb, new DateOnly(2026, 2, 20), new Dictionary<DateOnly, decimal> { [new DateOnly(2026, 2, 10)] = 13.40m });

        var result = Ok(await _w.ExportAsync(p, Feb), "February");

        var expected = new Flex(
            0m, 0m, "LEDGER_START", "NO_CAP_CONFIGURED", 0m, "LEAVER", new DateOnly(2026, 2, 20), 6.00m, 0m, null, 0m,
            "2026-02-01..2026-02-28 ON; 2026-03-01..2026-03-01 OFF");
        var record = await _w.RequireRecordAsync(p, Feb);
        var evt = await _w.ExportEventAsync(p, Feb);
        Assert.Multiple(
            () => Assert.Equal(expected, Of(result)),
            () => Assert.Equal(expected, Of(record)),
            () => Assert.Equal(new[] { ("2026-02-20", "LEAVER", 6.00m) }, Exits(result)),
            () => Assert.Equal(new[] { ("2026-02-20", "LEAVER", 6.00m) }, Exits(evt)));
        AssertMirrors(record, evt);
    }

    /// <summary>
    /// <b>F (CI); R-5a-69's same-day case, as R-D53 ruling 5 sets it.</b> A leaver on Tuesday 31 March 2026 (the month's last
    /// day), off the scheme from 1 April. 7.40 h on each of March's 22 weekdays plus 4.00 h extra on Tuesday 10 March: worked
    /// 166.80, norm 162.80, delta +4.00. Both exit rules apply (the cutoff is the stretch's last day, and the day after the
    /// month is off); the leaver's wins: ONE exit, <c>LEAVER</c> (never <c>LEFT_SCHEME</c>), 31 March, forfeited 4.00,
    /// closing 0; stretches <c>2026-03-01..2026-03-31 ON; 2026-04-01..2026-04-01 OFF</c>. Identity: 0 + 4 - 0 - 4 + 0 = 0. The
    /// off-change is saved while the person is still employed (as in the 20 February fact).
    /// <para><b>Red conditions (F).</b> On master no exit is recorded; exit kinds checked in the other order give
    /// <c>LEFT_SCHEME</c> (the engine half: TASK-15031-T's <c>LeaverAndSchemeLeaverTogether_IsLeaver</c>, 15031-T/L-6).</para>
    /// </summary>
    [Fact]
    public async Task LeaverOn31March_OffTheSchemeFrom1April_OneLeaverExit_NeverLeftScheme()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 4, 1), onFlexScheme: false); // while employed, as above
        await _w.SetEmploymentWindowAsync(p, null, new DateOnly(2026, 3, 31));
        await _w.ApproveMonthAsync(p, Feb);
        await _w.ApproveMonthAsync(p, Mar);
        await _w.SeedWeekdaysAsync(p, Mar, new DateOnly(2026, 3, 31), new Dictionary<DateOnly, decimal> { [new DateOnly(2026, 3, 10)] = 11.40m });

        var result = Ok(await _w.ExportAsync(p, Mar), "March");

        var expected = new Flex(
            0m, 0m, "LEDGER_START", "NO_CAP_CONFIGURED", 0m, "LEAVER", new DateOnly(2026, 3, 31), 4.00m, 0m, null, 0m,
            "2026-03-01..2026-03-31 ON; 2026-04-01..2026-04-01 OFF");
        var record = await _w.RequireRecordAsync(p, Mar);
        var evt = await _w.ExportEventAsync(p, Mar);
        Assert.Multiple(
            () => Assert.Equal(expected, Of(result)),
            () => Assert.Equal(expected, Of(record)),
            () => Assert.Equal(new[] { ("2026-03-31", "LEAVER", 4.00m) }, Exits(evt)));
        AssertMirrors(record, evt);
    }
}
