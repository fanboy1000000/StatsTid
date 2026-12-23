using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Payroll;
using static StatsTid.Tests.Regression.Projects.ProjectHostFixture;

namespace StatsTid.Tests.Regression.Projects;

/// <summary>
/// S154 / TASK-15401-T, criteria B-5, B-6, B-7 and C-5 (contract K2): every change to a project
/// gives one event and one audit row in the project's organisation, written with the change or not
/// at all, and visible only to HR of that organisation.
/// </summary>
[Trait("Category", "Docker")]
public sealed class ProjectAuditTests : IClassFixture<ProjectHostFixture>
{
    private readonly ProjectHostFixture _fx;

    public ProjectAuditTests(ProjectHostFixture fx) => _fx = fx;

    /// <summary>
    /// B-5 and plan error M31. Create, rename and deactivate each give exactly one event on
    /// <c>project-{id}</c> and one audit row with the names before and after. The actor is a global
    /// administrator who belongs to ANOTHER organisation: the row is the project's organisation's,
    /// and the actor's organisation is the actor's own.
    /// <para><b>Red conditions (RED).</b> Today nothing is recorded: after the create the audit row
    /// list is empty where one row is expected. Mutation M31: file the row under the actor's
    /// organisation; the target organisation assertion fails.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task CreateRenameDeactivate_EachGiveOneEventAndOneRow_InTheProjectsOrganisation()
    {
        var org = await _fx.InsertOrgAsync();
        var actorOrg = await _fx.InsertOrgAsync();
        using var admin = _fx.GlobalAdmin("p154_gadmin_trail", actorOrg);
        var code = NewId("C");

        using var create = await admin.PostAsJsonAsync($"/api/projects/{org}",
            new { projectCode = code, projectName = "Foer" });
        Assert.Equal(201, (int)create.StatusCode);
        var id = (await create.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("projectId").GetGuid();
        await AssertTrailAsync(id, org, actorOrg, code, ("ProjectCreated", null, "Foer"));

        using var rename = await admin.PutAsJsonAsync($"/api/projects/{org}/{id}", new { projectName = "Efter" });
        Assert.Equal(200, (int)rename.StatusCode);
        await AssertTrailAsync(id, org, actorOrg, code,
            ("ProjectCreated", null, "Foer"), ("ProjectRenamed", "Foer", "Efter"));

        using var delete = await admin.DeleteAsync($"/api/projects/{org}/{id}");
        Assert.Equal(204, (int)delete.StatusCode);
        await AssertTrailAsync(id, org, actorOrg, code,
            ("ProjectCreated", null, "Foer"), ("ProjectRenamed", "Foer", "Efter"),
            ("ProjectDeactivated", "Efter", "Efter"));
    }

    /// <summary>
    /// Plan error M3. A rename to the name the project already has answers 200 and a repeated
    /// deactivation 204, and neither records anything.
    /// <para><b>Red conditions (GUARD).</b> Passes today, which records nothing at all. Mutation
    /// M3: record a rename to the same name; the event and row counts are then 1, not 0.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GUARD")]
    public async Task UnchangedNameAndRepeatedDeactivation_RecordNothing()
    {
        var org = await _fx.InsertOrgAsync();
        var active = await _fx.InsertProjectAsync(org, NewId("C"), "Samme");
        var inactive = await _fx.InsertProjectAsync(org, NewId("C"), "Lukket", active: false);
        using var admin = _fx.GlobalAdmin("p154_gadmin_noop", org);

        using var rename = await admin.PutAsJsonAsync($"/api/projects/{org}/{active}", new { projectName = "Samme" });
        Assert.Equal(200, (int)rename.StatusCode);
        using var delete = await admin.DeleteAsync($"/api/projects/{org}/{inactive}");
        Assert.Equal(204, (int)delete.StatusCode);

        Assert.Empty(await _fx.ProjectAuditRowsAsync(active, org));
        Assert.Empty(await _fx.ProjectAuditRowsAsync(inactive, org));
        Assert.Empty(await _fx.ProjectEventsAsync(active));
        Assert.Empty(await _fx.ProjectEventsAsync(inactive));
    }

    /// <summary>
    /// B-7. A rename or deactivation of another organisation's project through one's own address
    /// answers the 404 of an unknown id, and records nothing under either organisation.
    /// <para><b>Red conditions (GUARD).</b> Passes today, which records nothing at all. Mutation:
    /// write the event and row before the organisation-bound read has found the project; a row or
    /// event then exists.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GUARD")]
    public async Task AnotherOrganisationsProject_404_AndRecordsNothing()
    {
        var own = await _fx.InsertOrgAsync();
        var foreign = await _fx.InsertOrgAsync();
        var theirs = await _fx.InsertProjectAsync(foreign, NewId("C"), "Deres");
        using var admin = _fx.LocalAdmin(own);

        using var rename = await admin.PutAsJsonAsync($"/api/projects/{own}/{theirs}", new { projectName = "Taget" });
        Assert.Equal(404, (int)rename.StatusCode);
        using var delete = await admin.DeleteAsync($"/api/projects/{own}/{theirs}");
        Assert.Equal(404, (int)delete.StatusCode);

        Assert.Empty(await _fx.ProjectAuditRowsAsync(theirs, foreign));
        Assert.Empty(await _fx.ProjectAuditRowsAsync(theirs, own));
        Assert.Empty(await _fx.ProjectEventsAsync(theirs));
        Assert.Equal(("Deres", 0, true), await _fx.ReadProjectAsync(theirs));
    }

    /// <summary>
    /// B-6. A trigger refuses the audit row for this test's organisation only. The write then
    /// fails, the project is as it was, and no event is queued.
    /// <para><b>Red conditions (RED).</b> Today no audit row is written, so the write succeeds:
    /// the project was created, renamed or deactivated although the audit table refuses the
    /// row.</para>
    /// </summary>
    [Theory]
    [Trait("S154", "RED")]
    [InlineData("create")]
    [InlineData("rename")]
    [InlineData("deactivate")]
    public async Task AuditRowRefused_TheProjectIsNotChanged(string write)
    {
        var org = await _fx.InsertOrgAsync();
        var code = NewId("C");
        var existing = write == "create" ? (Guid?)null : await _fx.InsertProjectAsync(org, code, "Uroert", 3);
        await RefuseAuditRowsForAsync(org);
        using var admin = _fx.GlobalAdmin("p154_gadmin_fault", org);

        var status = await TrySendAsync(() => write switch
        {
            "create" => admin.PostAsJsonAsync($"/api/projects/{org}", new { projectCode = code, projectName = "Ny" }),
            "rename" => admin.PutAsJsonAsync($"/api/projects/{org}/{existing}", new { projectName = "Omdoebt" }),
            _ => admin.DeleteAsync($"/api/projects/{org}/{existing}"),
        });

        if (existing is { } id)
        {
            Assert.Equal(("Uroert", 3, true), await _fx.ReadProjectAsync(id));
            Assert.Empty(await _fx.ProjectEventsAsync(id));
        }
        else
        {
            Assert.Equal(0L, await _fx.CountProjectsAsync(org));
            Assert.Equal(0L, await _fx.ScalarAsync(
                "SELECT COUNT(*) FROM outbox_events WHERE event_payload::text LIKE '%' || @p0 || '%'", code));
        }
        Assert.False(status is >= 200 and < 300, $"the {write} answered {status} although its audit row was refused.");
    }

    /// <summary>
    /// Plan error M2. Two renames of one project at once give one unbroken chain of names: the
    /// second row's name before is the first row's name after. The overlap is forced: the test
    /// holds the project's row locked until both requests are waiting for it.
    /// <para><b>Red conditions (RED).</b> Today no rows are written: 2 audit rows expected, 0
    /// found. Mutation M2: read the old name on a separate connection, without the lock; both rows
    /// then say the name before was "N0".</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task TwoRenamesAtOnce_GiveOneUnbrokenChain()
    {
        var org = await _fx.InsertOrgAsync();
        var id = await _fx.InsertProjectAsync(org, NewId("C"), "N0");
        using var first = _fx.GlobalAdmin("p154_gadmin_race1", org);
        using var second = _fx.GlobalAdmin("p154_gadmin_race2", org);

        await using var side = new NpgsqlConnection(_fx.ConnectionString);
        await side.OpenAsync();
        await using var sideTx = await side.BeginTransactionAsync();
        await using (var batch = new NpgsqlBatch(side, sideTx))
        {
            var lockRow = new NpgsqlBatchCommand("SELECT 1 FROM projects WHERE project_id = @id FOR UPDATE");
            lockRow.Parameters.AddWithValue("id", id);
            batch.BatchCommands.Add(lockRow);
            await batch.ExecuteNonQueryAsync();
        }

        var renameA = first.PutAsJsonAsync($"/api/projects/{org}/{id}", new { projectName = "NA" });
        var renameB = second.PutAsJsonAsync($"/api/projects/{org}/{id}", new { projectName = "NB" });

        var bothWaiting = await PriorMonthExportRaceTests.WaitUntilAsync(
            async () => (long)(await _fx.ScalarAsync(
                """
                SELECT COUNT(*) FROM pg_stat_activity
                WHERE pid <> pg_backend_pid() AND datname = current_database()
                  AND wait_event_type = 'Lock' AND query ILIKE '%projects%'
                """))! >= 2,
            TimeSpan.FromSeconds(30),
            () => renameA.IsCompleted || renameB.IsCompleted);
        await sideTx.RollbackAsync(); // let both go, whatever was seen
        Assert.True(bothWaiting, "both renames should have been seen waiting on the locked project row within 30 s.");

        using var responseA = await renameA;
        using var responseB = await renameB;
        Assert.Equal(200, (int)responseA.StatusCode);
        Assert.Equal(200, (int)responseB.StatusCode);

        var rows = await _fx.ProjectAuditRowsAsync(id, org);
        Assert.Equal(2, rows.Count);
        var links = rows.Select(r => (Before: Text(r.Details, "nameBefore"), After: Text(r.Details, "nameAfter"))).ToList();
        var start = Assert.Single(links, l => l.Before == "N0");
        var next = Assert.Single(links, l => l.Before == start.After);
        Assert.Equal((await _fx.ReadProjectAsync(id)).Name, next.After);
        Assert.Equal(new[] { "NA", "NB" }, links.Select(l => l.After).OrderBy(n => n, StringComparer.Ordinal).ToArray());
    }

    /// <summary>
    /// C-5 for projects. HR in the project's organisation sees the new row on the audit page. HR
    /// in the actor's organisation does not, and nor does a person who is HR in one organisation
    /// and only leader in the project's.
    /// <para><b>Red conditions (RED).</b> Today no row exists, so the control fails: HR in the
    /// right organisation sees 0 rows where 1 is expected. Mutation M31: file the row under the
    /// actor's organisation; HR there sees it.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task AuditPage_ShowsTheRowToHrOfTheProjectsOrganisationOnly()
    {
        var org = await _fx.InsertOrgAsync();
        var actorOrg = await _fx.InsertOrgAsync();
        var otherOrg = await _fx.InsertOrgAsync();
        using var admin = _fx.GlobalAdmin("p154_gadmin_c5", actorOrg);
        using var create = await admin.PostAsJsonAsync($"/api/projects/{org}",
            new { projectCode = NewId("C"), projectName = "Synlig" });
        Assert.Equal(201, (int)create.StatusCode);
        var id = (await create.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("projectId").GetGuid();

        using var rightHr = _fx.Hr(org);
        Assert.Equal(1, await CountOnAuditPageAsync(rightHr, id));

        using var actorOrgHr = _fx.Hr(actorOrg);
        Assert.Equal(0, await CountOnAuditPageAsync(actorOrgHr, id));
        using var hrElsewhereLeaderHere = _fx.Client(NewId("mix_"), StatsTidRoles.LocalHR, otherOrg,
            new RoleScope(StatsTidRoles.LocalHR, otherOrg, "ORG_ONLY"),
            new RoleScope(StatsTidRoles.LocalLeader, org, "ORG_ONLY"));
        Assert.Equal(0, await CountOnAuditPageAsync(hrElsewhereLeaderHere, id));
    }

    // ── helpers ──

    private async Task AssertTrailAsync(
        Guid id, string org, string actorOrg, string code,
        params (string Type, string? Before, string After)[] expected)
    {
        var rows = await _fx.ProjectAuditRowsAsync(id, org);
        Assert.Equal(expected.Select(e => e.Type), rows.Select(r => r.EventType));
        var events = await _fx.ProjectEventsAsync(id);
        Assert.Equal(expected.Select(e => e.Type), events.Select(e => e.EventType));

        for (var i = 0; i < expected.Length; i++)
        {
            var (_, before, after) = expected[i];
            var row = rows[i];
            Assert.Equal("TENANT_TARGETED", row.VisibilityScope);
            Assert.Equal(org, row.TargetOrgId);
            Assert.Equal("p154_gadmin_trail", row.ActorId);
            Assert.Equal(actorOrg, row.ActorPrimaryOrgId);
            Assert.Equal(id.ToString(), Text(row.Details, "projectId"));
            Assert.Equal(code, Text(row.Details, "projectCode"));
            Assert.Equal(before, Text(row.Details, "nameBefore"));
            Assert.Equal(after, Text(row.Details, "nameAfter"));
            Assert.Equal(before, Text(events[i].Payload, "nameBefore"));
            Assert.Equal(after, Text(events[i].Payload, "nameAfter"));
        }
    }

    private static async Task<int> CountOnAuditPageAsync(HttpClient client, Guid projectId)
    {
        using var response = await client.GetAsync("/api/admin/audit?eventTypes=ProjectCreated&pageSize=200");
        Assert.Equal(200, (int)response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("rows").EnumerateArray()
            .Count(r => r.GetProperty("details").GetString()!.Contains(projectId.ToString()));
    }

    private async Task RefuseAuditRowsForAsync(string org)
    {
        // org is a generated id (letters and digits), so it is safe as a literal; a trigger's WHEN takes no parameter.
        var name = "s154_refuse_" + org.ToLowerInvariant();
        await _fx.ExecAsync(
            $"CREATE FUNCTION {name}() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 's154 injected fault'; END $$");
        await _fx.ExecAsync(
            $"CREATE TRIGGER {name} BEFORE INSERT ON audit_projection FOR EACH ROW WHEN (NEW.target_org_id = '{org}') EXECUTE FUNCTION {name}()");
    }

    /// <summary>The status, or null when the test host let the unhandled error through as an exception.</summary>
    private static async Task<int?> TrySendAsync(Func<Task<HttpResponseMessage>> send)
    {
        try
        {
            using var response = await send();
            return (int)response.StatusCode;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
