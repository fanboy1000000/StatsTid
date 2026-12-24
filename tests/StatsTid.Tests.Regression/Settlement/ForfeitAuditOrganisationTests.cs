using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using StatsTid.Auth;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Settlement;

/// <summary>
/// S155 / TASK-15503-T (criterion C-5; QUAL-319d) - when HR lets vacation lapse, the audit trail names HR's own organisation as the
/// actor's, and the employee's organisation as the target's. Docker-gated.
/// </summary>
[Trait("Category", "Docker")]
public sealed class ForfeitAuditOrganisationTests : IAsyncLifetime
{
    private const string HrOrg = "STY02";      // the HR user's own organisation (X)
    private const string EmployeeOrg = "STY01"; // the employee's (Y); the HR user holds a scope on it

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        _ = _factory.CreateClient(); // boot seeders
    }

    public async Task DisposeAsync()
    {
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    /// <summary>
    /// C-5: HR whose own organisation is STY02 forfeits the pending §34 remainder of an employee in STY01.
    /// <para><b>Red conditions.</b> The audit row takes the employee's organisation for both, so the first equality fails:
    /// expected "STY02", actual "STY01".</para>
    /// </summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task Forfeit_AuditRow_ActorOrgIsTheHrUsers_TargetOrgIsTheEmployees()
    {
        var employeeId = "s155_forf_" + Guid.NewGuid().ToString("N")[..10];
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, employeeId, EmployeeOrg, "AC", "OK24");
        await SeedPendingReviewAsync(employeeId);

        var token = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!",
            ExpirationMinutes = 60,
        }).GenerateToken(
            employeeId: "hr_s155_forfeit", name: "hr_s155_forfeit", role: StatsTidRoles.LocalHR,
            agreementCode: "AC", orgId: HrOrg,
            scopes: new[] { new RoleScope(StatsTidRoles.LocalHR, EmployeeOrg, "ORG_ONLY") });
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var request = new HttpRequestMessage(HttpMethod.Post,
            $"/api/vacation-settlements/{employeeId}/VACATION/2025/resolve")
        {
            Content = JsonContent.Create(new { disposition = "FORFEIT" }),
        };
        request.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        var rsp = await client.SendAsync(request);
        Assert.True(rsp.StatusCode == HttpStatusCode.OK,
            $"expected 200, got {(int)rsp.StatusCode}: {await rsp.Content.ReadAsStringAsync()}");

        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT actor_primary_org_id, target_org_id FROM audit_projection
            WHERE event_type = 'VacationForfeitedToFeriefond' AND target_resource_id = @e
            """, conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "one audit row for the forfeiture");
        Assert.Equal(HrOrg, reader.GetString(0));
        Assert.Equal(EmployeeOrg, reader.GetString(1));
        Assert.False(await reader.ReadAsync(), "only one audit row for the forfeiture");
    }

    private async Task SeedPendingReviewAsync(string employeeId)
    {
        var snapshot = JsonSerializer.Serialize(new
        {
            recordedAbsences = Array.Empty<object>(),
            earned = 25m,
            used = 0m,
            planned = 0m,
            carryoverIn = 0m,
            annualQuota = 25m,
            carryoverMax = 5m,
            resetMonth = 9,
            okVersion = "OK24",
            transferAgreementDays = 0m,
            isFeriehindret = false,
        });

        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO vacation_settlements
                (employee_id, entitlement_type, entitlement_year, sequence,
                 settlement_state, trigger, snapshot, transfer_days, payout_days, forfeit_days, version)
            VALUES (@e, 'VACATION', 2025, 1, 'PENDING_REVIEW', 'YEAR_END', @snapshot::jsonb, 0, 0, 5, 1)
            """, conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("snapshot", snapshot);
        await cmd.ExecuteNonQueryAsync();
    }
}
