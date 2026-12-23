using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using StatsTid.Integrations.External.Services;
using StatsTid.Orchestrator.Services;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;

namespace StatsTid.Tests.Regression.Security;

/// <summary>The Orchestrator and External hosts, which keep no log before SEC-080, over one database.</summary>
public sealed class AccessLogNewHosts : IAsyncLifetime
{
    private TestFixtures.DockerHarness _harness = null!;
    private readonly Dictionary<string, (HttpClient Client, AccessLogProbe Probe)> _hosts = new();
    private readonly List<IAsyncDisposable> _factories = new();

    public string ConnectionString => _harness.ConnectionString;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(ConnectionString);
        Start("orchestrator", new HostOn<TaskDispatcher>(ConnectionString));
        Start("external", new HostOn<ExternalApiClient>(ConnectionString));
    }

    private void Start<TEntry>(string name, HostOn<TEntry> factory) where TEntry : class
    {
        _factories.Add(factory);
        _hosts[name] = (factory.CreateClient(), factory.Probe);
        AccessLog.AssertNotOnTheOwnersDatabase(factory.Services);
    }

    internal (HttpClient Client, AccessLogProbe Probe) Host(string name) => _hosts[name];

    public async Task DisposeAsync()
    {
        foreach (var (client, _) in _hosts.Values)
            client.Dispose();
        foreach (var factory in _factories)
            await factory.DisposeAsync();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    /// <summary>A real host with its database address given explicitly (External's own fallback is port 5432), every
    /// outbound call answered in memory, and the probe after its pipeline.</summary>
    private sealed class HostOn<TEntry>(string connectionString) : WebApplicationFactory<TEntry> where TEntry : class
    {
        public AccessLogProbe Probe { get; } = new();

        protected override IHost CreateHost(IHostBuilder builder)
        {
            builder.ConfigureHostConfiguration(cfg => cfg.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:EventStore"] = connectionString,
                    ["Jwt:SigningKey"] = AccessLog.SigningKey,
                    ["Jwt:Issuer"] = "statstid",
                    ["Jwt:Audience"] = "statstid",
                }));
            return base.CreateHost(builder);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder) =>
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IStartupFilter>(Probe);
                services.AddSingleton<IHttpClientFactory>(new OkOutbound());
            });
    }

    /// <summary>Answers the Orchestrator's rule-engine call and External's outbound send with success.</summary>
    private sealed class OkOutbound : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new TestFixtures.StubHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(new { ruleId = "NORM_CHECK_37H", success = true, messageId = Guid.NewGuid() }),
                    Encoding.UTF8, "application/json"),
            }));
    }
}

/// <summary>
/// SEC-080, S154 C-10 to C-13, contract K4: the Orchestrator and External hosts keep the access log and the log of
/// refused requests, with the Backend's order (refusal writer before authorization, access log after it), so a request
/// leaves exactly one line. Both run in Development.
///
/// Docker-gated: CI-verified, never locally green.
/// </summary>
[Trait("Category", "Docker")]
public sealed class AccessLogNewHostsTests(AccessLogNewHosts hosts) : IClassFixture<AccessLogNewHosts>
{
    private const string ExecutePath = "/api/orchestrator/execute";
    private const string SendPath = "/api/external/send";

