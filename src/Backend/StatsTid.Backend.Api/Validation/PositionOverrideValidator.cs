namespace StatsTid.Backend.Api.Validation;

/// <summary>
/// SEC-033 server-side range validation for the position-override write surfaces (POST create +
/// PUT update). The bodies' one numeric field, the weekly norm, is NULLABLE, and <c>null</c> means
/// "do not override it" — a fully legitimate state — so ONLY a supplied (non-null) value is
/// checked; a null is never rejected. Returned as a <c>(IsValid, Error)</c> pair the
/// endpoint maps to <b>400 Bad Request</b> on a violation.
///
/// The bound is a positive weekly norm ONLY. There is deliberately NO upper ceiling (owner ruling,
/// SEC-033). Kept pure so it is unit-testable without a database container.
/// </summary>
public static class PositionOverrideValidator
{
    /// <summary>
    /// Validates the nullable weekly norm. Null is skipped (it means "inherit the base config"); a
    /// supplied value is range-checked.
    /// </summary>
    public static (bool IsValid, string? Error) ValidateRanges(decimal? weeklyNormHours)
    {
        // Relational patterns on a nullable only match when the value is non-null → null is skipped.
        if (weeklyNormHours is <= 0)
            return (false, "WeeklyNormHours must be > 0 when supplied");
        return (true, null);
    }
}
