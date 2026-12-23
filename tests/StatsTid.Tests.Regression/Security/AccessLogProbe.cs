using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Security;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Tests.Regression.Security;

/// <summary>The error type the probe throws for an ordinary crash. Its short name is what the access log must hold
/// (SEC-080), and no product code can produce it.</summary>
internal sealed class AccessLogProbeException(string message) : Exception(message);

/// <summary>
/// SEC-080 / S154 C-10 to C-12: a startup filter that puts test endpoints AFTER a real host's own pipeline, on paths no
/// route has. A request to one of them runs through the host's correlation, authentication, authorization and access-log
/// middleware exactly as any request does, and then misbehaves on purpose. The filter also wraps the whole pipeline from
/// the outside, so a test can wait until the server has finished with a request (the access log is written by then)
/// instead of guessing with a delay.
/// </summary>
internal sealed class AccessLogProbe : IStartupFilter
{
    public const string Prefix = "/__access-log-probe";

    /// <summary>Thrown as the message of every probe error. It must never reach the log.</summary>
    public const string Marker = "S154-SECRET-MESSAGE";

    /// <summary>The status a crash after the start of the answer had already sent.</summary>
    public const int StartedStatus = 207;

    public const string ManifestHeader = "X-Probe-Manifest";

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<Guid, Gate> _gates = new();

    public sealed class Gate
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ClientHasHeaders { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Whether <c>RequestAborted</c> had fired at the moment the probe threw.</summary>
        public bool? AbortedAtThrow { get; set; }
    }

    public Gate For(Guid correlationId) => _gates.GetOrAdd(correlationId, _ => new Gate());

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (context, rest) =>
        {
            var gate = GateOf(context);
            try
            {
                await rest(context);
            }
            finally
            {
                gate?.Ended.TrySetResult();
            }
        });
        next(app);
        app.Use(async (context, rest) =>
        {
            if (!context.Request.Path.StartsWithSegments(Prefix, out var scenario) || GateOf(context) is not { } gate)
            {
                await rest(context);
                return;
            }

            await RunAsync(context, scenario.Value!.TrimStart('/'), gate);
        });
    };

    private Gate? GateOf(HttpContext context) =>
        Guid.TryParse(context.Request.Headers["X-Correlation-Id"].FirstOrDefault(), out var id) ? For(id) : null;

    private static async Task RunAsync(HttpContext context, string scenario, Gate gate)
    {
        gate.Entered.TrySetResult();
        switch (scenario)
        {
            case "ok":
            case "logfail-ok":
                await context.Response.WriteAsync("ok");
                return;

            case "crash":
            case "logfail-crash":
                context.Response.StatusCode = StatusCodes.Status202Accepted; // set, not sent
                throw Throwing(context, gate, new AccessLogProbeException(Marker));

            case "crash-manifest":
                context.Items[AuditLoggingMiddleware.ManifestIdItemKey] =
                    Guid.Parse(context.Request.Headers[ManifestHeader].First()!);
                throw Throwing(context, gate, new AccessLogProbeException(Marker));

            case "crash-started":
                await StartAnswerAsync(context, gate);
                throw Throwing(context, gate, new AccessLogProbeException(Marker));

            case "timeout":
                throw Throwing(context, gate, new TaskCanceledException(Marker));

            case "timeout-started":
                await StartAnswerAsync(context, gate);
                throw Throwing(context, gate, new TaskCanceledException(Marker));

            case "client-gone":
                await WaitForAbortAsync(context, gate);
                return;

            case "client-gone-started":
                context.Response.StatusCode = StartedStatus;
                await context.Response.WriteAsync("partial");
                await context.Response.Body.FlushAsync();
                await WaitForAbortAsync(context, gate);
                return;

            case "client-gone-broken-connection":
                try
                {
                    await WaitForAbortAsync(context, gate);
                }
                catch (OperationCanceledException)
                {
                    throw Throwing(context, gate, new IOException(Marker));
                }

                return;

            default:
                throw new InvalidOperationException($"unknown probe scenario '{scenario}'");
        }
    }

    private static Exception Throwing(HttpContext context, Gate gate, Exception error)
    {
        gate.AbortedAtThrow = context.RequestAborted.IsCancellationRequested;
        return error;
    }

    private static async Task StartAnswerAsync(HttpContext context, Gate gate)
    {
        context.Response.StatusCode = StartedStatus;
        await context.Response.WriteAsync("partial");
        await context.Response.Body.FlushAsync();
        await gate.ClientHasHeaders.Task.WaitAsync(Limit);
    }

    private static async Task WaitForAbortAsync(HttpContext context, Gate gate)
    {
        try
        {
            await Task.Delay(Limit, context.RequestAborted);
        }
        catch (OperationCanceledException)
        {
            gate.AbortedAtThrow = true;
            throw;
        }

        throw new InvalidOperationException("the client never gave up");
    }
}

