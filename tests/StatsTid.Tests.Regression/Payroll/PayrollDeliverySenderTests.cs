using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using StatsTid.Integrations.Payroll.Services;
using World = StatsTid.Tests.Regression.Payroll.PayrollDeliveryWorld;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S153 / TASK-15311-T (P-2, P-3, the loop; contract C5) — the background sender, against a fake payroll, turn by turn.
///
/// <para><b>In plain language.</b> A message queued for payroll must arrive, however often payroll fails, after a
/// growing pause (10 s, then twice as long each time, never more than an hour), and one person's messages arrive in
/// the order they were written. The sender must survive its own errors.</para>
///
/// <para><b>Level D, GATE.</b> Needs the sender, the queue table and the way in, which the sprint creates. Every
/// fact's mutation is in its docstring. Stored times come from the settable clock; no sleep decides "due".</para>
///
/// <para>Docker-gated (Testcontainers Postgres + full <c>init.sql</c>): CI-verified, never locally green.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class PayrollDeliverySenderTests : IAsyncLifetime
{
    private World _world = null!;

    public async Task InitializeAsync() => _world = await World.StartAsync();

    public async Task DisposeAsync() => await _world.DisposeAsync();

    /// <summary>
    /// P-2: payroll fails twice, then recovers; a new sender object between attempts stands for a restart.
    /// <b>Mutations:</b> ignore <c>next_attempt_at</c> (sent before its pause: a third request at +9 s); keep the
    /// pause at 10 s (the second <c>next_attempt_at</c>); not adding to <c>attempt_count</c> on success.
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task PayrollFailsTwiceThenRecovers_SentAfterEachPause_HeldOnce_AcrossARestart()
    {
        var id = await _world.EnqueueExportAsync("emp_retry");
        var body = (await _world.RowAsync(id)).Body;
        _world.Receiver.Fail(times: 2);
        var logger = new World.ListLogger<PayrollDeliverySender>();
        var sender = _world.Sender(logger: logger);

        Assert.Equal(DeliveryTurn.Failed, await World.TurnAsync(sender));
        var afterFirst = await _world.RowAsync(id);
        Assert.Equal(1, afterFirst.AttemptCount);
        Assert.Equal(500, afterFirst.LastStatusCode);
        Assert.Equal(World.Start, afterFirst.LastAttemptAt);
        Assert.Equal(World.Start.AddSeconds(10), afterFirst.NextAttemptAt);
        Assert.Null(afterFirst.DeliveredAt);

        _world.Clock.Now = World.Start.AddSeconds(9);
        Assert.Equal(DeliveryTurn.NothingDue, await World.TurnAsync(sender));
        Assert.Single(_world.Receiver.Requests);

        _world.Clock.Now = World.Start.AddSeconds(10);
        Assert.Equal(DeliveryTurn.Failed, await World.TurnAsync(sender));
        var afterSecond = await _world.RowAsync(id);
        Assert.Equal(2, afterSecond.AttemptCount);
        Assert.Equal(World.Start.AddSeconds(30), afterSecond.NextAttemptAt);

        // A restart: a new sender, nothing kept in memory.
        var restarted = _world.Sender(logger: logger);
        _world.Clock.Now = World.Start.AddSeconds(29);
        Assert.Equal(DeliveryTurn.NothingDue, await World.TurnAsync(restarted));
        Assert.Equal(2, _world.Receiver.Requests.Count);

        _world.Clock.Now = World.Start.AddSeconds(30);
        Assert.Equal(DeliveryTurn.Delivered, await World.TurnAsync(restarted));
        var delivered = await _world.RowAsync(id);
        Assert.Equal(World.Start.AddSeconds(30), delivered.DeliveredAt);
        Assert.Equal(3, delivered.AttemptCount);
        Assert.Equal(body, delivered.Body);
        Assert.Equal(new[] { id }, _world.Receiver.AcceptedIds);
        Assert.All(_world.Receiver.Requests, r => Assert.Equal(body, r.Body));

        // Each attempt is logged, naming the message and the employee (C5).
        Assert.True(
            logger.Entries.Count(e => e.Message.Contains(id.ToString()) && e.Message.Contains("emp_retry")) >= 3,
            "fewer than three log entries name the message and the employee");

        _world.Clock.Now = World.Start.AddHours(5);
        Assert.Equal(DeliveryTurn.NothingDue, await World.TurnAsync(restarted));
        Assert.Equal(3, _world.Receiver.Requests.Count);
    }

    /// <summary>
    /// P-2: after the n-th failed try the pause is 10 s x 2^(n-1), at most 1 hour; a try count of 40 that fails
    /// again still pauses 1 hour. <b>Mutations:</b> drop the cap, or let the doubling overflow: not 1 hour.
    /// </summary>
    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 20)]
    [InlineData(8, 2560)]
    [InlineData(9, 3600)]
    [InlineData(40, 3600)]
    [Trait("S153", "GATE")]
    public async Task AFailedTry_PausesDoubleEachTime_AtMostOneHour(int triesBefore, int pauseSeconds)
    {
        var id = await _world.EnqueueExportAsync("emp_pause");
        await _world.SetAttemptCountAsync(id, triesBefore);
        _world.Receiver.Fail();

        Assert.Equal(DeliveryTurn.Failed, await World.TurnAsync(_world.Sender()));

        var row = await _world.RowAsync(id);
        Assert.Equal(triesBefore + 1, row.AttemptCount);
        Assert.Equal(World.Start.AddSeconds(pauseSeconds), row.NextAttemptAt);
    }

    /// <summary>
    /// C5: what a failed try saves. No answer leaves no status code; the error is cut to 500 characters.
    /// <b>Mutations:</b> store the status of an earlier try; store the whole answer or exception text.
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task AFailedTry_SavesTheStatusOrNone_AndAShortError()
    {
        var id = await _world.EnqueueExportAsync("emp_error");
        var sender = _world.Sender();

        _world.Receiver.Refuse(422, new string('x', 5000));
        Assert.Equal(DeliveryTurn.Failed, await World.TurnAsync(sender));
        var refused = await _world.RowAsync(id);
        Assert.Equal(422, refused.LastStatusCode);
        Assert.True(refused.LastError is null || refused.LastError.Length <= 500, "last_error is longer than 500 characters");

        _world.Receiver.Unreachable(new string('y', 5000));
        _world.Clock.Now = World.Start.AddSeconds(10);
        Assert.Equal(DeliveryTurn.Failed, await World.TurnAsync(sender));
        var unreachable = await _world.RowAsync(id);
        Assert.Null(unreachable.LastStatusCode);
        Assert.NotNull(unreachable.LastError);
        Assert.InRange(unreachable.LastError.Length, 1, 500);
        Assert.Null(unreachable.DeliveredAt);
    }

    /// <summary>
    /// C5: each try is logged with the message id, the employee, the month, the try number and the status.
    /// <b>Mutation:</b> leave the month, the try number or the status out of the line.
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task EachTry_IsLoggedWithMessageEmployeeMonthTryNumberAndStatus()
    {
        var id = await _world.EnqueueExportAsync("emp_logged");
        var logger = new World.ListLogger<PayrollDeliverySender>();
        var sender = _world.Sender(logger: logger);
        _world.Receiver.Fail(times: 1);

        Assert.Equal(DeliveryTurn.Failed, await World.TurnAsync(sender));
        _world.Clock.Now = World.Start.AddSeconds(10);
        Assert.Equal(DeliveryTurn.Delivered, await World.TurnAsync(sender));

        // The id and the month are cut out first, so their digits cannot pass for the try number or the status.
        var lines = logger.Entries
            .Where(e => e.Message.Contains(id.ToString()) && e.Message.Contains("emp_logged"))
            .Select(e => e.Message.Replace(id.ToString(), ""))
            .ToList();
        Assert.Equal(2, lines.Count);
        Assert.All(lines, l => Assert.Contains("2026-03", l));
        var rest = lines.Select(l => l.Replace("2026-03", "")).ToList();
        Assert.Matches(@"\b1\b", rest[0]);
        Assert.Matches(@"\b500\b", rest[0]);
        Assert.Matches(@"\b2\b", rest[1]);
        Assert.Matches(@"\b200\b", rest[1]);
    }

    /// <summary>
    /// P-2: the database connection is cut after payroll has said yes and before it is saved. The turn answers
    /// <c>ConnectionLost</c>; the next sends the same text and id again, and payroll holds it once.
    /// <b>Mutation:</b> commit the "delivered" mark before sending: the cut loses the message (no second request).
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task TheConnectionCutAfterSending_SendsTheSameTextAndIdAgain_HeldOnce()
    {
        var id = await _world.EnqueueExportAsync("emp_cut");
        var body = (await _world.RowAsync(id)).Body;
        var cut = 0;
        _world.Receiver.OnAccepted = async _ => cut += await _world.CutIdleTransactionsAsync();
        var logger = new World.ListLogger<PayrollDeliverySender>();
        var sender = _world.Sender(logger: logger);

        Assert.Equal(DeliveryTurn.ConnectionLost, await World.TurnAsync(sender));

        Assert.Equal(1, cut);
        Assert.Null((await _world.RowAsync(id)).DeliveredAt);
        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning);

        Assert.Equal(DeliveryTurn.Delivered, await World.TurnAsync(sender));

        Assert.Equal(2, _world.Receiver.Requests.Count);
        Assert.All(_world.Receiver.Requests, r =>
        {
            Assert.Equal(body, r.Body);
            Assert.Equal(id, r.MessageId);
        });
        Assert.Equal(new[] { id }, _world.Receiver.AcceptedIds);
        Assert.NotNull((await _world.RowAsync(id)).DeliveredAt);
    }

    /// <summary>
    /// P-3: while A's export is refused, A's corrections are not sent, B's message is; then one call empties the
    /// queue of everything due, in order. <b>Mutations:</b> drop "no earlier undelivered": A's correction arrives
    /// first or while the export is refused; stop after one turn: the queue is not empty.
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task WhileTheFirstIsRefused_ThatEmployeesLaterOnesWait_AnotherEmployeesIsSent_ThenOneCallEmptiesTheQueue()
    {
        var export = await _world.EnqueueExportAsync("emp_a");
        var first = await _world.EnqueueCorrectionAsync("emp_a", export, 74.00m, 72.00m);
        var second = await _world.EnqueueCorrectionAsync("emp_a", export, 72.00m, 70.00m);
        var other = await _world.EnqueueExportAsync("emp_b");
        _world.Receiver.Refuse();
        var sender = _world.Sender();

        await World.SendAllAsync(sender);

        Assert.Equal(new[] { export, other }, _world.Receiver.Requests.Select(r => r.MessageId!.Value));
        Assert.Equal(new[] { other }, _world.Receiver.AcceptedIds);
        Assert.Null((await _world.RowAsync(export)).DeliveredAt);
        Assert.Equal(0, (await _world.RowAsync(first)).AttemptCount);
        Assert.Equal(0, (await _world.RowAsync(second)).AttemptCount);

        // Within the export's pause its corrections still wait, although they are due themselves.
        _world.Clock.Now = World.Start.AddSeconds(5);
        Assert.Equal(DeliveryTurn.NothingDue, await World.TurnAsync(sender));

        _world.Clock.Now = World.Start.AddSeconds(10);
        await World.SendAllAsync(sender);

        Assert.Equal(new[] { other, export, first, second }, _world.Receiver.AcceptedIds);
        foreach (var message in new[] { export, first, second, other })
            Assert.NotNull((await _world.RowAsync(message)).DeliveredAt);
    }

    /// <summary>
    /// P-3: a delivered first message is not sent again, and the due second one goes. The text is the stored one,
    /// unchanged, posted as JSON to the payroll address. <b>Mutation:</b> drop <c>delivered_at IS NULL</c>: the
    /// first is sent again and the second never.
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task ADeliveredFirstMessage_IsNotSentAgain_AndTheSecondIsSentAsStored()
    {
        var export = await _world.EnqueueExportAsync("emp_order");
        var correction = await _world.EnqueueCorrectionAsync("emp_order", export, 74.00m, 72.00m);
        var sender = _world.Sender();

        Assert.Equal(DeliveryTurn.Delivered, await World.TurnAsync(sender));
        Assert.Equal(DeliveryTurn.Delivered, await World.TurnAsync(sender));
        Assert.Equal(DeliveryTurn.NothingDue, await World.TurnAsync(sender));

        Assert.Equal(new[] { export, correction }, _world.Receiver.Requests.Select(r => r.MessageId!.Value));
        var sent = _world.Receiver.Requests[1];
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal(new Uri(World.PayrollBaseUrl + "/api/payroll/receive"), sent.Uri);
        Assert.Equal("application/json", sent.ContentType);
        Assert.Equal((await _world.RowAsync(correction)).Body, sent.Body);
        Assert.Equal(1, (await _world.RowAsync(export)).AttemptCount);
    }

    /// <summary>
    /// The loop: the first turn throws (the clock fails once), a later one delivers, and the error is logged.
    /// <b>Mutation:</b> let the exception leave <c>ExecuteAsync</c>: nothing is ever delivered.
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task TheFirstTurnThrows_TheLoopGoesOn_AndALaterTurnDelivers()
    {
        var id = await _world.EnqueueExportAsync("emp_loop");
        var clock = new FailsOnceClock(World.Start.AddSeconds(1));
        var logger = new World.ListLogger<PayrollDeliverySender>();
        using var sender = _world.Sender(logger: logger, clock: clock);

        await sender.StartAsync(CancellationToken.None);
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (_world.Receiver.AcceptedIds.Count == 0 && DateTime.UtcNow < deadline)
                await Task.Delay(100);
        }
        finally
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await sender.StopAsync(stop.Token);
        }

        Assert.True(clock.Threw, "the clock was never read, so no turn was made to fail");
        Assert.Equal(new[] { id }, _world.Receiver.AcceptedIds);
        Assert.Contains(logger.Entries, e => e.Exception?.Message == FailsOnceClock.Message);
    }

    /// <summary>
    /// Shutdown in the middle of a send: the sender stops, the message is still undelivered with no try counted, and a
    /// new sender delivers it. <b>Mutation:</b> save the interrupted send as a failed try: the count is 1.
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task ShutdownInTheMiddleOfASend_LeavesTheMessageUndelivered_AndItIsSentAgain()
    {
        var id = await _world.EnqueueExportAsync("emp_stop");
        var hold = _world.Receiver.HoldNext();
        using var sender = _world.Sender();
        await sender.StartAsync(CancellationToken.None);
        await hold.Arrived.WaitAsync(TimeSpan.FromSeconds(10));

        await sender.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(sender.ExecuteTask!.IsCompleted, "the loop is still running after shutdown");
        Assert.False(sender.ExecuteTask.IsFaulted, "shutdown ended the loop with an error");
        var row = await _world.RowAsync(id);
        Assert.Null(row.DeliveredAt);
        Assert.Equal(0, row.AttemptCount);

        Assert.Equal(DeliveryTurn.Delivered, await World.TurnAsync(_world.Sender()));
        Assert.Equal(new[] { id }, _world.Receiver.AcceptedIds);
        Assert.Equal(2, _world.Receiver.Requests.Count);
    }

    /// <summary>
    /// A refusal whose text PostgreSQL cannot store (a NUL, and a character cut in half at 500) is still a saved failed
    /// try, so the next employee's message goes out. <b>Mutation:</b> store the text as it came: the turn throws, and
    /// the same message is taken again every round.
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task ARefusalTextTheDatabaseCannotStore_IsAFailedTry_AndHoldsUpNobodyElse()
    {
        var refused = await _world.EnqueueExportAsync("emp_text");
        var other = await _world.EnqueueExportAsync("emp_next");
        _world.Receiver.Refuse(400, "a\0b" + new string('x', 496) + "\U0001F600");

        await World.SendAllAsync(_world.Sender());

        var row = await _world.RowAsync(refused);
        Assert.Equal(1, row.AttemptCount);
        Assert.Equal(400, row.LastStatusCode);
        Assert.InRange(row.LastError!.Length, 1, 500);
        Assert.Equal(new[] { other }, _world.Receiver.AcceptedIds);
    }

    /// <summary>
    /// A 302 to a page that answers 200 is a failed try with status 302, not payroll's yes (ruling 15311-c1). Sent over
    /// real HTTP with the product's own client registration. <b>Red conditions:</b> the redirect is followed and the page's
    /// 200 counts: "Expected: Failed, Actual: Delivered". <b>Mutation:</b> use another client name in the sender.
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task ARedirectToAPageThatAnswers200_IsAFailedTry()
    {
        var id = await _world.EnqueueExportAsync("emp_redirect");
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var server = builder.Build();
        server.MapPost("/api/payroll/receive", () => Results.Redirect("/login"));
        server.MapGet("/login", () => Results.Ok("please sign in"));
        await server.StartAsync();
        await using var product = new PayrollSenderNotInTestHostsTests.ProductHost();
        var sender = _world.Sender(
            clients: product.Services.GetRequiredService<IHttpClientFactory>(), payrollUrl: server.Urls.Single());

        Assert.Equal(DeliveryTurn.Failed, await World.TurnAsync(sender));

        var row = await _world.RowAsync(id);
        Assert.Null(row.DeliveredAt);
        Assert.Equal(302, row.LastStatusCode);
    }

    /// <summary>
    /// A payroll that hangs on five employees' messages, 30 s each by the clock: the healthy sixth is sent within one pass
    /// (ruling 15311-c1: whoever has been due longest goes first). <b>Red conditions:</b> ordered by number alone, the
    /// first one, due again after 10 s, is taken ahead of the sixth: "Expected: Delivered, Actual: Failed".
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task ManyHangingEmployeesAhead_AHealthyOneIsSentWithinOnePass()
    {
        const int hanging = 5;
        var ahead = new List<Guid>();
        for (var i = 0; i < hanging; i++)
            ahead.Add(await _world.EnqueueExportAsync($"emp_hang_{i}"));
        var healthy = await _world.EnqueueExportAsync("emp_healthy");
        var sender = _world.Sender(clients: new OneHandler(new HangsForSome(_world)));

        var turns = new List<DeliveryTurn>();
        for (var i = 0; i < hanging + 1; i++)
            turns.Add(await World.TurnAsync(sender));

        Assert.Equal(DeliveryTurn.Delivered, turns[^1]);
        Assert.Equal(new[] { healthy }, _world.Receiver.AcceptedIds);
        foreach (var id in ahead)
            Assert.Equal(1, (await _world.RowAsync(id)).AttemptCount);
    }

    /// <summary>
    /// While copy A holds one employee's message, copy B's single turn delivers another employee's (C5). Passes on the
    /// sender as first built. <b>Mutation:</b> remove <c>SKIP LOCKED</c>: copy B waits for A, a TimeoutException.
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task WhileAnotherCopyHoldsAMessage_TheNextEmployeesIsSent()
    {
        var held = await _world.EnqueueExportAsync("emp_held");
        var other = await _world.EnqueueExportAsync("emp_other");
        var hold = _world.Receiver.HoldNext();
        var turnA = _world.Sender().RunOneTurnAsync(CancellationToken.None);
        await hold.Arrived.WaitAsync(TimeSpan.FromSeconds(10));

        var turnB = _world.Sender().RunOneTurnAsync(CancellationToken.None);
        try
        {
            Assert.Equal(DeliveryTurn.Delivered, await turnB.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.False(turnA.IsCompleted, "copy A no longer held its message");
            Assert.Equal(new[] { other }, _world.Receiver.AcceptedIds);
        }
        finally
        {
            hold.Release();
            await Task.WhenAll(turnA, turnB).WaitAsync(TimeSpan.FromSeconds(20));
        }

        Assert.Equal(DeliveryTurn.Delivered, await turnA);
        Assert.Equal(new[] { other, held }, _world.Receiver.AcceptedIds);
    }

    /// <summary>
    /// Payroll has refused, and the host stops while the refusal's text is being read: the try is saved with its status, and
    /// the error does not blame the time limit. <b>Red conditions:</b> it says "No complete answer within 00:00:30".
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task ShutdownWhileARefusalIsRead_IsNotSavedAsATimeout()
    {
        var id = await _world.EnqueueExportAsync("emp_refusal");
        var content = new NeverEndingContent();
        using var stop = new CancellationTokenSource();
        var turn = _world.Sender(clients: new OneHandler(new RefusesWith(content))).RunOneTurnAsync(stop.Token);
        await content.ReadStarted.WaitAsync(TimeSpan.FromSeconds(10));

        await stop.CancelAsync();

        Assert.Equal(DeliveryTurn.Failed, await turn.WaitAsync(TimeSpan.FromSeconds(20)));
        var row = await _world.RowAsync(id);
        Assert.Equal(400, row.LastStatusCode);
        Assert.False(string.IsNullOrEmpty(row.LastError), "no error was saved");
        Assert.DoesNotContain("within", row.LastError);
    }

    private sealed class OneHandler(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    /// <summary>Spends the send limit on the world's clock, then gives up, for the "emp_hang_" employees; the rest reach
    /// the receiver.</summary>
    private sealed class HangsForSome(World world) : DelegatingHandler(world.Receiver.Handler)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (!(await request.Content!.ReadAsStringAsync(ct)).Contains("emp_hang_", StringComparison.Ordinal))
                return await base.SendAsync(request, ct);
            world.Clock.Now += PayrollSenderLimits.Default.Send;
            throw new TaskCanceledException("no answer");
        }
    }

    private sealed class RefusesWith(HttpContent content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = content });
    }

    /// <summary>A body whose text never comes; reading it ends only by cancellation.</summary>
    private sealed class NeverEndingContent : HttpContent
    {
        private readonly TaskCompletionSource _readStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task ReadStarted => _readStarted.Task;

        protected override async Task<Stream> CreateContentReadStreamAsync(CancellationToken cancellationToken)
        {
            _readStarted.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return Stream.Null;
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            throw new NotSupportedException();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private sealed class FailsOnceClock : TimeProvider
    {
        public const string Message = "S153: the clock fails once";
        private readonly DateTimeOffset _now;
        private int _calls;
        public FailsOnceClock(DateTimeOffset now) => _now = now;
        public bool Threw => Volatile.Read(ref _calls) > 0;
        public override DateTimeOffset GetUtcNow() =>
            Interlocked.Increment(ref _calls) == 1 ? throw new InvalidOperationException(Message) : _now;
    }
}
