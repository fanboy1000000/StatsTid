using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using StatsTid.Tests.Regression.Contracts;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Balance;

/// <summary>
/// S150 / TASK-15054-T (W2d; R-D70) — the balance summary (<c>GET /api/balance/{id}/summary</c>) serves the latest
/// RECORDED month's flex outcome as one nested member, <c>flexOutcome</c>, beside <c>flexBalance</c> and
/// <c>flexBalanceMonth</c>.
///
/// <para><b>Plain language.</b> Each month payroll has settled stores what flex did that month: whether the institution's
/// cap removed hours, an exit (the person left the job or the flex scheme), how far below the minus cap they ended and how
/// many worked hours a daily cap left out. The screen used to show only the balance, so 12 hours removed at the cap looked
/// like an unexplained drop. These facts pin that each figure arrives exactly as the record holds it, that a record the
/// month never wrote gives <c>null</c> (never a made-up 0), and that a leaver's exit DATE is never served (it is an
/// employment date: ADR-040 D7, ruling W2d-14).</para>
///
/// <para><b>Seeds.</b> Ledger records through <see cref="FlexLedgerSeed.SeedAsync"/>, which writes the record's own columns
/// through the table's CHECK (<c>payroll_export_records_balances_paired</c>): the seed helper rather than payroll's route,
/// because the fact is about what the READ serves, and the CHECK still refuses a record the engine could not have written
/// (R-D62). Every expected value is the column the fact wrote, stated as a literal here; none is read back from a run.
/// Employees are the init.sql seed users <c>emp001</c> (STY01) and <c>emp002</c> (STY02); a fresh container per fact.</para>
///
/// <para><b>Every fact is Docker-gated and CI-pending (R-30).</b> Kind <b>F</b>: on <c>50565d6c</c> no endpoint serves the
/// outcome, so <c>GetProperty("flexOutcome")</c> throws. Each fact's Red conditions are in its docstring.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class FlexOutcomeSummaryTests : IAsyncLifetime
{
    private const string Emp = "emp001";   // STY01, AC
    private const string EmpOrg = "STY01";
    private const string Emp2 = "emp002";  // STY02, HK
    private const string Emp2Org = "STY02";

    private static readonly DateOnly Mar = new(2026, 3, 1);
    private static readonly DateOnly Apr = new(2026, 4, 1);

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        _ = _factory.CreateClient(); // boot seeders; seed records AFTER this (S63 lesson)
    }

    public async Task DisposeAsync()
    {
        _factory?.Dispose();
        if (_harness is not null) await _harness.DisposeAsync();
    }

    /// <summary><b>Kind F.</b> Records for 2026-03 (PAID_1_1, 4.5 removed) and 2026-04 (FORFEITED, 12.00 removed), and a LATER
    /// raw record for 2026-05 (null balances). The outcome is the NEWEST LEDGER record's: FORFEITED, 12.00 removed, no exit,
    /// breach null (no minus cap), excess 0, with the balance (20) and month ("2026-04") of the same record.
    /// <para><b>Red conditions:</b> on <c>50565d6c</c> the summary has no <c>flexOutcome</c> member (<c>GetProperty</c>
    /// throws). A reader that took the first record, or the newest row, serves PAID_1_1 or a null.</para></summary>
    [Fact]
    public async Task Summary_Forfeited_ServesTwelveHoursRemoved_FromTheNewestLedgerRecord()
    {
        await FlexLedgerSeed.SeedAsync(_harness.ConnectionString, Emp, Mar, closing: 6m, opening: 0m,
            capState: "PAID_1_1", capRemovedHours: 4.5m);
        await FlexLedgerSeed.SeedAsync(_harness.ConnectionString, Emp, Apr, closing: 20m, opening: 6m,
            provenance: "CHAINED", capState: "FORFEITED", capRemovedHours: 12.00m);
        await SeedRawRecordAsync(Emp, 2026, 5);

        var root = (await GetSummaryAsync(Emp, EmpOrg)).Root;

        Assert.Equal(20m, root.GetProperty("flexBalance").GetDecimal());
        Assert.Equal("2026-04", root.GetProperty("flexBalanceMonth").GetString());
        FlexOutcomeAssert.Equal(root.GetProperty("flexOutcome"), "FORFEITED", 12.00m,
            exitKind: null, exitDate: null, exitForfeited: null, exitDeficit: null, minusCapBreach: null, dailyCapExcess: 0m);
    }

    /// <summary><b>Kind F.</b> NO_CAP_CONFIGURED with 0 removed (the screen's "Ingen flexgrænse"); the daily excess 1.25 is
    /// served on its own member, not mixed into the removed hours.
    /// <para><b>Red conditions:</b> no <c>flexOutcome</c> member on <c>50565d6c</c>; a mapping that swapped the two hour
    /// figures serves 1.25 removed and 0 excess.</para></summary>
    [Fact]
    public async Task Summary_NoCapConfigured_ServesZeroRemoved()
    {
        await FlexLedgerSeed.SeedAsync(_harness.ConnectionString, Emp, Apr, closing: 3m, capState: "NO_CAP_CONFIGURED",
            capRemovedHours: 0m, dailyCapExcessHours: 1.25m);

        var outcome = (await GetSummaryAsync(Emp, EmpOrg)).Root.GetProperty("flexOutcome");

        FlexOutcomeAssert.Equal(outcome, "NO_CAP_CONFIGURED", 0m,
            exitKind: null, exitDate: null, exitForfeited: null, exitDeficit: null, minusCapBreach: null, dailyCapExcess: 1.25m);
    }

    /// <summary><b>Kind F.</b> PAID_1_1 with its 3.25 removed hours (paid out 1:1, not forfeited).
    /// <para><b>Red conditions:</b> no <c>flexOutcome</c> member on <c>50565d6c</c>.</para></summary>
    [Fact]
    public async Task Summary_Paid1To1_ServesItsRemovedHours()
    {
        await FlexLedgerSeed.SeedAsync(_harness.ConnectionString, Emp, Apr, closing: 37m, opening: 36m,
            provenance: "CHAINED", capState: "PAID_1_1", capRemovedHours: 3.25m);

        var outcome = (await GetSummaryAsync(Emp, EmpOrg)).Root.GetProperty("flexOutcome");

        FlexOutcomeAssert.Equal(outcome, "PAID_1_1", 3.25m,
            exitKind: null, exitDate: null, exitForfeited: null, exitDeficit: null, minusCapBreach: null, dailyCapExcess: 0m);
    }

    /// <summary><b>Kind F.</b> OFF_SCHEME: no day of the month on the flex scheme, so the record opens and closes at 0, removes
    /// and excludes 0 and has no exit (the CHECK's rule); the outcome is served as that, not as a null.
    /// <para><b>Red conditions:</b> no <c>flexOutcome</c> member on <c>50565d6c</c>.</para></summary>
    [Fact]
    public async Task Summary_OffScheme_ServesTheStateAndZeros()
    {
        await FlexLedgerSeed.SeedAsync(_harness.ConnectionString, Emp, Apr, closing: 0m, opening: 0m, capState: "OFF_SCHEME");

        var root = (await GetSummaryAsync(Emp, EmpOrg)).Root;

        Assert.Equal(0m, root.GetProperty("flexBalance").GetDecimal());
        FlexOutcomeAssert.Equal(root.GetProperty("flexOutcome"), "OFF_SCHEME", 0m,
            exitKind: null, exitDate: null, exitForfeited: null, exitDeficit: null, minusCapBreach: null, dailyCapExcess: 0m);
    }

    /// <summary><b>Kind F.</b> A LEFT_SCHEME exit dated 2026-04-09 (mid-month, so the balance need not close at 0) with the
    /// two sums, 1.5 forfeited and 2.25 deficit: kind, date and both sums are served (a membership date, not an employment
    /// date).
    /// <para><b>Red conditions:</b> no <c>flexOutcome</c> member on <c>50565d6c</c>; a query that blanked every exit date
    /// would serve a null date.</para></summary>
    [Fact]
    public async Task Summary_LeftScheme_ServesKindDateAndTheTwoSums()
    {
        await FlexLedgerSeed.SeedAsync(_harness.ConnectionString, Emp, Apr, closing: 4.5m, capState: "WITHIN_CAP",
            exitKind: "LEFT_SCHEME", exitDate: new DateOnly(2026, 4, 9), exitForfeitedHours: 1.5m, exitDeficitHours: 2.25m);

        var outcome = (await GetSummaryAsync(Emp, EmpOrg)).Root.GetProperty("flexOutcome");

        FlexOutcomeAssert.Equal(outcome, "WITHIN_CAP", 0m,
            exitKind: "LEFT_SCHEME", exitDate: "2026-04-09", exitForfeited: 1.5m, exitDeficit: 2.25m,
            minusCapBreach: null, dailyCapExcess: 0m);
    }

    /// <summary><b>Kind F.</b> The cap state is the month's LAST cap test alone, so a month can be served <c>WITHIN_CAP</c> and
    /// still have removed hours (R-5a-154 WARNING 1). The shape is the engine's off-and-back-on month (FlexBalanceRule): the
    /// person opens April at 40 and is on the scheme to 2026-04-09; that first stretch settles to 47 and the cap test removes
    /// 10 (balance 37), then the exit forfeits the 37 (a LEFT_SCHEME exit, deficit 0); they return on 2026-04-20 and the
    /// second stretch, the month's last, ends within the cap at 6.5. The record is WITHIN_CAP with 10 removed, the sum of
    /// every cap test of the month, while the state names only the last. The summary serves exactly that, as recorded.
    /// <para>Why the state alone does not tell whether hours were removed: <c>FORFEITED</c> and <c>PAID_1_1</c> force removed
    /// above 0 (the CHECK), but the reverse does not hold: an earlier stretch's cap test is overwritten by the last one's
    /// state while its removed hours stay in the sum. A screen that showed removed hours only under FORFEITED or PAID_1_1
    /// would hide these 10 hours.</para>
    /// <para><b>Red conditions:</b> no <c>flexOutcome</c> member on <c>50565d6c</c> (<c>GetProperty</c> throws). A read that
    /// served 0 removed hours unless the state is FORFEITED or PAID_1_1, or one that derived the state from the removed hours,
    /// fails the state or the 10 assertion.</para></summary>
    [Fact]
    public async Task Summary_WithinCap_WithRemovedHours_ServedAsRecorded()
    {
        await FlexLedgerSeed.SeedAsync(_harness.ConnectionString, Emp, Apr, closing: 6.5m, opening: 40m, provenance: "CHAINED",
            capState: "WITHIN_CAP", capRemovedHours: 10m,
            stretches: "2026-04-01..2026-04-09 ON; 2026-04-10..2026-04-19 OFF; 2026-04-20..2026-05-01 ON",
            exitKind: "LEFT_SCHEME", exitDate: new DateOnly(2026, 4, 9), exitForfeitedHours: 37m, exitDeficitHours: 0m);

        var root = (await GetSummaryAsync(Emp, EmpOrg)).Root;

        Assert.Equal(6.5m, root.GetProperty("flexBalance").GetDecimal());
        FlexOutcomeAssert.Equal(root.GetProperty("flexOutcome"), "WITHIN_CAP", 10m,
            exitKind: "LEFT_SCHEME", exitDate: "2026-04-09", exitForfeited: 37m, exitDeficit: 0m,
            minusCapBreach: null, dailyCapExcess: 0m);
    }

    /// <summary><b>Kind F.</b> A LEAVER exit (the person left the job; closing 0, forfeited 5.5, deficit 0), whose stored date
    /// 2026-04-17 is the last employed day. Ruling W2d-14 (ADR-040 D7): the kind and the two sums are served, the date is
    /// <b>null</b> for every caller (the employee reads this), and the date text does not appear anywhere in the response.
    /// <para><b>Red conditions:</b> no <c>flexOutcome</c> member on <c>50565d6c</c>; a query that stops blanking a LEAVER's
    /// date serves "2026-04-17" (the date assertion and the raw-body assertion fail).</para></summary>
    [Fact]
    public async Task Summary_Leaver_ServesKindAndSums_ButNeverTheEmploymentDate()
    {
        await FlexLedgerSeed.SeedAsync(_harness.ConnectionString, Emp, Apr, closing: 0m, opening: 5.5m, provenance: "CHAINED",
            capState: "WITHIN_CAP", exitKind: "LEAVER", exitDate: new DateOnly(2026, 4, 17),
            exitForfeitedHours: 5.5m, exitDeficitHours: 0m);

        var (root, raw) = await GetSummaryAsync(Emp, EmpOrg);

        Assert.Equal(0m, root.GetProperty("flexBalance").GetDecimal());
        FlexOutcomeAssert.Equal(root.GetProperty("flexOutcome"), "WITHIN_CAP", 0m,
            exitKind: "LEAVER", exitDate: null, exitForfeited: 5.5m, exitDeficit: 0m, minusCapBreach: null, dailyCapExcess: 0m);
        Assert.DoesNotContain("2026-04-17", raw);
    }

    /// <summary><b>Kind F.</b> The minus-cap breach has two distinct answers (R-D46 Ruling 2). Record A (no month-end test ran:
    /// breach column NULL) serves <c>null</c>; record B (the test ran, within the cap: breach 0) serves the number <c>0</c>.
    /// Two employees, so the two answers are read side by side.
    /// <para><b>Red conditions:</b> no <c>flexOutcome</c> member on <c>50565d6c</c>; a read that maps a null breach to 0
    /// fails A's null assertion.</para></summary>
    [Fact]
    public async Task Summary_MinusCapBreach_NullAndZero_AreTwoDistinctAnswers()
    {
        await FlexLedgerSeed.SeedAsync(_harness.ConnectionString, Emp, Apr, closing: 2m, capState: "WITHIN_CAP",
            minusCapBreachHours: null);
        await FlexLedgerSeed.SeedAsync(_harness.ConnectionString, Emp2, Apr, closing: 2m, capState: "WITHIN_CAP",
            minusCapBreachHours: 0m);

        var notMeasured = (await GetSummaryAsync(Emp, EmpOrg)).Root.GetProperty("flexOutcome");
        var measuredWithin = (await GetSummaryAsync(Emp2, Emp2Org)).Root.GetProperty("flexOutcome");

        Assert.Equal(JsonValueKind.Null, notMeasured.GetProperty("minusCapBreachHours").ValueKind);
        Assert.Equal(JsonValueKind.Number, measuredWithin.GetProperty("minusCapBreachHours").ValueKind);
        Assert.Equal(0m, measuredWithin.GetProperty("minusCapBreachHours").GetDecimal());
    }

    /// <summary><b>Kind F.</b> A positive breach (1.75 hours below the minus cap at month end) and a daily-cap excess of 0.75
    /// hours are each served on their own member.
    /// <para><b>Red conditions:</b> no <c>flexOutcome</c> member on <c>50565d6c</c>; a mapping that swapped breach and excess
    /// serves 0.75 and 1.75 the wrong way round.</para></summary>
    [Fact]
    public async Task Summary_PositiveBreach_AndDailyCapExcess_ServedOnTheirOwnMembers()
    {
        await FlexLedgerSeed.SeedAsync(_harness.ConnectionString, Emp, Apr, closing: -21.75m, capState: "WITHIN_CAP",
            dailyCapExcessHours: 0.75m, minusCapBreachHours: 1.75m);

        var outcome = (await GetSummaryAsync(Emp, EmpOrg)).Root.GetProperty("flexOutcome");

        FlexOutcomeAssert.Equal(outcome, "WITHIN_CAP", 0m,
            exitKind: null, exitDate: null, exitForfeited: null, exitDeficit: null, minusCapBreach: 1.75m, dailyCapExcess: 0.75m);
    }

    /// <summary><b>Kind F.</b> No ledger record: <c>flexOutcome</c> is null exactly when <c>flexBalance</c> is (the screen's
    /// "ingen afregnet måned"). An employee whose ONLY record is a raw one has none either.
    /// <para><b>Red conditions:</b> no <c>flexOutcome</c> member on <c>50565d6c</c> (<c>GetProperty</c> throws); a reader that
    /// served an empty outcome object for no record fails the null assertion.</para></summary>
    [Fact]
    public async Task Summary_NoLedgerRecord_FlexOutcomeIsNull_AsFlexBalanceIs()
    {
        await SeedRawRecordAsync(Emp2, 2026, 5);

        var none = (await GetSummaryAsync(Emp, EmpOrg)).Root;
        var rawOnly = (await GetSummaryAsync(Emp2, Emp2Org)).Root;

        foreach (var root in new[] { none, rawOnly })
        {
            Assert.Equal(JsonValueKind.Null, root.GetProperty("flexBalance").ValueKind);
            Assert.Equal(JsonValueKind.Null, root.GetProperty("flexOutcome").ValueKind);
        }
    }

    // ── helpers ──

    private async Task<(JsonElement Root, string Raw)> GetSummaryAsync(string employeeId, string orgId)
    {
        using var client = S120ContractAssert.EmployeeClient(_factory, employeeId, orgId);
        using var rsp = await client.GetAsync($"/api/balance/{employeeId}/summary?year=2026&month=6");
        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        var raw = await rsp.Content.ReadAsStringAsync();
        return (JsonDocument.Parse(raw).RootElement, raw);
    }

    /// <summary>A raw record: a raw export route's row, with every ledger column NULL (the CHECK's first branch).</summary>
    private async Task SeedRawRecordAsync(string employeeId, int year, int month)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO payroll_export_records
                (export_id, period_id, employee_id, year, month, exported_at,
                 original_lines, current_effective_lines, content_hash, source)
            VALUES
                (gen_random_uuid(), NULL, @emp, @y, @m, NOW(), '[]'::jsonb, '[]'::jsonb, 's150-raw-seed', 'CALCULATE_AND_EXPORT')
            """, conn);
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("y", year);
        cmd.Parameters.AddWithValue("m", month);
        await cmd.ExecuteNonQueryAsync();
    }
}
