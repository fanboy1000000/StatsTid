using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Payroll;
using StatsTid.Tests.Regression.Segmentation;

namespace StatsTid.Tests.Regression.Settlement;

/// <summary>
/// S153 / TASK-15322 (Step 7a, ruling 1) — <see cref="SettlementInboxLineRepository.BeginLockedAsync"/> gives its
/// connection away only when it returns; when it fails, it closes it. Docker-gated: CI-verified.
/// </summary>
[Trait("Category", "Docker")]
public sealed class SettlementLockFailureTests : IAsyncLifetime
{
    private const string EmployeeId = "emp_s153_lockfail";
    private const string AppName = "s153-lock-failure";

    private TestFixtures.DockerHarness _harness = null!;
    private string Cs => _harness.ConnectionString;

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
    /// Another connection holds the employee's lock, so the wait for it times out or is cancelled. The pool holds one
    /// connection: it can be opened again only if the failed call gave its own back.
    /// <para><b>Red conditions</b> (RED): the failed call keeps the connection, so the pool is exhausted.</para>
    /// </summary>
    [Theory]
    [Trait("S153", "RED")]
    [InlineData("timeout")]
    [InlineData("cancelled")]
    public async Task LockNotGranted_TheConnectionIsGivenBack(string failure)
    {
        await using var holder = new NpgsqlConnection(Cs);
        await holder.OpenAsync();
        await using var holderTx = await holder.BeginTransactionAsync();
        await SettlementInboxLineRepository.AcquireEmployeeLockAsync(holder, holderTx, EmployeeId, CancellationToken.None);

        var factory = new DbConnectionFactory(new NpgsqlConnectionStringBuilder(Cs)
        {
            ApplicationName = AppName,
            Pooling = true,
            MinPoolSize = 0,
            MaxPoolSize = 1,
            Timeout = 5,
            CommandTimeout = failure == "timeout" ? 1 : 60,
        }.ConnectionString);
        using var cancel = new CancellationTokenSource();

        var locked = new SettlementInboxLineRepository(factory).BeginLockedAsync(EmployeeId, cancel.Token);
        if (failure == "timeout")
        {
            var ex = await Assert.ThrowsAsync<NpgsqlException>(() => locked);
            Assert.IsType<TimeoutException>(ex.InnerException);
        }
        else
        {
            Assert.True(
                await PriorMonthExportRaceTests.WaitUntilAsync(IsWaitingAsync, TimeSpan.FromSeconds(30), () => locked.IsCompleted),
                "the call was never seen waiting for the employee lock");
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => locked);
        }

        await using var next = factory.Create();
        var opening = await Record.ExceptionAsync(() => next.OpenAsync());
        Assert.True(opening is null, $"the failed call still holds the pool's one connection: {opening?.Message}");
    }

    private async Task<bool> IsWaitingAsync()
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE application_name = @app AND wait_event_type = 'Lock')", conn);
        cmd.Parameters.AddWithValue("app", AppName);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }
}
