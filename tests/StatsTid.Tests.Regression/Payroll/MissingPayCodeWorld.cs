using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S152 TASK-15220-T - set-up shared by the missing-pay-code facts (PLAN-s152 C4 "Refused month"; REF AC-15, 16, 18).
/// Each test gets its OWN container and hosts: the facts remove rows from <c>wage_type_mappings</c>, a table every
/// month reads, so two tests must not share it.
/// </summary>
internal sealed class MissingPayCodeWorld : IAsyncDisposable
{
    internal const string Ok26 = "OK26";

    private readonly FlexLedgerHostFixture _fx;
    private readonly SkemaPayrollScenario _s;

    private MissingPayCodeWorld(FlexLedgerHostFixture fx, SkemaPayrollScenario s)
    {
        _fx = fx;
        _s = s;
    }

    internal static async Task<MissingPayCodeWorld> CreateAsync()
    {
        var fx = new FlexLedgerHostFixture();
        await fx.InitializeAsync();
        return new MissingPayCodeWorld(fx, SkemaPayrollScenario.Create(fx));
    }

    public async ValueTask DisposeAsync()
    {
        await _s.DisposeAsync();
        await _fx.DisposeAsync();
    }

    internal FlexLedgerHostFixture Fixture => _fx;
    internal SkemaPayrollScenario Skema => _s;

    // -- people and hours --

    /// <summary>A new full-time employee; <paramref name="position"/> and the employment start are optional.</summary>
    internal async Task<string> NewEmployeeAsync(string agreement, string? position = null, DateOnly? hired = null)
    {
        var employeeId = "EMP-S152-" + Guid.NewGuid().ToString("N")[..10];
        await using (var conn = _fx.Db.Create())
        {
            await conn.OpenAsync();
            await RegressionSeed.SeedEmployeeAsync(
                conn, employeeId, SkemaPayrollScenario.OrgId, agreement, Ok26, partTimeFraction: 1.0m, position: position);
        }
        if (hired is not null)
            await _fx.SetEmploymentWindowAsync(employeeId, hired, null);
        return employeeId;
    }

