using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Integrations.External.Services;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.Orchestrator.Services;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;

namespace StatsTid.Tests.Regression.Security;

/// <summary>One log line written while a request was in the pipeline.</summary>
internal sealed record SeenLog(LogLevel Level, string Category, string Template, string Message, string? Error);

/// <summary>One <c>audit_log</c> row of a request.</summary>
internal sealed record SeenRow(
    string Result, int? Status, string? Method, string? Path, string? ActorId, string? ActorRole, string? Details);

/// <summary>What one call showed: the answer, the log lines (Information and up) and the audit rows.</summary>
internal sealed record Seen(
    int Status, string? Allow, string Body, IReadOnlyList<SeenLog> Logs, IReadOnlyList<SeenRow> Rows);

/// <summary>
/// The five services' real hosts over one database, for D-4 (S155, contract K5): the request's own log lines (from
/// Information up, over every category, the framework's included) and its audit rows are captured per call.
/// Only lines written inside the request's own flow are kept, so a background job's line cannot enter.
/// </summary>
public class LoginDefaultHosts : IAsyncLifetime
{
    /// <summary>The route with no rule and no open mark that D-2 adds to each real host.</summary>
    internal const string UnmarkedRoute = "/__login-default-probe";

    /// <summary>Whether each host gets <see cref="UnmarkedRoute"/>. Off for the route walk, which must see only the
    /// product's own routes.</summary>
    protected virtual bool AddsUnmarkedRoute => false;

    private readonly ConcurrentDictionary<Guid, int> _handlerRuns = new();

    /// <summary>How often <see cref="UnmarkedRoute"/>'s handler ran for one call.</summary>
    internal int HandlerRuns(Guid correlationId) => _handlerRuns.GetValueOrDefault(correlationId);

    /// <summary>Every route the service's running host holds.</summary>
    internal IReadOnlyList<Endpoint> Endpoints(string service) =>
        _hosts[service].Services.GetRequiredService<EndpointDataSource>().Endpoints;

    private TestFixtures.DockerHarness _harness = null!;
    private readonly Dictionary<string, Running> _hosts = new();
    private readonly List<IAsyncDisposable> _factories = new();

