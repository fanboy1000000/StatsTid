using System.Net;
using System.Text;
using System.Text.Json;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S153 / TASK-15311-T (plan "Tests"; REF section 3) — the payroll system as a test sees it: the other end of
/// <c>POST /api/payroll/receive</c>, in memory, with no database and no product type. Also used by 15313-T.
///
/// <para><b>What it does like the real receiver.</b> It remembers message ids: a body with a known
/// <c>messageId</c> is answered "already received" and changes nothing; checking and storing happen under one lock
/// (C6). A body without <c>messageId</c> is always stored. It keeps totals per key (REF section 3): an export's
/// lines are added together per key; a correction line's "corrected" figures are the NEW TOTAL for its key, and
/// 0 hours with 0 amount means the key is gone.</para>
///
/// <para><b>Members.</b>
/// <list type="bullet">
/// <item><see cref="ClientFactory"/> / <see cref="Handler"/>: give the factory to the code that sends.</item>
/// <item><see cref="Requests"/>: every request in arrival order, refused and held ones included.</item>
/// <item><see cref="AcceptedIds"/>: the ids stored, in the order stored, each once. <see cref="AcceptedBodies"/>: the stored texts.</item>
/// <item><see cref="Totals"/>: what payroll holds for one employee, per <see cref="LineKey"/>.</item>
/// <item><see cref="Refuse"/> (4xx, not stored), <see cref="Fail"/> (500, not stored), <see cref="Unreachable"/>
/// (no answer at all: <see cref="HttpRequestException"/>), <see cref="Hang"/> (never answers; ends only when the
/// caller cancels), each for the next <c>times</c> requests.</item>
/// <item><see cref="HoldNext"/>: the next request answers LATE. It is held until <see cref="Hold.Release"/>,
/// either before anything is stored (the sender stalled before payroll saw it) or after storing (the "yes" is
/// late).</item>
/// <item><see cref="OnAccepted"/>: run after a request is stored and before its answer goes back.</item>
/// </list>
/// </para>
/// </summary>
internal sealed class FakePayrollReceiver
{
    /// <summary>The five key fields of REF section 3, with the employee.</summary>
    internal sealed record LineKey(
        string EmployeeId, string WageType, DateOnly PeriodStart, DateOnly PeriodEnd, string OkVersion, string? SourceTimeType);

    internal sealed record Total(decimal Hours, decimal Amount);

    internal sealed record Request(HttpMethod Method, Uri? Uri, string? ContentType, string Body, Guid? MessageId);

    /// <summary>One held request. <see cref="Arrived"/> completes when it reaches the receiver.</summary>
    internal sealed class Hold
    {
        private readonly TaskCompletionSource _arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Hold(bool afterStoring) => AfterStoring = afterStoring;

        public bool AfterStoring { get; }
        public Task Arrived => _arrived.Task;
        public void Release() => _released.TrySetResult();

        internal Task WaitAsync(CancellationToken ct)
        {
            _arrived.TrySetResult();
            return _released.Task.WaitAsync(ct);
        }
    }

    private enum Behaviour { Refuse, Fail, Unreachable, Hang }

    private sealed record Planned(Behaviour Behaviour, int Status, string Body);

    private readonly object _gate = new();
    private readonly Queue<Planned> _planned = new();
    private readonly Queue<Hold> _holds = new();
    private readonly List<Request> _requests = new();
    private readonly List<Guid> _acceptedIds = new();
    private readonly List<string> _acceptedBodies = new();
    private readonly HashSet<Guid> _known = new();
    private readonly Dictionary<LineKey, Total> _totals = new();

    public FakePayrollReceiver()
    {
        Handler = new ReceiverHandler(this);
        ClientFactory = new Factory(Handler);
    }

    public HttpMessageHandler Handler { get; }
    public IHttpClientFactory ClientFactory { get; }
    public Func<Request, Task>? OnAccepted { get; set; }

    public IReadOnlyList<Request> Requests { get { lock (_gate) return _requests.ToList(); } }
    public IReadOnlyList<Guid> AcceptedIds { get { lock (_gate) return _acceptedIds.ToList(); } }
    public IReadOnlyList<string> AcceptedBodies { get { lock (_gate) return _acceptedBodies.ToList(); } }

    public IReadOnlyDictionary<LineKey, Total> Totals(string employeeId)
    {
        lock (_gate)
            return _totals.Where(t => t.Key.EmployeeId == employeeId).ToDictionary(t => t.Key, t => t.Value);
    }

    public void Refuse(int status = 400, string body = "refused", int times = 1) =>
        Plan(new Planned(Behaviour.Refuse, status, body), times);

