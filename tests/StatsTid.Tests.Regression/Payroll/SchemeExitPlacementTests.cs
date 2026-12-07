using static StatsTid.Tests.Regression.Payroll.FlexRecordingWorld;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S150 / TASK-15043-T (AC-2.9; r3.1 O-2, REF:195, REF:300; P-9) - where the exit of an off-change from the 1st of a month
/// lands: in the month before, whether HR saves the change before that month is paid (forward-dated) or after (backdated
/// into an exported month).
///
/// <para>
/// <b>In plain language.</b> If HR takes someone off the flex scheme from 1 July, the last day on the scheme is 30 June,
/// so June's record holds the exit and July is an off month holding 0. When HR saves the change before June is paid,
/// June's normal calculation writes the exit. When HR saves it after June was paid, the change lands on HR's worklist
/// naming June, and June's correction writes the exit.
/// </para>
///
/// <para>
/// <b>By hand.</b> June 2026 (22 weekdays, no holiday), HK OK26, fraction 1.0, no local profile (no cap), 7.40 h on every
/// weekday and 3.00 h extra on Tuesday 2 June: <c>LEDGER_START</c> 0, delta +3.00. With the off-change known, the stretch
/// ends on 30 June and the day after (1 July) is off: one exit (30 June, <c>LEFT_SCHEME</c>, +3.00), forfeited 3.00,
/// closing <b>0</b>, stretches <c>2026-06-01..2026-06-30 ON; 2026-07-01..2026-07-01 OFF</c>. Identity:
/// 0 + 3 - 0 - 3 + 0 = 0. Without it: no exit, closing 3.00, <c>2026-06-01..2026-07-01 ON</c>.
/// </para>
///
/// <para>
/// <b>Inputs.</b> Membership through the HR-facts writer; hours and approvals by SQL (<see cref="FlexRecordingWorld"/>).
/// Docker-gated: <b>CI-pending</b>.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class SchemeExitPlacementTests : IClassFixture<FlexLedgerHostFixture>, IAsyncLifetime
{
    private static readonly DateOnly Jun = new(2026, 6, 1);
    private static readonly DateOnly Jun30 = new(2026, 6, 30);
    private static readonly DateOnly Jul = new(2026, 7, 1);

    private readonly FlexLedgerHostFixture _fx;
    private FlexRecordingWorld _w = null!;

    public SchemeExitPlacementTests(FlexLedgerHostFixture fx) => _fx = fx;

    public Task InitializeAsync()
    {
        _w = FlexRecordingWorld.Create(_fx);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _w.DisposeAsync();

    private static readonly Flex JuneWithTheExit = new(
        0m, 0m, "LEDGER_START", "NO_CAP_CONFIGURED", 0m, "LEFT_SCHEME", Jun30, 3.00m, 0m, null, 0m,
        "2026-06-01..2026-06-30 ON; 2026-07-01..2026-07-01 OFF");

    /// <summary>
    /// <b>F (CI).</b> O-2, forward-dated: HR records off from Wednesday 1 July 2026 BEFORE June is calculated. June's normal
    /// calculation writes the one exit (30 June, <c>LEFT_SCHEME</c>, +3.00), closing 0 (class remarks); July is
    /// <c>OFF_SCHEME</c>, <c>CHAINED</c> 0 to 0, stretches <c>2026-07-01..2026-08-01 OFF</c>.
    /// <para><b>Red conditions (F).</b> On master no membership (and no day-after value) is sent: June has no exit and
    /// closes 3.00, July is an on month.</para>
    /// </summary>
    [Fact]
    public async Task ForwardDated_OffFromThe1stOfJuly_JunesCalculationWritesTheExit_JulyIsOffScheme()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveMembershipAsync(p, Jul, onFlexScheme: false);
        await _w.ApproveMonthAsync(p, Jun);
        await _w.ApproveMonthAsync(p, Jul);
        await _w.SeedWeekdaysAsync(p, Jun, new DateOnly(2026, 7, 31), new Dictionary<DateOnly, decimal> { [new DateOnly(2026, 6, 2)] = 10.40m });

        var june = Ok(await _w.ExportAsync(p, Jun), "June");
        Ok(await _w.ExportAsync(p, Jul), "July");

        var juneRecord = await _w.RequireRecordAsync(p, Jun);
        var julyRecord = await _w.RequireRecordAsync(p, Jul);
        var juneEvent = await _w.ExportEventAsync(p, Jun);
        Assert.Multiple(
            () => Assert.Equal(JuneWithTheExit, Of(june)),
            () => Assert.Equal(JuneWithTheExit, Of(juneRecord)),
            () => Assert.Equal(new[] { ("2026-06-30", "LEFT_SCHEME", 3.00m) }, Exits(juneEvent)),
            () => Assert.Equal(
                new Flex(0m, 0m, "CHAINED", "OFF_SCHEME", 0m, null, null, null, null, null, 0m, "2026-07-01..2026-08-01 OFF"),
                Of(julyRecord)));
        AssertMirrors(juneRecord, juneEvent);
    }

    /// <summary>
    /// <b>F (CI).</b> O-2, backdated into an exported June (P-9): June is exported first with nothing recorded (all on: no
    /// exit, closing 3.00, <c>2026-06-01..2026-07-01 ON</c>); HR then saves off from 1 July. The worklist lists June: an
    /// <c>EXPORTED_MONTH</c> row for 2026-06 whose trigger is <c>HR_FACTS_CHANGE</c>. June's correction writes the exit:
    /// closing before 3.00, after 0; the record now holds the exit (30 June, <c>LEFT_SCHEME</c>, forfeited 3.00) and the
    /// stretches <c>2026-06-01..2026-06-30 ON; 2026-07-01..2026-07-01 OFF</c>; the correction event mirrors it and lists the
    /// exit; the export event still holds what June was first paid at (no exit, closing 3.00).
    /// <para><b>Red conditions (F).</b> On master the correction sends no membership: no exit, closing after 3.00, and the
    /// record's exit columns stay null.</para>
    /// </summary>
    [Fact]
    public async Task Backdated_IntoAnExportedJune_TheWorklistListsJune_JunesCorrectionWritesTheExit()
    {
        var p = await _w.NewPersonAsync();
        await _w.ApproveMonthAsync(p, Jun);
        await _w.SeedWeekdaysAsync(p, Jun, Jun30, new Dictionary<DateOnly, decimal> { [new DateOnly(2026, 6, 2)] = 10.40m });

        var june = Ok(await _w.ExportAsync(p, Jun), "June");
        var firstPaid = new Flex(0m, 3.00m, "LEDGER_START", "NO_CAP_CONFIGURED", 0m, null, null, null, null, null, 0m, "2026-06-01..2026-07-01 ON");
        Assert.Equal(firstPaid, Of(june)); // the control: June paid with nothing recorded

        await _w.SaveMembershipAsync(p, Jul, onFlexScheme: false);
        var worklist = await _w.WorklistAsync(p);
        Assert.Contains(worklist, row => row is { Kind: "EXPORTED_MONTH", Year: 2026, Month: 6 } && row.Triggers.Contains("HR_FACTS_CHANGE"));

        var correction = OkCorrection(await _w.RecalculateAsync(p, Jun), "June's correction");

        var record = await _w.RequireRecordAsync(p, Jun);
        var correctionEvent = await _w.LatestCorrectionEventAsync(p, Jun);
        var exportEvent = await _w.ExportEventAsync(p, Jun);
        Assert.Multiple(
            () => Assert.Equal(((decimal?)3.00m, (decimal?)0m), (correction.ClosingFlexBalanceBefore, correction.ClosingFlexBalanceAfter)),
            () => Assert.Equal(JuneWithTheExit, Of(record)),
            () => Assert.Equal(new[] { ("2026-06-30", "LEFT_SCHEME", 3.00m) }, Exits(correctionEvent)),
            () => Assert.Equal(((decimal?)3.00m, (string?)null), (Num(exportEvent, "closingFlexBalance"), Str(exportEvent, "lastExitKind"))));
        AssertMirrors(record, correctionEvent, correction: true);
    }
}
