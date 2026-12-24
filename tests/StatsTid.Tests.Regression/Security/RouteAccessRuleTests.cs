using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Security;

/// <summary>
/// S155 D-1 (contract K5): walks every route of the five real hosts. Docker-gated because the Backend's startup needs a
/// database: CI-verified, never locally green.
/// </summary>
[Trait("Category", "Docker")]
public sealed class RouteAccessRuleTests(LoginDefaultHosts hosts) : IClassFixture<LoginDefaultHosts>
{
    /// <summary>
    /// <para><b>Red conditions</b> (RED): today no open route carries the open mark, so each service answers
    /// "... meant to be open, lacks the open mark" (the Backend twice, for login and /health). Mutations M7 (one
    /// /health loses its mark: the same text) and M8 (a seventh route is marked open: "allows anonymous access and is
    /// not one of the six").</para>
    /// </summary>
    [Theory]
    [InlineData("backend")]
    [InlineData("rule-engine")]
    [InlineData("payroll")]
    [InlineData("external")]
    [InlineData("orchestrator")]
    [Trait("S155", "RED")]
    public void EveryRoute_HasANamedRule_OrIsOneOfTheSixMarkedOpen(string service)
    {
        var violations = RouteAccessCheck.Violations(service, hosts.Endpoints(service));

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }
}
