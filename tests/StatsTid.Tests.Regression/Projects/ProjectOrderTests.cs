using System.Net.Http.Json;
using System.Text.Json;
using StatsTid.Auth;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.TestSupport;
using static StatsTid.Tests.Regression.Projects.ProjectHostFixture;

namespace StatsTid.Tests.Regression.Projects;

/// <summary>
/// The column is given the Danish ICU sorting rule in this class's own database. The databases
/// used locally and in CI sort like "C" by default, so only this makes a read that leaves the rule
/// to the database visibly wrong.
/// </summary>
public sealed class CollatedProjectHostFixture : ProjectHostFixture
{
    protected override async Task PrepareSchemaAsync()
        => await ExecAsync("""ALTER TABLE projects ALTER COLUMN project_code TYPE text COLLATE "da-x-icu" """);
}

/// <summary>
/// S154 / TASK-15401-T, criterion B-1 (contract K2) and plan error M1: projects are listed in
/// project_code order, character by character (COLLATE "C"), whatever sorting rule the database
/// was made with and whatever <c>sort_order</c> says.
///
/// <para><b>Red conditions (RED), all tests.</b> Today the stored number decides: the codes come
/// back B, a, Z1, AE, AA1 where AA1, AE, B, Z1, a is expected. Mutation M1: order by project_code
/// without <c>COLLATE "C"</c>; the column's Danish rule then gives a, AE, B, Z1, AA1.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class ProjectOrderTests : IClassFixture<CollatedProjectHostFixture>
{
    private static readonly string[] CharacterOrder = { "AA1", "AE", "B", "Z1", "a" };

    private readonly CollatedProjectHostFixture _fx;

    public ProjectOrderTests(CollatedProjectHostFixture fx) => _fx = fx;

    /// <summary>The project page's list.</summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task List_IsInCharacterOrderOfTheCode()
    {
        var org = await SeedProjectsAsync();
        using var admin = _fx.GlobalAdmin("p154_gadmin_order", org);

        Assert.Equal(CharacterOrder, Codes(await admin.GetFromJsonAsync<JsonElement>($"/api/projects/{org}")));
    }

    /// <summary>The list an employee chooses from.</summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task AvailableList_IsInCharacterOrderOfTheCode()
    {
        var org = await SeedProjectsAsync();
        using var admin = _fx.GlobalAdmin("p154_gadmin_order", org);

        Assert.Equal(CharacterOrder,
            Codes(await admin.GetFromJsonAsync<JsonElement>($"/api/projects/{org}/available")));
    }

    /// <summary>An employee with no rows of their own: the month page's default order.</summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task MonthDefaultOrder_WithoutSelections_IsInCharacterOrderOfTheCode()
    {
        var org = await SeedProjectsAsync();
        var employee = await SeedEmployeeAsync(org);

        Assert.Equal(CharacterOrder, await MonthProjectCodesAsync(employee, org));
    }

    /// <summary>An employee with selections but no order of their own: the same default order.</summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task MonthDefaultOrder_WithSelections_IsInCharacterOrderOfTheCode()
    {
        var org = await SeedProjectsAsync();
        var employee = await SeedEmployeeAsync(org);
        await _fx.ExecAsync(
            """
            INSERT INTO user_project_selections (employee_id, project_id, sort_order)
            SELECT @p0, project_id, sort_order FROM projects WHERE org_id = @p1
            """, employee, org);

        Assert.Equal(CharacterOrder, await MonthProjectCodesAsync(employee, org));
    }

    /// <summary>
    /// TASK-15414 (rulings/5a-w1.md, point 5). In the employee's own order, projects at the same
    /// position follow the code character by character. AA1 has a later position than the other
    /// four, so it comes last: that shows the employee's own order is the one read.
    /// <para><b>Red conditions (GUARD).</b> Mutation: drop <c>COLLATE "C"</c> from the tiebreak of
    /// the own-order read; the column's Danish rule gives a, AE, B, Z1, AA1.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GUARD")]
    public async Task MonthOwnOrder_AtTheSamePosition_IsInCharacterOrderOfTheCode()
    {
        var org = await SeedProjectsAsync();
        var employee = await SeedEmployeeAsync(org);
        await _fx.ExecAsync("INSERT INTO user_skema_preferences (employee_id) VALUES (@p0)", employee);
        await _fx.ExecAsync(
            """
            INSERT INTO user_project_selections (employee_id, project_id, sort_order)
            SELECT @p0, project_id, CASE WHEN project_code = 'AA1' THEN 1 ELSE 0 END
            FROM projects WHERE org_id = @p1
            """, employee, org);

        Assert.Equal(new[] { "AE", "B", "Z1", "a", "AA1" }, await MonthProjectCodesAsync(employee, org));
    }

    // ── helpers ──

    /// <summary>Five projects whose stored numbers disagree with their codes, after asserting that
    /// the column's rule and "C" really sort these codes differently.</summary>
    private async Task<string> SeedProjectsAsync()
    {
        Assert.Equal("da-x-icu", await _fx.ScalarAsync(
            """
            SELECT collation_name::text FROM information_schema.columns
            WHERE table_name = 'projects' AND column_name = 'project_code'
            """));
        const string sorted = """
            SELECT string_agg(c, ' ' ORDER BY c COLLATE "{0}")
            FROM unnest(ARRAY['B', 'a', 'AA1', 'Z1', 'AE']) AS t(c)
            """;
        Assert.Equal("a AE B Z1 AA1", await _fx.ScalarAsync(sorted.Replace("{0}", "da-x-icu")));
        Assert.Equal("AA1 AE B Z1 a", await _fx.ScalarAsync(sorted.Replace("{0}", "C")));

        var org = await _fx.InsertOrgAsync();
        var number = 1;
        foreach (var code in new[] { "B", "a", "Z1", "AE", "AA1" })
            await _fx.InsertProjectAsync(org, code, "Projekt " + code, number++);
        return org;
    }

    private async Task<string> SeedEmployeeAsync(string org)
    {
        var employee = NewId("emp_p154_");
        await RegressionSeed.SeedEmployeeAsync(_fx.ConnectionString, employee, org, "AC", "OK24");
        return employee;
    }

    private async Task<string[]> MonthProjectCodesAsync(string employee, string org)
    {
        using var client = _fx.Client(employee, StatsTidRoles.Employee, org,
            new RoleScope(StatsTidRoles.Employee, org, "ORG_ONLY"));
        var body = await client.GetFromJsonAsync<JsonElement>($"/api/skema/{employee}/month?year=2025&month=5");
        return Codes(body.GetProperty("projects"));
    }

    private static string[] Codes(JsonElement projects)
        => projects.EnumerateArray().Select(p => p.GetProperty("projectCode").GetString()!).ToArray();
}
