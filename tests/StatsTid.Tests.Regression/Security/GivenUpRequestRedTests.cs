using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Security;
using StatsTid.Orchestrator.Contracts;
using StatsTid.Orchestrator.Services;

namespace StatsTid.Tests.Regression.Security;

/// <summary>
/// S154 TASK-15413 (rulings 5a-w1, points 1 to 3; contract K4): a request the client gives up is logged as cancelled, a
/// given-up task gets a final status, and no internal error text reaches the caller.
///
/// Docker-gated: CI-verified, never locally green.
/// </summary>
[Trait("Category", "Docker")]
public sealed class GivenUpRequestRedTests(GivenUpHosts hosts) : IClassFixture<GivenUpHosts>
{
    private const string Secret = "S154-SECRET-INNER";

    /// <summary>
    /// Point 1. <para><b>Red conditions</b> (RED): External turns the cancellation into a failed send, so the line is
    /// ("failure", 422, null): "Expected: (cancelled, null, null) Actual: (failure, 422, null)".</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task SendGivenUpWhileCallingOut_LeavesACancelledLine()
    {
        var host = hosts.External;
        var id = Guid.NewGuid();
        var call = host.Outbound.Set(id, ScriptedOutbound.HangUntilCancelled);

        await GivenUp.GiveUpWhileCallingOutAsync(host, GivenUp.Send(id), id, call);

        var line = await GivenUp.LineAsync(hosts, host, id);
        Assert.Equal(
            ("cancelled", (int?)null, (string?)null), (line.Result, line.HttpStatus, line.Details));
        Assert.Equal((AccessLog.ActorId, "POST", GivenUp.SendPath), (line.ActorId, line.HttpMethod, line.HttpPath));
    }

    /// <summary>
    /// Point 2 (ruling 5a-w1): a given-up task ends as "failed", its error text says that the caller gave up, and the
    /// request is logged as cancelled. <para><b>Red conditions</b> (RED): a status write on the request's token leaves
    /// the row "assigned": "Expected: failed, Actual: assigned". A text for an ordinary dispatch error fails
    /// Assert.Contains on "caller gave up". Swallowing the cancellation and answering 422 makes the line
    /// "failure".</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task ExecuteGivenUpWhileDispatching_LeavesAFinalStatusAndACancelledLine()
    {
        var host = hosts.Orchestrator;
        var (id, marker) = (Guid.NewGuid(), Guid.NewGuid());
        var call = host.Outbound.Set(id, ScriptedOutbound.HangUntilCancelled);

        await GivenUp.GiveUpWhileCallingOutAsync(host, GivenUp.Execute(id, marker), id, call);

        var (status, error) = await GivenUp.TaskRowAsync(hosts.ConnectionString, marker);
        Assert.Equal("failed", status);
        Assert.Contains("caller gave up", error ?? "", StringComparison.OrdinalIgnoreCase);
        var line = await GivenUp.LineAsync(hosts, host, id);
        Assert.Equal(
            ("cancelled", (int?)null, (string?)null), (line.Result, line.HttpStatus, line.Details));
    }

    /// <summary>
    /// Point 2, a task type with no dispatch route: the caller gives up while the final status is being written. The
    /// route lets no such type through (<c>OrchestratorScopeHelpers.AllowedExecuteTaskTypes</c>), so the control loop is
    /// called directly, inside the real access-log middleware, as the route calls it (422 for a task that did not
    /// complete). The row is locked when the dispatcher reports that it has no route, which is between the "assigned"
    /// write and the final one.
    /// <para><b>Red conditions</b> (RED): the no-route branch returns without looking at the token, so the line is an
    /// ordinary failed answer: "Expected: (cancelled, null) Actual: (failure, 422)". A final write on the request's
    /// token leaves the row "assigned".</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task ExecuteWithNoRouteGivenUpWhileWritingTheStatus_StoresItAndLogsCancelled()
    {
        var taskType = $"no-route-{Guid.NewGuid():N}";
        var correlationId = Guid.NewGuid();
        var factory = new DbConnectionFactory(hosts.ConnectionString);
        using var rowLock = new LockTaskRowOnWarning(hosts.ConnectionString, taskType);
        var loop = new OrchestratorControlLoop(
            new TaskDispatcher(new ScriptedOutbound(), rowLock, new ConfigurationBuilder().Build()),
            new OutputValidator(NullLogger<OutputValidator>.Instance),
            factory,
            NullLogger<OrchestratorControlLoop>.Instance);

        using var caller = new CancellationTokenSource();
        var context = new DefaultHttpContext { RequestAborted = caller.Token };
        context.Request.Method = "POST";
        context.Request.Path = GivenUp.ExecutePath;
        context.Items[CorrelationIdMiddleware.ItemKey] = correlationId;
        var log = new AuditLoggingMiddleware(
            async http =>
            {
                var task = await loop.ExecuteAsync(
                    new ExecuteRequest { TaskType = taskType, Parameters = new Dictionary<string, object>() },
                    correlationId: correlationId, ct: http.RequestAborted);
                http.Response.StatusCode = task.Status == "completed" ? 200 : 422;
            },
            NullLogger<AuditLoggingMiddleware>.Instance);

        var request = Task.Run(() => log.InvokeAsync(context, new AuditLogRepository(factory)));
        await WaitForABlockedWriteAsync("orchestrator_tasks", request);
        caller.Cancel();
        rowLock.Release();
        var error = await Record.ExceptionAsync(() => request.WaitAsync(ScriptedOutbound.Limit));

        Assert.Equal("failed", await TaskStatusAsync(taskType));
        var probe = new AccessLogProbe();
        probe.For(correlationId).Ended.TrySetResult();
        var line = AccessLog.Single(await AccessLog.LinesAsync(probe, hosts.ConnectionString, correlationId));
        Assert.Equal(("cancelled", (int?)null), (line.Result, line.HttpStatus));
        Assert.IsAssignableFrom<OperationCanceledException>(error);
    }

