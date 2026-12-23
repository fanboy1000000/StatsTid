using System.Net.Http.Headers;
using System.Text.Json;
using Npgsql;
using StatsTid.Auth;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;

namespace StatsTid.Tests.Regression.Projects;

/// <summary>
/// One database and one Backend host per test class (S154). Tests of a class share both and
/// never share rows: each makes its own organisations, codes and people.
/// </summary>
public class ProjectHostFixture : IAsyncLifetime
{
    private const string DevFallbackSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";

    private TestFixtures.DockerHarness _harness = null!;

    public StatsTidWebApplicationFactory Factory { get; private set; } = null!;

    public string ConnectionString => _harness.ConnectionString;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        await PrepareSchemaAsync();
        Factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        _ = Factory.CreateClient(); // boot seeders once
    }

    public async Task DisposeAsync()
    {
        Factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    protected virtual Task PrepareSchemaAsync() => Task.CompletedTask;

    public static string NewId(string prefix) => prefix + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    // ── actors ──

    public HttpClient Client(string actorId, string role, string orgClaim, params RoleScope[] scopes)
    {
        var client = Factory.CreateClient();
        var tokens = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = DevFallbackSigningKey,
            ExpirationMinutes = 60,
        });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            tokens.GenerateToken(employeeId: actorId, name: actorId, role: role,
                agreementCode: "AC", orgId: orgClaim, scopes: scopes));
        return client;
    }

    /// <summary>A global administrator who belongs to <paramref name="orgClaim"/>.</summary>
    public HttpClient GlobalAdmin(string actorId, string orgClaim)
        => Client(actorId, StatsTidRoles.GlobalAdmin, orgClaim,
            new RoleScope(StatsTidRoles.GlobalAdmin, "/", "GLOBAL"));

    public HttpClient LocalAdmin(string orgId)
        => Client(NewId("ladm_"), StatsTidRoles.LocalAdmin, orgId,
            new RoleScope(StatsTidRoles.LocalAdmin, orgId, "ORG_ONLY"));

    public HttpClient Hr(string orgId)
        => Client(NewId("hr_"), StatsTidRoles.LocalHR, orgId,
            new RoleScope(StatsTidRoles.LocalHR, orgId, "ORG_ONLY"));

    // ── seeding and reading (NpgsqlBatch: parameters only, and no CA2100 warning) ──

    public async Task<string> InsertOrgAsync(string orgType = "ORGANISATION")
    {
        var orgId = NewId("P154");
        await ExecAsync(
            """
            INSERT INTO organizations (org_id, org_name, org_type, parent_org_id, materialized_path, agreement_code, ok_version)
            VALUES (@p0, @p1, @p2, NULL, @p3, 'AC', 'OK24')
            """, orgId, orgId + " test", orgType, $"/{orgId}/");
        return orgId;
    }

    public async Task<Guid> InsertProjectAsync(
        string orgId, string code, string name, int sortOrder = 0, bool active = true)
        => (Guid)(await ScalarAsync(
            """
            INSERT INTO projects (org_id, project_code, project_name, sort_order, is_active, created_by)
            VALUES (@p0, @p1, @p2, @p3, @p4, 'test') RETURNING project_id
            """, orgId, code, name, sortOrder, active))!;

    public async Task<(string Name, int Sort, bool Active)> ReadProjectAsync(Guid projectId)
    {
        var rows = await QueryAsync(
            "SELECT project_name, sort_order, is_active FROM projects WHERE project_id = @p0",
            r => (r.GetString(0), r.GetInt32(1), r.GetBoolean(2)), projectId);
        return Assert.Single(rows);
    }

    public async Task<long> CountProjectsAsync(string orgId)
        => (long)(await ScalarAsync("SELECT COUNT(*) FROM projects WHERE org_id = @p0", orgId))!;

    public sealed record AuditRow(
        string EventType, string VisibilityScope, string? TargetOrgId, string? ActorId,
        string? ActorPrimaryOrgId, JsonElement Details);

    /// <summary>Every project audit row about the project, or about the organisation, oldest first.</summary>
    public Task<List<AuditRow>> ProjectAuditRowsAsync(Guid projectId, string orgId)
        => QueryAsync(
            """
            SELECT event_type, visibility_scope, target_org_id, actor_id, actor_primary_org_id, details::text
            FROM audit_projection
            WHERE event_type LIKE 'Project%' AND (details->>'projectId' = @p0 OR target_org_id = @p1)
            ORDER BY outbox_id
            """,
            r => new AuditRow(
                r.GetString(0), r.GetString(1),
                r.IsDBNull(2) ? null : r.GetString(2),
                r.IsDBNull(3) ? null : r.GetString(3),
                r.IsDBNull(4) ? null : r.GetString(4),
                JsonDocument.Parse(r.GetString(5)).RootElement.Clone()),
            projectId.ToString(), orgId);

    /// <summary>The queued events of the project's stream <c>project-{id}</c>, oldest first.</summary>
    public Task<List<(string EventType, JsonElement Payload)>> ProjectEventsAsync(Guid projectId)
        => QueryAsync(
            "SELECT event_type, event_payload::text FROM outbox_events WHERE stream_id = @p0 ORDER BY outbox_id",
            r => (r.GetString(0), JsonDocument.Parse(r.GetString(1)).RootElement.Clone()),
            $"project-{projectId}");

    /// <summary>The string member, or null when the member is absent or JSON null.</summary>
    public static string? Text(JsonElement obj, string name)
        => obj.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? value.GetString()
            : null;

    public async Task ExecAsync(string sql, params object[] args)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var batch = Batch(conn, sql, args);
        await batch.ExecuteNonQueryAsync();
    }

    public async Task<object?> ScalarAsync(string sql, params object[] args)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var batch = Batch(conn, sql, args);
        return await batch.ExecuteScalarAsync();
    }

    public async Task<List<T>> QueryAsync<T>(string sql, Func<NpgsqlDataReader, T> map, params object[] args)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var batch = Batch(conn, sql, args);
        await using var reader = await batch.ExecuteReaderAsync();
        var rows = new List<T>();
        while (await reader.ReadAsync())
            rows.Add(map(reader));
        return rows;
    }

    private static NpgsqlBatch Batch(NpgsqlConnection conn, string sql, object[] args)
    {
        var batch = new NpgsqlBatch(conn);
        var command = new NpgsqlBatchCommand(sql);
        for (var i = 0; i < args.Length; i++)
            command.Parameters.AddWithValue("p" + i, args[i]);
        batch.BatchCommands.Add(command);
        return batch;
    }
}
