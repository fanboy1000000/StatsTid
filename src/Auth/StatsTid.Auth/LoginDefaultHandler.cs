using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace StatsTid.Auth;

/// <summary>
/// Meets <see cref="LoginDefaultRequirement"/> for a logged-in caller, and for a request that would run no code of
/// ours: no endpoint (404), or the framework's own 405 or 415 stand-in. Anything else refuses (SEC-081).
/// </summary>
// shortcut(pending): middleware that answers by itself, without an endpoint, is outside any policy (SEC-081); upgrade when such middleware is added
public sealed class LoginDefaultHandler : AuthorizationHandler<LoginDefaultRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context, LoginDefaultRequirement requirement)
    {
        if (context.User.Identities.Any(i => i.IsAuthenticated) || RunsNoRouteOfOurs(context.Resource))
            context.Succeed(requirement);

        return Task.CompletedTask;
    }

    // Without the request itself nothing can be shown to be harmless, so nothing is exempt.
    private static bool RunsNoRouteOfOurs(object? resource)
    {
        if (resource is not HttpContext http)
            return false;

        var endpoint = http.GetEndpoint();
        return endpoint is null || IsFrameworkStandIn(endpoint);
    }

    // A name can be copied, so the code that would run must also be the framework's own. A framework version that
    // changes any of the four turns a 405 or 415 into 401, which is the closed direction.
    private static bool IsFrameworkStandIn(Endpoint endpoint) =>
        endpoint is not RouteEndpoint
        && endpoint.DisplayName is "405 HTTP Method Not Supported" or "415 HTTP Unsupported Media Type"
        && endpoint.Metadata.Count == 0
        && endpoint.RequestDelegate?.Method.DeclaringType?.Assembly == typeof(RouteEndpoint).Assembly;
}
