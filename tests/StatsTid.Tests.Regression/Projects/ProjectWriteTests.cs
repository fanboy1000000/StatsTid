using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using StatsTid.Tests.Regression.Payroll;
using static StatsTid.Tests.Regression.Projects.ProjectHostFixture;

namespace StatsTid.Tests.Regression.Projects;

/// <summary>
/// S154 / TASK-15401-T, criteria B-3 and B-8 (contract K2): a project can be created only on an
/// organisation, and a code that is already used answers 409 instead of failing. TASK-15414
/// (rulings/5a-w1.md, points 4 and 5): a code or name that is null, empty or only blanks answers
/// 400 with <c>{ error }</c>, after the access check and before the ministry check and the 404. A
/// missing member stays refused by the framework's binding, because both are required in the request
/// types (so the generated client types keep them mandatory).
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

    /// <summary>
    /// A create whose code or name is null, empty or only blanks answers 400 with one
    /// Danish sentence to an administrator who has access, and stores nothing.
    /// <para><b>Red conditions (RED).</b> Before the check exists: empty and blanks answer
    /// "Expected: 400, Actual: 201"; null answers "Expected: 400, Actual: 500" (or the unhandled
    /// error reaches the test).</para>
    /// </summary>
    [Theory]
    [Trait("S154", "RED")]
    [InlineData("projectCode", "null")]
    [InlineData("projectCode", "empty")]
    [InlineData("projectCode", "blanks")]
    [InlineData("projectName", "null")]
    [InlineData("projectName", "empty")]
    [InlineData("projectName", "blanks")]
    public async Task Create_BlankCodeOrName_400_AndNothingStored(string field, string kind)
    {
        var org = await _fx.InsertOrgAsync();
        using var admin = _fx.LocalAdmin(org);

        using var response = await admin.PostAsJsonAsync($"/api/projects/{org}", CreateBody(field, kind));

        Assert.Equal(400, (int)response.StatusCode);
        await AssertErrorBodyAsync(response, "Projektet skal have");
        await AssertNothingCreatedAsync(org);
    }

    /// <summary>
    /// A rename to a name that is null, empty or only blanks answers 400 with one Danish
    /// sentence, and the project is as it was: no event, no audit row.
    /// <para><b>Red conditions (RED).</b> Before the check exists: empty and blanks answer
    /// "Expected: 400, Actual: 200"; null answers "Expected: 400, Actual: 500" (or the unhandled
    /// error reaches the test).</para>
    /// </summary>
    [Theory]
    [Trait("S154", "RED")]
    [InlineData("null")]
    [InlineData("empty")]
    [InlineData("blanks")]
    public async Task Rename_BlankName_400_AndNothingChanged(string kind)
    {
        var org = await _fx.InsertOrgAsync();
        var id = await _fx.InsertProjectAsync(org, NewId("C"), "Uroert");
        using var admin = _fx.LocalAdmin(org);

        using var response = await admin.PutAsJsonAsync($"/api/projects/{org}/{id}", RenameBody(kind));

        Assert.Equal(400, (int)response.StatusCode);
        await AssertErrorBodyAsync(response, "Projektet skal have");
        await AssertUntouchedAsync(org, id);
    }

    /// <summary>
    /// A missing member is refused with 400 by the framework's binding, before the access check, and
    /// nothing is stored: a create by the organisation's administrator or by another's, and a
    /// rename.
    /// <para><b>Red conditions (GUARD).</b> Mutation: remove <c>required</c> from the member and
    /// check it in the handler; the outsider then gets "Expected: 400, Actual: 403".</para>
    /// </summary>
    [Theory]
    [Trait("S154", "GUARD")]
    [InlineData("create", "projectCode", false)]
    [InlineData("create", "projectName", false)]
    [InlineData("rename", "projectName", false)]
    [InlineData("create", "projectCode", true)]
    [InlineData("create", "projectName", true)]
    [InlineData("rename", "projectName", true)]
    public async Task MissingMember_400_AndNothingStored(string write, string field, bool outsider)
    {
        var org = await _fx.InsertOrgAsync();
        var elsewhere = await _fx.InsertOrgAsync();
        var id = await _fx.InsertProjectAsync(org, NewId("C"), "Uroert");
        using var admin = _fx.LocalAdmin(outsider ? elsewhere : org);

        var status = await StatusOfAsync(() => write == "create"
            ? admin.PostAsJsonAsync($"/api/projects/{org}", CreateBody(field, "missing"))
            : admin.PutAsJsonAsync($"/api/projects/{org}/{id}", RenameBody("missing")));

        Assert.Equal(400, status);
        Assert.Equal(1L, await _fx.CountProjectsAsync(org));
        Assert.Equal(("Uroert", 0, true), await _fx.ReadProjectAsync(id));
        Assert.Equal(0L, await CountEventsNamingAsync(org));
        Assert.Equal(0L, await CountAuditRowsAsync(org));
    }

    /// <summary>
    /// The blank-value 400 comes before the ministry check: a blank name on a ministry gets the same
    /// sentence as a blank name on an organisation, not the ministry's sentence. The wording is not
    /// pinned.
    /// <para><b>Red conditions (RED).</b> Before the check exists, the create on the organisation
    /// answers "Expected: 400, Actual: 201". Mutation: check the blank value below the ministry
    /// check; the two sentences for a blank name then differ.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task BlankValue_OnAMinistry_GetsTheBlankValueAnswer()
    {
        var org = await _fx.InsertOrgAsync();
        var ministry = await _fx.InsertOrgAsync("MAO");
        using var admin = _fx.GlobalAdmin("p154_gadmin_order_mao", ministry);

        var onOrganisation = await ErrorOf400Async(
            await admin.PostAsJsonAsync($"/api/projects/{org}", CreateBody("projectName", "blanks")));
        var onMinistry = await ErrorOf400Async(
            await admin.PostAsJsonAsync($"/api/projects/{ministry}", CreateBody("projectName", "blanks")));
        var validOnMinistry = await ErrorOf400Async(
            await admin.PostAsJsonAsync($"/api/projects/{ministry}", new { projectCode = NewId("C"), projectName = "Navn" }));

        Assert.Equal(onOrganisation, onMinistry);
        Assert.NotEqual(validOnMinistry, onMinistry);
        await AssertNothingCreatedAsync(org);
        await AssertNothingCreatedAsync(ministry);
    }

    /// <summary>
    /// The blank-value 400 comes before the 404 for an unknown project. The control is a valid name
    /// on the same unknown id, which answers 404.
    /// <para><b>Red conditions (RED).</b> Before the check exists: "Expected: 400, Actual: 404".
    /// Mutation: check the blank value after the project is looked up.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task BlankName_ForAnUnknownProject_400_Not404()
    {
        var org = await _fx.InsertOrgAsync();
        var unknown = Guid.NewGuid();
        using var admin = _fx.LocalAdmin(org);

        using var blank = await admin.PutAsJsonAsync($"/api/projects/{org}/{unknown}", RenameBody("blanks"));
        Assert.Equal(400, (int)blank.StatusCode);
        await AssertErrorBodyAsync(blank);

        using var valid = await admin.PutAsJsonAsync($"/api/projects/{org}/{unknown}", new { projectName = "Navn" });
        Assert.Equal(404, (int)valid.StatusCode);
    }

    /// <summary>
    /// Without access, a null, empty or blank code or name is 403 as any other body.
    /// <para><b>Red conditions (GUARD).</b> Passes before the 400 exists. Mutation: answer the
    /// blank-value 400 above the access check; "Expected: 403, Actual: 400".</para>
    /// </summary>
    [Theory]
    [Trait("S154", "GUARD")]
    [InlineData("projectCode", "null")]
    [InlineData("projectCode", "empty")]
    [InlineData("projectCode", "blanks")]
    [InlineData("projectName", "null")]
    [InlineData("projectName", "empty")]
    [InlineData("projectName", "blanks")]
    public async Task BlankValue_WithoutAccess_403(string field, string kind)
        => await AssertRefusedWithoutAccessAsync(field, kind);

    /// <summary>
    /// A valid name with blanks around it is stored as sent, by a create and by a rename: in the
    /// project, its event and its audit row. This pins what is stored today; the ruling adds no
    /// trimming.
    /// <para><b>Red conditions (GUARD).</b> Mutation: trim the name before storing it; the stored
    /// name is then "Navn" where "  Navn  " is expected.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GUARD")]
    public async Task NameWithBlanksAround_IsStoredAsSent()
    {
        var org = await _fx.InsertOrgAsync();
        using var admin = _fx.LocalAdmin(org);

        using var create = await admin.PostAsJsonAsync($"/api/projects/{org}",
            new { projectCode = NewId("C"), projectName = "  Navn  " });
        Assert.Equal(201, (int)create.StatusCode);
        var id = (await create.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("projectId").GetGuid();
        Assert.Equal("  Navn  ", (await _fx.ReadProjectAsync(id)).Name);

        using var rename = await admin.PutAsJsonAsync($"/api/projects/{org}/{id}", new { projectName = " Nyt navn " });
        Assert.Equal(200, (int)rename.StatusCode);
        Assert.Equal(" Nyt navn ", (await _fx.ReadProjectAsync(id)).Name);

        var after = new[] { "  Navn  ", " Nyt navn " };
        Assert.Equal(after, (await _fx.ProjectEventsAsync(id)).Select(e => Text(e.Payload, "nameAfter")!).ToArray());
        Assert.Equal(after, (await _fx.ProjectAuditRowsAsync(id, org)).Select(r => Text(r.Details, "nameAfter")!).ToArray());
    }

    /// <summary>
    /// A refused used code leaves no event in the outbox. The control is the same code in another
    /// organisation, which queues one.
    /// <para><b>Red conditions (GUARD).</b> Mutation: record the event and row before looking at
    /// the insert's result, and commit before answering 409; "Expected: 0, Actual: 1".</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GUARD")]
    public async Task Create_UsedCode_LeavesNoEvent()
    {
        var org = await _fx.InsertOrgAsync();
        var other = await _fx.InsertOrgAsync();
        await _fx.InsertProjectAsync(org, "USED-2", "Foerste");
        using var admin = _fx.GlobalAdmin("p154_gadmin_noevent", org);
        var body = new { projectCode = "USED-2", projectName = "Anden" };

        using var refused = await admin.PostAsJsonAsync($"/api/projects/{org}", body);
        Assert.Equal(409, (int)refused.StatusCode);
        Assert.Equal(0L, await CountEventsNamingAsync(org));

        using var elsewhere = await admin.PostAsJsonAsync($"/api/projects/{other}", body);
        Assert.Equal(201, (int)elsewhere.StatusCode);
        Assert.Equal(1L, await CountEventsNamingAsync(other));
    }

    /// <summary>
    /// Two creates of one code at once give one project, one 201 and one 409, with one event and
    /// one audit row. The overlap is forced: the test holds a lock that stops inserts but not reads
    /// until both requests are waiting to insert.
    /// <para><b>Red conditions (GUARD).</b> Mutation: look for the code with a SELECT and then
    /// insert without <c>ON CONFLICT</c>; both find it free, and the loser answers 500 (or throws
    /// <c>23505</c> into the test) where 409 is expected.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GUARD")]
    public async Task TwoCreatesOfOneCodeAtOnce_GiveOneProjectAndOne409()
    {
        var org = await _fx.InsertOrgAsync();
        using var first = _fx.GlobalAdmin("p154_gadmin_twice1", org);
        using var second = _fx.GlobalAdmin("p154_gadmin_twice2", org);

        await using var side = new NpgsqlConnection(_fx.ConnectionString);
        await side.OpenAsync();
        await using var sideTx = await side.BeginTransactionAsync();
        await using (var batch = new NpgsqlBatch(side, sideTx))
        {
            batch.BatchCommands.Add(new NpgsqlBatchCommand("LOCK TABLE projects IN SHARE MODE"));
            await batch.ExecuteNonQueryAsync();
        }

        var createA = first.PostAsJsonAsync($"/api/projects/{org}", new { projectCode = "TWICE", projectName = "A" });
        var createB = second.PostAsJsonAsync($"/api/projects/{org}", new { projectCode = "TWICE", projectName = "B" });

        var bothWaiting = await PriorMonthExportRaceTests.WaitUntilAsync(
            async () => (long)(await _fx.ScalarAsync(
                """
                SELECT COUNT(*) FROM pg_stat_activity
                WHERE pid <> pg_backend_pid() AND datname = current_database()
                  AND wait_event_type = 'Lock' AND query ILIKE '%INSERT INTO projects%'
                """))! >= 2,
            TimeSpan.FromSeconds(30),
            () => createA.IsCompleted || createB.IsCompleted);
        await sideTx.RollbackAsync(); // let both go, whatever was seen
        Assert.True(bothWaiting, "both creates should have been seen waiting to insert within 30 s.");

        using var responseA = await createA;
        using var responseB = await createB;
        Assert.Equal(new[] { 201, 409 },
            new[] { (int)responseA.StatusCode, (int)responseB.StatusCode }.OrderBy(s => s).ToArray());
        await AssertErrorBodyAsync((int)responseA.StatusCode == 409 ? responseA : responseB);
        Assert.Equal(1L, await _fx.CountProjectsAsync(org));
        Assert.Equal(1L, await CountEventsNamingAsync(org));
        Assert.Equal(1L, await CountAuditRowsAsync(org));
    }

    // ── helpers ──

    /// <summary>The status, also when the test host lets the binding's refusal through as an
    /// exception.</summary>
    private static async Task<int> StatusOfAsync(Func<Task<HttpResponseMessage>> send)
    {
        try
        {
            using var response = await send();
            return (int)response.StatusCode;
        }
        catch (Microsoft.AspNetCore.Http.BadHttpRequestException refusal)
        {
            return refusal.StatusCode;
        }
    }

    private static async Task<string> ErrorOf400Async(HttpResponseMessage response)
    {
        using (response)
        {
            Assert.Equal(400, (int)response.StatusCode);
            await AssertErrorBodyAsync(response);
            return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString()!;
        }
    }

    /// <summary>A create body with one member made missing, null, empty or blank.</summary>
    private static Dictionary<string, string?> CreateBody(string field, string kind)
    {
        var body = new Dictionary<string, string?> { ["projectCode"] = NewId("C"), ["projectName"] = "Navn" };
        if (kind == "missing")
            body.Remove(field);
        else
            body[field] = kind switch { "null" => null, "empty" => "", "blanks" => "   ", _ => throw new ArgumentException(kind) };
        return body;
    }

    private static Dictionary<string, string?> RenameBody(string kind)
    {
        var body = CreateBody("projectName", kind);
        body.Remove("projectCode");
        return body;
    }

    /// <summary>Create and rename are refused to another organisation's administrator, and nothing
    /// changes; the control is the organisation's own administrator doing both.</summary>
    private async Task AssertRefusedWithoutAccessAsync(string field, string kind)
    {
        var org = await _fx.InsertOrgAsync();
        var elsewhere = await _fx.InsertOrgAsync();
        var id = await _fx.InsertProjectAsync(org, NewId("C"), "Uroert");
        using var outsider = _fx.LocalAdmin(elsewhere);

        using var create = await outsider.PostAsJsonAsync($"/api/projects/{org}", CreateBody(field, kind));
        Assert.Equal(403, (int)create.StatusCode);
        if (field == "projectName")
        {
            using var rename = await outsider.PutAsJsonAsync($"/api/projects/{org}/{id}", RenameBody(kind));
            Assert.Equal(403, (int)rename.StatusCode);
        }
        Assert.Equal(1L, await _fx.CountProjectsAsync(org));
        Assert.Equal("Uroert", (await _fx.ReadProjectAsync(id)).Name);
        Assert.Equal(0L, await CountEventsNamingAsync(org));
        Assert.Equal(0L, await CountAuditRowsAsync(org));

        using var admin = _fx.LocalAdmin(org);
        using var created = await admin.PostAsJsonAsync($"/api/projects/{org}",
            new { projectCode = NewId("C"), projectName = "Tilladt" });
        Assert.Equal(201, (int)created.StatusCode);
        using var renamed = await admin.PutAsJsonAsync($"/api/projects/{org}/{id}", new { projectName = "Omdoebt" });
        Assert.Equal(200, (int)renamed.StatusCode);
    }

    private async Task AssertNothingCreatedAsync(string org)
    {
        Assert.Equal(0L, await _fx.CountProjectsAsync(org));
        Assert.Equal(0L, await CountEventsNamingAsync(org));
        Assert.Equal(0L, await CountAuditRowsAsync(org));
    }

    private async Task AssertUntouchedAsync(string org, Guid id)
    {
        Assert.Equal(("Uroert", 0, true), await _fx.ReadProjectAsync(id));
        Assert.Empty(await _fx.ProjectEventsAsync(id));
        Assert.Equal(0L, await CountAuditRowsAsync(org));
    }

    /// <summary>Events whose payload names the organisation; its id is unique to one test.</summary>
    private async Task<long> CountEventsNamingAsync(string org)
        => (long)(await _fx.ScalarAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE event_payload::text LIKE '%' || @p0 || '%'", org))!;

    private async Task<long> CountAuditRowsAsync(string org)
        => (long)(await _fx.ScalarAsync("SELECT COUNT(*) FROM audit_projection WHERE target_org_id = @p0", org))!;

    /// <summary>K2: the body of a 400 or 409 is <c>{ error }</c>, a sentence the page shows as it is.</summary>
    private static async Task AssertErrorBodyAsync(HttpResponseMessage response, string expectedText = "")
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var member = Assert.Single(body.EnumerateObject().ToList());
        Assert.Equal("error", member.Name);
        Assert.False(string.IsNullOrWhiteSpace(member.Value.GetString()));
        Assert.Contains(expectedText, member.Value.GetString());
    }
}
