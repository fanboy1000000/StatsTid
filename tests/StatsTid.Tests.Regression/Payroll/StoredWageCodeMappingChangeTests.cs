using System.Net;
using System.Text.Json;
using StatsTid.Integrations.Payroll.Services;
using static StatsTid.Tests.Regression.Payroll.FlexRecordingWorld;
using static StatsTid.Tests.Regression.Payroll.WageCodeProofKit;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S152 / TASK-15221-T (AC-21, AC-36 payout exception, AC-38, AC-40; QUAL-259) - what happens to a recorded month when the
/// pay-code table changes.
///
/// <para><b>In plain language.</b> A payslip must be provable afterwards. "Replay" re-runs a recorded month from what the month
/// recorded about itself, including the pay codes it used; an administrator deleting, editing or refilling a mapping later must
/// not change what the replay shows. A "correction" is the opposite: a new calculation that uses the codes in force now, so it
/// moves hours from the old code to the new where the table now says so.</para>
///
/// <para><b>Hand figures.</b> June 2026 has 22 weekdays of 7.40 h: days 1-24 are 18 days = <b>133.20 h</b>, days 25-30 are 4
/// days = <b>29.60 h</b>. March 2026 (OK24): days 1-24 are 17 days = <b>125.80 h</b>, days 25-31 are 5 days = <b>37.00 h</b>.
/// The seeded HK code for normal hours is <c>SLS_0110</c>.</para>
///
/// <para>Each test owns a database (the mapping table is edited). Docker-gated: <b>CI-pending</b>.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class StoredWageCodeMappingChangeTests : IAsyncLifetime
{
    private const string Old = "SLS_0110";
    private const string New = "SLS_0199";
    private static readonly DateOnly Mar = new(2026, 3, 1);
    private static readonly DateOnly Jun = new(2026, 6, 1);
    private static readonly DateOnly Jun25 = new(2026, 6, 25);
    private static readonly DateOnly Mar25 = new(2026, 3, 25);

    private readonly FlexLedgerHostFixture _fx = new();
    private FlexRecordingWorld _w = null!;

    public async Task InitializeAsync()
    {
        await _fx.InitializeAsync();
        _w = FlexRecordingWorld.Create(_fx);
    }

    public async Task DisposeAsync()
    {
        await _w.DisposeAsync();
        await _fx.DisposeAsync();
    }

    // ─── AC-21: unfinished month (a segment starting on or after the change) ───────────────────────────────────

    /// <summary>
    /// <b>RED (AC-21).</b> June is recorded, then on 23 June the normal-hours mapping is <c>delete</c>d, <c>edit</c>ed (closed and
    /// reopened with another code on the 23rd) or deleted on the 20th and <c>refill</c>ed from the 23rd. The segment from the 25th
    /// starts after the change. The replay of the recorded month shows the recorded lines: 133.20 h and 29.60 h on <c>SLS_0110</c>.
    /// For <c>refill</c> a correction first proves the change real: it moves the 29.60 h to the new code.
    /// <para><b>Red conditions.</b> Today the replay reads the live table at the segment start: <c>delete</c> drops the 29.60 h line
    /// group from the replay (the summary has one entry, not two); <c>edit</c> and <c>refill</c> show the new code on it. The
    /// <c>Assert.Equal</c> of the two summaries fails with <c>Assert.Equal() Failure: Collections differ</c>.</para>
    /// </summary>
    [Theory]
    [Trait("S152", "RED")]
    [InlineData("delete")]
    [InlineData("edit")]
    [InlineData("refill")]
    public async Task UnfinishedMonth_ReplayKeepsRecordedCodes_AfterTheMappingChanged(string change)
    {
        var p = await CutPersonAsync(_w, Jun);
        var recorded = Ok(await _w.ExportAsync(p, Jun), "June, recorded");
        var expected = new (DateOnly, string, string, decimal)[] { (Jun, NormalHours, Old, 133.20m), (Jun25, NormalHours, Old, 29.60m) };
        Assert.Equal(expected, Summary(recorded.ExportLines));
        var original = await NewestManifestAsync(_fx, p.EmployeeId);

        await ChangeAsync(change, unfinished: true);
        if (change == "refill")
        {
            var correction = OkCorrection(await _w.RecalculateAsync(p, Jun), "June, corrected after the refill");
            var moved = Assert.Single(correction.CorrectionLines, l => l.WageType == New);
            Assert.Equal(29.60m, moved.DifferenceHours);
        }

        var replay = await ReplayRealAsync(_fx, original);

        Assert.True(replay.Success, replay.ErrorMessage);
        Assert.Equal(expected, Summary(replay.ExportLines));
    }

    // ─── AC-21: finished month ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>GUARD (AC-21).</b> The same three changes made on 1 July, after June ended: the replay shows the recorded lines. Passes
    /// today, because both segments start before the change.
    /// <para><b>Red conditions (mutation).</b> "The replay looks codes up as of today instead of reading the stored ones"
    /// (<c>asOfDate</c> = today in the replay's mapping read): <c>delete</c> drops the lines, <c>edit</c> and <c>refill</c> show the
    /// new code, so the summary comparison fails.</para>
    /// </summary>
    [Theory]
    [Trait("S152", "GUARD")]
    [InlineData("delete")]
    [InlineData("edit")]
    [InlineData("refill")]
    public async Task FinishedMonth_ReplayKeepsRecordedCodes_AfterTheMappingChanged(string change)
    {
        var p = await CutPersonAsync(_w, Jun);
        var recorded = Ok(await _w.ExportAsync(p, Jun), "June, recorded");
        var expected = new (DateOnly, string, string, decimal)[] { (Jun, NormalHours, Old, 133.20m), (Jun25, NormalHours, Old, 29.60m) };
        Assert.Equal(expected, Summary(recorded.ExportLines));
        var original = await NewestManifestAsync(_fx, p.EmployeeId);

        await ChangeAsync(change, unfinished: false);

        var replay = await ReplayRealAsync(_fx, original);

        Assert.True(replay.Success, replay.ErrorMessage);
        Assert.Equal(expected, Summary(replay.ExportLines));
    }

    // ─── AC-38: correction ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>RED (AC-38, the original's replay).</b> March is recorded with a segment from the 25th; on the 23rd the code is changed.
    /// A correction moves exactly the 37.00 h of that segment to the new code; days 1-24 (125.80 h) keep the old. Replaying the
    /// original still shows <c>SLS_0110</c> on both segments; replaying the correction shows old then new.
    /// <para><b>Red conditions.</b> Today the original's replay reads the live table, so its second segment shows <c>SLS_0199</c>:
    /// the first summary comparison after the correction fails (<c>Assert.Equal() Failure: Collections differ</c>).</para>
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task Correction_AfterAChangeOnThe23rd_BothReplaysShowTheirOwnCodes()
    {
        var p = await CutPersonAsync(_w, Mar);
        var recorded = Ok(await _w.ExportAsync(p, Mar), "March, recorded");
        var oldCodes = new (DateOnly, string, string, decimal)[] { (Mar, NormalHours, Old, 125.80m), (Mar25, NormalHours, Old, 37.00m) };
        Assert.Equal(oldCodes, Summary(recorded.ExportLines));
        var original = await NewestManifestAsync(_fx, p.EmployeeId);

        await DeleteMappingAsync(_fx, NormalHours, "OK24", new DateOnly(2026, 3, 23));
        await InsertMappingAsync(_fx, NormalHours, "OK24", New, new DateOnly(2026, 3, 23));
        OkCorrection(await _w.RecalculateAsync(p, Mar), "March, corrected");
        var corrected = await NewestManifestAsync(_fx, p.EmployeeId);
        Assert.NotEqual(original, corrected); // the correction has a proof of its own

        var originalReplay = await ReplayRealAsync(_fx, original);
        var correctedReplay = await ReplayRealAsync(_fx, corrected);

        Assert.Equal(oldCodes, Summary(originalReplay.ExportLines));
        Assert.Equal(
            new (DateOnly, string, string, decimal)[] { (Mar, NormalHours, Old, 125.80m), (Mar25, NormalHours, New, 37.00m) },
            Summary(correctedReplay.ExportLines));
    }

    /// <summary>
    /// <b>GUARD (AC-38, only that segment moves).</b> The correction lines are exactly <c>SLS_0110</c> -37.00 h and
    /// <c>SLS_0199</c> +37.00 h.
    /// <para><b>Red conditions (mutation).</b> "Look the code up on the month's last day instead of the segment's first day": days
    /// 1-24 move too, so the differences read -162.80 / +162.80.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task Correction_MovesExactlyTheSegmentStartingAfterTheChange()
    {
        var p = await CutPersonAsync(_w, Mar);
        Ok(await _w.ExportAsync(p, Mar), "March, recorded");
        await DeleteMappingAsync(_fx, NormalHours, "OK24", new DateOnly(2026, 3, 23));
        await InsertMappingAsync(_fx, NormalHours, "OK24", New, new DateOnly(2026, 3, 23));

        var correction = OkCorrection(await _w.RecalculateAsync(p, Mar), "March, corrected");

        Assert.Equal(
            new[] { (Old, -37.00m), (New, 37.00m) },
            correction.CorrectionLines.Select(l => (l.WageType, l.DifferenceHours)).OrderBy(t => t.WageType, StringComparer.Ordinal).ToArray());
    }

    /// <summary>
    /// <b>RED (AC-38 with the mapping deleted and not refilled).</b> The correction is refused 422
    /// <c>payroll-wage-type-unmapped</c> (AC-16) and the recorded lines are unchanged; the original still replays with
    /// <c>SLS_0110</c> on both segments.
    /// <para><b>Red conditions.</b> Today the line without a mapping is skipped and the correction answers 200 ("expected 422, got 200"): the status
    /// assertion fails. (The refusal itself is TASK-15220's; this pins the month's state after it.)</para>
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task Correction_WithTheMappingDeleted_IsRefused_AndTheOriginalStillReplays()
    {
        var p = await CutPersonAsync(_w, Mar);
        Ok(await _w.ExportAsync(p, Mar), "March, recorded");
        var original = await NewestManifestAsync(_fx, p.EmployeeId);
        var before = await _w.RequireRecordAsync(p, Mar);
        await DeleteMappingAsync(_fx, NormalHours, "OK24", new DateOnly(2026, 3, 23));

        var refused = await _w.RecalculateAsync(p, Mar);

        Assert.True(refused.Status == HttpStatusCode.UnprocessableEntity, $"expected 422, got {(int)refused.Status}: {refused.Json}");
        using (var doc = JsonDocument.Parse(refused.Json))
            Assert.Equal("payroll-wage-type-unmapped", doc.RootElement.GetProperty("kind").GetString());
        Assert.Equal(before.CurrentLinesJson, (await _w.RequireRecordAsync(p, Mar)).CurrentLinesJson);
        var replay = await ReplayRealAsync(_fx, original);
        Assert.Equal(
            new (DateOnly, string, string, decimal)[] { (Mar, NormalHours, Old, 125.80m), (Mar25, NormalHours, Old, 37.00m) },
            Summary(replay.ExportLines));
    }

    /// <summary>
    /// <b>GUARD (AC-38, a finished month).</b> March recorded, the code changed on 1 April (after the month): a correction moves
    /// nothing.
    /// <para><b>Red conditions (mutation).</b> "Look the code up as of today": both segments find <c>SLS_0199</c> and correction
    /// lines appear (<c>Assert.Empty</c> fails).</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task Correction_OfAFinishedMonth_AfterALaterChange_MovesNothing()
    {
        var p = await CutPersonAsync(_w, Mar);
        Ok(await _w.ExportAsync(p, Mar), "March, recorded");
        await DeleteMappingAsync(_fx, NormalHours, "OK24", new DateOnly(2026, 4, 1));
        await InsertMappingAsync(_fx, NormalHours, "OK24", New, new DateOnly(2026, 4, 1));

        var correction = OkCorrection(await _w.RecalculateAsync(p, Mar), "March, corrected");

        Assert.Empty(correction.CorrectionLines);
    }

    // ─── AC-36: the payout line before the flex ledger ─────────────────────────────────────────────────────────

    /// <summary>
    /// <b>GUARD (AC-36, C4 "left out before the check").</b> April is paid before the employee's ledger start (June), so flex is
    /// not tracked and the engine's 2 h <c>FLEX_PAYOUT</c> line is dropped. With no <c>FLEX_PAYOUT</c> mapping at all, the month
    /// is recorded and its replay gives the same lines, with no payout line.
    /// <para><b>Red conditions (mutation).</b> "Drop the exception from the replay" (the replay looks for a stored code for the
    /// dropped payout line): it is refused <c>replay-wage-type-code-missing</c>, so the replay throws.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task PayoutLineBeforeTheLedger_WithoutAPayoutMapping_ReplaysTheSameLines()
    {
        var employeeId = $"EMP-S152-PAYOUT-{Guid.NewGuid():N}";
        var apr = new DateOnly(2026, 4, 1);
        await _fx.SeedEmployeeAsync(employeeId);
        await _fx.SeedLedgerRecordAsync(employeeId, Jun, closing: 1m);
        await _fx.SeedApprovedMonthAsync(employeeId, Mar);
        await _fx.SeedApprovedMonthAsync(employeeId, apr);
        await _fx.SeedWeekdayHoursAsync(employeeId, apr, new DateOnly(2026, 4, 30));
        _fx.Engine.Configure(employeeId, apr, closing: 5m, payoutHours: 2m, aboveCapAction: "PAY_1_1");
        await ExecAsync(_fx, "DELETE FROM wage_type_mappings WHERE time_type = 'FLEX_PAYOUT' AND agreement_code = 'HK'");

        var exported = await _fx.CalculateAndExportMonthAsync(employeeId, apr);
        Assert.True(exported.Status == HttpStatusCode.OK, $"export: {exported.Json}");
        var record = await _fx.RequireRecordAsync(employeeId, apr);
        Assert.NotEmpty(record.CurrentLines);

        var replay = await ReplayStubAsync(_fx, await NewestManifestAsync(_fx, employeeId));

        Assert.True(replay.Success, replay.ErrorMessage);
        Assert.Contains(replay.RuleResults.SelectMany(r => r.LineItems), l => l.TimeType == "FLEX_PAYOUT"); // the engine did pay out
        Assert.DoesNotContain(replay.ExportLines, l => l.SourceTimeType == "FLEX_PAYOUT");
        Assert.Equal(Summary(record.CurrentLines), Summary(replay.ExportLines));
    }

    // ─── AC-40: the mapping changes while a calculation runs ───────────────────────────────────────────────────

    /// <summary>
    /// <b>RED (AC-40).</b> A month with two worked days (two <c>NORMAL_HOURS</c> lines in one segment). The calculation is held at
    /// its first mapping read, the code is then changed after that read, and both lines must still carry one code: the one the first
    /// read found (<c>SLS_0110</c>), because a segment and time type are looked up once.
    /// <para><b>Red conditions.</b> Today each line is looked up on its own, so the second read sees <c>SLS_0777</c>: the exported
    /// codes are <c>SLS_0110</c> and <c>SLS_0777</c>, not one (<c>Assert.Equal() Failure: Collections differ</c>).</para>
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task MappingChangedDuringACalculation_OneSegmentHasOneCode()
    {
        var (person, _) = await MappingRace.RunAsync(_fx, _w);

        var record = await _w.RequireRecordAsync(person, Jun);

        Assert.Equal(new[] { 7.4m, 7.4m }, record.CurrentLines.Select(l => l.Hours).ToArray());
        Assert.Equal(new[] { Old, Old }, record.CurrentLines.Select(l => l.WageType).ToArray());
    }

    // ─── helpers ───────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>The June changes: <paramref name="unfinished"/> = on 23 June (before the segment from the 25th), else on 1 July.</summary>
    private async Task ChangeAsync(string change, bool unfinished)
    {
        var day = unfinished ? new DateOnly(2026, 6, 23) : new DateOnly(2026, 7, 1);
        switch (change)
        {
            case "delete":
                await DeleteMappingAsync(_fx, NormalHours, "OK26", day);
                break;
            case "edit":
                await DeleteMappingAsync(_fx, NormalHours, "OK26", day);
                await InsertMappingAsync(_fx, NormalHours, "OK26", New, day);
                break;
            case "refill":
                await DeleteMappingAsync(_fx, NormalHours, "OK26", day.AddDays(-3));
                await InsertMappingAsync(_fx, NormalHours, "OK26", New, day);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(change), change, null);
        }
    }
}
