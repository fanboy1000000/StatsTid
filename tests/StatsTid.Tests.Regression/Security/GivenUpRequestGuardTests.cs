using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.Integrations.External.Services;

namespace StatsTid.Tests.Regression.Security;

/// <summary>
/// S154 TASK-15413: what must not change while given-up requests are fixed. A failed or timed-out call with the client
/// still there is a failed send, not a cancellation (ruling 5a-w1, point 1; contract K4), and the event consumer that
/// shares External's client leaves an event it was sending at shutdown to be sent again.
///
/// Docker-gated: CI-verified, never locally green.
/// </summary>
[Trait("Category", "Docker")]
public sealed class GivenUpRequestGuardTests(GivenUpHosts hosts) : IClassFixture<GivenUpHosts>
{
    /// <summary>
    /// <para><b>Guard</b>: mutation: answer a failed send with anything but 422 (for example let the error escape, which
    /// gives 500 and a line with 500).</para>
    /// </summary>
    [Theory]
    [InlineData("refused")]
    [InlineData("unreachable")]
    [Trait("S154", "GUARD")]
    public async Task SendWhoseOutboundCallFails_Is422WithAFailureLine(string how)
    {
        var host = hosts.External;
        var id = Guid.NewGuid();
        host.Outbound.Set(id, (_, _) => how == "refused"
            ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent("refused"),
            })
            : throw new HttpRequestException("unreachable"));

        await AssertFailedSendAsync(host, id);
    }

    /// <summary>
    /// K4: a cancellation error while the client is connected is a failure, not "cancelled".
    /// <para><b>Guard</b>: mutation: rethrow every <c>OperationCanceledException</c> in External's client without asking
    /// whether the request's token was cancelled. The send then ends in a 500 (or the error reaches the test) and the
    /// line says 500.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GUARD")]
    public async Task SendThatTimesOutWithTheClientConnected_IsAFailedSend()
    {
        var host = hosts.External;
        var id = Guid.NewGuid();
        host.Outbound.Set(id, (_, _) => throw new TaskCanceledException("the outbound call timed out"));

        await AssertFailedSendAsync(host, id);
    }

    /// <summary>
    /// The same for a dispatch of the Orchestrator: a failed task, 422, a failure line.
    /// <para><b>Guard</b>: mutation: treat every <c>OperationCanceledException</c> in the control loop as the client
    /// giving up (write the status, rethrow). The answer is then 500, or the error reaches the test.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GUARD")]
    public async Task ExecuteWhoseDispatchTimesOutWithTheClientConnected_IsAFailedTask()
    {
        var host = hosts.Orchestrator;
        var (id, marker) = (Guid.NewGuid(), Guid.NewGuid());
        host.Outbound.Set(id, (_, _) => throw new TaskCanceledException("the dispatch timed out"));

        using var response = await host.Client.SendAsync(GivenUp.Execute(id, marker));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("failed", (await GivenUp.TaskRowAsync(hosts.ConnectionString, marker)).Status);
        var line = await GivenUp.LineAsync(hosts, host, id);
        Assert.Equal(("failure", (int?)422), (line.Result, line.HttpStatus));
    }

    /// <summary>
    /// When the event consumer's own token is cancelled during a send, it stops and leaves the event as it was: still
    /// pending, no attempt counted, no error. The next run sends it.
    /// <para><b>Guard</b>: mutation: record the interrupted send with <c>CancellationToken.None</c> (the pattern of the
    /// task row, applied here). The row is then "failed" with 1 attempt, and shutdowns would move an event towards
    /// dead_letter.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GUARD")]
    public async Task EventConsumerStoppedDuringASend_LeavesTheEventToBeSentAgain()
    {
        var messageId = Guid.NewGuid();
        await using (var conn = new NpgsqlConnection(hosts.ConnectionString))
        {
            await conn.OpenAsync();
            await using var insert = new NpgsqlCommand(
                """
                INSERT INTO outbox_messages (message_id, destination, payload)
                VALUES (@id, 'external', '{"eventType":"test"}'::jsonb)
                """, conn);
            insert.Parameters.AddWithValue("id", messageId);
            await insert.ExecuteNonQueryAsync();
        }

        var outbound = new ScriptedOutbound();
        var call = outbound.Set(ScriptedOutbound.NoCorrelation, ScriptedOutbound.HangUntilCancelled);

        using (var consumer = Consumer(outbound))
        {
            await consumer.StartAsync(CancellationToken.None);
            await call.Entered.Task.WaitAsync(ScriptedOutbound.Limit);
            using var limit = new CancellationTokenSource(ScriptedOutbound.Limit);
            await consumer.StopAsync(limit.Token);

            Assert.True(consumer.ExecuteTask!.IsCompleted, "the consumer did not stop");
            Assert.False(consumer.ExecuteTask.IsFaulted, consumer.ExecuteTask.Exception?.ToString());
        }

        Assert.True(call.SawCancel, "the send never saw the stop: the test proved nothing");
        Assert.Equal(1, call.Count);
        Assert.Equal(("pending", 0, (string?)null), await MessageAsync(messageId));

        var again = outbound.Set(ScriptedOutbound.NoCorrelation, (_, _) => Task.FromResult(ScriptedOutbound.Delivered()));
        using var next = Consumer(outbound);
        await next.StartAsync(CancellationToken.None);
        await again.Entered.Task.WaitAsync(ScriptedOutbound.Limit);
        var deadline = DateTime.UtcNow + ScriptedOutbound.Limit;
        while ((await MessageAsync(messageId)).Status != "delivered" && DateTime.UtcNow < deadline)
            await Task.Delay(100);
        using var stop = new CancellationTokenSource(ScriptedOutbound.Limit);
        await next.StopAsync(stop.Token);

        Assert.Equal(("delivered", 1, (string?)null), await MessageAsync(messageId));
    }

    private EventConsumerService Consumer(ScriptedOutbound outbound)
    {
        var factory = new DbConnectionFactory(hosts.ConnectionString);
        return new EventConsumerService(
            factory,
            new ExternalApiClient(
                outbound, new ConfigurationBuilder().Build(), NullLogger<ExternalApiClient>.Instance),
            new DeliveryTracker(factory, NullLogger<DeliveryTracker>.Instance),
            NullLogger<EventConsumerService>.Instance);
    }

    private async Task<(string Status, int Attempts, string? Error)> MessageAsync(Guid messageId)
    {
        await using var conn = new NpgsqlConnection(hosts.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT status, attempt_count, error_message FROM outbox_messages WHERE message_id = @id", conn);
        cmd.Parameters.AddWithValue("id", messageId);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "the message is gone");
        return (reader.GetString(0), reader.GetInt32(1), reader.IsDBNull(2) ? null : reader.GetString(2));
    }

    private async Task AssertFailedSendAsync(GivenUpHosts.Host host, Guid correlationId)
    {
        using var response = await host.Client.SendAsync(GivenUp.Send(correlationId));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using var json = JsonDocument.Parse(body);
        Assert.False(json.RootElement.GetProperty("success").GetBoolean());
        var line = await GivenUp.LineAsync(hosts, host, correlationId);
        Assert.Equal(("failure", (int?)422, (string?)null), (line.Result, line.HttpStatus, line.Details));
    }
}