    /// <summary>7,40 h on every June 2026 weekday from <paramref name="from"/>, except <paramref name="skip"/>.</summary>
    internal async Task SeedJuneHoursAsync(string employeeId, string agreement, DateOnly? from = null, params DateOnly[] skip)
    {
        for (var d = from ?? SkemaPayrollScenario.June; d <= SkemaPayrollScenario.JuneEnd; d = d.AddDays(1))
        {
            if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || skip.Contains(d))
                continue;
            await _s.SeedHoursAsync(employeeId, agreement, d, SkemaPayrollScenario.DayNorm);
        }
    }

    internal async Task SaveAbsenceAsync(string employeeId, string agreement, params (DateOnly Date, string Type, decimal Hours)[] absences)
    {
        var save = await _s.SaveAbsencesAsync(employeeId, agreement, absences);
        Assert.True(save.Status == HttpStatusCode.OK, $"set-up: the Skema save expected 200, got {(int)save.Status}: {save.Json}");
    }

    // -- the pay-code table (SQL) --

    internal Task CloseGeneralCodeAsync(string timeType, string agreement, DateOnly firstDayWithout) =>
        ExecuteOneAsync(
            """
            UPDATE wage_type_mappings SET effective_to = @d
            WHERE time_type = @t AND ok_version = 'OK26' AND agreement_code = @a AND position = '' AND effective_to IS NULL
            """, ("d", firstDayWithout), ("t", timeType), ("a", agreement));

    internal Task ReopenGeneralCodeAsync(string timeType, string agreement) =>
        ExecuteOneAsync(
            """
            UPDATE wage_type_mappings SET effective_to = NULL
            WHERE time_type = @t AND ok_version = 'OK26' AND agreement_code = @a AND position = ''
            """, ("t", timeType), ("a", agreement));

    internal Task DeleteGeneralCodeAsync(string timeType, string agreement) =>
        ExecuteOneAsync(
            """
            DELETE FROM wage_type_mappings
            WHERE time_type = @t AND ok_version = 'OK26' AND agreement_code = @a AND position = ''
            """, ("t", timeType), ("a", agreement));

    internal Task AddCodeAsync(string timeType, string wageType, string agreement, string position, DateOnly from) =>
        ExecuteOneAsync(
            """
            INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, position, effective_from)
            VALUES (@t, @w, 'OK26', @a, @p, @d)
            """, ("t", timeType), ("w", wageType), ("a", agreement), ("p", position), ("d", from));

    private async Task ExecuteOneAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = _fx.Db.Create();
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): every caller above passes a literal; the values travel as parameters.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync()); // the row the fact means to change exists
    }

    // -- reading what a calculation writes --

    /// <summary>
    /// Everything a payroll calculation or correction could record about one person, as counts plus the export
    /// record's full row. A refusal must leave it byte-equal. <c>messages</c> counts the person's rows in
    /// <c>payroll_deliveries</c>, <c>corrections</c> in
    /// <c>payroll_corrections</c>.
    /// </summary>
    internal async Task<string> RecordedAsync(string employeeId)
    {
        await using var conn = _fx.Db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT concat_ws(' | ',
                'export_records=' || (SELECT count(*) FROM payroll_export_records WHERE employee_id = @e),
                'export_row=' || coalesce((SELECT string_agg(to_jsonb(r)::text, ';') FROM payroll_export_records r WHERE r.employee_id = @e), ''),
                'manifests=' || (SELECT count(*) FROM segment_manifests WHERE employee_id = @e),
                'events=' || (SELECT count(*) FROM outbox_events WHERE stream_id LIKE '%' || @e || '%' OR event_payload::text LIKE '%' || @e || '%'),
                'audit_rows=' || (SELECT count(*) FROM audit_projection WHERE coalesce(target_resource_id, '') LIKE '%' || @e || '%' OR details::text LIKE '%' || @e || '%'),
                'messages=' || (SELECT count(*) FROM payroll_deliveries WHERE employee_id = @e),
                'corrections=' || (SELECT count(*) FROM payroll_corrections WHERE employee_id = @e))
            """, conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    // -- the month's approval row --

    /// <summary>
    /// The leader reopens the approved June month through the Backend route and returns the status code. The version
    /// header (PLAN C1) is sent when the column exists, so the same fact runs before and after that column does.
    /// </summary>
    internal async Task<(HttpStatusCode Status, string Json)> ReopenJuneAsync(string employeeId)
    {
        Guid periodId;
        long? version = null;
        await using (var conn = _fx.Db.Create())
        {
            await conn.OpenAsync();
            await using var find = new NpgsqlCommand(
                "SELECT period_id FROM approval_periods WHERE employee_id = @e", conn);
            find.Parameters.AddWithValue("e", employeeId);
            periodId = (Guid)(await find.ExecuteScalarAsync())!;

            await using var column = new NpgsqlCommand(
                "SELECT count(*) FROM information_schema.columns WHERE table_name = 'approval_periods' AND column_name = 'version'", conn);
            if ((long)(await column.ExecuteScalarAsync())! > 0)
            {
                await using var read = new NpgsqlCommand("SELECT version FROM approval_periods WHERE period_id = @p", conn);
                read.Parameters.AddWithValue("p", periodId);
                version = Convert.ToInt64(await read.ExecuteScalarAsync());
            }
        }

        await using var backend = new StatsTidWebApplicationFactory(_fx.ConnectionString);
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/approval/{periodId}/reopen")
        {
            Content = JsonContent.Create(new { reason = "S152 reopen after a refused export" }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", FlexLedgerHostFixture.MintGlobalAdminToken());
        if (version is not null)
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        var response = await backend.CreateClient().SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    // -- the C4 refusal body --

    internal sealed record Line(
        string TimeType, string AgreementCode, string OkVersion, string Position, string? UncoveredFrom, string? UncoveredTo);

    /// <summary>
    /// The whole contract of the refusal (PLAN C4): 422, <c>success:false</c>, the kind, the unmapped lines in exactly
    /// this order with exactly these six members, no employee id and no date anywhere in the body except the gap bounds.
    /// </summary>
    internal static void AssertRefused((HttpStatusCode Status, string Json) response, string employeeId, params Line[] expected)
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.Status);
        using var doc = JsonDocument.Parse(response.Json);
        var root = doc.RootElement;
        Assert.False(root.GetProperty("success").GetBoolean());
        Assert.Equal("payroll-wage-type-unmapped", root.GetProperty("kind").GetString());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("error").GetString()));

        var lines = root.GetProperty("unmappedLines").EnumerateArray().ToList();
        foreach (var line in lines)
            Assert.Equal(
                new[] { "agreementCode", "okVersion", "position", "timeType", "uncoveredFrom", "uncoveredTo" },
                line.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray());

        Assert.Equal(
            expected,
            lines.Select(l => new Line(
                l.GetProperty("timeType").GetString()!,
                l.GetProperty("agreementCode").GetString()!,
                l.GetProperty("okVersion").GetString()!,
                l.GetProperty("position").GetString()!,
                l.GetProperty("uncoveredFrom").GetString(),
                l.GetProperty("uncoveredTo").GetString())).ToArray());

        Assert.DoesNotContain(employeeId, response.Json);
        var bounds = expected.SelectMany(l => new[] { l.UncoveredFrom, l.UncoveredTo })
            .Where(d => d is not null).Select(d => d!).Distinct().OrderBy(d => d, StringComparer.Ordinal);
        var datesInBody = Regex.Matches(response.Json, @"\d{4}-\d{2}-\d{2}")
            .Select(m => m.Value).Distinct().OrderBy(d => d, StringComparer.Ordinal);
        Assert.Equal(bounds, datesInBody);
    }
}
