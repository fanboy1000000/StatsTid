using System.Text.Json;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Organisation;
using StatsTid.Tests.Regression.Segmentation;

namespace StatsTid.Tests.Regression.Contracts;

/// <summary>
/// S150 TASK-15060-T fix c1 (R-5a-158 item 11; Fable NOTE 6) - the spec-equals-runtime gate for the three flex-cap exception operations: the
/// body each route really serves is the one the committed <c>docs/api/openapi.json</c> declares (the REGEN is on this branch), through the
/// same matcher the other routes use (<see cref="SpecRuntimeTestSupport.AssertOperationMatchesRuntimeAsync"/>): the read (200, a bare
/// array), the grant (201) and the revoke (200, no request body). The matcher checks the member set, nullability and the declared enums;
/// each fact then asserts the values the spec of the feature gives (ADR-043 D6): a LocalHR of the person's organisation decides, so the
/// authority recorded is <c>HR_SCOPE</c>.
///
/// <para><b>Kind F (CI, Docker; not run on Docker here).</b> Red conditions: at <c>bac5e7bb</c> the operations are not in the spec and the routes
/// do not exist (the matcher cannot resolve the operation). With a route answering a body that lacks a declared member
/// (<c>15060-T/L-25</c>: each route answers an object with only <c>exceptionId</c>) the matcher refuses the body.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class S150FlexCapExceptionSpecRuntimeTests : IAsyncLifetime
{
    private const string ListPath = "/api/flex-cap-exceptions/{employeeId}";
    private const string RevokePath = "/api/flex-cap-exceptions/{employeeId}/{exceptionId}/revoke";
    private const string Hr = "hr_s150_flexcap_spec";

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;
    private JsonElement _spec;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        _ = _factory.CreateClient();
        _spec = SpecRuntimeTestSupport.LoadCommittedSpec();
    }

    public async Task DisposeAsync()
    {
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    /// <summary><b>F (CI).</b> The grant: 201, the body matches the committed schema, and carries the exception as ADR-043 D6 describes it
    /// (ACTIVE, decided by the LocalHR through HR scope, version 1, nothing revoked).</summary>
    [Fact]
    public async Task Grant_Post201_SchemaMatchesRuntime()
    {
        var person = await TransferWriteTests.SeedPersonAsync(_harness.ConnectionString, "STY01", "HK");
        using var hr = TransferWriteTests.LocalHrClient(_factory, Hr, "STY01");

        var body = await SpecRuntimeTestSupport.AssertOperationMatchesRuntimeAsync(
            _spec, hr, SpecRuntimeTestSupport.JsonRequest(HttpMethod.Post, $"/api/flex-cap-exceptions/{person}", "{\"year\":2026,\"month\":3}"),
            ListPath, "post");

        AssertException(JsonDocument.Parse(body).RootElement, person, "ACTIVE", 1L, revoked: false);
    }

    /// <summary><b>F (CI).</b> The read: 200, a bare array, matches the committed schema, and lists the one exception just granted.</summary>
    [Fact]
    public async Task Read_Get200_SchemaMatchesRuntime()
    {
        var person = await TransferWriteTests.SeedPersonAsync(_harness.ConnectionString, "STY01", "HK");
        using var hr = TransferWriteTests.LocalHrClient(_factory, Hr, "STY01");
        await SendOkAsync(hr, HttpMethod.Post, $"/api/flex-cap-exceptions/{person}", "{\"year\":2026,\"month\":3}");

        var body = await SpecRuntimeTestSupport.AssertOperationMatchesRuntimeAsync(
            _spec, hr, SpecRuntimeTestSupport.JsonRequest(HttpMethod.Get, $"/api/flex-cap-exceptions/{person}?year=2026&month=3"),
            ListPath, "get");

        var rows = JsonDocument.Parse(body).RootElement;
        Assert.Equal(JsonValueKind.Array, rows.ValueKind);
        AssertException(Assert.Single(rows.EnumerateArray().ToList()), person, "ACTIVE", 1L, revoked: false);
    }

    /// <summary><b>F (CI).</b> The revoke: 200 with <c>If-Match</c> "1", no request body, the body matches the committed schema, and is the same
    /// exception, now REVOKED at version 2, revoked by the LocalHR through HR scope.</summary>
    [Fact]
    public async Task Revoke_Post200_SchemaMatchesRuntime()
    {
        var person = await TransferWriteTests.SeedPersonAsync(_harness.ConnectionString, "STY01", "HK");
        using var hr = TransferWriteTests.LocalHrClient(_factory, Hr, "STY01");
        var granted = JsonDocument.Parse(await SendOkAsync(hr, HttpMethod.Post, $"/api/flex-cap-exceptions/{person}", "{\"year\":2026,\"month\":3}")).RootElement;
        var id = granted.GetProperty("exceptionId").GetGuid();

        var body = await SpecRuntimeTestSupport.AssertOperationMatchesRuntimeAsync(
            _spec, hr, SpecRuntimeTestSupport.JsonRequest(HttpMethod.Post, $"/api/flex-cap-exceptions/{person}/{id}/revoke", null, ifMatchVersion: 1),
            RevokePath, "post");

        var root = JsonDocument.Parse(body).RootElement;
        AssertException(root, person, "REVOKED", 2L, revoked: true);
        Assert.Equal(id, root.GetProperty("exceptionId").GetGuid());
    }

    private static async Task<string> SendOkAsync(HttpClient client, HttpMethod method, string url, string json)
    {
        using var response = await client.SendAsync(SpecRuntimeTestSupport.JsonRequest(method, url, json));
        var body = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode is >= 200 and < 300, $"set-up {method} {url}: expected 2xx, got {(int)response.StatusCode}: {body}");
        return body;
    }

    private static void AssertException(JsonElement e, string person, string status, long version, bool revoked)
    {
        Assert.Equal((person, 2026, 3, status, Hr, "HR_SCOPE", version),
            (e.GetProperty("employeeId").GetString(), e.GetProperty("year").GetInt32(), e.GetProperty("month").GetInt32(),
             e.GetProperty("status").GetString(), e.GetProperty("decidedBy").GetString(), e.GetProperty("decidedVia").GetString(),
             e.GetProperty("version").GetInt64()));
        Assert.Equal(revoked ? Hr : null, e.GetProperty("revokedBy").ValueKind == JsonValueKind.Null ? null : e.GetProperty("revokedBy").GetString());
        Assert.Equal(revoked ? "HR_SCOPE" : null, e.GetProperty("revokedVia").ValueKind == JsonValueKind.Null ? null : e.GetProperty("revokedVia").GetString());
        Assert.Equal(revoked, e.GetProperty("revokedAt").ValueKind != JsonValueKind.Null);
    }
}
