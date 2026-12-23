using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using StatsTid.Tests.Regression.Config;
using StatsTid.Tests.Regression.Segmentation;
using static StatsTid.Tests.Regression.Concurrency.PayInputsLockTestKit;

namespace StatsTid.Tests.Regression.Concurrency;

/// <summary>
/// S150 / TASK-15013-T (AC-1.2, AC-1.6; r3.1 W1 "a custom edit and a membership edit trip the recheck"; R-D17) - a customary
/// day edit, or a flex-membership edit, that commits between the calculation of a month and its recording makes the
/// recording refuse with 409 <c>payroll-inputs-changed</c>, with nothing written; calculating the month again records it.
///
/// <para>
/// <b>In plain language.</b> Payroll calculates a month, then records (exports) it. If HR adds a customary day for the
/// institution, or changes whether the person is on the flex scheme, after the calculation and before the recording, the
/// recording must not go through on the old inputs and nobody be told. The recording works the inputs out again just before
/// it commits and compares; here that comparison must see the new custom or the new membership.
/// </para>
///
/// <para>
/// <b>How the order is made (the <see cref="PayInputsLockRaceTests"/> precedent).</b> The test holds the pay-inputs lock on
/// its own connection, starts the export of March (it calculates March on the inputs in force, then queues for the lock;
/// PostgreSQL shows it waiting, bounded, never a sleep), commits the edit, then releases. The recording's recheck is then
/// the first thing that can see the edit. <b>Which route each edit uses on this base:</b> both edits are written by SQL
/// (the table rows the routes would write), not through the routes. On this base neither the customs writer nor the HR-facts
/// writer takes the pay-inputs lock (TASK-15011 and TASK-15012 add it); a route edit would also queue behind the held lock
/// once they do, and the order this fact needs is "the edit commits while the export waits". SQL gives that order on every
/// base. The routes' own lock-taking is those tasks' facts (the lock census).
/// </para>
///
/// <para>
/// <b>Fixture.</b> One database per fact; a payroll host over it (<see cref="PayInputsLockTestKit.PayrollHost"/>); one HK /
/// OK24 employee in STY01 with February and March 2026 APPROVED (March opens on a Sunday, so its first week holds February
/// days) and weekday hours of 7.4 recorded; the Rule Engine is the shared stub. Docker-gated: <b>CI-pending</b>. Every fact
/// here is kind F: the recheck on the base compares neither customs nor membership (it compares cutoff, pieces and config
/// runs only), so the export answers 200 on the stale inputs and the 409 assertion fails.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class MembershipCustomsRecheckTests : DatedConfigDockerFixture, IDisposable
{
    private const string Org = "STY01";

    private const string ExportSentence =
        "The inputs this calculation used changed while it was being recorded; calculate the month again. " +
        "Nothing was exported and no export record was written.";

    private static readonly DateOnly Jan01 = new(2026, 1, 1);
    private static readonly DateOnly Jan31 = new(2026, 1, 31);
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

    private async Task<(PayrollHost Payroll, string Employee)> SceneAsync(bool withJanuary = false)
    {
        await TestFixtures.SeedWageTypeMappingsAsync(Db);
        _payroll = PayrollHost.Start(ConnectionString);
        var employee = withJanuary
            ? await SeedPayableEmployeeAsync(ConnectionString, Org, (Jan01, Jan31), (Feb01, Feb28), (Mar01, Mar31))
            : await SeedPayableEmployeeAsync(ConnectionString, Org, (Feb01, Feb28), (Mar01, Mar31));
        return (_payroll, employee);
    }

    /// <summary>The held lock; the export of March started and seen waiting; <paramref name="edit"/> committed; the release;
    /// the export's answer.</summary>
    private async Task<HttpResponseMessage> ExportOfMarchWithAnEditInTheGapAsync(
        PayrollHost payroll, string employee, Func<Task> edit)
    {
        await using var held = await HeldLock.AcquirePayInputsAsync(ConnectionString);
        var export = payroll.ExportAsync(employee, Org, Mar01, Mar31);
        await AssertWaitingAsync(ConnectionString, 1, export, "the export of March");
        await edit();
        await held.ReleaseAsync();
        return await export;
    }

    // ═════════════════════════════════════════════════════════════════════
    // M-19's fact: a customs edit
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI; M-19's fact).</b> AC-1.2, P-8: STY01 gets a paid day off for everyone on Tuesday 17 March 2026 (a custom row,
    /// committed while the export of March waits for the lock, after March was calculated with no customs). The recording
    /// answers 409 <c>payroll-inputs-changed</c> (month 2026-03, the export's sentence) and writes no export record, no
    /// <c>PayrollExportGenerated</c> and no delivery envelope; the calculation's manifest stays. A second export answers 200
    /// and records March once.
    /// <para><b>Product code between the readings:</b> the export's calculation (the customs read and freeze), the recording's
    /// recheck under the lock (the same derivation, compared).</para>
    /// <para><b>Red conditions (F).</b> The base's recheck compares cutoff, pieces and configuration runs and holds no customs
    /// in any of them, so it passes the month and the export answers 200: <c>AssertInputsChangedAsync</c> fails on the status.
    /// With wave 1 but customs left out of the comparison (M-19) the answer is 200 as well.</para>
    /// </summary>
    [Fact]
    public async Task CustomEdit_TripsTheRecheck()
    {
        var (payroll, employee) = await SceneAsync();

        using var refused = await ExportOfMarchWithAnEditInTheGapAsync(payroll, employee, () => ExecAsync(
            """
            INSERT INTO customary_days
                (org_id, agreement_code, single_date, kind, part, paid_mode, valid_from, created_by)
            VALUES ('STY01', NULL, DATE '2026-03-17', 'PAID_DAY_OFF', 'WHOLE_DAY', 'GIVEN_TO_ALL', DATE '2026-01-01', 'S150-15013-T')
            """));

        await AssertInputsChangedAsync(refused);
        await AssertNothingWrittenAsync(employee);

        using var retry = await payroll.ExportAsync(employee, Org, Mar01, Mar31);
        Assert.True(retry.StatusCode == HttpStatusCode.OK, $"the retry: {await retry.Content.ReadAsStringAsync()}");
        Assert.Equal(1L, await ExportRecordCountAsync(employee, 3));
        Assert.Equal(1L, await CountAsync("SELECT COUNT(*) FROM payroll_deliveries WHERE employee_id = @e", ("e", employee)));
    }

    // ═════════════════════════════════════════════════════════════════════
    // AC-1.2: a membership edit
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI).</b> AC-1.2, P-7: the person leaves the flex scheme from Monday 16 March 2026 (an HR-facts row, committed
    /// while the export of March waits, after March was calculated as one piece on the scheme). The change splits March, so the
    /// recording answers 409 <c>payroll-inputs-changed</c> and writes nothing; a second export answers 200 and records March.
    /// <para><b>Red conditions (F).</b> The base's recheck reads no HR-facts row and re-derives March as one piece, equal to the
    /// frozen one, so the export answers 200 and the status assertion fails.</para>
    /// </summary>
    [Fact]
    public async Task MembershipEdit_TripsTheRecheck()
    {
        var (payroll, employee) = await SceneAsync();

        using var refused = await ExportOfMarchWithAnEditInTheGapAsync(payroll, employee, () => ExecAsync(
            """
            INSERT INTO employee_hr_facts (employee_id, on_flex_scheme, effective_from)
            VALUES (@e, FALSE, DATE '2026-03-16')
            """, ("e", employee)));

        await AssertInputsChangedAsync(refused);
        await AssertNothingWrittenAsync(employee);

        using var retry = await payroll.ExportAsync(employee, Org, Mar01, Mar31);
        Assert.True(retry.StatusCode == HttpStatusCode.OK, $"the retry: {await retry.Content.ReadAsStringAsync()}");
        Assert.Equal(1L, await ExportRecordCountAsync(employee, 3));
    }

    /// <summary>
    /// <b>F (CI; R-D17's variant).</b> AC-1.2, AC-1.6: the edit is dated BEFORE the month and AFTER the ledger start. February
    /// 2026 is exported first (so the ledger starts in February and March's membership timeline window starts on 1 February).
    /// March is then calculated; while its export waits, HR records the person off from Tuesday 10 February to Friday 20
    /// February (two rows: off [10 Feb, 20 Feb), on from 20 Feb). No piece of March, nor its context week (23 to 28 February),
    /// changes: only the frozen membership timeline does. The recording answers 409 <c>payroll-inputs-changed</c> and writes
    /// nothing.
    /// <para><b>Red conditions (F).</b> The base compares no membership timeline, so the export answers 200. With wave 1 but the
    /// timeline left out of the comparison (mutation 15013-T/L-3) the answer is 200 as well: a comparison of the pieces alone
    /// cannot catch this edit.</para>
    /// </summary>
    [Fact]
    public async Task MembershipEdit_DatedBeforeMAndAfterTheLedgerStart_TripsTheRecheck()
    {
        var (payroll, employee) = await SceneAsync(withJanuary: true);
        using (var february = await payroll.ExportAsync(employee, Org, Feb01, Feb28))
            Assert.True(february.StatusCode == HttpStatusCode.OK, $"the export of February: {await february.Content.ReadAsStringAsync()}");

        using var refused = await ExportOfMarchWithAnEditInTheGapAsync(payroll, employee, () => ExecAsync(
            """
            INSERT INTO employee_hr_facts (employee_id, on_flex_scheme, effective_from, effective_to)
            VALUES (@e, FALSE, DATE '2026-02-10', DATE '2026-02-20'),
                   (@e, TRUE,  DATE '2026-02-20', NULL)
            """, ("e", employee)));

        await AssertInputsChangedAsync(refused);
        Assert.Equal(0L, await ExportRecordCountAsync(employee, 3));
    }

    // ─── helpers ──────────────────────────────────────────────────────────

    /// <summary>The 409 of <c>payroll-inputs-changed</c>: exactly the four members the contract names, the export's sentence and
    /// the month, and no date anywhere in the body (ADR-040 D7). Literals, never the constants.</summary>
    private static async Task AssertInputsChangedAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Conflict, $"expected 409 payroll-inputs-changed, got {(int)response.StatusCode}: {text}");
        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        Assert.Equal(
            new[] { "error", "kind", "month", "success" },
            root.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray());
        Assert.False(root.GetProperty("success").GetBoolean());
        Assert.Equal(ExportSentence, root.GetProperty("error").GetString());
        Assert.Equal("payroll-inputs-changed", root.GetProperty("kind").GetString());
        Assert.Equal("2026-03", root.GetProperty("month").GetString());
        Assert.DoesNotMatch(new Regex(@"\d{4}-\d{2}-\d{2}"), text);
    }

    private Task<long> ExportRecordCountAsync(string employee, int month) => CountAsync(
        "SELECT COUNT(*) FROM payroll_export_records WHERE employee_id = @e AND year = 2026 AND month = @m", ("e", employee), ("m", month));

    /// <summary>A refused export wrote no March export record, no <c>PayrollExportGenerated</c> and no delivery envelope for the
    /// employee; the calculation's own manifest stays (it was written before the recording began).</summary>
    private async Task AssertNothingWrittenAsync(string employee)
    {
        Assert.Equal(0L, await ExportRecordCountAsync(employee, 3));
        Assert.Equal(0L, await CountAsync(
            "SELECT COUNT(*) FROM payroll_deliveries WHERE employee_id = @e",
            ("e", employee)));
        Assert.Equal(0L, await CountAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @s AND event_type = 'PayrollExportGenerated'",
            ("s", $"employee-{employee}")));
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM segment_manifests WHERE employee_id = @e AND period_start = DATE '2026-03-01'", ("e", employee)));
    }
}
