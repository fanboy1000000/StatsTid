using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using StatsTid.Tests.Regression.Config;
using StatsTid.Tests.Regression.Segmentation;
using static StatsTid.Tests.Regression.Concurrency.PayInputsLockTestKit;

namespace StatsTid.Tests.Regression.Concurrency;

/// <summary>
/// S150 / TASK-15061-T (AC-2.20; r3.1 REF:205 and REF:317; ADR-043 D6; HRP-029; R-D72 W2e-14; R-D82) - a grant or a revoke of a
/// manager's flex-cap exception that commits between the calculation of a month and its recording makes the recording refuse with
/// 409 <c>payroll-inputs-changed</c> and write nothing, on the export route and on the correction route; and a month without an
/// exception posts no <c>flexCapException</c> key to the Rule Engine.
///
/// <para>
/// <b>In plain language.</b> Payroll calculates a month, then records (exports) it. If a manager grants the person an exception
/// for that month, or revokes one, after the calculation and before the recording, the recording must not go through on the old
/// state and pay as if nothing happened. The recording works the exception out again just before it commits and compares; here
/// that comparison must see the grant or the revoke. Calculating the month again then records it on the new state.
/// </para>
///
/// <para>
/// <b>How the order is made (the <see cref="MembershipCustomsRecheckTests"/> precedent).</b> The test holds the pay-inputs lock on its
/// own connection, starts the export (or the correction) of March 2026 (it calculates March on the inputs in force, then queues for
/// the lock; PostgreSQL shows it waiting, bounded, never a sleep), commits the exception row by SQL, then releases. The recording's
/// recheck is then the first thing that can see the change. The grant and the revoke are written by SQL (the row the route would
/// write), not through the route: the route takes the same lock and would itself queue behind the held one, and the order this fact
/// needs is "the change commits while the recording waits". The route's own lock-taking is <c>PayInputsLockCensusTests</c>' fact.
/// </para>
///
/// <para>
/// <b>Fixture.</b> One database per fact; a payroll host over it; one HK / OK24 employee in STY01 with February and March 2026
/// APPROVED (March opens on a Sunday, so its first week holds February days) and weekday hours of 7.4 recorded; the Rule Engine is the
/// shared stub, which keeps the body of each timeline call. Docker-gated: <b>CI-pending</b>. Every recheck fact is kind F: on master no
/// piece carries an exception, so the recheck compares nothing about it and the recording answers 200. The wire fact is kind N (it
/// names the sprint's member): its mutation is <c>15061-T/L-3</c> (the member frozen and sent as <c>false</c> instead of omitted).
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class FlexCapExceptionRecheckTests : DatedConfigDockerFixture, IDisposable
{
    private const string Org = "STY01";

    private const string ExportSentence =
        "The inputs this calculation used changed while it was being recorded; calculate the month again. " +
        "Nothing was exported and no export record was written.";

    private const string CorrectionSentence =
        "The inputs this correction used changed while it was being recorded; run the correction again. " +
        "Nothing was corrected and the export record is unchanged.";

    private static readonly DateOnly Feb01 = new(2026, 2, 1);
    private static readonly DateOnly Feb28 = new(2026, 2, 28);
    private static readonly DateOnly Mar01 = new(2026, 3, 1);
    private static readonly DateOnly Mar31 = new(2026, 3, 31);

    private PayrollHost? _payroll;

    public void Dispose()
    {
        if (_payroll is not null)
            _payroll.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    private async Task<(PayrollHost Payroll, string Employee)> SceneAsync()
    {
        await TestFixtures.SeedWageTypeMappingsAsync(Db);
        _payroll = PayrollHost.Start(ConnectionString);
        var employee = await SeedPayableEmployeeAsync(ConnectionString, Org, (Feb01, Feb28), (Mar01, Mar31));
        return (_payroll, employee);
    }

    /// <summary>An ACTIVE exception of the person for March 2026, by SQL (the row the grant route writes).</summary>
    private Task GrantMarchAsync(string employee) => ExecAsync(
        "INSERT INTO flex_cap_exceptions (employee_id, year, month, decided_by, decided_via) VALUES (@e, 2026, 3, 'S150-15061-T', 'HR_SCOPE')",
        ("e", employee));

    /// <summary>The person's ACTIVE exception for March 2026 revoked, by SQL (the row the revoke route writes).</summary>
    private Task RevokeMarchAsync(string employee) => ExecAsync(
        """
        UPDATE flex_cap_exceptions
           SET status = 'REVOKED', revoked_by = 'S150-15061-T', revoked_via = 'HR_SCOPE', revoked_at = NOW(), version = version + 1
         WHERE employee_id = @e AND year = 2026 AND month = 3 AND status = 'ACTIVE'
        """, ("e", employee));

    /// <summary>The held lock; the export of March started and seen waiting; <paramref name="edit"/> committed; the release; the answer.</summary>
    private async Task<HttpResponseMessage> ExportOfMarchWithAnEditInTheGapAsync(PayrollHost payroll, string employee, Func<Task> edit)
    {
        await using var held = await HeldLock.AcquirePayInputsAsync(ConnectionString);
        var export = payroll.ExportAsync(employee, Org, Mar01, Mar31);
        await AssertWaitingAsync(ConnectionString, 1, export, "the export of March");
        await edit();
        await held.ReleaseAsync();
        return await export;
    }

    // ═════════════════════════════════════════════════════════════════════
    // Fact 1: a revoke trips the recheck
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI; AC-2.20; REF:317).</b> March 2026 holds an ACTIVE exception (seeded by SQL); the export of March calculates it with the
    /// exception, queues for the held lock, and the exception is revoked while it waits. The recording answers 409
    /// <c>payroll-inputs-changed</c> (month 2026-03, the export's sentence) and writes no export record, no <c>PayrollExportGenerated</c>
    /// and no delivery envelope; the calculation's manifest stays. A second export answers 200, records March once, and sends the engine
    /// no <c>flexCapException</c> key (the month no longer holds an exception).
    /// <para><b>Red conditions (F).</b> On master no piece carries an exception, so the recheck's pieces are equal and the export answers
    /// 200: <c>AssertInputsChangedAsync</c> fails on the status. <c>15061-T/L-1</c> (the recheck's piece comparison skips the new member)
    /// answers 200 as well.</para>
    /// </summary>
    [Fact]
    public async Task Revoke_BetweenCalculationAndRecording_TripsTheRecheck()
    {
        var (payroll, employee) = await SceneAsync();
        await GrantMarchAsync(employee);

        using var refused = await ExportOfMarchWithAnEditInTheGapAsync(payroll, employee, () => RevokeMarchAsync(employee));

        await AssertInputsChangedAsync(refused, ExportSentence);
        await AssertNothingExportedAsync(employee);

        payroll.Engine.Clear();
        using var retry = await payroll.ExportAsync(employee, Org, Mar01, Mar31);
        Assert.True(retry.StatusCode == HttpStatusCode.OK, $"the retry: {await retry.Content.ReadAsStringAsync()}");
        Assert.Equal(1L, await ExportRecordCountAsync(employee));
        Assert.DoesNotContain("flexCapException", payroll.Engine.LatestTimelineBody());
    }

    /// <summary>
    /// <b>F (CI; AC-2.20).</b> The grant, the same way: March is calculated with no exception, one is granted by SQL while the export
    /// waits. The recording answers 409 <c>payroll-inputs-changed</c> and writes nothing; a second export answers 200, records March, and
    /// the engine's timeline body carries <c>"flexCapException":true</c> on every piece holding a day of March.
    /// <para><b>Red conditions (F).</b> On master the grant changes no piece, so the export answers 200 and the status assertion fails.
    /// <c>15061-T/L-1</c> answers 200 as well.</para>
    /// </summary>
    [Fact]
    public async Task Grant_BetweenCalculationAndRecording_TripsTheRecheck()
    {
        var (payroll, employee) = await SceneAsync();

        using var refused = await ExportOfMarchWithAnEditInTheGapAsync(payroll, employee, () => GrantMarchAsync(employee));

        await AssertInputsChangedAsync(refused, ExportSentence);
        await AssertNothingExportedAsync(employee);

        payroll.Engine.Clear();
        using var retry = await payroll.ExportAsync(employee, Org, Mar01, Mar31);
        Assert.True(retry.StatusCode == HttpStatusCode.OK, $"the retry: {await retry.Content.ReadAsStringAsync()}");
        Assert.Equal(1L, await ExportRecordCountAsync(employee));
        using var body = JsonDocument.Parse(payroll.Engine.LatestTimelineBody());
        var inMonth = body.RootElement.GetProperty("pieces").EnumerateArray()
            .Where(p => string.CompareOrdinal(p.GetProperty("to").GetString(), "2026-03-01") >= 0).ToList();
        Assert.NotEmpty(inMonth);
        Assert.All(inMonth, p => Assert.True(p.GetProperty("flexCapException").GetBoolean()));
    }

    // ═════════════════════════════════════════════════════════════════════
    // Fact 1b (W2e-14): the correction route
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI; R-D72 W2e-14).</b> March is exported (no exception). The correction of March (<c>/recalculate</c>) calculates, queues for
    /// the held lock, and an exception is granted by SQL while it waits. The correction answers 409 <c>payroll-inputs-changed</c> with the
    /// correction's sentence (month 2026-03) and writes nothing: the export record (hash, lines, balances) is unchanged, no
    /// <c>RetroactiveCorrectionRequested</c>, no audit row and no idempotency marker for its token.
    /// <para><b>Red conditions (F).</b> On master the grant changes no piece, so the correction commits and answers 200: the status
    /// assertion fails. <c>15061-T/L-1</c> answers 200 as well.</para>
    /// </summary>
    [Fact]
    public async Task Grant_WhileACorrectionWaits_TripsTheCorrectionRecheck_NothingWritten()
    {
        var (payroll, employee) = await SceneAsync();
        using (var first = await payroll.ExportAsync(employee, Org, Mar01, Mar31))
            Assert.True(first.StatusCode == HttpStatusCode.OK, $"the first export: {await first.Content.ReadAsStringAsync()}");
        var recordBefore = await ExportRecordStateAsync(employee);
        var token = Guid.NewGuid();

        HttpResponseMessage response;
        await using (var held = await HeldLock.AcquirePayInputsAsync(ConnectionString))
        {
            var correction = payroll.RecalculateAsync(employee, Org, Mar01, Mar31, token);
            await AssertWaitingAsync(ConnectionString, 1, correction, "the correction of March");
            await GrantMarchAsync(employee);
            await held.ReleaseAsync();
            response = await correction;
        }

        using (response)
            await AssertInputsChangedAsync(response, CorrectionSentence);
        Assert.Equal(recordBefore, await ExportRecordStateAsync(employee));
        Assert.Equal(0L, await CountAsync("SELECT COUNT(*) FROM outbox_events WHERE event_type = 'RetroactiveCorrectionRequested'"));
        Assert.Equal(0L, await CountAsync("SELECT COUNT(*) FROM audit_projection WHERE event_type = 'RetroactiveCorrectionRequested'"));
        Assert.Equal(0L, await CountAsync("SELECT COUNT(*) FROM payroll_corrections WHERE idempotency_token = @t", ("t", token)));

        // The refusal left the token free; this is also the positive case of the zero count above.
        using (var again = await payroll.RecalculateAsync(employee, Org, Mar01, Mar31, token))
            Assert.True(again.StatusCode == HttpStatusCode.OK, $"the same token again: {await again.Content.ReadAsStringAsync()}");
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM payroll_corrections WHERE idempotency_token = @t", ("t", token)));
    }

    // ═════════════════════════════════════════════════════════════════════
    // Carry C-2: the JSON-absent form at the route
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>N (CI; carry C-2, R-D82).</b> A month without an exception posts NO <c>flexCapException</c> key in any piece of the timeline
    /// body (the JSON-absent form, so every month and every frozen proof of before the exception sends the bytes it always sent), and
    /// the export answers 200 and records the month. Non-vacuity: the body does have pieces, each with the member <c>onFlexScheme</c>, so
    /// the absence is of the one key. This runs on a stub engine, so it proves PAYROLL's half of carry C-2 only: what payroll posts. The engine's half (a body
    /// with no key gives today's result) is fact 4's July leg in <c>FlexCapExceptionPayTests</c>, which runs the real engine on a month without an exception.
    /// <para><b>Red conditions (N).</b> <c>15061-T/L-3</c> (the member sent as <c>false</c> instead of omitted) puts
    /// <c>"flexCapException":false</c> on every piece, failing both the key-set and the raw-text assertions.</para>
    /// </summary>
    [Fact]
    public async Task MonthWithoutAnException_PostsNoFlexCapExceptionKey_AndIsRecorded()
    {
        var (payroll, employee) = await SceneAsync();

        using var export = await payroll.ExportAsync(employee, Org, Mar01, Mar31);

        Assert.True(export.StatusCode == HttpStatusCode.OK, await export.Content.ReadAsStringAsync());
        Assert.Equal(1L, await ExportRecordCountAsync(employee));
        Assert.Equal(1L, await CountAsync("SELECT COUNT(*) FROM payroll_deliveries WHERE employee_id = @e", ("e", employee)));
        var raw = payroll.Engine.LatestTimelineBody();
        Assert.DoesNotContain("flexCapException", raw);
        using var body = JsonDocument.Parse(raw);
        var pieces = body.RootElement.GetProperty("pieces").EnumerateArray().ToList();
        Assert.NotEmpty(pieces);
        Assert.All(pieces, p =>
        {
            Assert.True(p.TryGetProperty("onFlexScheme", out _));
            Assert.False(p.TryGetProperty("flexCapException", out _));
        });
    }

    // ─── helpers ──────────────────────────────────────────────────────────

    /// <summary>The 409 of <c>payroll-inputs-changed</c>: exactly the four members the contract names, the route's sentence and the
    /// month, and no date anywhere in the body (ADR-040 D7). Literals, never the constants.</summary>
    private static async Task AssertInputsChangedAsync(HttpResponseMessage response, string sentence)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Conflict, $"expected 409 payroll-inputs-changed, got {(int)response.StatusCode}: {text}");
        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        Assert.Equal(
            new[] { "error", "kind", "month", "success" },
            root.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray());
        Assert.False(root.GetProperty("success").GetBoolean());
        Assert.Equal(sentence, root.GetProperty("error").GetString());
        Assert.Equal("payroll-inputs-changed", root.GetProperty("kind").GetString());
        Assert.Equal("2026-03", root.GetProperty("month").GetString());
        Assert.DoesNotMatch(new Regex(@"\d{4}-\d{2}-\d{2}"), text);
    }

    private Task<long> ExportRecordCountAsync(string employee) => CountAsync(
        "SELECT COUNT(*) FROM payroll_export_records WHERE employee_id = @e AND year = 2026 AND month = 3", ("e", employee));

    /// <summary>A refused export wrote no March export record, no <c>PayrollExportGenerated</c> and no delivery envelope for the
    /// employee; the calculation's own manifest stays (it was written before the recording began).</summary>
    private async Task AssertNothingExportedAsync(string employee)
    {
        Assert.Equal(0L, await ExportRecordCountAsync(employee));
        Assert.Equal(0L, await CountAsync(
            "SELECT COUNT(*) FROM payroll_deliveries WHERE employee_id = @e", ("e", employee)));
        Assert.Equal(0L, await CountAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @s AND event_type = 'PayrollExportGenerated'", ("s", $"employee-{employee}")));
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM segment_manifests WHERE employee_id = @e AND period_start = DATE '2026-03-01'", ("e", employee)));
    }

    private async Task<string> ExportRecordStateAsync(string employee)
    {
        await using var conn = new Npgsql.NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new Npgsql.NpgsqlCommand(
            """
            SELECT content_hash || '|' || current_effective_lines::text || '|' || original_lines::text || '|' ||
                   COALESCE(opening_balance::text, '-') || '|' || COALESCE(closing_balance::text, '-')
            FROM payroll_export_records WHERE employee_id = @e AND year = 2026 AND month = 3
            """, conn);
        cmd.Parameters.AddWithValue("e", employee);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }
}
