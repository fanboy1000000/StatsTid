using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.Integrations.External.Services;
using StatsTid.Orchestrator.Services;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;

namespace StatsTid.Tests.Regression.Security;

/// <summary>The outbound calls of a host, answered in memory. What a call does is set per correlation id (both services
/// put the request's id on the call), so tests sharing a host do not touch each other. An unset id gets a success.</summary>
internal sealed class ScriptedOutbound : IHttpClientFactory
{
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<string, Call> _calls = new();

    public sealed class Call
    {
        public required Func<Call, CancellationToken, Task<HttpResponseMessage>> Answer { get; init; }
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Set when the call's own token was cancelled while it waited.</summary>
        public bool SawCancel { get; set; }

        public int Count;
    }

    /// <summary>The key of a call made without a correlation id (the event consumer).</summary>
    public const string NoCorrelation = "";

    public Call Set(string key, Func<Call, CancellationToken, Task<HttpResponseMessage>> answer) =>
        _calls[key] = new Call { Answer = answer };

    public Call Set(Guid id, Func<Call, CancellationToken, Task<HttpResponseMessage>> answer) =>
        Set(id.ToString(), answer);

    /// <summary>Never answers; ends only when the caller's token is cancelled.</summary>
    public static async Task<HttpResponseMessage> HangUntilCancelled(Call call, CancellationToken ct)
    {
        try
        {
            await Task.Delay(Limit, ct);
        }
        catch (OperationCanceledException)
        {
            call.SawCancel = true;
            throw;
        }

        throw new InvalidOperationException("nobody cancelled the outbound call");
    }

    public static HttpResponseMessage Delivered() => new(HttpStatusCode.OK)
    {
        Content = new StringContent(
            JsonSerializer.Serialize(new { messageId = Guid.NewGuid().ToString() }), Encoding.UTF8, "application/json"),
    };

    public HttpClient CreateClient(string name) => new(new Handler(this));

    private sealed class Handler(ScriptedOutbound owner) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var key = request.Headers.TryGetValues("X-Correlation-Id", out var ids) ? ids.First() : NoCorrelation;
            if (!owner._calls.TryGetValue(key, out var call))
                return Delivered();
            Interlocked.Increment(ref call.Count);
            call.Entered.TrySetResult();
            return await call.Answer(call, ct);
        }
    }
}

/// <summary>What a host wrote to its own log, message and error together.</summary>
internal sealed class CapturedLog : ILoggerProvider, ILogger
{
    public ConcurrentQueue<string> Lines { get; } = new();

    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter) =>
        Lines.Enqueue($"{formatter(state, exception)} {exception}");

    public void Dispose()
    {
    }
}

/// <summary>The real External and Orchestrator hosts over one database, with scripted outbound calls. External's event
/// consumer is left out, so the only reader of outbox_messages is the one a test starts itself.</summary>
public sealed class GivenUpHosts : IAsyncLifetime
{
    private TestFixtures.DockerHarness _harness = null!;
    private readonly List<IAsyncDisposable> _factories = new();

    public string ConnectionString => _harness.ConnectionString;

    internal Host External { get; private set; } = null!;

    internal Host Orchestrator { get; private set; } = null!;

    internal sealed record Host(HttpClient Client, AccessLogProbe Probe, ScriptedOutbound Outbound, CapturedLog Log);

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(ConnectionString);
        External = Start(new HostOn<ExternalApiClient>(ConnectionString));
        Orchestrator = Start(new HostOn<TaskDispatcher>(ConnectionString));
    }

    private Host Start<TEntry>(HostOn<TEntry> factory) where TEntry : class
    {
        _factories.Add(factory);
        var host = new Host(factory.CreateClient(), factory.Probe, factory.Outbound, factory.Captured);
        AccessLog.AssertNotOnTheOwnersDatabase(factory.Services);
        return host;
    }

    public async Task DisposeAsync()
    {
        External?.Client.Dispose();
        Orchestrator?.Client.Dispose();
        foreach (var factory in _factories)
            await factory.DisposeAsync();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    private sealed class HostOn<TEntry>(string connectionString) : WebApplicationFactory<TEntry> where TEntry : class
    {
        public AccessLogProbe Probe { get; } = new();
        public ScriptedOutbound Outbound { get; } = new();
        public CapturedLog Captured { get; } = new();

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
                services.AddSingleton<IHttpClientFactory>(Outbound);
                services.AddSingleton<ILoggerProvider>(Captured);
                foreach (var consumer in services
                             .Where(d => d.ImplementationType == typeof(EventConsumerService)).ToList())
                {
                    services.Remove(consumer);
                }
            });
    }
}

/// <summary>The event consumer over the test database, and its rows in <c>outbox_messages</c>. The consumer sends every
/// pending row there is, so a test removes its own rows when it ends.</summary>
internal static class Consumers
{
    public static EventConsumerService New(string connectionString, ScriptedOutbound outbound)
    {
        var factory = new DbConnectionFactory(connectionString);
        return new EventConsumerService(
            factory,
            new ExternalApiClient(
                outbound, new ConfigurationBuilder().Build(), NullLogger<ExternalApiClient>.Instance),
            new DeliveryTracker(factory, NullLogger<DeliveryTracker>.Instance),
            NullLogger<EventConsumerService>.Instance);
    }

