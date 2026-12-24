using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Primitives;
using StatsTid.Auth;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Tests.Regression.Security;

/// <summary>
/// S155, contract K5 and consult 1: the login default on a small host that makes the same two registration calls as the
/// five services. No database. Every call is made with no token, a token that cannot be read, and an expired one.
/// This file holds what answers the same before and after the default; the other part holds what the default changes.
/// </summary>
public sealed partial class LoginDefaultHostTests
{
    public enum Caller { Anonymous, UnreadableToken, ExpiredToken }

    private const string Name405 = "405 HTTP Method Not Supported";

    public static TheoryData<Caller> Callers => new() { Caller.Anonymous, Caller.UnreadableToken, Caller.ExpiredToken };

    /// <summary><para><b>Red conditions</b> (GUARD): mutation, "no endpoint" no longer meets the default:
    /// "Expected: NotFound, Actual: Unauthorized".</para></summary>
    [Theory]
    [MemberData(nameof(Callers))]
    [Trait("S155", "GUARD")]
    public async Task UnknownAddress_Is404(Caller caller)
    {
        await using var host = await SmallHost.StartAsync();

        using var response = await host.SendAsync(HttpMethod.Get, "/no-such-address", caller);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    /// <summary><para><b>Red conditions</b> (GUARD): mutation M6, only "no endpoint" is exempt: "Expected:
    /// MethodNotAllowed, Actual: Unauthorized" (and the same for 415).</para></summary>
    [Theory]
    [MemberData(nameof(Callers))]
    [Trait("S155", "GUARD")]
    public async Task WrongMethod_Is405_AndWrongContentType_Is415(Caller caller)
    {
        await using var host = await SmallHost.StartAsync();

        using var method = await host.SendAsync(HttpMethod.Delete, "/unmarked", caller);
        using var content = await host.SendAsync(
            HttpMethod.Post, "/body", caller, new StringContent("x", Encoding.UTF8, "text/plain"));

        Assert.Equal(HttpStatusCode.MethodNotAllowed, method.StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, content.StatusCode);
    }

    /// <summary><para><b>Red conditions</b> (GUARD): mutation, the health check's open mark is ignored by the
    /// default: "Expected: OK, Actual: Unauthorized".</para></summary>
    [Theory]
    [MemberData(nameof(Callers))]
    [Trait("S155", "GUARD")]
    public async Task HealthCheckMarkedOpen_Is200(Caller caller)
    {
        await using var host = await SmallHost.StartAsync();

        using var response = await host.SendAsync(HttpMethod.Get, "/health-open", caller);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>
    /// The four properties the exemption recognises the framework's stand-ins by, read from a real 405 and 415.
    /// <para><b>Red conditions</b> (GUARD): a framework version that changes any of them; the default would then turn
    /// 405 and 415 into 401.</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task RealStandIns_HaveTheFourRecognisedProperties()
    {
        await using var host = await SmallHost.StartAsync();

        (HttpMethod Method, string Path, HttpContent? Content, string Name)[] calls =
        [
            (HttpMethod.Delete, "/unmarked", null, Name405),
            (HttpMethod.Post, "/body", new StringContent("x", Encoding.UTF8, "text/plain"),
                "415 HTTP Unsupported Media Type"),
        ];
        foreach (var (method, path, content, name) in calls)
        {
            host.Routed.Clear();
            using var response = await host.SendAsync(method, path, Caller.Anonymous, content);

            var endpoint = Assert.Single(host.Routed);
            Assert.IsNotType<RouteEndpoint>(endpoint);
            Assert.Equal(name, endpoint!.DisplayName);
            Assert.Empty(endpoint.Metadata);
            Assert.Equal(typeof(RouteEndpoint).Assembly, endpoint.RequestDelegate!.Method.DeclaringType!.Assembly);
        }
    }

    public enum Variation { IsARouteEndpoint, HasMetadata, IsNamed406 }

    /// <summary>
    /// The framework's own 405 stand-in, taken from a real 405 with its own delegate, is exempt; the same delegate is
    /// refused once one thing about the endpoint differs. The stand-in is put on the request by a middleware before
    /// authorization. The control rebuilds it unvaried, so a refusal comes from the variation and not from the
    /// rebuilding.
    /// <para><b>Red conditions</b> (GUARD): "Expected: Unauthorized, Actual: MethodNotAllowed" for one case each when
    /// the handler no longer demands "not a RouteEndpoint" or "no metadata", or also accepts the 406 name.</para>
    /// </summary>
    [Theory]
    [InlineData(Variation.IsARouteEndpoint)]
    [InlineData(Variation.HasMetadata)]
    [InlineData(Variation.IsNamed406)]
    [Trait("S155", "GUARD")]
    public async Task GenuineStandInDelegate_VariedInOneThing_Is401(Variation variation)
    {
        await using var host = await SmallHost.StartAsync();
        using var real = await host.SendAsync(HttpMethod.Delete, "/unmarked", Caller.Anonymous);
        var genuine = Assert.Single(host.Routed)!;
        var code = genuine.RequestDelegate!;
        var name = genuine.DisplayName;

        host.Substitute = new Endpoint(code, EndpointMetadataCollection.Empty, name);
        using var control = await host.SendAsync(HttpMethod.Get, "/substituted", Caller.Anonymous);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, control.StatusCode);

        host.Substitute = variation switch
        {
            Variation.IsARouteEndpoint => new RouteEndpoint(
                code, RoutePatternFactory.Parse("/substituted"), 0, EndpointMetadataCollection.Empty, name),
            Variation.HasMetadata => new Endpoint(code, new EndpointMetadataCollection(new object()), name),
            Variation.IsNamed406 => new Endpoint(
                code, EndpointMetadataCollection.Empty, "406 HTTP Unsupported Encoding"),
            _ => throw new ArgumentOutOfRangeException(nameof(variation), variation, null),
        };
        using var varied = await host.SendAsync(HttpMethod.Get, "/substituted", Caller.Anonymous);

        Assert.Equal(HttpStatusCode.Unauthorized, varied.StatusCode);
    }

    /// <summary>A data source whose routes can be added while the host runs.</summary>
    private sealed class GrowingSource : EndpointDataSource
    {
        private readonly List<Endpoint> _endpoints = new();
        private CancellationTokenSource _changed = new();

        public override IReadOnlyList<Endpoint> Endpoints => _endpoints.ToList();
        public override IChangeToken GetChangeToken() => new CancellationChangeToken(_changed.Token);

        public void Add(string pattern, RequestDelegate handler)
        {
            _endpoints.Add(new RouteEndpoint(
                handler, RoutePatternFactory.Parse(pattern), 0, EndpointMetadataCollection.Empty, pattern));
            var old = _changed;
            _changed = new CancellationTokenSource();
            old.Cancel();
        }
    }

    private sealed record Body(string Value);

    /// <summary>One small host. A request to <c>/copied-405</c> gets, from a middleware before authorization, an
    /// endpoint that copies the 405 stand-in's name and empty metadata but runs code of this test's own.</summary>
    private sealed class SmallHost : IAsyncDisposable
    {
        private const string Key = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";
        private WebApplication _app = null!;
        private HttpClient _client = null!;

        /// <summary>The handlers that ran, by name.</summary>
        public ConcurrentQueue<string> Ran { get; } = new();

        /// <summary>The endpoint each request had when it reached authorization.</summary>
        public List<Endpoint?> Routed { get; } = new();

        public GrowingSource Growing { get; } = new();

        /// <summary>The endpoint a request to <c>/substituted</c> gets before authorization.</summary>
        public Endpoint? Substitute { get; set; }

        public static async Task<SmallHost> StartAsync()
        {
            var host = new SmallHost();
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
            builder.WebHost.UseTestServer();
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:SigningKey"] = Key });
            builder.Services.AddStatsTidJwtAuth(builder.Configuration, builder.Environment);
            builder.Services.AddStatsTidPolicies();
            builder.Services.AddHealthChecks();

            var app = builder.Build();
            app.UseAuthentication();
            app.Use(async (context, next) =>
            {
                if (context.Request.Path == "/copied-405")
                    context.SetEndpoint(new Endpoint(
                        _ => { host.Ran.Enqueue("copied"); return Task.CompletedTask; },
                        EndpointMetadataCollection.Empty, Name405));
                if (context.Request.Path == "/substituted")
                    context.SetEndpoint(host.Substitute);
                host.Routed.Add(context.GetEndpoint());
                await next();
            });
            app.UseAuthorization();

            app.MapGet("/unmarked", () => host.Ran.Enqueue("get"));
            app.MapPost("/unmarked", () => host.Ran.Enqueue("post"));
            app.MapPost("/body", (Body body) => host.Ran.Enqueue("body"));
            app.MapHealthChecks("/health-unmarked");
            app.MapHealthChecks("/health-open").AllowAnonymous();
            ((IEndpointRouteBuilder)app).DataSources.Add(host.Growing);

            await app.StartAsync();
            host._app = app;
            host._client = app.GetTestClient();
            return host;
        }

        public async Task<HttpResponseMessage> SendAsync(
            HttpMethod method, string path, Caller caller, HttpContent? content = null)
        {
            var request = new HttpRequestMessage(method, path) { Content = content };
            if (caller != Caller.Anonymous)
                request.Headers.Authorization = new AuthenticationHeaderValue(
                    "Bearer", caller == Caller.ExpiredToken ? Token(minutes: -60) : "not.a.token");
            return await _client.SendAsync(request);
        }

        public async Task<HttpResponseMessage> SendLoggedInAsync(HttpMethod method, string path)
        {
            var request = new HttpRequestMessage(method, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(minutes: 60));
            return await _client.SendAsync(request);
        }

        private static string Token(int minutes) =>
            new JwtTokenService(new JwtSettings
            {
                Issuer = "statstid",
                Audience = "statstid",
                SigningKey = Key,
                ExpirationMinutes = minutes,
            }).GenerateToken("host_actor", "host_actor", StatsTidRoles.Employee, "AC");

        public async ValueTask DisposeAsync()
        {
            _client.Dispose();
            await _app.DisposeAsync();
        }
    }
}
