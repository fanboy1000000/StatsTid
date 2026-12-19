using static StatsTid.Tests.Regression.Payroll.FlexRecordingWorld;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S150 / TASK-15061-T (AC-2.20; r3.1 REF:186 and REF:205; ADR-043 D6; HRP-029; R-D72 W2e-8, W2e-14; R-D73 (OQ-W2e-1 = (b)); R-D82) -
/// pay honours a manager's flex-cap exception, end to end through the real Backend route that records it, the real Payroll host and
/// the real Rule Engine: the exception covers its own month only, the month records <c>EXCEPTION</c> only where it kept hours, a
/// month within the cap keeps its ordinary state, and a correction of an already-paid month picks the exception up.
///
/// <para>
/// <b>In plain language.</b> A manager decides that, for one person and one month, the flex cap removes nothing at the month's end.
/// So the hours above the cap stand as flex instead of being forfeited, the month's record says so (<c>EXCEPTION</c>), and the NEXT
/// month, with no exception of its own, opens on the higher balance and has its own cap test. The state says <c>EXCEPTION</c> only when
/// the exception really kept hours: a month that was within the cap anyway keeps <c>WITHIN_CAP</c>.
/// </para>
///
/// <para>
/// <b>By hand (the <see cref="FlexCapOutcomeTests"/> forfeiture world).</b> June 2026: 22 weekdays (1-5, 8-12, 15-19, 22-26, 29-30), no
/// holiday, norm 22 x 7.40 = 162.80; July 2026: 23 weekdays, no holiday, norm 23 x 7.40 = 170.20; HK OK26, fraction 1.0, wholly on the
/// scheme (stretches <c>2026-06-01..2026-07-01 ON</c>, <c>2026-07-01..2026-08-01 ON</c>); May recorded at +30.00 (opening <c>CHAINED</c>
/// 30.00); 2.00 h extra on each of Monday 1 to Friday 5 June (+10.00, so 40.00); plus cap 37.
/// <list type="bullet">
///   <item><b>June with an exception:</b> <c>EXCEPTION</c>, removed 0, closing <b>40.00</b>, no <c>FLEX_PAYOUT</c> line. Identity
///   30 + 10 - 0 - 0 + 0 = 40. (Without it: <c>FORFEITED</c>, removed 3.00, closing 37.00.)</item>
///   <item><b>July, no exception, on the NORM</b> (7.40 h on each of its 23 weekdays): opens <c>CHAINED</c> 40.00, delta 0, the cap test
///   forfeits 40 - 37 = <b>3.00</b>: <c>FORFEITED</c>, closing 37.00. Identity 40 + 0 - 3 - 0 + 0 = 37. There is no exit in this month, so
///   OQ-W2e-1 = (b) does not change it.</item>
///   <item><b>June within the cap, with an exception</b> (plus cap 50, balance 40): the engine never says <c>EXCEPTION</c> where nothing
///   would have been removed (W2e-8): <c>WITHIN_CAP</c>, removed 0, closing 40.00; the stored pieces still carry the exception (the decision
///   is frozen on every piece whatever the engine did with it).</item>
///   <item><b>The correction:</b> June exported <c>FORFEITED</c> 3.00, closing 37.00; the exception granted through the route; June's
///   correction records <c>EXCEPTION</c>, removed 0, closing 40.00 (before 37.00, after 40.00), and its
///   <c>RetroactiveCorrectionRequested</c> carries the state.</item>
/// </list>
/// </para>
///
/// <para>
/// <b>Inputs.</b> The institution's flex settings through the profile writer, the exception through TASK-15060's route (the GlobalAdmin
/// caller), the hours, approvals and the seeded May record by SQL (<see cref="FlexRecordingWorld"/>). Docker-gated: <b>CI-pending</b>.
/// Every fact is kind F: at the base before pay read the exception (<c>d4bd9613</c>) the grant route and the table exist but pay ignores the
/// exception, so each fact fails there (named per fact). Observed on the local cluster with the mutation "pay ignores the exception" (the
/// derivation freezes null; <c>15061-T/L-6</c>): all three facts turn red, as quoted in each fact's red conditions.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class FlexCapExceptionPayTests : IClassFixture<FlexLedgerHostFixture>, IAsyncLifetime
{
    private static readonly DateOnly Apr = new(2026, 4, 1);
    private static readonly DateOnly May = new(2026, 5, 1);
    private static readonly DateOnly Jun = new(2026, 6, 1);
    private static readonly DateOnly Jul = new(2026, 7, 1);
    private static readonly DateOnly Jul31 = new(2026, 7, 31);
    private static readonly DateOnly Jun30 = new(2026, 6, 30);
    private const string JuneOn = "2026-06-01..2026-07-01 ON";
    private const string JulyOn = "2026-07-01..2026-08-01 ON";

    private readonly FlexLedgerHostFixture _fx;
    private FlexRecordingWorld _w = null!;

    public FlexCapExceptionPayTests(FlexLedgerHostFixture fx) => _fx = fx;

    public Task InitializeAsync()
    {
        _w = FlexRecordingWorld.Create(_fx);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _w.DisposeAsync();

    /// <summary>
    /// <b>F (CI; AC-2.20; R-D82 fact 4).</b> The exception covers its own month only. May recorded at +30.00; 2.00 h extra on each of 1-5
    /// June; plus cap 37; an exception for June granted through the route. June: the record and the export event say <c>EXCEPTION</c>,
    /// removed 0, closing 40.00, stretches <c>2026-06-01..2026-07-01 ON</c>, no <c>FLEX_PAYOUT</c> line, and June's pieces in the stored proof
    /// carry <c>flexCapException</c> true. July 2026, no exception, 7.40 h on each of its 23 weekdays: opens <c>CHAINED</c> 40.00, delta 0,
    /// its cap test forfeits 3.00: <c>FORFEITED</c>, closing 37.00; July's stored pieces carry no member.
    /// <para><b>Red conditions (F).</b> Where pay ignores the exception (the base <c>d4bd9613</c>, and <c>15061-T/L-6</c>, observed) June records <c>FORFEITED</c> / 3.00 / 37.00 and the
    /// first <c>Assert.Multiple</c> fails (Expected <c>CapState = EXCEPTION, Closing = 40.00</c>, Actual <c>CapState = FORFEITED, Removed = 3.00, Closing = 37.00</c>).</para>
    /// </summary>
    [Fact]
    public async Task Exception_CoversItsMonthOnly_JuneKeepsTheHours_JulyForfeitsAsOrdinary()
    {
        var p = await NewHolderAsync(plusCap: 37m);
        await _w.GrantExceptionAsync(p, Jun);

        var june = Ok(await _w.ExportAsync(p, Jun), "June");

        var juneExpected = new Flex(30m, 40.00m, "CHAINED", "EXCEPTION", 0m, null, null, null, null, null, 0m, JuneOn);
        var juneRecord = await _w.RequireRecordAsync(p, Jun);
        var juneEvent = await _w.ExportEventAsync(p, Jun);
        Assert.Multiple(
            () => Assert.Equal(juneExpected, Of(june)),
            () => Assert.Equal(juneExpected, Of(juneRecord)),
            () => Assert.Equal("EXCEPTION", Str(juneEvent, "capState")),
            () => Assert.DoesNotContain(june.ExportLines, l => l.SourceTimeType == "FLEX_PAYOUT"),
            () => Assert.DoesNotContain(juneRecord.CurrentLines, l => l.SourceTimeType == "FLEX_PAYOUT"));
        AssertMirrors(juneRecord, juneEvent);
        var junePieces = await _w.FrozenPiecesAsync(p, Jun);
        Assert.NotEmpty(junePieces);
        Assert.All(junePieces, piece => Assert.Equal("true", piece.Exception));

        await _w.ApproveMonthAsync(p, Jul);
        await _w.SeedWeekdaysAsync(p, Jul, Jul31);
        var july = Ok(await _w.ExportAsync(p, Jul), "July");

        var julyExpected = new Flex(40.00m, 37.00m, "CHAINED", "FORFEITED", 3.00m, null, null, null, null, null, 0m, JulyOn);
        var julyRecord = await _w.RequireRecordAsync(p, Jul);
        Assert.Multiple(
            () => Assert.Equal(julyExpected, Of(july)),
            () => Assert.Equal(julyExpected, Of(julyRecord)));
        AssertMirrors(julyRecord, await _w.ExportEventAsync(p, Jul));
        var julyPieces = await _w.FrozenPiecesAsync(p, Jul);
        Assert.NotEmpty(julyPieces);
        Assert.All(julyPieces, piece => Assert.Null(piece.Exception));
    }

    /// <summary>
    /// <b>F (CI; R-D72 W2e-14, fact 4b; W2e-8).</b> An ACTIVE exception on a month whose balance is within the cap: plus cap 50, May at +30.00,
    /// +10.00 in June, so 40.00 (within 50). The record and the event say <c>WITHIN_CAP</c> (the engine never says <c>EXCEPTION</c> where the
    /// exception kept nothing), removed 0, closing 40.00; June's stored pieces carry <c>flexCapException</c> true all the same.
    /// <para><b>Red conditions (F).</b> Where pay ignores the exception (the base, and <c>15061-T/L-6</c>, observed) the record is right already (<c>WITHIN_CAP</c> / 40.00) and the
    /// stored pieces carry no member: <c>Assert.All</c> fails (Expected <c>"true"</c>, Actual <c>null</c>). A pay that took the exception as
    /// "always <c>EXCEPTION</c>" records <c>EXCEPTION</c>, failing the cap-state assertion.</para>
    /// </summary>
    [Fact]
    public async Task ExceptionWithinTheCap_RecordsWithinCap_AndTheStoredPiecesCarryTheMember()
    {
        var p = await NewHolderAsync(plusCap: 50m);
        await _w.GrantExceptionAsync(p, Jun);

        var june = Ok(await _w.ExportAsync(p, Jun), "June");

        var expected = new Flex(30m, 40.00m, "CHAINED", "WITHIN_CAP", 0m, null, null, null, null, null, 0m, JuneOn);
        var record = await _w.RequireRecordAsync(p, Jun);
        var evt = await _w.ExportEventAsync(p, Jun);
        Assert.Multiple(
            () => Assert.Equal(expected, Of(june)),
            () => Assert.Equal(expected, Of(record)),
            () => Assert.Equal("WITHIN_CAP", Str(evt, "capState")));
        AssertMirrors(record, evt);
        var pieces = await _w.FrozenPiecesAsync(p, Jun);
        Assert.NotEmpty(pieces);
        Assert.All(pieces, piece => Assert.Equal("true", piece.Exception));
    }

    /// <summary>
    /// <b>F (CI; R-D72 W2e-14, fact 4c).</b> June is exported as <c>FORFEITED</c> 3.00, closing 37.00 (plus cap 37, no exception). An
    /// exception for June is then granted through the route, and June's correction (<c>/recalculate</c>) records <c>EXCEPTION</c>, removed 0,
    /// closing 40.00, with the correction's before 37.00 and after 40.00 on the result and on <c>RetroactiveCorrectionRequested</c>, which
    /// carries the state <c>EXCEPTION</c> and mirrors the record. The export event keeps saying what June was paid as (<c>FORFEITED</c>).
    /// <para><b>Red conditions (F).</b> Where pay ignores the exception (the base, and <c>15061-T/L-6</c>, observed) the correction records <c>FORFEITED</c> / 3.00 / 37.00 again:
    /// Expected <c>EXCEPTION</c> / 40.00 and (37.00, 40.00), Actual <c>FORFEITED</c> / 37.00 and (37.00, 37.00), on the record, the result and the event.</para>
    /// </summary>
    [Fact]
    public async Task Correction_AfterAGrant_RecordsException_AndTheCorrectionEventCarriesTheState()
    {
        var p = await NewHolderAsync(plusCap: 37m);
        Ok(await _w.ExportAsync(p, Jun), "June");
        Assert.Equal(new Flex(30m, 37.00m, "CHAINED", "FORFEITED", 3.00m, null, null, null, null, null, 0m, JuneOn), Of(await _w.RequireRecordAsync(p, Jun)));

        await _w.GrantExceptionAsync(p, Jun);
        var correction = OkCorrection(await _w.RecalculateAsync(p, Jun), "June's correction");

        var corrected = await _w.RequireRecordAsync(p, Jun);
        var correctionEvent = await _w.LatestCorrectionEventAsync(p, Jun);
        var exportEvent = await _w.ExportEventAsync(p, Jun);
        Assert.Multiple(
            () => Assert.Equal(new Flex(30m, 40.00m, "CHAINED", "EXCEPTION", 0m, null, null, null, null, null, 0m, JuneOn), Of(corrected)),
            () => Assert.Equal(((decimal?)37.00m, (decimal?)40.00m), (correction.ClosingFlexBalanceBefore, correction.ClosingFlexBalanceAfter)),
            () => Assert.Equal("EXCEPTION", Str(correctionEvent, "capState")),
            () => Assert.Equal(((decimal?)37.00m, (decimal?)40.00m),
                (Num(correctionEvent, "closingFlexBalanceBefore"), Num(correctionEvent, "closingFlexBalanceAfter"))),
            () => Assert.Equal(((string?)"FORFEITED", (decimal?)3.00m), (Str(exportEvent, "capState"), Num(exportEvent, "capRemovedHours"))));
        AssertMirrors(corrected, correctionEvent, correction: true);
    }

    // ─── fixtures ─────────────────────────────────────────────────────────

    /// <summary>June with May recorded at +30.00, 2.00 h extra on Monday 1 to Friday 5 June (+10.00) and the given plus cap; June approved.</summary>
    private async Task<Person> NewHolderAsync(decimal plusCap)
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveProfileAsync(p, "OK26", Apr, new Dictionary<string, object?> { ["flexPlusCapHours"] = plusCap });
        await _w.SeedLedgerMonthAsync(p, May, closing: 30m);
        await _w.ApproveMonthAsync(p, Jun);
        await _w.SeedWeekdaysAsync(p, Jun, Jun30, Enumerable.Range(1, 5).ToDictionary(d => new DateOnly(2026, 6, d), _ => 9.40m));
        return p;
    }
}
