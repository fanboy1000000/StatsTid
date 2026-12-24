using StatsTid.SharedKernel.Config;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit;

public class Sprint13BalanceTests
{
    // ========================================================================
    // 1. CentralAgreementConfigs — WeeklyNormHours per agreement
    // ========================================================================

    [Theory]
    [InlineData("AC", "OK24", 37.0)]
    [InlineData("HK", "OK24", 37.0)]
    [InlineData("PROSA", "OK24", 37.0)]
    public void CentralConfig_WeeklyNormHours_IsCorrect(string code, string version, decimal expected)
    {
        var config = CentralAgreementConfigs.TryGetConfig(code, version);
        Assert.NotNull(config);
        Assert.Equal(expected, config!.WeeklyNormHours);
    }

    // ========================================================================
    // 2. CentralAgreementConfigs — HasMerarbejde per agreement
    // ========================================================================

    [Theory]
    [InlineData("AC", "OK24", true)]
    [InlineData("HK", "OK24", false)]
    [InlineData("PROSA", "OK24", false)]
    public void CentralConfig_HasMerarbejde_IsCorrect(string code, string version, bool expected)
    {
        var config = CentralAgreementConfigs.TryGetConfig(code, version);
        Assert.NotNull(config);
        Assert.Equal(expected, config!.HasMerarbejde);
    }

    // ========================================================================
    // 3. TryGetConfig returns null for unknown agreement
    // ========================================================================

    [Fact]
    public void CentralConfig_TryGetConfig_ReturnsNull_ForUnknown()
    {
        var config = CentralAgreementConfigs.TryGetConfig("UNKNOWN", "OK24");
        Assert.Null(config);
    }
}
