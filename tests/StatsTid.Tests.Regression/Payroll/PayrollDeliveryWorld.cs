using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S153 / TASK-15311-T — what the sender tests share: the full init.sql on a container of its own, messages written
/// through the one way in (contract C2), a settable clock, and the sender built by hand (contract C5) against a
/// <see cref="FakePayrollReceiver"/>.
/// </summary>
internal sealed class PayrollDeliveryWorld : IAsyncDisposable
{
    public const string PayrollBaseUrl = "http://payroll.test";

    public static readonly DateTimeOffset Start = new(2026, 4, 1, 8, 0, 0, TimeSpan.Zero);

    private static readonly TimeSpan TurnLimit = TimeSpan.FromSeconds(30);

    private readonly TestFixtures.DockerHarness _harness;
    private readonly IConfiguration _configuration;

    private PayrollDeliveryWorld(TestFixtures.DockerHarness harness)
    {
        _harness = harness;
        _configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ServiceUrls:MockPayroll"] = PayrollBaseUrl })
            .Build();
    }

    /// <summary>The clock that decides stored times and "due" (C preamble).</summary>
    public SettableClock Clock { get; } = new(Start);

    public FakePayrollReceiver Receiver { get; } = new();

    public string ConnectionString => _harness.ConnectionString;

    public static async Task<PayrollDeliveryWorld> StartAsync()
    {
        var harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(harness.ConnectionString);
        return new PayrollDeliveryWorld(harness);
    }

    public ValueTask DisposeAsync() => _harness.DisposeAsync();