    internal static readonly string[] Services = ["backend", "rule-engine", "payroll", "external", "orchestrator"];

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);

        var backendTap = new Tap(AddsUnmarkedRoute ? _handlerRuns : null);
        var backend = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        _factories.Add(backend);
        Start("backend", backend.WithWebHostBuilder(b => Wire(b, backendTap)), backendTap);

        StartService<RuleRegistry>("rule-engine");
        StartService<RetroactiveCorrectionService>("payroll");
        StartService<ExternalApiClient>("external");
        StartService<TaskDispatcher>("orchestrator");
    }

    private void StartService<TEntry>(string name) where TEntry : class
    {
        var tap = new Tap(AddsUnmarkedRoute ? _handlerRuns : null);
        var factory = new ServiceHost<TEntry>(_harness.ConnectionString, tap);
        _factories.Add(factory);
        Start(name, factory, tap);
    }

    private void Start<TEntry>(string name, WebApplicationFactory<TEntry> factory, Tap tap) where TEntry : class
    {
        var client = factory.CreateClient();
        if (name != "rule-engine") // the Rule Engine has no database
            AccessLog.AssertNotOnTheOwnersDatabase(factory.Services);
        _hosts[name] = new Running(client, tap, factory.Services);
    }

    public async Task DisposeAsync()
    {
        foreach (var host in _hosts.Values)
            host.Client.Dispose();
        foreach (var factory in _factories)
            await factory.DisposeAsync();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    /// <summary>Sends the call with its own correlation id and returns what it showed, once the server is done.</summary>
    internal async Task<Seen> CallAsync(string service, HttpRequestMessage request, Guid? correlationId = null)
    {
        var host = _hosts[service];
        var id = correlationId ?? Guid.NewGuid();
        request.Headers.Add("X-Correlation-Id", id.ToString());
        var call = host.Tap.Expect(id);

        using var response = await host.Client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        await call.Ended.Task.WaitAsync(TimeSpan.FromSeconds(30));

        var allow = response.Content.Headers.Allow.Count == 0 ? null : string.Join(", ", response.Content.Headers.Allow);
        return new Seen((int)response.StatusCode, allow, body, call.Logs.ToArray(), await RowsAsync(id));
    }

    private async Task<List<SeenRow>> RowsAsync(Guid correlationId)
    {
        var rows = new List<SeenRow>();
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT result, http_status, http_method, http_path, actor_id, actor_role, details::text "
            + "FROM audit_log WHERE correlation_id = @c ORDER BY log_id", conn);
        cmd.Parameters.AddWithValue("c", correlationId);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            string? Text(int i) => reader.IsDBNull(i) ? null : reader.GetString(i);
            rows.Add(new SeenRow(
                reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetInt32(1),
                Text(2), Text(3), Text(4), Text(5), Text(6)));
        }

        return rows;
    }

    private static void Wire(IWebHostBuilder builder, Tap tap)
    {
        builder.ConfigureLogging(logging =>
        {
            logging.AddProvider(tap);
            // A rule for this provider wins over appsettings' "Microsoft.AspNetCore": "Warning".
            logging.AddFilter<Tap>((_, level) => level >= LogLevel.Information);
        });
        builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(tap));
    }

    private sealed record Running(HttpClient Client, Tap Tap, IServiceProvider Services);

    private sealed class ServiceHost<TEntry>(string connectionString, Tap tap)
        : WebApplicationFactory<TEntry> where TEntry : class
    {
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

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            Wire(builder, tap);
            builder.ConfigureTestServices(services => services.AddSingleton<IHttpClientFactory>(new NoOutbound()));
        }
    }

    /// <summary>Nothing in these calls reaches another service; a background job that tries gets a 503.</summary>
    private sealed class NoOutbound : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new TestFixtures.StubHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            {
                Content = new StringContent("", Encoding.UTF8),
            }));
    }

    /// <summary>Wraps the whole pipeline, and collects the log lines written inside one request's flow.</summary>
    private sealed class Tap(ConcurrentDictionary<Guid, int>? unmarkedRouteRuns) : ILoggerProvider, IStartupFilter
    {
        private readonly ConcurrentDictionary<Guid, Call> _calls = new();
        private readonly AsyncLocal<Call?> _current = new();

        public sealed class Call
        {
            public ConcurrentQueue<SeenLog> Logs { get; } = new();
            public TaskCompletionSource Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public Call Expect(Guid id) => _calls.GetOrAdd(id, _ => new Call());

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, rest) =>
            {
                if (!Guid.TryParse(context.Request.Headers["X-Correlation-Id"].FirstOrDefault(), out var id)
                    || !_calls.TryGetValue(id, out var call))
                {
                    await rest(context);
                    return;
                }

                _current.Value = call;
                try
                {
                    await rest(context);
                }
                finally
                {
                    _current.Value = null;
                    call.Ended.TrySetResult();
                }
            });
            next(app);

            // Added after the host's own pipeline, so routing finds it as it finds the product's routes, and the
            // host's authentication and authorization run before it.
            if (unmarkedRouteRuns is not null)
                app.UseEndpoints(endpoints => endpoints.MapMethods(UnmarkedRoute, ["GET", "POST"], (HttpContext context) =>
                {
                    var id = Guid.Parse(context.Request.Headers["X-Correlation-Id"].ToString());
                    unmarkedRouteRuns.AddOrUpdate(id, 1, (_, runs) => runs + 1);
                    return Results.Ok();
                }));
        };

        public ILogger CreateLogger(string categoryName) => new Logger(categoryName, _current);
        public void Dispose() { }

        private sealed class Logger(string category, AsyncLocal<Call?> current) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

            public void Log<TState>(
                LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> formatter)
            {
                if (level < LogLevel.Information || current.Value is not { } call)
                    return;
                var template = (state as IReadOnlyList<KeyValuePair<string, object?>>)?
                    .FirstOrDefault(p => p.Key == "{OriginalFormat}").Value as string ?? "";
                call.Logs.Enqueue(new SeenLog(
                    level, category, template, formatter(state, error), error?.GetType().Name));
            }
        }
    }
}

/// <summary>The same five hosts, each with a route that carries no rule and no open mark.</summary>
public sealed class LoginDefaultHostsWithUnmarkedRoute : LoginDefaultHosts
{
    protected override bool AddsUnmarkedRoute => true;
}
