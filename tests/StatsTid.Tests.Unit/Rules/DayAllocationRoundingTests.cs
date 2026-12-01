using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S150 TASK-15000-T (AC-0.9; the engine lane) - worked hours enter the day's budget rounded to 2
/// decimals, half to even, the send gate's rule (r3.1 P-1 step 1, RQ-c).
///
/// <para>
/// <b>Plain language.</b> The save screen can know a day's work as saved entries (3.33 h) or as clock
/// periods (09:00-12:20, which is 3.3333... h). The engine and the vacation counter must give the day's
/// absences the same hours either way, or the same month would be paid one figure and counted another.
/// Both go to 2 decimals before the budget is struck. Neither value sits on a rounding midpoint
/// (3.3333 and 1.6667 round away from it), so half-even and the browser's half-up cannot disagree. The
/// Backend's twin is TASK-15003-T's.
/// </para>
///
/// <para>
/// <b>Kind N</b> (names <see cref="DayAllocation"/>). Red conditions: M-4 (worked hours not rounded to
/// 2 dp) gives 4.0666... for the interval side, so the equality and the 4.07 assertion fail. Expected
/// values by hand: 7.4 - 3.33 = 4.07; 7.4 - 1.67 = 5.73.
/// </para>
/// </summary>
public class DayAllocationRoundingTests
{
    private static readonly IReadOnlyList<DayAllocationRow> Vacation74 =
        [new DayAllocationRow(AbsenceTypes.Vacation, 7.4m)];

    [Fact]
    public void Entries333_AndInterval_0900To1220_GiveTheSameAllocation_TheTablesRow()
    {
        var row = DayAllocationCaseTableTests.Case("entries-3.33-against-intervals-3.3333");

        var fromEntries = DayAllocation.Allocate(row.Planned, row.WorkedEntries, row.CustomHours, row.Allocation);
        var fromIntervals = DayAllocation.Allocate(row.Planned, row.WorkedIntervalHours, row.CustomHours, row.Allocation);

        Assert.Multiple(
            () => Assert.Equal(3.33m, row.WorkedEntries),
            () => Assert.Equal(4.07m, fromEntries.Allocated[0]),
            () => Assert.Equal(4.07m, fromIntervals.Allocated[0]),
            () => Assert.Equal(fromEntries.Allocated, fromIntervals.Allocated));
    }

    /// <summary>
    /// Kind N (names <see cref="DayAllocation"/>). A row that fits keeps its stored figure's own decimal
    /// scale: 7.4 h stored on a day planned at <c>7.40m</c> (<c>DayNorm</c>'s 2 dp) serializes as
    /// <c>7.4</c>, not <c>7.40</c>, so a clip-free day's pay line reads byte for byte as before the sprint
    /// (the PIN-1 premise). Red conditions: the mutation "drop the scale-keeping
    /// <c>if (share == stored) share = stored;</c>" lets <c>Math.Min(7.4, 7.40)</c> return 7.40.
    /// </summary>
    [Fact]
    public void AFittingRow_KeepsItsStoredScale_7_4_Not_7_40()
    {
        var allocation = DayAllocation.Allocate(7.40m, 0m, 0m, Vacation74);

        Assert.Equal("7.4", System.Text.Json.JsonSerializer.Serialize(allocation.Allocated[0]));
    }

    [Fact]
    public void Entries167_AndInterval_100Minutes_GiveTheSameAllocation()
    {
        var entries = DayAllocation.Allocate(7.4m, 1.67m, 0m, Vacation74);
        var interval = DayAllocation.Allocate(7.4m, 100m / 60m, 0m, Vacation74);

        Assert.Multiple(
            () => Assert.Equal(5.73m, entries.Allocated[0]),
            () => Assert.Equal(5.73m, interval.Allocated[0]));
    }
}
