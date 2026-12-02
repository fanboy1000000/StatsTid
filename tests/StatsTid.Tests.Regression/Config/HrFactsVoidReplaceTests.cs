using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using StatsTid.Auth;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Security;
using static StatsTid.Tests.Regression.Organisation.TransferWriteTests;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S150 TASK-15012-T (AC-1.3; P-14, REF:175; R-D18, R-D21, R-D26, R-D27; the security consult's negative list) - HR can void or
/// replace an HR-facts row that has not started, and nobody else can, on any row but the person's own open one.
///
/// <para>
/// <b>In plain language.</b> A scheduled change ("off the flex scheme from 1 July") can be cancelled (void) or swapped for a corrected
/// one (replace) until it starts. A void keeps the row in the history, marked VOIDED, and the person's previous record is current
/// again; a replace voids it and records the substitute in one step, the previous record now ending on the substitute's date. Both
/// refuse a row that has started, a row that is not the person's open one, an unknown or already voided id, and another person's id;
/// both are refused for someone outside the person's organisation or below HR, and for HR acting on their own facts. Each leaves
/// one audit row and one event, and moves the person's version by one.
/// </para>
///
/// <para>
/// <b>Fixture.</b> <see cref="HrFactsWriteTestBase"/> (clock Tuesday 30 June 2026). The usual person is "on" from Monday 2 March 2026
/// (version 1) with a scheduled "off from Wednesday 1 July 2026" (version 2); a replacement is "off" from Wednesday 15 July 2026. A
/// person who must not be the actor of their own set-up has the scheduled row seeded by SQL. Docker-gated: <b>CI-pending</b>.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class HrFactsVoidReplaceTests : HrFactsWriteTestBase, IClassFixture<DepartedSelfHostFixture>
{
    private const string NotFoundError = "HR facts row not found";
    private const string NotOpenError = "Only the open HR facts row can be voided or replaced";
    private const string StartedError = "HR facts row has already started";

    public HrFactsVoidReplaceTests(DepartedSelfHostFixture fx) : base(fx)
    {
    }

    private static readonly object ReplacementBody = new { effectiveFrom = "2026-07-15", onFlexScheme = false };

    /// <summary>The request of <paramref name="route"/> (<c>void</c> or <c>replace</c>) for the row.</summary>
    private static HttpRequestMessage RouteRequest(string route, string person, Guid factsId, string? ifMatch) =>
        route == "void" ? VoidRequest(person, factsId, ifMatch) : ReplaceRequest(person, factsId, ReplacementBody, ifMatch);

    /// <summary>A person of STY01 with one scheduled open row, off the flex scheme from Wednesday 1 July 2026, by SQL (version 1); its id.</summary>
    private async Task<(string Person, Guid FactsId)> SeedScheduledRowAsync(string org = "STY01")
    {
        var person = await SeedPersonAsync(Cs, org, "HK");
        var factsId = Guid.NewGuid();
        await ExecAsync(
            "INSERT INTO employee_hr_facts (facts_id, employee_id, on_flex_scheme, effective_from) VALUES (@f, @e, FALSE, DATE '2026-07-01')",
            ("f", factsId), ("e", person));
        return (person, factsId);
    }

    // ═════════════════════════════════════════════════════════════════════════════════════
    //  Void and replace of a row not yet started
    // ═════════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI).</b> AC-1.3, P-14, R-D18, R-D21. A person "on" from Monday 2 March 2026 (version 1) with a scheduled "off from Wednesday
    /// 1 July 2026" (version 2). HR voids the scheduled row (<c>If-Match: "2"</c>, no body): 204 and ETag <c>"3"</c> (the predecessor was
    /// reopened). The scheduled row stays, <c>VOIDED</c>, with its start 2026-07-01, still open-ended and at version 3; the "on" row is
    /// open again (end cleared) at version 3. One audit row <c>VOIDED</c> (the voided row's id, versions 2 to 3, Lise; the row before
    /// ACTIVE, the row after VOIDED, its <c>new_data</c> carrying <c>reopenedFactsId</c> = the reopened "on" row, S150 R-5a-95); one event with action <c>VOIDED</c>, <c>factsId</c> the voided row, <c>precedingFactsId</c> the reopened "on" row (R-5a-95),
    /// versions 2 and 3; one projection row for STY01. A read as of 1 July answers the reopened row (on, from 2 March) and names it as the
    /// live row.
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> the route does not exist: the 204 assertion fails (404).</para>
    /// </summary>
    [Fact]
    public async Task Void_ScheduledRow_KeepsItVoided_AndReopensThePredecessor_Audited()
    {
        var person = await SeedHkPersonAsync();
        var onRow = await RecordOnFromMarchAsync(person);
        var scheduled = await ScheduleOffFromJulyAsync(person);
        var auditBefore = (await ReadAuditAsync(person)).Count;
        var eventsBefore = (await ReadEventsAsync(person)).Count;

        using var rsp = await SendOkAsync(LiseClient(), VoidRequest(person, scheduled, ifMatch: "2"), HttpStatusCode.NoContent, "the void");

        Assert.Equal("\"3\"", rsp.Headers.ETag?.Tag);
        var rows = await ReadRowsAsync(person);
        Assert.Equal(2, rows.Count);
        var voided = rows.Single(r => r.FactsId == scheduled);
        Assert.Equal(("VOIDED", new DateOnly(2026, 7, 1), (DateOnly?)null, 3L), (voided.Status, voided.From, voided.To, voided.Version));
        var reopened = rows.Single(r => r.FactsId == onRow);
        Assert.Equal(("ACTIVE", new DateOnly(2026, 3, 2), (DateOnly?)null, 3L), (reopened.Status, reopened.From, reopened.To, reopened.Version));

        var audit = await ReadAuditAsync(person);
        Assert.Equal(auditBefore + 1, audit.Count);
        var auditRow = audit[^1];
        Assert.Equal(("VOIDED", scheduled, (long?)2L, 3L, Lise), (auditRow.Action, auditRow.FactsId, auditRow.VersionBefore, auditRow.VersionAfter, auditRow.ActorId));
        using (var previous = JsonDocument.Parse(auditRow.PreviousData!))
        using (var current = JsonDocument.Parse(auditRow.NewData!))
        {
            Assert.Equal(("ACTIVE", 2L), (previous.RootElement.GetProperty("status").GetString(), previous.RootElement.GetProperty("version").GetInt64()));
            Assert.Equal(("VOIDED", 3L), (current.RootElement.GetProperty("status").GetString(), current.RootElement.GetProperty("version").GetInt64()));
            // S150 R-5a-95: the audit row names the reopened predecessor.
            Assert.Equal(onRow, current.RootElement.GetProperty("reopenedFactsId").GetGuid());
        }

        var events = await ReadEventsAsync(person);
        Assert.Equal(eventsBefore + 1, events.Count);
        var evt = events[^1];
        Assert.Equal("VOIDED", evt.Payload.GetProperty("action").GetString());
        Assert.Equal(scheduled, evt.Payload.GetProperty("factsId").GetGuid());
        // S150 R-5a-95: the VOIDED event's precedingFactsId is the reopened predecessor (was: no preceding row).
        Assert.Equal(onRow, evt.Payload.GetProperty("precedingFactsId").GetGuid());
        Assert.Equal((2L, 3L), (evt.Payload.GetProperty("versionBefore").GetInt64(), evt.Payload.GetProperty("versionAfter").GetInt64()));
        await AssertProjectionAsync(evt.EventId, person);

        var asOfJuly = await GetFactsAsync(LiseClient(), person, "2026-07-01");
        Assert.True(asOfJuly.GetProperty("onFlexScheme").GetBoolean());
        Assert.Equal("2026-03-02", asOfJuly.GetProperty("effectiveFrom").GetString());
        Assert.Equal(3L, asOfJuly.GetProperty("liveVersion").GetInt64());
        Assert.Equal(onRow, asOfJuly.GetProperty("liveFactsId").GetGuid());
    }

    /// <summary>
    /// <b>F (CI).</b> AC-1.3, R-D27 (the token, ADR-019). A person whose ONLY row is scheduled (off from Wednesday 1 July 2026, version 1)
    /// has it voided (<c>If-Match: "1"</c>): 204 with no ETag (no row remains), the row VOIDED at version 2, and a read names no live
    /// row. A create (<c>If-None-Match: *</c>) then succeeds and continues from the highest version any row carried, the voided one
    /// included: ETag <c>"3"</c>, not 1. A client still holding the voided row's version, 1 or 2, cannot match the new row: each
    /// <c>If-Match</c> answers 412 and writes nothing.
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> the void route does not exist: the 204 assertion fails. A create that restarted at
    /// version 1 would return ETag <c>"1"</c> (an ABA on the token) and the <c>"3"</c> assertion, and the 412 on <c>If-Match: "1"</c>,
    /// would fail.</para>
    /// </summary>
    [Fact]
    public async Task Void_OnlyRow_LeavesNoRow_AndTheNextCreateContinuesTheToken()
    {
        var person = await SeedHkPersonAsync();
        using (await SendOkAsync(LiseClient(),
                   PutRequest(person, new { effectiveFrom = "2026-07-01", onFlexScheme = false }, ifNoneMatchStar: true), HttpStatusCode.OK, "set-up")) { }
        var only = (await ReadRowsAsync(person)).Single().FactsId;

        using (var voidRsp = await SendOkAsync(LiseClient(), VoidRequest(person, only, ifMatch: "1"), HttpStatusCode.NoContent, "the void"))
            Assert.Null(voidRsp.Headers.ETag);
        var voided = Assert.Single(await ReadRowsAsync(person));
        Assert.Equal(("VOIDED", 2L), (voided.Status, voided.Version));
        // S150 R-5a-95: nothing was reopened, so the event names no preceding row and the audit row carries no reopenedFactsId.
        var voidEvent = (await ReadEventsAsync(person))[^1];
        Assert.Equal("VOIDED", voidEvent.Payload.GetProperty("action").GetString());
        Assert.True(!voidEvent.Payload.TryGetProperty("precedingFactsId", out var preceding) || preceding.ValueKind == JsonValueKind.Null,
            "a void that reopened nothing names no preceding row");
        using (var voidAudit = JsonDocument.Parse((await ReadAuditAsync(person))[^1].NewData!))
            Assert.False(voidAudit.RootElement.TryGetProperty("reopenedFactsId", out _), "no predecessor was reopened, so no reopenedFactsId key");
        var noRow = await GetFactsAsync(LiseClient(), person, "2026-07-01");
        Assert.Equal(JsonValueKind.Null, noRow.GetProperty("liveVersion").ValueKind);
        Assert.Equal(JsonValueKind.Null, noRow.GetProperty("liveFactsId").ValueKind);

        using (var created = await SendOkAsync(LiseClient(),
                   PutRequest(person, new { effectiveFrom = "2026-07-01", onFlexScheme = false }, ifNoneMatchStar: true), HttpStatusCode.OK, "the create after the void"))
            Assert.Equal("\"3\"", created.Headers.ETag?.Tag);

        var before = await TrailAsync(person);
        foreach (var stale in new[] { "1", "2" })
        {
            using var rsp = await LiseClient().SendAsync(PutRequest(person, new { effectiveFrom = "2026-07-01", onFlexScheme = true }, ifMatch: stale));
            Assert.True(rsp.StatusCode == HttpStatusCode.PreconditionFailed,
                $"If-Match \"{stale}\" should answer 412, got {(int)rsp.StatusCode}: {await rsp.Content.ReadAsStringAsync()}");
            Assert.Equal(before, await TrailAsync(person));
        }
    }

    /// <summary>
    /// <b>F (CI).</b> AC-1.3, P-14, R-D21. The same person as the void fact. HR replaces the scheduled row with "off from Wednesday 15
    /// July 2026" (<c>If-Match: "2"</c>): 200, ETag <c>"3"</c>, the body is the substitute (a new row id, 2026-07-15, off, version 3). The
    /// row before ends on the substitute's date (2026-07-15); the scheduled row is <c>VOIDED</c> and keeps its start, 1 July, and its open
    /// end; the substitute is ACTIVE, open, version 3. The last audit row is <c>REPLACED</c> (facts id the substitute, versions 2 to 3,
    /// Lise, its <c>previous_data</c> the voided row); the event's action is <c>REPLACED</c>, <c>factsId</c> the substitute,
    /// <c>precedingFactsId</c> the voided row, versions 2 and 3; one projection row for STY01.
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> the route does not exist: the 200 assertion fails (404).</para>
    /// </summary>
    [Fact]
    public async Task Replace_ScheduledRow_EndsThePredecessorAtTheNewDate_Audited()
    {
        var person = await SeedHkPersonAsync();
        var onRow = await RecordOnFromMarchAsync(person);
        var scheduled = await ScheduleOffFromJulyAsync(person);

        using var rsp = await SendOkAsync(LiseClient(), ReplaceRequest(person, scheduled, ReplacementBody, ifMatch: "2"), HttpStatusCode.OK, "the replace");

        Assert.Equal("\"3\"", rsp.Headers.ETag?.Tag);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        var substitute = body.GetProperty("factsId").GetGuid();
        Assert.NotEqual(scheduled, substitute);
        Assert.Equal(("2026-07-15", 3L), (body.GetProperty("effectiveFrom").GetString(), body.GetProperty("version").GetInt64()));
        Assert.False(body.GetProperty("onFlexScheme").GetBoolean());

        var rows = await ReadRowsAsync(person);
        Assert.Equal(3, rows.Count);
        var before = rows.Single(r => r.FactsId == onRow);
        Assert.Equal(("ACTIVE", new DateOnly(2026, 3, 2), (DateOnly?)new DateOnly(2026, 7, 15)), (before.Status, before.From, before.To));
        var voided = rows.Single(r => r.FactsId == scheduled);
        Assert.Equal(("VOIDED", new DateOnly(2026, 7, 1), (DateOnly?)null), (voided.Status, voided.From, voided.To));
        var next = rows.Single(r => r.FactsId == substitute);
        Assert.Equal(("ACTIVE", (bool?)false, new DateOnly(2026, 7, 15), (DateOnly?)null, 3L), (next.Status, next.Flex, next.From, next.To, next.Version));

        var auditRow = (await ReadAuditAsync(person))[^1];
        Assert.Equal(("REPLACED", substitute, (long?)2L, 3L, Lise), (auditRow.Action, auditRow.FactsId, auditRow.VersionBefore, auditRow.VersionAfter, auditRow.ActorId));
        using (var previous = JsonDocument.Parse(auditRow.PreviousData!))
            Assert.Equal(scheduled, previous.RootElement.GetProperty("factsId").GetGuid());

        var evt = (await ReadEventsAsync(person))[^1];
        Assert.Equal("REPLACED", evt.Payload.GetProperty("action").GetString());
        Assert.Equal(substitute, evt.Payload.GetProperty("factsId").GetGuid());
        Assert.Equal(scheduled, evt.Payload.GetProperty("precedingFactsId").GetGuid());
        Assert.Equal((2L, 3L), (evt.Payload.GetProperty("versionBefore").GetInt64(), evt.Payload.GetProperty("versionAfter").GetInt64()));
        await AssertProjectionAsync(evt.EventId, person);
    }

    /// <summary>
    /// <b>F (CI).</b> P-14. The replacement must be dated after the start of the row before the scheduled one: with "on" from Monday 2
    /// March 2026 before it, a replacement dated Monday 2 March 2026 is refused: 400, <c>fields</c> exactly
    /// <c>[{ EffectiveFrom, NOT_AFTER_PREVIOUS_ROW, nearestValid ["2026-03-03"] }]</c> (the day after that start); nothing written.
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> the route does not exist (404). A replace that closed the row before at or
    /// before its own start would write a zero-length or inverted row instead of refusing.</para>
    /// </summary>
    [Fact]
    public async Task Replace_DatedOnOrBeforeThePredecessorsStart_Refused400_NothingWritten()
    {
        var person = await SeedHkPersonAsync();
        await RecordOnFromMarchAsync(person);
        var scheduled = await ScheduleOffFromJulyAsync(person);
        var before = await TrailAsync(person);

        using var rsp = await LiseClient().SendAsync(
            ReplaceRequest(person, scheduled, new { effectiveFrom = "2026-03-02", onFlexScheme = false }, ifMatch: "2"));

        await EmployeeHrFactsTests.AssertFieldRefusalAsync(rsp, "EffectiveFrom", "NOT_AFTER_PREVIOUS_ROW", new[] { "2026-03-03" });
        Assert.Equal(before, await TrailAsync(person));
    }

    // ═════════════════════════════════════════════════════════════════════════════════════
    //  Refusals on the target row
    // ═════════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI), a Theory over two routes.</b> A row that has started cannot be voided or replaced: the person's open row, "on" from
    /// Monday 2 March 2026 (version 1, started before the 30 June clock), answers 409 <c>HR facts row has already started</c> on both
    /// routes; nothing written.
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> the routes do not exist: 404, so the status assertion fails.</para>
    /// </summary>
    [Theory]
    [InlineData("void")]
    [InlineData("replace")]
    public async Task StartedRow_409_NothingWritten(string route)
    {
        var person = await SeedHkPersonAsync();
        var started = await RecordOnFromMarchAsync(person);
        var before = await TrailAsync(person);

        using var rsp = await LiseClient().SendAsync(RouteRequest(route, person, started, ifMatch: "1"));

        await AssertErrorAsync(rsp, HttpStatusCode.Conflict, StartedError);
        Assert.Equal(before, await TrailAsync(person));
    }

    /// <summary>
    /// <b>F (CI), a Theory over two routes.</b> Only the open row can be voided or replaced: with "on" from Monday 2 March 2026 now closed
    /// by the scheduled row (the open one), the closed row's id answers 409 <c>Only the open HR facts row can be voided or replaced</c>
    /// on both routes (<c>If-Match: "2"</c>, the open row's version); nothing written.
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> the routes do not exist: 404.</para>
    /// </summary>
    [Theory]
    [InlineData("void")]
    [InlineData("replace")]
    public async Task NotTheOpenRow_409_NothingWritten(string route)
    {
        var person = await SeedHkPersonAsync();
        var closed = await RecordOnFromMarchAsync(person);
        await ScheduleOffFromJulyAsync(person);
        var before = await TrailAsync(person);

        using var rsp = await LiseClient().SendAsync(RouteRequest(route, person, closed, ifMatch: "2"));

        await AssertErrorAsync(rsp, HttpStatusCode.Conflict, NotOpenError);
        Assert.Equal(before, await TrailAsync(person));
    }

    /// <summary>
    /// <b>F (CI), a Theory over two routes</b> (consult row 4). A voided row's id answers 404 <c>HR facts row not found</c>: the "on"
    /// person's scheduled row is voided (version 3, the "on" row open again), and the same id is then voided or replaced again
    /// (<c>If-Match: "3"</c>); nothing further is written. Also an unknown id (a fresh guid): 404 on both routes.
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> the routes do not exist: the set-up's void answers 404 and its 204 assertion
    /// fails. A lookup that did not filter <c>status = 'ACTIVE'</c> would find the voided row and answer 409 (not the open row, or the
    /// started check), not 404.</para>
    /// </summary>
    [Theory]
    [InlineData("void")]
    [InlineData("replace")]
    public async Task VoidedId_AndUnknownId_404_NothingWritten(string route)
    {
        var person = await SeedHkPersonAsync();
        await RecordOnFromMarchAsync(person);
        var scheduled = await ScheduleOffFromJulyAsync(person);
        using (await SendOkAsync(LiseClient(), VoidRequest(person, scheduled, ifMatch: "2"), HttpStatusCode.NoContent, "set-up: the void")) { }
        var before = await TrailAsync(person);

        using var voidedId = await LiseClient().SendAsync(RouteRequest(route, person, scheduled, ifMatch: "3"));
        await AssertErrorAsync(voidedId, HttpStatusCode.NotFound, NotFoundError);
        using var unknown = await LiseClient().SendAsync(RouteRequest(route, person, Guid.NewGuid(), ifMatch: "3"));
        await AssertErrorAsync(unknown, HttpStatusCode.NotFound, NotFoundError);

        Assert.Equal(before, await TrailAsync(person));
    }

    /// <summary>
    /// <b>F (CI), a Theory over two routes</b> (consult row 3). Another person's row id under a permitted <c>employeeId</c>: two people
    /// of STY01 each hold a scheduled row (off from Wednesday 1 July 2026, version 1). Void or replace of person A with person B's row id
    /// (<c>If-Match: "1"</c>, which matches A's own live version) answers 404 <c>HR facts row not found</c>, and neither person's rows,
    /// audit, events or worklist change.
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> the routes do not exist: 404 with no body, so the error-body assertion
    /// fails. A lookup by row id alone (not scoped to the person) would void B's row under A's request: the trails differ.</para>
    /// </summary>
    [Theory]
    [InlineData("void")]
    [InlineData("replace")]
    public async Task AnotherPersonsRowId_404_NeitherPersonChanges(string route)
    {
        var (a, _) = await SeedScheduledRowAsync();
        var (b, bRow) = await SeedScheduledRowAsync();
        var beforeA = await TrailAsync(a);
        var beforeB = await TrailAsync(b);

        using var rsp = await LiseClient().SendAsync(RouteRequest(route, a, bRow, ifMatch: "1"));

        await AssertErrorAsync(rsp, HttpStatusCode.NotFound, NotFoundError);
        Assert.Equal(beforeA, await TrailAsync(a));
        Assert.Equal(beforeB, await TrailAsync(b));
    }

    /// <summary>
    /// <b>F (CI), a Theory over four arms.</b> The precondition. Void and replace with no <c>If-Match</c>: 428; with a stale
    /// <c>If-Match: "7"</c> against the open row's version 1: 412; each writes nothing.
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> the routes do not exist: 404.</para>
    /// </summary>
    [Theory]
    [InlineData("void", null, 428)]
    [InlineData("replace", null, 428)]
    [InlineData("void", "7", 412)]
    [InlineData("replace", "7", 412)]
    public async Task Precondition_MissingIs428_StaleIs412_NothingWritten(string route, string? ifMatch, int status)
    {
        var (person, row) = await SeedScheduledRowAsync();
        var before = await TrailAsync(person);

        using var rsp = await LiseClient().SendAsync(RouteRequest(route, person, row, ifMatch));

        Assert.True((int)rsp.StatusCode == status, $"expected {status}, got {(int)rsp.StatusCode}: {await rsp.Content.ReadAsStringAsync()}");
        Assert.Equal(before, await TrailAsync(person));
    }

    // ═════════════════════════════════════════════════════════════════════════════════════
    //  The guards on the new routes (the security consult's negative list)
    // ═════════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI), a Theory over five arms</b> (consult item 2; the <c>EmployeeHrFactsTests.SelfEdit_403</c> shape). The person's employee
    /// id IS the actor's, who holds the person's own scheduled row (off from Wednesday 1 July 2026, seeded by SQL, version 1): a LocalHR
    /// and a GlobalAdmin on the void, on the replace, and a LocalHR on the void with no precondition header (403, not 428). Each answers
    /// 403 with exactly <c>{ error: "Access denied", reason: &lt;the self reason&gt; }</c>, the reason free of any date, and writes
    /// nothing.
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> the routes do not exist (404, no house body). If the self check moved behind the
    /// precondition, the no-header arm would answer 428.</para>
    /// </summary>
    [Theory]
    [InlineData("void", "LocalHr", true)]
    [InlineData("void", "GlobalAdmin", true)]
    [InlineData("replace", "LocalHr", true)]
    [InlineData("replace", "GlobalAdmin", true)]
    [InlineData("void", "LocalHr", false)]
    public async Task SelfWrite_403_NothingWritten(string route, string role, bool withIfMatch)
    {
        var self = await SeedPersonAsync(Cs, "STY01", "HK");
        var row = Guid.NewGuid();
        await ExecAsync(
            "INSERT INTO employee_hr_facts (facts_id, employee_id, on_flex_scheme, effective_from) VALUES (@f, @e, FALSE, DATE '2026-07-01')",
            ("f", row), ("e", self));
        var client = role == "GlobalAdmin" ? GlobalAdminClient(Host, self) : LocalHrClient(Host, self, "STY01");
        var before = await TrailAsync(self);

        using var rsp = await client.SendAsync(RouteRequest(route, self, row, withIfMatch ? "1" : null));

        await EmployeeHrFactsTests.AssertDeniedAsync(rsp, EmployeeHrFactsTests.SelfReason);
        Assert.DoesNotMatch(@"\d{4}-\d{2}-\d{2}", EmployeeHrFactsTests.SelfReason);
        Assert.Equal(before, await TrailAsync(self));
    }

    /// <summary>
    /// <b>F (CI), a Theory over six arms</b> (consult items 1 and 5; the <c>OtherOrganisationLocalHr_403</c> shape). A person of STY01
    /// with a scheduled row; the actor is (1) a LocalHR scoped to STY02 only; (2) a mixed-role actor, LocalHR of STY02 who also holds a
    /// LocalLeader scope over STY01 (FAIL-001: a scope below the LocalHR floor never admits); (3) a LocalHR scoped ORG_ONLY to MIN01,
    /// STY01's parent (coverage is exact). Each, on the void and on the replace: 403 with exactly <c>{ error: "Access denied", reason:
    /// "Actor scope does not cover target organization" }</c> (date-free); nothing written.
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> the routes do not exist (404, no house body). A missing LocalHR floor would
    /// admit arm 2 (the void would answer 204).</para>
    /// </summary>
    [Theory]
    [InlineData("void", "OtherOrganisationOnly")]
    [InlineData("void", "MixedRoleLeaderOverTarget")]
    [InlineData("void", "ParentOrganisationOnly")]
    [InlineData("replace", "OtherOrganisationOnly")]
    [InlineData("replace", "MixedRoleLeaderOverTarget")]
    [InlineData("replace", "ParentOrganisationOnly")]
    public async Task ScopeNotCoveringThePerson_403_NothingWritten(string route, string arm)
    {
        var (person, row) = await SeedScheduledRowAsync();
        var actor = "hr_s150_facts_" + arm.ToLowerInvariant();
        var client = arm switch
        {
            "OtherOrganisationOnly" => LocalHrClient(Host, actor, "STY02"),
            "MixedRoleLeaderOverTarget" => ClientWith(actor, StatsTidRoles.LocalHR,
                new RoleScope(StatsTidRoles.LocalHR, "STY02", "ORG_ONLY"),
                new RoleScope(StatsTidRoles.LocalLeader, "STY01", "ORG_ONLY")),
            _ => LocalHrClient(Host, actor, "MIN01"),
        };
        var before = await TrailAsync(person);

        using var rsp = await client.SendAsync(RouteRequest(route, person, row, ifMatch: "1"));

        await EmployeeHrFactsTests.AssertDeniedAsync(rsp, EmployeeHrFactsTests.ScopeReason);
        Assert.Equal(before, await TrailAsync(person));
    }

    /// <summary>
    /// <b>F (CI), a Theory over four arms</b> (the <c>BelowPolicyRoles_403</c> shape). An Employee token and a LocalLeader token scoped to
    /// STY01: 403 at the policy (<c>HROrAbove</c>) on the void and on the replace; nothing written.
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> the routes are absent: 404, not 403.</para>
    /// </summary>
    [Theory]
    [InlineData("void", "Employee")]
    [InlineData("void", "Leader")]
    [InlineData("replace", "Employee")]
    [InlineData("replace", "Leader")]
    public async Task BelowThePolicy_403_NothingWritten(string route, string arm)
    {
        var (person, row) = await SeedScheduledRowAsync();
        var role = arm == "Employee" ? StatsTidRoles.Employee : StatsTidRoles.LocalLeader;
        var client = ClientWith("s150_facts_" + arm.ToLowerInvariant(), role, new RoleScope(role, "STY01", "ORG_ONLY"));
        var before = await TrailAsync(person);

        using var rsp = await client.SendAsync(RouteRequest(route, person, row, ifMatch: "1"));

        Assert.Equal(HttpStatusCode.Forbidden, rsp.StatusCode);
        Assert.Equal(before, await TrailAsync(person));
    }

    /// <summary>
    /// <b>F (CI), a Theory over two routes</b> (the <c>OrganisationChangedUnderTheLock_409_NothingWritten</c> shape). A second
    /// connection holds the person's <c>users</c> row; the void or replace from Lise (STY01 only) waits (polled in
    /// <c>pg_stat_activity</c>); the second connection commits <c>primary_org_id = 'STY02'</c> with the version bumped; the request
    /// answers 409 with exactly the organisation-drift error and writes nothing.
    /// <para><b>Waits in</b> <c>SELECT * FROM users WHERE user_id = … FOR UPDATE</c>, after the pay-inputs lock (free here).</para>
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> the routes do not exist: 404 without waiting (the helper fails naming it). A
    /// route without the drift guard would void the row (204).</para>
    /// </summary>
    [Theory]
    [InlineData("void")]
    [InlineData("replace")]
    public async Task OrganisationChangedUnderTheLock_409_NothingWritten(string route)
    {
        var (person, row) = await SeedScheduledRowAsync();
        var before = await TrailAsync(person, withUsersVersion: false);

        var rsp = await EmployeeHrFactsTests.RaceUsersRowAsync(Cs, LiseClient(), person,
            "UPDATE users SET primary_org_id = 'STY02', version = version + 1 WHERE user_id = @u",
            () => RouteRequest(route, person, row, ifMatch: "1"));

        await EmployeeHrFactsTests.AssertDriftAsync(rsp);
        Assert.Equal(before, await TrailAsync(person, withUsersVersion: false));
    }

    // ═════════════════════════════════════════════════════════════════════════════════════
    //  The date type's last day is refused (S150 R-5a-96)
    // ═════════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI), a Theory over the PUT and the replace</b> (S150 R-5a-96). <c>effectiveFrom</c> 9999-12-31 is refused before the
    /// transaction: 400, <c>fields</c> exactly <c>[{ EffectiveFrom, DATE_OUT_OF_RANGE, nearestValid null }]</c>; nothing written. (The
    /// database stores that date as "infinity" while the event and audit row would say 9999-12-31.) The PUT creates for a person with no
    /// row (<c>If-None-Match: *</c>); the replace acts on a scheduled row (<c>If-Match: "1"</c>).
    /// <para><b>Red conditions (F).</b> Before R-5a-96 the save is accepted (200): the status assertion fails.</para>
    /// </summary>
    [Theory]
    [InlineData("put")]
    [InlineData("replace")]
    public async Task LastDateOfTheDateType_Refused_DateOutOfRange_NothingWritten(string route)
    {
        var body = new { effectiveFrom = "9999-12-31", onFlexScheme = false };
        string person;
        HttpRequestMessage request;
        if (route == "put")
        {
            person = await SeedHkPersonAsync();
            request = PutRequest(person, body, ifNoneMatchStar: true);
        }
        else
        {
            var (p, row) = await SeedScheduledRowAsync();
            person = p;
            request = ReplaceRequest(person, row, body, ifMatch: "1");
        }
        var before = await TrailAsync(person);

        using var rsp = await LiseClient().SendAsync(request);

        await EmployeeHrFactsTests.AssertFieldRefusalAsync(rsp, "EffectiveFrom", "DATE_OUT_OF_RANGE", null);
        Assert.Equal(before, await TrailAsync(person));
    }

    /// <summary>
    /// <b>F (CI)</b> (S150 R-5a-96). With an unknown regime in the body as well, the PUT reports both field errors in one 400:
    /// <c>EffectiveFrom</c> <c>DATE_OUT_OF_RANGE</c> and <c>OvertimeRegime</c> <c>UNKNOWN_VALUE</c>; nothing written. Premise: "a regime in
    /// the body" is read as one the vocabulary check refuses; a valid regime leaves only the date error (the case above).
    /// <para><b>Red conditions (F).</b> Before R-5a-96 the save is accepted, or answers only the regime error.</para>
    /// </summary>
    [Fact]
    public async Task LastDateWithUnknownRegime_BothFieldErrorsInOne400()
    {
        var person = await SeedHkPersonAsync();
        var before = await TrailAsync(person);

        using var rsp = await LiseClient().SendAsync(
            PutRequest(person, new { effectiveFrom = "9999-12-31", overtimeRegime = "BOGUS", onFlexScheme = false }, ifNoneMatchStar: true));

        var raw = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.BadRequest, $"expected 400, got {(int)rsp.StatusCode}: {raw}");
        using var doc = JsonDocument.Parse(raw);
        Assert.Equal("HR facts validation failed", doc.RootElement.GetProperty("error").GetString());
        var fields = doc.RootElement.GetProperty("fields").EnumerateArray()
            .Select(f => f.GetProperty("field").GetString() + ":" + f.GetProperty("code").GetString())
            .OrderBy(f => f, StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "EffectiveFrom:DATE_OUT_OF_RANGE", "OvertimeRegime:UNKNOWN_VALUE" }, fields);
        Assert.Equal(before, await TrailAsync(person));
    }

    // ═════════════════════════════════════════════════════════════════════════════════════
    //  A voided row is skipped by every read (R-D18, R-D26)
    // ═════════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (CI), R-D26 (the W1 merge sweep's found-not-fixed 1).</b> A person has an ACTIVE open row "on" from Monday 2 March 2026
    /// (version 1) and, by SQL (a state the live index permits, because it covers ACTIVE rows only), a VOIDED open row "off" from
    /// Wednesday 1 July 2026 (version 2). Each repository read skips the voided row: <c>GetCoveringAsync</c> for 1 July answers the
    /// ACTIVE row (not the voided row that covers 1 July with a later start); <c>GetLiveAsync</c> answers the ACTIVE row;
    /// <c>LockTimelineAsync</c> returns the ACTIVE row only. <c>ReadHighestVersionAsync</c> deliberately reads the voided row: 2.
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> the three reads do not filter <c>status = 'ACTIVE'</c> (and
    /// <c>LockTimelineAsync</c> is still named <c>LockReturningLiveAsync</c>, so the fact does not compile there): the covering read would
    /// answer the voided row, the live read could answer either open row, the timeline would hold two rows.</para>
    /// </summary>
    [Fact]
    public async Task EveryActiveRead_SkipsAVoidedRow_AndTheHighestVersionDoesNot()
    {
        var person = await SeedHkPersonAsync();
        var active = Guid.NewGuid();
        // The VOIDED row is inserted FIRST, so an unfiltered open-row read (no ordering) would return it.
        await ExecAsync(
            "INSERT INTO employee_hr_facts (employee_id, on_flex_scheme, effective_from, version, status) VALUES (@e, FALSE, DATE '2026-07-01', 2, 'VOIDED')",
            ("e", person));
        await ExecAsync(
            "INSERT INTO employee_hr_facts (facts_id, employee_id, on_flex_scheme, effective_from, version) VALUES (@f, @e, TRUE, DATE '2026-03-02', 1)",
            ("f", active), ("e", person));
        var repo = new EmployeeHrFactsRepository(new DbConnectionFactory(Cs));

        var covering = await repo.GetCoveringAsync(person, new DateOnly(2026, 7, 1));
        Assert.Equal(active, covering?.FactsId);
        var live = await repo.GetLiveAsync(person);
        Assert.Equal(active, live?.FactsId);

        await using var conn = new DbConnectionFactory(Cs).Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var timeline = await repo.LockTimelineAsync(conn, tx, person);
        Assert.Equal(new[] { active }, timeline.Select(r => r.FactsId).ToArray());
        Assert.Equal(2L, await repo.ReadHighestVersionAsync(conn, tx, person));
    }

    // ─── helpers ───

    /// <summary>The response has this status and a body of exactly <c>{ "error": &lt;message&gt; }</c>.</summary>
    private static async Task AssertErrorAsync(HttpResponseMessage rsp, HttpStatusCode status, string message)
    {
        var raw = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == status, $"expected {(int)status}, got {(int)rsp.StatusCode}: {raw}");
        using var doc = JsonDocument.Parse(raw);
        Assert.Equal(new[] { "error" }, doc.RootElement.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal(message, doc.RootElement.GetProperty("error").GetString());
    }

    private async Task AssertProjectionAsync(Guid eventId, string person)
    {
        Assert.Equal("TENANT_TARGETED",
            await ScalarStringAsync(Cs, "SELECT visibility_scope FROM audit_projection WHERE event_id = @e", ("e", eventId)));
        Assert.Equal("STY01", await ProjectionTargetOrgAsync(Cs, eventId));
        Assert.Equal(person, await ProjectionTargetResourceAsync(Cs, eventId));
    }
}
