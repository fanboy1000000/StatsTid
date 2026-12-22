using System.Globalization;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Backend.Api.Services;

/// <summary>
/// The Backend's one reading of Skema's clock periods (QUAL-276, QUAL-288; ADR-043 D10). A period is readable when
/// both ends are <c>HH:mm</c>, optionally with <c>:ss</c>, and the end is after the start; anything else, a stray
/// space included, is not. The Skema save, the send and the approval refuse a day that holds an unreadable period.
/// A reader of a day already stored never fails on one: it counts 0 and is logged.
/// </summary>
public static class WorkClock
{
    private static readonly string[] Formats = ["HH:mm", "HH:mm:ss"];

    /// <summary>True when the period is readable; <paramref name="seconds"/> is then its length.</summary>
    public static bool TryReadInterval(string? start, string? end, out int seconds)
    {
        var readable = TryReadInterval(start, end, out TimeOnly from, out TimeOnly to);
        seconds = readable ? (int)(to - from).TotalSeconds : 0;
        return readable;
    }

    /// <summary>The same rule, for a caller that needs the two times themselves.</summary>
    public static bool TryReadInterval(string? start, string? end, out TimeOnly from, out TimeOnly to)
    {
        to = default;
        return TryReadTime(start, out from) && TryReadTime(end, out to) && to > from;
    }

    /// <summary>One day's worked hours: the whole seconds of its readable periods, summed and rounded once to
    /// 2 decimals.</summary>
    public static decimal DayHours(IEnumerable<(string Start, string End)> intervals) =>
        Math.Round(UnroundedDayHours(intervals), 2);

    /// <summary>The same sum before its rounding, for the breakdown's month total, which is reported unrounded.</summary>
    public static decimal UnroundedDayHours(IEnumerable<(string Start, string End)> intervals) =>
        intervals.Sum(i => TryReadInterval(i.Start, i.End, out var seconds) ? (long)seconds : 0L) / 3600m;

    /// <summary><see cref="DayHours"/> of a stored day, its unreadable periods logged.</summary>
    public static decimal StoredDayHours(
        ILoggerFactory loggerFactory, string employeeId, DateOnly date, IReadOnlyList<WorkInterval> intervals)
    {
        LogUnreadable(loggerFactory, employeeId, date, intervals);
        return DayHours(intervals.Select(i => (i.Start, i.End)));
    }

    /// <summary>
    /// Logs a stored day that holds unreadable periods, and returns whether it does. The line names the row (the
    /// employee's id and the date) and how many periods, never the stored text or any hours.
    /// </summary>
    public static bool LogUnreadable(
        ILoggerFactory loggerFactory, string employeeId, DateOnly date, IReadOnlyList<WorkInterval> intervals)
    {
        var unreadable = intervals.Count(i => !TryReadInterval(i.Start, i.End, out _));
        if (unreadable == 0)
            return false;
        loggerFactory.CreateLogger(typeof(WorkClock).FullName!).LogWarning(
            "The stored work time of {EmployeeId} on {Date:yyyy-MM-dd} holds {UnreadableCount} period(s) that cannot be read; they count as 0",
            employeeId, date, unreadable);
        return true;
    }

    private static bool TryReadTime(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value, Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}
