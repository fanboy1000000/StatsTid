using System.Text.Json;
using static StatsTid.Tests.Regression.Payroll.FlexRecordingWorld;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S150 / TASK-15043-T (AC-2.22; the plan's DV-3 and NR-1; R-D53 ruling 2) - both export events carry what the record
/// holds: every new flex column of <c>payroll_export_records</c> equals its member on <c>PayrollExportGenerated</c> (the
/// export) and on <c>RetroactiveCorrectionRequested</c> (a correction, after-values), and the dated exit list is on both.
///
/// <para>
/// <b>In plain language.</b> The event stream is the audit trail: anyone reconstructing a month later reads the events,
/// not the table. So whatever the record says about flex (the cap outcome, the hours removed, the exits, the breach, the
/// daily excess, the membership text) the event that wrote it says too, and a correction's event says what the corrected
/// record now holds, while the original export's event keeps what the month was first paid at.
/// </para>
///
/// <para>
/// <b>Coverage.</b> The mirror (<see cref="FlexRecordingWorld.AssertMirrors"/>) runs on every recorded month the
/// flex-recording facts read: <c>FORFEITED</c> (<c>OkTransitionFlexChainTests</c>, <c>FlexCapOutcomeTests</c>),
/// <c>NO_CAP_CONFIGURED</c> (most), <c>PAID_1_1</c> (<c>FlexCapOutcomeTests</c>), <c>OFF_SCHEME</c> (<c>SchemeExitTests</c>,
/// on the export and on a correction), two exits on the export and on a correction (<c>SchemeExitTests.TwoExits_*</c>),
/// a leaver (<c>LeaverFlexTests</c>). The facts here add <c>WITHIN_CAP</c>, a correction that changes the cap state, and a
/// correction of a month with no employed day. Inputs as <see cref="FlexRecordingWorld"/> says. Docker-gated:
/// <b>CI-pending</b>.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class PayrollExportEventMirrorTests : IClassFixture<FlexLedgerHostFixture>, IAsyncLifetime
{
    private static readonly DateOnly Jun = new(2026, 6, 1);
    private static readonly DateOnly Jun30 = new(2026, 6, 30);
    private const string AllOn = "2026-06-01..2026-07-01 ON";

    /// <summary>The ten flex members of both events (TASK-15043's report, "The recording").</summary>
    private static readonly string[] TenMembers =
    {
        "capState", "capRemovedHours", "exits", "lastExitKind", "lastExitDate", "exitForfeitedHours",
        "exitDeficitHours", "minusCapBreachHours", "dailyCapExcessHours", "flexMembershipStretches",
    };

    private readonly FlexLedgerHostFixture _fx;
    private FlexRecordingWorld _w = null!;

    public PayrollExportEventMirrorTests(FlexLedgerHostFixture fx) => _fx = fx;

    public Task InitializeAsync()
    {
        _w = FlexRecordingWorld.Create(_fx);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _w.DisposeAsync();

    /// <summary>
    /// <b>F (CI).</b> R-D53 ruling 2. June 2026, HK OK26, plus cap 37.00 (profile writer), <c>LEDGER_START</c> 0, 10.00 h
    /// extra on Monday 1 to Thursday 4 June (17.40 h each): delta +40.00. The export: <c>FORFEITED</c>, removed <b>3.00</b>,
    /// closing <b>37.00</b> on the record and its event. Thursday 4 June is then corrected to 12.40 h (5.00 h removed):
    /// delta +35.00, within the cap, so the correction event and the record show <c>WITHIN_CAP</c>, removed <b>0</b>,
    /// closing <b>35.00</b>, with <c>closingFlexBalanceBefore</c> 37.00 and <c>closingFlexBalanceAfter</c> 35.00; the export
    /// event still reads <c>FORFEITED</c> / 3.00 / 37.00 (so "before" is read from it). Identities: 0 + 40 - 3 = 37;
    /// 0 + 35 - 0 = 35.
    /// <para><b>Red conditions (F).</b> On master neither event carries <c>capState</c> (and the tracked export is refused
    /// by the R-D53 window); a correction that left the record's columns as exported keeps <c>FORFEITED</c>, failing the
    /// record's <c>WITHIN_CAP</c>.</para>
    /// </summary>
    [Fact]
    public async Task Forfeited_ThenCorrectedWithinTheCap_BothEventsMirrorTheRecordAtTheirTime()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveProfileAsync(p, "OK26", new DateOnly(2026, 4, 1), new Dictionary<string, object?> { ["flexPlusCapHours"] = 37m });
        await _w.ApproveMonthAsync(p, Jun);
        await _w.SeedWeekdaysAsync(p, Jun, Jun30, Enumerable.Range(1, 4).ToDictionary(d => new DateOnly(2026, 6, d), _ => 17.40m));

        Ok(await _w.ExportAsync(p, Jun), "June");
        var exported = await _w.RequireRecordAsync(p, Jun);
        var exportEvent = await _w.ExportEventAsync(p, Jun);
        Assert.Equal(new Flex(0m, 37.00m, "LEDGER_START", "FORFEITED", 3.00m, null, null, null, null, null, 0m, AllOn), Of(exported));
        AssertMirrors(exported, exportEvent);

        await _w.ChangeHoursAsync(p, new DateOnly(2026, 6, 4), 12.40m);
        var correction = OkCorrection(await _w.RecalculateAsync(p, Jun), "June's correction");

        var corrected = await _w.RequireRecordAsync(p, Jun);
        var correctionEvent = await _w.LatestCorrectionEventAsync(p, Jun);
        var exportEventAfter = await _w.ExportEventAsync(p, Jun);
        Assert.Multiple(
            () => Assert.Equal(new Flex(0m, 35.00m, "LEDGER_START", "WITHIN_CAP", 0m, null, null, null, null, null, 0m, AllOn), Of(corrected)),
            () => Assert.Equal(((decimal?)37.00m, (decimal?)35.00m), (correction.ClosingFlexBalanceBefore, correction.ClosingFlexBalanceAfter)),
            () => Assert.Equal(((decimal?)37.00m, (decimal?)35.00m),
                (Num(correctionEvent, "closingFlexBalanceBefore"), Num(correctionEvent, "closingFlexBalanceAfter"))),
            () => Assert.Equal(((string?)"FORFEITED", (decimal?)3.00m, (decimal?)37.00m),
                (Str(exportEventAfter, "capState"), Num(exportEventAfter, "capRemovedHours"), Num(exportEventAfter, "closingFlexBalance"))));
        AssertMirrors(corrected, correctionEvent, correction: true);
    }

    /// <summary>
    /// <b>F (CI).</b> R-D53 ruling 2: a correction of a month with no employed day carries all ten flex members null. June
    /// 2026 is exported (<c>LEDGER_START</c>, at the norm: <c>NO_CAP_CONFIGURED</c>, closing 0); the person's employment is
    /// then edited to start on Wednesday 1 July, so June holds no employed day; June's correction settles no flex
    /// (<c>openingFlexBalanceUsed</c> absent), so its <c>RetroactiveCorrectionRequested</c> carries none of the ten members
    /// (each absent or null), and the record keeps the flex it was paid at (R-48: a month with no employed day keeps its
    /// triple; the CHECK keeps the state with it).
    /// <para><b>Red conditions (F).</b> On master the June export of a tracked month is refused by the paired CHECK (the
    /// R-D53 window), so the first <c>Ok</c> fails; a correction that copied the export's outcome onto the event would carry
    /// <c>capState</c>.</para>
    /// </summary>
    [Fact]
    public async Task CorrectionOfAMonthWithNoEmployedDay_CarriesAllTenMembersNull_TheRecordKeepsItsFlex()
    {
        var p = await _w.NewPersonAsync();
        await _w.ApproveMonthAsync(p, Jun);
        await _w.SeedWeekdaysAsync(p, Jun, Jun30);
        Ok(await _w.ExportAsync(p, Jun), "June");
        var paid = new Flex(0m, 0m, "LEDGER_START", "NO_CAP_CONFIGURED", 0m, null, null, null, null, null, 0m, AllOn);
        Assert.Equal(paid, Of(await _w.RequireRecordAsync(p, Jun)));

        await _w.SetEmploymentWindowAsync(p, new DateOnly(2026, 7, 1), null);
        var correction = OkCorrection(await _w.RecalculateAsync(p, Jun), "June's correction");

        var evt = await _w.LatestCorrectionEventAsync(p, Jun);
        var record = await _w.RequireRecordAsync(p, Jun);
        Assert.Multiple(
            () => Assert.Null(correction.OpeningFlexBalanceUsed),
            () => Assert.False(Has(evt, "openingFlexBalanceUsed")),
            () => Assert.DoesNotContain(TenMembers, name => Has(evt, name)),
            () => Assert.Equal(paid, Of(record)));
    }

    private static bool Has(JsonElement evt, string name) =>
        evt.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null;
}