    /// <summary>
    /// C-13. <para><b>Red conditions</b> (RED): neither host logs requests today: "expected 1 line, actual 0".</para>
    /// </summary>
    [Theory]
    [InlineData("orchestrator")]
    [InlineData("external")]
    [Trait("S154", "RED")]
    public async Task NormalRequest_LeavesOneSuccessLine(string host)
    {
        var (client, probe) = hosts.Host(host);
        var id = Guid.NewGuid();
        var path = host == "orchestrator" ? ExecutePath : SendPath;
        var token = AccessLog.Token(
            StatsTidRoles.GlobalAdmin, AccessLog.ActorId, new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL"));
        object body = host == "orchestrator"
            ? new
            {
                taskType = "rule-evaluation",
                parameters = new
                {
                    ruleId = "NORM_CHECK_37H",
                    profile = new { employeeId = "admin01", agreementCode = "AC", okVersion = "OK24" },
                },
            }
            : new { eventType = "test" };

        using var response = await client.SendAsync(Post(path, body, id, token));
        Assert.True(response.StatusCode == HttpStatusCode.OK,
            $"expected 200, got {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");

        var line = AccessLog.Single(await Lines(probe, id));
        Assert.Equal(("success", (int?)200, (string?)null), (line.Result, line.HttpStatus, line.Details));
        Assert.Equal((AccessLog.ActorId, "POST", path), (line.ActorId, line.HttpMethod, line.HttpPath));
    }

    /// <summary>
    /// C-13: a refused <c>POST /api/orchestrator/execute</c> (anonymous, 401) and a refused
    /// <c>POST /api/external/send</c> (a leader, 403) leave one line each, written by the refusal writer.
    /// <para><b>Red conditions</b> (RED): "expected 1 line, actual 0". The named mutation M10 (the refusal writer
    /// after authorization) gives the same.</para>
    /// </summary>
    [Theory]
    [InlineData("orchestrator", 401)]
    [InlineData("external", 403)]
    [Trait("S154", "RED")]
    public async Task RefusedRequest_LeavesOneLine(string host, int status)
    {
        var (client, probe) = hosts.Host(host);
        var id = Guid.NewGuid();
        var path = host == "orchestrator" ? ExecutePath : SendPath;
        var token = host == "orchestrator" ? null : AccessLog.Token(StatsTidRoles.LocalLeader);

        using var response = await client.SendAsync(Post(path, new { x = 1 }, id, token));
        Assert.Equal(status, (int)response.StatusCode);

        var line = AccessLog.Single(await Lines(probe, id));
        Assert.Equal(("failure", (int?)status), (line.Result, line.HttpStatus));
        Assert.Equal(("POST", path), (line.HttpMethod, line.HttpPath));
        Assert.Equal(token is null ? null : AccessLog.ActorId, line.ActorId);
        Assert.NotNull(line.Details);
        using var details = JsonDocument.Parse(line.Details!);
        Assert.Equal("policy-authorization", details.RootElement.GetProperty("denial").GetString());
    }

    /// <summary>
    /// What is logged for a refused routine read does not change: an anonymous GET of a task leaves no line.
    /// External has no read route with a policy, so only the Orchestrator has this case.
    /// <para><b>Guard</b>: mutation: register <c>AuditLoggingMiddleware</c> before authorization (or let the refusal
    /// writer log routine reads). The request then leaves a line.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GUARD")]
    public async Task RefusedRoutineRead_LeavesNoLine()
    {
        var (client, probe) = hosts.Host("orchestrator");
        var id = Guid.NewGuid();
        var request = new HttpRequestMessage(HttpMethod.Get, $"/api/orchestrator/tasks/{Guid.NewGuid()}");
        request.Headers.Add("X-Correlation-Id", id.ToString());

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        Assert.Empty(await Lines(probe, id));
    }

    /// <summary>
    /// C-10. <para><b>Red conditions</b> (RED): "expected 1 line, actual 0".</para>
    /// </summary>
    [Theory]
    [InlineData("orchestrator")]
    [InlineData("external")]
    [Trait("S154", "RED")]
    public async Task Crash_BeforeTheAnswer_LeavesAFailureLineWith500(string host)
    {
        var (client, probe) = hosts.Host(host);
        var id = Guid.NewGuid();

        await AccessLog.AssertCrashReachesCallerAsync(
            client, AccessLog.ProbeRequest("crash", id), developmentHost: true);

        AccessLog.AssertCrashLine(await Lines(probe, id), 500, "crash", nameof(AccessLogProbeException));
    }

    /// <summary>
    /// C-11. <para><b>Red conditions</b> (RED): "expected 1 line, actual 0".</para>
    /// </summary>
    [Theory]
    [InlineData("orchestrator")]
    [InlineData("external")]
    [Trait("S154", "RED")]
    public async Task Crash_AfterTheAnswerStarted_LeavesTheStatusThatWasSent(string host)
    {
        var (client, probe) = hosts.Host(host);
        var id = Guid.NewGuid();

        await AccessLog.AssertBrokenStartedAnswerAsync(probe, client, AccessLog.ProbeRequest("crash-started", id), id);

        AccessLog.AssertCrashLine(
            await Lines(probe, id), AccessLogProbe.StartedStatus, "crash-started", nameof(AccessLogProbeException));
    }

    /// <summary>
    /// K4: a cancellation error while the client is connected is a failure.
    /// <para><b>Red conditions</b> (RED): "expected 1 line, actual 0".</para>
    /// </summary>
    [Theory]
    [InlineData("orchestrator")]
    [InlineData("external")]
    [Trait("S154", "RED")]
    public async Task Timeout_WhileTheClientIsConnected_IsAFailureWith500(string host)
    {
        var (client, probe) = hosts.Host(host);
        var id = Guid.NewGuid();

        await AccessLog.AssertCrashReachesCallerAsync(
            client, AccessLog.ProbeRequest("timeout", id), developmentHost: true);

        Assert.False(probe.For(id).AbortedAtThrow, "the client had gone: the test proved nothing");
        AccessLog.AssertCrashLine(await Lines(probe, id), 500, "timeout", nameof(TaskCanceledException));
    }

    /// <summary>
    /// C-12. <para><b>Red conditions</b> (RED): "expected 1 line, actual 0".</para>
    /// </summary>
    [Theory]
    [InlineData("orchestrator")]
    [InlineData("external")]
    [Trait("S154", "RED")]
    public async Task ClientGivesUp_BeforeTheAnswer_IsCancelledWithNoStatus(string host)
    {
        var (client, probe) = hosts.Host(host);
        var id = Guid.NewGuid();

        await AccessLog.GiveUpBeforeTheAnswerAsync(probe, client, AccessLog.ProbeRequest("client-gone", id), id);

        var lines = await Lines(probe, id);
        Assert.True(probe.For(id).AbortedAtThrow, "the server never saw the client give up");
        AccessLog.AssertCancelledLine(lines, null, "client-gone");
    }

    /// <summary>
    /// K4 (plan draft 2d): an unreadable request that escapes as <c>BadHttpRequestException</c> before an answer has
    /// started is a failure with the error's own status, the one the caller got (400), not 500. It escapes only in
    /// Development, where binding the body throws.
    /// <para><b>Red conditions</b> (RED): the Orchestrator logs no requests today: "expected 1 line, actual 0". Once the
    /// log exists, writing every crash as 500 turns it red: expected 400, actual 500.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task UnreadableRequest_LeavesAFailureLineWithTheStatusTheCallerGot()
    {
        var (client, probe) = hosts.Host("orchestrator");
        var id = Guid.NewGuid();
        var request = new HttpRequestMessage(HttpMethod.Post, ExecutePath)
        {
            Content = new StringContent("{not json", Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer", AccessLog.Token(StatsTidRoles.GlobalAdmin));
        request.Headers.Add("X-Correlation-Id", id.ToString());

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var line = AccessLog.Single(await Lines(probe, id));
        Assert.Equal(("failure", (int?)response.StatusCode), (line.Result, line.HttpStatus));
        Assert.Equal((AccessLog.ActorId, "POST", ExecutePath), (line.ActorId, line.HttpMethod, line.HttpPath));
        Assert.NotNull(line.Details);
        Assert.Equal(
            new Dictionary<string, string> { ["error"] = nameof(BadHttpRequestException) },
            JsonSerializer.Deserialize<Dictionary<string, string>>(line.Details!));
        Assert.DoesNotContain("not json", line.Json);
    }

    private Task<List<AccessLine>> Lines(AccessLogProbe probe, Guid id) =>
        AccessLog.LinesAsync(probe, hosts.ConnectionString, id);

    private static HttpRequestMessage Post(string path, object body, Guid correlationId, string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("X-Correlation-Id", correlationId.ToString());
        return request;
    }
}
