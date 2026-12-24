using StatsTid.SharedKernel.Calendar;

namespace StatsTid.Tests.Unit;

public class OkVersionResolverTests
{
    [Fact]
    public void DateInOK24Period_ResolvesToOK24()
    {
        var result = OkVersionResolver.ResolveVersion(new DateOnly(2025, 1, 15));
        Assert.Equal("OK24", result);
    }

    [Fact]
    public void DateInOK26Period_ResolvesToOK26()
    {
        var result = OkVersionResolver.ResolveVersion(new DateOnly(2026, 6, 1));
        Assert.Equal("OK26", result);
    }

    [Fact]
    public void BoundaryDate_OK24End_ResolvesToOK24()
    {
        var result = OkVersionResolver.ResolveVersion(new DateOnly(2026, 3, 31));
        Assert.Equal("OK24", result);
    }

    [Fact]
    public void BoundaryDate_OK26Start_ResolvesToOK26()
    {
        var result = OkVersionResolver.ResolveVersion(new DateOnly(2026, 4, 1));
        Assert.Equal("OK26", result);
    }

    [Fact]
    public void PeriodSpanningTransition_ReturnsBothVersions()
    {
        var versions = OkVersionResolver.ResolveVersionsForPeriod(
            new DateOnly(2026, 3, 25), new DateOnly(2026, 4, 7));

        Assert.Equal(2, versions.Count);
        Assert.Equal("OK24", versions[0].Version);
        Assert.Equal(new DateOnly(2026, 3, 25), versions[0].Start);
        Assert.Equal(new DateOnly(2026, 3, 31), versions[0].End);
        Assert.Equal("OK26", versions[1].Version);
        Assert.Equal(new DateOnly(2026, 4, 1), versions[1].Start);
        Assert.Equal(new DateOnly(2026, 4, 7), versions[1].End);
    }

    [Fact]
    public void PeriodFullyWithinOK24_ReturnsSingleVersion()
    {
        var versions = OkVersionResolver.ResolveVersionsForPeriod(
            new DateOnly(2025, 6, 1), new DateOnly(2025, 6, 30));

        Assert.Single(versions);
        Assert.Equal("OK24", versions[0].Version);
    }

    /// <summary>
    /// S156 / TASK-15604 (REF B-19b, plan contract K3): creation refuses an OK version the resolver does
    /// not know. <b>Red conditions</b> (GATE: does not compile before 15604, <c>IsKnown</c> is new). Named
    /// mutation: <c>IsKnown</c> answers true for every text, so the "OK99" and empty rows fail with
    /// <c>Assert.Equal() Failure</c>, expected False, actual True.
    /// </summary>
    [Theory]
    [Trait("S156", "GATE")]
    [InlineData("OK24", true)]
    [InlineData("OK26", true)]
    [InlineData("OK99", false)]
    [InlineData("", false)]
    public void IsKnown_IsTrueOnlyForTheVersionsTheResolverHasPeriodsFor(string okVersion, bool expected)
    {
        Assert.Equal(expected, OkVersionResolver.IsKnown(okVersion));
    }
}