    /// <summary>
    /// Point 3, External. <para><b>Red conditions</b> (RED): the answer's <c>error</c> is the exception's message:
    /// Assert.DoesNotContain fails, "Sub-string found: S154-SECRET-INNER". The server-log assertion passes today
    /// (mutation: drop the exception from the error log).</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task SendThatFails_GivesTheCallerAFixedTextAndTheLogTheError()
    {
        var host = hosts.External;

        var first = await FailingSendAsync(host, $"{Secret}-one");
        var second = await FailingSendAsync(host, $"{Secret}-two");

        Assert.DoesNotContain(Secret, first.Body);
        Assert.False(string.IsNullOrWhiteSpace(first.Error), "the answer has no error text");
        Assert.Equal(first.Error, second.Error);
        Assert.Contains(host.Log.Lines, l => l.Contains($"{Secret}-one", StringComparison.Ordinal));
    }

    /// <summary>
    /// Point 3, Orchestrator. <para><b>Red conditions</b> (RED): the task's <c>errorMessage</c> is the exception's
    /// message: Assert.DoesNotContain fails, "Sub-string found: S154-SECRET-INNER".</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task ExecuteWhoseDispatchFails_GivesTheCallerAFixedTextAndTheLogTheError()
    {
        var host = hosts.Orchestrator;

        var first = await FailingExecuteAsync(host, $"{Secret}-three");
        var second = await FailingExecuteAsync(host, $"{Secret}-four");

        Assert.DoesNotContain(Secret, first.Body);
        Assert.False(string.IsNullOrWhiteSpace(first.Error), "the answer has no error text");
        Assert.Equal(first.Error, second.Error);
        Assert.Contains(host.Log.Lines, l => l.Contains($"{Secret}-three", StringComparison.Ordinal));
    }

    /// <summary>
    /// Point 3: the stored task is read back to the caller too (<c>GET /api/orchestrator/tasks/{id}</c>), so the same
    /// text must not come out there. <para><b>Red conditions</b> (RED): Assert.DoesNotContain fails, "Sub-string found:
    /// S154-SECRET-INNER". Mutation after the fix: clean only the answer of execute and store the exception's
    /// message.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task TaskReadAfterAFailedDispatch_DoesNotShowTheErrorText()
    {
        var host = hosts.Orchestrator;
        var failed = await FailingExecuteAsync(host, $"{Secret}-five");
        using var answer = JsonDocument.Parse(failed.Body);
        var taskId = answer.RootElement.GetProperty("taskId").GetGuid();

        using var response = await host.Client.SendAsync(
            GivenUp.Get($"/api/orchestrator/tasks/{taskId}", Guid.NewGuid()));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(taskId.ToString(), body);
        Assert.DoesNotContain(Secret, body);
    }

