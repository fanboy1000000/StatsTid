using System.Net;
using System.Text.Json;
using Xunit;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S150 TASK-15004-T (AC-0.13, AC-0.7 (last fact); r3.1 REF:152, REF:278; owner Q3 = A, R3, R16, R20, R-D2; mutations
/// M-11, M-36, M-40) - HR's settlement reversal re-derives the reversed year in EVERY mode before anything re-settles it.
///
/// <para><b>Plain language.</b> A settled holiday year keeps its counted total (<c>used</c>) frozen while later changes
/// pile up as a separate "pending" figure. Reversing the settlement is how HR repairs that: the reversal recounts the year
/// first, so <c>used</c> becomes the true sum of the bookings (the "would-be" figure) and pending goes back to zero, and
/// only then, if HR asked for a new settlement, is the year settled again on the corrected figure.</para>
///
/// <para><b>The fixture and its pending source (brief obligation 2; R20).</b> <see cref="QuotaUseWriterTestBase.SeedSettledWithPendingAsync"/>:
/// an HK employee books 7.4 h on Monday 2 March 2026 (1.0 day; 1 March 2026 is a Sunday) in the open year 2025, the year
/// is settled by SQL (the frozen <c>used</c> is 1.0), and then <b>a Skema save into the settled year</b> (AC-0.7's route,
/// which mutation M-36 does not touch) books 7.4 h on Tuesday 10 March 2026: the row stores 1.0, <c>used</c> stays
/// 1.0 and pending is set to 2.0 - 1.0 = <b>1.0</b>. No row is stale and no row is seeded by SQL. The spec literals: after
/// the reversal <c>used</c> = <b>2.0</b> (the would-be figure) and pending = <b>0</b>; the reversal's event carries
/// <c>usedDelta</c> = 2.0 - 1.0 = <b>1.0</b>, withheld use = -pending = <b>-1.0</b> and pending after <b>0</b>, trigger
/// <c>SETTLEMENT_REVERSAL</c> (R-D2).</para>
///
/// <para><b>The three modes.</b> BARE (the clock Monday 1 June 2026). REVERSE_AND_SUPERSEDE of a YEAR_END year, on the
/// clock Monday 11 January 2027 (the year's 31 December 2026 boundary has passed, so the re-settlement is due), with the
/// settlement go-live date configured. REVERSE_AND_SUPERSEDE of a TERMINATION year (the employee left on Friday
/// 15 May 2026), on the same clock. The re-settlement of a YEAR_END year values the counted <c>used</c> (so it sees the new
/// figure only if the reversal re-derived first); a TERMINATION one sums the rows.</para>
///
/// <para><b>Colours under the mutations</b> (the full table is in the task report): M-11 (the reversal re-derives but leaves
/// pending) turns red <see cref="BareReversal_UsedEqualsWouldBe_PendingZero"/> (also red under M-10, which stops pending going down, so NOT M-11's unique red) and
/// <see cref="BareReversal_AfterGiveBacks_NegativePendingIsReleasedToZero"/> (M-11's unique red: pending is negative there, which M-10 prevents),
/// <see cref="ReverseAndSupersede_PendingZero"/>, and the event facts that assert pending; M-40 (the re-derivation runs in
/// bare mode only) turns red <see cref="ReverseAndSupersede_SuccessorUsedEqualsWouldBe"/> (its unique red),
/// <see cref="ReverseAndSupersede_PendingZero"/> and <see cref="TerminationSupersede_BalanceUsedEqualsRowsSum"/>; M-36 turns
/// none of them red (the pending is set by the Skema route).</para>
///
/// <para>Docker-gated: <b>CI-pending</b>. One container per fact.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class SettlementReversalRederivationTests : QuotaUseWriterTestBase
{
    protected override DateOnly? LaterClock => new DateOnly(2027, 1, 11);

    private async Task<decimal> SuccessorUsedAsync(string emp) => await ScalarDecimalAsync(
        "SELECT (snapshot ->> 'used')::numeric FROM vacation_settlements WHERE employee_id = @e AND entitlement_year = 2025 AND sequence = 3",
        ("e", emp));

    /// <summary>
    /// <b>N; red under M-11 and M-10 (not unique; R-5a-48)</b> (the reversal re-derives but leaves pending; under M-40, bare-only, it stays
    /// green). AC-0.7's last fact, AC-0.13. A bare reversal of the YEAR_END year: <c>used</c> becomes 2.0 and pending 0,
    /// both literals; the frozen 1.0 and the pending 1.0 were the premises. <b>Red conditions:</b> M-11 leaves pending at 1.0;
    /// a reversal that does not re-derive leaves <c>used</c> at 1.0.
    /// </summary>
    [Fact]
    public async Task BareReversal_UsedEqualsWouldBe_PendingZero()
    {
        var emp = await SeedSettledWithPendingAsync();

        using var rsp = await ReverseAsync(HrA(), emp, "BARE");

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the bare reversal");
        var balance = await BalanceAsync(emp, Vac, Year);
        Assert.Multiple(
            () => Assert.Equal(2.0m, balance.Used),
            () => Assert.Equal(0m, balance.Pending));
    }

    /// <summary>
    /// <b>N; mutation M-11's UNIQUE red</b> (R-5a-48: M-10, "pending can only rise", reddens every other fact M-11 reddens;
    /// this one is green under M-10). A GIVE-BACK fixture, pending NEGATIVE before the reversal. An HK employee books 7.4 h
    /// on Monday 2 March 2026 (1.0, <c>used</c> 1.0), the year is settled YEAR_END by SQL, and one Skema save clears that
    /// registration (a clear is never refused): the rows' sum is 0, so pending = 0 - frozen 1.0 = <b>-1.0</b>. (No second
    /// booking: pending is 0 before the clear, so under M-10, <c>GREATEST(pending, rows - used)</c>, it stays 0 and never
    /// goes negative.) A bare reversal then re-derives and the fact asserts <b>pending = 0</b> only: the rows' sum 0 is a
    /// premise by SQL. It does NOT assert <c>used</c> or the negative pending before: under M-10 <c>used</c> is wrong for
    /// M-10's own reason, and the negative premise cannot hold there. <b>Red conditions:</b> M-11 leaves pending where the
    /// first pending call set it, -1.0. Green under M-10 (pending is 0 there before and after).
    /// </summary>
    [Fact]
    public async Task BareReversal_AfterGiveBacks_NegativePendingIsReleasedToZero()
    {
        var emp = await SeedEmployeeAsync("HK", employmentStart: new DateOnly(2024, 1, 1));
        var client = EmployeeClient(emp, "HK");
        await SaveOkAsync(emp, Save(absences: new[] { (Mon2Mar, Vac, 7.4m) }, year: 2026, month: 3), "the open-year booking", client);
        await ExecAsync(
            """
            INSERT INTO vacation_settlements (employee_id, entitlement_type, entitlement_year, sequence,
                                              settlement_state, trigger, snapshot)
            VALUES (@e, 'VACATION', 2025, 1, 'SETTLED', 'YEAR_END',
                    jsonb_build_object('settlementBoundaryDate', '2026-12-31', 'resetMonth', 9))
            """, ("e", emp));
        await SaveOkAsync(emp, Save(clearAbsences: new[] { (Mon2Mar, Vac) }, year: 2026, month: 3), "the give-back", client);
        Assert.Equal(0m, await VacationRowsSum2025Async(emp)); // premise: the rows' sum is 0, frozen used 1.0

        using var rsp = await ReverseAsync(HrA(), emp, "BARE");

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the bare reversal");
        Assert.Equal(0m, (await BalanceAsync(emp, Vac, Year)).Pending);
    }

    /// <summary>
    /// <b>N; mutation M-40's UNIQUE red.</b> AC-0.13: a reverse-and-supersede of the YEAR_END year (no end-date correction)
    /// re-derives BEFORE <c>ResettleSupersedingAsync</c>, which therefore sees the new <c>used</c>: the successor (sequence
    /// 3)'s snapshot records <c>used</c> = <b>2.0</b>, the would-be figure (a YEAR_END settlement values the counted
    /// <c>used</c>, never the rows). This asserts the successor's <c>used</c> ONLY. <b>Red conditions:</b> M-40 skips the
    /// re-derivation in supersede mode, so the successor is valued on the frozen 1.0; M-11 leaves it green (it re-derives).
    /// </summary>
    [Fact]
    public async Task ReverseAndSupersede_SuccessorUsedEqualsWouldBe()
    {
        var emp = await SeedSettledWithPendingAsync();

        using var rsp = await ReverseAsync(HrB(), emp, "REVERSE_AND_SUPERSEDE");

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the reverse-and-supersede");
        Assert.Equal(2.0m, await SuccessorUsedAsync(emp));
    }

    /// <summary>
    /// <b>N; red under BOTH M-11 and M-40.</b> AC-0.13: after the reverse-and-supersede, pending is 0 (asserted alone, so
    /// the figure it fails on is the pending one). <b>Red conditions:</b> M-11 leaves 1.0; M-40 never re-derives in
    /// supersede mode, so the pending of the Skema save (1.0) stands.
    /// </summary>
    [Fact]
    public async Task ReverseAndSupersede_PendingZero()
    {
        var emp = await SeedSettledWithPendingAsync();

        using var rsp = await ReverseAsync(HrB(), emp, "REVERSE_AND_SUPERSEDE");

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the reverse-and-supersede");
        Assert.Equal(0m, (await BalanceAsync(emp, Vac, Year)).Pending);
    }

    /// <summary>
    /// <b>N; red under M-40, GREEN under M-11</b> (kind N: not M-40's unique red). AC-0.13: after a TERMINATION supersede
    /// (the employee left Friday 15 May 2026), the balance's <c>used</c> equals the sum of the year's rows: the literal
    /// <b>2.0</b>, and the same by SQL (<c>VacationRowsSum2025Async</c>). The pending of the Skema save (1.0) is NOT asserted
    /// here (M-11 leaves it, and this fact must stay green under M-11). The successor's own sum (sequence 3's snapshot
    /// <c>used</c> = 2.0; a TERMINATION settlement sums the rows) is kind R: it holds with or without the re-derivation,
    /// because the rows were already true. <b>Red conditions:</b> M-40 leaves <c>used</c> at the frozen 1.0.
    /// </summary>
    [Fact]
    public async Task TerminationSupersede_BalanceUsedEqualsRowsSum()
    {
        var emp = await SeedSettledWithPendingAsync("TERMINATION");

        using var rsp = await ReverseAsync(HrB(), emp, "REVERSE_AND_SUPERSEDE");

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the termination supersede");
        var rowsSum = await VacationRowsSum2025Async(emp);
        var balance = await BalanceAsync(emp, Vac, Year);
        Assert.Multiple(
            () => Assert.Equal(2.0m, balance.Used),
            () => Assert.Equal(rowsSum, balance.Used));
        // R: the successor sums the rows.
        Assert.Equal(2.0m, await SuccessorUsedAsync(emp));
    }

    private async Task AssertReversalEventAsync(string emp, int revaluedBefore)
    {
        var events = await RevaluedAsync(emp, Vac, Year);
        Assert.Equal(revaluedBefore + 1, events.Count);
        var p = events[^1].Payload;
        Assert.Multiple(
            () => Assert.Equal("SETTLEMENT_REVERSAL", p.GetProperty("triggerKind").GetString()),
            () => Assert.Equal(1.0m, p.GetProperty("usedDelta").GetDecimal()),          // used after 2.0 - before 1.0
            () => Assert.Equal(-1.0m, p.GetProperty("withheldUsedDelta").GetDecimal()), // = -pending, the release
            () => Assert.Equal(0m, p.GetProperty("pendingUsedDeltaAfter").GetDecimal()));
    }

    /// <summary>
    /// <b>N.</b> The reversal's event, BARE mode (R-D2; the task's declared deviation 2): exactly one new
    /// <c>EntitlementBalanceRevalued</c> with trigger <c>SETTLEMENT_REVERSAL</c>, <c>usedDelta</c> = used after - before =
    /// 2.0 - 1.0 = 1.0, <c>withheldUsedDelta</c> = -pending = -1.0 and <c>pendingUsedDeltaAfter</c> 0. <b>Red conditions:</b>
    /// a reversal that emits no event, another kind, or a withheld figure that is not the release (M-11 leaves pending after
    /// at 1.0).
    /// </summary>
    [Fact]
    public async Task BareReversal_EmitsRevaluedWithUsedDeltaWithheldReleaseAndPendingZero()
    {
        var emp = await SeedSettledWithPendingAsync();
        var before = await RevaluedCountAsync(emp);

        using var rsp = await ReverseAsync(HrA(), emp, "BARE");

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the bare reversal");
        await AssertReversalEventAsync(emp, before);
    }

    /// <summary>
    /// <b>N.</b> The same event in REVERSE_AND_SUPERSEDE mode of a YEAR_END year (shared pay-inputs take, no end-date
    /// correction). <b>Red conditions:</b> M-40 emits no event in this mode.
    /// </summary>
    [Fact]
    public async Task ReverseAndSupersede_EmitsRevaluedWithUsedDeltaWithheldReleaseAndPendingZero()
    {
        var emp = await SeedSettledWithPendingAsync();
        var before = await RevaluedCountAsync(emp);

        using var rsp = await ReverseAsync(HrB(), emp, "REVERSE_AND_SUPERSEDE");

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the reverse-and-supersede");
        await AssertReversalEventAsync(emp, before);
    }

    /// <summary>
    /// <b>N.</b> The same event in a TERMINATION supersede. <b>Red conditions:</b> M-40 emits no event in this mode.
    /// </summary>
    [Fact]
    public async Task TerminationSupersede_EmitsRevaluedWithUsedDeltaWithheldReleaseAndPendingZero()
    {
        var emp = await SeedSettledWithPendingAsync("TERMINATION");
        var before = await RevaluedCountAsync(emp);

        using var rsp = await ReverseAsync(HrB(), emp, "REVERSE_AND_SUPERSEDE");

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the termination supersede");
        await AssertReversalEventAsync(emp, before);
    }
}
