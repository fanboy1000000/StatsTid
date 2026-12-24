using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Unit.Security;

/// <summary>S155 D-1: the route checker itself, on routes built by hand. A checker that passes everything would make
/// the route test over the real hosts worthless.</summary>
public sealed class RouteAccessCheckTests
{
    private static Endpoint Route(string method, string address, params object[] metadata) =>
        new RouteEndpoint(
            _ => Task.CompletedTask, RoutePatternFactory.Parse(address), 0,
            new EndpointMetadataCollection([new HttpMethodMetadata([method]), .. metadata]), address);

    private static readonly object Rule = new AuthorizeAttribute("HROrAbove");
    private static readonly object OpenMark = new AllowAnonymousAttribute();

    private static IReadOnlyList<string> Violations(params Endpoint[] extra) =>
        RouteAccessCheck.Violations("payroll", [Route("GET", "/health", OpenMark), .. extra]);

    /// <summary><para><b>Red conditions</b> (GUARD): a checker that flags a correct route: the list is not empty.</para></summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public void RuledRoute_AndMarkedOpenHealth_AreAccepted()
    {
        Assert.Empty(Violations(Route("POST", "/api/x", Rule)));
    }

    /// <summary><para><b>Red conditions</b> (GUARD): mutation, the "no named rule" check removed: nothing reported.</para></summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public void RouteWithNoRule_IsReported()
    {
        Assert.Equal(["payroll GET /api/x: has no named access rule"], Violations(Route("GET", "/api/x")));
    }

    /// <summary><para><b>Red conditions</b> (GUARD): mutation, a parameterless requirement counts as a named rule.</para></summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public void RouteWithAnUnnamedRequirement_IsReported()
    {
        Assert.Equal(
            ["payroll GET /api/x: has no named access rule"],
            Violations(Route("GET", "/api/x", new AuthorizeAttribute())));
    }

    /// <summary><para><b>Red conditions</b> (GUARD): mutation, a named rule excuses an open mark: nothing reported.</para></summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public void RouteWithARuleAndAnOpenMark_IsReported()
    {
        Assert.Equal(
            ["payroll POST /api/x: allows anonymous access and is not one of the six"],
            Violations(Route("POST", "/api/x", Rule, OpenMark)));
    }

    /// <summary><para><b>Red conditions</b> (GUARD): mutation, the open list is not matched on method or service.</para></summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public void SameAddressAsAnOpenRoute_WithAnotherMethod_IsNotOneOfTheSix()
    {
        Assert.Equal(
            [
                "payroll POST /health: allows anonymous access and is not one of the six",
                "payroll POST /health: has no named access rule",
            ],
            Violations(Route("POST", "/health", OpenMark)));
    }

    /// <summary><para><b>Red conditions</b> (GUARD): mutation, the six are not required to carry the mark.</para></summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public void OpenRouteWithoutTheMark_IsReported()
    {
        Assert.Equal(
            ["payroll GET /health: meant to be open, lacks the open mark"],
            RouteAccessCheck.Violations("payroll", [Route("GET", "/health")]));
    }

    /// <summary><para><b>Red conditions</b> (GUARD): mutation, a missing open route is not looked for.</para></summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public void OpenRouteThatIsNotMapped_IsReported()
    {
        Assert.Equal(
            ["payroll GET /health: meant to be open, is not mapped"],
            RouteAccessCheck.Violations("payroll", []));
    }
}
