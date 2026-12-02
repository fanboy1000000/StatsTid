using System.Text.Json;
using Npgsql;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S150 / TASK-15002-T (QUAL-284) - the shared Docker fixture of the facts that prove payroll pays an absence no more
/// than its day allows: a fresh database, the REAL Payroll host with the REAL Rule Engine behind it
/// (<see cref="DatedPayrollFixture"/>), and the seeds both classes need. TASK-15006 adds its end-to-end facts to
/// <see cref="Qual284RegisterExampleTests"/> and <see cref="Qual284ZeroUseTests"/>, which derive from this class.
///
/// <para>
/// <b>Why SQL.</b> The absences are inserted as raw <c>absences_projection</c> rows and the agreement configuration as
/// a raw <c>agreement_configs</c> row. The product would refuse to save a 7.4 h absence on a 7.0 h day, so the stored
/// 7.4 h rows (what a 37-hour norm saved before the norm was lowered) can only exist by SQL; the configuration row
/// is what a publish with an applies-from date of 1 June 2026 leaves behind (the old row ARCHIVED, the new one
/// ACTIVE), written directly so the payroll-half facts depend on no administrator route. The end-to-end facts
/// (TASK-15006) instead publish the configuration through the real route and, of the two, write only the stored
/// absences by SQL (their own docstrings list the rest of their seed).
/// </para>
///
/// <para>
/// <b>Calendar.</b> June 2026 opens on Monday 1 June, has 22 weekdays (1-5, 8-12, 15-19, 22-26, 29-30) and no public
/// holiday, so the month has no context days and no previous month to approve; May is seeded as recorded and
/// approved only so the flex ledger has a closing to chain from.
/// </para>
/// </summary>
public abstract class Qual284PayrollFixture : DatedPayrollFixture
{
    protected const string OrgId = "STY01";

    protected static readonly DateOnly May01 = new(2026, 5, 1);
    protected static readonly DateOnly May31 = new(2026, 5, 31);
    protected static readonly DateOnly Jun01 = new(2026, 6, 1);
    protected static readonly DateOnly Jun30 = new(2026, 6, 30);
    protected static readonly DateOnly Jul01 = new(2026, 7, 1);

    /// <summary>
    /// The Backend host's "today" of the end-to-end facts: Monday 6 July 2026, after June (so the publish dated 1 June is a
    /// backdated one, which the route allows) and inside the holiday year 2025 (1 September 2025 to 31 August 2026), where
    /// June's vacation days are counted.
    /// </summary>
    protected static readonly DateOnly PublishClock = new(2026, 7, 6);

    private long _absenceOutboxSeq = 9_000_000;

    /// <summary>The weekdays of June 2026, in date order.</summary>
    protected static IReadOnlyList<DateOnly> JuneWeekdays() =>
        Enumerable.Range(0, 30).Select(i => Jun01.AddDays(i))
            .Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            .ToList();

    /// <summary>
    /// HK/OK26 with <paramref name="weeklyNorm"/> hours a week, in force from 1 June 2026: the seeded 37-hour row is
    /// archived and a copy of it with the new norm is inserted, ACTIVE and published, applying from 1 June 2026.
    /// </summary>
    protected async Task SeedHkWeeklyNormFromJune1Async(decimal weeklyNorm)
    {
        await ExecAsync(
            "UPDATE agreement_configs SET status = 'ARCHIVED', archived_at = NOW() " +
            "WHERE agreement_code = 'HK' AND ok_version = 'OK26' AND status = 'ACTIVE'");
        await ExecAsync(
            """
            INSERT INTO agreement_configs (
                agreement_code, ok_version, status, weekly_norm_hours, norm_period_weeks, norm_model, annual_norm_hours,
                max_flex_balance, has_overtime, has_merarbejde, overtime_threshold_50, overtime_threshold_100,
                evening_supplement_enabled, night_supplement_enabled, weekend_supplement_enabled, holiday_supplement_enabled,
                evening_start, evening_end, night_start, night_end, evening_rate, night_rate,
                weekend_saturday_rate, weekend_sunday_rate, holiday_rate, on_call_duty_enabled, on_call_duty_rate,
                call_in_work_enabled, call_in_minimum_hours, call_in_rate, travel_time_enabled, working_travel_rate,
                non_working_travel_rate, max_daily_hours, minimum_rest_hours, rest_period_derogation_allowed,
                weekly_max_hours_reference_period, voluntary_unsocial_hours_allowed, default_compensation_model,
                employee_compensation_choice, max_overtime_hours_per_period, overtime_requires_pre_approval,
                created_by, published_at, applies_from, description)
            SELECT
                agreement_code, ok_version, 'ACTIVE', @norm, norm_period_weeks, norm_model, annual_norm_hours,
                max_flex_balance, has_overtime, has_merarbejde, overtime_threshold_50, overtime_threshold_100,
                evening_supplement_enabled, night_supplement_enabled, weekend_supplement_enabled, holiday_supplement_enabled,
                evening_start, evening_end, night_start, night_end, evening_rate, night_rate,
                weekend_saturday_rate, weekend_sunday_rate, holiday_rate, on_call_duty_enabled, on_call_duty_rate,
                call_in_work_enabled, call_in_minimum_hours, call_in_rate, travel_time_enabled, working_travel_rate,
                non_working_travel_rate, max_daily_hours, minimum_rest_hours, rest_period_derogation_allowed,
                weekly_max_hours_reference_period, voluntary_unsocial_hours_allowed, default_compensation_model,
                employee_compensation_choice, max_overtime_hours_per_period, overtime_requires_pre_approval,
                'S150-TASK-15002-T', NOW(), @from, 'S150 QUAL-284 payroll fact'
            FROM agreement_configs
            WHERE agreement_code = 'HK' AND ok_version = 'OK26' AND applies_from = DATE '0001-01-01'
            """,
            ("norm", weeklyNorm), ("from", Jun01));
    }

