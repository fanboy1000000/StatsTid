using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Backend.Api.Services;

/// <summary>
/// What a month's page shows and a send must match: the stored hours, absences and clock periods, and the month's
/// status and version. The month read serves <see cref="Token"/> and the send compares it with the token of the rows
/// it reads under the person's lock, so nobody sends a month other than the one they saw (QUAL-338). Equal content
/// gives an equal token, whatever happened in between.
///
/// <para>Left out because the month never shows it, so the page could not name a difference in it: an entry's
/// activity type and its start and end time. Left out because it is worked out and not stored: planned and credited
/// hours, customary days.</para>
/// </summary>
public sealed record MonthContent
{
    // One line per row; the form of each line is fixed, since a page open during a deployment holds the old text's hash.
    private readonly string _text;

    private MonthContent(string text) => _text = text;

    public static MonthContent From(
        IReadOnlyList<TimeEntryProjectionRow> entries, IReadOnlyList<AbsenceProjectionRow> absences,
        IReadOnlyList<WorkTimeProjectionRow> workTime, ApprovalPeriod? period)
    {
        var lines = new List<string>
        {
            "v1",
            period is null ? "P|-|-|0" : FormattableString.Invariant($"P|{period.PeriodId:D}|{period.Status}|{period.Version}"),
        };

        // Ordinal order within a section makes the order the rows were read in irrelevant; equal lines are kept.
        // An hour or absence of 0 is the same as none, as on the page.
        lines.AddRange(entries
            .Where(e => Rounded(e.Hours) != 0m)
            .Select(e => $"E|{Day(e.Date)}|{(e.TaskId is null ? "-" : Text(e.TaskId))}|{Number(e.Hours)}")
            .Order(StringComparer.Ordinal));
        lines.AddRange(absences
            .Where(a => Rounded(a.Hours) != 0m)
            .Select(a => $"A|{Day(a.Date)}|{Text(a.AbsenceType)}|{Number(a.Hours)}|{(a.Feriedage is { } days ? Number(days) : "-")}")
            .Order(StringComparer.Ordinal));
        lines.AddRange(workTime
            .Where(w => w.Intervals.Count > 0)
            .Select(w => $"W|{Day(w.Date)}|{string.Join(';', w.Intervals.Select(Period))}")
            .Order(StringComparer.Ordinal));

        return new MonthContent(string.Concat(lines.Select(line => line + "\n")));
    }

    /// <summary>SHA-256 of the text in UTF-8, as 64 lower-case hex characters.</summary>
    public string Token() => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(_text))).ToLowerInvariant();

    private static string Day(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // Escaped, so that no stored text can hold a separator; "=" keeps an empty text apart from none ("-").
    private static string Text(string value) => "=" + Uri.EscapeDataString(value);

    // The hours columns' own precision and rounding, so 7.4 and 7.4000 are one number.
    private static decimal Rounded(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);

    private static string Number(decimal value) => Rounded(value).ToString("0.0000", CultureInfo.InvariantCulture);

    private static string Period(WorkInterval interval) =>
        WorkClock.TryReadInterval(interval.Start, interval.End, out TimeOnly from, out TimeOnly to)
            ? $"{Time(from)}-{Time(to)}"
            : $"?{Unreadable(interval.Start)}~{Unreadable(interval.End)}";

    // "~" separates the two values here, and EscapeDataString leaves it alone.
    private static string Unreadable(string? value) => Uri.EscapeDataString(value ?? "").Replace("~", "%7E");

    private static string Time(TimeOnly time) => time.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
}
