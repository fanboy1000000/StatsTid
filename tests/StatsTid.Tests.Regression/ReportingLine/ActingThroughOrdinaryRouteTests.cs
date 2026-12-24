using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.ReportingLine;

/// <summary>
/// S155 / TASK-15502-T (SEC-083; REF D-5; plan contract K3).
///
/// <para><b>Plain language.</b> An acting manager approves instead of the ordinary one, and only an administrator
/// may appoint one, through the acting route. The ordinary "assign approver" route is open to HR, so it must
/// accept only the ordinary kind. The order is: access (403), then the value (400), then the version header
/// (428).</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class ActingThroughOrdinaryRouteTests : IClassFixture<ReportingLineAuditFixture>
{
    private const string Route = "/api/admin/reporting-lines";

    private const string Refusal =
        "Only PRIMARY can be assigned here; an acting manager is appointed through the acting route";

    private const string NothingWritten = "lines=0 lineAudit=0 projection=0 outbox=0 events=0";

    private readonly ReportingLineAuditFixture _fx;

    public ActingThroughOrdinaryRouteTests(ReportingLineAuditFixture fx) => _fx = fx;

    /// <summary>
    /// <b>RED.</b> Anything but missing, empty or exactly PRIMARY is refused with 400 and nothing is written; the
    /// same caller's PRIMARY request then succeeds (control: the refusal was about the value, and the count of
    /// written rows can see a write).
    /// <para><b>Red conditions.</b> Today the route stores what it is given. <c>ACTING</c> (HR and local
    /// administrator): "Expected 400, got 201". Whitespace only: "Expected 400, got 201" (today it is read as
    /// PRIMARY). <c>BOGUS</c> and lower-case <c>primary</c>: the database's relationship check is not caught, so
    /// either "Expected 400, got 500" or "the request threw ...".</para>
    /// </summary>
    [Theory]
    [Trait("S155", "RED")]
    [InlineData("hracting", "HR", "ACTING")]
    [InlineData("laacting", "ADMIN", "ACTING")]
    [InlineData("unknown", "HR", "BOGUS")]
    [InlineData("lower", "HR", "primary")]
    [InlineData("blank", "HR", "  ")]
    public async Task OtherValue_400_NothingWritten(string key, string role, string value)
    {
        var w = await WorldAsync(key, role);

        var refused = await AssignAsync(w.Client, w, value, ReportingLineAuditFixture.FirstAssignment);
        await AssertRefusalAsync(refused);
        Assert.Equal(NothingWritten, await WrittenAsync(w));

        var control = await AssignAsync(w.Client, w, "PRIMARY", ReportingLineAuditFixture.FirstAssignment);
        await ReportingLineAuditFixture.ExpectAsync(HttpStatusCode.Created, control);
        Assert.NotEqual(NothingWritten, await WrittenAsync(w));
    }

    /// <summary>
    /// <b>RED.</b> The value is judged before the version header: a refused value without one is 400, not 428.
    /// <para><b>Red conditions.</b> Today the header is read first: "Expected 400, got 428".</para>
    /// </summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task OtherValue_WithoutVersionHeader_400_Not428()
    {
        var w = await WorldAsync("noheader", "HR");

        var refused = await AssignAsync(w.Client, w, "ACTING", precondition: null);

        await AssertRefusalAsync(refused);
        Assert.Equal(NothingWritten, await WrittenAsync(w));
    }

    /// <summary>
    /// <b>GUARD.</b> Access is judged before the value: an HR user of another organisation gets 403, not the
    /// value's 400. The HR user of the person's organisation can assign (control).
    /// <para><b>Red conditions.</b> Mutation: the value check moved above the access check. The outsider then
    /// gets "Expected 403, got 400".</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task OtherValue_WithoutAccess_403_BeforeTheValue()
    {
        var w = await WorldAsync("outsider", "HR");
        const string otherOrg = "S155AC_outsider_other";
        await RegressionSeed.SeedEmployeeAsync(_fx.ConnectionString, "s155ac_outsider_hr2", otherOrg, "HK");
        var outsider = _fx.Viewer("s155ac_outsider_hr2", (StatsTidRoles.LocalHR, otherOrg));

        var refused = await AssignAsync(outsider, w, "ACTING", ReportingLineAuditFixture.FirstAssignment);
        await ReportingLineAuditFixture.ExpectAsync(HttpStatusCode.Forbidden, refused);
        Assert.Equal(NothingWritten, await WrittenAsync(w));

        var control = await AssignAsync(w.Client, w, "PRIMARY", ReportingLineAuditFixture.FirstAssignment);
        await ReportingLineAuditFixture.ExpectAsync(HttpStatusCode.Created, control);
    }

    /// <summary>
    /// <b>GUARD.</b> Missing, empty and exactly PRIMARY all assign an ordinary approver.
    /// <para><b>Red conditions.</b> Mutation: the check accepts only the literal <c>PRIMARY</c>. Missing and empty
    /// then give "Expected 201, got 400".</para>
    /// </summary>
    [Theory]
    [Trait("S155", "GUARD")]
    [InlineData("omitted", null)]
    [InlineData("empty", "")]
    [InlineData("primary", "PRIMARY")]
    public async Task AcceptedValue_201_PrimaryLine(string key, string? value)
    {
        var w = await WorldAsync("ok" + key, "HR");

        var response = await AssignAsync(w.Client, w, value, ReportingLineAuditFixture.FirstAssignment);

        await ReportingLineAuditFixture.ExpectAsync(HttpStatusCode.Created, response);
        Assert.Equal("PRIMARY", await RelationshipsAsync(w));
    }

    /// <summary>
    /// <b>GUARD.</b> An accepted value still needs the version header: 428.
    /// <para><b>Red conditions.</b> Mutation: the header check dropped or skipped for PRIMARY.</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task AcceptedValue_WithoutVersionHeader_428()
    {
        var w = await WorldAsync("ok428", "HR");

        var response = await AssignAsync(w.Client, w, "PRIMARY", precondition: null);

        await ReportingLineAuditFixture.ExpectAsync(HttpStatusCode.PreconditionRequired, response);
        Assert.Equal(NothingWritten, await WrittenAsync(w));
    }

    /// <summary>
    /// <b>GUARD.</b> The acting manager's own route still works for an administrator.
    /// <para><b>Red conditions.</b> Mutation: the refusal of ACTING put in the shared assignment code instead of
    /// the ordinary route: "Expected 201, got 400".</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task ActingRoute_Administrator_201_ActingLine()
    {
        var w = await WorldAsync("actroute", "ADMIN");

        var response = await ReportingLineAuditFixture.SendAsync(
            w.Client, HttpMethod.Post, $"{Route}/{w.Person}/acting",
            new { managerId = w.Manager, effectiveFrom = "2026-12-01" },
            ReportingLineAuditFixture.FirstAssignment);

        await ReportingLineAuditFixture.ExpectAsync(HttpStatusCode.Created, response);
        Assert.Equal("ACTING", await RelationshipsAsync(w));
    }

    // ── Support ──

    private sealed record World(string Person, string Manager, string ActorId, HttpClient Client);

    /// <summary>An organisation of the test's own with a person, a manager and the acting person.</summary>
    private async Task<World> WorldAsync(string key, string role)
    {
        var org = $"S155AC_{key}";
        var person = $"s155ac_{key}_emp";
        var manager = $"s155ac_{key}_mgr";
        var actor = $"s155ac_{key}_actor";
        foreach (var id in new[] { person, manager })
            await RegressionSeed.SeedEmployeeAsync(_fx.ConnectionString, id, org, "HK");
        var client = role == "ADMIN"
            ? _fx.Viewer(actor, (StatsTidRoles.LocalAdmin, org))
            : _fx.Viewer(actor, (StatsTidRoles.LocalHR, org));
        return new World(person, manager, actor, client);
    }

    /// <summary>Posts to the ordinary route; a null <paramref name="value"/> leaves the member out.</summary>
    private static async Task<HttpResponseMessage> AssignAsync(
        HttpClient client, World w, string? value, (string, string)? precondition)
    {
        var body = new Dictionary<string, object>
        {
            ["employeeId"] = w.Person,
            ["managerId"] = w.Manager,
            ["effectiveFrom"] = "2026-12-01",
        };
        if (value is not null)
            body["relationship"] = value;
        try
        {
            return await ReportingLineAuditFixture.SendAsync(client, HttpMethod.Post, Route, body, precondition);
        }
        catch (Exception ex)
        {
            // The test host can hand an unhandled server error to the caller instead of a 500.
            Assert.Fail($"the request threw {ex.GetType().Name}: {ex.Message}");
            throw;
        }
    }

    private static async Task AssertRefusalAsync(HttpResponseMessage response)
    {
        await ReportingLineAuditFixture.ExpectAsync(HttpStatusCode.BadRequest, response);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(Refusal, body.GetProperty("error").GetString());
    }

    /// <summary>Everything an assignment writes, for this person and this acting user.</summary>
    private Task<string> WrittenAsync(World w) => ScalarAsync(
        """
        SELECT 'lines=' || (SELECT COUNT(*) FROM reporting_lines WHERE employee_id = @emp) ||
               ' lineAudit=' || (SELECT COUNT(*) FROM reporting_line_audit WHERE actor_id = @actor) ||
               ' projection=' || (SELECT COUNT(*) FROM audit_projection WHERE actor_id = @actor) ||
               ' outbox=' || (SELECT COUNT(*) FROM outbox_events WHERE stream_id = 'reporting-line-' || @emp) ||
               ' events=' || (SELECT COUNT(*) FROM events WHERE stream_id = 'reporting-line-' || @emp)
        """, w);

    private Task<string> RelationshipsAsync(World w) => ScalarAsync(
        "SELECT string_agg(relationship, ',') FROM reporting_lines WHERE employee_id = @emp AND effective_to IS NULL",
        w);

    private async Task<string> ScalarAsync(string sql, World w)
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // hardcoded literals at the call sites; the values are parameters
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        cmd.Parameters.AddWithValue("emp", w.Person);
        cmd.Parameters.AddWithValue("actor", w.ActorId);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }
}
