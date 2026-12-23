using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Npgsql;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Overtime;
using static StatsTid.Tests.Regression.Payroll.FlexLedgerHostFixture;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S153 / TASK-15310-T (P-1 export, P-4 delivery and message; QUAL-306) — the month is locked and its message to payroll is
/// queued in one transaction (both or neither), and the export answer says which export and where its message stands.
/// <para>Docker-gated: CI-pending. Harness: <see cref="FlexLedgerHostFixture"/>. Each fact seeds its own employee; database
/// triggers are scoped to that employee and dropped again.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class PayrollDeliveryQueueTests : IClassFixture<FlexLedgerHostFixture>
{
    private static readonly DateOnly Mar = new(2026, 3, 1);
    private static readonly DateOnly Apr = new(2026, 4, 1);
    private static readonly DateOnly May = new(2026, 5, 1);
    private static readonly DateOnly Jun = new(2026, 6, 1);
    private static readonly DateOnly Jun30 = new(2026, 6, 30);

    private readonly FlexLedgerHostFixture _fx;

    public PayrollDeliveryQueueTests(FlexLedgerHostFixture fixture) => _fx = fixture;

    /// <summary>
    /// A new export answers 200 with the record's export id and <c>delivery: PENDING</c>, and queues exactly one message: the
    /// export id is its message id, it is of kind EXPORT for June, its text holds the lines, and it is due now (the injected
    /// clock's instant, not the database's). The time of the export is that same instant, in the message and in the record
    /// (Step 7a, ruling 3).
    /// <para><b>Red conditions (GATE).</b> Mutations: answer <c>DELIVERED</c> always; stamp <c>created_at</c> or
    /// <c>next_attempt_at</c> with SQL <c>NOW()</c>; take the time of the export from the system clock; queue no
    /// message.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task Export_QueuesOneMessage_AndAnswersExportIdAndPending()
    {
        var employeeId = await SeedJuneAsync("NEW");
        var now = new DateTimeOffset(2026, 7, 15, 10, 0, 0, TimeSpan.Zero);
        await using var host = _fx.StubHost.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(new FixedTimeProvider(now));
        }));

        using var response = await host.CreateClient().SendAsync(JuneExportRequest(employeeId));

        var json = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"expected 200, got {(int)response.StatusCode}: {json}");
        var record = await _fx.RequireRecordAsync(employeeId, Jun);
        var exportId = record.ExportId.ToString();
        using (var doc = JsonDocument.Parse(json))
        {
            Assert.Equal(exportId, Str(doc.RootElement, "exportId"));
            Assert.Equal("PENDING", Str(doc.RootElement, "delivery"));
        }

        var row = Assert.Single(await MessagesAsync(employeeId));
        Assert.Equal((record.ExportId, "EXPORT", 2026, 6), (row.MessageId, row.Kind, row.Year, row.Month));
        Assert.Equal(now, row.CreatedAt);
        Assert.Equal(now, row.NextAttemptAt);
        Assert.Equal(0, row.AttemptCount);
        Assert.Null(row.DeliveredAt);

        using var body = JsonDocument.Parse(row.Body);
        Assert.Equal(
            new[] { "exportId", "exportedAt", "kind", "lines", "messageId" },
            body.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray());
        Assert.Equal(exportId, Str(body.RootElement, "messageId"));
        Assert.Equal("EXPORT", Str(body.RootElement, "kind"));
        Assert.Equal(exportId, Str(body.RootElement, "exportId"));
        Assert.Matches("(Z|[+]00:00)$", Str(body.RootElement, "exportedAt")!); // times are UTC (C2)
        Assert.Equal(now, body.RootElement.GetProperty("exportedAt").GetDateTimeOffset());
        Assert.Equal(1, await _fx.CountAsync(
            "SELECT COUNT(*) FROM payroll_export_records WHERE employee_id = @e AND exported_at = @now",
            ("e", employeeId), ("now", now)));

        var lines = body.RootElement.GetProperty("lines").EnumerateArray().ToList();
        Assert.Equal(record.CurrentLines.Count, lines.Count);
        var members = new[]
        {
            "employeeId", "wageType", "hours", "amount", "periodStart", "periodEnd", "okVersion",
            "sourceRuleId", "sourceTimeType", "manifestId",
        };
        Assert.All(lines, l => Assert.All(l.EnumerateObject(), p => Assert.Contains(p.Name, members)));
        Assert.All(lines, l => Assert.Equal(employeeId, Str(l, "employeeId")));
        Assert.Equal(record.CurrentLines.Sum(l => l.Hours), lines.Sum(l => l.GetProperty("hours").GetDecimal()));
        Assert.Equal(
            record.CurrentLines.Select(l => l.WageType).OrderBy(w => w, StringComparer.Ordinal),
            lines.Select(l => Str(l, "wageType")!).OrderBy(w => w, StringComparer.Ordinal));
    }

    /// <summary>
    /// P-1: the message cannot be written (a trigger refuses the insert), so the month is not locked: no record, event, audit
    /// row or message. Without the trigger the same export succeeds with one message.
    /// <para><b>Red conditions (GATE).</b> Mutation: write the message after the commit: the month is locked without one.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task MessageInsertRefused_MonthNotLocked_ThenTheSameExportWorks()
    {
        var employeeId = await SeedJuneAsync("REFUSE");
        var (create, drop) = RefuseTrigger(
            "s153_refuse_msg", "BEFORE INSERT ON payroll_deliveries FOR EACH ROW", employeeId, deferred: false);
        await ExecuteAsync(create);

        var failure = await ExportFailureAsync(employeeId);

        Assert.Contains("s153-refused", failure);
        await AssertNothingRecordedAsync(employeeId);

        await ExecuteAsync(drop);
        AssertStatus(HttpStatusCode.OK, await _fx.CalculateAndExportMonthAsync(employeeId, Jun));
        Assert.Single(await MessagesAsync(employeeId));
        Assert.Equal(1, await _fx.CountRecordsAsync(employeeId));
    }

    /// <summary>
    /// P-1, the other side: the commit itself fails (a deferred trigger on the export record), after the message was written
    /// inside the transaction. Nothing remains, the message included.
    /// <para><b>Red conditions (GATE).</b> Mutation: write the message on a connection of its own, before the commit: it
    /// survives the failed commit (one message for a month that is not locked).</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task CommitFails_NoMessageEither()
    {
        var employeeId = await SeedJuneAsync("COMMIT");
        var (create, drop) = RefuseTrigger(
            "s153_refuse_commit", "AFTER INSERT ON payroll_export_records DEFERRABLE INITIALLY DEFERRED FOR EACH ROW",
            employeeId, deferred: true);
        await ExecuteAsync(create);

        var failure = await ExportFailureAsync(employeeId);

        Assert.Contains("s153-refused", failure);
        await AssertNothingRecordedAsync(employeeId);

        await ExecuteAsync(drop);
        AssertStatus(HttpStatusCode.OK, await _fx.CalculateAndExportMonthAsync(employeeId, Jun));
        Assert.Single(await MessagesAsync(employeeId));
    }

    /// <summary>
    /// An unchanged repeat queues nothing and answers the true state over ALL the month's messages: PENDING while any is
    /// undelivered, DELIVERED when all are, unaffected by another month. A changed repeat (409) queues nothing either. The
    /// delivered state and the extra messages are set by SQL: this task has no sender.
    /// <para><b>Red conditions (GATE).</b> Mutations: queue on a repeat; answer <c>PENDING</c> or <c>DELIVERED</c> always;
    /// look only at the export's own message.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task Repeat_QueuesNothing_AndAnswersTheTrueDelivery()
    {
        var employeeId = await SeedJuneAsync("REPEAT");
        AssertStatus(HttpStatusCode.OK, await _fx.CalculateAndExportMonthAsync(employeeId, Jun));
        await InsertOtherMessageAsync(employeeId, May); // an undelivered message of another month

        Assert.Equal("PENDING", await RepeatDeliveryAsync(employeeId));
        Assert.Equal(2, (await MessagesAsync(employeeId)).Count); // June's and May's

        await ExecuteAsync(
            "UPDATE payroll_deliveries SET delivered_at = NOW() WHERE employee_id = @e AND month = 6", ("e", employeeId));
        Assert.Equal("DELIVERED", await RepeatDeliveryAsync(employeeId));

        await InsertOtherMessageAsync(employeeId, Jun); // a second, undelivered message of June
        Assert.Equal("PENDING", await RepeatDeliveryAsync(employeeId));
        Assert.Equal(3, (await MessagesAsync(employeeId)).Count);

        _fx.Engine.Configure(employeeId, Jun, closing: 3m);
        AssertStatus(HttpStatusCode.Conflict, await _fx.CalculateAndExportMonthAsync(employeeId, Jun));
        Assert.Equal(3, (await MessagesAsync(employeeId)).Count);
        Assert.Equal(1, await _fx.CountRecordsAsync(employeeId));
        Assert.Equal(1, await _fx.CountExportEventsAsync(employeeId));
    }

    /// <summary>
    /// An employed month with no hours is recorded (its lock) but hands payroll no lines: the answer names the export and says
    /// <c>NOTHING_TO_SEND</c>, and no message is queued.
    /// <para><b>Red conditions (GATE).</b> Mutations: queue a message with no lines; answer <c>PENDING</c> or
    /// <c>DELIVERED</c> for a month with no message.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task ZeroLineMonth_RecordedButNothingToSend()
    {
        var employeeId = "EMP-S153-Q-ZERO";
        await _fx.SeedEmployeeAsync(employeeId);
        await _fx.SeedApprovedMonthAsync(employeeId, Jun);

        var response = await _fx.CalculateAndExportMonthAsync(employeeId, Jun);

        AssertStatus(HttpStatusCode.OK, response);
        var record = await _fx.RequireRecordAsync(employeeId, Jun);
        Assert.Empty(record.CurrentLines);
        using var doc = JsonDocument.Parse(response.Json);
        Assert.Equal(record.ExportId.ToString(), Str(doc.RootElement, "exportId"));
        Assert.Equal("NOTHING_TO_SEND", Str(doc.RootElement, "delivery"));
        Assert.Empty(await MessagesAsync(employeeId));
    }

    /// <summary>
    /// A month before the flex ledger's start with no lines writes no record: the answer's <c>exportId</c> is null (present,
    /// not a string), <c>delivery</c> is <c>NOTHING_TO_SEND</c>, and nothing is queued.
    /// <para><b>Red conditions (GATE).</b> Mutations: answer a new Guid or an empty string as the export id; queue a
    /// message.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task RecordlessMonth_NullExportId_NothingToSend()
    {
        var employeeId = "EMP-S153-Q-RECORDLESS";
        await _fx.SeedEmployeeAsync(employeeId);
        await _fx.SeedLedgerRecordAsync(employeeId, Jun, closing: 1m);
        await _fx.SeedApprovedMonthAsync(employeeId, Mar);
        await _fx.SeedApprovedMonthAsync(employeeId, Apr);

        var response = await _fx.CalculateAndExportMonthAsync(employeeId, Apr);

        AssertStatus(HttpStatusCode.OK, response);
        Assert.Null(await _fx.ReadRecordAsync(employeeId, Apr));
        using var doc = JsonDocument.Parse(response.Json);
        Assert.True(doc.RootElement.TryGetProperty("exportId", out var exportId), response.Json);
        Assert.Equal(JsonValueKind.Null, exportId.ValueKind);
        Assert.Equal("NOTHING_TO_SEND", Str(doc.RootElement, "delivery"));
        Assert.Empty(await MessagesAsync(employeeId));
    }

    /// <summary>
    /// The month is recorded, but where its messages stand cannot be read (the table is renamed under an unchanged repeat, which
    /// writes nothing): the call fails, and the log holds one warning that names the export id.
    /// <para><b>Red conditions (GATE).</b> Mutation: remove the catch around the read in <c>Program.cs</c>: no warning. The
    /// call must still fail: swallowing the error answers 200.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task DeliveryCannotBeRead_TheCallFails_AndTheLogNamesTheExport()
    {
        var employeeId = await SeedJuneAsync("UNREAD");
        AssertStatus(HttpStatusCode.OK, await _fx.CalculateAndExportMonthAsync(employeeId, Jun));
        var exportId = (await _fx.RequireRecordAsync(employeeId, Jun)).ExportId.ToString();
        var logs = new OvertimeSelfDecisionFixture.CapturingLogProvider();
        await using var host = _fx.StubHost.WithWebHostBuilder(b =>
            b.ConfigureTestServices(services => services.AddSingleton<ILoggerProvider>(logs)));
        var client = host.CreateClient();

        HttpStatusCode? status = null;
        await ExecuteAsync("ALTER TABLE payroll_deliveries RENAME TO s153_payroll_deliveries_away");
        try
        {
            using var response = await client.SendAsync(JuneExportRequest(employeeId));
            status = response.StatusCode;
        }
        catch (PostgresException)
        {
            // The test host surfaces an unhandled error as an exception, not a 500.
        }
        finally
        {
            await ExecuteAsync("ALTER TABLE s153_payroll_deliveries_away RENAME TO payroll_deliveries");
        }

        Assert.True(status is null or HttpStatusCode.InternalServerError, $"expected a server error, got {status}");
        Assert.Single(logs.Snapshot(), l => l.Level == LogLevel.Warning && l.Message.Contains(exportId, StringComparison.Ordinal));
    }

    // ─── helpers ──────────────────────────────────────────────────────────

    private sealed record Message(
        Guid MessageId, string Kind, int Year, int Month, string Body, DateTimeOffset CreatedAt,
        DateTimeOffset NextAttemptAt, int AttemptCount, DateTimeOffset? DeliveredAt);

    private async Task<string> SeedJuneAsync(string tag)
    {
        var employeeId = $"EMP-S153-Q-{tag}";
        await _fx.SeedEmployeeAsync(employeeId);
        await _fx.SeedApprovedMonthAsync(employeeId, Jun);
        await _fx.SeedWeekdayHoursAsync(employeeId, Jun, Jun30);
        return employeeId;
    }

    private static HttpRequestMessage JuneExportRequest(string employeeId)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/payroll/calculate-and-export")
        {
            Content = JsonContent.Create(new
            {
                profile = Profile(employeeId),
                entries = Array.Empty<TimeEntry>(),
                absences = Array.Empty<AbsenceEntry>(),
                periodStart = Jun,
                periodEnd = Jun30,
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", MintGlobalAdminToken());
        return request;
    }

    private async Task<IReadOnlyList<Message>> MessagesAsync(string employeeId)
    {
        await using var conn = _fx.Db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT message_id, kind, year, month, body, created_at, next_attempt_at, attempt_count, delivered_at
            FROM payroll_deliveries WHERE employee_id = @e ORDER BY delivery_seq
            """, conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        await using var reader = await cmd.ExecuteReaderAsync();
        var rows = new List<Message>();
        while (await reader.ReadAsync())
        {
            rows.Add(new Message(
                reader.GetGuid(0), reader.GetString(1), reader.GetInt32(2), reader.GetInt32(3), reader.GetString(4),
                reader.GetFieldValue<DateTimeOffset>(5), reader.GetFieldValue<DateTimeOffset>(6), reader.GetInt32(7),
                reader.IsDBNull(8) ? null : reader.GetFieldValue<DateTimeOffset>(8)));
        }
        return rows;
    }

    private Task InsertOtherMessageAsync(string employeeId, DateOnly month) => ExecuteAsync(
        """
        INSERT INTO payroll_deliveries (message_id, kind, employee_id, year, month, body, created_at, next_attempt_at)
        VALUES (gen_random_uuid(), 'CORRECTION', @e, @y, @m, '{}', NOW(), NOW())
        """, ("e", employeeId), ("y", month.Year), ("m", month.Month));

    private async Task<string?> RepeatDeliveryAsync(string employeeId)
    {
        var response = await _fx.CalculateAndExportMonthAsync(employeeId, Jun);
        AssertStatus(HttpStatusCode.OK, response);
        using var doc = JsonDocument.Parse(response.Json);
        return Str(doc.RootElement, "delivery");
    }

    /// <summary>The export's failure as text: the test host surfaces an unhandled error as an exception, not a 500.</summary>
    private async Task<string> ExportFailureAsync(string employeeId)
    {
        try
        {
            var response = await _fx.CalculateAndExportMonthAsync(employeeId, Jun);
            Assert.True((int)response.Status >= 500, $"expected a failed export, got {(int)response.Status}: {response.Json}");
            return response.Json;
        }
        catch (Exception ex) when (ex is not Xunit.Sdk.XunitException)
        {
            return ex.ToString();
        }
    }

    private async Task AssertNothingRecordedAsync(string employeeId)
    {
        Assert.Equal(0, await _fx.CountRecordsAsync(employeeId));
        Assert.Equal(0, await _fx.CountExportEventsAsync(employeeId));
        Assert.Equal(0, await _fx.CountAuditRowsAsync(employeeId, "PayrollExportGenerated"));
        Assert.Empty(await MessagesAsync(employeeId));
    }

    /// <summary>A trigger that raises for this employee's row only, so no other fact sees it.</summary>
    private static (string Create, string Drop) RefuseTrigger(string name, string timing, string employeeId, bool deferred)
    {
        var table = timing.Contains("payroll_deliveries", StringComparison.Ordinal) ? "payroll_deliveries" : "payroll_export_records";
        var constraint = deferred ? "CONSTRAINT " : string.Empty;
        return (
            $"""
            CREATE OR REPLACE FUNCTION {name}() RETURNS trigger LANGUAGE plpgsql AS
            'BEGIN RAISE EXCEPTION ''s153-refused''; END';
            CREATE {constraint}TRIGGER {name} {timing}
            WHEN (NEW.employee_id = '{employeeId}') EXECUTE FUNCTION {name}();
            """,
            $"DROP TRIGGER {name} ON {table}; DROP FUNCTION {name}();");
    }

    private async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = _fx.Db.Create();
        await conn.OpenAsync();
#pragma warning disable CA2100 // every sql here is built from literals and ids of this class; values flow through parameters.
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        await cmd.ExecuteNonQueryAsync();
    }

    private static void AssertStatus(HttpStatusCode expected, (HttpStatusCode Status, string Json) response) =>
        Assert.True(response.Status == expected, $"expected {(int)expected}, got {(int)response.Status}: {response.Json}");
}
