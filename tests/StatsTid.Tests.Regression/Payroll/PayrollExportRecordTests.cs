using System.Net;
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
/// S90 / TASK-9002 (ADR-034) — regression tests for the ATOMIC payroll-export refactor:
/// the per-(employee, year, month) lock record, idempotency, the B2 APPROVED <c>FOR UPDATE</c>
/// re-check, the B4 month-spanning rejection (the multi-month / multi-employee grouping is gone: S147 R-G9, one month per call), the
/// <c>PayrollExportGenerated</c> event emission to <c>outbox_events</c>, the audit row, and the
/// zero-line no-lock rule.
///
/// <para>
/// The idempotency tests are RED on the pre-refactor <c>ExportAsync(lines, ct)</c> (which wrote a
/// fresh <c>outbox_messages</c> row on every call and NO <c>payroll_export_records</c> row, so a
/// 2nd call duplicated rather than no-op'd and there was no lock to read).
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class PayrollExportRecordTests : IAsyncLifetime
{
    private Segmentation.TestFixtures.DockerHarness _harness = null!;
    private PayrollExportService _service = null!;

    private const string OrgId = "ORG_PAYEXP";

    public async Task InitializeAsync()
    {
        _harness = await Segmentation.TestFixtures.DockerHarness.StartAsync();
        // outbox_events + schema_migrations; audit_projection + organizations + users; the new tables.
        await OutboxTestSchema.ApplyAsync(_harness.ConnectionString);
        await AuditProjectionTestSchema.ApplyAsync(_harness.ConnectionString);
        await PayrollExportRecordsTestSchema.ApplyAsync(_harness.ConnectionString);

        await using (var conn = new NpgsqlConnection(_harness.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                @"INSERT INTO organizations (org_id, org_name, org_type, materialized_path)
                  VALUES (@id, 'Payroll Export Test Org', 'ORGANISATION', @path)
                  ON CONFLICT DO NOTHING", conn);
            cmd.Parameters.AddWithValue("id", OrgId);
            cmd.Parameters.AddWithValue("path", $"/{OrgId}/");
            await cmd.ExecuteNonQueryAsync();
        }

        _service = BuildService();
    }

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    private PayrollExportService BuildService()
    {
        var factory = _harness.Factory;
        var eventStore = new PostgresEventStore(factory, new OutboxServiceContext("payroll"));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["ServiceUrls:MockPayroll"] = "http://mock-payroll-test" }).Build();
        return new PayrollExportService(
            new OkHttpClientFactory(),
            factory,
            eventStore,
            new AuditProjectionRepository(factory),
            new PayrollExportGeneratedAuditMapper(),
            configuration,
            NullLogger<PayrollExportService>.Instance);
    }

    private static PayrollExportContext CalcAndExportContext(Guid periodId) => new()
    {
        PeriodId = periodId,
        Source = "CALCULATE_AND_EXPORT",
        ActorId = "admin-test",
        ActorRole = "GlobalAdmin",
        ResolvedTargetOrgId = OrgId,
    };

    private static PayrollExportContext RawExportContext() => new()
    {
        PeriodId = null,
        Source = "EXPORT_PERIOD",
        ActorId = "admin-test",
        ActorRole = "GlobalAdmin",
        ResolvedTargetOrgId = OrgId,
    };

    private static PayrollExportLine Line(
        string employeeId, int year, int month, string wageType = "SLS_0110",
        decimal hours = 7.4m, decimal amount = 1000m) => new()
    {
        EmployeeId = employeeId,
        WageType = wageType,
        Hours = hours,
        Amount = amount,
        PeriodStart = new DateOnly(year, month, 1),
        PeriodEnd = new DateOnly(year, month, DateTime.DaysInMonth(year, month)),
        OkVersion = "OK24",
        SourceTimeType = "NORMAL_HOURS",
    };

    private async Task<Guid> SeedApprovedPeriodAsync(string employeeId, int year, int month, string status = "APPROVED")
    {
        var periodId = Guid.NewGuid();
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO approval_periods
                (period_id, employee_id, org_id, period_start, period_end, period_type, status, agreement_code, ok_version)
            VALUES
                (@pid, @emp, @org, @start, @end, 'MONTHLY', @status, 'AC', 'OK24')
            """, conn);
        cmd.Parameters.AddWithValue("pid", periodId);
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("org", OrgId);
        cmd.Parameters.AddWithValue("start", new DateOnly(year, month, 1));
        cmd.Parameters.AddWithValue("end", new DateOnly(year, month, DateTime.DaysInMonth(year, month)));
        cmd.Parameters.AddWithValue("status", status);
        await cmd.ExecuteNonQueryAsync();
        return periodId;
    }

    private async Task<int> CountRecordsAsync(string employeeId, int year, int month)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM payroll_export_records WHERE employee_id=@e AND year=@y AND month=@m", conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("y", year);
        cmd.Parameters.AddWithValue("m", month);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private async Task<int> CountExportEventsAsync(string employeeId)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id=@s AND event_type='PayrollExportGenerated'", conn);
        cmd.Parameters.AddWithValue("s", $"employee-{employeeId}");
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private async Task<int> CountAuditRowsAsync()
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM audit_projection WHERE event_type='PayrollExportGenerated'", conn);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    // ════════════════════════════════════════════════════════════════════════
    //  Idempotency (RED on the pre-refactor behaviour)
    // ════════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task SecondExport_SameApprovedMonth_SameContent_IsNoOp_NoDuplicateRecordOrEvent()
    {
        const string emp = "EMP_IDEM";
        var periodId = await SeedApprovedPeriodAsync(emp, 2026, 1);
        var lines = new[] { Line(emp, 2026, 1) };

        var first = await _service.ExportAsync(lines, CalcAndExportContext(periodId));
        Assert.True(first.Success);

        // RED-on-old: pre-refactor, a 2nd call wrote ANOTHER outbox_messages row (no record table at
        // all); now it is an idempotent no-op returning the SAME export id.
        var second = await _service.ExportAsync(lines, CalcAndExportContext(periodId));
        Assert.True(second.Success);
        Assert.Equal(first.ExportId, second.ExportId);

        Assert.Equal(1, await CountRecordsAsync(emp, 2026, 1));
        Assert.Equal(1, await CountExportEventsAsync(emp)); // exactly ONE event, not two
    }

    [Fact]
    public async Task SecondExport_SameApprovedMonth_DifferentContent_Throws409Conflict()
    {
        const string emp = "EMP_DIFF";
        var periodId = await SeedApprovedPeriodAsync(emp, 2026, 2);

        var first = await _service.ExportAsync(new[] { Line(emp, 2026, 2, amount: 1000m) }, CalcAndExportContext(periodId));
        Assert.True(first.Success);

        // Different content (amount changed) for the SAME (employee, year, month) → must reject.
        var ex = await Assert.ThrowsAsync<PayrollExportConflictException>(
            () => _service.ExportAsync(new[] { Line(emp, 2026, 2, amount: 9999m) }, CalcAndExportContext(periodId)));
        Assert.Contains("already has a payroll export", ex.Message);

        // The original record + event remain singular; the rejected attempt wrote nothing.
        Assert.Equal(1, await CountRecordsAsync(emp, 2026, 2));
        Assert.Equal(1, await CountExportEventsAsync(emp));
    }

    [Fact]
    public async Task ReorderedLines_SameMonth_HashesIdentically_NoOp()
    {
        const string emp = "EMP_ORDER";
        var periodId = await SeedApprovedPeriodAsync(emp, 2026, 3);
        var a = Line(emp, 2026, 3, wageType: "SLS_0110", amount: 100m);
        var b = Line(emp, 2026, 3, wageType: "SLS_0220", amount: 200m);

        var first = await _service.ExportAsync(new[] { a, b }, CalcAndExportContext(periodId));
        // Reordered → same content hash → idempotent no-op (not a 409).
        var second = await _service.ExportAsync(new[] { b, a }, CalcAndExportContext(periodId));

        Assert.Equal(first.ExportId, second.ExportId);
        Assert.Equal(1, await CountRecordsAsync(emp, 2026, 3));
    }

    // ════════════════════════════════════════════════════════════════════════
    //  B4 — month-spanning rejection (the multi-month / multi-employee grouping facts were deleted in S147 SEC-054:
    //  an export is exactly one (employee, year, month) per call (S147 owner ruling R-G9), so lines of two months or
    //  two employees are refused before any connection; see PayrollExportMoreThanOneMonthTests)
    // ════════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task MonthSpanningLine_IsRejected_NoRecordWritten()
    {
        var spanning = new PayrollExportLine
        {
            EmployeeId = "EMP_SPAN",
            WageType = "SLS_0110",
            Hours = 10m,
            Amount = 500m,
            PeriodStart = new DateOnly(2026, 6, 15),
            PeriodEnd = new DateOnly(2026, 7, 15), // spans June→July
            OkVersion = "OK24",
            SourceTimeType = "NORMAL_HOURS",
        };

        var ex = await Assert.ThrowsAsync<PayrollExportConflictException>(
            () => _service.ExportAsync(new[] { spanning }, RawExportContext()));
        Assert.Contains("spans more than one calendar month", ex.Message);

        Assert.Equal(0, await CountRecordsAsync("EMP_SPAN", 2026, 6));
        Assert.Equal(0, await CountRecordsAsync("EMP_SPAN", 2026, 7));
    }

    // ════════════════════════════════════════════════════════════════════════
    //  B2 — the APPROVED FOR UPDATE re-check
    // ════════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task NonApprovedPeriod_AtExportTime_AbortsTx_NoRecordWritten()
    {
        const string emp = "EMP_NOTAPP";
        // The period exists but is SUBMITTED (e.g. a concurrent reopen flipped it before export).
        var periodId = await SeedApprovedPeriodAsync(emp, 2026, 8, status: "SUBMITTED");

        var ex = await Assert.ThrowsAsync<PayrollExportConflictException>(
            () => _service.ExportAsync(new[] { Line(emp, 2026, 8) }, CalcAndExportContext(periodId)));
        Assert.Contains("not APPROVED", ex.Message);

        Assert.Equal(0, await CountRecordsAsync(emp, 2026, 8));
        Assert.Equal(0, await CountExportEventsAsync(emp));
    }

    [Fact]
    public async Task MissingPeriod_AtExportTime_AbortsTx_NoRecordWritten()
    {
        const string emp = "EMP_NOPERIOD";
        var ex = await Assert.ThrowsAsync<PayrollExportConflictException>(
            () => _service.ExportAsync(new[] { Line(emp, 2026, 9) }, CalcAndExportContext(Guid.NewGuid())));
        Assert.Contains("not found", ex.Message);
        Assert.Equal(0, await CountRecordsAsync(emp, 2026, 9));
    }

    // ════════════════════════════════════════════════════════════════════════
    //  Emission + audit + zero-line
    // ════════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task Export_EmitsEventOnEmployeeStream_AndWritesAuditRow()
    {
        const string emp = "EMP_EMIT";
        var periodId = await SeedApprovedPeriodAsync(emp, 2026, 10);

        var auditBefore = await CountAuditRowsAsync();
        await _service.ExportAsync(new[] { Line(emp, 2026, 10) }, CalcAndExportContext(periodId));

        Assert.Equal(1, await CountExportEventsAsync(emp)); // stream_id = employee-EMP_EMIT
        Assert.Equal(auditBefore + 1, await CountAuditRowsAsync());

        // Audit row carries the resolved target org + the employee resource id (TENANT_TARGETED).
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            @"SELECT visibility_scope, target_org_id, target_resource_id
              FROM audit_projection WHERE event_type='PayrollExportGenerated' AND target_resource_id=@emp", conn);
        cmd.Parameters.AddWithValue("emp", emp);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("TENANT_TARGETED", reader.GetString(0));
        Assert.Equal(OrgId, reader.GetString(1));
        Assert.Equal(emp, reader.GetString(2));
    }

    [Fact]
    public async Task ZeroLines_WritesNoRecord_NoEvent()
    {
        const string emp = "EMP_ZERO";
        var periodId = await SeedApprovedPeriodAsync(emp, 2026, 11);

        var result = await _service.ExportAsync(Array.Empty<PayrollExportLine>(), CalcAndExportContext(periodId));
        Assert.True(result.Success); // a benign no-op

        Assert.Equal(0, await CountRecordsAsync(emp, 2026, 11));
        Assert.Equal(0, await CountExportEventsAsync(emp));
    }

    [Fact]
    public async Task RecordRow_CapturesManifest_ContentHash_AndSource()
    {
        const string emp = "EMP_MANIFEST";
        var periodId = await SeedApprovedPeriodAsync(emp, 2026, 12);
        await _service.ExportAsync(new[] { Line(emp, 2026, 12) }, CalcAndExportContext(periodId));

        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            @"SELECT period_id, content_hash, source, original_lines::text, current_effective_lines::text
              FROM payroll_export_records WHERE employee_id=@e AND year=2026 AND month=12", conn);
        cmd.Parameters.AddWithValue("e", emp);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(periodId, reader.GetGuid(0));
        Assert.False(string.IsNullOrWhiteSpace(reader.GetString(1)));   // content_hash
        Assert.Equal("CALCULATE_AND_EXPORT", reader.GetString(2));       // source
        // original_lines == current_effective_lines on a first export (B3: corrections update the latter).
        Assert.Equal(reader.GetString(3), reader.GetString(4));
        Assert.Contains("SLS_0110", reader.GetString(3));               // the manifest holds the line
    }

    // ── S146 Step 7a (R-54, TASK-14610-T): the export event names its manifest ──────────────────────────
    // Status: Docker-gated, CI-pending until C-2 (never locally green). The RED of each fact is argued in its docstring.

    /// <summary>A calculating route's flex-ledger write for one (employee, year, month): the opening 0, a closing of -7.40
    /// and <c>LEDGER_START</c>, with the flex outcome a tracked month stores (S150 R-D60: <c>ExportAsync</c> refuses a
    /// tracked write without one): no cap configured, nothing removed or left out, no exit, no minus cap, and the month
    /// wholly on the scheme; the under-lock recheck answers "unchanged" (the ledger is not what these facts probe).
    /// <paramref name="withOutcome"/> false leaves the outcome out (the refusal's own fact).</summary>
    private static FlexLedgerWrite LedgerWrite(string employeeId, int year, int month, bool withOutcome = true) => new()
    {
        EmployeeId = employeeId,
        Year = year,
        Month = month,
        Provenance = "LEDGER_START",
        OpeningBalance = 0m,
        ClosingBalance = -7.40m,
        FlexOutcome = withOutcome
            ? new RecordedFlexOutcome(
                "NO_CAP_CONFIGURED", 0m, null, null, null, null, null, null, 0m,
                StatsTid.Tests.Regression.TestSupport.FlexLedgerSeed.DefaultStretches(new DateOnly(year, month, 1)))
            : null,
        RecheckUnderLock = (_, _, _) => Task.CompletedTask,
    };

    private static PayrollExportContext CalculatingContext(
        Guid periodId, string employeeId, int year, int month, Guid? manifestId, bool withOutcome = true) => new()
    {
        PeriodId = periodId,
        Source = "CALCULATE_AND_EXPORT",
        ActorId = "admin-test",
        ActorRole = "GlobalAdmin",
        ResolvedTargetOrgId = OrgId,
        FlexLedger = LedgerWrite(employeeId, year, month, withOutcome),
        // A calculating context carries the pay-inputs recheck (ExportAsync refuses one without it); this fact is not about it, so it is a no-op (PIL, B-2).
        PayInputsRecheck = _ => Task.CompletedTask,
        ManifestId = manifestId,
    };

    private async Task<string> ReadEventPayloadAsync(string employeeId)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            @"SELECT event_payload::text FROM outbox_events
              WHERE stream_id=@s AND event_type='PayrollExportGenerated' ORDER BY outbox_id DESC LIMIT 1", conn);
        cmd.Parameters.AddWithValue("s", $"employee-{employeeId}");
        var payload = await cmd.ExecuteScalarAsync() as string;
        Assert.True(payload is not null, $"no PayrollExportGenerated event for {employeeId}");
        return payload!;
    }

    private async Task<string> ReadAuditDetailsAsync(string employeeId)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            @"SELECT details::text FROM audit_projection
              WHERE event_type='PayrollExportGenerated' AND target_resource_id=@e
              ORDER BY projected_at DESC, outbox_id DESC LIMIT 1", conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        var details = await cmd.ExecuteScalarAsync() as string;
        Assert.True(details is not null, $"no PayrollExportGenerated audit row for {employeeId}");
        return details!;
    }

    private async Task<int> CountAuditRowsForAsync(string employeeId)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM audit_projection WHERE event_type='PayrollExportGenerated' AND target_resource_id=@e", conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private async Task AssertNothingWrittenAsync(string employeeId, int year, int month)
    {
        Assert.Equal(0, await CountRecordsAsync(employeeId, year, month));
        Assert.Equal(0, await CountExportEventsAsync(employeeId));
        Assert.Equal(0, await CountAuditRowsForAsync(employeeId));
    }

    /// <summary>
    /// R-54 (kind N: names <c>PayrollExportContext.ManifestId</c> and <c>PayrollExportGenerated.ManifestId</c>). A
    /// calculating export (<c>FlexLedger</c> set, <c>ManifestId = X</c>) emits an event whose <c>outbox_events</c> payload
    /// AND whose <c>audit_projection</c> details both carry <c>manifestId = X</c> (Guid "D" form).
    ///
    /// <para><b>Red conditions.</b> A service that does not copy <c>context.ManifestId</c> onto the event (the mutation: delete
    /// <c>ManifestId = context.ManifestId</c> from the event initializer) writes neither key, so both equalities fail on a
    /// missing key. CI-pending.</para>
    /// </summary>
    [Fact]
    public async Task Export_CalculatingContext_EventAndAuditRow_CarryManifestId()
    {
        const string emp = "EMP_MFID_SET";
        var manifest = Guid.Parse("a1b2c3d4-0000-4000-8000-00000000d054");
        var periodId = await SeedApprovedPeriodAsync(emp, 2026, 8);

        await _service.ExportAsync(
            new[] { Line(emp, 2026, 8) }, CalculatingContext(periodId, emp, 2026, 8, manifest));

        using var evt = System.Text.Json.JsonDocument.Parse(await ReadEventPayloadAsync(emp));
        Assert.Equal(manifest.ToString("D"), evt.RootElement.GetProperty("manifestId").GetString());
        using var audit = System.Text.Json.JsonDocument.Parse(await ReadAuditDetailsAsync(emp));
        Assert.Equal(manifest.ToString("D"), audit.RootElement.GetProperty("manifestId").GetString());
    }

    /// <summary>
    /// R-54 (kind R). A non-calculating export (no <c>FlexLedger</c>, no <c>ManifestId</c>; S147 SEC-054: it carries an approval period now, the raw routes that sent none are retired) names no manifest: the audit details omit the
    /// <c>manifestId</c> key (the mapper writes no nulls) and the event payload carries no manifest value.
    ///
    /// <para><b>Red conditions.</b> A service or mapper that stamps a manifest on the raw route (an empty Guid, say) fails
    /// <c>DoesNotContain</c> on the audit details and the absent check on the event. Holds today. CI-pending.</para>
    /// </summary>
    [Fact]
    public async Task Export_RawContext_EventOmitsManifestId()
    {
        const string emp = "EMP_MFID_RAW";
        var periodId = await SeedApprovedPeriodAsync(emp, 2026, 8); // S147 SEC-054: was RawExportContext() (no period); the assertions are unchanged

        await _service.ExportAsync(new[] { Line(emp, 2026, 8) }, CalcAndExportContext(periodId));

        using var evt = System.Text.Json.JsonDocument.Parse(await ReadEventPayloadAsync(emp));
        var hasValue = evt.RootElement.TryGetProperty("manifestId", out var m)
            && m.ValueKind != System.Text.Json.JsonValueKind.Null;
        Assert.False(hasValue, "a raw export's event names no manifest");
        Assert.DoesNotContain("manifestId", await ReadAuditDetailsAsync(emp));
    }

    /// <summary>
    /// R-54 (kind N). A calculating export (<c>FlexLedger</c> set) whose context names no manifest (<c>ManifestId</c> null) is
    /// refused with <see cref="InvalidOperationException"/> BEFORE the transaction opens: no record, no event, no audit row.
    ///
    /// <para><b>Red conditions.</b> MUTATION: delete the guard in <c>PayrollExportService.ExportAsync</c> (the
    /// <c>context.ManifestId is not { } ... throw</c> block): the export then succeeds, so <c>ThrowsAsync</c> fails with "no
    /// exception was thrown". CI-pending.</para>
    /// </summary>
    [Fact]
    public async Task Export_CalculatingContext_WithoutManifestId_Throws_NothingWritten()
    {
        const string emp = "EMP_MFID_NULL";
        var periodId = await SeedApprovedPeriodAsync(emp, 2026, 8);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.ExportAsync(
            new[] { Line(emp, 2026, 8) }, CalculatingContext(periodId, emp, 2026, 8, manifestId: null)));

        await AssertNothingWrittenAsync(emp, 2026, 8);
    }

    /// <summary>
    /// R-54 (kind N). The same refusal for an EMPTY manifest id (<c>Guid.Empty</c>, the "no persisted manifest" meaning the
    /// request-log stamp gives it): refused, nothing written.
    ///
    /// <para><b>Red conditions.</b> MUTATION: drop the <c>|| manifestId == Guid.Empty</c> arm of the guard: the export succeeds
    /// and writes an event naming the all-zero Guid, so <c>ThrowsAsync</c> fails. CI-pending.</para>
    /// </summary>
    [Fact]
    public async Task Export_CalculatingContext_EmptyManifestId_Throws_NothingWritten()
    {
        const string emp = "EMP_MFID_EMPTY";
        var periodId = await SeedApprovedPeriodAsync(emp, 2026, 8);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.ExportAsync(
            new[] { Line(emp, 2026, 8) }, CalculatingContext(periodId, emp, 2026, 8, Guid.Empty)));

        await AssertNothingWrittenAsync(emp, 2026, 8);
    }

    /// <summary>
    /// S150 R-D60 (TASK-15043's declared deviation 4; ADR-043 D6). <b>Kind N</b> (names <c>FlexLedgerWrite.FlexOutcome</c>,
    /// which this sprint creates). A calculating export of a TRACKED month (<c>LEDGER_START</c>, balances set) whose
    /// flex-ledger write carries no flex outcome is refused with <see cref="InvalidOperationException"/>, inside the
    /// transaction and before the insert, the way a missing balance is: the message says the write "carries no flex
    /// outcome" and that nothing was written, and no record, no event and no audit row exist. A tracked month always stores
    /// its cap state, removed hours, daily excess and stretches (the CHECK <c>payroll_export_records_balances_paired</c>
    /// requires them), so a write without them is a defect in the calculating route, named here rather than left to the
    /// CHECK's 23514.
    /// <para><b>Red conditions (N).</b> Task-local mutation <c>15043-T/L-5</c>: the guard's <c>?? throw</c> replaced by the
    /// null-forgiving <c>!</c> in <c>PayrollExportService.ExportAsync</c>; the INSERT then binds nine nulls and the CHECK
    /// refuses it with a <c>PostgresException</c> (23514), so <c>Assert.ThrowsAsync&lt;InvalidOperationException&gt;</c>
    /// fails on the exception type. Docker: CI-pending.</para>
    /// </summary>
    [Fact]
    public async Task Export_TrackedWrite_WithoutFlexOutcome_Throws_NothingWritten()
    {
        const string emp = "EMP_NO_OUTCOME";
        var manifest = Guid.Parse("a1b2c3d4-0000-4000-8000-0000000f1e43");
        var periodId = await SeedApprovedPeriodAsync(emp, 2026, 8);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => _service.ExportAsync(
            new[] { Line(emp, 2026, 8) }, CalculatingContext(periodId, emp, 2026, 8, manifest, withOutcome: false)));

        Assert.Contains("carries no flex outcome", ex.Message);
        Assert.Contains("Nothing was written", ex.Message);
        await AssertNothingWrittenAsync(emp, 2026, 8);
    }

    // ── A stub IHttpClientFactory whose client always returns 200 OK (mock-payroll delivery). ──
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
