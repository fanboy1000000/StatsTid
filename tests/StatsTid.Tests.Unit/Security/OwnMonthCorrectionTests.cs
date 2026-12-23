using StatsTid.SharedKernel.Security;

namespace StatsTid.Tests.Unit.Security;

/// <summary>Who may correct whose month, and the sentence a refused caller gets.</summary>
public class OwnMonthCorrectionTests
{
    [Theory]
    [Trait("S153", "GATE")]
    [InlineData(null, "The caller could not be identified")]
    [InlineData("", "The caller could not be identified")]
    [InlineData("   ", "The caller could not be identified")]
    [InlineData("mette", "An employee cannot correct their own month")]
    [InlineData("anders", null)]
    [InlineData("Mette", null)] // ids are case-sensitive: another person
    public void RefusalReason_ByCaller(string? actorId, string? expected)
        => Assert.Equal(expected, OwnMonthCorrection.RefusalReason(actorId, "mette"));
}
