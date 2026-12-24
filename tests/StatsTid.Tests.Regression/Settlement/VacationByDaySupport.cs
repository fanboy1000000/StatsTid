using System.Data;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Settlement;

/// <summary>
/// One database for a class of vacation-by-the-day settlement rows. Each test seeds its own person, and
/// derives (and disposes) its own fixed-clock host, so no test sees another's clock or poller.
/// </summary>
public sealed class VacationByDayDatabase : IAsyncLifetime
{
    private const string DevFallbackSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";
    private const string OrgId = "STY01";

    private TestFixtures.DockerHarness _harness = null!;

    public StatsTidWebApplicationFactory Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        Factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
    }

    public async Task DisposeAsync()
    {
        Factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    /// <summary>A host whose clock reads <paramref name="today"/>, booted (seeders run). No go-live floor,
    /// so its poller settles nothing.</summary>
    public WebApplicationFactory<Program> Host(DateOnly today)
    {
        var host = Factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(today))));
        _ = host.CreateClient();
        return host;
    }

    public static HttpClient HrClient(WebApplicationFactory<Program> host)
    {
        var token = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = DevFallbackSigningKey,
            ExpirationMinutes = 60,
        }).GenerateToken(
            employeeId: "hr_s156_day", name: "hr_s156_day", role: StatsTidRoles.LocalHR,
            agreementCode: "AC", orgId: OrgId,
            scopes: new[] { new RoleScope(StatsTidRoles.LocalHR, OrgId, "ORG_ONLY") });
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public async Task<SettlementOutcome> SettleAsync(
        WebApplicationFactory<Program> host, string employeeId, string type, int year, string trigger)
    {
        var service = host.Services.GetRequiredService<VacationSettlementService>();
        await using var conn = host.Services.GetRequiredService<DbConnectionFactory>().Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var outcome = await service.SettleAsync(employeeId, type, year, trigger, conn, tx, leaverGoLiveFloor: null);
        await tx.CommitAsync();
        return outcome;
    }

    public async Task<string> SeedEmployeeAsync(string prefix, string agreementCode = "AC", DateOnly? hired = null)
    {
        var employeeId = $"{prefix}_{Guid.NewGuid().ToString("N")[..8]}";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, employeeId, OrgId, agreementCode, "OK24");
        if (hired is { } h)
            await ExecAsync("UPDATE users SET employment_start_date = @d WHERE user_id = @e",
                ("d", h), ("e", employeeId));
        return employeeId;
    }

    /// <summary>A stored last day, still switched on.</summary>
    public Task SetLastDayAsync(string employeeId, DateOnly lastDay) =>
        ExecAsync("UPDATE users SET employment_end_date = @d, updated_at = NOW() WHERE user_id = @e",
            ("d", lastDay), ("e", employeeId));

    /// <summary>The state after the leaver job has run: last day stored and the login off.</summary>
    public Task MarkLeaverAsync(string employeeId, DateOnly lastDay) =>
        ExecAsync(
            "UPDATE users SET employment_end_date = @d, is_active = FALSE, end_date_deactivated = TRUE, " +
            "updated_at = NOW() WHERE user_id = @e",
            ("d", lastDay), ("e", employeeId));

    /// <summary>Recorded vacation days; callers pass weekdays.</summary>
    public async Task SeedVacationDaysAsync(string employeeId, params DateOnly[] days)
    {
        foreach (var day in days)
        {
            Assert.True(day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday), $"{day} is a weekend day");
            await ExecAsync(
                "INSERT INTO absences_projection (event_id, employee_id, date, absence_type, hours, feriedage, " +
                "agreement_code, ok_version, occurred_at, outbox_id) " +
                "VALUES (gen_random_uuid(), @e, @d, 'VACATION', 7.4, 1.0, 'AC', 'OK24', NOW(), 0)",
                ("e", employeeId), ("d", day));
        }
    }

    public Task SeedUsedAsync(string employeeId, int year, decimal used) =>
        ExecAsync(
            "INSERT INTO entitlement_balances (balance_id, employee_id, entitlement_type, entitlement_year, " +
            "total_quota, used, planned, carryover_in, updated_at) " +
            "VALUES (gen_random_uuid(), @e, 'VACATION', @y, 25, @u, 0, 0, NOW())",
            ("e", employeeId), ("y", year), ("u", used));

    public async Task ExecAsync(string sql, params (string Name, object Value)[] ps)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // the literals of this class's callers
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in ps)
            cmd.Parameters.AddWithValue(name, value);
        Assert.True(await cmd.ExecuteNonQueryAsync() >= 1, "the seeding statement wrote no row");
    }

    public async Task<SettlementRowView?> ReadRowAsync(string employeeId, string type, int year)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT settlement_state, transfer_days, payout_days, forfeit_days, snapshot::text " +
            "FROM vacation_settlements WHERE employee_id = @e AND entitlement_type = @t " +
            "AND entitlement_year = @y AND settlement_state <> 'REVERSED'", conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("t", type);
        cmd.Parameters.AddWithValue("y", year);
        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        return new SettlementRowView(
            reader.GetString(0), reader.GetDecimal(1), reader.GetDecimal(2), reader.GetDecimal(3),
            JsonDocument.Parse(reader.GetString(4)).RootElement.Clone());
    }

    public async Task<IReadOnlyList<JsonElement>> ReadEventsAsync(string employeeId, string eventType)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT event_payload::text FROM outbox_events WHERE stream_id = @s AND event_type = @t ORDER BY outbox_id", conn);
        cmd.Parameters.AddWithValue("s", $"employee-{employeeId}");
        cmd.Parameters.AddWithValue("t", eventType);
        var events = new List<JsonElement>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            events.Add(JsonDocument.Parse(reader.GetString(0)).RootElement.Clone());
        return events;
    }

    public async Task<long> CountPayoutRequestsAsync(string employeeId)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM termination_payout_requests WHERE employee_id = @e", conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync());
    }
}

public sealed record SettlementRowView(
    string State, decimal Transfer, decimal Payout, decimal Forfeit, JsonElement Snapshot)
{
    public decimal Number(string name) => Snapshot.GetProperty(name).GetDecimal();

    public string? Text(string name) =>
        Snapshot.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? value.GetString()
            : null;
}
