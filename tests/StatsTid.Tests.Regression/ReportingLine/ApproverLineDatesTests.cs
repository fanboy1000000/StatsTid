using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.ReportingLine;

/// <summary>
/// The reporting-line database of <see cref="ReportingLineAuditFixture"/> behind a host whose business date is
/// <see cref="Today"/> (20 March 2026), so that "removed on 20 March" means the same every time the test runs.
/// Past lines are seeded from 1 January 2026; lines that start later are made through the routes.
/// </summary>
public sealed class ApproverLineFixture : IAsyncLifetime
{
    public static readonly DateOnly Today = new(2026, 3, 20);
    public const string Org = ReportingLineAuditFixture.LineOrg;
    public const string OtherOrg = ReportingLineAuditFixture.ActorOrg;

    public ReportingLineAuditFixture Base { get; } = new();
    private WebApplicationFactory<Program> _host = null!;

    public async Task InitializeAsync()
    {
        await Base.InitializeAsync();
        _host = Base.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<TimeProvider>(new FixedTimeProvider(Today))));
        _ = _host.CreateClient();
    }

    public async Task DisposeAsync()
    {
        _host?.Dispose();
        await Base.DisposeAsync();
    }

    /// <summary>The token of <paramref name="tokenFrom"/>, on the host with the fixed date.</summary>
    public HttpClient OnFixedDay(HttpClient tokenFrom)
    {
        var client = _host.CreateClient();
        client.DefaultRequestHeaders.Authorization = tokenFrom.DefaultRequestHeaders.Authorization;
        return client;
    }

    /// <summary>A local administrator of the given organisations (the line organisation when none is given).</summary>
    public HttpClient Admin(string actorId, params string[] orgs) => OnFixedDay(Base.Admin(actorId, orgs));

    public Task SeedPeopleAsync(params string[] ids) => Base.SeedAsync(Org, ids);

    // ── The two routes of each kind of line ──

    public static Task<HttpResponseMessage> AssignAsync(
        HttpClient client, string employeeId, string managerId, string from, (string, string) precondition) =>
        ReportingLineAuditFixture.SendAsync(client, HttpMethod.Post, "/api/admin/reporting-lines",
            new { employeeId, managerId, effectiveFrom = from }, precondition);

    public static Task<HttpResponseMessage> AssignActingAsync(
        HttpClient client, string employeeId, string managerId, string from, (string, string) precondition) =>
        ReportingLineAuditFixture.SendAsync(client, HttpMethod.Post, $"/api/admin/reporting-lines/{employeeId}/acting",
            new { managerId, effectiveFrom = from }, precondition);

    public static async Task RemoveAsync(HttpClient client, string employeeId, long version, bool acting = false) =>
        await ReportingLineAuditFixture.ExpectAsync(HttpStatusCode.NoContent, await ReportingLineAuditFixture.SendAsync(
            client, HttpMethod.Delete, $"/api/admin/reporting-lines/{employeeId}{(acting ? "/acting" : "")}",
            precondition: ReportingLineAuditFixture.IfMatch(version)));

    /// <summary>The 409 of contract K8. <paramref name="danishDate"/> is the same day as the message writes it.</summary>
    public static async Task<JsonElement> ExpectTooEarlyAsync(
        HttpResponseMessage response, string earliestDate, string danishDate)
    {
        await ReportingLineAuditFixture.ExpectAsync(HttpStatusCode.Conflict, response);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
        Assert.Equal("reporting_line_starts_too_early", body.GetProperty("error").GetString());
        Assert.Equal(earliestDate, body.GetProperty("earliestDate").GetString());
        Assert.Equal(
            $"Den tidligere godkender gælder til {danishDate}. Vælg den nye fra {danishDate}; " +
            "den nye tæller med i godkendelsen med det samme. " +
            "Efter en flytning slutter den gamle godkender den dag, flytningen blev gemt.",
            body.GetProperty("message").GetString());
        return body;
    }

    /// <summary>The 409 for a start before the current line's own start (ruling 96).</summary>
    public static async Task<JsonElement> ExpectBeforeCurrentAsync(
        HttpResponseMessage response, string earliestDate, string danishDate)
    {
        await ReportingLineAuditFixture.ExpectAsync(HttpStatusCode.Conflict, response);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
        Assert.Equal("reporting_line_starts_too_early", body.GetProperty("error").GetString());
        Assert.Equal(earliestDate, body.GetProperty("earliestDate").GetString());
        Assert.Equal(
            $"Den nuværende godkender gælder fra {danishDate}. Vælg den nye fra {danishDate}; " +
            "den nye tæller med i godkendelsen med det samme.",
            body.GetProperty("message").GetString());
        return body;
    }

    // ── What is stored ──

    /// <summary>Every line of the person: "KIND manager from..to", ACTING before PRIMARY, then by start.</summary>
    public Task<string> LinesAsync(string employeeId) => ScalarAsync(
        """
        SELECT COALESCE(string_agg(
                   relationship || ' ' || manager_id || ' ' || effective_from::text || '..' ||
                   COALESCE(effective_to::text, 'open'),
                   '; ' ORDER BY relationship, effective_from, manager_id), '')
        FROM reporting_lines WHERE employee_id = @id
        """, employeeId);

    /// <summary>The closing events of the person's lines, as queued: "previous-manager from..to".</summary>
    public Task<string> ClosedEventsAsync(string employeeId) => ScalarAsync(
        """
        SELECT COALESCE(string_agg(
                   (event_payload->>'previousManagerId') || ' ' || (event_payload->>'effectiveFrom') || '..' ||
                   (event_payload->>'effectiveTo'), '; ' ORDER BY event_payload->>'previousManagerId'), '')
        FROM outbox_events
        WHERE stream_id = 'reporting-line-' || @id AND event_type = 'ReportingLineSuperseded'
        """, employeeId);

    /// <summary>"lines | audit rows | queued events" of one person: unchanged means nothing was stored.</summary>
    public async Task<string> StoredAsync(string employeeId) =>
        await LinesAsync(employeeId) + " | " + await ScalarAsync(
            """
            SELECT (SELECT COUNT(*) FROM reporting_line_audit a
                     JOIN reporting_lines l ON l.reporting_line_id = a.reporting_line_id
                    WHERE l.employee_id = @id)::text || ' | ' ||
                   (SELECT COUNT(*) FROM outbox_events WHERE stream_id = 'reporting-line-' || @id)::text
            """, employeeId);

    public async Task<string> ScalarAsync(string sql, object? id = null)
    {
        await using var conn = new NpgsqlConnection(Base.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // literal SQL at every call site; the only value is the @id parameter
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        if (id is not null)
            cmd.Parameters.AddWithValue("id", id);
        return (await cmd.ExecuteScalarAsync())?.ToString() ?? "";
    }
}

