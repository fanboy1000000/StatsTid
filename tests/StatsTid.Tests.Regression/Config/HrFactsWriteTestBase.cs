using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using StatsTid.Auth;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Security;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;
using static StatsTid.Tests.Regression.Organisation.TransferWriteTests;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S150 TASK-15012-T - the shared world of the HR-facts write facts (<c>HrFactsReachTests</c>, <c>HrFactsForwardDatingTests</c>,
/// <c>HrFactsVoidReplaceTests</c>): one container and one booted Backend host per class (<see cref="DepartedSelfHostFixture"/>) whose
/// clock is fixed at <b>Tuesday 30 June 2026</b> (PAT-008: the fixed host boots first, then anyone is seeded). Each fact seeds its own
/// person of STY01 (HK) and acts as Lise, a LocalHR of STY01 who is not the subject (<see cref="Lise"/>). The people, the exported
/// months and the facts rows of one fact are its own, so facts never read each other's rows.
///
/// <para>
/// Exported months are seeded by SQL (<c>payroll_export_records</c>, the shape of <c>CustomaryDayWriteTestBase.SeedExportAsync</c>),
/// and always AFTER the set-up writes of a fact, so a set-up write lands no worklist row of its own and the facts count exactly the
/// triggers of the write under test. Docker-gated: every fact built on this class is <b>CI-pending</b>, never locally green.
/// </para>
/// </summary>
public abstract class HrFactsWriteTestBase : IAsyncLifetime
{
    /// <summary>The class clock: Tuesday 30 June 2026.</summary>
    internal static readonly DateOnly Clock = new(2026, 6, 30);

    internal const string Lise = "HR_S150_FACTS";

    /// <summary>The trigger kind an HR-facts write lands on HR's worklist (a literal, never the production constant).</summary>
    internal const string TriggerKind = "HR_FACTS_CHANGE";

    private readonly DepartedSelfHostFixture _fx;
    private WebApplicationFactory<Program> _host = null!;

    protected HrFactsWriteTestBase(DepartedSelfHostFixture fx) => _fx = fx;

    protected string Cs => _fx.ConnectionString;

    protected WebApplicationFactory<Program> Host => _host;

    public Task InitializeAsync()
    {
        _host = _fx.Factory.WithFixedToday(Clock);
        _ = _host.CreateClient(); // boot before any fact seeds (PAT-008)
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        _host?.Dispose();
        return Task.CompletedTask;
    }

    // ─── people, clients ───

    protected Task<string> SeedHkPersonAsync() => SeedPersonAsync(Cs, "STY01", "HK");

    protected HttpClient LiseClient() => LocalHrClient(_host, Lise, "STY01");

    /// <summary>A token with the given primary role and exactly these scopes (home organisation = the first scope's).</summary>
    protected HttpClient ClientWith(string actor, string role, params RoleScope[] scopes)
    {
        var client = _host.CreateClient();
        var token = TokenService().GenerateToken(
            employeeId: actor, name: actor, role: role, agreementCode: "HK", orgId: scopes[0].OrgId, scopes: scopes);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    // ─── requests ───

    protected static HttpRequestMessage PutRequest(string person, object body, string? ifMatch = null, bool ifNoneMatchStar = false)
        => Request(HttpMethod.Put, $"/api/admin/employees/{person}/hr-facts", body, ifMatch, ifNoneMatchStar);

    protected static HttpRequestMessage VoidRequest(string person, Guid factsId, string? ifMatch)
        => Request(HttpMethod.Post, $"/api/admin/employees/{person}/hr-facts/{factsId}/void", null, ifMatch, false);

    protected static HttpRequestMessage ReplaceRequest(string person, Guid factsId, object body, string? ifMatch)
        => Request(HttpMethod.Post, $"/api/admin/employees/{person}/hr-facts/{factsId}/replace", body, ifMatch, false);

    private static HttpRequestMessage Request(HttpMethod method, string url, object? body, string? ifMatch, bool ifNoneMatchStar)
    {
        var req = new HttpRequestMessage(method, url);
        if (body is not null)
            req.Content = JsonContent.Create(body);
        if (ifMatch is not null)
            req.Headers.TryAddWithoutValidation("If-Match", $"\"{ifMatch}\"");
        if (ifNoneMatchStar)
            req.Headers.TryAddWithoutValidation("If-None-Match", "*");
        return req;
    }

    protected static async Task<HttpResponseMessage> SendOkAsync(HttpClient client, HttpRequestMessage request, HttpStatusCode expected, string what)
    {
        var rsp = await client.SendAsync(request);
        Assert.True(rsp.StatusCode == expected, $"{what}: expected {(int)expected}, got {(int)rsp.StatusCode}: {await rsp.Content.ReadAsStringAsync()}");
        return rsp;
    }

    protected async Task<JsonElement> GetFactsAsync(HttpClient client, string person, string asOf)
    {
        using var rsp = await client.GetAsync($"/api/admin/employees/{person}/hr-facts?asOf={asOf}");
        var raw = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.OK, $"GET as of {asOf}: expected 200, got {(int)rsp.StatusCode}: {raw}");
        return JsonDocument.Parse(raw).RootElement.Clone();
    }

    // ─── set-up writes through the real routes (each asserts 200 / 204) ───

    /// <summary>The person's first row: on the flex scheme from Monday 2 March 2026 (version 1). Its id is returned.</summary>
    protected async Task<Guid> RecordOnFromMarchAsync(string person)
    {
        using var rsp = await SendOkAsync(LiseClient(),
            PutRequest(person, new { effectiveFrom = "2026-03-02", onFlexScheme = true }, ifNoneMatchStar: true), HttpStatusCode.OK, "set-up: the on row");
        return (await ReadRowsAsync(person)).Single().FactsId;
    }

    /// <summary>On the person's open row (version 1), a scheduled change off the flex scheme from Wednesday 1 July 2026 (a supersede, version 2). Returns the scheduled row's id.</summary>
    protected async Task<Guid> ScheduleOffFromJulyAsync(string person)
    {
        using var rsp = await SendOkAsync(LiseClient(),
            PutRequest(person, new { effectiveFrom = "2026-07-01", onFlexScheme = false }, ifMatch: "1"), HttpStatusCode.OK, "set-up: the scheduled off row");
        return (await ReadRowsAsync(person)).Single(r => r.From == new DateOnly(2026, 7, 1)).FactsId;
    }

    // ─── seeding ───

    /// <summary>A payroll export record for the person's month (the month counts as exported); by SQL, as <c>CustomaryDayWriteTestBase</c>.</summary>
    protected Task SeedExportAsync(string employeeId, int year, int month) =>
        ExecAsync(
            """
            INSERT INTO payroll_export_records
                (export_id, period_id, employee_id, year, month, original_lines, current_effective_lines, content_hash)
            VALUES (gen_random_uuid(), NULL, @e, @y, @m,
                    '[{"wageType":"SLS_0110","hours":7.4}]'::jsonb, '[{"wageType":"SLS_0110","hours":7.4}]'::jsonb, @hash)
            """, ("e", employeeId), ("y", year), ("m", month), ("hash", $"hash-{year}-{month}"));

    protected async Task ExecAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
#pragma warning disable CA2100 // each sql is a literal at its call site; values flow through parameters (QUAL-073).
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        await cmd.ExecuteNonQueryAsync();
    }

    // ─── reads ───

    protected sealed record FactsRow(Guid FactsId, string? Regime, bool? Flex, DateOnly From, DateOnly? To, long Version, string Status);

    protected sealed record AuditRow(Guid FactsId, string Action, long? VersionBefore, long VersionAfter, string ActorId, string? PreviousData, string? NewData);

    protected sealed record EventRow(Guid EventId, JsonElement Payload);

    protected sealed record WorklistRow(string Kind, int? Year, int? Month, IReadOnlyList<JsonElement> Triggers);

    /// <summary>All of the person's rows, voided ones too, ordered by start then version.</summary>
    protected async Task<IReadOnlyList<FactsRow>> ReadRowsAsync(string person)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT facts_id, overtime_regime, on_flex_scheme, effective_from, effective_to, version, status
            FROM employee_hr_facts WHERE employee_id = @u ORDER BY effective_from, version
            """, conn);
        cmd.Parameters.AddWithValue("u", person);
        var rows = new List<FactsRow>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new FactsRow(
                reader.GetGuid(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetBoolean(2),
                reader.GetFieldValue<DateOnly>(3),
                reader.IsDBNull(4) ? null : reader.GetFieldValue<DateOnly>(4),
                reader.GetInt64(5),
                reader.GetString(6)));
        }
        return rows;
    }

    protected async Task<IReadOnlyList<AuditRow>> ReadAuditAsync(string person)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT facts_id, action, version_before, version_after, actor_id, previous_data::text, new_data::text
            FROM employee_hr_facts_audit WHERE employee_id = @u ORDER BY audit_id
            """, conn);
        cmd.Parameters.AddWithValue("u", person);
        var rows = new List<AuditRow>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add(new AuditRow(reader.GetGuid(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetInt64(2), reader.GetInt64(3),
                reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetString(6)));
        return rows;
    }

    /// <summary>The person's <c>EmployeeHrFactsChanged</c> events, in the order written.</summary>
    protected async Task<IReadOnlyList<EventRow>> ReadEventsAsync(string person)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT event_id, event_payload::text FROM outbox_events
            WHERE stream_id = @s AND event_type = 'EmployeeHrFactsChanged' ORDER BY outbox_id
            """, conn);
        cmd.Parameters.AddWithValue("s", $"employee-hr-facts-{person}");
        var rows = new List<EventRow>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add(new EventRow(reader.GetGuid(0), JsonSerializer.Deserialize<JsonElement>(reader.GetString(1))));
        return rows;
    }

    /// <summary>The employee's worklist rows (kind, month, triggers), ordered by kind, year, month.</summary>
    protected async Task<IReadOnlyList<WorklistRow>> WorklistAsync(string employeeId)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT kind, year, month, triggers::text FROM hr_backdate_worklist WHERE employee_id = @e ORDER BY kind, year, month, worklist_id", conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        var rows = new List<WorklistRow>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add(new WorklistRow(
                reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetInt32(1),
                reader.IsDBNull(2) ? null : reader.GetInt32(2),
                JsonSerializer.Deserialize<JsonElement>(reader.GetString(3)).EnumerateArray().ToList()));
        return rows;
    }

    /// <summary>
    /// Everything a refused request must leave alone, filtered to the person, as one comparable string: the facts rows (status
    /// included), the facts-audit rows, the events on the person's stream, the audit-view rows about them, the worklist rows and
    /// the users row's version.
    /// </summary>
    protected Task<string?> TrailAsync(string person, bool withUsersVersion = true) => ScalarStringAsync(Cs,
        """
        SELECT concat_ws('|',
          (SELECT COALESCE(string_agg(f::text, ';' ORDER BY f.effective_from, f.version), '')
             FROM employee_hr_facts f WHERE f.employee_id = @u),
          (SELECT COUNT(*) FROM employee_hr_facts_audit WHERE employee_id = @u),
          (SELECT COUNT(*) FROM outbox_events WHERE stream_id = 'employee-hr-facts-' || @u),
          (SELECT COUNT(*) FROM audit_projection WHERE target_resource_id = @u AND event_type = 'EmployeeHrFactsChanged'),
          (SELECT COUNT(*) FROM hr_backdate_worklist WHERE employee_id = @u),
          CASE WHEN @v THEN (SELECT version FROM users WHERE user_id = @u)::text ELSE '' END)
        """, ("u", person), ("v", withUsersVersion));
}
