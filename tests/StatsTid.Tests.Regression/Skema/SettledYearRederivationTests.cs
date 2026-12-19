using System.Net;
using System.Text.Json;
using Xunit;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S150 TASK-15004-T (AC-0.6, AC-0.12 (1) and (2); r3.1 REF:152, REF:278; owner Q3 = A, R2, R3; mutations M-11, M-36) -
/// the settled holiday year, end to end, under the dated writers.
///
/// <para><b>Plain language.</b> When a holiday year has been settled, the year's counted total (<c>used</c>) stays frozen,
/// but the stored days of each booking must still tell the truth about their day. So when a configuration write changes
/// what a past day is worth, the booking rows are rewritten, <c>used</c> is left alone, and the difference since the
/// freeze is kept in a separate "pending" figure, always set absolutely to (the rows' sum - the frozen <c>used</c>), never
/// added up from steps. HR's worklist is told. When HR later reverses the settlement, the reversal recounts the year first,
/// so <c>used</c> becomes the true sum and pending goes back to zero before the year is settled again.</para>
///
/// <para><b>Fixture and numbers</b> (worked from ADR-032 D1, ADR-043 D2, owner Q3 = A; never from a run). An employee on
/// the seeded AC agreement books 3.7 h on Wednesday 10 June 2026 at the 37 h norm (7.40 h): the row counts
/// 3.7 / 7.40 = <b>0.5000</b> and <c>used</c> is 0.5000; the year 2025 is then settled <c>YEAR_END</c> by SQL, so frozen
/// <c>used</c> = 0.5000. A 35 h norm from Monday 1 June 2026 (7.00 h) makes the row 3.7 / 7.00 = <b>0.5286</b>, so pending
/// = 0.5286 - 0.5000 = <b>0.0286</b>; a 36 h norm (7.20 h) makes it 3.7 / 7.20 = <b>0.5139</b>, pending <b>0.0139</b>.
/// 1 June 2026 is a Monday.</para>
///
/// <para>Docker-gated: <b>CI-pending</b>. One container per fact.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class SettledYearRederivationTests : QuotaUseWriterTestBase
{
    protected override DateOnly? LaterClock => new DateOnly(2027, 1, 11); // a Monday after the 2025 year's 31 Dec 2026 boundary

    /// <summary>A booked AC employee whose year 2025 is then settled YEAR_END by SQL (frozen used 0.5000).</summary>
    private async Task<string> SeedSettledBookedAsync()
    {
        var emp = await SeedBookedAsync();
        await ExecAsync(
            """
            INSERT INTO vacation_settlements (employee_id, entitlement_type, entitlement_year, sequence,
                                              settlement_state, trigger, snapshot)
            VALUES (@e, 'VACATION', 2025, 1, 'SETTLED', 'YEAR_END',
                    jsonb_build_object('settlementBoundaryDate', '2026-12-31', 'resetMonth', 9))
            """, ("e", emp));
        return emp;
    }

    /// <summary>
    /// <b>N (kind F for the publish half; mutations M-11, M-40 for the reversal half).</b> AC-0.6, REF:278 as amended by
    /// owner Q3 = A. A BACKDATED publish into the settled year: (AC, OK26) at 35 h dated Monday 1 June 2026, published on the
    /// clock Monday 11 January 2027. It rewrites the row (0.5286), withholds the counted use (frozen <c>used</c> 0.5000),
    /// sets pending to 0.5286 - 0.5000 = 0.0286, emits ONE <c>EntitlementBalanceRevalued</c> (<c>usedDelta</c> 0, withheld
    /// 0.0286, pending after 0.0286, trigger <c>CONFIG_PUBLISHED</c>) and REPORTS it on the (VACATION, 2025) SETTLED_YEAR
    /// worklist row (two <c>CONFIG_PUBLISHED</c> triggers of the publish; the figure-bearing one has stored use 0.5000, would-be use 0.5286). HR's reverse-and-supersede
    /// (no end-date correction; boundary 31 December 2026 passed on this clock) then re-derives the year before re-settling:
    /// <c>used</c> becomes 0.5286, pending 0, one <c>EntitlementBalanceRevalued</c> with trigger <c>SETTLEMENT_REVERSAL</c>
    /// (<c>usedDelta</c> 0.0286, withheld -0.0286, pending after 0), and the successor (sequence 3) was valued on the new
    /// <c>used</c>: its snapshot's <c>used</c> is 0.5286. <b>Red conditions:</b> pre-S150 the publish never re-derives
    /// (the row stays 0.5000, no event, no worklist trigger of the publish); a reversal that does not re-derive (M-11 leaves
    /// pending, M-40 skips supersede mode) fails the second half.
    /// </summary>
    [Fact]
    public async Task BackdatedPublish_SkippedReported_ReversalRederives()
    {
        var emp = await SeedSettledBookedAsync();
        var admin = AdminB();
        var before = await RevaluedCountAsync(emp);

        var publishedConfigId = await PublishWeeklyNormAsync(admin, "AC", 35m, "2026-06-01");

        // The publish: rows true, `used` frozen, pending set, one event, reported.
        Assert.Equal(0.5286m, (await CurrentVacationAsync(emp)).Feriedage);
        var afterPublish = await BalanceAsync(emp, Vac, Year);
        Assert.Multiple(
            () => Assert.Equal(0.5000m, afterPublish.Used),
            () => Assert.Equal(0.0286m, afterPublish.Pending));
        var events = await RevaluedAsync(emp, Vac, Year);
        Assert.Equal(before + 1, events.Count);
        var published = events[^1].Payload;
        var trigger = await SettledWorklistTriggerAsync(emp, await PublishEventIdAsync(publishedConfigId));
        Assert.Multiple(
            () => Assert.Equal("CONFIG_PUBLISHED", published.GetProperty("triggerKind").GetString()),
            () => Assert.Equal(0m, published.GetProperty("usedDelta").GetDecimal()),
            () => Assert.Equal(0.0286m, published.GetProperty("withheldUsedDelta").GetDecimal()),
            () => Assert.Equal(0.0286m, published.GetProperty("pendingUsedDeltaAfter").GetDecimal()),
            () => Assert.Equal("CONFIG_PUBLISHED", trigger.GetProperty("kind").GetString()),
            () => Assert.Equal(0.5000m, trigger.GetProperty("storedUse").GetDecimal()),
            () => Assert.Equal(0.5286m, trigger.GetProperty("wouldBeUse").GetDecimal()));

        // HR's reversal: re-derives before it re-settles.
        using var rsp = await ReverseAsync(HrB(), emp, "REVERSE_AND_SUPERSEDE");
        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the reverse-and-supersede");
        var afterReversal = await BalanceAsync(emp, Vac, Year);
        var reversal = (await RevaluedAsync(emp, Vac, Year))[^1].Payload;
        var successorUsed = await ScalarDecimalAsync(
            "SELECT (snapshot ->> 'used')::numeric FROM vacation_settlements WHERE employee_id = @e AND entitlement_year = 2025 AND sequence = 3",
            ("e", emp));
        Assert.Multiple(
            () => Assert.Equal(0.5286m, afterReversal.Used),
            () => Assert.Equal(0m, afterReversal.Pending),
            () => Assert.Equal("SETTLEMENT_REVERSAL", reversal.GetProperty("triggerKind").GetString()),
            () => Assert.Equal(0.0286m, reversal.GetProperty("usedDelta").GetDecimal()),
            () => Assert.Equal(-0.0286m, reversal.GetProperty("withheldUsedDelta").GetDecimal()),
            () => Assert.Equal(0m, reversal.GetProperty("pendingUsedDeltaAfter").GetDecimal()),
            () => Assert.Equal(0.5286m, successorUsed));
    }

    /// <summary>
    /// <b>N; mutation M-36</b> (a dated writer leaves the rows unrewritten in a settled year: the helper's settled branch
    /// skips the replacements, as at HEAD). AC-0.12 (1), R2's fact 1, DRIVEN BY TWO LOCAL-PROFILE WRITES, never the publish,
    /// so M-13 cannot produce it. STY01's local profile for (AC, OK26) is written twice, both dated Monday 1 June 2026 (the
    /// clock). A: 35 h (<c>If-None-Match: *</c>): after A the row is 0.5286 and pending +0.0286 (frozen <c>used</c> 0.5000).
    /// B: the same-day edit back to 37 h (<c>If-Match "1"</c>): after B the row is back at 3.7 / 7.40 = 0.5000 and pending 0.
    /// Pending is set absolutely, so B's withheld figure is -0.0286 and the pending after it 0. <c>used</c> is 0.5000 at every
    /// step. <b>Red conditions:</b> M-36 leaves the rows at 0.5000 after A (the first row assertion fails); a pending that
    /// accumulated instead of being set would not return to 0 after B.
    /// </summary>
    [Fact]
    public async Task SettledYearLocalProfileAThenB_RowsAndPendingAtEachStep()
    {
        var emp = await SeedSettledBookedAsync();
        var admin = Admin();

        using (var a = await PutLocalProfileAsync(admin, "STY01", "AC", "2026-06-01", 35m, ifMatchVersion: null))
            await AssertStatusAsync(a, HttpStatusCode.OK, "local profile A (35 h)");
        var afterA = await BalanceAsync(emp, Vac, Year);
        var rowAfterA = (await CurrentVacationAsync(emp)).Feriedage;
        Assert.Multiple(
            () => Assert.Equal(0.5286m, rowAfterA),
            () => Assert.Equal(0.5000m, afterA.Used),
            () => Assert.Equal(0.0286m, afterA.Pending));

        using (var b = await PutLocalProfileAsync(admin, "STY01", "AC", "2026-06-01", 37m, ifMatchVersion: 1))
            await AssertStatusAsync(b, HttpStatusCode.OK, "local profile B (37 h)");
        var afterB = await BalanceAsync(emp, Vac, Year);
        var steps = await RevaluedAsync(emp, Vac, Year);
        var rowAfterB = (await CurrentVacationAsync(emp)).Feriedage;
        Assert.Multiple(
            () => Assert.Equal(0.5000m, rowAfterB),
            () => Assert.Equal(0.5000m, afterB.Used),
            () => Assert.Equal(0m, afterB.Pending),
            () => Assert.Equal(2, steps.Count(e => e.Payload.GetProperty("triggerKind").GetString() == "CONFIG_PUBLISHED")),
            () => Assert.Equal(-0.0286m, steps[^1].Payload.GetProperty("withheldUsedDelta").GetDecimal()),
            () => Assert.Equal(0m, steps[^1].Payload.GetProperty("pendingUsedDeltaAfter").GetDecimal()));
    }

    /// <summary>
    /// <b>N.</b> AC-0.12 (2), R2's fact 2. Two DIFFERENT publishes into the settled year, on the clock Monday 11 January 2027:
    /// (AC, OK26) at 35 h dated Monday 1 June 2026, then at 36 h dated Monday 8 June 2026. After the first the row is 0.5286
    /// and pending 0.0286. After the second the row is 3.7 / 7.20 = 0.5139 and pending is <b>0.0139</b>: the SECOND
    /// difference only (0.5139 - frozen 0.5000), not 0.0286 + 0.0139 = 0.0425. The second event's withheld figure is the
    /// pending change 0.0139 - 0.0286 = <b>-0.0147</b> and its pending after 0.0139; <c>used</c> stays 0.5000.
    /// <b>Red conditions:</b> a pending that accumulates each skipped difference reads 0.0425 after the second publish.
    /// </summary>
    [Fact]
    public async Task SettledYearTwoDifferentPublishes_PendingEqualsSecondDifferenceOnly()
    {
        var emp = await SeedSettledBookedAsync();
        var admin = AdminB();

        await PublishWeeklyNormAsync(admin, "AC", 35m, "2026-06-01");
        var afterFirst = await BalanceAsync(emp, Vac, Year);
        Assert.Equal(0.0286m, afterFirst.Pending); // premise: the first difference
        await PublishWeeklyNormAsync(admin, "AC", 36m, "2026-06-08");

        Assert.Equal(0.5139m, (await CurrentVacationAsync(emp)).Feriedage);
        var afterSecond = await BalanceAsync(emp, Vac, Year);
        var second = (await RevaluedAsync(emp, Vac, Year))[^1].Payload;
        Assert.Multiple(
            () => Assert.Equal(0.5000m, afterSecond.Used),
            () => Assert.Equal(0.0139m, afterSecond.Pending),
            () => Assert.Equal(-0.0147m, second.GetProperty("withheldUsedDelta").GetDecimal()),
            () => Assert.Equal(0.0139m, second.GetProperty("pendingUsedDeltaAfter").GetDecimal()));
    }
}
