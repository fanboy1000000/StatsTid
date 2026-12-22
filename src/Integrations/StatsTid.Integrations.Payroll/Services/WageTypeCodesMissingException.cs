namespace StatsTid.Integrations.Payroll.Services;

/// <summary>
/// A month refused because at least one of its pay lines has no pay code (QUAL-304; ADR-018 D14). Raised by
/// <see cref="PeriodCalculationService"/> after the rules have run and before anything is written, so neither an export
/// nor a correction leaves a trace: no manifest, event, export record, audit row or idempotency marker. A replay never
/// raises it.
///
/// <para>
/// The host answers 422 <c>{ success:false, error, kind, unmappedLines }</c>. The segment's first day, which is the day
/// the code is looked up on, can be a hire date, so it is in neither the body nor <see cref="Exception.Message"/>
/// (ADR-040 D7). The body holds the gap in the mapping history that day falls in instead, which is also what an
/// administrator needs to fill it.
/// </para>
/// </summary>
public sealed class WageTypeCodesMissingException : Exception
{
    /// <summary>The 422 body's discriminator.</summary>
    public const string KindValue = "payroll-wage-type-unmapped";

    /// <summary>The 422 body's fixed sentence: no date, id or time type; those are in <c>unmappedLines</c>.</summary>
    public const string ErrorSentence =
        "This month cannot be sent to payroll or corrected: at least one kind of hours in it has no pay code. Nothing " +
        "was recorded or exported. A global administrator must add the missing pay codes for the days listed; then try again.";

    public WageTypeCodesMissingException(Guid manifestId, IReadOnlyList<UnmappedPayLine> unmappedLines)
        : base($"The calculation of manifest {manifestId} is refused: {unmappedLines.Count} pay line kind(s) have no pay code.")
    {
        UnmappedLines = unmappedLines;
    }

    /// <summary>Every missing combination once, sorted by time type, position and first uncovered day (none first).</summary>
    public IReadOnlyList<UnmappedPayLine> UnmappedLines { get; }
}

/// <summary>
/// One missing pay code, as the 422 body carries it. <paramref name="Position"/> is the one the lookup used, empty when
/// the person has none. <paramref name="UncoveredFrom"/> is the first day without a code, or <c>null</c> when no code
/// ever existed before the gap; <paramref name="UncoveredTo"/> is the first day covered again, or <c>null</c>.
/// </summary>
public sealed record UnmappedPayLine(
    string TimeType,
    string AgreementCode,
    string OkVersion,
    string Position,
    DateOnly? UncoveredFrom,
    DateOnly? UncoveredTo);
