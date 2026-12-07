using StatsTid.SharedKernel.Models;
using static StatsTid.Tests.Regression.Payroll.FlexRecordingWorld;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S150 / TASK-15043-T (Fable's NOTE 3 on TASK-15013, "a month cut by membership totals the same as the uncut month";
/// r3.1 S1-6: an off-scheme day's pay line is unchanged) - a mid-month change of flex membership cuts the month into two
/// segments, and the month still pays exactly the same lines, per wage type, as the same month uncut.
///
/// <para>
/// <b>In plain language.</b> Leaving the flex scheme changes the person's flex, not their pay. When HR takes someone off
/// the scheme on a Wednesday, payroll works the month out in two parts, and the pay lines of the two parts must add up to
/// what the whole month would have paid. Only the flex figures differ: the off-scheme days' hours leave flex.
/// </para>
///
/// <para>
/// <b>By hand.</b> March 2026 (22 weekdays, no holiday), HK OK24, fraction 1.0, real Rule Engine, no local profile. Two
/// people with the same hours: 7.40 h on every weekday, 3.00 h extra on Monday 2 March and 2.00 h extra on Thursday 19
/// March (167.80 h). Person B is off the scheme from Wednesday 18 March (HR-facts writer); A has no HR facts (on all
/// month). Expected: the export lines' hours and amounts summed per wage type are equal for A and B. The flex figures
/// differ by design: A <c>LEDGER_START</c> 0 to +5.00, no exit; B's on stretch (1-17 March) earns +3.00 and ends in an exit
/// (17 March, <c>LEFT_SCHEME</c>, +3.00), closing 0, stretches <c>2026-03-01..2026-03-17 ON;
/// 2026-03-18..2026-04-01 OFF</c>. Inputs: hours and approvals by SQL. Docker-gated: <b>CI-pending</b>.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class MembershipCutPayLinesTests : IClassFixture<FlexLedgerHostFixture>, IAsyncLifetime
{
    private static readonly DateOnly Feb = new(2026, 2, 1);
    private static readonly DateOnly Mar = new(2026, 3, 1);

    private readonly FlexLedgerHostFixture _fx;
    private FlexRecordingWorld _w = null!;

    public MembershipCutPayLinesTests(FlexLedgerHostFixture fx) => _fx = fx;

    public Task InitializeAsync()
    {
        _w = FlexRecordingWorld.Create(_fx);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _w.DisposeAsync();

    /// <summary>
    /// <b>R (CI).</b> The pay lines of a month cut by membership equal the uncut month's, per wage type (class remarks); the
    /// flex figures differ as derived there (non-vacuity: B's month really was cut and settled in two).
    /// <para><b>Red conditions (R).</b> A payroll or engine that dropped, doubled or re-dated a segment's lines at the cut
    /// (an off-scheme segment paying nothing, or a line counted in both segments) changes a wage type's total. On master
    /// (<c>b9d94383</c>) the fact cannot pass for another reason: a tracked export there is refused by the paired CHECK (the
    /// R-D53 window), so neither month is exported; no figure in the lines depends on membership.</para>
    /// </summary>
    [Fact]
    public async Task MonthCutByMembership_PaysTheSameLinesPerWageType_AsTheUncutMonth()
    {
        var uncut = await _w.NewPersonAsync();
        var cut = await _w.NewPersonAsync();
        await _w.SaveMembershipAsync(cut, new DateOnly(2026, 3, 18), onFlexScheme: false);
        foreach (var p in new[] { uncut, cut })
        {
            await _w.ApproveMonthAsync(p, Feb);
            await _w.ApproveMonthAsync(p, Mar);
            await _w.SeedWeekdaysAsync(p, Mar, new DateOnly(2026, 3, 31), new Dictionary<DateOnly, decimal>
            {
                [new DateOnly(2026, 3, 2)] = 10.40m,
                [new DateOnly(2026, 3, 19)] = 9.40m,
            });
        }

        var a = Ok(await _w.ExportAsync(uncut, Mar), "March, uncut");
        var b = Ok(await _w.ExportAsync(cut, Mar), "March, cut");

        Assert.NotEmpty(a.ExportLines);
        Assert.Equal(Totals(a.ExportLines), Totals(b.ExportLines));
        Assert.Equal(
            new Flex(0m, 5.00m, "LEDGER_START", "NO_CAP_CONFIGURED", 0m, null, null, null, null, null, 0m, "2026-03-01..2026-04-01 ON"),
            Of(a));
        Assert.Equal(
            new Flex(0m, 0m, "LEDGER_START", "NO_CAP_CONFIGURED", 0m, "LEFT_SCHEME", new DateOnly(2026, 3, 17), 3.00m, 0m, null, 0m,
                "2026-03-01..2026-03-17 ON; 2026-03-18..2026-04-01 OFF"),
            Of(b));
    }

    private static (string WageType, decimal Hours, decimal Amount)[] Totals(IEnumerable<PayrollExportLine> lines) =>
        lines.GroupBy(l => l.WageType, StringComparer.Ordinal)
            .Select(g => (g.Key, g.Sum(l => l.Hours), g.Sum(l => l.Amount)))
            .OrderBy(t => t.Key, StringComparer.Ordinal)
            .ToArray();
}
