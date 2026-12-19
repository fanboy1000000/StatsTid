using static StatsTid.Tests.Regression.Payroll.FlexRecordingWorld;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S150 / TASK-15043-T (AC-2.2; r3.1 REF:293; ADR-043 D1, D6, D12) - two chained months across the OK24 to OK26 change:
/// March 2026 under an OK24 local profile with a plus cap, April 2026 under an OK26 local profile without one.
///
/// <para>
/// <b>In plain language.</b> On 1 April 2026 the new collective agreement (OK26) takes over. An institution can set a
/// flex cap in its local profile for each agreement version. Here the OK24 profile caps the plus balance at 10 hours and
/// the OK26 profile sets no cap. March earns 12 hours, so 2 are forfeited and March closes at 10. April starts from
/// those 10 (chained), earns 5 more and, with no cap, closes at 15, recorded as "no flex cap configured". April's norm
/// leaves out its three Easter holidays.
/// </para>
///
/// <para>
/// <b>By hand (HK, fraction 1.0, 7.40 h a weekday).</b> March 2026 has 22 weekdays (2-6, 9-13, 16-20, 23-27, 30-31) and no
/// holiday: norm 22 x 7.40 = <b>162.80</b>. Worked: 7.40 every weekday plus 3.00 on Monday 2 to Thursday 5 March, so
/// 162.80 + 12.00 = 174.80 and delta <b>+12.00</b>; opening 0 (<c>LEDGER_START</c>, the first ledger month). The month-end
/// cap test under OK24's plus cap 10.00: 12.00 &gt; 10.00, so <c>FORFEITED</c>, removed <b>2.00</b>, closing <b>10.00</b>.
/// Identity: 0 + 12 - 2 - 0 + 0 = 10. April 2026 has 22 weekdays less Maundy Thursday 2, Good Friday 3 and Easter
/// Monday 6 April = 19 working days: norm 19 x 7.40 = <b>140.60</b>. Worked: 7.40 on each of the 19 plus 5.00 on Tuesday 7
/// April, so 145.60 and delta <b>+5.00</b>; opening <c>CHAINED</c> 10.00; OK26 sets no plus cap, so
/// <c>NO_CAP_CONFIGURED</c>, removed 0, closing <b>15.00</b>. Identity: 10 + 5 - 0 - 0 + 0 = 15. Both months: no exit, no
/// minus cap (breach null), no daily cap (excess 0), wholly on the scheme.
/// </para>
///
/// <para>
/// <b>Inputs.</b> Both profiles through the profile writer; hours, approvals by SQL (<see cref="FlexRecordingWorld"/>).
/// Each month's own approval is seeded, and the month before it too (a seeding no calculation asks for any more).
/// Docker-gated: <b>CI-pending</b>.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class OkTransitionFlexChainTests : IClassFixture<FlexLedgerHostFixture>, IAsyncLifetime
{
    private static readonly DateOnly Feb = new(2026, 2, 1);
    private static readonly DateOnly Mar = new(2026, 3, 1);
    private static readonly DateOnly Apr = new(2026, 4, 1);

    private readonly FlexLedgerHostFixture _fx;
    private FlexRecordingWorld _w = null!;

    public OkTransitionFlexChainTests(FlexLedgerHostFixture fx) => _fx = fx;

    public Task InitializeAsync()
    {
        _w = FlexRecordingWorld.Create(_fx);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _w.DisposeAsync();

    /// <summary>
    /// <b>F (CI).</b> AC-2.2, the values in the class remarks: March <c>FORFEITED</c> removed 2.00 closing 10.00
    /// (<c>LEDGER_START</c> 0); April <c>CHAINED</c> 10.00, its norm 140.60, <c>NO_CAP_CONFIGURED</c> removed 0 closing
    /// 15.00. Each on the result, the record's columns and the export event's members (the mirror).
    /// <para><b>Red conditions (F).</b> On master (<c>b9d94383</c>) payroll records no flex outcome: the record's
    /// <c>flex_cap_state</c> and the event's <c>capState</c> are null, so the March <c>FORFEITED</c> assertions fail (and a
    /// tracked export without them is refused by the paired CHECK, the R-D53 window, so the export itself answers 500).</para>
    /// </summary>
    [Fact]
    public async Task March_Ok24Capped_Forfeits_April_Ok26NoCap_ChainsTheClosing()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveProfileAsync(p, "OK24", new DateOnly(2026, 1, 1), new Dictionary<string, object?> { ["flexPlusCapHours"] = 10.00m });
        await _w.SaveProfileAsync(p, "OK26", Apr); // the OK26 profile sets no plus cap
        await _w.ApproveMonthAsync(p, Feb);
        await _w.ApproveMonthAsync(p, Mar);
        await _w.ApproveMonthAsync(p, Apr);
        await _w.SeedWeekdaysAsync(p, Mar, new DateOnly(2026, 3, 31), new Dictionary<DateOnly, decimal>
        {
            [new DateOnly(2026, 3, 2)] = 10.40m, [new DateOnly(2026, 3, 3)] = 10.40m,
            [new DateOnly(2026, 3, 4)] = 10.40m, [new DateOnly(2026, 3, 5)] = 10.40m,
        });
        await _w.SeedWeekdaysAsync(p, Apr, new DateOnly(2026, 4, 30),
            new Dictionary<DateOnly, decimal> { [new DateOnly(2026, 4, 7)] = 12.40m },
            skip: new[] { new DateOnly(2026, 4, 2), new DateOnly(2026, 4, 3), new DateOnly(2026, 4, 6) });

        var march = Ok(await _w.ExportAsync(p, Mar), "March");
        var april = Ok(await _w.ExportAsync(p, Apr), "April");

        var marchRecord = await _w.RequireRecordAsync(p, Mar);
        var aprilRecord = await _w.RequireRecordAsync(p, Apr);
        var marchExpected = new Flex(
            Opening: 0m, Closing: 10.00m, Provenance: "LEDGER_START", CapState: "FORFEITED", Removed: 2.00m,
            ExitKind: null, ExitDate: null, Forfeited: null, Deficit: null, Breach: null, Excess: 0m,
            Stretches: "2026-03-01..2026-04-01 ON");
        var aprilExpected = new Flex(
            Opening: 10.00m, Closing: 15.00m, Provenance: "CHAINED", CapState: "NO_CAP_CONFIGURED", Removed: 0m,
            ExitKind: null, ExitDate: null, Forfeited: null, Deficit: null, Breach: null, Excess: 0m,
            Stretches: "2026-04-01..2026-05-01 ON");
        // April's norm is the one flex settles on: worked 145.60 (seeded above) less the delta closing - opening = 5.00 gives
        // 140.60, so a norm that kept the three Easter days (162.80) closes at 10 + 145.60 - 162.80 = -7.20 instead of 15.00.
        Assert.Multiple(
            () => Assert.Equal(marchExpected, Of(march)),
            () => Assert.Equal(marchExpected, Of(marchRecord)),
            () => Assert.Equal(aprilExpected, Of(april)),
            () => Assert.Equal(aprilExpected, Of(aprilRecord)),
            () => Assert.Equal((decimal?)140.60m, 145.60m - (april.ClosingFlexBalance - april.OpeningFlexBalance)));

        AssertMirrors(marchRecord, await _w.ExportEventAsync(p, Mar));
        AssertMirrors(aprilRecord, await _w.ExportEventAsync(p, Apr));
    }
}
