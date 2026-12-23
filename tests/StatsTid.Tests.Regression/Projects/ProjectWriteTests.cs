using System.Net.Http.Json;
using System.Text.Json;

namespace StatsTid.Tests.Regression.Projects;

/// <summary>
/// S154 / TASK-15401-T, criteria B-3 and B-8 (contract K2): a project can be created only on an
/// organisation, and a code that is already used answers 409 instead of failing.
/// </summary>
[Trait("Category", "Docker")]
public sealed class ProjectWriteTests : IClassFixture<ProjectHostFixture>
{
    private readonly ProjectHostFixture _fx;

    public ProjectWriteTests(ProjectHostFixture fx) => _fx = fx;

    /// <summary>
    /// B-3. A global administrator creating on a ministry (MAO) gets 400 with one Danish sentence,
    /// and nothing is stored: no project, no event, no audit row.
    /// <para><b>Red conditions (RED).</b> Today the create answers 201: "Expected: 400, Actual: 201".</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task Create_OnAMinistry_GlobalAdmin_400_AndNothingStored()
    {
        var ministry = await _fx.InsertOrgAsync("MAO");
        var code = ProjectHostFixture.NewId("C");
        using var admin = _fx.GlobalAdmin("p154_gadmin_mao", ministry);

        using var response = await admin.PostAsJsonAsync($"/api/projects/{ministry}",
            new { projectCode = code, projectName = "Paa et ministerium" });

        Assert.Equal(400, (int)response.StatusCode);
        await AssertErrorBodyAsync(response);
        Assert.Equal(0L, await _fx.CountProjectsAsync(ministry));
        Assert.Equal(0L, await _fx.ScalarAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE event_payload::text LIKE '%' || @p0 || '%'", code));
        Assert.Equal(0L, await _fx.ScalarAsync(
            "SELECT COUNT(*) FROM audit_projection WHERE target_org_id = @p0", ministry));
    }

    /// <summary>
    /// B-3 and plan error M4: the access check comes first. A local administrator without access
    /// is refused 403 for a ministry and for an organisation that does not exist, so the 400 tells
    /// them nothing about either. The same administrator creates in their own organisation (201).
    /// <para><b>Red conditions (GUARD).</b> Passes today. Mutation M4: move the organisation check
    /// that answers 400 above the access check; the ministry call then answers 400 where 403 is
    /// expected.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GUARD")]
    public async Task Create_WithoutAccess_403_ForAMinistryAndAnUnknownOrganisation()
    {
        var own = await _fx.InsertOrgAsync();
        var ministry = await _fx.InsertOrgAsync("MAO");
        using var admin = _fx.LocalAdmin(own);
        var body = new { projectCode = ProjectHostFixture.NewId("C"), projectName = "Naegtet" };

        using var onMinistry = await admin.PostAsJsonAsync($"/api/projects/{ministry}", body);
        Assert.Equal(403, (int)onMinistry.StatusCode);
        using var onUnknown = await admin.PostAsJsonAsync($"/api/projects/{ProjectHostFixture.NewId("NONE")}", body);
        Assert.Equal(403, (int)onUnknown.StatusCode);
        Assert.Equal(0L, await _fx.CountProjectsAsync(ministry));

        using var inOwn = await admin.PostAsJsonAsync($"/api/projects/{own}", body);
        Assert.Equal(201, (int)inOwn.StatusCode);
    }

    /// <summary>
    /// B-8. A code already used in the organisation answers 409, also when the project that has it
    /// is deactivated. The first project is untouched and nothing is recorded. The same code in
    /// another organisation is free (201).
    /// <para><b>Red conditions (RED).</b> Today the unique key fails: the create answers 500 or
    /// throws <c>23505</c> into the test, where 409 is expected.</para>
    /// </summary>
    [Theory]
    [Trait("S154", "RED")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Create_UsedCode_409_AndNothingStored(bool existingIsActive)
    {
        var org = await _fx.InsertOrgAsync();
        var other = await _fx.InsertOrgAsync();
        var existing = await _fx.InsertProjectAsync(org, "USED-1", "Foerste", 4, existingIsActive);
        using var admin = _fx.GlobalAdmin("p154_gadmin_409", org);
        var body = new { projectCode = "USED-1", projectName = "Anden" };

        using var response = await admin.PostAsJsonAsync($"/api/projects/{org}", body);

        Assert.Equal(409, (int)response.StatusCode);
        await AssertErrorBodyAsync(response);
        Assert.Equal(1L, await _fx.CountProjectsAsync(org));
        Assert.Equal(("Foerste", 4, existingIsActive), await _fx.ReadProjectAsync(existing));
        Assert.Equal(0L, await _fx.ScalarAsync(
            "SELECT COUNT(*) FROM audit_projection WHERE target_org_id = @p0", org));

        using var elsewhere = await admin.PostAsJsonAsync($"/api/projects/{other}", body);
        Assert.Equal(201, (int)elsewhere.StatusCode);
    }

    /// <summary>K2: the body of a 400 or 409 is <c>{ error }</c>, a sentence the page shows as it is.</summary>
    private static async Task AssertErrorBodyAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var member = Assert.Single(body.EnumerateObject().ToList());
        Assert.Equal("error", member.Name);
        Assert.False(string.IsNullOrWhiteSpace(member.Value.GetString()));
    }
}
