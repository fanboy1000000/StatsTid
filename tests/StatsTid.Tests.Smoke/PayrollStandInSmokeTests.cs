using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace StatsTid.Tests.Smoke;

/// <summary>
/// S153 / TASK-15311-T (P-8; contract C6) — the stand-in payroll (<c>docker/mock-payroll</c>) alone.
///
/// <para><b>Why, in plain language.</b> The sender delivers "at least once": when the answer to a message is lost, it
/// sends the same message again with the same id. That is only safe if the receiver knows the id and stores it once,
/// also when the two copies arrive at the same moment.</para>
///
/// <para><b>No database.</b> The stand-in runs alone, so these three facts also run against a plain process
/// (<c>dotnet run --project docker/mock-payroll --no-launch-profile --urls http://localhost:PORT</c>); the address is
/// read from <c>STATSTID_SMOKE_MOCK_PAYROLL_URL</c>, else <c>http://localhost:5600</c> (the compose stack). The
/// stand-in keeps what it got until it restarts, so every fact counts only its own fresh ids.</para>
/// </summary>
public sealed class PayrollStandInSmokeTests
{
    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(30) };

    private static readonly string Url =
        Environment.GetEnvironmentVariable("STATSTID_SMOKE_MOCK_PAYROLL_URL") ?? "http://localhost:5600";

    /// <summary>
    /// <b>Red conditions:</b> today the stand-in stores every body, so the second post is held too: "Assert.Equal()
    /// Failure: Expected: 1, Actual: 2". The same if the id check is removed.
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task ARepeatedMessageId_IsHeldOnce_AndAnsweredAsAlreadyReceived()
    {
        var body = Message(Guid.NewGuid());

        var first = await PostAsync(body);
        var second = await PostAsync(body);

        Assert.Equal(1, await HeldAsync(body.messageId));
        Assert.False(first.GetProperty("alreadyReceived").GetBoolean());
        Assert.True(second.GetProperty("alreadyReceived").GetBoolean());
        Assert.True(second.GetProperty("success").GetBoolean());
    }

    /// <summary>
    /// <b>Red conditions:</b> today both copies are stored: "Assert.Equal() Failure: Expected: 1, Actual: 2".
    /// <b>Mutation</b> for the finished stand-in: check and store without the lock, with a 50 ms wait between them, so
    /// two posts at once are stored twice every time. Five ids, so one lucky ordering cannot pass it.
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task TheSameMessageIdTwiceAtOnce_IsHeldOnce()
    {
        for (var round = 0; round < 5; round++)
        {
            var body = Message(Guid.NewGuid());

            var answers = await Task.WhenAll(PostAsync(body), PostAsync(body));

            Assert.Equal(1, await HeldAsync(body.messageId));
            Assert.Single(answers, a => !a.GetProperty("alreadyReceived").GetBoolean());
        }
    }

    /// <summary>
    /// GUARD (passes today). <b>Mutation:</b> treat a body without a <c>messageId</c> as one shared id, or refuse it:
    /// the second post is dropped or not 200.
    /// </summary>
    [Fact]
    [Trait("S153", "GUARD")]
    public async Task ABodyWithoutAMessageId_IsAlwaysStored()
    {
        var marker = "standin-" + Guid.NewGuid().ToString("N");
        var body = new { employeeId = marker, wageType = "SLS_0110", hours = 37.0m };

        var first = await PostAsync(body);
        var second = await PostAsync(body);

        Assert.True(first.GetProperty("success").GetBoolean());
        Assert.True(second.GetProperty("success").GetBoolean());
        var held = await ReceivedAsync();
        Assert.Equal(2, held.Count(e => e.TryGetProperty("employeeId", out var id) && id.GetString() == marker));
    }

    private static (Guid messageId, object body) Message(Guid id) => (id, new
    {
        messageId = id,
        kind = "EXPORT",
        exportId = id,
        lines = Array.Empty<object>(),
        exportedAt = new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc),
    });

    private Task<JsonElement> PostAsync((Guid messageId, object body) message) => PostAsync(message.body);

    private async Task<JsonElement> PostAsync(object body)
    {
        var response = await _client.PostAsJsonAsync($"{Url}/api/payroll/receive", body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<List<JsonElement>> ReceivedAsync()
    {
        var all = await _client.GetFromJsonAsync<JsonElement>($"{Url}/api/payroll/received");
        return all.EnumerateArray().ToList();
    }

    private async Task<int> HeldAsync(Guid messageId) =>
        (await ReceivedAsync()).Count(e =>
            e.TryGetProperty("messageId", out var id) && id.TryGetGuid(out var value) && value == messageId);
}
