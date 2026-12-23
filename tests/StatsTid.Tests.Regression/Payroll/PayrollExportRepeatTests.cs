using System.Net;
using System.Text.Json;
using Npgsql;
using static StatsTid.Tests.Regression.Payroll.FlexLedgerHostFixture;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S153 / TASK-15310-T (P-4; QUAL-258) — what a repeated export of an already exported month answers. A person whose answer
/// was lost repeats the export; an unchanged month gives the original export id, a changed month is refused.
/// <para>
/// Each calculation stamps its lines with a new calculation id, so "unchanged" means the same lines on every field except
/// that id, each as many times, compared with the record's CURRENT lines (after any correction), then the same flex.
/// </para>
/// <para>Docker-gated: CI-pending. Harness: <see cref="FlexLedgerHostFixture"/> (real Payroll host, stub engine). June 2026
/// opens on a Monday, so no earlier approval is needed. Each fact seeds its own employee.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class PayrollExportRepeatTests : IClassFixture<FlexLedgerHostFixture>
{
    private static readonly DateOnly Jun = new(2026, 6, 1);
    private static readonly DateOnly Jun30 = new(2026, 6, 30);
    private static readonly DateOnly DayA = new(2026, 6, 2); // a Tuesday
    private static readonly DateOnly DayB = new(2026, 6, 3); // a Wednesday

    private readonly FlexLedgerHostFixture _fx;

    public PayrollExportRepeatTests(FlexLedgerHostFixture fixture) => _fx = fixture;

    /// <summary>
    /// The same request again answers 200 with the original export id; the record is unchanged and there is still one record
    /// and one export event.
    /// <para><b>Red conditions.</b> Today the second export answers 409 (the calculation id is part of the content hash): the
    /// second status assertion fails "expected 200, got 409".</para>
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task UnchangedRepeat_Answers200_SameExportId_OneRecordOneEvent()
    {
        var (employeeId, first) = await SeedExportedJuneAsync("REPEAT");
        var before = await _fx.RequireRecordAsync(employeeId, Jun);

        var second = await _fx.CalculateAndExportMonthAsync(employeeId, Jun);

        AssertStatus(HttpStatusCode.OK, second);
        Assert.Equal(before, await _fx.RequireRecordAsync(employeeId, Jun));
        Assert.Equal(1, await _fx.CountRecordsAsync(employeeId));
        Assert.Equal(1, await _fx.CountExportEventsAsync(employeeId));
        Assert.Equal(before.ExportId.ToString(), ExportIdOf(second.Json));
        Assert.Equal(before.ExportId.ToString(), ExportIdOf(first.Json));
    }

    /// <summary>
    /// After a correction has moved the record's current lines, repeating the export of the corrected month is unchanged: 200
    /// with the original export id, the record untouched, one export event.
    /// <para><b>Red conditions.</b> Today the repeat answers 409 (the hash is compared with the first export's, and every
    /// calculation has a new id): "expected 200, got 409".</para>
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task UnchangedRepeatAfterACorrection_Answers200_SameExportId()
    {
        var (employeeId, _) = await SeedExportedJuneAsync("AFTERCORR");
        await CorrectWithTwoMoreHoursAsync(employeeId);
        var corrected = await _fx.RequireRecordAsync(employeeId, Jun);

        var repeat = await _fx.CalculateAndExportMonthAsync(employeeId, Jun);

        AssertStatus(HttpStatusCode.OK, repeat);
        Assert.Equal(corrected, await _fx.RequireRecordAsync(employeeId, Jun));
        Assert.Equal(1, await _fx.CountExportEventsAsync(employeeId));
        Assert.Equal(corrected.ExportId.ToString(), ExportIdOf(repeat.Json));
    }

    /// <summary>
    /// The comparison is with the CURRENT lines: once corrected, going back to the hours of the first export is a change and
    /// is refused.
    /// <para><b>Red conditions (GUARD; holds today).</b> Mutation: compare with <c>original_lines</c> instead of
    /// <c>current_effective_lines</c>; the repeat answers 200.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GUARD")]
    public async Task RepeatWithTheFirstHoursAfterACorrection_Answers409()
    {
        var (employeeId, _) = await SeedExportedJuneAsync("BACKAGAIN");
        await CorrectWithTwoMoreHoursAsync(employeeId);
        var corrected = await _fx.RequireRecordAsync(employeeId, Jun);
        await ExecuteAsync(
            "DELETE FROM time_entries_projection WHERE employee_id = @e AND date = @d AND hours = 2.0",
            ("e", employeeId), ("d", DayA));

        var repeat = await _fx.CalculateAndExportMonthAsync(employeeId, Jun);

        AssertConflict(repeat, "with different content");
        Assert.Equal(corrected, await _fx.RequireRecordAsync(employeeId, Jun));
        Assert.Equal(1, await _fx.CountExportEventsAsync(employeeId));
    }

    /// <summary>
    /// Changed lines with the same month total (two hours and more move from one day to another, flex unchanged) are refused.
    /// <para><b>Red conditions (GUARD; holds today).</b> Mutations: skip the line comparison, or compare the month's sum of
    /// hours instead of the lines: the repeat answers 200.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GUARD")]
    public async Task ChangedLines_SameTotal_Answers409_RecordUnchanged()
    {
        var (employeeId, _) = await SeedExportedJuneAsync("LINES");
        var before = await _fx.RequireRecordAsync(employeeId, Jun);
        await ExecuteAsync(
            "UPDATE time_entries_projection SET hours = 5.0 WHERE employee_id = @e AND date = @d", ("e", employeeId), ("d", DayA));
        await ExecuteAsync(
            "UPDATE time_entries_projection SET hours = 9.8 WHERE employee_id = @e AND date = @d", ("e", employeeId), ("d", DayB));

        var repeat = await _fx.CalculateAndExportMonthAsync(employeeId, Jun);

        AssertConflict(repeat, "with different content");
        Assert.Equal(before, await _fx.RequireRecordAsync(employeeId, Jun));
        Assert.Equal(1, await _fx.CountExportEventsAsync(employeeId));
    }

    /// <summary>
    /// Same lines, different closing flex balance (the stub engine closes June at 3 instead of 0): refused.
    /// <para><b>Red conditions (GUARD; holds today).</b> Mutation: skip the flex comparison: the repeat answers 200.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GUARD")]
    public async Task ChangedFlex_SameLines_Answers409_RecordUnchanged()
    {
        var (employeeId, _) = await SeedExportedJuneAsync("FLEX");
        var before = await _fx.RequireRecordAsync(employeeId, Jun);
        _fx.Engine.Configure(employeeId, Jun, closing: 3m);

        var repeat = await _fx.CalculateAndExportMonthAsync(employeeId, Jun);

        AssertConflict(repeat, "same lines but a different flex");
        Assert.Equal(before, await _fx.RequireRecordAsync(employeeId, Jun));
        Assert.Equal(1, await _fx.CountExportEventsAsync(employeeId));
    }

    // ─── helpers ──────────────────────────────────────────────────────────

    /// <summary>A new employee whose June, with 7.4 h on every weekday, is approved and exported (200, with lines).</summary>
    private async Task<(string EmployeeId, (HttpStatusCode Status, string Json) First)> SeedExportedJuneAsync(string tag)
    {
        var employeeId = $"EMP-S153-REP-{tag}";
        await _fx.SeedEmployeeAsync(employeeId);
        await _fx.SeedApprovedMonthAsync(employeeId, Jun);
        await _fx.SeedWeekdayHoursAsync(employeeId, Jun, Jun30);
        var first = await _fx.CalculateAndExportMonthAsync(employeeId, Jun);
        AssertStatus(HttpStatusCode.OK, first);
        Assert.NotEmpty((await _fx.RequireRecordAsync(employeeId, Jun)).CurrentLines); // non-vacuity: the month has lines
        return (employeeId, first);
    }

    /// <summary>Two more hours on 2 June, then the correction of June: the record's current lines move away from the first
    /// export's.</summary>
    private async Task CorrectWithTwoMoreHoursAsync(string employeeId)
    {
        await _fx.SeedWeekdayHoursAsync(employeeId, DayA, DayA, hours: 2.0m);
        AssertStatus(HttpStatusCode.OK, await _fx.RecalculateMonthAsync(employeeId, Jun));
        var record = await _fx.RequireRecordAsync(employeeId, Jun);
        Assert.NotEqual(record.OriginalLinesJson, record.CurrentLinesJson); // non-vacuity: the correction changed the lines
    }

    private async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = _fx.Db.Create();
        await conn.OpenAsync();
#pragma warning disable CA2100 // every sql here is a literal of this class; values flow through parameters.
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }

    private static string? ExportIdOf(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return Str(doc.RootElement, "exportId");
    }

    private static void AssertStatus(HttpStatusCode expected, (HttpStatusCode Status, string Json) response) =>
        Assert.True(response.Status == expected, $"expected {(int)expected}, got {(int)response.Status}: {response.Json}");

    /// <summary>The 409, and by its own sentence which comparison refused.</summary>
    private static void AssertConflict((HttpStatusCode Status, string Json) response, string sentence)
    {
        AssertStatus(HttpStatusCode.Conflict, response);
        using var doc = JsonDocument.Parse(response.Json);
        Assert.Equal("payroll-export-conflict", Str(doc.RootElement, "kind"));
        Assert.Contains(sentence, Str(doc.RootElement, "error"));
    }
}
