namespace StatsTid.SharedKernel.Models;

/// <summary>
/// One institution's customary day as the precedence function reads it (ADR-043 D9): a SharedKernel shape
/// of a <c>customary_days</c> row, because the Infrastructure row type is out of SharedKernel's reach. The day
/// is either recurring (<see cref="RecurringMonth"/> + <see cref="RecurringDay"/>) or a <see cref="SingleDate"/>.
/// <see cref="ValidTo"/> is end-exclusive (ADR-018 D8). <see cref="IsVoided"/> is a row whose status is
/// <c>VOIDED</c> (a custom cancelled before it started).
/// </summary>
public sealed record CustomaryDay(
    string? AgreementCode,
    DateOnly? SingleDate,
    int? RecurringMonth,
    int? RecurringDay,
    string Kind,
    string Part,
    TimeOnly? PartFromTime,
    decimal? PartHours,
    string? PaidMode,
    DateOnly ValidFrom,
    DateOnly? ValidTo,
    bool IsVoided);

/// <summary>
/// Which customary day counts on one day for one employee's agreement (ADR-043 D9, S150 P-12). Pure and
/// deterministic.
/// </summary>
public static class CustomaryDayPrecedence
{
    /// <summary>
    /// The one custom that counts on <paramref name="day"/> for <paramref name="agreementCode"/>, or null when none
    /// applies. A candidate applies when it is not voided, is in force on the day
    /// (<c>ValidFrom &lt;= day &lt; ValidTo</c>), is scoped to the agreement or to "all" (a null scope), and its
    /// date form matches the day. Among those, an agreement-scoped custom beats an "all" custom, and then a single
    /// date beats a recurring one. The overlap key (organisation, agreement scope and day form;
    /// <c>CustomaryDayRepository.FindOverlapAsync</c>) allows one row per scope and form in force at a time, so for
    /// one organisation at most four candidates apply and the order leaves no tie; given a tie anyway, the first
    /// in the input order wins.
    /// </summary>
    public static CustomaryDay? Select(IEnumerable<CustomaryDay> candidates, string agreementCode, DateOnly day)
    {
        CustomaryDay? best = null;
        var bestRank = int.MaxValue;
        foreach (var c in candidates)
        {
            if (c.IsVoided || c.ValidFrom > day || (c.ValidTo is { } to && to <= day))
                continue;
            if (c.AgreementCode is not null && c.AgreementCode != agreementCode)
                continue;
            var isSingle = c.SingleDate is not null;
            var matches = isSingle
                ? c.SingleDate == day
                : c.RecurringMonth == day.Month && c.RecurringDay == day.Day;
            if (!matches)
                continue;
            var rank = (c.AgreementCode is null ? 2 : 0) + (isSingle ? 0 : 1);
            if (rank < bestRank)
            {
                best = c;
                bestRank = rank;
            }
        }
        return best;
    }
}
