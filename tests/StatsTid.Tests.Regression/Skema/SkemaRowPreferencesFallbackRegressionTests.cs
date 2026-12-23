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

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S72 / TASK-7201 — the R4 regression class (SPRINT-72 R18): the month GET of users WITHOUT a
/// row-preferences container. Their default order is the project code, character by character;
/// <c>projects.sort_order</c> does not order anything (S154 B-1, K2). Two populations exist, and
/// each fallback path is pinned EXPLICITLY:
///
/// <list type="number">
///   <item><b>No selections at all</b> — the `projects` field serves ALL org projects in code
///     order.</item>
///   <item><b>Legacy selections</b> (post-TASK-7200-backfill state:
///     <c>ups.sort_order</c> copied from <c>p.sort_order</c>, duplicates included) — the selected
///     set in code order. The per-user <c>ups.sort_order</c> applies ONLY when the R4 container
///     exists.</item>
/// </list>
///
/// The existing field set (shape + values, the served <c>sortOrder</c> included) is pinned too.
/// </summary>
[Trait("Category", "Docker")]
public sealed class SkemaRowPreferencesFallbackRegressionTests : IAsyncLifetime
{
    private const string DevFallbackSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        _ = _factory.CreateClient(); // boot once
    }

    public async Task DisposeAsync()
    {
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    /// <summary>
    /// Container-less, NO selections: the `projects` field = ALL org active projects in code
    /// order, although the stored numbers say otherwise, and those numbers are served verbatim.
    /// <para><b>Red conditions (S154 RED).</b> Ordering by the stored number serves B, A2, A.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task ContainerLess_NoSelections_ProjectsField_AllOrgProjectsInCodeOrder()
    {
        var orgId = NewOrgId();
        var emp = await SeedEmployeeAsync(orgId);
        // The stored numbers run against the codes.
        var projB = await InsertProjectAsync(orgId, "B-CODE", orgSortOrder: 10);
        var projA = await InsertProjectAsync(orgId, "A-CODE", orgSortOrder: 30);
        var projC = await InsertProjectAsync(orgId, "A2-CODE", orgSortOrder: 20);

        var body = await GetMonthAsync(emp, orgId, 2025, 5);

        var served = body.GetProperty("projects").EnumerateArray().ToList();
        // Code order, character by character: A-CODE, A2-CODE, B-CODE.
        Assert.Equal(new[] { projA, projC, projB },
            served.Select(p => p.GetProperty("projectId").GetGuid()).ToArray());
        Assert.Equal(new[] { 30, 20, 10 },
            served.Select(p => p.GetProperty("sortOrder").GetInt32()).ToArray());
    }

    /// <summary>
    /// Container-less WITH legacy selections (the post-backfill population:
    /// <c>ups.sort_order = p.sort_order</c>, duplicates included): the `projects` field
    /// serves the SELECTED set in code order, although the org and the backfilled numbers both
    /// say otherwise.
    /// <para><b>Red conditions (S154 RED).</b> Ordering by either stored number serves B, A2, A.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task ContainerLess_WithBackfilledSelections_InCodeOrder()
    {
        var orgId = NewOrgId();
        var emp = await SeedEmployeeAsync(orgId);
        var projB = await InsertProjectAsync(orgId, "B-CODE", orgSortOrder: 10);
        var projA = await InsertProjectAsync(orgId, "A-CODE", orgSortOrder: 30);
        var projC = await InsertProjectAsync(orgId, "A2-CODE", orgSortOrder: 20);
        await InsertProjectAsync(orgId, "UNSELECTED", orgSortOrder: 5);

        // The exact post-TASK-7200-backfill state of a legacy user's rows: per-user
        // sort_order copied from the matching projects.sort_order (NO container row).
        await InsertBackfilledSelectionAsync(emp, projB, 10);
        await InsertBackfilledSelectionAsync(emp, projA, 30);
        await InsertBackfilledSelectionAsync(emp, projC, 20);

        var body = await GetMonthAsync(emp, orgId, 2025, 5);

        var served = body.GetProperty("projects").EnumerateArray()
            .Select(p => p.GetProperty("projectId").GetGuid()).ToArray();
        // Code order: A-CODE, A2-CODE, B-CODE.
        Assert.Equal(new[] { projA, projC, projB }, served);

        // And the new fields agree without changing the old one: not configured; visible
        // mirrors the same selected sequence (today's fallback).
        var prefs = body.GetProperty("rowPreferences");
        Assert.False(prefs.GetProperty("configured").GetBoolean());
        Assert.Equal(served, prefs.GetProperty("projects").EnumerateArray()
            .Select(p => p.GetProperty("projectId").GetGuid()).ToArray());
    }

    /// <summary>
    /// Step-5a B2, the container-less half: neither a stored org number changed after the
    /// TASK-7200 backfill nor the backfilled <c>ups.sort_order</c> snapshot orders anything; the
    /// three would each give a different sequence. The configured half (per-user order frozen) is
    /// pinned in <c>SkemaRowPreferencesMonthGetTests</c>.
    /// <para><b>Red conditions (S154 RED).</b> Ordering by the org number serves C, A, B; by the
    /// snapshot B, C, A.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task ContainerLess_NumbersChangedAfterMigration_StillInCodeOrder()
    {
        var orgId = NewOrgId();
        var emp = await SeedEmployeeAsync(orgId);
        var projA = await InsertProjectAsync(orgId, "A-CODE", orgSortOrder: 30);
        var projB = await InsertProjectAsync(orgId, "B-CODE", orgSortOrder: 10);
        var projC = await InsertProjectAsync(orgId, "C-CODE", orgSortOrder: 20);

        // The post-backfill legacy rows: ups.sort_order copied from the ORIGINAL org values.
        await InsertBackfilledSelectionAsync(emp, projA, 30);
        await InsertBackfilledSelectionAsync(emp, projB, 10);
        await InsertBackfilledSelectionAsync(emp, projC, 20);

        // The stored org numbers change afterwards: C, A, B.
        await UpdateOrgSortOrderAsync(projC, 1);
        await UpdateOrgSortOrderAsync(projA, 2);
        await UpdateOrgSortOrderAsync(projB, 3);

        var body = await GetMonthAsync(emp, orgId, 2025, 5);

        var served = body.GetProperty("projects").EnumerateArray().ToList();
        Assert.Equal(new[] { projA, projB, projC },
            served.Select(p => p.GetProperty("projectId").GetGuid()).ToArray());
        // The served sortOrder is still the stored org number.
        Assert.Equal(new[] { 2, 3, 1 },
            served.Select(p => p.GetProperty("sortOrder").GetInt32()).ToArray());

        // The fallback-mode rowPreferences view mirrors the same sequence.
        Assert.Equal(new[] { projA, projB, projC },
            body.GetProperty("rowPreferences").GetProperty("projects").EnumerateArray()
                .Select(p => p.GetProperty("projectId").GetGuid()).ToArray());
    }

    /// <summary>
    /// The container-less month GET still serves the COMPLETE pre-S72 field set with its
    /// established shapes (the S72 fields are purely additive): year/month/daysInMonth,
    /// projects (projectId/projectCode/projectName/sortOrder per item), absenceTypes
    /// (type/label/fullDayOnly per item), entries, absences, workTime, dailyNorm, approval,
    /// employeeDeadline, managerDeadline.
    /// S73 / TASK-7301 (SPRINT-73 R3/R7 — legitimate behavior change, refinement
    /// REFINEMENT-s73-ui-testing-fix-bundle): the absence-type item set gained
    /// <c>fullDayOnly</c> (owner ruling D-A) — the pinned per-item field set was updated to
    /// include it, and the response gained the additive <c>consumptionBasis</c> array.
    /// </summary>
    [Fact]
    public async Task ContainerLess_ExistingFieldSet_IntactAlongsideAdditiveFields()
    {
        var orgId = NewOrgId();
        var emp = await SeedEmployeeAsync(orgId);
        await InsertProjectAsync(orgId, "A-CODE", orgSortOrder: 10);

        var body = await GetMonthAsync(emp, orgId, 2025, 5);

        // Existing scalar/envelope fields.
        Assert.Equal(2025, body.GetProperty("year").GetInt32());
        Assert.Equal(5, body.GetProperty("month").GetInt32());
        Assert.Equal(31, body.GetProperty("daysInMonth").GetInt32());
        Assert.Equal("2025-06-02", body.GetProperty("employeeDeadline").GetString());
        Assert.Equal("2025-06-05", body.GetProperty("managerDeadline").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("approval").ValueKind);

        // Existing per-item shapes.
        var project = body.GetProperty("projects").EnumerateArray().Single();
        Assert.Equal(new[] { "projectId", "projectCode", "projectName", "sortOrder" },
            project.EnumerateObject().Select(p => p.Name).ToArray());
        // S73 / TASK-7301 (R3/R7 — cited above): the item set gained fullDayOnly.
        var absenceType = body.GetProperty("absenceTypes").EnumerateArray().First();
        Assert.Equal(new[] { "type", "label", "fullDayOnly" },
            absenceType.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Empty(body.GetProperty("entries").EnumerateArray());
        Assert.Empty(body.GetProperty("absences").EnumerateArray());
        Assert.Empty(body.GetProperty("workTime").EnumerateArray());
        Assert.Equal(31, body.GetProperty("dailyNorm").EnumerateArray().Count());

        // The four S72 additions exist WITHOUT having displaced anything.
        Assert.True(body.TryGetProperty("rowPreferences", out _));
        Assert.True(body.TryGetProperty("catalogs", out _));
        Assert.True(body.TryGetProperty("boundaryWorkTime", out _));
        Assert.True(body.TryGetProperty("fullDayNormAtMonthEnd", out _));
        // The S73 addition (R3) exists without having displaced anything either.
        Assert.True(body.TryGetProperty("consumptionBasis", out _));
    }

    // ─────────────────────────────── helpers ───────────────────────────────

    private static string NewOrgId() => "S72F" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private async Task<string> SeedEmployeeAsync(string orgId)
    {
        var employeeId = "emp_s72_fb_" + Guid.NewGuid().ToString("N")[..8];
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, employeeId, orgId, "AC", "OK24");
        return employeeId;
    }

    private async Task<JsonElement> GetMonthAsync(string employeeId, string orgId, int year, int month)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", MintEmployeeToken(employeeId, orgId));
        var rsp = await client.GetAsync($"/api/skema/{employeeId}/month?year={year}&month={month}");
        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        return await rsp.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<Guid> InsertProjectAsync(string orgId, string code, int orgSortOrder)
    {
        var result = await ScalarAsync(
            """
            INSERT INTO projects (org_id, project_code, project_name, sort_order, created_by)
            VALUES (@p0, @p1, @p2, @p3, 'test')
            RETURNING project_id
            """, orgId, code, "S72 fallback test " + code, orgSortOrder);
        return (Guid)result!;
    }

    /// <summary>The post-TASK-7200-backfill row shape of a LEGACY selection
    /// (<c>sort_order</c> copied from <c>projects.sort_order</c>; no container row).</summary>
    private async Task InsertBackfilledSelectionAsync(string employeeId, Guid projectId, int backfilledSortOrder)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO user_project_selections (employee_id, project_id, sort_order)
            VALUES (@p0, @p1, @p2)
            """, conn);
        cmd.Parameters.AddWithValue("p0", employeeId);
        cmd.Parameters.AddWithValue("p1", projectId);
        cmd.Parameters.AddWithValue("p2", backfilledSortOrder);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>The post-migration ADMIN REORDER (the B2 trigger): a live org-level
    /// <c>projects.sort_order</c> update, as the project-update endpoint performs.</summary>
    private async Task UpdateOrgSortOrderAsync(Guid projectId, int sortOrder)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "UPDATE projects SET sort_order = @p0 WHERE project_id = @p1", conn);
        cmd.Parameters.AddWithValue("p0", sortOrder);
        cmd.Parameters.AddWithValue("p1", projectId);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<object?> ScalarAsync(string sql, params object[] args)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        for (var i = 0; i < args.Length; i++)
            cmd.Parameters.AddWithValue("p" + i, args[i]);
        return await cmd.ExecuteScalarAsync();
    }

    private static string MintEmployeeToken(string actorId, string orgId)
    {
        var tokenService = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = DevFallbackSigningKey,
            ExpirationMinutes = 60,
        });
        return tokenService.GenerateToken(
            employeeId: actorId,
            name: actorId,
            role: StatsTidRoles.Employee,
            agreementCode: "AC",
            orgId: orgId,
            scopes: new[] { new RoleScope(StatsTidRoles.Employee, orgId, "ORG_ONLY") });
    }
}
