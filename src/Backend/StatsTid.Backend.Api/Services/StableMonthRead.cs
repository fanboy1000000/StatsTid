using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Backend.Api.Services;

/// <summary>How a <see cref="StableMonthRead"/> ended.</summary>
public enum StableMonthOutcome
{
    /// <summary>The content belongs to the stamp beside it.</summary>
    Read,

    /// <summary>The month may not be read as it stands now.</summary>
    NotAllowed,

    /// <summary>The month changed during every try.</summary>
    Changing,
}

/// <summary>The result of a <see cref="StableMonthRead"/>. <paramref name="Content"/> is null unless
/// <paramref name="Outcome"/> is <see cref="StableMonthOutcome.Read"/>.</summary>
public sealed record StableMonthResult<TStamp, TContent>(
    StableMonthOutcome Outcome, TStamp Stamp, TContent? Content);

/// <summary>
/// Reads a month whose content comes from several connections, so that its status, version and hours belong
/// together (QUAL-309). A month's hours change only after a reopen or a reject, and both raise its version: when
/// the stamp is the same before and after the content was read, the content is that month's. The caller reads
/// everything about the employee that it shows inside <c>readContent</c>, so the second stamp is the last read.
/// </summary>
public static class StableMonthRead
{
    private const int Tries = 3;

    /// <summary>One try reads the stamp, asks <paramref name="mayRead"/>, reads the content and reads the stamp
    /// again. On a difference the content is dropped and a new try begins with a stamp of its own.</summary>
    public static async Task<StableMonthResult<TStamp, TContent>> RunAsync<TStamp, TContent>(
        Func<CancellationToken, Task<TStamp>> readStamp,
        Func<TStamp, bool> mayRead,
        Func<TStamp, CancellationToken, Task<TContent>> readContent,
        CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            var before = await readStamp(ct);
            if (!mayRead(before))
                return new(StableMonthOutcome.NotAllowed, before, default);

            var content = await readContent(before, ct);
            var after = await readStamp(ct);
            if (EqualityComparer<TStamp>.Default.Equals(before, after))
                return new(StableMonthOutcome.Read, before, content);
            if (attempt == Tries)
                return new(StableMonthOutcome.Changing, after, default);
        }
    }

    /// <summary>The 409 for <see cref="StableMonthOutcome.Changing"/>. It carries no figure of the month.</summary>
    public static IResult MonthChangingConflict() => Results.Json(new
    {
        error = "month_changing",
        message = "Måneden er ved at blive ændret. Prøv igen.",
    }, statusCode: StatusCodes.Status409Conflict);
}

/// <summary>
/// What decides what a reader may be shown of a month: its approval period and, where the caller shows days of a
/// neighbouring month, that month's too (null when it has none, or was not asked for). Two stamps are equal when
/// every month in them is the same period with the same status and version.
/// </summary>
public sealed record MonthStamp(ApprovalPeriod? Month, ApprovalPeriod? Previous, ApprovalPeriod? Next)
{
    public static async Task<MonthStamp> ReadAsync(
        ApprovalPeriodRepository approvalRepo, string employeeId, DateOnly monthStart,
        bool withPrevious, bool withNext, CancellationToken ct)
    {
        Task<ApprovalPeriod?> PeriodAsync(DateOnly start) => approvalRepo.GetByEmployeeAndPeriodAsync(
            employeeId, start, start.AddMonths(1).AddDays(-1), ct);

        return new MonthStamp(
            await PeriodAsync(monthStart),
            withPrevious ? await PeriodAsync(monthStart.AddMonths(-1)) : null,
            withNext ? await PeriodAsync(monthStart.AddMonths(1)) : null);
    }

    public bool Equals(MonthStamp? other) => other is not null && Key.Equals(other.Key);

    public override int GetHashCode() => Key.GetHashCode();

    private (PeriodKey?, PeriodKey?, PeriodKey?) Key => (KeyOf(Month), KeyOf(Previous), KeyOf(Next));

    private static PeriodKey? KeyOf(ApprovalPeriod? period) =>
        period is null ? null : new PeriodKey(period.PeriodId, period.Status, period.Version);

    private sealed record PeriodKey(Guid PeriodId, string Status, long Version);
}
