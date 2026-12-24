using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace StatsTid.Tests.Regression.TestSupport;

/// <summary>
/// S155 D-1 (contract K5): every route of a service has a named access rule and is closed to anonymous callers, except
/// the six that are meant to be open, which carry the open mark and no rule. Used by the route test over the five real
/// hosts, and linked into the Unit project for the checker's own tests.
/// </summary>
internal static class RouteAccessCheck
{
    /// <summary>The routes that are meant to be open: service, method, address.</summary>
    public static readonly (string Service, string Method, string Address)[] Open =
    [
        ("backend", "POST", "/api/auth/login"),
        ("backend", "GET", "/health"),
        ("rule-engine", "GET", "/health"),
        ("payroll", "GET", "/health"),
        ("external", "GET", "/health"),
        ("orchestrator", "GET", "/health"),
    ];

    /// <summary>One line per broken route of <paramref name="service"/>; empty when all is well.</summary>
    public static IReadOnlyList<string> Violations(string service, IEnumerable<Endpoint> endpoints)
    {
        var violations = new List<string>();
        var openSeen = new HashSet<(string, string)>();
        foreach (var endpoint in endpoints)
        {
            if (endpoint is not RouteEndpoint route)
            {
                violations.Add($"{service}: an endpoint that is not a route: {endpoint.DisplayName}");
                continue;
            }

            var address = "/" + route.RoutePattern.RawText!.TrimStart('/');
            var methods = route.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods;
            var rule = route.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => !string.IsNullOrEmpty(a.Policy));
            var authorizeData = route.Metadata.GetOrderedMetadata<IAuthorizeData>().Count;
            var openMark = route.Metadata.GetMetadata<IAllowAnonymous>() is not null;

            foreach (var method in methods is { Count: > 0 } ? methods : ["ANY"])
            {
                var name = $"{service} {method} {address}";
                if (Open.Contains((service, method, address)))
                {
                    openSeen.Add((method, address));
                    if (!openMark)
                        violations.Add($"{name}: meant to be open, lacks the open mark");
                    if (authorizeData > 0)
                        violations.Add($"{name}: meant to be open, also carries an access rule");
                    continue;
                }

                if (openMark)
                    violations.Add($"{name}: allows anonymous access and is not one of the six");
                if (!rule)
                    violations.Add($"{name}: has no named access rule");
            }
        }

        // A renamed or vanished open route would otherwise pass by being absent.
        violations.AddRange(Open
            .Where(o => o.Service == service && !openSeen.Contains((o.Method, o.Address)))
            .Select(o => $"{service} {o.Method} {o.Address}: meant to be open, is not mapped"));
        return violations;
    }
}