    public PayrollDeliverySender Sender(
        PayrollSenderLimits? limits = null,
        IHttpClientFactory? clients = null,
        ListLogger<PayrollDeliverySender>? logger = null,
        TimeProvider? clock = null,
        string? payrollUrl = null)
        => new(
            _harness.Factory,
            clients ?? Receiver.ClientFactory,
            payrollUrl is null
                ? _configuration
                : new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?> { ["ServiceUrls:MockPayroll"] = payrollUrl })
                    .Build(),
            clock ?? Clock,
            limits ?? PayrollSenderLimits.Default,
            logger ?? new ListLogger<PayrollDeliverySender>());

    /// <summary>One turn, bounded: a turn that never ends is a failure, not a hung test run.</summary>
    public static Task<DeliveryTurn> TurnAsync(PayrollDeliverySender sender) =>
        sender.RunOneTurnAsync(CancellationToken.None).WaitAsync(TurnLimit);

    public static async Task SendAllAsync(PayrollDeliverySender sender)
    {
        using var cancel = new CancellationTokenSource(TurnLimit);
        await sender.SendAllDueAsync(cancel.Token).WaitAsync(TurnLimit);
    }

    /// <summary>Writes an EXPORT message for one employee's March 2026; returns its message id (the export id).</summary>
    public async Task<Guid> EnqueueExportAsync(string employeeId)
    {
        var exportId = Guid.NewGuid();
        var line = new PayrollExportLine
        {
            EmployeeId = employeeId,
            WageType = "SLS_0110",
            Hours = 74.00m,
            Amount = 0m,
            PeriodStart = new DateOnly(2026, 3, 1),
            PeriodEnd = new DateOnly(2026, 3, 31),
            OkVersion = "OK24",
            SourceTimeType = "NORMAL_HOURS",
        };
        await EnqueueAsync(PayrollMessage.ForExport(exportId, employeeId, 2026, 3, new[] { line }, Clock.GetUtcNow()));
        return exportId;
    }

    /// <summary>Writes a CORRECTION message of the same month; returns its message id (the correction id).</summary>
    public async Task<Guid> EnqueueCorrectionAsync(string employeeId, Guid exportId, decimal originalHours, decimal correctedHours)
    {
        var correctionId = Guid.NewGuid();
        var line = new CorrectionExportLine
        {
            EmployeeId = employeeId,
            WageType = "SLS_0110",
            PeriodStart = new DateOnly(2026, 3, 1),
            PeriodEnd = new DateOnly(2026, 3, 31),
            OkVersion = "OK24",
            OriginalHours = originalHours,
            OriginalAmount = 0m,
            CorrectedHours = correctedHours,
            CorrectedAmount = 0m,
            DifferenceHours = correctedHours - originalHours,
            DifferenceAmount = 0m,
            SourceTimeType = "NORMAL_HOURS",
        };
        await EnqueueAsync(PayrollMessage.ForCorrection(
            correctionId, exportId, Guid.NewGuid(), employeeId, 2026, 3, new[] { line }, Clock.GetUtcNow()));
        return correctionId;
    }

    private async Task EnqueueAsync(PayrollMessage message)
    {
        var repository = new PayrollDeliveryRepository(_harness.Factory, _configuration, Clock);
        await using var conn = _harness.Factory.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await repository.EnqueueAsync(conn, tx, message, CancellationToken.None);
        await tx.CommitAsync();
    }

    public async Task<Row> RowAsync(Guid messageId)
    {
        await using var conn = _harness.Factory.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT body, next_attempt_at, attempt_count, last_attempt_at, last_status_code, last_error, delivered_at
            FROM payroll_deliveries WHERE message_id = @id
            """, conn);
        cmd.Parameters.AddWithValue("id", messageId);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), $"no payroll_deliveries row for message {messageId}");
        return new Row(
            reader.GetString(0),
            reader.GetFieldValue<DateTimeOffset>(1),
            reader.GetInt32(2),
            reader.IsDBNull(3) ? null : reader.GetFieldValue<DateTimeOffset>(3),
            reader.IsDBNull(4) ? null : reader.GetInt32(4),
            reader.IsDBNull(5) ? null : reader.GetString(5),
            reader.IsDBNull(6) ? null : reader.GetFieldValue<DateTimeOffset>(6));
    }

    public async Task SetAttemptCountAsync(Guid messageId, int attempts)
    {
        await using var conn = _harness.Factory.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "UPDATE payroll_deliveries SET attempt_count = @n WHERE message_id = @id", conn);
        cmd.Parameters.AddWithValue("n", attempts);
        cmd.Parameters.AddWithValue("id", messageId);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }

    /// <summary>Ends every other connection of this database that sits idle inside a transaction: the sender's,
    /// while it waits for payroll's answer. Returns how many.</summary>
    public async Task<int> CutIdleTransactionsAsync()
    {
        await using var conn = _harness.Factory.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FILTER (WHERE pg_terminate_backend(pid)) FROM pg_stat_activity
            WHERE datname = current_database() AND pid <> pg_backend_pid() AND state = 'idle in transaction'
            """, conn);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    internal sealed record Row(
        string Body, DateTimeOffset NextAttemptAt, int AttemptCount, DateTimeOffset? LastAttemptAt,
        int? LastStatusCode, string? LastError, DateTimeOffset? DeliveredAt);

    internal sealed class SettableClock : TimeProvider
    {
        private long _ticks;
        public SettableClock(DateTimeOffset start) => _ticks = start.UtcTicks;
        public DateTimeOffset Now
        {
            get => new(Interlocked.Read(ref _ticks), TimeSpan.Zero);
            set => Interlocked.Exchange(ref _ticks, value.UtcTicks);
        }
        public override DateTimeOffset GetUtcNow() => Now;
    }

    internal sealed class ListLogger<T> : ILogger<T>
    {
        private readonly List<(LogLevel Level, string Message, Exception? Exception)> _entries = new();

        public IReadOnlyList<(LogLevel Level, string Message, Exception? Exception)> Entries
        {
            get { lock (_entries) return _entries.ToList(); }
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_entries) _entries.Add((logLevel, formatter(state, exception), exception));
        }
    }
}
