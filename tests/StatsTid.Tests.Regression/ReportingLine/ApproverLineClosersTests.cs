using System.Net;

namespace StatsTid.Tests.Regression.ReportingLine;

/// <summary>
/// S157 / TASK-15703 (QUAL-325; REF criterion 15; contract K8: "All its callers get it").
///
/// <para><b>Plain language.</b> An approver can be chosen from a later day. Whatever closes such a line before that
/// day — removing it, moving the person, deactivating the person, removing a manager — must leave a line that
/// covers no days: it ends on the day it was to start. The business date in every test is 20 March 2026; the
/// future lines start on 1 April.</para>
///
/// <para><b>Red conditions</b> (the closing tests; the ruling-68 test states its own): today each operation succeeds but stores the end 2026-03-20, before the
/// start: "Assert.Equal() Failure", actual "... 2026-04-01..2026-03-20". Mutation M23 (the end is corrected in one
/// route instead of in the repository's two closing methods): every test whose route was not corrected stays red.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class ApproverLineClosersTests : IClassFixture<ApproverLineFixture>
{
    private const string Org = ApproverLineFixture.Org;
    private const string OtherOrg = ApproverLineFixture.OtherOrg;
    private const string Zero = "2026-04-01..2026-04-01";
    private static readonly (string, string) First = ReportingLineAuditFixture.FirstAssignment;

    private readonly ApproverLineFixture _f;

    public ApproverLineClosersTests(ApproverLineFixture fixture) => _f = fixture;

    private static Task ExpectAsync(HttpStatusCode code, HttpResponseMessage response) =>
        ReportingLineAuditFixture.ExpectAsync(code, response);

    /// <summary>An ordinary and an acting approver, both from 1 April.</summary>
    private static async Task FutureLinesAsync(HttpClient admin, string person, string primary, string acting)
    {
        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignAsync(admin, person, primary, "2026-04-01", First));
        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignActingAsync(admin, person, acting, "2026-04-01", First));
    }

    /// <summary><b>RED.</b> Removal of a future acting line (the ordinary kind is in
    /// <see cref="ApproverLineDatesTests"/>).</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task RemovingAFutureActingLine_LeavesALineThatCoversNoDays()
    {
        const string person = "s157ac_p1", acting = "s157ac_v1";
        await _f.SeedPeopleAsync(person, acting);
        var admin = _f.Admin("s157ac_admin1");
        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignActingAsync(admin, person, acting, "2026-04-01", First));

        await ApproverLineFixture.RemoveAsync(admin, person, version: 1, acting: true);

        Assert.Equal($"ACTING {acting} {Zero}", await _f.LinesAsync(person));
        Assert.Equal($"{acting} {Zero}", await _f.ClosedEventsAsync(person));
    }

    /// <summary><b>RED.</b> The person is moved to another organisation; both future lines are closed.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task MovingAPersonWithFutureLines_Succeeds_AndTheLinesCoverNoDays()
    {
        const string person = "s157ac_p2", primary = "s157ac_a2", acting = "s157ac_v2";
        await _f.SeedPeopleAsync(person, primary, acting);
        var admin = _f.Admin("s157ac_admin2", Org, OtherOrg);
        await FutureLinesAsync(admin, person, primary, acting);

        var moved = await ReportingLineAuditFixture.SendAsync(
            admin, HttpMethod.Put, $"/api/admin/users/{person}", new { primaryOrgId = OtherOrg },
            ReportingLineAuditFixture.IfMatch(1));

        await ExpectAsync(HttpStatusCode.OK, moved);
        Assert.Equal($"ACTING {acting} {Zero}; PRIMARY {primary} {Zero}", await _f.LinesAsync(person));
        Assert.Equal($"{primary} {Zero}; {acting} {Zero}", await _f.ClosedEventsAsync(person));
    }

    /// <summary><b>RED.</b> The person is deactivated through the removal route, which closes their own lines.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task DeactivatingAPersonWithFutureLines_Succeeds_AndTheLinesCoverNoDays()
    {
        const string person = "s157ac_p3", primary = "s157ac_a3", acting = "s157ac_v3";
        await _f.SeedPeopleAsync(person, primary, acting);
        var admin = _f.Admin("s157ac_admin3");
        await FutureLinesAsync(admin, person, primary, acting);

        await ExpectAsync(HttpStatusCode.OK, await ReportingLineAuditFixture.SendAsync(
            admin, HttpMethod.Post, $"/api/admin/reporting-lines/{person}/remove", new { }));

        Assert.Equal("false", await _f.ScalarAsync(
            "SELECT CASE WHEN is_active THEN 'true' ELSE 'false' END FROM users WHERE user_id = @id", person));
        Assert.Equal($"ACTING {acting} {Zero}; PRIMARY {primary} {Zero}", await _f.LinesAsync(person));
        Assert.Equal($"{primary} {Zero}; {acting} {Zero}", await _f.ClosedEventsAsync(person));
    }

    /// <summary>
    /// <b>RED.</b> A manager is removed who has a future approver of their own and is somebody's future acting
    /// approver. A report whose ordinary line already runs is moved to the replacement on 20 March.
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task RemovingAManagerWithFutureLines_Succeeds_AndTheFutureLinesCoverNoDays()
    {
        const string manager = "s157ac_m4", above = "s157ac_a4", report = "s157ac_r4",
            covered = "s157ac_s4", replacement = "s157ac_x4";
        await _f.SeedPeopleAsync(manager, above, report, covered, replacement);
        await _f.Base.SeedLineAsync(report, manager);
        var admin = _f.Admin("s157ac_admin4");
        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignAsync(admin, manager, above, "2026-04-01", First));
        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignActingAsync(admin, covered, manager, "2026-04-01", First));

        await ExpectAsync(HttpStatusCode.OK, await ReportingLineAuditFixture.SendAsync(
            admin, HttpMethod.Post, $"/api/admin/reporting-lines/{manager}/remove",
            new { replacements = new Dictionary<string, string> { [report] = replacement } }));

        Assert.Equal($"PRIMARY {above} {Zero}", await _f.LinesAsync(manager));
        Assert.Equal($"ACTING {manager} {Zero}", await _f.LinesAsync(covered));
        Assert.Equal($"{manager} {Zero}", await _f.ClosedEventsAsync(covered));
        Assert.Equal(
            $"PRIMARY {manager} 2026-01-01..2026-03-20; PRIMARY {replacement} 2026-03-20..open",
            await _f.LinesAsync(report));
    }

    /// <summary>
    /// <b>RED</b> (ruling 68). A manager is removed while one report's ordinary line to them starts on 1 April: the
    /// removal succeeds, that line ends on its own start and the replacement starts on 1 April, in the rows, the
    /// events and the audit. Control: a report whose line already runs gets the replacement from today.
    /// <para><b>Red conditions.</b> Mutations: the replacement is dated today, before the line it replaces (the
    /// removal does not answer 200); every replacement takes the replaced line's start (the control's lines assertion fails); the
    /// later date is used for the row only (the event or audit assertion fails).</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task RemovingAManagerWhoseReportsLineStartsLater_TheReplacementStartsWithIt()
    {
        const string manager = "s157ac_m5", later = "s157ac_r5", running = "s157ac_s5",
            replacement = "s157ac_x5";
        await _f.SeedPeopleAsync(manager, later, running, replacement);
        await _f.Base.SeedLineAsync(running, manager);
        var admin = _f.Admin("s157ac_admin5");
        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignAsync(admin, later, manager, "2026-04-01", First));

        await ExpectAsync(HttpStatusCode.OK, await ReportingLineAuditFixture.SendAsync(
            admin, HttpMethod.Post, $"/api/admin/reporting-lines/{manager}/remove",
            new
            {
                replacements = new Dictionary<string, string> { [later] = replacement, [running] = replacement },
            }));

        Assert.Equal(
            $"PRIMARY {manager} {Zero}; PRIMARY {replacement} 2026-04-01..open", await _f.LinesAsync(later));
        Assert.Equal(
            $"PRIMARY {manager} 2026-01-01..2026-03-20; PRIMARY {replacement} 2026-03-20..open",
            await _f.LinesAsync(running));

        Assert.Equal($"{manager} {Zero}", await _f.ClosedEventsAsync(later));
        Assert.Equal($"{manager} 2026-01-01..2026-03-20", await _f.ClosedEventsAsync(running));

        // The replacement's assignment, as queued and as the audit page holds it. The later report's first
        // assignment (to the removed manager) is the other row of each, told apart by the manager.
        const string assigned =
            """
            SELECT event_payload->>'effectiveFrom' FROM outbox_events
            WHERE stream_id = 'reporting-line-' || @id AND event_type = 'ReportingLineAssigned'
              AND event_payload->>'managerId' = 's157ac_x5'
            """;
        Assert.Equal("2026-04-01", await _f.ScalarAsync(assigned, later));
        Assert.Equal("2026-03-20", await _f.ScalarAsync(assigned, running));

        const string audited =
            """
            SELECT string_agg(event_type || ' ' || (details->>'effectiveFrom') || '..' ||
                              COALESCE(details->>'effectiveTo', 'open'), '; ' ORDER BY event_type)
            FROM audit_projection
            WHERE details->>'employeeId' = @id
              AND (details->>'managerId' = 's157ac_x5' OR details->>'newManagerId' = 's157ac_x5')
            """;
        Assert.Equal(
            "ReportingLineAssigned 2026-04-01..open; ReportingLineSuperseded 2026-04-01..2026-04-01",
            await _f.ScalarAsync(audited, later));
        Assert.Equal(
            "ReportingLineAssigned 2026-03-20..open; ReportingLineSuperseded 2026-01-01..2026-03-20",
            await _f.ScalarAsync(audited, running));
    }

    /// <summary>
    /// <b>GUARD</b> (contract K8: the earliest free day is taken from the person's lines, in any organisation).
    /// The person is moved on 20 March, so the line in the old organisation ends that day. A new approver in the new
    /// organisation from 1 March is refused with 20 March and nothing is stored; from 20 March it is accepted.
    /// <para><b>Red conditions.</b> Mutation: the search for the earliest free day looks only in the new
    /// organisation: "Expected 409, got 201".</para>
    /// </summary>
    [Fact]
    [Trait("S157", "GUARD")]
    public async Task AfterAMove_ANewApproverInTheNewOrganisation_CannotStartBeforeTheDayOfTheMove()
    {
        const string person = "s157ac_p6", old = "s157ac_a6", next = "s157ac_c6";
        await _f.SeedPeopleAsync(person, old);
        await _f.Base.SeedAsync(OtherOrg, next);
        await _f.Base.SeedLineAsync(person, old);
        var admin = _f.Admin("s157ac_admin6", Org, OtherOrg);
        await ExpectAsync(HttpStatusCode.OK, await ReportingLineAuditFixture.SendAsync(
            admin, HttpMethod.Put, $"/api/admin/users/{person}", new { primaryOrgId = OtherOrg },
            ReportingLineAuditFixture.IfMatch(1)));
        var before = await _f.StoredAsync(person);

        await ApproverLineFixture.ExpectTooEarlyAsync(
            await ApproverLineFixture.AssignAsync(admin, person, next, "2026-03-01", First),
            "2026-03-20", "20-03-2026");
        Assert.Equal(before, await _f.StoredAsync(person));

        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignAsync(admin, person, next, "2026-03-20", First));
        Assert.Equal(
            $"PRIMARY {old} 2026-01-01..2026-03-20; PRIMARY {next} 2026-03-20..open", await _f.LinesAsync(person));
    }

    // ── A running approver with a scheduled replacement (ruling 109 c) ──

    private const string Cut = "2026-01-01..2026-03-20";

    /// <summary>Both kinds: an approver since 1 January, and a replacement scheduled from 1 April.</summary>
    private async Task ScheduledReplacementsAsync(
        HttpClient admin, string person, string primary, string nextPrimary, string acting, string nextActing)
    {
        await _f.Base.SeedLineAsync(person, primary);
        await _f.Base.SeedLineAsync(person, acting, "ACTING");
        await ExpectAsync(HttpStatusCode.OK, await ApproverLineFixture.AssignAsync(
            admin, person, nextPrimary, "2026-04-01", ReportingLineAuditFixture.IfMatch(1)));
        await ExpectAsync(HttpStatusCode.OK, await ApproverLineFixture.AssignActingAsync(
            admin, person, nextActing, "2026-04-01", ReportingLineAuditFixture.IfMatch(1)));
    }

    /// <summary>The closing events of the person's lines: "previous from..to > next vVersion", by approver and version.</summary>
    private Task<string> ClosingEventsAsync(string person) => _f.ScalarAsync(
        """
        SELECT string_agg(
                   (event_payload->>'previousManagerId') || ' ' || (event_payload->>'effectiveFrom') || '..' ||
                   (event_payload->>'effectiveTo') || ' > ' || COALESCE(event_payload->>'newManagerId', 'nobody') ||
                   ' v' || (event_payload->>'rowVersion'), '; '
                   ORDER BY event_payload->>'previousManagerId', (event_payload->>'rowVersion')::int)
        FROM outbox_events
        WHERE stream_id = 'reporting-line-' || @id AND event_type = 'ReportingLineSuperseded'
        """, person);

    /// <summary>The same closings on the audit page: "organisation previous from..to > next", by approver, latest end first.</summary>
    private Task<string> ClosingAuditAsync(string person) => _f.ScalarAsync(
        """
        SELECT string_agg(
                   target_org_id || ' ' || (details->>'previousManagerId') || ' ' || (details->>'effectiveFrom') || '..' ||
                   (details->>'effectiveTo') || ' > ' || COALESCE(details->>'newManagerId', 'nobody'), '; '
                   ORDER BY details->>'previousManagerId', details->>'effectiveTo' DESC)
        FROM audit_projection
        WHERE details->>'employeeId' = @id AND event_type = 'ReportingLineSuperseded'
        """, person);

    /// <summary>What is stored about the closed lines, the same after a move and after a removal.</summary>
    private async Task ExpectScheduledReplacementsClosedAsync(
        string person, string primary, string nextPrimary, string acting, string nextActing)
    {
        const string scheduled = "2026-01-01..2026-04-01";
        Assert.Equal(
            $"ACTING {acting} {Cut}; ACTING {nextActing} {Zero}; PRIMARY {primary} {Cut}; PRIMARY {nextPrimary} {Zero}",
            await _f.LinesAsync(person));
        Assert.Equal(
            $"{primary} {scheduled} > {nextPrimary} v2; {primary} {Cut} > nobody v3; {nextPrimary} {Zero} > nobody v3; " +
            $"{acting} {scheduled} > {nextActing} v2; {acting} {Cut} > nobody v3; {nextActing} {Zero} > nobody v3",
            await ClosingEventsAsync(person));
        Assert.Equal(
            $"{Org} {primary} {scheduled} > {nextPrimary}; {Org} {primary} {Cut} > nobody; {Org} {nextPrimary} {Zero} > nobody; " +
            $"{Org} {acting} {scheduled} > {nextActing}; {Org} {acting} {Cut} > nobody; {Org} {nextActing} {Zero} > nobody",
            await ClosingAuditAsync(person));
    }

    /// <summary>
    /// <b>RED</b> (ruling 109 c; criterion 15). Both kinds have a running approver and a replacement from 1 April. The
    /// person is moved on 20 March: the running lines end that day, not on 1 April, and the replacements cover no
    /// days. Approvers in the new organisation from 20 March are accepted.
    /// <para><b>Red conditions.</b> Today only the open lines are closed: "Assert.Equal() Failure" on the lines, actual
    /// "ACTING s157ac_v7 2026-01-01..2026-04-01; ...". Mutation: the running line is cut without its event (the events
    /// assertion fails).</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task MovingAPersonWithScheduledReplacements_EndsTheRunningLinesToo_AndTheNewOrganisationCanAssign()
    {
        const string person = "s157ac_p7", primary = "s157ac_a7", nextPrimary = "s157ac_b7",
            acting = "s157ac_v7", nextActing = "s157ac_w7", newPrimary = "s157ac_c7", newActing = "s157ac_d7";
        await _f.SeedPeopleAsync(person, primary, nextPrimary, acting, nextActing);
        await _f.Base.SeedAsync(OtherOrg, newPrimary, newActing);
        var admin = _f.Admin("s157ac_admin7", Org, OtherOrg);
        await ScheduledReplacementsAsync(admin, person, primary, nextPrimary, acting, nextActing);

        await ExpectAsync(HttpStatusCode.OK, await ReportingLineAuditFixture.SendAsync(
            admin, HttpMethod.Put, $"/api/admin/users/{person}", new { primaryOrgId = OtherOrg },
            ReportingLineAuditFixture.IfMatch(1)));

        await ExpectScheduledReplacementsClosedAsync(person, primary, nextPrimary, acting, nextActing);

        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignAsync(admin, person, newPrimary, "2026-03-20", First));
        await ExpectAsync(HttpStatusCode.Created,
            await ApproverLineFixture.AssignActingAsync(admin, person, newActing, "2026-03-20", First));
    }

    /// <summary>
    /// <b>RED</b> (ruling 109 c). The same through the removal route, which also writes a row per closed line in
    /// <c>reporting_line_audit</c>.
    /// <para><b>Red conditions.</b> As for the move: actual "ACTING s157ac_v8 2026-01-01..2026-04-01; ...". Mutation: the
    /// running line is cut without its own audit row (the last assertion fails).</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task RemovingAPersonWithScheduledReplacements_EndsTheRunningLinesToo()
    {
        const string person = "s157ac_p8", primary = "s157ac_a8", nextPrimary = "s157ac_b8",
            acting = "s157ac_v8", nextActing = "s157ac_w8";
        await _f.SeedPeopleAsync(person, primary, nextPrimary, acting, nextActing);
        var admin = _f.Admin("s157ac_admin8");
        await ScheduledReplacementsAsync(admin, person, primary, nextPrimary, acting, nextActing);

        await ExpectAsync(HttpStatusCode.OK, await ReportingLineAuditFixture.SendAsync(
            admin, HttpMethod.Post, $"/api/admin/reporting-lines/{person}/remove", new { }));

        await ExpectScheduledReplacementsClosedAsync(person, primary, nextPrimary, acting, nextActing);
        Assert.Equal(
            $"{primary} SUPERSEDED 2>3; {nextPrimary} SUPERSEDED 2>3; {acting} ACTING_ENDED 2>3; {nextActing} ACTING_ENDED 2>3",
            await _f.ScalarAsync(
                """
                SELECT string_agg(l.manager_id || ' ' || a.action || ' ' || a.version_before || '>' || a.version_after,
                                  '; ' ORDER BY l.manager_id)
                FROM reporting_line_audit a JOIN reporting_lines l USING (reporting_line_id)
                WHERE l.employee_id = @id AND a.version_after = 3
                """, person));
    }

    /// <summary>
    /// <b>RED</b> (ruling 109 c). Two more ways a line can outlast the move. The first person has two replacements
    /// scheduled, from 1 April and from 1 May: the middle line has an end and has not begun, and covers no days
    /// afterwards. The second person's replacement was cancelled, so no line is open: the running one still ends on
    /// the day of the move. Both get an approver in the new organisation from that day.
    /// <para><b>Red conditions.</b> Today: "Assert.Equal() Failure" on the first person's lines, actual
    /// "PRIMARY s157ac_a9 2026-01-01..2026-04-01; PRIMARY s157ac_b9 2026-04-01..2026-05-01; ...". Mutations: only a line
    /// that has begun is cut (the first person); only a person with an open line is looked at (the second).</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task AfterAMove_NoLineOfTheOldOrganisationReachesPastIt_WhateverWasScheduled()
    {
        const string twice = "s157ac_p9", cancelled = "s157ac_q9", a = "s157ac_a9", b = "s157ac_b9",
            c = "s157ac_c9", next = "s157ac_d9";
        await _f.SeedPeopleAsync(twice, cancelled, a, b, c);
        await _f.Base.SeedAsync(OtherOrg, next);
        await _f.Base.SeedLineAsync(twice, a);
        await _f.Base.SeedLineAsync(cancelled, a);
        var admin = _f.Admin("s157ac_admin9", Org, OtherOrg);
        await ExpectAsync(HttpStatusCode.OK, await ApproverLineFixture.AssignAsync(
            admin, twice, b, "2026-04-01", ReportingLineAuditFixture.IfMatch(1)));
        await ExpectAsync(HttpStatusCode.OK, await ApproverLineFixture.AssignAsync(
            admin, twice, c, "2026-05-01", ReportingLineAuditFixture.IfMatch(2)));
        await ExpectAsync(HttpStatusCode.OK, await ApproverLineFixture.AssignAsync(
            admin, cancelled, b, "2026-04-01", ReportingLineAuditFixture.IfMatch(1)));
        await ApproverLineFixture.RemoveAsync(admin, cancelled, version: 2);

        foreach (var person in new[] { twice, cancelled })
            await ExpectAsync(HttpStatusCode.OK, await ReportingLineAuditFixture.SendAsync(
                admin, HttpMethod.Put, $"/api/admin/users/{person}", new { primaryOrgId = OtherOrg },
                ReportingLineAuditFixture.IfMatch(1)));

        Assert.Equal(
            $"PRIMARY {a} {Cut}; PRIMARY {b} {Zero}; PRIMARY {c} 2026-05-01..2026-05-01", await _f.LinesAsync(twice));
        Assert.Equal($"PRIMARY {a} {Cut}; PRIMARY {b} {Zero}", await _f.LinesAsync(cancelled));
        // The cancelled line was closed before the move and is not closed again.
        Assert.Equal(
            $"{a} 2026-01-01..2026-04-01 > {b} v2; {a} {Cut} > nobody v3; {b} {Zero} > nobody v3",
            await ClosingEventsAsync(cancelled));

        foreach (var person in new[] { twice, cancelled })
            await ExpectAsync(HttpStatusCode.Created,
                await ApproverLineFixture.AssignAsync(admin, person, next, "2026-03-20", First));
    }
}
