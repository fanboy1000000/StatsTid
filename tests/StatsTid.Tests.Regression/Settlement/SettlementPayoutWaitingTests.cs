using StatsTid.Infrastructure;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using Fx = StatsTid.Tests.Regression.Settlement.SettlementEmitterFixture;

namespace StatsTid.Tests.Regression.Settlement;

/// <summary>
/// S153 / TASK-15314 (REF P-10; QUAL-066) — a settlement payout that lacks a pay code waits for it instead of
/// being given up after ten tries. SQL only, against the real emitter.
/// </summary>
[Trait("Category", "Docker")]
public sealed class SettlementPayoutWaitingTests : IAsyncLifetime
{
    private TestFixtures.DockerHarness _harness = null!;
    private string Cs => _harness.ConnectionString;
    private DbConnectionFactory Factory => new(Cs);

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(Cs);
    }

    public async Task DisposeAsync()
    {
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    /// <summary>
    /// Twelve drains, each with the row due, on a payout whose pay code does not exist: it still waits, has used
    /// none of its ten attempts, and has no line. One case per consumer that resolves a pay code (§24, §26,
    /// §15 stk.2/§17).
    ///
    /// <para><b>Red conditions:</b> on the code before TASK-15314 the tenth drain dead-letters the event:
    /// <c>Assert.Equal() Failure: Strings differ — Expected: "RETRY_PENDING", Actual: "DEAD_LETTER"</c>.
    /// The same failure follows if a missing pay code is counted as a try again.</para>
    /// </summary>
    [Theory]
    [Trait("S153", "RED")]
    [InlineData(PayoutKind.AutoPayout)]
    [InlineData(PayoutKind.Termination)]
    [InlineData(PayoutKind.SpecialHoliday)]
    public async Task MissingPayCode_StillWaitsAfterMoreThanTenTries(PayoutKind kind)
    {
        var payout = await Fx.SeedPayoutAsync(Cs, Factory, kind);
        var emitter = Fx.BuildEmitter(Factory);

        for (var drain = 0; drain < 12; drain++)
        {
            await Fx.MakeWaitingDueAsync(Cs);
            await Fx.DrainWithSentinelAsync(Cs, Factory, emitter);
        }

        Assert.Equal("RETRY_PENDING", await Fx.InboxStatusAsync(Cs, payout.EventId));
        Assert.Equal(0, await Fx.InboxAttemptsAsync(Cs, payout.EventId));
        Assert.Equal(0L, await Fx.TotalLineCountAsync(Cs, payout.EmployeeId));
    }
}
