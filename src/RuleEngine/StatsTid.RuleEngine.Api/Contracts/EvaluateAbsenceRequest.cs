using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;

namespace StatsTid.RuleEngine.Api.Contracts;

public sealed class EvaluateAbsenceRequest
{
    public required EmploymentProfile Profile { get; init; }
    public required List<AbsenceEntry> Absences { get; init; }
    public required DateOnly PeriodStart { get; init; }
    public required DateOnly PeriodEnd { get; init; }

    /// <summary>
    /// The segment's agreement configuration, resolved by the caller for the profile's agreement,
    /// OK version and position (ADR-043 D12); it must name the profile's agreement code and OK
    /// version (A-10). With <see cref="Entries"/> it gives each day its planned hours, so every line
    /// carries the hours the day allocates the absence (QUAL-284). Nullable, never <c>required</c>:
    /// a request with neither member is answered at stored hours (only the Orchestrator's weekly
    /// pipeline sends one, QUAL-262); a request with one of the two is refused by the route with
    /// its fixed sentence, not by the JSON binder.
    /// </summary>
    public AgreementRuleConfig? Config { get; init; }

    /// <summary>
    /// The segment's time entries: a day's worked hours are the sum of its entries. Sent with
    /// <see cref="Config"/>, or not at all; an empty list means no hours were worked.
    /// </summary>
    public List<TimeEntry>? Entries { get; init; }

    /// <summary>
    /// The segment's customary days, as the timeline request carries them
    /// (<see cref="EvaluateTimelineRequest.CustomaryDays"/>): a paid day off given to everyone takes the
    /// day's room first, so an absence on it is paid only what is left, the same hours flex credits.
    /// Read only with <see cref="Config"/> and <see cref="Entries"/>; optional, null or absent reads as
    /// no customary day.
    /// </summary>
    public List<FrozenCustomaryDay>? CustomaryDays { get; init; }
}
