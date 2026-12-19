using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StatsTid.Auth;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.TestSupport;
using Testcontainers.PostgreSql;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.AuditMappers;
using StatsTid.Infrastructure.Outbox;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Regression.Outbox;
using StatsTid.Tests.Regression.PhaseE;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S145 / TASK-14512-T (14512 brief Do 7), re-pinned at S150 TASK-15070 (W3-11) — the export of a month does not wait on
/// the PREVIOUS month's approval row, pinned deterministically against a real Postgres.
///
/// <para>
/// <b>Plain language.</b> Payroll used to calculate October only while September was APPROVED, because October's first week held
/// September's last days. To keep October from being paid on a September that was being withdrawn, the export re-read
/// September's approval row <i>under a row lock</i> inside its own transaction, so a reopen of September in flight made the export
/// wait and then refuse (that was "Do 7"). A month is now calculated on its own days, so nothing about October depends on September's
/// approval and the export takes no lock on it: it completes while another transaction holds September's row.
/// </para>
///
/// <para>
/// <b>Scope of this fact (kind R).</b> It pins the export SERVICE: handed October's lines and context, <c>ExportAsync</c> does not
/// block on September's approval row. Before TASK-15070 the service rechecked September only when the context carried
/// the context member that carried the month to recheck, which the host set; so the F evidence is the endpoint-level twin
/// <see cref="PriorMonthExportRaceHostTests"/>, which fails on <c>0bd46dfa</c>. This fact stays to guard the service itself against
/// taking such a lock.
/// </para>
///
/// <para>
/// <b>Why this is deterministic.</b> Connection A takes <c>FOR UPDATE</c> on September's approval row and keeps its transaction
/// open. The export for October is started on a task and the test waits, bounded, for it to <i>complete</i> while A still holds the
/// row: a positive event that only happens when the export does not read September's row. (A condition wait on the export's own
/// lock, <c>pg_stat_activity</c>, is the retired shape: nothing waits any more; the shared <see cref="WaitUntilAsync"/> stays for the
/// lock-order facts of other suites.)
/// </para>
///
/// Red conditions (Docker-gated, CI-pending): a mutation that makes <c>ExportAsync</c> read September's approval row <c>FOR SHARE</c>
/// (the retired recheck) blocks the export behind A, the bounded wait ends without a completion and the fact fails with that message.
/// </summary>
[Trait("Category", "Docker")]
public sealed class PriorMonthExportRaceTests : IAsyncLifetime
{
    private const string OrgId = "ORG_PRIORMONTH_RACE";
    private const string EmployeeId = "EMP_PRIORMONTH_RACE";

    private static readonly DateOnly Sep01 = new(2026, 9, 1);
    private static readonly DateOnly Sep30 = new(2026, 9, 30);

    private Segmentation.TestFixtures.DockerHarness _harness = null!;
    private PayrollExportService _service = null!;

