using StatsTid.Backend.Api.Validation;

namespace StatsTid.Tests.Unit.Validation;

/// <summary>
/// SEC-033 — range validation for the position-override write surfaces. The override's one field, the weekly
/// norm, is NULLABLE; null means "don't override" and is skipped, never rejected. The bound is a positive value
/// ONLY — deliberately NO upper ceiling on the weekly norm. The endpoint 400 wiring is proven by the Docker-backed
/// <c>SEC033AdminConfigValidationTests</c>.
/// </summary>
public class PositionOverrideValidatorTests
{
    [Fact]
    public void AllNull_IsValid_NothingOverridden()
        => Assert.True(PositionOverrideValidator.ValidateRanges(null).IsValid);

    [Fact]
    public void FullyValidSuppliedValues_IsValid()
        => Assert.True(PositionOverrideValidator.ValidateRanges(37.0m).IsValid);

    // ── WeeklyNormHours (when supplied, > 0) ──
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void NonPositiveWeeklyNormHours_IsRejected(double weekly)
    {
        var (valid, error) = PositionOverrideValidator.ValidateRanges((decimal)weekly);
        Assert.False(valid);
        Assert.Contains("WeeklyNormHours", error);
    }

    [Fact]
    public void NullWeeklyNormHours_IsSkipped()
        => Assert.True(PositionOverrideValidator.ValidateRanges(null).IsValid);
}
