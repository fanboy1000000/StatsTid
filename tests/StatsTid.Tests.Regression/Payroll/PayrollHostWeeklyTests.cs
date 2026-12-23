using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using NpgsqlTypes;
using StatsTid.Auth;
using StatsTid.Infrastructure;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;
using Testcontainers.PostgreSql;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S145 / TASK-14503b (R49, stub-engine half), re-pinned at S150 TASK-15070 — HOST-LEVEL pins for what the Payroll host
/// must refuse, and what it must keep letting through, once payroll calculates each month on its own days (QUAL-186): the
/// body-hours 400, a month that opens mid-week while the previous month is not approved, and Q7 (b), a recalculation that
/// names the next month.
///
/// <para>
/// <b>The story, in plain language.</b> Payroll used to settle overtime week by week, so a month that opened in the middle
/// of a week also paid the previous month's last days, and it waited for that month to be approved (a 409 naming
/// the previous month). Since S150 TASK-15070 a month is calculated on its own days, so:
/// <list type="number">
/// <item><b>Payroll reads the recorded hours itself</b> (R14). A request that still carries hours is refused with a clear 400
/// (<c>payroll-entries-not-accepted</c>) instead of silently ignoring them (H1, H2, kind R).</item>
/// <item><b>A month that opens mid-week calculates whatever the previous month's approval</b> (H3, H5, kind F). Only the flex
/// ledger's own refusals still keep months in order; they are pinned in <c>PayrollF1RetiredTests</c>.</item>
/// <item><b>A correction names the next month only when its closing balance changed</b> (Q7 (b), H12a, H12b, kind F and R, H13).
/// The Sunday test (a month ending on a Sunday names nothing, any other day names the next month) retired with the week: what is
/// left is S146's rule, a changed closing makes the next month's opening stale.</item>
/// </list>
/// </para>
///
/// <para>
/// <b>Why these facts speak only HTTP and SQL.</b> Every fact compiles against the code before and after S150 TASK-15070, so
/// each F fact's red is observed on <c>0bd46dfa</c> (see each fact's Red conditions). Everything is the stub engine behind the
/// real host: the statuses under test are decided before any rule runs, or are 200 from the stub. The host answers its
/// post-commit delivery POST with 200 (the S144 (c) rationale), so a calculation that does export is a clean 200.
/// </para>
///
/// <para>
/// <b>Fixture rules.</b> Bodies never carry hours (the two 400 facts are the exception: they send exactly one entry on
/// purpose). The month's OWN approval is seeded APPROVED wherever the route's 403 guard reads it. The previous month is left
/// unapproved by design in H3 and H5 (nothing asks for it). Calendar premises (1 October is a Thursday, so October opens
/// mid-week; 30 September is not a Sunday) are asserted on entry to every fact.
/// </para>
///
/// <para>
/// <b>"Writes nothing"</b> means no payroll data: no <c>payroll_export_records</c> row (that row IS the export lock, ADR-034),
/// no <c>segment_manifests</c> row, and — for <c>/recalculate</c> — an unchanged <c>current_effective_lines</c> baseline, no
/// correction event, no correction audit row and no idempotency marker. The refused request itself is still audited by the
/// host's audit middleware (<c>audit_log</c>), which is deliberate and not asserted either way (N-c4-4).
/// </para>
///
/// Docker-gated (Testcontainers Postgres + full <c>init.sql</c>): CI-verified, never locally green.
/// </summary>
[Trait("Category", "Docker")]
public sealed class PayrollHostWeeklyTests : IAsyncLifetime
{
    private const string ImageTag = "postgres:16-alpine";
    private const string OrgId = "STY_S145_HOST";
    private const string AgreementCode = "HK";
    private const string OkVersion = "OK26";
    private const string IsoDatePattern = @"\d{4}-\d{2}-\d{2}";

    private const string EntriesNotAcceptedKind = "payroll-entries-not-accepted";

    // Every date below is checked against its weekday in AssertCalendarPremises().
    private static readonly DateOnly Jun01 = new(2026, 6, 1);
    private static readonly DateOnly Jun02 = new(2026, 6, 2);
    private static readonly DateOnly Jun30 = new(2026, 6, 30);
    private static readonly DateOnly Sep01 = new(2026, 9, 1);
    private static readonly DateOnly Sep30 = new(2026, 9, 30);
    private static readonly DateOnly Oct01 = new(2026, 10, 1);
    private static readonly DateOnly Oct31 = new(2026, 10, 31);

    private PostgreSqlContainer _container = null!;
    private DbConnectionFactory _db = null!;
    private PayrollHostFactory _factory = null!;
    private WebApplicationFactory<RetroactiveCorrectionService>? _host;