/// <summary>
/// S157 / TASK-15703 (QUAL-325; REF criteria 13 and 14; contract K8; ruling 30).
///
/// <para><b>Plain language.</b> A reporting line says who approves whose month. No day may have two approvers of the
/// same kind, and a cancelled future approver must leave nothing behind that blocks today. The business date in
/// every test is 20 March 2026.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class ApproverLineDatesTests : IClassFixture<ApproverLineFixture>
{
    private const string Org = ApproverLineFixture.Org;
    private static readonly (string, string) First = ReportingLineAuditFixture.FirstAssignment;

    private readonly ApproverLineFixture _f;

    public ApproverLineDatesTests(ApproverLineFixture fixture) => _f = fixture;

    private static Task ExpectAsync(HttpStatusCode code, HttpResponseMessage response) =>
        ReportingLineAuditFixture.ExpectAsync(code, response);

    /// <summary>
    /// <b>RED</b> (criterion 13). The person had A, then B from 1 February, and B is removed on 20 March. A new
    /// approver from 1 March or from 19 March is refused with 20 March (the LATEST end, not A's 1 February) and
    /// nothing is stored; from 20 March it is accepted.
    /// <para><b>Red conditions.</b> Today the start is compared with the open line only: "Expected 409, got 201".
    /// Mutations: the earliest end is taken instead of the latest (the date assertion reads 2026-02-01); the end
    /// day itself is refused (the last assignment answers 409).</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task AfterARemoval_ANewApproverBeforeTheEnd_409_AndFromTheEndAccepted()
    {
        const string person = "s157al_p1", a = "s157al_a1", b = "s157al_b1", c = "s157al_c1";
        await _f.SeedPeopleAsync(person, a, b, c);
        await _f.Base.SeedLineAsync(person, a);
        var admin = _f.Admin("s157al_admin1");
        await ExpectAsync(HttpStatusCode.OK, await ApproverLineFixture.AssignAsync(
            admin, person, b, "2026-02-01", ReportingLineAuditFixture.IfMatch(1)));
        await ApproverLineFixture.RemoveAsync(admin, person, version: 2);
        var before = await _f.StoredAsync(person);

        foreach (var from in new[] { "2026-03-01", "2026-03-19" })
            await ApproverLineFixture.ExpectTooEarlyAsync(
                await ApproverLineFixture.AssignAsync(admin, person, c, from, First), "2026-03-20", "20-03-2026");
        Assert.Equal(before, await _f.StoredAsync(person));

        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignAsync(admin, person, c, "2026-03-20", First));
        Assert.Equal(
            $"PRIMARY {a} 2026-01-01..2026-02-01; PRIMARY {b} 2026-02-01..2026-03-20; PRIMARY {c} 2026-03-20..open",
            await _f.LinesAsync(person));
    }

    /// <summary>
    /// <b>RED</b> (criterion 13, the acting kind). The same rule holds between two acting approvers.
    /// <para><b>Red conditions.</b> Today: "Expected 409, got 201". Mutation: the rule is applied to PRIMARY only.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task AfterAnActingRemoval_ANewActingApproverBeforeTheEnd_409()
    {
        const string person = "s157al_p2", a = "s157al_a2", c = "s157al_c2";
        await _f.SeedPeopleAsync(person, a, c);
        await _f.Base.SeedLineAsync(person, a, "ACTING");
        var admin = _f.Admin("s157al_admin2");
        await ApproverLineFixture.RemoveAsync(admin, person, version: 1, acting: true);
        var before = await _f.StoredAsync(person);

        await ApproverLineFixture.ExpectTooEarlyAsync(
            await ApproverLineFixture.AssignActingAsync(admin, person, c, "2026-03-01", First),
            "2026-03-20", "20-03-2026");
        Assert.Equal(before, await _f.StoredAsync(person));

        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignActingAsync(admin, person, c, "2026-03-20", First));
    }

    /// <summary>
    /// <b>GUARD</b> (contract K8: "of the same kind"). A closed acting line does not block an ordinary approver from
    /// an earlier day, and a closed ordinary line does not block an acting one.
    /// <para><b>Red conditions.</b> Mutation M22 (lines of the other kind count): "Expected 201, got 409".</para>
    /// </summary>
    [Fact]
    [Trait("S157", "GUARD")]
    public async Task AClosedLineOfTheOtherKind_DoesNotBlock()
    {
        const string hadActing = "s157al_p3", hadPrimary = "s157al_p4", a = "s157al_a3", c = "s157al_c3";
        await _f.SeedPeopleAsync(hadActing, hadPrimary, a, c);
        await _f.Base.SeedLineAsync(hadActing, a, "ACTING");
        await _f.Base.SeedLineAsync(hadPrimary, a);
        var admin = _f.Admin("s157al_admin3");
        await ApproverLineFixture.RemoveAsync(admin, hadActing, version: 1, acting: true);
        await ApproverLineFixture.RemoveAsync(admin, hadPrimary, version: 1);

        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignAsync(admin, hadActing, c, "2026-03-01", First));
        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignActingAsync(admin, hadPrimary, c, "2026-03-01", First));
    }

    /// <summary>
    /// <b>RED</b> (ruling 96). The person had A until 1 February and has B from that day. A start before B's start
    /// (and before A's end) is refused with the 409 that names B's start, and nothing is stored.
    /// <para><b>Red conditions.</b> Today: "Expected 409, got 400: ... must not be before the current line's
    /// effectiveFrom ...". Mutation: the earliest free day is judged alone and first (the message assertion reads
    /// "Den tidligere godkender").</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task AStartBeforeTheCurrentLinesStart_409NamingThatStart()
    {
        const string person = "s157al_p5", a = "s157al_a5", b = "s157al_b5", c = "s157al_c5";
        await _f.SeedPeopleAsync(person, a, b, c);
        await _f.Base.SeedLineAsync(person, a);
        var admin = _f.Admin("s157al_admin5");
        await ExpectAsync(HttpStatusCode.OK, await ApproverLineFixture.AssignAsync(
            admin, person, b, "2026-02-01", ReportingLineAuditFixture.IfMatch(1)));
        var before = await _f.StoredAsync(person);

        await ApproverLineFixture.ExpectBeforeCurrentAsync(
            await ApproverLineFixture.AssignAsync(
                admin, person, c, "2026-01-15", ReportingLineAuditFixture.IfMatch(2)),
            "2026-02-01", "01-02-2026");
        Assert.Equal(before, await _f.StoredAsync(person));
    }

    /// <summary>
    /// <b>RED</b> (ruling 96), the sequence a person meets. A is replaced by B from 1 April and B is cancelled on
    /// 20 March. C from 20 March is refused with 1 April; C from 1 April is accepted. C was the wrong person, and
    /// the correction is sent today: refused with the day C starts. Sent from that day it is stored: one approver
    /// on every day, and C's line covers no days, in the rows, the events and the audit.
    /// <para><b>Red conditions.</b> Today the correction dated today answers "Expected 409, got 400: ... must not be
    /// before the current line's effectiveFrom ...". Mutations: a start on the current line's own day is refused
    /// ("Expected 200, got 409"); C's line is removed or keeps a day (the lines assertion fails).</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task CorrectingAnApproverWhoHasNotBegun_409WithTheDay_AndAcceptedFromIt()
    {
        const string person = "s157al_p11", a = "s157al_a11", b = "s157al_b11", c = "s157al_c11",
            d = "s157al_d11";
        await _f.SeedPeopleAsync(person, a, b, c, d);
        await _f.Base.SeedLineAsync(person, a);
        var admin = _f.Admin("s157al_admin11");
        await ExpectAsync(HttpStatusCode.OK, await ApproverLineFixture.AssignAsync(
            admin, person, b, "2026-04-01", ReportingLineAuditFixture.IfMatch(1)));
        await ApproverLineFixture.RemoveAsync(admin, person, version: 2);
        await ApproverLineFixture.ExpectTooEarlyAsync(
            await ApproverLineFixture.AssignAsync(admin, person, c, "2026-03-20", First), "2026-04-01", "01-04-2026");
        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignAsync(admin, person, c, "2026-04-01", First));
        var before = await _f.StoredAsync(person);

        await ApproverLineFixture.ExpectBeforeCurrentAsync(
            await ApproverLineFixture.AssignAsync(
                admin, person, d, "2026-03-20", ReportingLineAuditFixture.IfMatch(1)),
            "2026-04-01", "01-04-2026");
        Assert.Equal(before, await _f.StoredAsync(person));

        await ExpectAsync(HttpStatusCode.OK, await ApproverLineFixture.AssignAsync(
            admin, person, d, "2026-04-01", ReportingLineAuditFixture.IfMatch(1)));

        Assert.Equal(
            $"PRIMARY {a} 2026-01-01..2026-04-01; PRIMARY {b} 2026-04-01..2026-04-01; " +
            $"PRIMARY {c} 2026-04-01..2026-04-01; PRIMARY {d} 2026-04-01..open",
            await _f.LinesAsync(person));
        Assert.Equal(
            $"{a} 2026-01-01..2026-04-01; {b} 2026-04-01..2026-04-01; {c} 2026-04-01..2026-04-01",
            await _f.ClosedEventsAsync(person));
        Assert.Equal(
            "ReportingLineAssigned 2026-04-01..open; ReportingLineSuperseded 2026-04-01..2026-04-01",
            await _f.ScalarAsync(
                """
                SELECT string_agg(event_type || ' ' || (details->>'effectiveFrom') || '..' ||
                                  COALESCE(details->>'effectiveTo', 'open'), '; ' ORDER BY event_type)
                FROM audit_projection
                WHERE details->>'employeeId' = @id
                  AND (details->>'managerId' = 's157al_d11' OR details->>'newManagerId' = 's157al_d11')
                """, person));
    }

    /// <summary>
    /// <b>RED</b> (ruling 96, the acting kind). An acting approver from 1 April is corrected today.
    /// <para><b>Red conditions.</b> Today: "Expected 409, got 400". Mutation: the rule is applied to PRIMARY
    /// only.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task CorrectingAnActingApproverWhoHasNotBegun_409WithTheDay_AndAcceptedFromIt()
    {
        const string person = "s157al_p12", c = "s157al_c12", d = "s157al_d12";
        await _f.SeedPeopleAsync(person, c, d);
        var admin = _f.Admin("s157al_admin12");
        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignActingAsync(admin, person, c, "2026-04-01", First));
        var before = await _f.StoredAsync(person);

        await ApproverLineFixture.ExpectBeforeCurrentAsync(
            await ApproverLineFixture.AssignActingAsync(
                admin, person, d, "2026-03-20", ReportingLineAuditFixture.IfMatch(1)),
            "2026-04-01", "01-04-2026");
        Assert.Equal(before, await _f.StoredAsync(person));

        await ExpectAsync(HttpStatusCode.OK, await ApproverLineFixture.AssignActingAsync(
            admin, person, d, "2026-04-01", ReportingLineAuditFixture.IfMatch(1)));
        Assert.Equal(
            $"ACTING {c} 2026-04-01..2026-04-01; ACTING {d} 2026-04-01..open", await _f.LinesAsync(person));
    }

    /// <summary>
    /// <b>RED</b> (ruling 96, the import). One good row and one row dated today for a person whose line starts on
    /// 1 April: the 409 names the person and the day, and nothing of the file is stored. From that day the same file
    /// is accepted.
    /// <para><b>Red conditions.</b> Today: "Expected 409, got 400: ... Import failed ...". Mutation: the import keeps
    /// its 400 for this case.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task AnImportRowBeforeTheCurrentLinesStart_409NamingThePerson_AndStoresNothing()
    {
        const string good = "s157al_p13", bad = "s157al_p14", c = "s157al_c13", d = "s157al_d13";
        await _f.SeedPeopleAsync(good, bad, c, d);
        await ExpectAsync(HttpStatusCode.Created, await ApproverLineFixture.AssignAsync(
            _f.Admin("s157al_admin13"), bad, c, "2026-04-01", First));
        var goodBefore = await _f.StoredAsync(good);
        var badBefore = await _f.StoredAsync(bad);
        var importer = _f.OnFixedDay(_f.Base.GlobalAdmin("s157al_global13"));

        Task<HttpResponseMessage> ImportAsync(string badFrom) => ReportingLineAuditFixture.SendAsync(
            importer, HttpMethod.Post, "/api/admin/reporting-lines/import", new
            {
                organisationId = Org,
                rows = new[]
                {
                    new { employeeId = good, managerId = d, effectiveFrom = "2026-03-20" },
                    new { employeeId = bad, managerId = d, effectiveFrom = badFrom },
                },
            });

        var body = await ApproverLineFixture.ExpectBeforeCurrentAsync(
            await ImportAsync("2026-03-20"), "2026-04-01", "01-04-2026");
        Assert.Equal(bad, body.GetProperty("offendingEmployeeId").GetString());
        Assert.Equal(goodBefore, await _f.StoredAsync(good));
        Assert.Equal(badBefore, await _f.StoredAsync(bad));
        Assert.Equal("0", await _f.ScalarAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE event_type = 'ReportingLineBulkImported' AND actor_id = @id",
            "s157al_global13"));

        await ExpectAsync(HttpStatusCode.OK, await ImportAsync("2026-04-01"));
        Assert.Equal(
            $"PRIMARY {c} 2026-04-01..2026-04-01; PRIMARY {d} 2026-04-01..open", await _f.LinesAsync(bad));
    }

    /// <summary>
    /// <b>GUARD</b> (contract K8: a start BEFORE the earliest free day is refused, the day itself is not). B started
    /// on 1 February, the day A ended; B is replaced the same day.
    /// <para><b>Red conditions.</b> Mutation: the comparison refuses the end day itself (<c>&lt;=</c>):
    /// "Expected 200, got 409".</para>
    /// </summary>
    [Fact]
    [Trait("S157", "GUARD")]
    public async Task AReplacementOnTheDayTheEarlierLineEnded_IsAccepted()
    {
        const string person = "s157al_p6", a = "s157al_a6", b = "s157al_b6", c = "s157al_c6";
        await _f.SeedPeopleAsync(person, a, b, c);
        await _f.Base.SeedLineAsync(person, a);
        var admin = _f.Admin("s157al_admin6");
        await ExpectAsync(HttpStatusCode.OK, await ApproverLineFixture.AssignAsync(
            admin, person, b, "2026-02-01", ReportingLineAuditFixture.IfMatch(1)));

        await ExpectAsync(HttpStatusCode.OK, await ApproverLineFixture.AssignAsync(
            admin, person, c, "2026-02-01", ReportingLineAuditFixture.IfMatch(2)));
    }

    /// <summary>
    /// <b>RED</b> (criterion 13, the import). One good row and one row that starts before an earlier line ended: the
    /// same 409 with <c>offendingEmployeeId</c>, and nothing of the file is stored. With the date moved to the
    /// earliest free day the same file is accepted.
    /// <para><b>Red conditions.</b> Today: "Expected 409, got 200". Mutations: the import answers 400 or 500; the
    /// good row is committed before the bad one is refused (the stored text of the first person changes).</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task AnImportWithOneRowTooEarly_409NamingThePerson_AndStoresNothingOfTheFile()
    {
        const string good = "s157al_p7", bad = "s157al_p8", a = "s157al_a7", c = "s157al_c7";
        await _f.SeedPeopleAsync(good, bad, a, c);
        await _f.Base.SeedLineAsync(bad, a);
        await ApproverLineFixture.RemoveAsync(_f.Admin("s157al_admin7"), bad, version: 1);
        var goodBefore = await _f.StoredAsync(good);
        var badBefore = await _f.StoredAsync(bad);
        var importer = _f.OnFixedDay(_f.Base.GlobalAdmin("s157al_global7"));
        const string batches =
            "SELECT COUNT(*) FROM outbox_events WHERE event_type = 'ReportingLineBulkImported' AND actor_id = @id";

        Task<HttpResponseMessage> ImportAsync(string badFrom) => ReportingLineAuditFixture.SendAsync(
            importer, HttpMethod.Post, "/api/admin/reporting-lines/import", new
            {
                organisationId = Org,
                rows = new[]
                {
                    new { employeeId = good, managerId = c, effectiveFrom = "2026-03-01" },
                    new { employeeId = bad, managerId = c, effectiveFrom = badFrom },
                },
            });

        var body = await ApproverLineFixture.ExpectTooEarlyAsync(
            await ImportAsync("2026-03-01"), "2026-03-20", "20-03-2026");
        Assert.Equal(bad, body.GetProperty("offendingEmployeeId").GetString());
        Assert.Equal(goodBefore, await _f.StoredAsync(good));
        Assert.Equal(badBefore, await _f.StoredAsync(bad));
        Assert.Equal("0", await _f.ScalarAsync(batches, "s157al_global7"));

        await ExpectAsync(HttpStatusCode.OK, await ImportAsync("2026-03-20"));
        Assert.Equal($"PRIMARY {c} 2026-03-01..open", await _f.LinesAsync(good));
    }

    /// <summary>
    /// <b>RED</b> (criterion 14, first part). A line from 1 April is cancelled on 20 March and another approver is
    /// assigned from 20 March: both succeed, and the cancelled line covers no days (it ends on its own start), in
    /// the row and in the event.
    /// <para><b>Red conditions.</b> Today both succeed but the cancelled line ends before it starts:
    /// "Assert.Equal() Failure", actual "... 2026-04-01..2026-03-20". Mutation M21 (lines without days count as
    /// closed lines): the second assignment answers "Expected 201, got 409".</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task ACancelledFutureLine_CoversNoDays_AndDoesNotBlockToday()
    {
        const string person = "s157al_p9", future = "s157al_a9", now = "s157al_c9";
        await _f.SeedPeopleAsync(person, future, now);
        var admin = _f.Admin("s157al_admin9");
        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignAsync(admin, person, future, "2026-04-01", First));
        await ApproverLineFixture.RemoveAsync(admin, person, version: 1);

        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignAsync(admin, person, now, "2026-03-20", First));

        Assert.Equal(
            $"PRIMARY {now} 2026-03-20..open; PRIMARY {future} 2026-04-01..2026-04-01",
            await _f.LinesAsync(person));
        Assert.Equal($"{future} 2026-04-01..2026-04-01", await _f.ClosedEventsAsync(person));
    }

    /// <summary>
    /// <b>RED</b> (criterion 14, second part; ruling 30). A is replaced by B from 1 April, and B is cancelled on
    /// 20 March. A keeps its end, 1 April. A new approver from 20 March or 31 March is refused with a text that
    /// names 1 April and says the new one counts at once; from 1 April it is accepted, and that approver approves
    /// the person's month the same day, 20 March.
    /// <para><b>Red conditions.</b> Today: "Expected 409, got 201". Mutations: the cancellation reopens or moves
    /// A's end (the date or the lines assertion fails); approval starts to look at a line's start day (the approve
    /// answers 403).</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task ACancelledReplacement_TheOldLineHoldsToItsEnd_TheNewOneCountsAtOnce()
    {
        const string person = "s157al_p10", a = "s157al_a10", b = "s157al_b10", c = "s157al_c10";
        await _f.SeedPeopleAsync(person, a, b, c);
        await _f.Base.SeedLineAsync(person, a);
        var admin = _f.Admin("s157al_admin10");
        await ExpectAsync(HttpStatusCode.OK, await ApproverLineFixture.AssignAsync(
            admin, person, b, "2026-04-01", ReportingLineAuditFixture.IfMatch(1)));
        await ApproverLineFixture.RemoveAsync(admin, person, version: 2);
        var before = await _f.StoredAsync(person);

        foreach (var from in new[] { "2026-03-20", "2026-03-31" })
            await ApproverLineFixture.ExpectTooEarlyAsync(
                await ApproverLineFixture.AssignAsync(admin, person, c, from, First), "2026-04-01", "01-04-2026");
        Assert.Equal(before, await _f.StoredAsync(person));

        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignAsync(admin, person, c, "2026-04-01", First));
        Assert.Equal(
            $"PRIMARY {a} 2026-01-01..2026-04-01; PRIMARY {b} 2026-04-01..2026-04-01; PRIMARY {c} 2026-04-01..open",
            await _f.LinesAsync(person));

        var periodId = Guid.NewGuid();
        await _f.ScalarAsync(
            """
            INSERT INTO role_assignments (user_id, role_id, org_id, scope_type, assigned_by)
            VALUES ('s157al_c10', 'LOCAL_LEADER', 'STY02', 'ORG_ONLY', 'TEST');
            INSERT INTO approval_periods (period_id, employee_id, org_id, period_start, period_end, period_type,
                                          status, agreement_code, ok_version, employee_approved_at,
                                          employee_approved_by)
            VALUES (@id, 's157al_p10', 'STY02', '2026-02-01', '2026-02-28', 'MONTHLY',
                    'EMPLOYEE_APPROVED', 'HK', 'OK24', NOW(), 's157al_p10')
            """, periodId);
        var approver = _f.OnFixedDay(_f.Base.Viewer(c, (StatsTidRoles.LocalLeader, Org)));

        await ExpectAsync(HttpStatusCode.OK, await ReportingLineAuditFixture.SendAsync(
            approver, HttpMethod.Post, $"/api/approval/{periodId}/approve",
            precondition: ReportingLineAuditFixture.IfMatch(1)));
        Assert.Equal($"APPROVED|{c}", await _f.ScalarAsync(
            "SELECT status || '|' || approved_by FROM approval_periods WHERE period_id = @id", periodId));
    }
}
