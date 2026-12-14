using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.TestSupport;
using static StatsTid.Tests.Regression.Organisation.TransferWriteTests;

namespace StatsTid.Tests.Regression.FlexCap;

/// <summary>
/// S150 TASK-15060-T - the shared world of the flex-cap exception facts (<see cref="FlexCapExceptionTests"/>,
/// <see cref="FlexCapExceptionRaceTests"/>): the people, the clients, the requests and the readers of the exception's record.
/// Everything is seeded by SQL or through the product's own routes; every expected value lives in the facts, from the spec
/// (ADR-043 D6, HRP-029, RES-003), never read back from a run. Docker-gated: every fact built on it is <b>CI-pending</b>.
/// </summary>
internal static class FlexCapExceptionWorld
{
    /// <summary>The class clock of the exception facts: Tuesday 30 June 2026.</summary>
    internal static readonly DateOnly FixedClock = new(2026, 6, 30);

    /// <summary>The organisation every person of the facts lives in (a tree root of its own).</summary>
    internal const string HomeOrg = "STY01";

    /// <summary>A second organisation, covered by none of the STY01 actors.</summary>
    internal const string OtherOrg = "STY02";

    /// <summary>The one date-free reason of the refusal of a decision on one's own balance, as a literal (ADR-043 D3 (b), ADR-040 D7).</summary>
    internal const string SelfReason =
        "A flex cap exception cannot be decided on one's own balance; another approver must decide it";

    /// <summary>The refusal of an organisation that moved while the request waited, as a literal (SEC-062).</summary>
    internal const string DriftError =
        "The user's organisation changed while this request was being processed; refresh and retry.";

    /// <summary>The one date-free reason of the refusal of a token that carries no actor id, on every route and before the self check, as a literal (R-5a-158 item 1; the approval routes' answer to a missing identity).</summary>
    internal const string NoIdentityReason = "No actor identity";

    internal static string NewId(string prefix) => prefix + "_" + Guid.NewGuid().ToString("N")[..8];

    // ─── people ───

    /// <summary>A person of <paramref name="org"/> (HK), with no role and no line: the subject of a decision.</summary>
    internal static Task<string> SeedHkPersonAsync(string cs, string org = HomeOrg) =>
        StatsTid.Tests.Regression.Organisation.TransferWriteTests.SeedPersonAsync(cs, org, "HK");

    /// <summary>A person of <paramref name="org"/> holding the given role by a <c>role_assignments</c> row (ORG_ONLY), as the authority predicate reads it.</summary>
    internal static async Task<string> SeedUserWithRoleAsync(string cs, string prefix, string roleId, string org = HomeOrg)
    {
        var id = NewId(prefix);
        await RegressionSeed.SeedEmployeeAsync(cs, id, org, "HK");
        await ExecAsync(cs,
            "INSERT INTO role_assignments (user_id, role_id, org_id, scope_type, assigned_by) VALUES (@u, @r, @o, 'ORG_ONLY', 'TEST') ON CONFLICT DO NOTHING",
            ("u", id), ("r", roleId), ("o", org));
        return id;
    }

    /// <summary>A leader (LOCAL_LEADER of <paramref name="org"/>), who holds no line and no unit yet.</summary>
    internal static Task<string> SeedLeaderAsync(string cs, string prefix, string org = HomeOrg) =>
        SeedUserWithRoleAsync(cs, prefix, "LOCAL_LEADER", org);

    /// <summary>The designated-approver edge: <paramref name="manager"/> is the primary manager of <paramref name="employee"/>, in force since 2025-01-01.</summary>
    internal static Task SeedEdgeAsync(string cs, string employee, string manager, string org = HomeOrg) =>
        ExecAsync(cs,
            "INSERT INTO reporting_lines (employee_id, manager_id, organisation_id, relationship, effective_from, source, created_by) VALUES (@e, @m, @o, 'PRIMARY', DATE '2025-01-01', 'MANUAL', 'TEST')",
            ("e", employee), ("m", manager), ("o", org));

