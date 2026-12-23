using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using NpgsqlTypes;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.AuditMappers;
using StatsTid.Infrastructure.Outbox;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>A full-schema database with one organisation, and nothing shared between tests but the schema.</summary>
public sealed class PayrollNoUserRowDatabase : IAsyncLifetime
{
    private TestFixtures.DockerHarness _harness = null!;

    public const string OrgId = "ORG_S154_NOROW";

    public string ConnectionString => _harness.ConnectionString;

    public DbConnectionFactory Factory => _harness.Factory;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(ConnectionString);
    }

    public async Task DisposeAsync()
    {
        if (_harness is not null)
            await _harness.DisposeAsync();
    }
}

/// <summary>
/// S154 TASK-15413 (ruling 5a-w1, point 6; contract K5): both payroll services take the audit row's target organisation
/// from the employee's <c>users</c> row. Called directly for an employee without one, each throws and stores nothing:
/// no record or correction, no event, no audit row, no message. A calculation's own manifest is written before the
/// transaction and is not counted. Each test first does the same thing for an employee who has a row, which succeeds.
///
/// Docker-gated: CI-verified, never locally green.
/// </summary>
[Trait("Category", "Docker")]
public sealed class PayrollNoUserRowTests(PayrollNoUserRowDatabase db) : IClassFixture<PayrollNoUserRowDatabase>
{
    private const int Year = 2026;
    private const int Month = 7;
    private const string OrgId = PayrollNoUserRowDatabase.OrgId;

    private static readonly DateOnly Start = new(Year, Month, 1);
    private static readonly DateOnly End = new(Year, Month, 31);

    /// <summary>
    /// <para><b>Guard</b> (GATE: needs K5's <c>ActorOrgId</c>): mutation: when the employee has no <c>users</c> row, fall
    /// back to <c>context.ActorOrgId</c> (or skip the audit row) instead of throwing. The export then succeeds:
    /// "Value is null", expected <c>InvalidOperationException</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GATE")]
    public async Task Export_ForAnEmployeeWithoutAUsersRow_ThrowsAndStoresNothing()
    {
        const string known = "emp_s154_export_known", unknown = "emp_s154_export_norow";
        await SeedEmployeeAsync(known);
        var service = new PayrollExportService(
            db.Factory,
            Events(),
            new AuditProjectionRepository(db.Factory),
            new PayrollExportGeneratedAuditMapper(),
            Deliveries(),
            TimeProvider.System,
            NullLogger<PayrollExportService>.Instance);

        Assert.True((await ExportAsync(service, known)).Success);
        Assert.Equal(1L, await ForEmployeeAsync("payroll_export_records", known));
        var before = await TotalsAsync();

        var error = await Record.ExceptionAsync(() => ExportAsync(service, unknown));

        Assert.IsType<InvalidOperationException>(error);
        Assert.Equal(before, await TotalsAsync());
        Assert.Equal(0L, await ForEmployeeAsync("payroll_export_records", unknown));
    }

    /// <summary>
    /// <para><b>Guard</b> (GATE: needs K5's <c>actorOrgId</c>): mutation: when the employee has no <c>users</c> row, fall
    /// back to <c>profile.OrgId</c> instead of throwing. The correction then succeeds: "Value is null", expected
    /// <c>InvalidOperationException</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GATE")]
    public async Task Recalculate_ForAnEmployeeWithoutAUsersRow_ThrowsAndStoresNothing()
    {
        const string known = "emp_s154_recalc_known", unknown = "emp_s154_recalc_norow";
        await SeedEmployeeAsync(known);
        await SeedExportRecordAsync(known);
        await SeedExportRecordAsync(unknown);

        var control = await RecalculateAsync(known);
        Assert.True(control.Success, control.ErrorMessage);
        var before = await TotalsAsync();
        var lines = await EffectiveLinesAsync(unknown);

        var error = await Record.ExceptionAsync(() => RecalculateAsync(unknown));

        Assert.IsType<InvalidOperationException>(error);
        Assert.Equal(before, await TotalsAsync());
        Assert.Equal(lines, await EffectiveLinesAsync(unknown));
    }

    private async Task SeedEmployeeAsync(string employeeId) =>
        await RegressionSeed.SeedEmployeeAsync(db.ConnectionString, employeeId, OrgId, agreementCode: "AC", okVersion: "OK26");

    private PostgresEventStore Events() => new(db.Factory, new OutboxServiceContext("payroll"));

    private PayrollDeliveryRepository Deliveries() =>
        new(db.Factory, new ConfigurationBuilder().Build(), TimeProvider.System);

    private static PayrollExportLine Line(string employeeId) => new()
    {
        EmployeeId = employeeId,
        WageType = "SLS_0110",
        Hours = 10m,
        Amount = 1000m,
        PeriodStart = Start,
        PeriodEnd = End,
        OkVersion = "OK26",
        SourceTimeType = "NORMAL_HOURS",
    };

