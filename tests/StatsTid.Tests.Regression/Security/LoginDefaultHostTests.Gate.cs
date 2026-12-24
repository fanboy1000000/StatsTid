using System.Net;

namespace StatsTid.Tests.Regression.Security;

/// <summary>The part of the matrix that the login default changes.</summary>
public sealed partial class LoginDefaultHostTests
{
    /// <summary><para><b>Red conditions</b> (GATE): without the default, "Expected: Unauthorized, Actual: OK".
    /// Mutation M4 gives the same.</para></summary>
    [Theory]
    [MemberData(nameof(Callers))]
    [Trait("S155", "GATE")]
    public async Task UnmarkedRoutes_Are401_AndDoNotRun(Caller caller)
    {
        await using var host = await SmallHost.StartAsync();

        using var get = await host.SendAsync(HttpMethod.Get, "/unmarked", caller);
        using var post = await host.SendAsync(HttpMethod.Post, "/unmarked", caller);

        Assert.Equal(HttpStatusCode.Unauthorized, get.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, post.StatusCode);
        Assert.Empty(host.Ran);
        using var loggedIn = await host.SendLoggedInAsync(HttpMethod.Get, "/unmarked");
        Assert.Equal(HttpStatusCode.OK, loggedIn.StatusCode);
        Assert.Equal(["get"], host.Ran);
    }

    /// <summary><para><b>Red conditions</b> (GATE): without the default, "Expected: Unauthorized, Actual: OK". A
    /// default that judges only the routes present at start gives the same.</para></summary>
    [Theory]
    [MemberData(nameof(Callers))]
    [Trait("S155", "GATE")]
    public async Task RouteAddedAfterStart_Is401_AndDoesNotRun(Caller caller)
    {
        await using var host = await SmallHost.StartAsync();
        using var before = await host.SendAsync(HttpMethod.Get, "/added", caller);
        Assert.Equal(HttpStatusCode.NotFound, before.StatusCode);
        host.Growing.Add("/added", _ => { host.Ran.Enqueue("added"); return Task.CompletedTask; });

        using var response = await host.SendAsync(HttpMethod.Get, "/added", caller);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(host.Ran);
        using var loggedIn = await host.SendLoggedInAsync(HttpMethod.Get, "/added");
        Assert.Equal(HttpStatusCode.OK, loggedIn.StatusCode);
        Assert.Equal(["added"], host.Ran);
    }

    /// <summary><para><b>Red conditions</b> (GATE): without the default, "Expected: Unauthorized, Actual: OK".</para></summary>
    [Theory]
    [MemberData(nameof(Callers))]
    [Trait("S155", "GATE")]
    public async Task UnmarkedHealthCheck_Is401(Caller caller)
    {
        await using var host = await SmallHost.StartAsync();

        using var response = await host.SendAsync(HttpMethod.Get, "/health-unmarked", caller);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary><para><b>Red conditions</b> (GATE): without the default, "Expected: Unauthorized, Actual: OK". Mutation
    /// M5 (the assembly condition left out) gives the same and runs the copied code.</para></summary>
    [Theory]
    [MemberData(nameof(Callers))]
    [Trait("S155", "GATE")]
    public async Task CopiedStandIn_Is401_AndItsCodeDoesNotRun(Caller caller)
    {
        await using var host = await SmallHost.StartAsync();

        using var response = await host.SendAsync(HttpMethod.Get, "/copied-405", caller);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(host.Ran);
    }
}