    /// <summary>The unit-leader leg: a unit of <paramref name="org"/> led by <paramref name="leader"/>, with the given people as its members (a leader is a member of the unit they lead).</summary>
    internal static async Task SeedUnitAsync(string cs, string org, string leader, params string[] members)
    {
        var unitId = Guid.NewGuid();
        await ExecAsync(cs,
            "INSERT INTO units (unit_id, organisation_id, parent_unit_id, type, name) VALUES (@i, @o, NULL, 'direktion', @n)",
            ("i", unitId), ("o", org), ("n", "S150 unit " + unitId.ToString("N")));
        foreach (var member in members.Append(leader).Distinct())
            await ExecAsync(cs, "UPDATE users SET unit_id = @u WHERE user_id = @id", ("u", unitId), ("id", member));
        await ExecAsync(cs, "INSERT INTO unit_leaders (unit_id, user_id) VALUES (@u, @e)", ("u", unitId), ("e", leader));
    }

    /// <summary>A stand-in: <paramref name="vikar"/> covers <paramref name="absentApprover"/> until the end of 2026.</summary>
    internal static Task SeedVikarAsync(string cs, string absentApprover, string vikar, string org = HomeOrg) =>
        ExecAsync(cs,
            "INSERT INTO manager_vikar (absent_approver_id, vikar_user_id, until_date, reason, organisation_id, created_by) VALUES (@a, @v, DATE '2026-12-31', 'ANDET', @o, 'TEST')",
            ("a", absentApprover), ("v", vikar), ("o", org));

    /// <summary>The person's last day of employment (a date in the past), by SQL; the person stays active (the grace state).</summary>
    internal static Task SeedLastDayAsync(string cs, string person, DateOnly lastDay) =>
        ExecAsync(cs, "UPDATE users SET employment_end_date = @e WHERE user_id = @u", ("e", lastDay), ("u", person));

    // ─── clients ───