    public void Fail(int times = 1) => Plan(new Planned(Behaviour.Fail, 500, "failed"), times);

    public void Unreachable(string message = "payroll cannot be reached", int times = 1) =>
        Plan(new Planned(Behaviour.Unreachable, 0, message), times);

    public void Hang(int times = 1) => Plan(new Planned(Behaviour.Hang, 0, string.Empty), times);

    public Hold HoldNext(bool afterStoring = false)
    {
        var hold = new Hold(afterStoring);
        lock (_gate) _holds.Enqueue(hold);
        return hold;
    }

    private void Plan(Planned planned, int times)
    {
        lock (_gate)
            for (var i = 0; i < times; i++)
                _planned.Enqueue(planned);
    }

    private async Task<HttpResponseMessage> ReceiveAsync(HttpRequestMessage message, CancellationToken ct)
    {
        var body = message.Content is null ? string.Empty : await message.Content.ReadAsStringAsync(ct);
        var request = new Request(
            message.Method, message.RequestUri, message.Content?.Headers.ContentType?.MediaType, body, MessageIdOf(body));

        Planned? planned;
        Hold? hold;
        lock (_gate)
        {
            _requests.Add(request);
            _planned.TryDequeue(out planned);
            _holds.TryDequeue(out hold);
        }

        if (hold is { AfterStoring: false })
            await hold.WaitAsync(ct);

        switch (planned?.Behaviour)
        {
            case Behaviour.Refuse:
            case Behaviour.Fail:
                return new HttpResponseMessage((HttpStatusCode)planned.Status) { Content = new StringContent(planned.Body) };
            case Behaviour.Unreachable:
                throw new HttpRequestException(planned.Body);
            case Behaviour.Hang:
                await Task.Delay(Timeout.Infinite, ct);
                break;
        }

        var alreadyReceived = !Store(request);

        if (hold is { AfterStoring: true })
            await hold.WaitAsync(ct);
        if (!alreadyReceived && OnAccepted is { } hook)
            await hook(request);

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { success = true, alreadyReceived }), Encoding.UTF8, "application/json"),
        };
    }

    /// <summary>Check and store in one step. False for a known id.</summary>
    private bool Store(Request request)
    {
        lock (_gate)
        {
            if (request.MessageId is { } id)
            {
                if (!_known.Add(id))
                    return false;
                _acceptedIds.Add(id);
            }

            _acceptedBodies.Add(request.Body);
            Apply(request.Body);
            return true;
        }
    }

    private void Apply(string body)
    {
        using var document = JsonDocument.Parse(body);
        if (document.RootElement.ValueKind != JsonValueKind.Object
            || !document.RootElement.TryGetProperty("lines", out var lines))
            return;

        var isCorrection = document.RootElement.TryGetProperty("kind", out var kind) && kind.GetString() == "CORRECTION";
        var exported = new Dictionary<LineKey, Total>();
        foreach (var line in lines.EnumerateArray())
        {
            var key = new LineKey(
                line.GetProperty("employeeId").GetString()!,
                line.GetProperty("wageType").GetString()!,
                DateOnly.Parse(line.GetProperty("periodStart").GetString()!, System.Globalization.CultureInfo.InvariantCulture),
                DateOnly.Parse(line.GetProperty("periodEnd").GetString()!, System.Globalization.CultureInfo.InvariantCulture),
                line.GetProperty("okVersion").GetString()!,
                line.TryGetProperty("sourceTimeType", out var type) ? type.GetString() : null);

            if (isCorrection)
            {
                var total = new Total(line.GetProperty("correctedHours").GetDecimal(), line.GetProperty("correctedAmount").GetDecimal());
                if (total.Hours == 0m && total.Amount == 0m)
                    _totals.Remove(key);
                else
                    _totals[key] = total;
            }
            else
            {
                var soFar = exported.GetValueOrDefault(key) ?? new Total(0m, 0m);
                exported[key] = new Total(
                    soFar.Hours + line.GetProperty("hours").GetDecimal(), soFar.Amount + line.GetProperty("amount").GetDecimal());
            }
        }

        foreach (var (key, total) in exported)
            _totals[key] = total;
    }

    private static Guid? MessageIdOf(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("messageId", out var id)
                && id.TryGetGuid(out var value)
                    ? value
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed class ReceiverHandler : HttpMessageHandler
    {
        private readonly FakePayrollReceiver _receiver;
        public ReceiverHandler(FakePayrollReceiver receiver) => _receiver = receiver;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _receiver.ReceiveAsync(request, cancellationToken);
    }

    private sealed class Factory : IHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;
        public Factory(HttpMessageHandler handler) => _handler = handler;
        public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
    }
}
