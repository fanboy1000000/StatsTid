namespace StatsTid.Infrastructure;

/// <summary>What a vacation year needs, dated at its start (or at the hire date), before it can be worked out.</summary>
public enum VacationYearInput
{
    Agreement,
    Profile,
    VacationRules,
}

/// <summary>
/// A vacation year cannot be worked out because something it needs is missing. The message names dates and is for
/// the log only (ADR-040 D7); <see cref="Missing"/> is what a caller may show.
/// </summary>
public sealed class VacationYearInputMissingException(VacationYearInput missing, string message)
    : InvalidOperationException(message)
{
    public VacationYearInput Missing { get; } = missing;
}
