using Microsoft.Extensions.Logging;
using StatsTid.Integrations.Payroll.Services;
using World = StatsTid.Tests.Regression.Payroll.PayrollDeliveryWorld;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S153 / TASK-15311-T (P-2b, P-3b; contract C5) — a payroll that never answers, and a sender that stalls.
///
/// <para><b>In plain language.</b> The sender holds its message in an open database transaction while it talks to
/// payroll. Two limits stop that from lasting for ever: 30 s for the call, and 60 s for the idle transaction, after
/// which another copy may take the message. A stalled copy may still send an accepted message late; the receiver
/// ignores the id it knows.</para>
///
/// <para><b>Level D, GATE, real time:</b> each test shortens exactly one limit to one or two seconds.</para>
///
/// <para>Docker-gated (Testcontainers Postgres + full <c>init.sql</c>): CI-verified, never locally green.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class PayrollSenderStallTests : IAsyncLifetime
{
    private static readonly PayrollSenderLimits ShortSend = PayrollSenderLimits.Default with { Send = TimeSpan.FromSeconds(1) };

    private static readonly PayrollSenderLimits ShortIdle =
        PayrollSenderLimits.Default with { IdleTransaction = TimeSpan.FromSeconds(1) };

    private World _world = null!;

    public async Task InitializeAsync() => _world = await World.StartAsync();

    public async Task DisposeAsync() => await _world.DisposeAsync();

    /// <summary>
    /// P-2b: a receiver that never answers is a failed try with no status code. <b>Mutation:</b> drop the send
    /// limit: the turn does not end within its bound.
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task APayrollThatNeverAnswers_IsAFailedTry()
    {
        var id = await _world.EnqueueExportAsync("emp_hang");
        _world.Receiver.Hang();

        var turn = await _world.Sender(ShortSend).RunOneTurnAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(20));

        Assert.Equal(DeliveryTurn.Failed, turn);
        var row = await _world.RowAsync(id);
        Assert.Equal(1, row.AttemptCount);
        Assert.Null(row.LastStatusCode);
        Assert.NotNull(row.LastError);
        Assert.Equal(World.Start.AddSeconds(10), row.NextAttemptAt);
        Assert.Null(row.DeliveredAt);
    }

    /// <summary>
    /// P-2b: a stalled sender's message is freed for another copy. The stalled one then answers
    /// <c>ConnectionLost</c> and warns. <b>Mutation:</b> drop the idle limit: copy B never gets the message.
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task AStalledSendersMessage_IsFreedForAnotherCopy()
    {
        var id = await _world.EnqueueExportAsync("emp_stall");
        var hold = _world.Receiver.HoldNext();
        var logger = new World.ListLogger<PayrollDeliverySender>();
        var stalled = _world.Sender(ShortIdle, logger: logger).RunOneTurnAsync(CancellationToken.None);
        await hold.Arrived.WaitAsync(TimeSpan.FromSeconds(10));

        await DeliverOnceFreedAsync(_world.Sender());

        hold.Release();
        Assert.Equal(DeliveryTurn.ConnectionLost, await stalled.WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning);
        Assert.Equal(new[] { id }, _world.Receiver.AcceptedIds);
        Assert.NotNull((await _world.RowAsync(id)).DeliveredAt);
    }

    /// <summary>
    /// P-3b: copy A takes message 1 and stalls before payroll has seen it; copy B delivers 1 and starts 2; A wakes
    /// and sends 1. Payroll accepted 1, then 2, each once. <b>Mutation:</b> drop the idle limit: copy B never gets
    /// message 1.
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task ALateSendFromAStalledCopy_IsIgnored_PayrollAcceptsInOrder()
    {
        var first = await _world.EnqueueExportAsync("emp_late");
        var second = await _world.EnqueueCorrectionAsync("emp_late", first, 74.00m, 72.00m);
        var holdA = _world.Receiver.HoldNext();
        var turnA = _world.Sender(ShortIdle).RunOneTurnAsync(CancellationToken.None);
        await holdA.Arrived.WaitAsync(TimeSpan.FromSeconds(10));
        var senderB = _world.Sender();

        await DeliverOnceFreedAsync(senderB);
        var holdB = _world.Receiver.HoldNext();
        var turnB = senderB.RunOneTurnAsync(CancellationToken.None);
        await holdB.Arrived.WaitAsync(TimeSpan.FromSeconds(10));

        holdA.Release();
        await turnA.WaitAsync(TimeSpan.FromSeconds(20));
        holdB.Release();

        Assert.Equal(DeliveryTurn.Delivered, await turnB.WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Equal(new[] { first, second }, _world.Receiver.AcceptedIds);
        Assert.Equal(new[] { first, first, second }, _world.Receiver.Requests.Select(r => r.MessageId!.Value));
        Assert.NotNull((await _world.RowAsync(first)).DeliveredAt);
        Assert.NotNull((await _world.RowAsync(second)).DeliveredAt);
    }

    /// <summary>Turns of the other copy until it delivers: the row stays locked until the database ends the stalled
    /// copy's idle transaction.</summary>
    private static async Task DeliverOnceFreedAsync(PayrollDeliverySender sender)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (await World.TurnAsync(sender) != DeliveryTurn.Delivered)
        {
            Assert.True(DateTime.UtcNow < deadline, "the stalled copy's message was never freed for the other copy");
            await Task.Delay(200);
        }
    }
}