    /// <summary>A token with the given primary role and ORG_ONLY scopes over exactly these organisations (home organisation = the first).</summary>
    internal static HttpClient ClientFor(WebApplicationFactory<Program> host, string actor, string role, params string[] orgs)
    {
        var client = host.CreateClient();
        var token = TokenService().GenerateToken(
            employeeId: actor, name: actor, role: role, agreementCode: "HK", orgId: orgs[0],
            scopes: orgs.Select(o => new RoleScope(role, o, "ORG_ONLY")).ToArray());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    internal static HttpClient LeaderClient(WebApplicationFactory<Program> host, string actor, string org = HomeOrg) =>
        ClientFor(host, actor, StatsTidRoles.LocalLeader, org);

    internal static HttpClient EmployeeClient(WebApplicationFactory<Program> host, string actor, string org = HomeOrg) =>
        ClientFor(host, actor, StatsTidRoles.Employee, org);

    // ─── requests ───

    internal static HttpRequestMessage ReadReq(string person, int? year = null, int? month = null)
    {
        var query = year is null && month is null
            ? string.Empty
            : "?" + string.Join("&", new[] { year is { } y ? $"year={y}" : null, month is { } m ? $"month={m}" : null }.Where(s => s is not null));
        return new HttpRequestMessage(HttpMethod.Get, $"/api/flex-cap-exceptions/{person}{query}");
    }

    internal static HttpRequestMessage GrantReq(string person, int year, int month) =>
        GrantReq(person, new { year, month });

    internal static HttpRequestMessage GrantReq(string person, object body) =>
        new(HttpMethod.Post, $"/api/flex-cap-exceptions/{person}") { Content = JsonContent.Create(body) };

    internal static HttpRequestMessage RevokeReq(string person, Guid exceptionId, string? ifMatch)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, $"/api/flex-cap-exceptions/{person}/{exceptionId}/revoke");
        if (ifMatch is not null)
            req.Headers.TryAddWithoutValidation("If-Match", $"\"{ifMatch}\"");
        return req;
    }

    internal sealed record Granted(Guid ExceptionId, long Version);

    /// <summary>A grant that must answer 201, with the exception's id and its version (the ETag is asserted to carry it).</summary>
    internal static async Task<Granted> GrantOkAsync(HttpClient client, string person, int year, int month, string what = "set-up grant")
    {
        using var rsp = await client.SendAsync(GrantReq(person, year, month));
        var raw = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.Created, $"{what}: expected 201, got {(int)rsp.StatusCode}: {raw}");
        using var json = JsonDocument.Parse(raw);
        var version = json.RootElement.GetProperty("version").GetInt64();
        Assert.Equal($"\"{version}\"", rsp.Headers.ETag?.Tag);
        return new Granted(json.RootElement.GetProperty("exceptionId").GetGuid(), version);
    }

    /// <summary>A revoke that must answer 200.</summary>
    internal static async Task RevokeOkAsync(HttpClient client, string person, Granted granted, string what = "set-up revoke")
    {
        using var rsp = await client.SendAsync(RevokeReq(person, granted.ExceptionId, granted.Version.ToString()));
        Assert.True(rsp.StatusCode == HttpStatusCode.OK, $"{what}: expected 200, got {(int)rsp.StatusCode}: {await rsp.Content.ReadAsStringAsync()}");
    }

    internal static async Task<(HttpStatusCode Status, string Body)> SendAsync(HttpClient client, HttpRequestMessage request)
    {
        using var rsp = await client.SendAsync(request);
        return (rsp.StatusCode, await rsp.Content.ReadAsStringAsync());
    }

    /// <summary>The refusal 403 of every route, date-free (ADR-040 D7), in one of the two shapes a refusal can have. The handler's own
    /// refusal (the default): a body of exactly the members <c>error</c> ("Access denied") and <c>reason</c>, both strings, so no person's
    /// data (no <c>employeeId</c>, no <c>decidedBy</c>) can ride on a refusal. The role policy's (<paramref name="policyRefusal"/>): an empty
    /// body, which no handler code can have produced. No calendar date anywhere in either. <paramref name="expectedReason"/>, when given,
    /// is the exact <c>reason</c>.</summary>
    internal static void AssertForbiddenDateFree(
        HttpStatusCode status, string body, string who, string? expectedReason = null, bool policyRefusal = false)
    {
        Assert.True(status == HttpStatusCode.Forbidden, $"{who}: expected 403, got {(int)status}: {body}");
        Assert.DoesNotMatch(@"\d{4}-\d{2}-\d{2}", body);
        if (policyRefusal)
        {
            Assert.True(body.Length == 0, $"{who}: the role policy's refusal has an empty body, got: {body}");
            return;
        }

        using var json = JsonDocument.Parse(body);
        Assert.Equal(new[] { "error", "reason" }, json.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal));
        Assert.Equal("Access denied", json.RootElement.GetProperty("error").GetString());
        Assert.Equal(JsonValueKind.String, json.RootElement.GetProperty("reason").ValueKind);
        if (expectedReason is not null)
            Assert.Equal(expectedReason, json.RootElement.GetProperty("reason").GetString());
    }

    // ─── the record ───

    internal sealed record ExceptionRow(
        Guid ExceptionId, int Year, int Month, string Status, string DecidedBy, string DecidedVia,
        string? RevokedBy, string? RevokedVia, bool HasRevokedAt, long Version);

    internal static async Task<IReadOnlyList<ExceptionRow>> ReadRowsAsync(string cs, string person)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT exception_id, year, month, status, decided_by, decided_via, revoked_by, revoked_via, revoked_at IS NOT NULL, version
            FROM flex_cap_exceptions WHERE employee_id = @u ORDER BY year, month, decided_at, exception_id
            """, conn);
        cmd.Parameters.AddWithValue("u", person);
        var rows = new List<ExceptionRow>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add(new ExceptionRow(reader.GetGuid(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetString(3), reader.GetString(4),
                reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetString(6), reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.GetBoolean(8), reader.GetInt64(9)));
        return rows;
    }

    internal sealed record EventRow(Guid EventId, JsonElement Payload);

    /// <summary>The person's <c>FlexCapExceptionChanged</c> events on <c>flex-cap-exception-{person}</c>, in the order written.</summary>
    internal static async Task<IReadOnlyList<EventRow>> ReadEventsAsync(string cs, string person)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT event_id, event_payload::text FROM outbox_events WHERE stream_id = @s AND event_type = 'FlexCapExceptionChanged' ORDER BY outbox_id", conn);
        cmd.Parameters.AddWithValue("s", $"flex-cap-exception-{person}");
        var rows = new List<EventRow>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add(new EventRow(reader.GetGuid(0), JsonSerializer.Deserialize<JsonElement>(reader.GetString(1))));
        return rows;
    }

    internal sealed record AuditRow(
        string VisibilityScope, string? TargetOrgId, string? TargetResourceId, string? ActorId, JsonElement Details);

    /// <summary>The audit-projection rows of one event (the unique row of <paramref name="eventId"/>, or none).</summary>
    internal static async Task<IReadOnlyList<AuditRow>> ReadAuditAsync(string cs, Guid eventId)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT visibility_scope, target_org_id, target_resource_id, actor_id, details::text FROM audit_projection WHERE event_id = @e", conn);
        cmd.Parameters.AddWithValue("e", eventId);
        var rows = new List<AuditRow>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add(new AuditRow(reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3),
                JsonSerializer.Deserialize<JsonElement>(reader.GetString(4))));
        return rows;
    }

    internal sealed record WorklistRow(string Kind, int Year, int Month, IReadOnlyList<JsonElement> Triggers);

    /// <summary>The person's worklist rows (kind, month, triggers), ordered by kind, year, month.</summary>
    internal static async Task<IReadOnlyList<WorklistRow>> WorklistAsync(string cs, string person)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT kind, year, month, triggers::text FROM hr_backdate_worklist WHERE employee_id = @e ORDER BY kind, year, month, worklist_id", conn);
        cmd.Parameters.AddWithValue("e", person);
        var rows = new List<WorklistRow>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add(new WorklistRow(reader.GetString(0), reader.IsDBNull(1) ? 0 : reader.GetInt32(1), reader.IsDBNull(2) ? 0 : reader.GetInt32(2),
                JsonSerializer.Deserialize<JsonElement>(reader.GetString(3)).EnumerateArray().ToList()));
        return rows;
    }

    /// <summary>
    /// Everything a refused request must leave alone, filtered to the person, as one comparable string: the exception rows (every column
    /// of every row), the events on the person's exception stream, the audit-projection rows about them, the worklist rows and the users
    /// row's version.
    /// </summary>
    internal static Task<string?> TrailAsync(string cs, string person, bool withUsersVersion = true) => ScalarStringAsync(cs,
        """
        SELECT concat_ws('|',
          (SELECT COALESCE(string_agg(f::text, ';' ORDER BY f.year, f.month, f.decided_at, f.exception_id), '')
             FROM flex_cap_exceptions f WHERE f.employee_id = @u),
          (SELECT COUNT(*) FROM outbox_events WHERE stream_id = 'flex-cap-exception-' || @u),
          (SELECT COUNT(*) FROM audit_projection WHERE target_resource_id = @u AND event_type = 'FlexCapExceptionChanged'),
          (SELECT COUNT(*) FROM hr_backdate_worklist WHERE employee_id = @u),
          CASE WHEN @v THEN (SELECT version FROM users WHERE user_id = @u)::text ELSE '' END)
        """, ("u", person), ("v", withUsersVersion));

    /// <summary>
    /// No row lock and no advisory lock is left behind by a finished request: the person's users row and the person's exception rows
    /// can be locked without waiting, and the pay-inputs lock is free (a leftover would throw 55P03 or answer false).
    /// </summary>
    internal static async Task AssertNoLocksLeftAsync(string cs, string person)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        foreach (var sql in new[]
                 {
                     "SELECT 1 FROM users WHERE user_id = @u FOR UPDATE NOWAIT",
                     "SELECT 1 FROM flex_cap_exceptions WHERE employee_id = @u FOR UPDATE NOWAIT",
                 })
        {
#pragma warning disable CA2100 // the two literals above.
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
#pragma warning restore CA2100
            cmd.Parameters.AddWithValue("u", person);
            await cmd.ExecuteScalarAsync();
        }
        await using var advisory = new NpgsqlCommand("SELECT pg_try_advisory_xact_lock(148, 1)", conn, tx);
        Assert.True((bool)(await advisory.ExecuteScalarAsync())!, "the pay-inputs lock (148, 1) is still held after the request");
    }

    /// <summary>A payroll record of the person's month (a ledger record, by <see cref="FlexLedgerSeed"/>): the month counts as sent to payroll.</summary>
    internal static Task SeedExportAsync(string cs, string person, int year, int month) =>
        FlexLedgerSeed.SeedAsync(cs, person, new DateOnly(year, month, 1), closing: 5m);

    internal static async Task ExecAsync(string cs, string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
#pragma warning disable CA2100 // each sql is a literal at its call site; values flow through parameters (QUAL-073).
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        await cmd.ExecuteNonQueryAsync();
    }
}