    public async Task InitializeAsync()
    {
        AssertCalendarPremises();

        _container = new PostgreSqlBuilder(ImageTag)
            .WithDatabase("statstid_test")
            .WithUsername("statstid")
            .WithPassword("statstid_test")
            .Build();
        await _container.StartAsync();

        var cs = _container.GetConnectionString();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(cs);
        _db = new DbConnectionFactory(cs);
        await TestFixtures.SeedWageTypeMappingsAsync(_db);

        // The LIVE rule set (the registry's full classification set; three AlignedWindow rules); payroll hands the planner only the rules it evaluates.
        _factory = new PayrollHostFactory(cs, new RuleRegistry().GetAll());
    }

    public async Task DisposeAsync()
    {
        if (_factory is not null)
            await _factory.DisposeAsync();
        if (_container is not null)
            await _container.DisposeAsync();
    }

    /// <summary>The shared host with ONE swap on top: the post-commit delivery POST to mock payroll
    /// (<c>/api/payroll/receive</c>) answers 200; every other outbound call still goes to the shared
    /// Rule Engine stub. Built once per fact; derived factories are disposed with
    /// <see cref="_factory"/>.</summary>
    private WebApplicationFactory<RetroactiveCorrectionService> Host =>
        _host ??= _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IHttpClientFactory>();
            services.AddSingleton<IHttpClientFactory>(new DeliveringClientFactory());
        }));

    // ═════════════════════════════════════════════════════════════════════
    // Body hours are refused — R14 (TASK-14508)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// H1. <c>POST /api/payroll/calculate-and-export</c> for an APPROVED June 2026 whose BODY carries
    /// one time entry → <b>400</b>, <c>kind = payroll-entries-not-accepted</c>, and nothing is
    /// calculated, exported or recorded. The month is APPROVED, so the fact
    /// holds wherever the 400 sits relative to the approval guard (N1).
    ///
    /// <para>
    /// <i>Plain language:</i> payroll now reads the employee's recorded hours itself. Nobody sends
    /// hours in practice, and a caller who did could leave out a day without anyone noticing, so a
    /// body that carries hours is refused loudly rather than silently ignored.
    /// </para>
    ///
    /// Red conditions (Docker-gated — cannot run locally; CI-verified):
    /// (1) before TASK-14508 the host accepts the hours: the month calculates, exports and the
    /// delivery stub answers <b>200</b> — <c>Assert.True(status == 400)</c> trips (and an export
    /// record exists). (2) mutation MD-19 (plan § "RED evidence") — the non-empty-list 400 is removed
    /// from the calculating handlers → the same 200, the same assertion.
    /// </summary>
    [Fact]
    public async Task CalculateAndExport_BodyCarriesEntry_Returns400_WritesNothing()
    {
        const string employeeId = "EMP-S145-H1";
        await SeedEmployeeAsync(employeeId);
        await SeedApprovalAsync(employeeId, Jun01, Jun30, "APPROVED");

        var body = CalculateBody(employeeId, Jun01, Jun30,
            entries: TestFixtures.WeekdayEntriesForPeriod(employeeId, Jun02, Jun02));

        var (status, json) = await PostAsync(Host, "/api/payroll/calculate-and-export", body);

        Assert.True(status == HttpStatusCode.BadRequest, $"expected 400, got {(int)status}: {json}");
        AssertEntriesNotAccepted(json, employeeId);

        Assert.Equal(0, await CountExportRecordsAsync(employeeId));
        Assert.Equal(0, await CountManifestsAsync(employeeId));
    }

    /// <summary>
    /// H2. <c>POST /api/payroll/recalculate</c> for an APPROVED and EXPORTED June 2026 whose BODY
    /// carries one time entry → <b>400</b> <c>payroll-entries-not-accepted</c>; the export baseline
    /// (<c>current_effective_lines</c>) is unchanged and no correction event, correction audit row,
    /// manifest or idempotency marker is written.
    ///
    /// Red conditions (Docker-gated — cannot run locally; CI-verified):
    /// (1) before TASK-14508 the correction accepts the hours and commits → <b>200</b> and the
    /// baseline changes; the 400 assertion trips. (2) mutation MD-19 — the non-empty-list 400 is
    /// removed from the handlers → the same 200, the same assertion.
    /// </summary>
    [Fact]
    public async Task Recalculate_BodyCarriesEntry_Returns400_WritesNothing()
    {
        const string employeeId = "EMP-S145-H2";
        var token = Guid.NewGuid();
        await SeedEmployeeAsync(employeeId);
        await SeedApprovalAsync(employeeId, Jun01, Jun30, "APPROVED");
        await PersistExportRecordAsync(employeeId, 2026, 6);
        var linesBefore = await ReadCurrentEffectiveLinesAsync(employeeId, 2026, 6);

        var body = RecalculateBody(employeeId, Jun01, Jun30, token,
            entries: TestFixtures.WeekdayEntriesForPeriod(employeeId, Jun02, Jun02));

        var (status, json) = await PostAsync(Host, "/api/payroll/recalculate", body);

        Assert.True(status == HttpStatusCode.BadRequest, $"expected 400, got {(int)status}: {json}");
        AssertEntriesNotAccepted(json, employeeId);

        await AssertRecalculationWroteNothingAsync(employeeId, token, linesBefore, 2026, 6);
    }

    // ═════════════════════════════════════════════════════════════════════
    // A month that opens mid-week calculates whatever the previous month's approval (S150 TASK-15070)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// H3 (kind F; S150 TASK-15070: renamed from <c>CalculateAndExport_October_SeptemberNotApproved_Returns409_NamesSeptember_WritesNothing</c>
    /// and re-pinned). <c>POST /api/payroll/calculate-and-export</c> for an APPROVED October 2026 while September has NO approval
    /// row and no export record → <b>200</b>: ONE export record and ONE manifest, whose frozen pieces are ONE piece,
    /// 1-31 October (none before 1 October: the week 28 September - 4 October is not read as context).
    ///
    /// <para>
    /// <i>Plain language:</i> October's first week (28 September - 4 October) holds three September days. Payroll no longer pays
    /// that week's overtime with October, so it no longer waits for September's approval: October is calculated on its own 22
    /// weekdays. (With no recorded month at all, October is the first month of the person's flex ledger and opens at 0.)
    /// </para>
    ///
    /// Red conditions (Docker-gated, CI-pending): on <c>0bd46dfa</c> the host answered <b>409</b>
    /// naming September as the month to approve first, so the status assertion fails.
    /// </summary>
    [Fact]
    public async Task CalculateAndExport_October_SeptemberNotApproved_Calculates_NoPieceBeforeOctober()
    {
        const string employeeId = "EMP-S145-H3";
        await SeedEmployeeAsync(employeeId);
        await SeedApprovalAsync(employeeId, Oct01, Oct31, "APPROVED");
        // September: deliberately NO approval row and no export record.

        var (status, json) = await PostAsync(Host, "/api/payroll/calculate-and-export",
            CalculateBody(employeeId, Oct01, Oct31));

        Assert.True(status == HttpStatusCode.OK, $"expected 200, got {(int)status}: {json}");
        AssertCalculationSucceeded(json);
        Assert.Equal(1, await CountExportRecordsAsync(employeeId));
        Assert.Equal(1, await CountManifestsAsync(employeeId));
        Assert.Equal(new[] { (Oct01, Oct31) }, await ReadFrozenPiecesAsync(employeeId));
    }

    /// <summary>
    /// H5 (kind F; S150 TASK-15070: renamed from <c>Recalculate_October_SeptemberNotApproved_Returns409</c> and re-pinned).
    /// <c>POST /api/payroll/recalculate</c> for October 2026 — exported FIRST (S147 SEC-054: seeded directly as a record with no
    /// period; the raw <c>/api/payroll/export</c> route that did it is retired; the route's own precondition, "the month is
    /// exported", is met) — while September has no approval row → <b>200</b>: the correction commits, one
    /// <c>RetroactiveCorrectionRequested</c> event, one manifest whose frozen pieces are ONE piece, 1-31 October.
    ///
    /// Red conditions (Docker-gated, CI-pending): on <c>0bd46dfa</c> the correction answered <b>409</b> naming September and wrote
    /// nothing, so the status assertion fails.
    /// </summary>
    [Fact]
    public async Task Recalculate_October_SeptemberNotApproved_Corrects()
    {
        const string employeeId = "EMP-S145-H5";
        var token = Guid.NewGuid();
        await SeedEmployeeAsync(employeeId);
        // September: deliberately NO approval row.
        await PersistExportRecordAsync(employeeId, 2026, 10);

        var (status, json) = await PostAsync(Host, "/api/payroll/recalculate",
            RecalculateBody(employeeId, Oct01, Oct31, token));

        Assert.True(status == HttpStatusCode.OK, $"expected 200, got {(int)status}: {json}");
        Assert.Equal(1, await CountCorrectionEventsAsync(employeeId));
        Assert.Equal(1, await CountStoredCorrectionsAsync(token));
        Assert.Equal(new[] { (Oct01, Oct31) }, await ReadFrozenPiecesAsync(employeeId));
    }

    // ═════════════════════════════════════════════════════════════════════
    // Q7 (b) — a recalculation names the next month when its closing changed (A6, ruled by the owner 2026-10-01; R37; S146 R-10)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// H12a (kind F; S150 TASK-15070: renamed from <c>Recalculate_ExportedSeptember_OctoberExported_ResponseAndAuditNameOctober</c>;
    /// the Sunday half of Q7 (b), W3-7). <c>POST /api/payroll/recalculate</c> for exported September 2026 while October is also
    /// exported, where the correction leaves September's closing UNCHANGED → <b>200</b> and NEITHER the response NOR the
    /// correction's audit row names October: September ends on a Wednesday (30 September), and the retired rule "any month that
    /// does not end on a Sunday names the next month" is gone. Nothing is written to October.
    ///
    /// <para>
    /// <i>Plain language:</i> September's last week used to be settled with October, so correcting September could make October's
    /// figure stale and the admin was told "recalculate October too". No week is settled with the next month now; October is stale
    /// only when September's closing balance (October's opening) changed, and here it did not.
    /// </para>
    ///
    /// <para>
    /// <b>Setup (S146 R-48).</b> September is seeded as the LEDGER START with the closing the recalculation reproduces (0, the clamped
    /// <c>NewBalance</c> this host's rule-engine stub always returns), so the correction is on R-14 case 1 with an unchanged
    /// closing. October is a raw export record. Like H13, the fact first proves the recalculation really ran (200, success, one
    /// audit row).
    /// </para>
    ///
    /// Red conditions (Docker-gated, CI-pending). Observed on <c>0bd46dfa</c> as written (no August approval is seeded, and September
    /// opens mid-week): the previous-month approval refused the recalculation, 409. With August approved, that code named October for
    /// any month not ending on a Sunday (the Sunday test), so the response and the audit row carried 2026-10-01 and 2026-10-31 and the
    /// "names nothing" assertions would fail; that half is observed under task-local mutation <c>15070-T/L-4</c> (the Sunday test
    /// restored).
    /// </summary>
    [Fact]
    public async Task Recalculate_ExportedSeptember_ClosingUnchanged_OctoberExported_NamesNothing()
    {
        const string employeeId = "EMP-S145-H12A";
        var token = Guid.NewGuid();
        await SeedEmployeeAsync(employeeId);
        await PersistExportRecordAsync(employeeId, 2026, 9);
        await FlexLedgerFill.FillBalancesAsync(
            _container.GetConnectionString(), employeeId, Sep01, opening: 0m, closing: 0m);
        await PersistExportRecordAsync(employeeId, 2026, 10);
        var octoberLinesBefore = await ReadCurrentEffectiveLinesAsync(employeeId, 2026, 10);

        var (status, json) = await PostAsync(Host, "/api/payroll/recalculate",
            RecalculateBody(employeeId, Sep01, Sep30, token));

        await AssertRecalculatedAndNamedNothingAsync(
            employeeId, status, json, nextPeriodStart: "2026-10-01", nextPeriodEnd: "2026-10-31");
        Assert.Equal(octoberLinesBefore, await ReadCurrentEffectiveLinesAsync(employeeId, 2026, 10));
    }

    /// <summary>
    /// H12b (kind R; S150 TASK-15070: the closing-changed half of the former H12, which holds before and after). As H12a, but
    /// September is seeded as the ledger start with a closing of +3.00, which the recalculation (it reproduces 0) CHANGES →
    /// 200, and BOTH the response and the correction's audit row name October's pay period (2026-10-01 … 2026-10-31) in the
    /// members <c>nextPeriodToRecalculateStart</c> / <c>nextPeriodToRecalculateEnd</c>. September's own period stays what it was
    /// (response <c>periodStart</c>/<c>periodEnd</c>, audit <c>originalPeriodStart</c>). Nothing is written to October: its
    /// export baseline is unchanged.
    ///
    /// <para>
    /// <i>Plain language:</i> October opens on September's closing balance. When a correction changes that closing, October's
    /// figure is stale; the system cannot fix October itself (ADR-034 D5), so it tells the admin: "recalculate October too".
    /// </para>
    ///
    /// Red conditions (Docker-gated, CI-pending): a payroll that dropped the closing test as well as the Sunday test names nothing
    /// here and the <c>nextPeriodToRecalculateStart</c> assertion fails (the member is absent). The behaviour is kept (R), but as
    /// written the fact is also red on <c>0bd46dfa</c> (observed): no August approval is seeded and September opens mid-week, so the
    /// previous-month approval refused the recalculation, 409.
    /// </summary>
    [Fact]
    public async Task Recalculate_ExportedSeptember_ClosingChanged_OctoberExported_ResponseAndAuditNameOctober()
    {
        const string employeeId = "EMP-S145-H12B";
        var token = Guid.NewGuid();
        await SeedEmployeeAsync(employeeId);
        await PersistExportRecordAsync(employeeId, 2026, 9);
        await FlexLedgerFill.FillBalancesAsync(
            _container.GetConnectionString(), employeeId, Sep01, opening: 0m, closing: 3m);
        await PersistExportRecordAsync(employeeId, 2026, 10);
        var octoberLinesBefore = await ReadCurrentEffectiveLinesAsync(employeeId, 2026, 10);

        var (status, json) = await PostAsync(Host, "/api/payroll/recalculate",
            RecalculateBody(employeeId, Sep01, Sep30, token));

        Assert.True(status == HttpStatusCode.OK, $"expected 200, got {(int)status}: {json}");
        using var response = JsonDocument.Parse(json);
        Assert.True(response.RootElement.GetProperty("success").GetBoolean(), json);
        Assert.Equal("2026-09-01", response.RootElement.GetProperty("periodStart").GetString());
        Assert.Equal("2026-09-30", response.RootElement.GetProperty("periodEnd").GetString());

        // S145 R37 / Q7 (b): October's pay period, in the members TASK-14512 names (the same two names
        // on the response, the event and the audit details) — not merely "somewhere among the strings".
        Assert.Equal("2026-10-01", response.RootElement.GetProperty("nextPeriodToRecalculateStart").GetString());
        Assert.Equal("2026-10-31", response.RootElement.GetProperty("nextPeriodToRecalculateEnd").GetString());

        var auditRow = Assert.Single(await ReadCorrectionAuditDetailsAsync(employeeId));
        using var audit = JsonDocument.Parse(auditRow);
        Assert.Equal("2026-09-01", audit.RootElement.GetProperty("originalPeriodStart").GetString());
        Assert.Equal("2026-10-01", audit.RootElement.GetProperty("nextPeriodToRecalculateStart").GetString());
        Assert.Equal("2026-10-31", audit.RootElement.GetProperty("nextPeriodToRecalculateEnd").GetString());

        // Q7 (b) only POINTS at October; it writes nothing there.
        Assert.Equal(octoberLinesBefore, await ReadCurrentEffectiveLinesAsync(employeeId, 2026, 10));
    }

    /// <summary>
    /// H13 <b>(guard)</b>. As H12a, but October is NOT exported (and September's closing is unchanged) → the recalculation
    /// succeeds (200) and names nothing: no October date in the response, none in the audit row. R37's rule names the next month only
    /// if it has an export record — there is nothing yet to go stale. The fact first proves the recalculation really ran
    /// (200, <c>success</c>, one audit row), so "names nothing" cannot pass by the route having refused.
    ///
    /// Red conditions (Docker-gated; the behaviour is kept, R): a correction that names the next month without its export-record
    /// condition names October although it is not exported; the assertion that October's first day is absent trips. As written the
    /// fact is also red on <c>0bd46dfa</c> (observed): no August approval is seeded and September opens mid-week, so the
    /// previous-month approval refused the recalculation, 409.
    /// </summary>
    [Fact]
    public async Task Recalculate_ExportedSeptember_OctoberNotExported_NamesNothing()
    {
        const string employeeId = "EMP-S145-H13";
        var token = Guid.NewGuid();
        await SeedEmployeeAsync(employeeId);
        await PersistExportRecordAsync(employeeId, 2026, 9);
        await FlexLedgerFill.FillBalancesAsync(
            _container.GetConnectionString(), employeeId, Sep01, opening: 0m, closing: 3m); // a CHANGED closing: only the missing October record keeps it unnamed
        // October: deliberately NOT exported.

        var (status, json) = await PostAsync(Host, "/api/payroll/recalculate",
            RecalculateBody(employeeId, Sep01, Sep30, token));

        await AssertRecalculatedAndNamedNothingAsync(
            employeeId, status, json, nextPeriodStart: "2026-10-01", nextPeriodEnd: "2026-10-31");
    }

    // ─── Assertions ──────────────────────────────────────────────────────

    /// <summary>The calendar premises every fact leans on, asserted so a wrong calendar reads as a
    /// named failure rather than as a mysterious status.</summary>
    private static void AssertCalendarPremises()
    {
        Assert.Equal(DayOfWeek.Monday, Jun01.DayOfWeek);     // June 2026 starts on a Monday (H1, H2)
        Assert.Equal(DayOfWeek.Tuesday, Sep01.DayOfWeek);    // September 2026 opens on a Tuesday (H12a, H12b, H13)
        Assert.Equal(DayOfWeek.Wednesday, Sep30.DayOfWeek);  // September does not end on a Sunday (H12a, H12b, H13)
        Assert.Equal(DayOfWeek.Thursday, Oct01.DayOfWeek);   // October opens mid-week (H3, H5)
    }

    private static void AssertEntriesNotAccepted(string json, string employeeId)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal(EntriesNotAcceptedKind, JsonAssert.RequiredMember(root, "kind").GetString());
        Assert.False(JsonAssert.RequiredMember(root, "success").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(JsonAssert.RequiredMember(root, "error").GetString()));

        // A fixed sentence: it echoes neither the refused entry's date nor the employee.
        Assert.DoesNotMatch(IsoDatePattern, json);
        Assert.DoesNotContain(employeeId, json);
    }

    private static void AssertCalculationSucceeded(string json)
    {
        using var doc = JsonDocument.Parse(json);
        Assert.True(doc.RootElement.GetProperty("success").GetBoolean(), json);
    }

    /// <summary>"Writes nothing" for a refused <c>/recalculate</c>: the export baseline is
    /// unchanged and there is no correction event, no correction audit row, no manifest and no
    /// idempotency marker.</summary>
    private async Task AssertRecalculationWroteNothingAsync(
        string employeeId, Guid token, string linesBefore, int year, int month)
    {
        Assert.Equal(linesBefore, await ReadCurrentEffectiveLinesAsync(employeeId, year, month));
        Assert.Equal(0, await CountCorrectionEventsAsync(employeeId));
        Assert.Empty(await ReadCorrectionAuditDetailsAsync(employeeId));
        Assert.Equal(0, await CountManifestsAsync(employeeId));
        Assert.Equal(0, await CountStoredCorrectionsAsync(token));
    }

    /// <summary>The H13/H14 shape: the recalculation really ran (200, success, exactly one audit row
    /// for it), and neither the response nor the audit details carry the next month's pay period.</summary>
    private async Task AssertRecalculatedAndNamedNothingAsync(
        string employeeId, HttpStatusCode status, string json, string nextPeriodStart, string nextPeriodEnd)
    {
        Assert.True(status == HttpStatusCode.OK, $"expected 200, got {(int)status}: {json}");
        using var response = JsonDocument.Parse(json);
        Assert.True(response.RootElement.GetProperty("success").GetBoolean(), json);
        // S145 R37 / Q7 (b): the named members are null or absent on the response, and LEFT OUT of the
        // audit details when null (AuditMapperJsonOptions writes no nulls). The value-level check stays
        // as the second net: no next-month date appears anywhere else either.
        foreach (var member in new[] { "nextPeriodToRecalculateStart", "nextPeriodToRecalculateEnd" })
            Assert.True(
                !response.RootElement.TryGetProperty(member, out var named) || named.ValueKind == JsonValueKind.Null,
                $"the response must not name a next period ({member}): {json}");
        var responseDates = StringLeaves(response.RootElement);
        Assert.DoesNotContain(nextPeriodStart, responseDates);
        Assert.DoesNotContain(nextPeriodEnd, responseDates);

        var auditRow = Assert.Single(await ReadCorrectionAuditDetailsAsync(employeeId));
        using var audit = JsonDocument.Parse(auditRow);
        Assert.False(audit.RootElement.TryGetProperty("nextPeriodToRecalculateStart", out _), auditRow);
        Assert.False(audit.RootElement.TryGetProperty("nextPeriodToRecalculateEnd", out _), auditRow);
        var auditDates = StringLeaves(audit.RootElement);
        Assert.DoesNotContain(nextPeriodStart, auditDates);
        Assert.DoesNotContain(nextPeriodEnd, auditDates);
    }

    /// <summary>Every string value anywhere in a JSON document — the VALUE-level view that lets a
    /// fact assert "this date is named" without pinning the member that carries it.</summary>
    private static HashSet<string> StringLeaves(JsonElement root)
    {
        var leaves = new HashSet<string>(StringComparer.Ordinal);
        void Walk(JsonElement element)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.Object:
                    foreach (var property in element.EnumerateObject())
                        Walk(property.Value);
                    break;
                case JsonValueKind.Array:
                    foreach (var item in element.EnumerateArray())
                        Walk(item);
                    break;
                case JsonValueKind.String:
                    leaves.Add(element.GetString()!);
                    break;
            }
        }
        Walk(root);
        return leaves;
    }

    // ─── HTTP and bodies ─────────────────────────────────────────────────

    private static async Task<(HttpStatusCode Status, string Json)> PostAsync(
        WebApplicationFactory<RetroactiveCorrectionService> host, string path, object body)
    {
        var client = host.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(body, body.GetType()),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", MintGlobalAdminToken());
        var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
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

        // GLOBAL scope: OrgScopeValidator (the /calculate-and-export resource guard) admits a
        // GLOBAL-scoped actor for any employee.
        return tokenService.GenerateToken(
            employeeId: "ROOT-S145",
            name: "ROOT-S145",
            role: StatsTidRoles.GlobalAdmin,
            agreementCode: "AC",
            orgId: null,
            scopes: new[] { new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL") });
    }

    private static EmploymentProfile Profile(string employeeId) => new()
    {
        EmployeeId = employeeId,
        AgreementCode = AgreementCode,
        OkVersion = OkVersion,
        EmploymentCategory = "Standard",
        PartTimeFraction = 1.0m,
        OrgId = OrgId,
    };

    /// <summary>A calculating-route body. Hours are NOT inputs (R14): the lists are empty unless a
    /// fact is deliberately proving that a non-empty list is refused.</summary>
    private static object CalculateBody(
        string employeeId, DateOnly periodStart, DateOnly periodEnd, IReadOnlyList<TimeEntry>? entries = null) => new
    {
        profile = Profile(employeeId),
        entries = entries ?? Array.Empty<TimeEntry>(),
        absences = Array.Empty<AbsenceEntry>(),
        periodStart,
        periodEnd,
        // S146 R-14: no opening balance in the body — it comes from the recorded ledger; any value is now a 400.
    };

    private static object RecalculateBody(
        string employeeId, DateOnly periodStart, DateOnly periodEnd, Guid idempotencyToken,
        IReadOnlyList<TimeEntry>? entries = null) => new
    {
        profile = Profile(employeeId),
        entries = entries ?? Array.Empty<TimeEntry>(),
        absences = Array.Empty<AbsenceEntry>(),
        periodStart,
        periodEnd,
        // S146 R-14: no opening balance in the body — it comes from the recorded ledger; any value is now a 400.
        reason = "S145 host pin — correction of an exported month",
        idempotencyToken,
    };

    private sealed class DeliveringClientFactory : IHttpClientFactory
    {
        // Exactly POST /api/payroll/receive — the path PayrollExportService posts delivery to
        // ({ServiceUrls:MockPayroll}/api/payroll/receive, via PostAsJsonAsync).
        private readonly HttpMessageHandler _handler = new TestFixtures.StubHandler(request =>
            request.Method == HttpMethod.Post
            && string.Equals(request.RequestUri?.AbsolutePath, "/api/payroll/receive", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.OK)
                : TestFixtures.DefaultRuleEngineHandler(request));

        public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
    }

    // ─── Seeding ─────────────────────────────────────────────────────────

    /// <summary>users + employee_profiles + user_agreement_codes + the organization. The employment
    /// window is both-NULL (employed the whole time) and the rows start at
    /// <paramref name="effectiveFrom"/> — default <c>0001-01-01</c>, history-covering; H8 passes the
    /// hire date, so its agreement-code row is a version-1 row dated on the hire date.</summary>
    private async Task SeedEmployeeAsync(string employeeId, DateOnly? effectiveFrom = null)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await RegressionSeed.SeedEmployeeAsync(
            conn, employeeId, OrgId, AgreementCode, OkVersion, partTimeFraction: 1.0m, effectiveFrom: effectiveFrom);
    }

    /// <summary>One monthly approval row in the given status (APPROVED for the month's own
    /// <c>/calculate-and-export</c> guard). A month with no row is simply never seeded.</summary>
    private async Task SeedApprovalAsync(string employeeId, DateOnly periodStart, DateOnly periodEnd, string status)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO approval_periods (
                period_id, employee_id, org_id, period_start, period_end, period_type, status,
                submitted_at, submitted_by, approved_by, approved_at, agreement_code, ok_version)
            VALUES (
                gen_random_uuid(), @emp, @org, @start, @end, 'MONTHLY', @status,
                NOW(), @emp,
                CASE WHEN @status = 'APPROVED' THEN 'ROOT-S145' END,
                CASE WHEN @status = 'APPROVED' THEN NOW() END,
                @agreement, @ok)
            """, conn);
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("org", OrgId);
        cmd.Parameters.AddWithValue("start", periodStart);
        cmd.Parameters.AddWithValue("end", periodEnd);
        cmd.Parameters.AddWithValue("status", status);
        cmd.Parameters.AddWithValue("agreement", AgreementCode);
        cmd.Parameters.AddWithValue("ok", OkVersion);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }

    /// <summary>The FIRST-export record for a calendar month (<c>original_lines ==
    /// current_effective_lines</c>), written with the production manifest serializer — one
    /// NORMAL_HOURS line, with a null period id (the shape a raw-route export left before S147 SEC-054).</summary>
    private async Task PersistExportRecordAsync(string employeeId, int year, int month)
    {
        var periodStart = new DateOnly(year, month, 1);
        var periodEnd = periodStart.AddMonths(1).AddDays(-1);
        var lines = new[]
        {
            new PayrollExportLine
            {
                EmployeeId = employeeId,
                WageType = "SLS_0110",
                Hours = 162.8m,
                Amount = 0m,
                PeriodStart = periodStart,
                PeriodEnd = periodEnd,
                OkVersion = OkVersion,
                SourceRuleId = "NORM_CHECK_37H",
                SourceTimeType = "NORMAL_HOURS",
            },
        };
        var ordered = PayrollExportManifest.OrderLines(lines);
        var json = PayrollExportManifest.Serialize(ordered);
        var hash = PayrollExportManifest.ComputeContentHash(ordered);

        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO payroll_export_records (
                export_id, period_id, employee_id, year, month, exported_at,
                original_lines, current_effective_lines, content_hash, source
            ) VALUES (
                @id, NULL, @emp, @year, @month, NOW(),
                @lines::jsonb, @lines::jsonb, @hash, 'EXPORT'
            )
            """, conn);
        cmd.Parameters.AddWithValue("id", Guid.NewGuid());
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("year", year);
        cmd.Parameters.AddWithValue("month", month);
        cmd.Parameters.Add(new NpgsqlParameter("lines", NpgsqlDbType.Jsonb) { Value = json });
        cmd.Parameters.AddWithValue("hash", hash);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }

    // ─── Reads ───────────────────────────────────────────────────────────

    private async Task<string> ReadCurrentEffectiveLinesAsync(string employeeId, int year, int month)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT current_effective_lines::text FROM payroll_export_records
            WHERE employee_id = @e AND year = @y AND month = @m
            """, conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("y", year);
        cmd.Parameters.AddWithValue("m", month);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "no payroll_export_records row");
        return reader.GetString(0);
    }

    /// <summary>All export records for the employee, any month — the lock rows.</summary>
    private async Task<int> CountExportRecordsAsync(string employeeId)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM payroll_export_records WHERE employee_id = @e", conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private async Task<int> CountExportRecordsAsync(string employeeId, int year, int month)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM payroll_export_records WHERE employee_id = @e AND year = @y AND month = @m", conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("y", year);
        cmd.Parameters.AddWithValue("m", month);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private async Task<int> CountManifestsAsync(string employeeId)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM segment_manifests WHERE employee_id = @e", conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private async Task<int> CountCorrectionEventsAsync(string employeeId)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM outbox_events WHERE event_type = 'RetroactiveCorrectionRequested' AND stream_id LIKE @s", conn);
        cmd.Parameters.AddWithValue("s", $"retro-correction-{employeeId}-%");
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    /// <summary>The <c>details</c> JSON of every correction audit row written for the employee.</summary>
    private async Task<List<string>> ReadCorrectionAuditDetailsAsync(string employeeId)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT details::text FROM audit_projection
            WHERE event_type = 'RetroactiveCorrectionRequested' AND target_resource_id = @e
            """, conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        var rows = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add(reader.GetString(0));
        return rows;
    }

    /// <summary>The employee's ONE manifest's frozen pieces (<c>plan_inputs_jsonb.pieces</c>): (from, to), in stored order.</summary>
    private async Task<IReadOnlyList<(DateOnly From, DateOnly To)>> ReadFrozenPiecesAsync(string employeeId)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT plan_inputs_jsonb::text FROM segment_manifests WHERE employee_id = @e", conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        var json = await cmd.ExecuteScalarAsync() as string;
        Assert.NotNull(json);
        using var doc = JsonDocument.Parse(json!);
        return doc.RootElement.GetProperty("pieces").EnumerateArray()
            .Select(p => (
                DateOnly.Parse(p.GetProperty("from").GetString()!, CultureInfo.InvariantCulture),
                DateOnly.Parse(p.GetProperty("to").GetString()!, CultureInfo.InvariantCulture)))
            .ToList();
    }

    private async Task<int> CountStoredCorrectionsAsync(Guid token)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM payroll_corrections WHERE idempotency_token = @t", conn);
        cmd.Parameters.AddWithValue("t", token);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }
}
