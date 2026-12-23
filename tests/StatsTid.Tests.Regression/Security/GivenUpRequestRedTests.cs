using System.Net;
using System.Text.Json;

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
    /// Point 2. The final status is one of the two words a task can end with that are not success; the ruling names
    /// none, so either is accepted. <para><b>Red conditions</b> (RED): the status write uses the cancelled token, so the
    /// row stays "assigned": Assert.Contains fails, "Not found: assigned". The log line is already "cancelled" today; it
    /// also guards that the cancellation goes on after the write (mutation: swallow it and answer 422, and the line
    /// becomes "failure").</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task ExecuteGivenUpWhileDispatching_LeavesAFinalStatusAndACancelledLine()
    {
        var host = hosts.Orchestrator;
        var (id, marker) = (Guid.NewGuid(), Guid.NewGuid());
        var call = host.Outbound.Set(id, ScriptedOutbound.HangUntilCancelled);

        await GivenUp.GiveUpWhileCallingOutAsync(host, GivenUp.Execute(id, marker), id, call);

        var (status, _) = await GivenUp.TaskRowAsync(hosts.ConnectionString, marker);
        Assert.Contains(status, new[] { "failed", "cancelled" });
        var line = await GivenUp.LineAsync(hosts, host, id);
        Assert.Equal(
            ("cancelled", (int?)null, (string?)null), (line.Result, line.HttpStatus, line.Details));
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