/// <summary>One <c>audit_log</c> row, with <c>Json</c> holding every column of it as text.</summary>
internal sealed record AccessLine(
    string Result, int? HttpStatus, string? Details, string? ActorId, string? ActorRole, string? HttpMethod,
    string? HttpPath, string Json);

/// <summary>The requests and the assertions the two access-log classes share.</summary>
internal static class AccessLog
{
    public const string SigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";
    public const string ActorId = "accesslog_actor";
    private const string BodyMarker = "S154-SECRET-BODY";
    private const string QueryMarker = "S154-SECRET-QUERY";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    public static string Token(string role, string employeeId = ActorId, params RoleScope[] scopes) =>
        new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = SigningKey,
            ExpirationMinutes = 60,
        }).GenerateToken(
            employeeId: employeeId, name: employeeId, role: role, agreementCode: "AC",
            orgId: null, scopes: scopes.Length == 0 ? null : scopes);

    /// <summary>A POST carrying a secret in its address and in its body; neither may reach the log.</summary>
    public static HttpRequestMessage ProbeRequest(string scenario, Guid correlationId)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"{AccessLogProbe.Prefix}/{scenario}?q={QueryMarker}")
        {
            Content = new StringContent($"{{\"x\":\"{BodyMarker}\"}}", Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(StatsTidRoles.GlobalAdmin));
        request.Headers.Add("X-Correlation-Id", correlationId.ToString());
        return request;
    }

    /// <summary>Every host must run on the test's own database: no host here may fall back to port 5432.</summary>
    public static void AssertNotOnTheOwnersDatabase(IServiceProvider services)
    {
        using var conn = services.GetRequiredService<DbConnectionFactory>().Create();
        Assert.NotEqual(5432, new NpgsqlConnectionStringBuilder(conn.ConnectionString).Port);
    }

    /// <summary>
    /// The crash reached the caller as it did before the log was added (C-10, the error is thrown on unchanged). A host
    /// in Development answers 500 with the error on its developer page; a host in Production lets the error reach the
    /// test client.
    /// </summary>
    public static async Task AssertCrashReachesCallerAsync(
        HttpClient client, HttpRequestMessage request, bool developmentHost)
    {
        if (developmentHost)
        {
            using var response = await client.SendAsync(request).WaitAsync(Limit);
            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.Contains(AccessLogProbe.Marker, await response.Content.ReadAsStringAsync());
            return;
        }

        var thrown = await Assert.ThrowsAnyAsync<Exception>(() => client.SendAsync(request).WaitAsync(Limit));
        Assert.Contains(AccessLogProbe.Marker, thrown.ToString());
    }

    /// <summary>The answer had started with <see cref="AccessLogProbe.StartedStatus"/>: the caller has that status and
    /// then a broken body.</summary>
    public static async Task AssertBrokenStartedAnswerAsync(
        AccessLogProbe probe, HttpClient client, HttpRequestMessage request, Guid correlationId)
    {
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).WaitAsync(Limit);
        Assert.Equal(AccessLogProbe.StartedStatus, (int)response.StatusCode);
        probe.For(correlationId).ClientHasHeaders.TrySetResult();
        await Assert.ThrowsAnyAsync<Exception>(() => response.Content.ReadAsStringAsync().WaitAsync(Limit));
    }

    /// <summary>The caller gives up while the request is being handled, before any answer.</summary>
    public static async Task GiveUpBeforeTheAnswerAsync(
        AccessLogProbe probe, HttpClient client, HttpRequestMessage request, Guid correlationId)
    {
        using var caller = new CancellationTokenSource();
        var send = client.SendAsync(request, caller.Token);
        await probe.For(correlationId).Entered.Task.WaitAsync(Limit);
        caller.Cancel();
        // Which exception the test client sees depends on how the server ends the request; that the server saw the
        // client go is asserted by the caller of this method (AbortedAtThrow).
        await Assert.ThrowsAnyAsync<Exception>(() => send.WaitAsync(Limit));
    }

    /// <summary>The caller gives up after it has the status and the first bytes.</summary>
    public static async Task GiveUpAfterTheAnswerStartedAsync(HttpClient client, HttpRequestMessage request)
    {
        var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).WaitAsync(Limit);
        Assert.Equal(AccessLogProbe.StartedStatus, (int)response.StatusCode);
        response.Dispose();
    }

    /// <summary>The lines of one request. Waits until the server is done with the request, then (only for a log that
    /// is not awaited) up to five seconds more for a first line.</summary>
    public static async Task<List<AccessLine>> LinesAsync(
        AccessLogProbe probe, string connectionString, Guid correlationId)
    {
        await probe.For(correlationId).Ended.Task.WaitAsync(Limit);
        var lines = await ReadAsync(connectionString, correlationId);
        for (var i = 0; lines.Count == 0 && i < 10; i++)
        {
            await Task.Delay(500);
            lines = await ReadAsync(connectionString, correlationId);
        }

        return lines;
    }

    private static async Task<List<AccessLine>> ReadAsync(string connectionString, Guid correlationId)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT result, http_status, details::text, actor_id, actor_role, http_method, http_path, row_to_json(a)::text
            FROM audit_log a WHERE correlation_id = @c
            """, conn);
        cmd.Parameters.AddWithValue("c", correlationId);
        var lines = new List<AccessLine>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            string? Text(int i) => reader.IsDBNull(i) ? null : reader.GetString(i);
            lines.Add(new AccessLine(
                reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetInt32(1), Text(2), Text(3), Text(4),
                Text(5), Text(6), reader.GetString(7)));
        }

        return lines;
    }

    public static AccessLine Single(List<AccessLine> lines)
    {
        Assert.True(lines.Count == 1, $"expected 1 line, actual {lines.Count}");
        return lines[0];
    }

    /// <summary>A crash line (K4): failure, the status, the short type name, and nothing secret.</summary>
    public static void AssertCrashLine(
        List<AccessLine> lines, int status, string scenario, string errorType, Guid? manifestId = null)
    {
        var line = Single(lines);
        Assert.Equal("failure", line.Result);
        Assert.Equal(status, line.HttpStatus);
        var expected = new Dictionary<string, string> { ["error"] = errorType };
        if (manifestId is { } id)
            expected["manifest_id"] = id.ToString();
        Assert.NotNull(line.Details);
        Assert.Equal(expected, JsonSerializer.Deserialize<Dictionary<string, string>>(line.Details!));
        AssertWhoAndWhat(line, scenario);
    }

    /// <summary>A given-up line (K4): cancelled, no status unless one was sent, no details.</summary>
    public static void AssertCancelledLine(List<AccessLine> lines, int? status, string scenario)
    {
        var line = Single(lines);
        Assert.Equal("cancelled", line.Result);
        Assert.Equal(status, line.HttpStatus);
        Assert.Null(line.Details);
        AssertWhoAndWhat(line, scenario);
    }

    private static void AssertWhoAndWhat(AccessLine line, string scenario)
    {
        Assert.Equal(ActorId, line.ActorId);
        Assert.Equal(StatsTidRoles.GlobalAdmin, line.ActorRole);
        Assert.Equal("POST", line.HttpMethod);
        Assert.Equal($"{AccessLogProbe.Prefix}/{scenario}", line.HttpPath);
        Assert.DoesNotContain(AccessLogProbe.Marker, line.Json);
        Assert.DoesNotContain(BodyMarker, line.Json);
        Assert.DoesNotContain(QueryMarker, line.Json);
    }
}
