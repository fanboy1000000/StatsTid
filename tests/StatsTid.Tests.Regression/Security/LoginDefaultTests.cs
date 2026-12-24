using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.Logging;
using StatsTid.Auth;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Tests.Regression.Security;

/// <summary>
/// S155, contract K5 (login is the default), over the five real hosts.
/// D-2: a route of ours with no rule and no open mark needs a login. D-3: login and the five /health do not.
/// D-4: the calls no rule of ours owns (unknown address, wrong method, wrong content type, a bad or expired token on an
/// unknown address) keep their answer, log lines and audit rows. The D-4 values are what was seen before the default
/// was built. Only the Backend has an open POST, so only it has that call.
///
/// Docker-gated: CI-verified, never locally green.
/// </summary>
[Trait("Category", "Docker")]
public sealed class LoginDefaultTests(LoginDefaultHostsWithUnmarkedRoute hosts)
    : IClassFixture<LoginDefaultHostsWithUnmarkedRoute>
{
    private const string Unknown = "/api/__no-such-address";

    private enum Token { None, Invalid, Expired }

    private sealed record D4Call(string Name, string Method, string Path, bool WrongContentType = false, Token Token = Token.None);

    private static IEnumerable<D4Call> CallsOf(string service)
    {
        var (protectedWrongMethod, protectedPost) = service switch
        {
            "backend" => (("POST", "/api/calendar/today"), "/api/admin/roles/grant"),
            "rule-engine" => (("GET", "/api/rules/evaluate"), "/api/rules/evaluate"),
            "payroll" => (("GET", "/api/payroll/recalculate"), "/api/payroll/recalculate"),
            "external" => (("GET", "/api/external/send"), "/api/external/send"),
            "orchestrator" => (("GET", "/api/orchestrator/execute"), "/api/orchestrator/execute"),
            _ => throw new ArgumentOutOfRangeException(nameof(service), service, null),
        };
        // The open address: the Backend's login takes only POST, every other service has /health, which takes only GET.
        var openWrongMethod = service == "backend" ? ("GET", "/api/auth/login") : ("POST", "/health");

        yield return new("unknown-get", "GET", Unknown);
        yield return new("unknown-post", "POST", Unknown);
        yield return new("wrong-method-protected", protectedWrongMethod.Item1, protectedWrongMethod.Item2);
        yield return new("wrong-method-open", openWrongMethod.Item1, openWrongMethod.Item2);
        yield return new("wrong-content-type-protected", "POST", protectedPost, WrongContentType: true);
        if (service == "backend")
            yield return new("wrong-content-type-open", "POST", "/api/auth/login", WrongContentType: true);
        yield return new("unknown-invalid-token", "GET", Unknown, Token: Token.Invalid);
        yield return new("unknown-expired-token", "GET", Unknown, Token: Token.Expired);
    }

    private static string ExpiredToken() =>
        new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = AccessLog.SigningKey,
            ExpirationMinutes = -60,
        }).GenerateToken(
            employeeId: "d4_expired", name: "d4_expired", role: StatsTidRoles.Employee, agreementCode: "AC");

    private static HttpRequestMessage Request(D4Call call)
    {
        var request = new HttpRequestMessage(new HttpMethod(call.Method), call.Path);
        if (call.WrongContentType)
            request.Content = new StringContent("x", Encoding.UTF8, "text/plain");
        if (call.Token != Token.None)
        {
            var token = call.Token == Token.Expired ? ExpiredToken() : "not.a.token";
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    /// <summary>
    /// D-2: GET and POST to a route with no rule answer 401 without a login, the handler does not run, one refusal
    /// line is logged, and a service with the audit writer keeps one row. The same route answers 200 to a logged-in
    /// caller, so the 401 is the access rule's and not a missing route.
    /// <para><b>Red conditions</b> (RED): today no route needs a login by default: "Expected: 401, Actual: 200".
    /// Mutation M4 (everything not in the list of named policies is exempt) gives the same.</para>
    /// </summary>
    [Theory]
    [InlineData("backend", "GET")]
    [InlineData("backend", "POST")]
    [InlineData("rule-engine", "GET")]
    [InlineData("rule-engine", "POST")]
    [InlineData("payroll", "GET")]
    [InlineData("payroll", "POST")]
    [InlineData("external", "GET")]
    [InlineData("external", "POST")]
    [InlineData("orchestrator", "GET")]
    [InlineData("orchestrator", "POST")]
    [Trait("S155", "RED")]
    public async Task UnmarkedRoute_WithoutLogin_Is401_AndDoesNotRun(string service, string method)
    {
        var id = Guid.NewGuid();
        var seen = await hosts.CallAsync(
            service, new HttpRequestMessage(new HttpMethod(method), LoginDefaultHosts.UnmarkedRoute), id);

        Assert.Equal(401, seen.Status);
        Assert.Equal(0, hosts.HandlerRuns(id));

        var line = Assert.Single(seen.Logs, l => l.Category == DenialCategory);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Contains(
            $"outcome=Challenged status=401 policy=(unnamed-authorize) routeClass=AdminOrMutating method={method} "
            + $"path={LoginDefaultHosts.UnmarkedRoute} actor=anonymous", line.Message);

        if (service == "rule-engine") // no audit writer
            Assert.Empty(seen.Rows);
        else
            Assert.Equal(
                new SeenRow(
                    "failure", 401, method, LoginDefaultHosts.UnmarkedRoute, null, null,
                    "{\"denial\": \"policy-authorization\", \"policy\": \"(unnamed-authorize)\", \"outcome\": \"Challenged\"}"),
                Assert.Single(seen.Rows));

        var loggedIn = Guid.NewGuid();
        var request = new HttpRequestMessage(new HttpMethod(method), LoginDefaultHosts.UnmarkedRoute);
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            AccessLog.Token(StatsTidRoles.GlobalAdmin, "d2_actor", new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL")));
        var control = await hosts.CallAsync(service, request, loggedIn);
        Assert.Equal(200, control.Status);
        Assert.Equal(1, hosts.HandlerRuns(loggedIn));
    }

    /// <summary>
    /// D-3: every service's /health answers without a login.
    /// <para><b>Red conditions</b> (GUARD): mutation M7, one /health loses its open mark: "Expected: 200, Actual:
    /// 401" for that service.</para>
    /// </summary>
    [Theory]
    [InlineData("backend")]
    [InlineData("rule-engine")]
    [InlineData("payroll")]
    [InlineData("external")]
    [InlineData("orchestrator")]
    [Trait("S155", "GUARD")]
    public async Task Health_WithoutLogin_Is200(string service)
    {
        var seen = await hosts.CallAsync(service, new HttpRequestMessage(HttpMethod.Get, "/health"));

        Assert.Equal(200, seen.Status);
    }

    /// <summary>
    /// D-3: the login route answers without a login.
    /// <para><b>Red conditions</b> (GUARD): mutation, the open mark removed from POST /api/auth/login: "Expected:
    /// 200, Actual: 401".</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task Login_WithoutLogin_Is200_WithAToken()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { username = "admin01", password = "password" }), // init.sql's demo user
        };

        var seen = await hosts.CallAsync("backend", request);

        Assert.Equal(200, seen.Status);
        Assert.Contains("\"token\":\"", seen.Body);
    }

    /// <summary>
    /// D-4: the same status, Allow header, body, log lines and audit rows as before the default. Log lines are compared
    /// as level, category and template; a routing line as its message, which names the endpoint that answered.
    /// <para><b>Red conditions</b> (GUARD): mutation M6, only "no endpoint" is exempt: the wrong-method and
    /// wrong-content-type calls turn into 401 with a refusal line and a different row.</para>
    /// </summary>
    [Theory]
    [InlineData("backend")]
    [InlineData("rule-engine")]
    [InlineData("payroll")]
    [InlineData("external")]
    [InlineData("orchestrator")]
    [Trait("S155", "GUARD")]
    public async Task CallsNoRuleOfOursOwns_AnswerLogAndRowsAsBefore(string service)
    {
        foreach (var call in CallsOf(service))
        {
            var seen = await hosts.CallAsync(service, Request(call));

            Assert.Equal($"{call.Name}\n{Expected(service, call)}", $"{call.Name}\n{Render(seen)}");
        }
    }

    private const string DenialCategory = "StatsTid.Auth.DenialLoggingAuthorizationResultHandler";
    private const string RoutingCategory = "Microsoft.AspNetCore.Routing.EndpointMiddleware";
    private const string BearerCategory = "Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerHandler";

    private static string Render(Seen seen)
    {
        var lines = new List<string> { $"status={seen.Status} allow={seen.Allow ?? "-"} body={seen.Body}" };
        lines.AddRange(seen.Logs.Select(l =>
            $"log {l.Level} {l.Category} {(l.Category == RoutingCategory ? l.Message : l.Template)}"
            + (l.Error is null ? "" : $" error={l.Error}")));
        lines.AddRange(seen.Rows.Select(r =>
            $"row {r.Result} {r.Status} {r.Method} {r.Path} actor={r.ActorId ?? "null"} role={r.ActorRole ?? "null"} "
            + $"details={r.Details ?? "null"}"));
        return string.Join("\n", lines);
    }

    private static string[] Ran(string endpoint) =>
    [
        $"log Information {RoutingCategory} Executing endpoint '{endpoint}'",
        $"log Information {RoutingCategory} Executed endpoint '{endpoint}'",
    ];

    private static string[] BadToken(string error) =>
    [
        $"log Information {BearerCategory} Failed to validate the token. error={error}",
        $"log Information {BearerCategory} {{AuthenticationScheme}} was not authenticated. Failure message: {{FailureMessage}}",
    ];

    private static string Expected(string service, D4Call call)
    {
        var (status, allow, logs) = call.Name switch
        {
            "unknown-get" or "unknown-post" => (404, "-", Array.Empty<string>()),
            "wrong-method-protected" => (405, service == "backend" ? "GET" : "POST", Ran("405 HTTP Method Not Supported")),
            "wrong-method-open" => (405, service == "backend" ? "POST" : "GET", Ran("405 HTTP Method Not Supported")),
            // External's route reads the raw request, so no stand-in answers: its own GlobalAdminOnly rule refuses.
            "wrong-content-type-protected" when service == "external" => (401, "-", new[]
            {
                "log Information Microsoft.AspNetCore.Authorization.DefaultAuthorizationService Authorization failed. {Reason}",
                $"log Warning {DenialCategory} Authorization denied: outcome={{Outcome}} status={{Status}} policy={{Policy}} "
                + "routeClass={RouteClass} method={Method} path={Path} actor={Actor} actorRole={ActorRole} "
                + "correlationId={CorrelationId}",
                $"log Information {BearerCategory} AuthenticationScheme: {{AuthenticationScheme}} was challenged.",
            }),
            "wrong-content-type-protected" or "wrong-content-type-open" =>
                (415, "-", Ran("415 HTTP Unsupported Media Type")),
            "unknown-invalid-token" => (404, "-", BadToken("ArgumentException")),
            "unknown-expired-token" => (404, "-", BadToken("SecurityTokenExpiredException")),
            _ => throw new ArgumentOutOfRangeException(nameof(call), call.Name, null),
        };

        var lines = new List<string> { $"status={status} allow={allow} body=" };
        lines.AddRange(logs);

        // The Rule Engine has no audit writer, and no service writes a row for /health.
        if (service != "rule-engine" && call.Path != "/health")
        {
            var details = status == 401
                ? "{\"denial\": \"policy-authorization\", \"policy\": \"GlobalAdminOnly\", \"outcome\": \"Challenged\"}"
                : "null";
            lines.Add($"row failure {status} {call.Method} {call.Path} actor=null role=null details={details}");
        }

        return string.Join("\n", lines);
    }
}
