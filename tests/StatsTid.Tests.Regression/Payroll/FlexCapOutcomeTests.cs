using static StatsTid.Tests.Regression.Payroll.FlexRecordingWorld;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S150 / TASK-15043-T (AC-2.5; r3.1 REF:296, S1-7; ADR-043 D6; R-D46 rulings 2 and 3) - every cap outcome of a month,
/// end to end through the real Rule Engine and onto the record and the export event: forfeiture above the plus cap, "no
/// flex cap configured", the minus-cap breach (recorded, never deducted), the daily credit cap's excess, and the 1:1
/// cash payment only when the institution configured it.
///
/// <para>
/// <b>In plain language.</b> The institution's local profile sets its own flex limits. Above the plus cap the extra hours
/// are forfeited and shown, unless the institution chose to pay them out one to one. With no plus cap nothing is
/// forfeited and the month says so. Below the minus cap the month records how far below it is, for the leader to see,
/// but takes nothing away. A daily credit cap stops more than that many hours a day counting toward flex.
/// </para>
///
/// <para>
/// <b>By hand.</b> June 2026: 22 weekdays (1-5, 8-12, 15-19, 22-26, 29-30), no holiday, norm 22 x 7.40 = 162.80; HK OK26,
/// fraction 1.0; 7.40 h on every weekday unless named; wholly on the scheme, so the stretches are
/// <c>2026-06-01..2026-07-01 ON</c>. Each value is the end-to-end form of TASK-15031-T's engine facts 7, 9 and 10.
/// <list type="bullet">
///   <item><b>Forfeiture:</b> May recorded at +30.00 (opening <c>CHAINED</c> 30.00); 2.00 h extra on 1-5 June, delta
///   +10.00, balance 40.00; plus cap 37: <c>FORFEITED</c>, removed 3.00, closing 37.00. Identity 30 + 10 - 3 - 0 + 0 = 37.
///   No <c>FLEX_PAYOUT</c> line (no 1:1 action).</item>
///   <item><b>No cap:</b> the same month, no plus cap: <c>NO_CAP_CONFIGURED</c>, removed 0, closing 40.00. Identity
///   30 + 10 = 40.</item>
///   <item><b>The minus cap:</b> May recorded at -5.00; 5.40 h instead of 7.40 on 1-5 June, delta -10.00, closing -15.00
///   (never deducted); breach = max(0, 15 - minus cap): minus cap 10 gives 5.00, minus cap 20 gives 0, none gives null
///   (R-D46 ruling 2). No plus cap: <c>NO_CAP_CONFIGURED</c>. Identity -5 - 10 - 0 - 0 + 0 = -15.</item>
///   <item><b>The daily excess:</b> opening 0 (<c>LEDGER_START</c>); daily cap 10.00 and 12.40 h on Monday 8 June: 10.00
///   counts, excess 2.40, delta +2.60, closing 2.60. Identity 0 + 2.60 = 2.60.</item>
///   <item><b>1:1 cash:</b> the forfeiture month with the above-cap action <c>PAY_1_1</c> set through the profile writer:
///   <c>PAID_1_1</c>, removed 3.00, closing 37.00, and ONE <c>FLEX_PAYOUT</c> export line of 3.00 h dated Tuesday 30 June
///   (the cap test's day), mapped to <c>SLS_0610</c> (<c>docker/postgres/init.sql</c>'s flex-payout mappings).</item>
/// </list>
/// </para>
///
/// <para>
/// <b>Inputs.</b> The flex settings through the profile writer (an OK26 HK profile from 1 April 2026), membership through the
/// HR-facts writer where a fact has a change; hours, approvals and the seeded May record by SQL
/// (<see cref="FlexRecordingWorld"/>). Docker-gated: <b>CI-pending</b>.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class FlexCapOutcomeTests : IClassFixture<FlexLedgerHostFixture>, IAsyncLifetime
{
    private static readonly DateOnly Apr = new(2026, 4, 1);
    private static readonly DateOnly May = new(2026, 5, 1);
    private static readonly DateOnly Jun = new(2026, 6, 1);
    private static readonly DateOnly Jun30 = new(2026, 6, 30);
    private const string AllOn = "2026-06-01..2026-07-01 ON";

    private readonly FlexLedgerHostFixture _fx;
    private FlexRecordingWorld _w = null!;

    public FlexCapOutcomeTests(FlexLedgerHostFixture fx) => _fx = fx;

    public Task InitializeAsync()
    {
        _w = FlexRecordingWorld.Create(_fx);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _w.DisposeAsync();

    /// <summary>
    /// <b>F (CI).</b> Forfeiture (class remarks): <c>CHAINED</c> 30.00, <c>FORFEITED</c>, removed 3.00, closing 37.00; no
    /// <c>FLEX_PAYOUT</c> line on the response or the record ("1:1 cash only when configured": not configured here).
    /// <para><b>Red conditions (F).</b> On master payroll records no cap state (null on the record and the event), so the
    /// <c>FORFEITED</c> assertions fail; the tracked export is refused by the paired CHECK besides (the R-D53 window).</para>
    /// </summary>
    [Fact]
    public async Task Forfeiture_Cap37_Removes3_Closes37_NoPayoutLine()
    {
        var (p, result) = await TenAboveFromAsync(opening: 30m, new Dictionary<string, object?> { ["flexPlusCapHours"] = 37m });

        var expected = new Flex(30m, 37.00m, "CHAINED", "FORFEITED", 3.00m, null, null, null, null, null, 0m, AllOn);
        var record = await _w.RequireRecordAsync(p, Jun);
        Assert.Multiple(
            () => Assert.Equal(expected, Of(result)),
            () => Assert.Equal(expected, Of(record)),
            () => Assert.DoesNotContain(result.ExportLines, l => l.SourceTimeType == "FLEX_PAYOUT"),
            () => Assert.DoesNotContain(record.CurrentLines, l => l.SourceTimeType == "FLEX_PAYOUT"));
        AssertMirrors(record, await _w.ExportEventAsync(p, Jun));
    }

    /// <summary>
    /// <b>F (CI).</b> No plus cap (class remarks): <c>CHAINED</c> 30.00, <c>NO_CAP_CONFIGURED</c>, removed 0, closing 40.00.
    /// <para><b>Red conditions (F).</b> On master the record's and the event's cap state are null, failing the
    /// <c>NO_CAP_CONFIGURED</c> assertion.</para>
    /// </summary>
    [Fact]
    public async Task NoPlusCap_NoCapConfigured_Closes40()
    {
        var (p, result) = await TenAboveFromAsync(opening: 30m, settings: null);

        var expected = new Flex(30m, 40.00m, "CHAINED", "NO_CAP_CONFIGURED", 0m, null, null, null, null, null, 0m, AllOn);
        var record = await _w.RequireRecordAsync(p, Jun);
        Assert.Multiple(
            () => Assert.Equal(expected, Of(result)),
            () => Assert.Equal(expected, Of(record)));
        AssertMirrors(record, await _w.ExportEventAsync(p, Jun));
    }

    /// <summary>
    /// <b>F (CI).</b> The minus-cap breach, recorded and never deducted (R-D46 ruling 2): minus cap 10.00, closing -15.00,
    /// breach 5.00, <c>NO_CAP_CONFIGURED</c>.
    /// <para><b>Red conditions (F).</b> On master <c>flex_minus_cap_breach_hours</c> and the event's member are null; a
    /// breach that was deducted would close at -10.00.</para>
    /// </summary>
    [Fact]
    public async Task MinusCap10_BreachFive_RecordedNeverDeducted()
    {
        var (p, result) = await TenBelowAsync(new Dictionary<string, object?> { ["flexMinusCapHours"] = 10m });

        var expected = new Flex(-5m, -15.00m, "CHAINED", "NO_CAP_CONFIGURED", 0m, null, null, null, null, 5.00m, 0m, AllOn);
        var record = await _w.RequireRecordAsync(p, Jun);
        Assert.Multiple(
            () => Assert.Equal(expected, Of(result)),
            () => Assert.Equal(expected, Of(record)));
        AssertMirrors(record, await _w.ExportEventAsync(p, Jun));
    }

    /// <summary>
    /// <b>F (CI).</b> Within the minus cap: minus cap 20.00, closing -15.00, breach <b>0</b> (the test ran with a cap and the
    /// balance was within it; R-D46 ruling 2: 0, not null).
    /// <para><b>Red conditions (F).</b> On master the breach is null, failing the 0.</para>
    /// </summary>
    [Fact]
    public async Task MinusCap20_BreachZero()
    {
        var (p, result) = await TenBelowAsync(new Dictionary<string, object?> { ["flexMinusCapHours"] = 20m });

        var expected = new Flex(-5m, -15.00m, "CHAINED", "NO_CAP_CONFIGURED", 0m, null, null, null, null, 0m, 0m, AllOn);
        var record = await _w.RequireRecordAsync(p, Jun);
        Assert.Multiple(
            () => Assert.Equal(expected, Of(result)),
            () => Assert.Equal(expected, Of(record)));
    }

    /// <summary>
    /// <b>F (CI).</b> No minus cap: closing -15.00, breach <b>null</b> ("not measured", R-D46 ruling 2), cap state
    /// <c>NO_CAP_CONFIGURED</c>.
    /// <para><b>Red conditions (F).</b> On master the record's cap state is null (the breach is null there too, so the cap
    /// state is this fact's discriminating assertion); a breach read as 0 without a cap fails the null.</para>
    /// </summary>
    [Fact]
    public async Task NoMinusCap_BreachNull()
    {
        var (p, result) = await TenBelowAsync(settings: null);

        var expected = new Flex(-5m, -15.00m, "CHAINED", "NO_CAP_CONFIGURED", 0m, null, null, null, null, null, 0m, AllOn);
        var record = await _w.RequireRecordAsync(p, Jun);
        Assert.Multiple(
            () => Assert.Equal(expected, Of(result)),
            () => Assert.Equal(expected, Of(record)));
    }

    /// <summary>
    /// <b>F (CI).</b> The daily credit cap (r3.1 S1-7, the per-day reading): daily cap 10.00, 12.40 h on Monday 8 June:
    /// excess 2.40, delta +2.60, <c>LEDGER_START</c> 0 to 2.60.
    /// <para><b>Red conditions (F).</b> On master <c>flex_daily_cap_excess_hours</c> and the event's member are null (and
    /// the CHECK refuses the record for want of it, the R-D53 window).</para>
    /// </summary>
    [Fact]
    public async Task DailyCreditCap10_Excess2Point40_Delta2Point60()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveProfileAsync(p, "OK26", Apr, new Dictionary<string, object?> { ["flexDailyCreditCapHours"] = 10.00m });
        await _w.ApproveMonthAsync(p, Jun);
        await _w.SeedWeekdaysAsync(p, Jun, Jun30, new Dictionary<DateOnly, decimal> { [new DateOnly(2026, 6, 8)] = 12.40m });

        var result = Ok(await _w.ExportAsync(p, Jun), "June");

        var expected = new Flex(0m, 2.60m, "LEDGER_START", "NO_CAP_CONFIGURED", 0m, null, null, null, null, null, 2.40m, AllOn);
        var record = await _w.RequireRecordAsync(p, Jun);
        Assert.Multiple(
            () => Assert.Equal(expected, Of(result)),
            () => Assert.Equal(expected, Of(record)));
        AssertMirrors(record, await _w.ExportEventAsync(p, Jun));
    }

    /// <summary>
    /// <b>F (CI).</b> 1:1 cash only when configured (R-D46 ruling 3; the adjudication's contract: <c>PAY_1_1</c> set through
    /// the profile writer, not by SQL): the forfeiture month with <c>flexAboveCapAction</c> <c>PAY_1_1</c>: <c>PAID_1_1</c>,
    /// removed 3.00, closing 37.00, and exactly ONE <c>FLEX_PAYOUT</c> line of 3.00 h: the engine's line dated 30 June (the cap
    /// test's day), and the export line, wage type <c>SLS_0610</c>, filed under the segment holding that date (June is one
    /// segment, 1-30 June: an export line carries its segment's period), on the response and on the record's current lines.
    /// (The same month without the action, above, has none.)
    /// <para><b>Red conditions (F).</b> On master the cap state on the record is null; a payroll that dropped the engine's
    /// payout line, or paid the whole balance, fails the line's hours.</para>
    /// </summary>
    [Fact]
    public async Task PayOneToOne_Configured_PaidOneToOne_OneFlexPayoutLine()
    {
        var (p, result) = await TenAboveFromAsync(opening: 30m, new Dictionary<string, object?>
        {
            ["flexPlusCapHours"] = 37m,
            ["flexAboveCapAction"] = "PAY_1_1",
        });

        var expected = new Flex(30m, 37.00m, "CHAINED", "PAID_1_1", 3.00m, null, null, null, null, null, 0m, AllOn);
        var record = await _w.RequireRecordAsync(p, Jun);
        var engineLine = Assert.Single(result.RuleResults.SelectMany(r => r.LineItems), li => li.TimeType == "FLEX_PAYOUT");
        var responseLine = Assert.Single(result.ExportLines, l => l.SourceTimeType == "FLEX_PAYOUT");
        var recordLine = Assert.Single(record.CurrentLines, l => l.SourceTimeType == "FLEX_PAYOUT");
        Assert.Multiple(
            () => Assert.Equal(expected, Of(result)),
            () => Assert.Equal(expected, Of(record)),
            () => Assert.Equal((3.00m, Jun30), (engineLine.Hours, engineLine.Date)),
            () => Assert.Equal(("SLS_0610", 3.00m, Jun, Jun30), (responseLine.WageType, responseLine.Hours, responseLine.PeriodStart, responseLine.PeriodEnd)),
            () => Assert.Equal(("SLS_0610", 3.00m, Jun, Jun30), (recordLine.WageType, recordLine.Hours, recordLine.PeriodStart, recordLine.PeriodEnd)));
        AssertMirrors(record, await _w.ExportEventAsync(p, Jun));
    }

    /// <summary>
    /// <b>F (CI); R-D60 (TASK-15043's report: "each <c>FLEX_PAYOUT</c> line is filed under the segment holding its date, so
    /// several lines are kept").</b> Two paying cap tests in one month: May recorded at +40.00; plus cap 37, <c>PAY_1_1</c>;
    /// HR takes the person off the scheme from Wednesday 10 June and back on from Saturday 20 June (so June is cut into 1-9,
    /// 10-19 and 20-30); 7.40 h on every weekday except 10.00 h extra on Monday 22 to Thursday 25 June. By hand: the first
    /// stretch (1-9 June) carries in 40.00 and earns 0: its cap test pays 3.00 dated 9 June, then the exit
    /// (<c>LEFT_SCHEME</c>, 9 June) forfeits 37.00; the last stretch (20-30 June) starts from 0 and earns +40.00: its
    /// month-end cap test pays 3.00 dated 30 June, closing 37.00. Removed 6.00, forfeited 37.00, deficit 0, last state
    /// <c>PAID_1_1</c>. Identity: 40 + 40 - 6 - 37 + 0 = 37. Expected: TWO <c>FLEX_PAYOUT</c> lines of 3.00 h, the engine's dated 9
    /// June and 30 June, and two export lines, each <c>SLS_0610</c> and filed under the segment holding its date (1-9 June and
    /// 20-30 June: the membership cuts June at the 10th and the 20th), on the response and the record; the exit list (9 June, <c>LEFT_SCHEME</c>, 37.00)
    /// on the result and the event.
    /// <para><b>Red conditions (F).</b> On master the record's cap state and exits are null; a payroll that kept one payout
    /// line per month (or per rule) keeps one line, failing the two-line assertion.</para>
    /// </summary>
    [Fact]
    public async Task PayOneToOne_AtAnExitAndAtMonthEnd_TwoPayoutLines_EachOnItsOwnDay()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveProfileAsync(p, "OK26", Apr, new Dictionary<string, object?>
        {
            ["flexPlusCapHours"] = 37m,
            ["flexAboveCapAction"] = "PAY_1_1",
        });
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 6, 10), onFlexScheme: false);
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 6, 20), onFlexScheme: true);
        await _w.SeedLedgerMonthAsync(p, May, closing: 40m);
        await _w.ApproveMonthAsync(p, Jun);
        await _w.SeedWeekdaysAsync(p, Jun, Jun30, new Dictionary<DateOnly, decimal>
        {
            [new DateOnly(2026, 6, 22)] = 17.40m, [new DateOnly(2026, 6, 23)] = 17.40m,
            [new DateOnly(2026, 6, 24)] = 17.40m, [new DateOnly(2026, 6, 25)] = 17.40m,
        });

        var result = Ok(await _w.ExportAsync(p, Jun), "June");

        var expected = new Flex(
            40m, 37.00m, "CHAINED", "PAID_1_1", 6.00m, "LEFT_SCHEME", new DateOnly(2026, 6, 9), 37.00m, 0m, null, 0m,
            "2026-06-01..2026-06-09 ON; 2026-06-10..2026-06-19 OFF; 2026-06-20..2026-07-01 ON");
        var record = await _w.RequireRecordAsync(p, Jun);
        var evt = await _w.ExportEventAsync(p, Jun);
        static (string, decimal, DateOnly, DateOnly)[] Payouts(IEnumerable<StatsTid.SharedKernel.Models.PayrollExportLine> lines) =>
            lines.Where(l => l.SourceTimeType == "FLEX_PAYOUT").Select(l => (l.WageType, l.Hours, l.PeriodStart, l.PeriodEnd)).OrderBy(l => l.PeriodStart).ToArray();
        var twoLines = new[] { ("SLS_0610", 3.00m, Jun, new DateOnly(2026, 6, 9)), ("SLS_0610", 3.00m, new DateOnly(2026, 6, 20), Jun30) };
        var engineDays = result.RuleResults.SelectMany(r => r.LineItems).Where(li => li.TimeType == "FLEX_PAYOUT")
            .Select(li => (li.Hours, li.Date)).OrderBy(li => li.Date).ToArray();
        Assert.Multiple(
            () => Assert.Equal(expected, Of(result)),
            () => Assert.Equal(expected, Of(record)),
            () => Assert.Equal(new[] { (3.00m, new DateOnly(2026, 6, 9)), (3.00m, Jun30) }, engineDays),
            () => Assert.Equal(twoLines, Payouts(result.ExportLines)),
            () => Assert.Equal(twoLines, Payouts(record.CurrentLines)),
            () => Assert.Equal(new[] { ("2026-06-09", "LEFT_SCHEME", 37.00m) }, Exits(result)),
            () => Assert.Equal(new[] { ("2026-06-09", "LEFT_SCHEME", 37.00m) }, Exits(evt)));
        AssertMirrors(record, evt);
    }

    // ─── fixtures ─────────────────────────────────────────────────────────

    /// <summary>June with May recorded at <paramref name="opening"/> and 2.00 h extra on Monday 1 to Friday 5 June (+10.00).</summary>
    private async Task<(Person P, StatsTid.SharedKernel.Models.PeriodCalculationResult Result)> TenAboveFromAsync(
        decimal opening, IDictionary<string, object?>? settings)
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveProfileAsync(p, "OK26", Apr, settings);
        await _w.SeedLedgerMonthAsync(p, May, closing: opening);
        await _w.ApproveMonthAsync(p, Jun);
        await _w.SeedWeekdaysAsync(p, Jun, Jun30, FirstWeek(9.40m));
        return (p, Ok(await _w.ExportAsync(p, Jun), "June"));
    }

    /// <summary>June with May recorded at -5.00 and 5.40 h instead of 7.40 on Monday 1 to Friday 5 June (-10.00).</summary>
    private async Task<(Person P, StatsTid.SharedKernel.Models.PeriodCalculationResult Result)> TenBelowAsync(
        IDictionary<string, object?>? settings)
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveProfileAsync(p, "OK26", Apr, settings);
        await _w.SeedLedgerMonthAsync(p, May, closing: -5m);
        await _w.ApproveMonthAsync(p, Jun);
        await _w.SeedWeekdaysAsync(p, Jun, Jun30, FirstWeek(5.40m));
        return (p, Ok(await _w.ExportAsync(p, Jun), "June"));
    }

    private static Dictionary<DateOnly, decimal> FirstWeek(decimal hours) =>
        Enumerable.Range(1, 5).ToDictionary(d => new DateOnly(2026, 6, d), _ => hours);
}