    private async Task<ExportResult> ExportAsync(PayrollExportService service, string employeeId)
    {
        var periodId = Guid.NewGuid();
        await ExecuteAsync(
            """
            INSERT INTO organizations (org_id, org_name, org_type, materialized_path)
            VALUES (@org, 'S154 no users row', 'ORGANISATION', '/' || @org || '/')
            ON CONFLICT DO NOTHING
            """, ("org", OrgId));
        await ExecuteAsync(
            """
            INSERT INTO approval_periods
                (period_id, employee_id, org_id, period_start, period_end, period_type, status, agreement_code, ok_version)
            VALUES (@pid, @emp, @org, @start, @end, 'MONTHLY', 'APPROVED', 'AC', 'OK26')
            """, ("pid", periodId), ("emp", employeeId), ("org", OrgId), ("start", Start), ("end", End));

        return await service.ExportAsync(new[] { Line(employeeId) }, new PayrollExportContext
        {
            PeriodId = periodId,
            Source = "CALCULATE_AND_EXPORT",
            ActorId = "admin-s154",
            ActorRole = "GlobalAdmin",
            ActorOrgId = OrgId,
        });
    }

    private async Task<RetroactiveCorrectionResult> RecalculateAsync(string employeeId)
    {
        var events = Events();
        // No resolvers: the calculation runs on the caller's profile, so it succeeds for an employee with no users row
        // and only the service's own read of that row can refuse.
        var calculation = TestFixtures.BuildPcs(
            db.Factory, events,
            hoursReader: new InMemoryRecordedHoursReader(
                TestFixtures.WeekdayEntriesForPeriod(employeeId, Start, End)));
        var service = new RetroactiveCorrectionService(
            calculation,
            db.Factory,
            events,
            new AuditProjectionRepository(db.Factory),
            new RetroactiveCorrectionRequestedAuditMapper(),
            new PayrollExportRecordRepository(db.Factory),
            new PayrollCorrectionRepository(db.Factory),
            Deliveries(),
            TimeProvider.System,
            NullLogger<RetroactiveCorrectionService>.Instance);

        var profile = new EmploymentProfile
        {
            EmployeeId = employeeId,
            AgreementCode = "AC",
            OkVersion = "OK26",
            EmploymentCategory = "FULL_TIME",
            OrgId = OrgId,
        };
        return await service.RecalculateAsync(
            profile, Start, End, reason: "S154 no users row", actorId: "admin-s154", actorOrgId: OrgId);
    }

    /// <summary>A first export of the month (original equal to current), as a correction needs.</summary>
    private async Task SeedExportRecordAsync(string employeeId)
    {
        var ordered = PayrollExportManifest.OrderLines(new[] { Line(employeeId) });
        await ExecuteAsync(
            """
            INSERT INTO payroll_export_records (
                export_id, period_id, employee_id, year, month, exported_at,
                original_lines, current_effective_lines, content_hash, source)
            VALUES (@id, NULL, @emp, @year, @month, NOW(), @lines, @lines, @hash, 'CALCULATE_AND_EXPORT')
            """,
            ("id", Guid.NewGuid()), ("emp", employeeId), ("year", Year), ("month", Month),
            ("lines", new NpgsqlParameter("lines", NpgsqlDbType.Jsonb)
            {
                Value = PayrollExportManifest.Serialize(ordered),
            }),
            ("hash", PayrollExportManifest.ComputeContentHash(ordered)));
    }

    /// <summary>Everything a recording stores, over all employees: records, corrections, events, audit rows and
    /// messages.</summary>
    private async Task<(long, long, long, long, long, long)> TotalsAsync() => (
        (long)(await ScalarAsync("SELECT COUNT(*) FROM payroll_export_records"))!,
        (long)(await ScalarAsync("SELECT COUNT(*) FROM payroll_corrections"))!,
        (long)(await ScalarAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE event_type IN ('PayrollExportGenerated', 'RetroactiveCorrectionRequested')"))!,
        (long)(await ScalarAsync("SELECT COUNT(*) FROM audit_projection"))!,
        (long)(await ScalarAsync("SELECT COUNT(*) FROM payroll_deliveries"))!,
        (long)(await ScalarAsync("SELECT COUNT(*) FROM outbox_messages"))!);

    private async Task<long> ForEmployeeAsync(string table, string employeeId) =>
        (long)(await ScalarAsync($"SELECT COUNT(*) FROM {table} WHERE employee_id = @emp", ("emp", employeeId)))!;

    private async Task<string> EffectiveLinesAsync(string employeeId) =>
        (string)(await ScalarAsync(
            "SELECT current_effective_lines::text FROM payroll_export_records WHERE employee_id = @emp",
            ("emp", employeeId)))!;

    private async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters) =>
        await ScalarAsync(sql, parameters);

    private async Task<object?> ScalarAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // Every caller passes a literal of this file; the one interpolation is a table name.
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
        {
            if (value is NpgsqlParameter typed)
                cmd.Parameters.Add(typed);
            else
                cmd.Parameters.AddWithValue(name, value);
        }

        return await cmd.ExecuteScalarAsync();
    }
}
