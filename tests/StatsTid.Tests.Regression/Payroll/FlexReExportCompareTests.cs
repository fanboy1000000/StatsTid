using System.Net;
using System.Text.Json;
using static StatsTid.Tests.Regression.Payroll.FlexRecordingWorld;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S150 / TASK-15043-T (R-5a-139 item 1; S146 R-16 widened) - a re-export of a month with the same lines is the "nothing
/// changed" no-op only when the month's whole recorded flex outcome is unchanged too, not just its balances; otherwise it is
/// the 409 that sends the administrator to a correction.
///
/// <para>
/// <b>In plain language.</b> Sending an already-exported month to payroll again with exactly the same lines does nothing and
/// returns the export that exists. Since this stack, a month's record also holds nine flex facts (the cap outcome, the
/// breach, the membership text and so on), and some of them can change while the lines and the balances stay put: adding a
/// minus cap turns "not measured" into a breach, adding a plus cap the month never reaches turns "no flex cap configured"
/// into "within the cap", and HR moving a weekend off the scheme changes the membership text. Each is a changed month, and an
/// exported month changes only by a correction, so the re-export answers 409 and changes nothing; the correction then
/// records the new outcome. An unchanged re-export, and a re-export of a month before the ledger start, are still the
/// no-op.
/// </para>
///
/// <para>
/// <b>Why every month here has no hours (R-54).</b> Each calculation stamps its lines with its own manifest id, and the
/// content hash covers the lines, so a re-export of a month WITH lines always has a different hash and meets the "different
/// content" 409 first. Only a month with no lines reaches the flex compare. By hand: June 2026 has 22 weekdays and no
/// holiday, so with no hours worked the delta is -22 x 7.40 = <b>-162.80</b> and the month closes at -162.80 from a
/// <c>LEDGER_START</c> 0; August 2026 (Saturday 1 to Monday 31) has 21 weekdays, -21 x 7.40 = <b>-155.40</b>. HK OK26,
/// fraction 1.0, the real Rule Engine.
/// </para>
///
/// <para>
/// <b>Inputs.</b> The caps through the profile writer, membership through the HR-facts writer, after the first export;
/// approvals, the July ledger record and June's raw record by SQL (<see cref="FlexRecordingWorld"/>). Docker-gated:
/// <b>CI-pending</b>.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class FlexReExportCompareTests : IClassFixture<FlexLedgerHostFixture>, IAsyncLifetime
{
    private static readonly DateOnly Apr = new(2026, 4, 1);
    private static readonly DateOnly Jun = new(2026, 6, 1);
    private static readonly DateOnly Jul = new(2026, 7, 1);
    private static readonly DateOnly Aug = new(2026, 8, 1);

    /// <summary>June with no hours, first exported: the record every 409 fact below must leave exactly as it is.</summary>
    private static readonly Flex JuneAsExported = new(
        0m, -162.80m, "LEDGER_START", "NO_CAP_CONFIGURED", 0m, null, null, null, null, null, 0m, "2026-06-01..2026-07-01 ON");

    private readonly FlexLedgerHostFixture _fx;
    private FlexRecordingWorld _w = null!;

    public FlexReExportCompareTests(FlexLedgerHostFixture fx) => _fx = fx;

    public Task InitializeAsync()
    {
        _w = FlexRecordingWorld.Create(_fx);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _w.DisposeAsync();

    /// <summary>
    /// <b>F (CI).</b> R-5a-139 item 1, Fable's case. June is exported with no minus cap (breach NULL, "not measured"). The
    /// institution then sets a minus cap of 150.00 from 1 April (the profile writer), so the engine now measures the breach:
    /// max(0, 162.80 - 150.00) = <b>12.80</b>. The re-export has the same lines (none) and the same balances, but a different
    /// recorded flex outcome: it answers <b>409</b> <c>payroll-export-conflict</c> whose message names a correction
    /// (<c>/api/payroll/recalculate</c>) and the changed flex outcome; the record's nine columns are unchanged and no second
    /// export event exists. No dead end: June's correction then records the breach 12.80 (closing still -162.80, never
    /// deducted), and a re-export after it is the no-op again, 200 with the original export id.
    /// <para><b>Red conditions (F).</b> On <c>225ac6fa</c>'s <c>PayrollExportService.cs</c> (the compare of the balances
    /// alone) the re-export answers <b>200</b> with the old export id and the record keeps "not measured", so the 409
    /// assertion fails. Task-local mutation 15043-T/L-13 (the compare reduced back to the balances) fails it the same way.</para>
    /// </summary>
    [Fact]
    public async Task ReExport_AfterAMinusCapIsAdded_Answers409_RecordUnchanged_ACorrectionRecordsTheBreach()
    {
        var p = await JuneExportedAsync();
        var exportId = (await _fx.RequireRecordAsync(p.EmployeeId, Jun)).ExportId;

        await _w.SaveProfileAsync(p, "OK26", Apr, new Dictionary<string, object?> { ["flexMinusCapHours"] = 150.00m });
        var reExport = await _w.ExportAsync(p, Jun);

        await AssertTheConflictAsync(p, reExport);

        OkCorrection(await _w.RecalculateAsync(p, Jun), "June's correction");
        Assert.Equal(JuneAsExported with { Breach = 12.80m }, Of(await _w.RequireRecordAsync(p, Jun)));
        Ok(await _w.ExportAsync(p, Jun), "the re-export after the correction");
        Assert.Equal(exportId, (await _fx.RequireRecordAsync(p.EmployeeId, Jun)).ExportId);
        Assert.Equal(1, await _fx.CountExportEventsAsync(p.EmployeeId));
    }

    /// <summary>
    /// <b>F (CI).</b> R-5a-139 item 1, Codex's case. June is exported with no plus cap (<c>NO_CAP_CONFIGURED</c>). The
    /// institution then sets a plus cap of 37.00, which the month (at -162.80) never reaches, so the engine now answers
    /// <c>WITHIN_CAP</c> with nothing removed. The re-export answers <b>409</b> <c>payroll-export-conflict</c> naming a
    /// correction; the record still says <c>NO_CAP_CONFIGURED</c> and its nine columns are unchanged; no second event.
    /// <para><b>Red conditions (F).</b> On <c>225ac6fa</c>'s <c>PayrollExportService.cs</c> the re-export answers <b>200</b>
    /// (the balances match) and the record keeps <c>NO_CAP_CONFIGURED</c> where <c>WITHIN_CAP</c> is now true. L-13 fails it
    /// the same way.</para>
    /// </summary>
    [Fact]
    public async Task ReExport_AfterAPlusCapAboveTheBalanceIsAdded_Answers409_RecordUnchanged()
    {
        var p = await JuneExportedAsync();

        await _w.SaveProfileAsync(p, "OK26", Apr, new Dictionary<string, object?> { ["flexPlusCapHours"] = 37.00m });
        var reExport = await _w.ExportAsync(p, Jun);

        await AssertTheConflictAsync(p, reExport);
    }

    /// <summary>
    /// <b>F (CI).</b> R-5a-139 item 1, the membership text, built with the real engine. August 2026 opens on a Saturday. It is
    /// exported with no hours (<c>LEDGER_START</c> 0 to -155.40, <c>NO_CAP_CONFIGURED</c>, <c>2026-08-01..2026-09-01 ON</c>).
    /// HR then records the person off the scheme from Saturday 1 August and on again from Monday 3 August. The two days off
    /// carry no norm and no hours, and no on-scheme stretch precedes them, so no exit, no balance and no cap state moves: the
    /// delta is still -21 x 7.40 = -155.40 and the closing -155.40. Only the text changes, to
    /// <c>2026-08-01..2026-08-02 OFF; 2026-08-03..2026-09-01 ON</c>. The re-export answers <b>409</b>
    /// <c>payroll-export-conflict</c>; the record keeps its text and its nine columns; no second event.
    /// <para><b>Why not the reviewers' literal shape</b> ("days worked exactly at the norm"): worked days have lines, and a
    /// re-export of a month with lines always differs in content (R-54, class remarks), so it never reaches this compare. A
    /// weekend with no hours carries delta 0 off the scheme or on it, which is the same principle on a month with no lines.</para>
    /// <para><b>Red conditions (F).</b> On <c>225ac6fa</c>'s <c>PayrollExportService.cs</c> the re-export answers <b>200</b>
    /// (the balances match) and the record keeps the all-on text. L-13 fails it the same way.</para>
    /// </summary>
    [Fact]
    public async Task ReExport_AfterAWeekendIsMovedOffTheScheme_Answers409_TheMembershipTextUnchanged()
    {
        var p = await _w.NewPersonAsync();
        await _w.ApproveMonthAsync(p, Jul); // August's opening week (Monday 27 July to Sunday 2 August) reaches July
        await _w.ApproveMonthAsync(p, Aug);
        Ok(await _w.ExportAsync(p, Aug), "August");
        var exported = new Flex(
            0m, -155.40m, "LEDGER_START", "NO_CAP_CONFIGURED", 0m, null, null, null, null, null, 0m, "2026-08-01..2026-09-01 ON");
        var record = await _w.RequireRecordAsync(p, Aug);
        Assert.Equal(exported, Of(record));
        Assert.Empty(record.CurrentLines); // non-vacuity: a month with no lines, so the re-export reaches the flex compare

        await _w.SaveMembershipAsync(p, Aug, onFlexScheme: false);
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 8, 3), onFlexScheme: true);
        var reExport = await _w.ExportAsync(p, Aug);

        AssertConflictBody(reExport);
        Assert.Equal(exported, Of(await _w.RequireRecordAsync(p, Aug)));
        Assert.Equal(1, await _fx.CountExportEventsAsync(p.EmployeeId));
    }

    /// <summary>
    /// <b>R (CI).</b> R-5a-139 item 1, the compare is not over-strict: June re-exported with nothing changed is still the
    /// no-op, 200, with the original export id, the record unchanged and exactly one export event.
    /// <para><b>Red conditions (R).</b> It holds on <c>225ac6fa</c> too. Task-local mutation 15043-T/L-14 (the flex compare
    /// answers "differs" for every month) turns the second export into a 409 and fails the <c>Ok</c>; a compare that weighed
    /// a decimal's scale (0.00 against 0) would fail it the same way.</para>
    /// </summary>
    [Fact]
    public async Task ReExport_Unchanged_IsStillTheNoOp_200_TheSameExportId_NothingEmitted()
    {
        var p = await JuneExportedAsync();
        var exportId = (await _fx.RequireRecordAsync(p.EmployeeId, Jun)).ExportId;

        Ok(await _w.ExportAsync(p, Jun), "the unchanged re-export");

        Assert.Equal(exportId, (await _fx.RequireRecordAsync(p.EmployeeId, Jun)).ExportId);
        Assert.Equal(JuneAsExported, Of(await _w.RequireRecordAsync(p, Jun)));
        Assert.Equal(1, await _fx.CountExportEventsAsync(p.EmployeeId));
    }

    /// <summary>
    /// <b>R (CI).</b> R-5a-139 item 1, <c>UNTRACKED</c>: the person's ledger starts in July (a recorded July), and June, a month
    /// before the ledger start, already holds a raw record with no lines (what the retired raw routes wrote). June's re-export
    /// runs <c>UNTRACKED</c> (no balances, no flex outcome), has the same lines (none), and its compare is "all null against
    /// all null": 200, the result <c>UNTRACKED</c> with no balance, no export event, and the raw record unchanged (no balance,
    /// no flex column).
    /// <para><b>Red conditions (R).</b> It holds on <c>225ac6fa</c> too. L-14 turns it into a 409; a compare that required
    /// the nine columns to equal an outcome an <c>UNTRACKED</c> month never has would fail it the same way.</para>
    /// </summary>
    [Fact]
    public async Task ReExport_Untracked_SameLines_IsStillTheNoOp_200_NothingEmitted()
    {
        var p = await _w.NewPersonAsync();
        await _w.SeedLedgerMonthAsync(p, Jul, closing: 0m); // the ledger starts in July
        await _fx.SeedRawRecordAsync(p.EmployeeId, Jun);     // June, recorded raw with no lines
        await _w.ApproveMonthAsync(p, Jun);

        var result = Ok(await _w.ExportAsync(p, Jun), "June, untracked");

        Assert.Equal(("UNTRACKED", (decimal?)null, (decimal?)null), (result.FlexProvenance, result.OpeningFlexBalance, result.ClosingFlexBalance));
        Assert.Equal(new Flex(null, null, null, null, null, null, null, null, null, null, null, null), Of(await _w.RequireRecordAsync(p, Jun)));
        Assert.Equal(0, await _fx.CountExportEventsAsync(p.EmployeeId));
    }

    // ─── helpers ──────────────────────────────────────────────────────────

    /// <summary>A person whose June 2026 (no hours) is exported: <see cref="JuneAsExported"/>, no lines, one event.</summary>
    private async Task<Person> JuneExportedAsync()
    {
        var p = await _w.NewPersonAsync();
        await _w.ApproveMonthAsync(p, Jun);
        Ok(await _w.ExportAsync(p, Jun), "June");
        var record = await _w.RequireRecordAsync(p, Jun);
        Assert.Equal(JuneAsExported, Of(record));
        Assert.Empty(record.CurrentLines); // non-vacuity: a month with no lines, so a re-export reaches the flex compare
        Assert.Equal(1, await _fx.CountExportEventsAsync(p.EmployeeId));
        return p;
    }

    /// <summary>The 409 of a changed June: the body, June's record exactly as first exported, and still one export event.</summary>
    private async Task AssertTheConflictAsync(Person p, (HttpStatusCode Status, string Json) reExport)
    {
        AssertConflictBody(reExport);
        Assert.Equal(JuneAsExported, Of(await _w.RequireRecordAsync(p, Jun)));
        Assert.Equal(1, await _fx.CountExportEventsAsync(p.EmployeeId));
    }

    /// <summary>409 <c>payroll-export-conflict</c>, its message naming the changed flex outcome and the correction route.</summary>
    private static void AssertConflictBody((HttpStatusCode Status, string Json) response)
    {
        Assert.True(response.Status == HttpStatusCode.Conflict, $"expected 409, got {(int)response.Status}: {response.Json}");
        using var body = JsonDocument.Parse(response.Json);
        var error = body.RootElement.GetProperty("error").GetString()!;
        Assert.Multiple(
            () => Assert.Equal("payroll-export-conflict", body.RootElement.GetProperty("kind").GetString()),
            () => Assert.Contains("recorded flex outcome", error, StringComparison.Ordinal),
            () => Assert.Contains("use a correction (/api/payroll/recalculate)", error, StringComparison.Ordinal));
    }
}