    public async Task InitializeAsync()
    {
        _harness = await Segmentation.TestFixtures.DockerHarness.StartAsync();
        await OutboxTestSchema.ApplyAsync(_harness.ConnectionString);
        await AuditProjectionTestSchema.ApplyAsync(_harness.ConnectionString);
        await PayrollExportRecordsTestSchema.ApplyAsync(_harness.ConnectionString);

        await using (var conn = new NpgsqlConnection(_harness.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                @"INSERT INTO organizations (org_id, org_name, org_type, materialized_path)
                  VALUES (@id, 'Prior Month Race Org', 'ORGANISATION', @path)
                  ON CONFLICT DO NOTHING", conn);
            cmd.Parameters.AddWithValue("id", OrgId);
            cmd.Parameters.AddWithValue("path", $"/{OrgId}/");
            await cmd.ExecuteNonQueryAsync();
        }

        var factory = _harness.Factory;
        var eventStore = new PostgresEventStore(factory, new OutboxServiceContext("payroll"));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["ServiceUrls:MockPayroll"] = "http://mock-payroll-test" }).Build();
        _service = new PayrollExportService(
            new OkHttpClientFactory(),
            factory,
            eventStore,
            new AuditProjectionRepository(factory),
            new PayrollExportGeneratedAuditMapper(),
            configuration,
            NullLogger<PayrollExportService>.Instance);
    }

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Fact]
    public async Task Export_OfNextMonth_CompletesWhileAnotherTransactionHoldsThePreviousMonthsApprovalRow()
    {
        // September and October both APPROVED; September's row is held FOR UPDATE by connection A (a reopen in flight).
        await SeedApprovalAsync(Sep01, Sep30);
        var octoberPeriodId = await SeedApprovalAsync(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31));

        var context = new PayrollExportContext
        {
            PeriodId = octoberPeriodId,
            Source = "CALCULATE_AND_EXPORT",
            ActorId = "admin-test",
            ActorRole = "GlobalAdmin",
            ResolvedTargetOrgId = OrgId,
        };
        var octoberLines = new[]
        {
            new PayrollExportLine
            {
                EmployeeId = EmployeeId,
                WageType = "SLS_0110",
                Hours = 7.4m,
                Amount = 1000m,
                PeriodStart = new DateOnly(2026, 10, 1),
                PeriodEnd = new DateOnly(2026, 10, 31),
                OkVersion = "OK26",
                SourceTimeType = "NORMAL_HOURS",
            },
        };

        await using var reopen = new NpgsqlConnection(_harness.ConnectionString);
        await reopen.OpenAsync();
        await using var reopenTx = await reopen.BeginTransactionAsync();
        Task<ExportResult>? export = null;
        try
        {
            await using (var lockCmd = new NpgsqlCommand(
                """
                SELECT status FROM approval_periods
                WHERE employee_id = @e AND period_start = @s AND period_end = @p
                FOR UPDATE
                """, reopen, reopenTx))
            {
                lockCmd.Parameters.AddWithValue("e", EmployeeId);
                lockCmd.Parameters.AddWithValue("s", Sep01);
                lockCmd.Parameters.AddWithValue("p", Sep30);
                Assert.Equal("APPROVED", (string?)await lockCmd.ExecuteScalarAsync());
            }

            // The export for October starts; A still holds September's row and has not ended its transaction.
            export = Task.Run(() => _service.ExportAsync(octoberLines, context));
            var finished = await Task.WhenAny(export, Task.Delay(TimeSpan.FromSeconds(30))) == export;
            Assert.True(finished,
                "the export did not complete while a transaction held the previous month's approval row: the export still takes a " +
                $"lock on it (export task status: {export.Status}).{DescribeFault(export)}");
            var result = await export;
            Assert.True(result.Success);

            // A is still open here: it never ended, so the export did not need it to.
            Assert.Equal("APPROVED", (string?)await ReadStatusInTxAsync(reopen, reopenTx));
        }
        finally
        {
            // Never leave the lock held (a failed assertion above must not hang the container teardown).
            await reopenTx.RollbackAsync();
            if (export is not null)
            {
                try { await export; } catch { /* the assertion above reports the outcome */ }
            }
        }

        // October's export is recorded: one record, one event; September is untouched, October APPROVED.
        Assert.Equal(1, await CountAsync(
            "SELECT COUNT(*) FROM payroll_export_records WHERE employee_id = @e AND year = 2026 AND month = 10", ("e", EmployeeId)));
        Assert.Equal(1, await CountAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @s AND event_type = 'PayrollExportGenerated'",
            ("s", $"employee-{EmployeeId}")));
        Assert.Equal("APPROVED", await StatusAsync(Sep01, Sep30));
        Assert.Equal("APPROVED", await StatusAsync(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)));
    }

    private async Task<string?> ReadStatusInTxAsync(NpgsqlConnection conn, NpgsqlTransaction tx)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT status FROM approval_periods WHERE employee_id = @e AND period_start = @s AND period_end = @p", conn, tx);
        cmd.Parameters.AddWithValue("e", EmployeeId);
        cmd.Parameters.AddWithValue("s", Sep01);
        cmd.Parameters.AddWithValue("p", Sep30);
        return (string?)await cmd.ExecuteScalarAsync();
    }

    // ─── Helpers ─────────────────────────────────────────────────────────

    /// <summary>When the export task already FAULTED, its real exception: a wiring slip must not read as
    /// "the recheck takes no row lock".</summary>
    internal static string DescribeFault(Task task) =>
        task.IsFaulted ? $" The export faulted instead: {task.Exception?.GetBaseException()}" : string.Empty;

    /// <summary>A condition wait, not a sleep: re-evaluates <paramref name="condition"/> (each evaluation
    /// is a database round trip) until it holds, <paramref name="giveUp"/> says stop, or the timeout ends. Shared by the
    /// lock-order facts of the Concurrency, Config, Overtime and Security suites.</summary>
    internal static async Task<bool> WaitUntilAsync(Func<Task<bool>> condition, TimeSpan timeout, Func<bool> giveUp)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < timeout && !giveUp())
        {
            if (await condition())
                return true;
            await Task.Delay(25); // a gentle poll interval; the CONDITION, not the duration, decides (bound: the timeout)
        }
        return await condition();
    }

    private async Task<Guid> SeedApprovalAsync(DateOnly start, DateOnly end)
    {
        var periodId = Guid.NewGuid();
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO approval_periods
                (period_id, employee_id, org_id, period_start, period_end, period_type, status, agreement_code, ok_version)
            VALUES
                (@pid, @emp, @org, @start, @end, 'MONTHLY', 'APPROVED', 'AC', 'OK26')
            """, conn);
        cmd.Parameters.AddWithValue("pid", periodId);
        cmd.Parameters.AddWithValue("emp", EmployeeId);
        cmd.Parameters.AddWithValue("org", OrgId);
        cmd.Parameters.AddWithValue("start", start);
        cmd.Parameters.AddWithValue("end", end);
        await cmd.ExecuteNonQueryAsync();
        return periodId;
    }

    private async Task<string?> StatusAsync(DateOnly start, DateOnly end)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT status FROM approval_periods WHERE employee_id = @e AND period_start = @s AND period_end = @p", conn);
        cmd.Parameters.AddWithValue("e", EmployeeId);
        cmd.Parameters.AddWithValue("s", start);
        cmd.Parameters.AddWithValue("p", end);
        return (string?)await cmd.ExecuteScalarAsync();
    }

#pragma warning disable CA2100 // every sql here is a hardcoded literal; values flow through parameters.
    private async Task<int> CountAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }
#pragma warning restore CA2100

    private sealed class OkHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new OkHandler());

        private sealed class OkHandler : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
                => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}

/// <summary>
/// S145 / TASK-14512-T (Step 5a, Codex WARNING), re-pinned at S150 TASK-15070 (W3-11) — the ENDPOINT-level twin of
/// <see cref="PriorMonthExportRaceTests"/>, driven through the REAL Payroll host (<c>POST /api/payroll/calculate-and-export</c>):
/// an export of October completes while another transaction holds September's approval row locked. This is the observable proof
/// that "Do 7", the previous-month lock the host used to thread into the export, is gone.
///
/// <para>
/// <b>Plain language.</b> The host used to hand the export "re-check September under a row lock", so a reopen of September in flight
/// made the request wait, then refuse with a 409. October no longer depends on September's approval, so the request is answered
/// without waiting: 200, and October's export is recorded.
/// </para>
///
/// <para>
/// <b>Harness.</b> The house host harness (<c>PayrollHostFactory</c> over a Testcontainers Postgres with the full <c>init.sql</c>,
/// exactly as <c>PayrollHostWeeklyTests</c> sets it up), with the shared Rule Engine STUB behind it plus the
/// delivery-POST-answers-200 swap. The stub's default handler returns a <c>NORMAL_HOURS</c> line item per recorded entry, so
/// seeding October's weekdays as <c>time_entries_projection</c> rows (payroll reads its own hours; the body carries none) gives the
/// calculation export lines. No real engine is needed: no figure is asserted, only the status and what was written.
/// </para>
///
/// <para>
/// <b>Why it is deterministic.</b> Connection A holds September's approval row <c>FOR UPDATE</c> for the whole fact. The request
/// is started and the test waits, bounded, for it to <i>complete</i> while A still holds the row: a positive event that only
/// happens when no step of the request reads that row under a lock.
/// </para>
///
/// Kind F (Docker, CI-pending). Red conditions: on <c>0bd46dfa</c> the export's <c>FOR SHARE</c> recheck of September blocked behind
/// A, the request did not complete within the bound, and the fact failed on its first assertion (after A's rollback the request
/// answered 409 naming September, or 200, by timing). A host that again threads the previous month into the
/// export context fails it the same way.
/// </summary>
[Trait("Category", "Docker")]
public sealed class PriorMonthExportRaceHostTests : IAsyncLifetime
{
    private const string ImageTag = "postgres:16-alpine";
    private const string OrgId = "STY_S145_RACE";
    private const string AgreementCode = "HK";
    private const string OkVersion = "OK26";
    private const string EmployeeId = "EMP-S145-RACE-HOST";

    private static readonly DateOnly Sep01 = new(2026, 9, 1);
    private static readonly DateOnly Sep30 = new(2026, 9, 30);
    private static readonly DateOnly Oct01 = new(2026, 10, 1);
    private static readonly DateOnly Oct31 = new(2026, 10, 31);

    private PostgreSqlContainer _container = null!;
    private string _connectionString = null!;
    private DbConnectionFactory _db = null!;
    private PayrollHostFactory _factory = null!;
    private long _outboxSeq = 5000;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder(ImageTag)
            .WithDatabase("statstid_test")
            .WithUsername("statstid")
            .WithPassword("statstid_test")
            .Build();
        await _container.StartAsync();

        _connectionString = _container.GetConnectionString();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_connectionString);
        _db = new DbConnectionFactory(_connectionString);
        await Segmentation.TestFixtures.SeedWageTypeMappingsAsync(_db);

        _factory = new PayrollHostFactory(_connectionString, new RuleRegistry().GetAll());
    }

    public async Task DisposeAsync()
    {
        if (_factory is not null)
            await _factory.DisposeAsync();
        if (_container is not null)
            await _container.DisposeAsync();
    }

    [Fact]
    public async Task CalculateAndExport_October_CompletesWhileAnotherTransactionHoldsSeptembersApprovalRow_RecordsTheExport()
    {
        Assert.Equal(DayOfWeek.Thursday, Oct01.DayOfWeek); // October opens mid-week
        await using (var conn = _db.Create())
        {
            await conn.OpenAsync();
            await RegressionSeed.SeedEmployeeAsync(
                conn, EmployeeId, OrgId, AgreementCode, OkVersion, partTimeFraction: 1.0m);
        }
        await SeedApprovalAsync(Sep01, Sep30);
        await SeedApprovalAsync(Oct01, Oct31);
        for (var d = Oct01; d <= Oct31; d = d.AddDays(1))
        {
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                await SeedHoursAsync(d, 7.4m);
        }

        var host = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IHttpClientFactory>();
            services.AddSingleton<IHttpClientFactory>(new DeliveringClientFactory());
        }));

        // Connection A plays a reopen of September in flight: it holds that approval row FOR UPDATE and never ends its transaction here.
        await using var reopen = new NpgsqlConnection(_connectionString);
        await reopen.OpenAsync();
        await using var reopenTx = await reopen.BeginTransactionAsync();
        Task<(HttpStatusCode Status, string Json)>? response = null;
        try
        {
            await using (var lockCmd = new NpgsqlCommand(
                """
                SELECT status FROM approval_periods
                WHERE employee_id = @e AND period_start = @s AND period_end = @p
                FOR UPDATE
                """, reopen, reopenTx))
            {
                lockCmd.Parameters.AddWithValue("e", EmployeeId);
                lockCmd.Parameters.AddWithValue("s", Sep01);
                lockCmd.Parameters.AddWithValue("p", Sep30);
                Assert.Equal("APPROVED", (string?)await lockCmd.ExecuteScalarAsync());
            }

            response = Task.Run(() => PostCalculateAndExportAsync(host));
            var finished = await Task.WhenAny(response, Task.Delay(TimeSpan.FromSeconds(60))) == response;
            Assert.True(finished,
                "the request did not complete while a transaction held September's approval row: the host or the export still " +
                $"takes a lock on the previous month (request task status: {response.Status}).{PriorMonthExportRaceTests.DescribeFault(response)}");

            var (status, json) = await response;
            Assert.True(status == HttpStatusCode.OK, $"expected 200, got {(int)status}: {json}");
            using var doc = JsonDocument.Parse(json);
            Assert.True(doc.RootElement.GetProperty("success").GetBoolean(), json);
        }
        finally
        {
            // Never leave the lock held (a failed assertion above must not hang the container teardown).
            await reopenTx.RollbackAsync();
            if (response is not null)
            {
                try { await response; } catch { /* the assertions above report the outcome */ }
            }
        }

        // October's export is recorded (the record IS the export lock, ADR-034), with its event, manifest and legacy completion event.
        Assert.Equal(1, await CountAsync(
            "SELECT COUNT(*) FROM payroll_export_records WHERE employee_id = @e AND year = 2026 AND month = 10", ("e", EmployeeId)));
        Assert.Equal(1, await CountAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @s AND event_type = 'PayrollExportGenerated'",
            ("s", $"employee-{EmployeeId}")));
        Assert.Equal(1, await CountAsync(
            "SELECT COUNT(*) FROM segment_manifests WHERE employee_id = @e", ("e", EmployeeId)));
        Assert.Equal(1, await CountAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @s AND event_type = 'PeriodCalculationCompleted'",
            ("s", $"period-calc-{EmployeeId}-2026-10-01")));

        // September stands as it was, October APPROVED.
        Assert.Equal("APPROVED", await StatusAsync(Sep01, Sep30));
        Assert.Equal("APPROVED", await StatusAsync(Oct01, Oct31));
    }

    // ─── HTTP ────────────────────────────────────────────────────────────

    private static async Task<(HttpStatusCode Status, string Json)> PostCalculateAndExportAsync(
        WebApplicationFactory<RetroactiveCorrectionService> host)
    {
        var body = new
        {
            profile = new EmploymentProfile
            {
                EmployeeId = EmployeeId,
                AgreementCode = AgreementCode,
                OkVersion = OkVersion,
                EmploymentCategory = "Standard",
                PartTimeFraction = 1.0m,
                OrgId = OrgId,
            },
            entries = Array.Empty<TimeEntry>(),
            absences = Array.Empty<AbsenceEntry>(),
            periodStart = Oct01,
            periodEnd = Oct31,
            // S146 R-14: no opening balance in the body — it comes from the recorded ledger; any value is now a 400.
        };
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/payroll/calculate-and-export")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", MintGlobalAdminToken());
        var httpResponse = await host.CreateClient().SendAsync(request);
        return (httpResponse.StatusCode, await httpResponse.Content.ReadAsStringAsync());
    }

    private static string MintGlobalAdminToken()
    {
        var tokenService = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = PayrollHostFactory.DevSigningKey,
            ExpirationMinutes = 60,
        });
        return tokenService.GenerateToken(
            employeeId: "ROOT-S145-RACE",
            name: "ROOT-S145-RACE",
            role: StatsTidRoles.GlobalAdmin,
            agreementCode: "AC",
            orgId: null,
            scopes: new[] { new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL") });
    }

    /// <summary>POST /api/payroll/receive (the post-commit delivery) answers 200; every other outbound
    /// call goes to the shared Rule Engine stub. Same shape as the host suites' delivering factory.</summary>
    private sealed class DeliveringClientFactory : IHttpClientFactory
    {
        private readonly HttpMessageHandler _handler = new Segmentation.TestFixtures.StubHandler(request =>
            request.Method == HttpMethod.Post
            && string.Equals(request.RequestUri?.AbsolutePath, "/api/payroll/receive", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.OK)
                : Segmentation.TestFixtures.DefaultRuleEngineHandler(request));

        public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
    }

    // ─── Seeding and reads ───────────────────────────────────────────────

    private async Task SeedApprovalAsync(DateOnly periodStart, DateOnly periodEnd)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO approval_periods (
                period_id, employee_id, org_id, period_start, period_end, period_type, status,
                submitted_at, submitted_by, approved_by, approved_at, agreement_code, ok_version)
            VALUES (
                gen_random_uuid(), @emp, @org, @start, @end, 'MONTHLY', 'APPROVED',
                NOW(), @emp, 'ROOT-S145-RACE', NOW(), @agreement, @ok)
            """, conn);
        cmd.Parameters.AddWithValue("emp", EmployeeId);
        cmd.Parameters.AddWithValue("org", OrgId);
        cmd.Parameters.AddWithValue("start", periodStart);
        cmd.Parameters.AddWithValue("end", periodEnd);
        cmd.Parameters.AddWithValue("agreement", AgreementCode);
        cmd.Parameters.AddWithValue("ok", OkVersion);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }

    /// <summary>One RAW time-entry projection row (a current TIME_POST row), the shape the real-engine host
    /// facts seed.</summary>
    private async Task SeedHoursAsync(DateOnly date, decimal hours)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO time_entries_projection
                (event_id, employee_id, date, hours, agreement_code, ok_version,
                 voluntary_unsocial_hours, occurred_at, outbox_id)
            VALUES
                (gen_random_uuid(), @emp, @date, @hours, @agreement, @ok, FALSE, NOW(), @outbox)
            """, conn);
        cmd.Parameters.AddWithValue("emp", EmployeeId);
        cmd.Parameters.AddWithValue("date", date);
        cmd.Parameters.AddWithValue("hours", hours);
        cmd.Parameters.AddWithValue("agreement", AgreementCode);
        cmd.Parameters.AddWithValue("ok", OkVersion);
        cmd.Parameters.AddWithValue("outbox", _outboxSeq++);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }

    private async Task<string?> StatusAsync(DateOnly start, DateOnly end)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT status FROM approval_periods WHERE employee_id = @e AND period_start = @s AND period_end = @p", conn);
        cmd.Parameters.AddWithValue("e", EmployeeId);
        cmd.Parameters.AddWithValue("s", start);
        cmd.Parameters.AddWithValue("p", end);
        return (string?)await cmd.ExecuteScalarAsync();
    }

#pragma warning disable CA2100 // every sql here is a hardcoded literal; values flow through parameters.
    private async Task<int> CountAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }
#pragma warning restore CA2100
}
