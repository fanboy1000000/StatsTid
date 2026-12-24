using System.Net.Http.Headers;
using System.Text;
using StatsTid.Auth;
using StatsTid.SharedKernel.Security;
using Xunit.Abstractions;

namespace StatsTid.Tests.Regression.Security;

/// <summary>
/// S155 D-4 (contract K5): the calls a caller without a login makes that no rule of ours owns: an unknown address, a
/// wrong method and a wrong content type. Six calls per service, and an invalid and an expired token on an unknown
/// address. A call that has no address in a service is left out (only the Backend has an open POST).
///
/// Docker-gated: CI-verified, never locally green.
/// </summary>
[Trait("Category", "Docker")]
public sealed class LoginDefaultTests(LoginDefaultHosts hosts, ITestOutputHelper output)
    : IClassFixture<LoginDefaultHosts>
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
    /// First step of D-4: prints what each call shows on the code as it is, so the values can be written down as
    /// plain values. It asserts nothing yet and is not a pin.
    /// </summary>
    [Theory]
    [InlineData("backend")]
    [InlineData("rule-engine")]
    [InlineData("payroll")]
    [InlineData("external")]
    [InlineData("orchestrator")]
    [Trait("S155", "GUARD")]
    public async Task UnauthenticatedCalls_PrintWhatIsSeen(string service)
    {
        foreach (var call in CallsOf(service))
        {
            var seen = await hosts.CallAsync(service, Request(call));
            output.WriteLine($"D4 | {service} | {call.Name} | {call.Method} {call.Path}");
            output.WriteLine($"D4 |   status {seen.Status}; allow {seen.Allow ?? "-"}; body {seen.Body}");
            output.WriteLine($"D4 |   log lines {seen.Logs.Count}");
            foreach (var log in seen.Logs)
                output.WriteLine(
                    $"D4 |     {log.Level} | {log.Category} | template={log.Template} | message={log.Message}"
                    + (log.Error is null ? "" : $" | error={log.Error}"));
            output.WriteLine($"D4 |   audit rows {seen.Rows.Count}");
            foreach (var row in seen.Rows)
                output.WriteLine(
                    $"D4 |     result={row.Result} status={row.Status} {row.Method} {row.Path} actor={row.ActorId ?? "null"} "
                    + $"role={row.ActorRole ?? "null"} details={row.Details ?? "null"}");
        }
    }
}
