using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using StatsTid.Auth;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S152 / 15222-T — the HTTP and SQL surface the gap-fill facts share. Everything here speaks the wire and the database
/// only (no product type for the new route), so it compiles before <c>POST /api/admin/wage-type-mappings/gap-fills</c>
/// exists. Mapping rows are seeded and read with raw SQL; every test uses its own time type, so no two share a row.
/// </summary>
internal static class GapFill
{
    internal const string Route = "/api/admin/wage-type-mappings/gap-fills";
    internal const string CreateRoute = "/api/admin/wage-type-mappings";
    internal const string Agreement = "HK";
    internal const string Ok = "OK24";
    internal const string ActorId = "ADMIN_S152_GAPFILL";

    private const string DevFallbackSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";

    internal static string NewTimeType(string tag) => $"WTM_S152_{tag}_{Guid.NewGuid().ToString("N")[..8]}";

    internal static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd");

    internal static HttpClient AdminClient(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory,
        string role = StatsTidRoles.GlobalAdmin)
    {
        var client = factory.CreateClient();
        var tokens = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = DevFallbackSigningKey,
            ExpirationMinutes = 60,
        });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.GenerateToken(
            employeeId: ActorId, name: "S152 gap fill actor", role: role, agreementCode: Agreement));
        return client;
    }

    internal static Dictionary<string, object?> FillBody(
        string timeType, DateOnly from, DateOnly? to, string position = "", string wageType = "SLS_FILL",
        string? description = "gap fill")
    {
        var body = new Dictionary<string, object?>
        {
            ["timeType"] = timeType,
            ["wageType"] = wageType,
            ["okVersion"] = Ok,
            ["agreementCode"] = Agreement,
            ["position"] = position,
            ["description"] = description,
            ["effectiveFrom"] = Iso(from),
        };
        if (to is not null)
            body["effectiveTo"] = Iso(to.Value);
        return body;
    }

    internal static Task<HttpResponseMessage> FillAsync(HttpClient client, Dictionary<string, object?> body) =>
        client.PostAsJsonAsync(Route, body);

    /// <summary>An ordinary change of the open general mapping, from the host's today.</summary>
    internal static async Task<HttpResponseMessage> ChangeAsync(
        HttpClient client, string timeType, string wageType, long version)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, CreateRoute)
        {
            Content = JsonContent.Create(new
            {
                timeType,
                wageType,
                okVersion = Ok,
                agreementCode = Agreement,
                effectiveFrom = Iso(GapFillHostFixture.Today),
            }),
        };
        request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{version}\""));
        return await client.SendAsync(request);
    }

    /// <summary>An ordinary delete of the open general mapping, from the host's today.</summary>
    internal static async Task<HttpResponseMessage> DeleteAsync(
        HttpClient client, string timeType, long version, string ok = Ok)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete,
            $"{CreateRoute}?timeType={timeType}&okVersion={ok}&agreementCode={Agreement}");
        request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{version}\""));
        return await client.SendAsync(request);
    }

    internal static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.Clone();
    }

    /// <summary>Asserts the status and puts the body in the failure text.</summary>
    internal static async Task AssertStatusAsync(int expected, HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode == expected,
            $"expected {expected}, got {(int)response.StatusCode}: {text}");
    }

    internal static async Task AssertCoveredAsync(HttpResponseMessage response, DateOnly firstCoveredDay)
    {
        await AssertStatusAsync(409, response);
        var json = await JsonAsync(response);
        Assert.Equal("gap_fill_day_covered", json.GetProperty("error").GetString());
        Assert.Equal(Iso(firstCoveredDay), json.GetProperty("coveredDate").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.GetProperty("message").GetString()));
    }

    // ── SQL ──

    internal sealed record Row(
        Guid MappingId, string WageType, string Position, string? Description, DateOnly From, DateOnly? To, long Version);

    internal static async Task<Guid> SeedRowAsync(
        string connectionString, string timeType, DateOnly from, DateOnly? to,
        string position = "", string wageType = "SLS_SEED", long version = 1)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, position, description,
                                            effective_from, effective_to, version)
            VALUES (@tt, @wt, @ok, @ac, @pos, 'seeded', @from, @to, @version)
            RETURNING mapping_id
            """, conn);
        cmd.Parameters.AddWithValue("tt", timeType);
        cmd.Parameters.AddWithValue("wt", wageType);
        cmd.Parameters.AddWithValue("ok", Ok);
        cmd.Parameters.AddWithValue("ac", Agreement);
        cmd.Parameters.AddWithValue("pos", position);
        cmd.Parameters.AddWithValue("from", from);
        cmd.Parameters.AddWithValue("to", (object?)to ?? DBNull.Value);
        cmd.Parameters.AddWithValue("version", version);
        return (Guid)(await cmd.ExecuteScalarAsync())!;
    }

    /// <summary>Every row of the time type (all positions), oldest first.</summary>
    internal static async Task<IReadOnlyList<Row>> RowsAsync(string connectionString, string timeType)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT mapping_id, wage_type, position, description, effective_from, effective_to, version
            FROM wage_type_mappings WHERE time_type = @tt ORDER BY effective_from, position
            """, conn);
        cmd.Parameters.AddWithValue("tt", timeType);
        var rows = new List<Row>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new Row(
                reader.GetGuid(0), reader.GetString(1), reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.GetFieldValue<DateOnly>(4),
                reader.IsDBNull(5) ? null : reader.GetFieldValue<DateOnly>(5),
                reader.GetInt64(6)));
        }
        return rows;
    }

    internal static async Task<long> CountAsync(string connectionString, string sql, string timeType)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): the SQL text is written in the tests; values go in as parameters.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        cmd.Parameters.AddWithValue("tt", timeType);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync());
    }

    /// <summary>
    /// Everything a refused write must leave alone, as text with every column: the time type's mapping rows, its events and
    /// mapping audit rows, and every audit projection row of the mapping events (whatever time type it names).
    /// </summary>
    internal static async Task<IReadOnlyList<string>> SnapshotAsync(string connectionString, string timeType)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT 'mapping ' || to_jsonb(m)::text FROM wage_type_mappings m WHERE m.time_type = @tt
            UNION ALL
            SELECT 'event ' || o.event_id || ' ' || o.event_type || ' ' || o.event_payload::text
            FROM outbox_events o WHERE o.event_payload->>'timeType' = @tt
            UNION ALL
            SELECT 'audit ' || to_jsonb(a)::text FROM wage_type_mapping_audit a WHERE a.time_type = @tt
            UNION ALL
            SELECT 'projection ' || to_jsonb(p)::text FROM audit_projection p WHERE p.event_type LIKE 'WageTypeMapping%'
            ORDER BY 1
            """, conn);
        cmd.Parameters.AddWithValue("tt", timeType);
        var lines = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            lines.Add(reader.GetString(0));
        return lines;
    }

    internal static Task<long> EventCountAsync(string connectionString, string timeType) =>
        CountAsync(connectionString, "SELECT COUNT(*) FROM outbox_events WHERE event_payload->>'timeType' = @tt", timeType);

    internal static Task<long> AuditCountAsync(string connectionString, string timeType) =>
        CountAsync(connectionString, "SELECT COUNT(*) FROM wage_type_mapping_audit WHERE time_type = @tt", timeType);
}

/// <summary>One container and one Backend host, its clock pinned, shared by a class whose tests each use their own time type.</summary>
public sealed class GapFillHostFixture : IAsyncLifetime
{
    /// <summary>"Today" for the host: Monday 15 June 2026.</summary>
    public static readonly DateOnly Today = new(2026, 6, 15);

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _base = null!;
    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> _pinned = null!;

    internal string ConnectionString => _harness.ConnectionString;

    internal HttpClient Client { get; private set; } = null!;

    /// <summary>A client for another role on the same pinned host.</summary>
    internal HttpClient ClientFor(string role) => GapFill.AdminClient(_pinned, role);

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _base = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        _pinned = _base.WithFixedToday(Today);
        Client = GapFill.AdminClient(_pinned);
    }

    public async Task DisposeAsync()
    {
        Client?.Dispose();
        _pinned?.Dispose();
        _base?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }
}
