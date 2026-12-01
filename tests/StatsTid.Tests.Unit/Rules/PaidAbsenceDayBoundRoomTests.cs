using StatsTid.Backend.Api;
using StatsTid.SharedKernel.Calendar;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S150 TASK-15003-T (R-5a-24, R-5a-26) — a day the Skema day bound accepts gives every paid row its stored hours.
///
/// <para><b>Plain language.</b> The Skema save refuses a day whose paid absence does not fit beside the work: the room is the
/// day's planned hours less the hours worked. The day allocation, which pay and the vacation counter share, takes the same room
/// but rounds the worked hours to 2 decimals first. Work typed as 3.706 h is 3.71 h to the allocation. If the bound judged 3.706 raw,
/// it would accept a vacation of 3.694 h that the allocation then clips to 3.69 h. So the bound must use the same rounded room, and
/// then (the property here) whenever paid hours fit the bound's room, the allocation gives each row all its stored hours. The
/// cases are worked by hand on a 7.4 h day; the bound's room is the spec's formula, <c>max(0, planned - round(worked, 2))</c>
/// with the send gate's <see cref="AllocationBalance.Round"/> (half to even).</para>
///
/// <para>Kind R for the allocation (the property holds by construction); the Docker facts of the same ruling carry the mutation
/// <c>15003-T/L-3</c> (the rounding removed from the bound), which this Unit fact does not see.</para>
/// </summary>
public class PaidAbsenceDayBoundRoomTests
{
    // planned, worked (3 decimals), paid vacation hours, fits the bound's room?
    [Theory]
    [InlineData(7.4, 3.706, 3.69, true)]   // room 7.4 - 3.71 = 3.69
    [InlineData(7.4, 3.706, 3.694, false)] // 3.694 > 3.69: the raw room 3.694 would accept it, the allocation clips it to 3.69
    [InlineData(7.4, 3.704, 3.70, true)]   // 3.704 rounds to 3.70, room 3.70
    [InlineData(7.4, 3.704, 3.701, false)]
    [InlineData(7.4, 0.015, 7.38, true)]   // 0.015 rounds half to even to 0.02, room 7.38
    [InlineData(7.4, 0.015, 7.381, false)]
    [InlineData(7.4, 0.0049, 7.4, true)]   // 0.0049 rounds to 0.00, room 7.4
    [InlineData(7.4, 0.025, 7.38, true)]   // 0.025 rounds half to even to 0.02, room 7.38 (half away from zero would give 0.03, room 7.37)
    [InlineData(7.4, 0.025, 7.381, false)]
    [InlineData(7.0, 0, 7.0, true)]
    [InlineData(7.4, 7.4, 0.001, false)]   // no room left
    public void WhenPaidHoursFitTheBoundsRoom_TheAllocationGivesStoredHours(double planned, double worked, double paid, bool fits)
    {
        var p = (decimal)planned;
        var w = (decimal)worked;
        var h = (decimal)paid;

        var boundFits = h <= Math.Max(0m, p - AllocationBalance.Round(w));
        var allocated = DayAllocation.Allocate(p, w, 0m, [new DayAllocationRow("VACATION", h)]).Allocated[0];

        Assert.Equal(fits, boundFits);
        if (boundFits)
            Assert.Equal(h, allocated);
        else
            Assert.True(allocated < h, $"a day the bound refuses must clip the row; allocated {allocated} of {h}");
    }
}
