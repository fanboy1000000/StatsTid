using StatsTid.SharedKernel.Config;
using StatsTid.SharedKernel.Models;
using StatsTid.Infrastructure;

namespace StatsTid.Tests.Unit;

public class Sprint14PositionOverrideTests
{
    // ========================================================================
    // 1. PositionOverrideConfigs.TryGetOverride — lookup correctness
    // ========================================================================

    /// <summary>
    /// S150 TASK-15072-T (R-D101): replaces <c>TryGetOverride_AC_OK24_DepartmentHead_ReturnsOverride</c> and
    /// <c>TryGetOverride_AC_OK24_Researcher_ReturnsPartialOverride</c> (and Sprint11Tests' DepartmentHead twin). Kind R
    /// (the retirement kept). AC's four compiled overrides set only the 4-week norm period, which retired with pay's
    /// move to the calendar month (ADR-043 D1), so none of the four former keys answers an override. Red conditions:
    /// a compiled override put back for any of the four keys (the lookup would return it, not null).
    /// </summary>
    [Theory]
    [InlineData("OK24", "DEPARTMENT_HEAD")]
    [InlineData("OK26", "DEPARTMENT_HEAD")]
    [InlineData("OK24", "RESEARCHER")]
    [InlineData("OK26", "RESEARCHER")]
    public void TryGetOverride_TheFourFormerAcKeys_ReturnNoOverride(string okVersion, string position)
    {
        Assert.Null(PositionOverrideConfigs.TryGetOverride("AC", okVersion, position));
    }

    [Fact]
    public void TryGetOverride_UnknownPosition_ReturnsNull()
    {
        var result = PositionOverrideConfigs.TryGetOverride("AC", "OK24", "UNKNOWN_POSITION");
        Assert.Null(result);
    }

    // ========================================================================
    // 2. PositionOverrideConfigs.ApplyOverride — merge behavior
    // ========================================================================

    [Fact]
    public void ApplyOverride_EmptyOverride_LeavesEveryFieldUnchanged() // S150 TASK-15041 (RQ-j): renamed; with the cap member gone the fact pins the empty override
    {
        var baseConfig = CentralAgreementConfigs.GetConfig("AC", "OK24");
        var posOverride = new PositionOverrideConfigs.PositionConfigOverride
        {
        };

        var result = PositionOverrideConfigs.ApplyOverride(baseConfig, posOverride);

        // Other fields remain unchanged
        Assert.Equal(baseConfig.AgreementCode, result.AgreementCode);
        Assert.Equal(baseConfig.OkVersion, result.OkVersion);
        Assert.Equal(baseConfig.WeeklyNormHours, result.WeeklyNormHours);
        Assert.Equal(baseConfig.HasOvertime, result.HasOvertime);
        Assert.Equal(baseConfig.HasMerarbejde, result.HasMerarbejde);
    }

    /// <summary>
    /// S150 TASK-15072-T (R-D101): re-pins the fact TASK-15072 deleted (the override's norm-period change)
    /// on the override's one member. Kind R. The base AC / OK24 weekly norm is 37; an override of 32 changes the
    /// merged weekly norm to 32 and nothing else the fact reads. Red conditions: a merge that ignores the override's
    /// weekly norm (merged 37), or one that lets it disturb another member.
    /// </summary>
    [Fact]
    public void ApplyOverride_WithWeeklyNormHours_ChangesTheWeeklyNormOnly()
    {
        var baseConfig = CentralAgreementConfigs.GetConfig("AC", "OK24");
        Assert.Equal(37.0m, baseConfig.WeeklyNormHours); // precondition

        var result = PositionOverrideConfigs.ApplyOverride(
            baseConfig, new PositionOverrideConfigs.PositionConfigOverride { WeeklyNormHours = 32.0m });

        Assert.Equal(32.0m, result.WeeklyNormHours);
        Assert.Equal(baseConfig.AgreementCode, result.AgreementCode);
        Assert.Equal(baseConfig.OkVersion, result.OkVersion);
        Assert.Equal(baseConfig.HasOvertime, result.HasOvertime);
        Assert.Equal(baseConfig.HasMerarbejde, result.HasMerarbejde);
    }

    // ========================================================================
    // 4. CentralAgreementConfigs.GetConfig with position — end-to-end
    // ========================================================================

    /// <summary>The two configs hold the same value on every public member (the retirement of the compiled overrides).</summary>
    private static void AssertEveryMemberEqual(AgreementRuleConfig expected, AgreementRuleConfig actual)
    {
        foreach (var property in typeof(AgreementRuleConfig).GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            Assert.True(
                Equals(property.GetValue(expected), property.GetValue(actual)),
                $"{property.Name}: expected {property.GetValue(expected)}, was {property.GetValue(actual)}.");
    }

    /// <summary>
    /// S150 TASK-15072-T (R-D101): replaces <c>GetConfig_WithPosition_DepartmentHead_AppliesOverride</c> (and Sprint11Tests'
    /// DepartmentHead / Researcher norm-period facts), whose override retired. Kind R (the retirement kept):
    /// resolving the central configuration for a position that used to carry a compiled override now returns the base
    /// configuration, member by member (the weekly norm 37 included). Red conditions: a compiled override put back for
    /// the position (its weekly norm or any member it sets would differ from the base).
    /// </summary>
    [Theory]
    [InlineData("OK24", "DEPARTMENT_HEAD")]
    [InlineData("OK26", "DEPARTMENT_HEAD")]
    [InlineData("OK24", "RESEARCHER")]
    [InlineData("OK26", "RESEARCHER")]
    public void GetConfig_WithAFormerOverridePosition_EqualsTheBaseConfig(string okVersion, string position)
    {
        var baseConfig = CentralAgreementConfigs.GetConfig("AC", okVersion);

        AssertEveryMemberEqual(baseConfig, CentralAgreementConfigs.GetConfig("AC", okVersion, position));
        Assert.Equal(37.0m, baseConfig.WeeklyNormHours);
    }

    /// <summary>
    /// S150 TASK-15072-T (R-D101): <c>GetConfig_WithNullPosition_ReturnsBaseConfig</c> had no assertion left; it now
    /// compares every member. Kind R. Red conditions: a null position that applies any override.
    /// </summary>
    [Fact]
    public void GetConfig_WithNullPosition_ReturnsBaseConfig()
    {
        var config = CentralAgreementConfigs.GetConfig("AC", "OK24", null);
        var baseConfig = CentralAgreementConfigs.GetConfig("AC", "OK24");

        AssertEveryMemberEqual(baseConfig, config);
    }

    // ========================================================================
    // 5. WageTypeMapping model
    // ========================================================================

    [Fact]
    public void WageTypeMapping_FullyPopulated_HasAllFieldsSet()
    {
        var mapping = new WageTypeMapping
        {
            TimeType = "NORMAL_WORK",
            WageType = "1010",
            OkVersion = "OK24",
            AgreementCode = "AC",
            Description = "Normal working hours",
        };

        Assert.Equal("NORMAL_WORK", mapping.TimeType);
        Assert.Equal("1010", mapping.WageType);
        Assert.Equal("OK24", mapping.OkVersion);
        Assert.Equal("AC", mapping.AgreementCode);
        Assert.Equal("Normal working hours", mapping.Description);
    }

    [Fact]
    public void WageTypeMapping_Description_CanBeNull()
    {
        var mapping = new WageTypeMapping
        {
            TimeType = "OVERTIME",
            WageType = "2010",
            OkVersion = "OK24",
            AgreementCode = "HK",
        };

        Assert.Null(mapping.Description);
    }
}