    /// <summary>
    /// One stored absence row on one date, exactly as given (no day bound: it is raw SQL). <paramref name="feriedage"/> is the
    /// recorded use (<c>absences_projection.feriedage</c>) the product stored when it saved the row; null leaves the column unset.
    /// </summary>
    protected Task SeedStoredAbsenceAsync(
        string employeeId, DateOnly day, string absenceType, decimal hours, decimal? feriedage = null) =>
        ExecAsync(
            """
            INSERT INTO absences_projection
                (event_id, employee_id, date, absence_type, hours, feriedage, agreement_code, ok_version, occurred_at, outbox_id)
            VALUES
                (gen_random_uuid(), @emp, @date, @type, @hours, @feriedage, 'HK', @ok, NOW(), @outbox)
            """,
            ("emp", employeeId), ("date", day), ("type", absenceType), ("hours", hours),
            ("feriedage", feriedage.HasValue ? (object)feriedage.Value : DBNull.Value), ("ok", Ok26),
            ("outbox", _absenceOutboxSeq++));

    /// <summary>The employee's VACATION balance row of holiday year 2025 (HK's quota, 25 days) as the product holds it after the bookings: <paramref name="used"/> counted.</summary>
    protected Task SeedVacationBalanceAsync(string employeeId, decimal used) =>
        ExecAsync(
            """
            INSERT INTO entitlement_balances (employee_id, entitlement_type, entitlement_year, total_quota, used)
            VALUES (@emp, 'VACATION', 2025, 25, @used)
            """,
            ("emp", employeeId), ("used", used));

    /// <summary>The recorded use of the employee's current rows of <paramref name="absenceType"/>, by date.</summary>
    protected async Task<IReadOnlyList<(DateOnly Date, decimal? Use)>> StoredUseAsync(string employeeId, string absenceType)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT date, feriedage FROM absences_projection
            WHERE employee_id = @e AND absence_type = @t AND superseded_by_outbox_id IS NULL ORDER BY date
            """, conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("t", absenceType);
        var rows = new List<(DateOnly, decimal?)>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add((reader.GetFieldValue<DateOnly>(0), reader.IsDBNull(1) ? null : reader.GetDecimal(1)));
        return rows;
    }

    /// <summary>
    /// An HK full-timer in <see cref="OrgId"/> whose flex ledger closed May at <paramref name="openingBalance"/> (so June
    /// opens there, CHAINED), with May and June approved.
    /// </summary>
    protected async Task SeedHkEmployeeForJuneAsync(string employeeId, decimal openingBalance)
    {
        await SeedEmployeeAsync(employeeId, OrgId, "HK");
        await SeedHkFlexAndApprovalsForJuneAsync(employeeId, openingBalance);
    }

    /// <summary>
    /// The ledger and approvals half of <see cref="SeedHkEmployeeForJuneAsync"/>, for a fact that publishes a configuration
    /// first: the approvals are seeded AFTER the publish, as every dated payroll fact does, so no approved month is in the
    /// publish's reach.
    /// </summary>
    protected async Task SeedHkFlexAndApprovalsForJuneAsync(string employeeId, decimal openingBalance)
    {
        await FlexLedgerSeed.SeedAsync(ConnectionString, employeeId, May01, closing: openingBalance);
        await SeedApprovedMonthAsync(employeeId, OrgId, "HK", Ok26, May01, May31);
        await SeedApprovedMonthAsync(employeeId, OrgId, "HK", Ok26, Jun01, Jun30);
    }

    /// <summary>The employee's newest <paramref name="eventType"/> event payload on the outbox (this host runs no publisher).</summary>
    protected async Task<JsonDocument> LatestEventAsync(string employeeId, string eventType)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT event_payload::text FROM outbox_events
            WHERE event_type = @t AND (stream_id = @exact OR stream_id LIKE @like)
            ORDER BY outbox_id DESC LIMIT 1
            """, conn);
        cmd.Parameters.AddWithValue("t", eventType);
        cmd.Parameters.AddWithValue("exact", $"employee-{employeeId}");
        cmd.Parameters.AddWithValue("like", $"retro-correction-{employeeId}-%");
        var payload = await cmd.ExecuteScalarAsync() as string;
        Assert.True(payload is not null, $"no {eventType} event for {employeeId}");
        return JsonDocument.Parse(payload!);
    }

    /// <summary>The clip list's rows as (date, absence type, stored, credited), from a result or an event.</summary>
    protected static IReadOnlyList<(DateOnly Date, string Type, decimal Stored, decimal Credited)> Clipped(
        IReadOnlyList<ClippedAbsence>? list) =>
        (list ?? Array.Empty<ClippedAbsence>()).Select(c => (c.Date, c.AbsenceType, c.Stored, c.Credited)).ToList();

    /// <inheritdoc cref="Clipped(IReadOnlyList{ClippedAbsence}?)"/>
    protected static IReadOnlyList<(DateOnly Date, string Type, decimal Stored, decimal Credited)> Clipped(JsonElement eventPayload) =>
        !eventPayload.TryGetProperty("clippedAbsences", out var list) || list.ValueKind != JsonValueKind.Array
            ? Array.Empty<(DateOnly, string, decimal, decimal)>()
            : list.EnumerateArray().Select(c => (
                DateOnly.Parse(c.GetProperty("date").GetString()!, System.Globalization.CultureInfo.InvariantCulture),
                c.GetProperty("absenceType").GetString()!,
                c.GetProperty("stored").GetDecimal(),
                c.GetProperty("credited").GetDecimal())).ToList();
}