    public static async Task<Guid> SeedMessageAsync(string connectionString)
    {
        var messageId = Guid.NewGuid();
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO outbox_messages (message_id, destination, payload)
            VALUES (@id, 'external', '{"eventType":"test"}'::jsonb)
            """, conn);
        cmd.Parameters.AddWithValue("id", messageId);
        await cmd.ExecuteNonQueryAsync();
        return messageId;
    }

    public static async Task<(string Status, int Attempts, string? Error)> MessageAsync(
        string connectionString, Guid messageId)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT status, attempt_count, error_message FROM outbox_messages WHERE message_id = @id", conn);
        cmd.Parameters.AddWithValue("id", messageId);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "the message is gone");
        return (reader.GetString(0), reader.GetInt32(1), reader.IsDBNull(2) ? null : reader.GetString(2));
    }

    public static async Task WaitUntilDeliveredAsync(string connectionString, Guid messageId)
    {
        var deadline = DateTime.UtcNow + ScriptedOutbound.Limit;
        while ((await MessageAsync(connectionString, messageId)).Status != "delivered")
        {
            Assert.True(DateTime.UtcNow < deadline, "the message was never delivered");
            await Task.Delay(100);
        }
    }

    public static async Task StopAsync(EventConsumerService consumer)
    {
        using var limit = new CancellationTokenSource(ScriptedOutbound.Limit);
        await consumer.StopAsync(limit.Token);
    }

    public static async Task DeleteAsync(string connectionString, params Guid[] messageIds)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("DELETE FROM outbox_messages WHERE message_id = ANY(@ids)", conn);
        cmd.Parameters.AddWithValue("ids", messageIds);
        await cmd.ExecuteNonQueryAsync();
    }
}

/// <summary>The requests the given-up and error-text tests send, and what they read back.</summary>
internal static class GivenUp
{
    public const string SendPath = "/api/external/send";
    public const string ExecutePath = "/api/orchestrator/execute";

    public static HttpRequestMessage Send(Guid correlationId) =>
        Post(SendPath, new { eventType = "test" }, correlationId);

    /// <summary>A rule-evaluation task; <paramref name="marker"/> finds its row again.</summary>
    public static HttpRequestMessage Execute(Guid correlationId, Guid marker) =>
        Post(ExecutePath, new
        {
            taskType = "rule-evaluation",
            parameters = new
            {
                ruleId = "NORM_CHECK_37H",
                marker,
                profile = new { employeeId = "admin01", agreementCode = "AC", okVersion = "OK24" },
            },
        }, correlationId);

    public static HttpRequestMessage Get(string path, Guid correlationId)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        Authorize(request, correlationId);
        return request;
    }

    private static HttpRequestMessage Post(string path, object body, Guid correlationId)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
        };
        Authorize(request, correlationId);
        return request;
    }

    private static void Authorize(HttpRequestMessage request, Guid correlationId)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessLog.Token(
            StatsTidRoles.GlobalAdmin, AccessLog.ActorId,
            new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL")));
        request.Headers.Add("X-Correlation-Id", correlationId.ToString());
    }

    /// <summary>The caller gives up while the outbound call is waiting. Returns once the server is done with the
    /// request, and has checked that the outbound call saw the cancellation.</summary>
    public static async Task GiveUpWhileCallingOutAsync(
        GivenUpHosts.Host host, HttpRequestMessage request, Guid correlationId, ScriptedOutbound.Call call)
    {
        using var caller = new CancellationTokenSource();
        var send = host.Client.SendAsync(request, caller.Token);
        await call.Entered.Task.WaitAsync(ScriptedOutbound.Limit);
        caller.Cancel();
        await Assert.ThrowsAnyAsync<Exception>(() => send.WaitAsync(ScriptedOutbound.Limit));
        await host.Probe.For(correlationId).Ended.Task.WaitAsync(ScriptedOutbound.Limit);
        Assert.True(call.SawCancel, "the outbound call never saw the client give up: the test proved nothing");
    }

    public static async Task<AccessLine> LineAsync(GivenUpHosts hosts, GivenUpHosts.Host host, Guid correlationId) =>
        AccessLog.Single(await AccessLog.LinesAsync(host.Probe, hosts.ConnectionString, correlationId));

    public static async Task<(string Status, string? Error)> TaskRowAsync(string connectionString, Guid marker)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT status, error_message FROM orchestrator_tasks WHERE input_data->>'marker' = @m", conn);
        cmd.Parameters.AddWithValue("m", marker.ToString());
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "the task has no row");
        var row = (reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1));
        Assert.False(await reader.ReadAsync(), "the task has more than one row");
        return row;
    }
}