    /// <summary>
    /// The event consumer is stopped after the outside system took the event and before the row says so. The row must
    /// still be marked delivered, or the event is sent a second time at the next start. The row is locked while the send
    /// is answered; a second message, delivered by the next run, shows that the run got past the first one.
    /// <para><b>Red conditions</b> (RED): the mark uses the stop token and is cancelled: "Expected: (delivered, 1, null)
    /// Actual: (pending, 0, null)".</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task EventConsumerStoppedAfterASend_StillMarksTheEventDelivered()
    {
        var db = hosts.ConnectionString;
        var messageId = await Consumers.SeedMessageAsync(db);
        Guid? laterId = null;
        try
        {
            await using var holder = new NpgsqlConnection(db);
            await holder.OpenAsync();
            NpgsqlTransaction? rowLock = null;
            var outbound = new ScriptedOutbound();
            var call = outbound.Set(ScriptedOutbound.NoCorrelation, async (_, _) =>
            {
                rowLock = await holder.BeginTransactionAsync();
                await using var lockRow = new NpgsqlCommand(
                    "SELECT 1 FROM outbox_messages WHERE message_id = @id FOR UPDATE", holder, rowLock);
                lockRow.Parameters.AddWithValue("id", messageId);
                await lockRow.ExecuteScalarAsync();
                return ScriptedOutbound.Delivered();
            });

            using (var consumer = Consumers.New(db, outbound))
            {
                await consumer.StartAsync(CancellationToken.None);
                await WaitForABlockedWriteAsync("outbox_messages", consumer.ExecuteTask!);
                var stopping = Consumers.StopAsync(consumer);
                // A mark that listens to the stop ends the run at once. One that does not is still waiting for the
                // lock, and finishes when it is let go.
                await Task.WhenAny(stopping, Task.Delay(TimeSpan.FromSeconds(3)));
                await rowLock!.CommitAsync();
                await stopping;
                Assert.True(consumer.ExecuteTask!.IsCompleted, "the consumer did not stop");
            }

            Assert.Equal(("delivered", 1, (string?)null), await Consumers.MessageAsync(db, messageId));

            var again = outbound.Set(
                ScriptedOutbound.NoCorrelation, (_, _) => Task.FromResult(ScriptedOutbound.Delivered()));
            laterId = await Consumers.SeedMessageAsync(db);
            using var next = Consumers.New(db, outbound);
            await next.StartAsync(CancellationToken.None);
            await Consumers.WaitUntilDeliveredAsync(db, laterId.Value);
            await Consumers.StopAsync(next);

            Assert.Equal(1, again.Count);
        }
        finally
        {
            await Consumers.DeleteAsync(db, messageId, laterId ?? Guid.Empty);
        }
    }

    private async Task WaitForABlockedWriteAsync(string table, Task running)
    {
        var deadline = DateTime.UtcNow + ScriptedOutbound.Limit;
        await using var conn = new NpgsqlConnection(hosts.ConnectionString);
        await conn.OpenAsync();
        while (DateTime.UtcNow < deadline)
        {
            Assert.False(running.IsCompleted, $"the run ended before its write was blocked: {running.Exception}");
            await using var cmd = new NpgsqlCommand(
                """
                SELECT COUNT(*) FROM pg_stat_activity
                WHERE datname = current_database() AND wait_event_type = 'Lock'
                  AND query LIKE '%UPDATE ' || @table || '%'
                """, conn);
            cmd.Parameters.AddWithValue("table", table);
            if ((long)(await cmd.ExecuteScalarAsync())! > 0)
                return;
            await Task.Delay(50);
        }

        Assert.Fail($"no write to {table} ever waited for the row lock");
    }

    private async Task<string?> TaskStatusAsync(string taskType)
    {
        await using var conn = new NpgsqlConnection(hosts.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT status FROM orchestrator_tasks WHERE task_type = @t", conn);
        cmd.Parameters.AddWithValue("t", taskType);
        return (string?)await cmd.ExecuteScalarAsync();
    }

    /// <summary>The dispatcher's logger: its "no route" warning takes a row lock on the task, held until
    /// <see cref="Release"/> (or the end of the test).</summary>
    private sealed class LockTaskRowOnWarning(string connectionString, string taskType)
        : ILogger<TaskDispatcher>, IDisposable
    {
        private NpgsqlConnection? _conn;
        private NpgsqlTransaction? _tx;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel != LogLevel.Warning || _conn is not null)
                return;
            _conn = new NpgsqlConnection(connectionString);
            _conn.Open();
            _tx = _conn.BeginTransaction();
            using var cmd = new NpgsqlCommand(
                "SELECT status FROM orchestrator_tasks WHERE task_type = @t FOR UPDATE", _conn, _tx);
            cmd.Parameters.AddWithValue("t", taskType);
            Assert.Equal("assigned", cmd.ExecuteScalar());
        }

        public void Release()
        {
            _tx?.Commit();
            _tx?.Dispose();
            _tx = null;
        }

        public void Dispose()
        {
            _tx?.Dispose();
            _conn?.Dispose();
        }
    }

    private static Task<(string Body, string? Error)> FailingSendAsync(GivenUpHosts.Host host, string secret)
    {
        var id = Guid.NewGuid();
        Throwing(host, id, secret);
        return AnswerAsync(host, GivenUp.Send(id), "error");
    }

    private static Task<(string Body, string? Error)> FailingExecuteAsync(GivenUpHosts.Host host, string secret)
    {
        var id = Guid.NewGuid();
        Throwing(host, id, secret);
        return AnswerAsync(host, GivenUp.Execute(id, Guid.NewGuid()), "errorMessage");
    }

    private static void Throwing(GivenUpHosts.Host host, Guid id, string secret) =>
        host.Outbound.Set(id, (_, _) => throw new HttpRequestException(secret, new InvalidOperationException(secret)));

    private static async Task<(string Body, string? Error)> AnswerAsync(
        GivenUpHosts.Host host, HttpRequestMessage request, string errorProperty)
    {
        using var response = await host.Client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using var json = JsonDocument.Parse(body);
        return (body, json.RootElement.GetProperty(errorProperty).GetString());
    }
}
