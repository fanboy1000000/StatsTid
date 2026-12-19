using System.Globalization;
using StatsTid.SharedKernel.Segmentation;

namespace StatsTid.Integrations.Payroll.Services;

/// <summary>
/// The flex-membership stretches of a recorded month as readable text, cut from the frozen membership timeline
/// (<see cref="PlanInputs.MembershipTimeline"/>; ADR-043 D2; r3.1 R4, R5, R16).
///
/// <para>
/// <b>Why it exists (plain language).</b> Every ledger record of <c>payroll_export_records</c> stores the flex
/// membership its month was paid on, as text an auditor can read
/// (<c>flex_membership_stretches</c>, for example <c>2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-19 OFF;
/// 2026-02-20..2026-03-01 ON</c>). A later calculation compares each recorded month's text with today's membership
/// history, so a past month whose membership HR changed is refused by name instead of keeping a balance the owner's
/// rule forbids. That comparison works only if one history has one spelling, so this is the one place the text is
/// made.
/// </para>
///
/// <para>
/// <b>It only cuts.</b> The input is the frozen timeline, whose rows are already the maximal runs of equal resolved
/// membership (a null HR fact is on), built from the HR-facts rows alone by
/// <c>PeriodCalculationService.BuildMembershipTimeline</c>. This type clamps the first run to the window's first day
/// and the last run to its last day, and never merges, splits or re-resolves a run. It never sees an HR-facts row,
/// a timeline piece or an employment date, so a correction of employment dates can never change the text (R4).
/// Cutting maximal runs keeps them maximal.
/// </para>
///
/// <para>
/// <b>The format</b> is the one documented on the column in <c>docker/postgres/init.sql</c> (R-5a-132 item 3; its
/// CHECK enforces the shape): each run <c>&lt;first day&gt;..&lt;last day&gt; ON</c> or <c>OFF</c>, in date order;
/// a single day <c>d..d</c>; dates <c>yyyy-MM-dd</c>, Gregorian, culture-invariant, both ends inclusive; exactly one
/// space before <c>ON</c>/<c>OFF</c>; runs joined by <c>"; "</c>, with no leading or trailing separator or whitespace.
/// A record's window is its month's calendar days plus the day after (R-D17), which is where a calculation's
/// timeline ends.
/// </para>
/// </summary>
public static class FlexMembershipStretches
{
    /// <summary>
    /// The stretches text of <paramref name="timeline"/> cut to the window
    /// <c>[<paramref name="from"/>, <paramref name="to"/>]</c>, both inclusive. Any window inside the timeline may be
    /// cut, so a month's own window and an earlier record's window inside the same timeline are cut alike. Pure.
    /// </summary>
    /// <param name="timeline">The frozen membership timeline: rows in date order, each holding from its
    /// <see cref="FrozenMembershipRow.From"/> to the day before the next row's, the last to
    /// <paramref name="timelineEnd"/>; never empty.</param>
    /// <param name="timelineEnd">The timeline's last day (inclusive): the calculated month's last day plus one, the end
    /// of the window it was frozen over (R-D17). The rows do not carry it.</param>
    /// <param name="from">The window's first day.</param>
    /// <param name="to">The window's last day.</param>
    /// <exception cref="ArgumentException">The timeline is empty, the window is inverted, or the window starts before
    /// the timeline's first day or ends after its last day.</exception>
    public static string Cut(
        IReadOnlyList<FrozenMembershipRow> timeline, DateOnly timelineEnd, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        if (timeline.Count == 0)
            throw new ArgumentException("An empty membership timeline has no stretches to cut.", nameof(timeline));
        if (from > to)
            throw new ArgumentException(
                $"The stretches window {Day(from)}..{Day(to)} ends before it starts.", nameof(to));
        if (from < timeline[0].From || to > timelineEnd)
        {
            throw new ArgumentException(
                $"The stretches window {Day(from)}..{Day(to)} lies outside the membership timeline " +
                $"{Day(timeline[0].From)}..{Day(timelineEnd)}; only a window inside the timeline can be cut.",
                nameof(from));
        }

        var runs = new List<string>(timeline.Count);
        for (var i = 0; i < timeline.Count; i++)
        {
            var runEnd = i + 1 < timeline.Count ? timeline[i + 1].From.AddDays(-1) : timelineEnd;
            var cutFrom = timeline[i].From > from ? timeline[i].From : from;
            var cutTo = runEnd < to ? runEnd : to;
            if (cutFrom > cutTo)
                continue;

            runs.Add($"{Day(cutFrom)}..{Day(cutTo)} {(timeline[i].OnFlexScheme ? "ON" : "OFF")}");
        }

        return string.Join("; ", runs);
    }

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
