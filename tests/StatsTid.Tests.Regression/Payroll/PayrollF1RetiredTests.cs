using System.Globalization;
using System.Net;
using System.Text.Json;
using Npgsql;
using StatsTid.Integrations.Payroll.Services;
using static StatsTid.Tests.Regression.Payroll.FlexLedgerHostFixture;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S150 / TASK-15070-T (AC-3.4; r3.1 REF:323; W3-10) — payroll no longer settles by the week, and what still keeps months in
/// order is the flex ledger alone. These facts run through the real Payroll host with the real in-process Rule Engine.
///
/// <para>
/// <b>In plain language.</b> Payroll used to settle overtime one Monday-to-Sunday week at a time, so a month that opened in the
/// middle of a week (October 2026 opens on a Thursday) also paid the previous month's last days, and it refused to calculate
/// until the previous month was APPROVED (409 <c>payroll-prior-month-not-approved</c>). That rule retired with the weekly model.
/// A month is now calculated on its own days. Two things remain true and are pinned here:
/// <list type="number">
/// <item><b>A month that opens mid-week calculates even though the previous month is not approved</b> (an employee-approved
/// month is not enough for the old rule, the case HRP-024 calls R16), and it opens on the previous month's recorded closing.</item>
/// <item><b>The flex ledger still keeps months in order:</b> once a person's ledger has started, an employed month that was never
/// recorded cannot be skipped over (409 <c>payroll-prior-month-not-recorded</c>, naming that month). A person's very first ledger
/// month needs no earlier record, so the refusal is pinned after a ledger start (W3-10).</item>
/// </list>
/// </para>
///
/// <para>
/// <b>Where the expected values come from.</b> Written from the spec (AC-3.4; r3.1 REF:323; ADR-043 D1 and D6), never from a run:
/// October 2026 has 22 weekdays and no public holiday, so with 7.40 h on each its norm is 22 x 7.40 = <b>162.80</b> and the
/// worked hours are 162.80, so the flex delta is 0.00; September's recorded closing +2.00 is October's opening (R-14 case 4a,
/// CHAINED), so October closes at +2.00; the month's membership stretches are the month's days plus the day after,
/// <c>2026-10-01..2026-11-01 ON</c> (R-D17). Dates, each weekday checked in <see cref="AssertCalendarPremises"/>: Thursday 1 October 2026 (its first
/// Monday-Sunday week began Monday 28 September), Tuesday 1 September, Saturday 1 August.
/// </para>
///
/// <para>
/// <b>Kind F, Docker, CI-pending.</b> Both facts fail on <c>0bd46dfa</c> because the approval check ran first and answered 409
/// <c>payroll-prior-month-not-approved</c> naming September (observed on a local PostgreSQL 16 cluster; see each fact).
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class PayrollF1RetiredTests : IClassFixture<FlexLedgerHostFixture>
{
    private static readonly DateOnly Aug = new(2026, 8, 1);
    private static readonly DateOnly Sep = new(2026, 9, 1);
    private static readonly DateOnly Oct = new(2026, 10, 1);
    private static readonly DateOnly Oct31 = new(2026, 10, 31);

    private readonly FlexLedgerHostFixture _fx;

    public PayrollF1RetiredTests(FlexLedgerHostFixture fixture) => _fx = fixture;

    private static void AssertCalendarPremises()
    {
        Assert.Equal(DayOfWeek.Thursday, Oct.DayOfWeek); // October 2026 opens mid-week (its first Monday-Sunday week began Monday 28 September)
        Assert.Equal(DayOfWeek.Tuesday, Sep.DayOfWeek);
        Assert.Equal(DayOfWeek.Saturday, Aug.DayOfWeek);
    }

    /// <summary>
    /// <b>1a (kind F).</b> An HK employee employed throughout August to October 2026. September is recorded by SQL as a whole ledger
    /// record (provenance <c>LEDGER_START</c>, closing <b>+2.00</b>, stretches <c>2026-09-01..2026-10-01 ON</c>) and its approval
    /// period is <c>EMPLOYEE_APPROVED</c>, not <c>APPROVED</c>. October is approved with 7.40 h on each of its 22 weekdays.
    /// <c>POST /api/payroll/calculate-and-export</c> for October answers <b>200</b> and records October: opening <b>+2.00</b>
    /// <c>CHAINED</c>, norm 162.80 against 162.80 worked (delta 0.00), closing <b>+2.00</b>, stretches
    /// <c>2026-10-01..2026-11-01 ON</c>. The stored proof holds <b>no piece before 1 October</b>: one piece, 1-31 October.
    ///
    /// <para>
    /// <b>Red conditions.</b> On <c>0bd46dfa</c> the month's first week reached September, so the approval check answered 409
    /// <c>payroll-prior-month-not-approved</c> naming September and the status assertion fails; the 200 here also shows the
    /// refusal is not <c>payroll-prior-month-stale</c> (September's record is whole and current). A payroll that again read the
    /// week 28 September - 4 October as context would freeze a piece before 1 October and fail the last assertion (argued, not run).
    /// A month opening mid-week refused again fails the status assertion (observed under task-local mutation <c>15070-T/L-2</c>).
    /// </para>
    /// </summary>
    [Fact]
    public async Task CalculateAndExport_MonthOpeningMidWeek_PreviousMonthEmployeeApprovedOnly_Calculates()
    {
        AssertCalendarPremises();
        const string employeeId = "EMP-S150-15070T-A";
        await _fx.SeedEmployeeAsync(employeeId);
        await _fx.SeedLedgerRecordAsync(employeeId, Sep, closing: 2.00m);
        await SeedEmployeeApprovedMonthAsync(employeeId, Sep);
        await _fx.SeedApprovedMonthAsync(employeeId, Oct);
        await _fx.SeedWeekdayHoursAsync(employeeId, Oct, Oct31, 7.40m);

        var (status, json) = await _fx.CalculateAndExportMonthAsync(employeeId, Oct, realEngine: true);

        Assert.True(status == HttpStatusCode.OK, $"expected 200, got {(int)status}: {json}");
        var result = ReadResult(json);
        var norm = Assert.Single(result.RuleResults, r => r.RuleId == "NORM_CHECK_37H");
        var record = await _fx.RequireRecordAsync(employeeId, Oct);
        var pieces = await ReadFrozenPiecesAsync(employeeId, Oct);

        Assert.Multiple(
            () => Assert.Equal<(decimal?, decimal?, string?)>((2.00m, 2.00m, "CHAINED"), (record.Opening, record.Closing, record.Provenance)),
            () => Assert.Equal<(decimal?, decimal?, string?)>(
                (2.00m, 2.00m, "CHAINED"), (result.OpeningFlexBalance, result.ClosingFlexBalance, result.FlexProvenance)),
            () => Assert.Equal(162.80m, norm.NormHoursTotal),
            () => Assert.Equal(162.80m, norm.ActualHoursTotal),
            () => Assert.Equal(0.00m, norm.Deviation),
            () => Assert.Equal("2026-10-01..2026-11-01 ON", result.FlexMembershipStretches),
            () => Assert.Equal(new[] { (Oct, Oct31) }, pieces));
    }

    /// <summary>
    /// <b>1b (kind F; W3-10).</b> The same employee, but the ledger starts in August 2026 (August is recorded as the ledger start,
    /// closing 0) and September is employed, never recorded and not approved. October is approved with hours. <c>calculate-and-export</c>
    /// for October answers <b>409 <c>payroll-prior-month-not-recorded</c> naming <c>2026-09</c></b> with the "export it first"
    /// sentence, and nothing is written: only August's record exists, no manifest, no export event.
    ///
    /// <para>
    /// <b>Red conditions.</b> On <c>0bd46dfa</c> the approval check ran first and answered <c>payroll-prior-month-not-approved</c>
    /// (naming September), so the kind assertion fails. (Without the August record the person would have no ledger at all and
    /// October would start it at 0: the refusal exists only after a ledger start, R-14 case 4b.)
    /// </para>
    /// </summary>
    [Fact]
    public async Task CalculateAndExport_PreviousMonthEmployedButNeverRecorded_StillRefused_NotRecorded()
    {
        AssertCalendarPremises();
        const string employeeId = "EMP-S150-15070T-B";
        await _fx.SeedEmployeeAsync(employeeId);
        await _fx.SeedLedgerRecordAsync(employeeId, Aug, closing: 0m);
        // September: employed, deliberately NO record and NO approval.
        await _fx.SeedApprovedMonthAsync(employeeId, Oct);
        await _fx.SeedWeekdayHoursAsync(employeeId, Oct, Oct31, 7.40m);

        var (status, json) = await _fx.CalculateAndExportMonthAsync(employeeId, Oct, realEngine: true);

        Assert.True(status == HttpStatusCode.Conflict, $"expected 409, got {(int)status}: {json}");
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal("payroll-prior-month-not-recorded", Str(root, "kind"));
        Assert.Equal("2026-09", Str(root, "month"));
        Assert.False(root.GetProperty("success").GetBoolean());
        var error = Str(root, "error")!;
        Assert.Contains("Export that month first", error);
        Assert.DoesNotContain(employeeId, error);

        Assert.Equal(1, await _fx.CountRecordsAsync(employeeId)); // August's ledger start only
        Assert.Equal(0, await _fx.CountManifestsAsync(employeeId));
        Assert.Equal(0, await _fx.CountExportEventsAsync(employeeId));
    }

    // ─── seeding and reads this class owns ─────────────────────────────────

    /// <summary>A MONTHLY approval period for the whole month in status <c>EMPLOYEE_APPROVED</c>: the employee has signed, the manager has not.</summary>
    private async Task SeedEmployeeApprovedMonthAsync(string employeeId, DateOnly month)
    {
        await using var conn = _fx.Db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO approval_periods (
                period_id, employee_id, org_id, period_start, period_end, period_type, status,
                submitted_at, submitted_by, agreement_code, ok_version)
            VALUES (
                gen_random_uuid(), @emp, @org, @start, @end, 'MONTHLY', 'EMPLOYEE_APPROVED',
                NOW(), @emp, @agreement, @ok)
            """, conn);
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("org", OrgId);
        cmd.Parameters.AddWithValue("start", MonthStart(month));
        cmd.Parameters.AddWithValue("end", MonthEnd(month));
        cmd.Parameters.AddWithValue("agreement", Agreement);
        cmd.Parameters.AddWithValue("ok", Ok);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }

    /// <summary>The frozen pieces (<c>plan_inputs_jsonb.pieces</c>) of the month's one manifest, as (from, to).</summary>
    private async Task<IReadOnlyList<(DateOnly From, DateOnly To)>> ReadFrozenPiecesAsync(string employeeId, DateOnly month)
    {
        await using var conn = _fx.Db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT plan_inputs_jsonb::text FROM segment_manifests WHERE employee_id = @e AND period_start = @s", conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("s", MonthStart(month));
        var json = await cmd.ExecuteScalarAsync() as string;
        Assert.NotNull(json);
        using var doc = JsonDocument.Parse(json!);
        return doc.RootElement.GetProperty("pieces").EnumerateArray()
            .Select(p => (
                DateOnly.Parse(p.GetProperty("from").GetString()!, CultureInfo.InvariantCulture),
                DateOnly.Parse(p.GetProperty("to").GetString()!, CultureInfo.InvariantCulture)))
            .ToList();
    }
}
