using System.Net;
using System.Text.Json;
using StatsTid.Tests.Regression.Security;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S150 TASK-15012-T (AC-1.2; P-9, REF:170; R2, R5, R-D12, R-D13, R-D26) - a change of a person's flex-scheme membership tells HR
/// which paid months it reaches, from one day before the first day it changed.
///
/// <para>
/// <b>In plain language.</b> Whether a person is on the flex scheme feeds pay, and nothing recalculates by itself. So when HR creates,
/// corrects, supersedes, voids or replaces a person's HR facts and the person's membership on some day changes, every month of the
/// person's already sent to payroll, from the month holding the day before the first changed day, goes on HR's correction worklist
/// under the reason "HR facts changed" (<c>HR_FACTS_CHANGE</c>), once per month and pointing at that write's own event. One day
/// before, because leaving the scheme settles the flex balance on the last day on it: off from Monday 1 June 2026 settles on Sunday
/// 31 May, in May's record. There is no upper bound and no look at the calendar: a month can be paid before it begins, and it is
/// listed too. A write that changes no day's membership (the regime only, or "not recorded" turned into an explicit "on") lists
/// nothing.
/// </para>
///
/// <para>
/// <b>Fixture.</b> <see cref="HrFactsWriteTestBase"/> (clock Tuesday 30 June 2026). Dates checked: Monday 1 June 2026, Sunday 31 May
/// 2026, Tuesday 30 June 2026, Wednesday 1 July 2026, Wednesday 15 July 2026, Tuesday 14 July 2026. The started-row kinds (create,
/// in-place update, supersede) change the person from Monday 1 June, whose day before is Sunday 31 May: May 2026 is exported, June is
/// not. The scheduled-row kinds (void, replace) act on a row "off" from Wednesday 1 July (not yet started on 30 June), whose day
/// before is Tuesday 30 June: June 2026 is exported, July is not. The replacement is "off" from Wednesday 15 July. Exports are
/// seeded by SQL, after the set-up writes. Docker-gated: <b>CI-pending</b>.
/// </para>
///
/// <para>
/// <b>Expected values come from the spec</b> (REF:170's reach rule R2, REF:195, R5, rulings R-5a-47/58, R-D13 as corrected by R-D26),
/// derived by hand, never from a run: the month listed is the month of one day before the earliest day whose resolved membership
/// (null and no row read as on) differs between the old and the new timeline. The kind is <c>HR_FACTS_CHANGE</c>; its event id is the
/// write's own <c>EmployeeHrFactsChanged</c>; <c>EffectiveFrom</c> is that first day before; the actor is the writer; one trigger per
/// (employee, month) per write.
/// </para>
///
/// <para>
/// <b>Mutation M-16</b> (the reach lists from the write's date, not one day before the earliest differing day:
/// <c>BackdateWorklistDerivation.HrFactsReachStart</c>, <c>day.AddDays(-1)</c> becomes <c>day</c>): every one of the five kind facts
/// below goes red (see each fact), as do the Unit facts of <c>HrFactsReachStartTests</c>.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class HrFactsReachTests : HrFactsWriteTestBase, IClassFixture<DepartedSelfHostFixture>
{
    public HrFactsReachTests(DepartedSelfHostFixture fx) : base(fx)
    {
    }

    /// <summary>
    /// <b>F (CI).</b> Create. The person has no row (the old timeline is "on" everywhere); HR records "off from Monday 1 June 2026". The
    /// timelines differ from 1 June, so the day before is Sunday 31 May and the month listed is <b>May 2026</b> (exported). June is not
    /// exported and is not listed.
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> no HR-facts write lands a worklist row (and <c>HR_FACTS_CHANGE</c> is not a
    /// known kind): <c>AssertReachAsync</c>'s month assertion fails with an empty list. Under M-16 the reach starts on 1 June, May is
    /// not reached and nothing is listed: <b>red</b>.</para>
    /// </summary>
    [Fact]
    public async Task Create_OffFrom1June_ListsMay()
    {
        var person = await SeedHkPersonAsync();
        await SeedExportAsync(person, 2026, 5);

        using var rsp = await SendOkAsync(LiseClient(),
            PutRequest(person, new { effectiveFrom = "2026-06-01", onFlexScheme = false }, ifNoneMatchStar: true), HttpStatusCode.OK, "the create");

        await AssertReachAsync(person, "CREATED", "2026-05-31", (2026, 5));
    }

    /// <summary>
    /// <b>F (CI).</b> Supersede. An open row "on" (from Monday 2 March 2026) and then "off from Monday 1 June 2026" (a later date, so it
    /// supersedes). They differ from 1 June: day before Sunday 31 May, month <b>May 2026</b>.
    /// <para><b>Red conditions (F).</b> As the create: nothing is listed on <c>19cf6280</c>. Under M-16: <b>red</b> (reach from 1 June).</para>
    /// </summary>
    [Fact]
    public async Task Supersede_OnThenOffFrom1June_ListsMay()
    {
        var person = await SeedHkPersonAsync();
        await RecordOnFromMarchAsync(person);
        await SeedExportAsync(person, 2026, 5);

        using var rsp = await SendOkAsync(LiseClient(),
            PutRequest(person, new { effectiveFrom = "2026-06-01", onFlexScheme = false }, ifMatch: "1"), HttpStatusCode.OK, "the supersede");

        await AssertReachAsync(person, "SUPERSEDED", "2026-05-31", (2026, 5));
    }

    /// <summary>
    /// <b>F (CI).</b> In-place update, the undo (REF:301's example). An open row "off from Monday 1 June 2026" (version 1) is saved "on"
    /// at the same date (<c>If-Match: "1"</c>, the date equal to the open row's start: an update in place). The old timeline is off from
    /// 1 June and the new is on, so they differ from 1 June: day before Sunday 31 May, month <b>May 2026</b>. An undone off-change
    /// lists the month that holds its exit.
    /// <para><b>Red conditions (F).</b> As the create: nothing is listed on <c>19cf6280</c>. Under M-16: <b>red</b> (reach from 1 June).</para>
    /// </summary>
    [Fact]
    public async Task InPlaceUpdate_UndoOffFrom1June_ListsMay()
    {
        var person = await SeedHkPersonAsync();
        using (await SendOkAsync(LiseClient(),
                   PutRequest(person, new { effectiveFrom = "2026-06-01", onFlexScheme = false }, ifNoneMatchStar: true), HttpStatusCode.OK, "set-up: off from 1 June")) { }
        await SeedExportAsync(person, 2026, 5);

        using var rsp = await SendOkAsync(LiseClient(),
            PutRequest(person, new { effectiveFrom = "2026-06-01", onFlexScheme = true }, ifMatch: "1"), HttpStatusCode.OK, "the undo");

        await AssertReachAsync(person, "UPDATED", "2026-05-31", (2026, 5));
    }

    /// <summary>
    /// <b>F (CI).</b> Void. A row "on" from Monday 2 March 2026, then a scheduled "off from Wednesday 1 July 2026" (not yet started on the
    /// 30 June clock), June exported. HR voids the scheduled row (<c>If-Match: "2"</c>, 204). The old timeline is off from 1 July and
    /// the new (the "on" row open again) is on, so they differ from 1 July: day before Tuesday 30 June, month <b>June 2026</b>. July is
    /// not exported and is not listed.
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> the void route does not exist: the 204 assertion fails first. Under M-16 the
    /// reach starts on 1 July, June is not reached and nothing is listed: <b>red</b>.</para>
    /// </summary>
    [Fact]
    public async Task Void_ScheduledOffFrom1July_ListsJune()
    {
        var person = await SeedHkPersonAsync();
        await RecordOnFromMarchAsync(person);
        var scheduled = await ScheduleOffFromJulyAsync(person);
        await SeedExportAsync(person, 2026, 6);

        using var rsp = await SendOkAsync(LiseClient(), VoidRequest(person, scheduled, ifMatch: "2"), HttpStatusCode.NoContent, "the void");

        await AssertReachAsync(person, "VOIDED", "2026-06-30", (2026, 6));
    }

    /// <summary>
    /// <b>F (CI).</b> Replace. The same scheduled row (off from Wednesday 1 July 2026) is replaced by "off from Wednesday 15 July 2026"
    /// (<c>If-Match: "2"</c>, 200), June exported. They differ on 1 to 14 July, the first of which is 1 July: day before Tuesday 30
    /// June, month <b>June 2026</b>.
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> the replace route does not exist: the 200 assertion fails first. Under M-16:
    /// <b>red</b> (reach from 1 July).</para>
    /// </summary>
    [Fact]
    public async Task Replace_OffFrom1JulyBecomesOffFrom15July_ListsJune()
    {
        var person = await SeedHkPersonAsync();
        await RecordOnFromMarchAsync(person);
        var scheduled = await ScheduleOffFromJulyAsync(person);
        await SeedExportAsync(person, 2026, 6);

        using var rsp = await SendOkAsync(LiseClient(),
            ReplaceRequest(person, scheduled, new { effectiveFrom = "2026-07-15", onFlexScheme = false }, ifMatch: "2"), HttpStatusCode.OK, "the replace");

        await AssertReachAsync(person, "REPLACED", "2026-06-30", (2026, 6));
    }

    /// <summary>
    /// <b>F (CI), R-D26 (R-5a-80).</b> No upper bound and no look at the calendar, and every later paid month is listed. HR records "off
    /// from Monday 1 June 2026" for a person whose May, June and July 2026 are all exported (July after the 30 June clock). The reach
    /// starts on Sunday 31 May, so exactly three rows land, May, June and July, each with one trigger of the write's own event and
    /// <c>EffectiveFrom</c> 2026-05-31.
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> nothing is listed. A reach that stopped at today's month would list May and
    /// June and fail the three-month assertion (July is ahead of the calendar).</para>
    /// </summary>
    [Fact]
    public async Task ChangeFromMay_ListsEveryLaterExportedMonth_AheadOfTheCalendarToo()
    {
        var person = await SeedHkPersonAsync();
        await SeedExportAsync(person, 2026, 5);
        await SeedExportAsync(person, 2026, 6);
        await SeedExportAsync(person, 2026, 7);

        using var rsp = await SendOkAsync(LiseClient(),
            PutRequest(person, new { effectiveFrom = "2026-06-01", onFlexScheme = false }, ifNoneMatchStar: true), HttpStatusCode.OK, "the create");

        await AssertReachAsync(person, "CREATED", "2026-05-31", (2026, 5), (2026, 6), (2026, 7));
    }

    /// <summary>
    /// <b>F (CI), R-D26 (R-5a-80).</b> A membership change wholly in the future lists a month exported ahead of the calendar. HR records
    /// "off from Wednesday 15 July 2026" (after the 30 June clock) for a person whose July 2026 is already exported. The day before is
    /// Tuesday 14 July, so exactly one row lands: July 2026, <c>EffectiveFrom</c> 2026-07-14. (Their June is exported too and is NOT
    /// listed: the reach starts in July.)
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> nothing is listed. A reach clipped at the current month would drop July and
    /// list nothing.</para>
    /// </summary>
    [Fact]
    public async Task ChangeWhollyInTheFuture_ListsTheMonthExportedAhead()
    {
        var person = await SeedHkPersonAsync();
        await SeedExportAsync(person, 2026, 6);
        await SeedExportAsync(person, 2026, 7);

        using var rsp = await SendOkAsync(LiseClient(),
            PutRequest(person, new { effectiveFrom = "2026-07-15", onFlexScheme = false }, ifNoneMatchStar: true), HttpStatusCode.OK, "the future-dated create");

        await AssertReachAsync(person, "CREATED", "2026-07-14", (2026, 7));
    }

    /// <summary>
    /// <b>R (CI).</b> REF:269 item 8 and R5: a write that changes no day's resolved membership lists nothing. May 2026 is exported. A
    /// person "on" from Monday 2 March 2026 is superseded from Monday 1 June 2026 by a row that changes the regime only (<c>OVERTIME</c>,
    /// still on). A second person's row from 1 June holds a regime and "not recorded" membership (null); it is saved again at the same
    /// date with an explicit "on" (an update in place). Both writes answer 200 and no worklist row exists for either person.
    /// <para><b>Red conditions (R, not F).</b> It holds on <c>19cf6280</c> too (no write lists anything there); it pins the ruling. It
    /// goes red if the reach compared raw values (a regime change, or null against true, would be a "difference"); the Unit mutation
    /// <c>15012-T/L-1</c> (flags compared raw) reddens the null-to-on half in <c>HrFactsReachStartTests</c>. No Docker mutation is claimed.</para>
    /// </summary>
    [Fact]
    public async Task RegimeOnlyEdit_AndNullToExplicitOn_ListNothing()
    {
        var person = await SeedHkPersonAsync();
        await RecordOnFromMarchAsync(person);
        var other = await SeedHkPersonAsync();
        using (await SendOkAsync(LiseClient(),
                   PutRequest(other, new { effectiveFrom = "2026-06-01", overtimeRegime = "OVERTIME" }, ifNoneMatchStar: true), HttpStatusCode.OK, "set-up: null membership")) { }
        await SeedExportAsync(person, 2026, 5);
        await SeedExportAsync(other, 2026, 5);

        using (await SendOkAsync(LiseClient(),
                   PutRequest(person, new { effectiveFrom = "2026-06-01", overtimeRegime = "OVERTIME", onFlexScheme = true }, ifMatch: "1"),
                   HttpStatusCode.OK, "the regime-only supersede")) { }
        using (await SendOkAsync(LiseClient(),
                   PutRequest(other, new { effectiveFrom = "2026-06-01", overtimeRegime = "OVERTIME", onFlexScheme = true }, ifMatch: "1"),
                   HttpStatusCode.OK, "null to explicit on")) { }

        Assert.Empty(await WorklistAsync(person));
        Assert.Empty(await WorklistAsync(other));
    }

    /// <summary>
    /// The person's worklist is exactly the given months (<c>EXPORTED_MONTH</c> rows, in order), each with ONE trigger: kind
    /// <c>HR_FACTS_CHANGE</c>, the event id of the person's latest <c>EmployeeHrFactsChanged</c> (the write's own, whose action is
    /// <paramref name="action"/>), <c>EffectiveFrom</c> <paramref name="effectiveFrom"/> and the actor; and no figures (no skip-path
    /// report: membership lists no settled year).
    /// </summary>
    private async Task AssertReachAsync(string person, string action, string effectiveFrom, params (int Year, int Month)[] months)
    {
        var events = await ReadEventsAsync(person);
        var own = events[^1];
        Assert.Equal(action, own.Payload.GetProperty("action").GetString());

        var rows = await WorklistAsync(person);
        Assert.Equal(months, rows.Select(r => (r.Year.GetValueOrDefault(), r.Month.GetValueOrDefault())).ToArray());
        foreach (var row in rows)
        {
            Assert.Equal("EXPORTED_MONTH", row.Kind);
            var trigger = Assert.Single(row.Triggers);
            Assert.Multiple(
                () => Assert.Equal(TriggerKind, trigger.GetProperty("kind").GetString()),
                () => Assert.Equal(own.EventId, trigger.GetProperty("eventId").GetGuid()),
                () => Assert.Equal(effectiveFrom, trigger.GetProperty("effectiveFrom").GetString()),
                () => Assert.Equal(Lise, trigger.GetProperty("actorId").GetString()),
                () => Assert.False(trigger.TryGetProperty("storedUse", out _), "an HR-facts trigger carries no storedUse"),
                () => Assert.False(trigger.TryGetProperty("wouldBeUse", out _), "an HR-facts trigger carries no wouldBeUse"));
        }
    }
}
