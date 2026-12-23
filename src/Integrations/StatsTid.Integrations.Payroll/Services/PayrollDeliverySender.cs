using System.Data;
using System.Text;
using Npgsql;
using StatsTid.Infrastructure;

namespace StatsTid.Integrations.Payroll.Services;

/// <summary>The sender's two limits, both in real time. <see cref="IdleTransaction"/> must be the longer one, or the
/// database frees a message while its send is still allowed to run.</summary>
public sealed record PayrollSenderLimits(TimeSpan Send, TimeSpan IdleTransaction)
{
    public static PayrollSenderLimits Default => new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60));
}

/// <summary>What one turn did. <see cref="ConnectionLost"/>: the database connection ended during the turn, so whether
/// its result was saved may be unknown.</summary>
public enum DeliveryTurn { NothingDue, Delivered, Failed, ConnectionLost }

/// <summary>
/// Delivers the messages in <c>payroll_deliveries</c> until payroll has said yes (ADR-034, amendment 2026-12-23;
/// QUAL-306). At least once: a message is sent again, with the same text and id, whenever its "yes" was not saved, and
/// payroll ignores an id it knows. One employee's messages are sent in the order they were written; a message payroll
/// keeps refusing holds back that employee only.
/// </summary>
public sealed class PayrollDeliverySender(
    DbConnectionFactory connectionFactory, IHttpClientFactory httpClientFactory, IConfiguration configuration,
    TimeProvider clock, PayrollSenderLimits limits, ILogger<PayrollDeliverySender> logger) : BackgroundService
{
    private const int MaxErrorLength = 500;

    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    private readonly string _receiveUrl =
        $"{configuration["ServiceUrls:MockPayroll"] ?? "http://mock-payroll:8080"}/api/payroll/receive";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SendAllDueAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Any other cancellation lands here too: only shutdown ends the loop.
                logger.LogError(ex, "Payroll delivery: a round failed; the next one starts in {Pause}", PollInterval);
            }

            await Task.Delay(PollInterval, stoppingToken);
        }
    }

    /// <summary>Turns until nothing is due or the connection was lost.</summary>
    public async Task SendAllDueAsync(CancellationToken ct)
    {
        while (await RunOneTurnAsync(ct) is DeliveryTurn.Delivered or DeliveryTurn.Failed)
        {
        }
    }

    /// <summary>
    /// Takes one due message, sends it and saves the result, in one transaction. While the transaction lives, the
    /// row lock keeps other copies from sending the message; if this copy dies or stalls, the database frees the row.
    /// </summary>
    public async Task<DeliveryTurn> RunOneTurnAsync(CancellationToken ct)
    {
        await using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);
        try
        {
            return await TakeSendAndSaveAsync(conn, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && conn.State != ConnectionState.Open)
        {
            logger.LogWarning(ex, "Payroll delivery: the database connection was lost during a turn; a message still undelivered is sent again");
            return DeliveryTurn.ConnectionLost;
        }
    }

    private async Task<DeliveryTurn> TakeSendAndSaveAsync(NpgsqlConnection conn, CancellationToken ct)
    {
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        if (await TakeDueMessageAsync(conn, tx, ct) is not { } message)
            return DeliveryTurn.NothingDue;

        var (delivered, statusCode, error) = await SendAsync(message.Body, ct);
        var attempt = message.AttemptCount + 1;
        logger.Log(
            delivered ? LogLevel.Information : LogLevel.Warning,
            "Payroll delivery of message {MessageId} for {EmployeeId} {Year}-{Month:00}, try {Attempt}: {Outcome}, status {StatusCode}",
            message.MessageId, message.EmployeeId, message.Year, message.Month, attempt,
            delivered ? "delivered" : "failed", statusCode?.ToString() ?? "none");

        // A completed try is saved even if the host is shutting down.
        await SaveAttemptAsync(conn, tx, message.DeliverySeq, delivered, attempt, statusCode, error, CancellationToken.None);
        await tx.CommitAsync(CancellationToken.None);
        return delivered ? DeliveryTurn.Delivered : DeliveryTurn.Failed;
    }

    private async Task<DueMessage?> TakeDueMessageAsync(NpgsqlConnection conn, NpgsqlTransaction tx, CancellationToken ct)
    {
        // set_config(..., true) is SET LOCAL, which takes no parameters.
        await using (var limit = new NpgsqlCommand(
            "SELECT set_config('idle_in_transaction_session_timeout', @ms, true)", conn, tx))
        {
            limit.Parameters.AddWithValue(
                "ms", ((long)limits.IdleTransaction.TotalMilliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture));
            await limit.ExecuteNonQueryAsync(ct);
        }

        // Whoever has been due longest goes first, so employees whose sends keep failing cannot starve the others. The
        // order within one employee is held by NOT EXISTS.
        await using var cmd = new NpgsqlCommand(
            """
            SELECT d.delivery_seq, d.message_id, d.employee_id, d.year, d.month, d.body, d.attempt_count
            FROM payroll_deliveries d
            WHERE d.delivered_at IS NULL
              AND d.next_attempt_at <= @now
              AND NOT EXISTS (
                  SELECT 1 FROM payroll_deliveries earlier
                  WHERE earlier.employee_id = d.employee_id
                    AND earlier.delivery_seq < d.delivery_seq
                    AND earlier.delivered_at IS NULL)
            ORDER BY d.next_attempt_at, d.delivery_seq
            LIMIT 1
            FOR UPDATE OF d SKIP LOCKED
            """, conn, tx);
        cmd.Parameters.AddWithValue("now", clock.GetUtcNow());
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;
        return new DueMessage(
            reader.GetInt64(0), reader.GetGuid(1), reader.GetString(2), reader.GetInt32(3), reader.GetInt32(4),
            reader.GetString(5), reader.GetInt32(6));
    }

    /// <summary>
    /// One POST of the stored text. Everything but a 2xx, any exception included, is a failed try, so that one message
    /// that cannot be sent gets its pause and does not hold up the other employees. Only shutdown leaves this method.
    /// </summary>
    private async Task<(bool Delivered, int? StatusCode, string? Error)> SendAsync(string body, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(limits.Send);
        int? statusCode = null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, _receiveUrl)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            using var response = await httpClientFactory.CreateClient(nameof(PayrollDeliverySender))
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            statusCode = (int)response.StatusCode;
            if (response.IsSuccessStatusCode)
                return (true, statusCode, null);
            return (false, statusCode, StorableError(await ReadStartAsync(response, limit.Token)));
        }
        catch (Exception) when (ct.IsCancellationRequested && statusCode is null)
        {
            throw new OperationCanceledException(ct);
        }
        catch (Exception ex)
        {
            // With a status code, payroll did answer; only the text of its refusal could not be read.
            var error = ct.IsCancellationRequested ? "The sender stopped before the whole answer was read"
                : ex is OperationCanceledException ? $"No complete answer within {limits.Send}"
                : ex.Message;
            return (false, statusCode, StorableError(error));
        }
    }

    private static async Task<string> ReadStartAsync(HttpResponseMessage response, CancellationToken ct)
    {
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct), Encoding.UTF8);
        var buffer = new char[MaxErrorLength];
        return new string(buffer, 0, await reader.ReadBlockAsync(buffer, ct));
    }

    /// <summary>At most 500 characters that PostgreSQL can store: no NUL, and no half character left by the cut. A text
    /// it refuses would undo the turn, and the message would be retried at once, ahead of everybody else's.</summary>
    private static string StorableError(string error)
    {
        var cut = error.Length <= MaxErrorLength ? error : error[..MaxErrorLength];
        return Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(cut.Replace('\0', ' ')));
    }

    private async Task SaveAttemptAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, long deliverySeq, bool delivered, int attempt, int? statusCode,
        string? error, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var cmd = new NpgsqlCommand(
            """
            UPDATE payroll_deliveries
            SET attempt_count = @attempt,
                last_attempt_at = @now,
                last_status_code = @statusCode,
                last_error = @error,
                delivered_at = CASE WHEN @delivered THEN @now END,
                next_attempt_at = CASE WHEN @delivered THEN next_attempt_at ELSE @next END
            WHERE delivery_seq = @seq
            """, conn, tx);
        cmd.Parameters.AddWithValue("attempt", attempt);
        cmd.Parameters.AddWithValue("now", now);
        cmd.Parameters.Add(new NpgsqlParameter("statusCode", NpgsqlTypes.NpgsqlDbType.Integer) { Value = (object?)statusCode ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("error", NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)error ?? DBNull.Value });
        cmd.Parameters.AddWithValue("delivered", delivered);
        cmd.Parameters.AddWithValue("next", now + PauseAfter(attempt));
        cmd.Parameters.AddWithValue("seq", deliverySeq);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>10 s after the first failed try, doubled each time, at most 1 hour. The exponent is held at 9, already
    /// past the hour, so a high count cannot overflow.</summary>
    private static TimeSpan PauseAfter(int failedAttempt) =>
        TimeSpan.FromSeconds(Math.Min(10 << Math.Min(failedAttempt - 1, 9), 3600));

    private sealed record DueMessage(
        long DeliverySeq, Guid MessageId, string EmployeeId, int Year, int Month, string Body, int AttemptCount);
}
