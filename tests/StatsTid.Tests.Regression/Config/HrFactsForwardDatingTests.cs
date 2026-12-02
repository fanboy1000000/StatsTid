using System.Net;
using System.Text.Json;
using StatsTid.Tests.Regression.Security;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S150 TASK-15012-T (AC-1.3; P-10, P-14, REF:171, REF:175; R-D27) - HR can record a change of a person's HR facts for the future,
/// and a save dated before a scheduled change is refused, naming that change.
///
/// <para>
/// <b>In plain language.</b> HR knows that Jonas leaves the flex scheme on 1 July. Until now HR had to wait for the day. Now HR
/// records it today, dated 1 July, and the record is a <i>scheduled</i> change: the screen's read shows it, and the person's current
/// record (as of today) is unchanged. A later save is accepted if it is dated on or after the scheduled change's start. A save dated
/// before it would rewrite history the scheduled change sits on, so it is refused, and the refusal names the scheduled change (its id
/// and its start), so HR knows what to void or replace first. "Never before the open row" stays: a save before an already-started
/// open row is still refused (<c>EmployeeHrFactsTests.BeforeCurrentRow_400_NamesItsStart</c>, unedited).
/// </para>
///
/// <para>
/// <b>Fixture.</b> <see cref="HrFactsWriteTestBase"/> (clock Tuesday 30 June 2026). Dates checked: Monday 2 March 2026, Tuesday 30
/// June 2026, Wednesday 1 July 2026, Monday 3 August 2026. Docker-gated: <b>CI-pending</b>. The re-pinned
/// <c>EmployeeHrFactsTests.FutureDate_Accepted_StoredAsAScheduledRow</c> (formerly <c>FutureDate_400_NothingWritten</c>) is the
/// other half of AC-1.3's "a save dated after today succeeds".
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class HrFactsForwardDatingTests : HrFactsWriteTestBase, IClassFixture<DepartedSelfHostFixture>
{
    public HrFactsForwardDatingTests(DepartedSelfHostFixture fx) : base(fx)
    {
    }

    /// <summary>
    /// <b>F (CI).</b> AC-1.3, P-10. A save dated Wednesday 1 July 2026, the day after the 30 June clock, with no row: 200, ETag
    /// <c>"1"</c>, one open row from 1 July (version 1). A read as of the clock's day answers "not recorded" and names the scheduled row
    /// (<c>liveVersion</c> 1, <c>liveEffectiveFrom</c> 2026-07-01, <c>liveFactsId</c> the row's id); a read as of 1 July answers the row's
    /// values.
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> the save answers 400 <c>EFFECTIVE_FROM_NOT_TODAY_OR_PAST</c>, so the status
    /// assertion fails first; the GET has no <c>liveFactsId</c> there.</para>
    /// </summary>
    [Fact]
    public async Task SaveDatedAfterToday_Succeeds_AndTheReadNamesTheScheduledRow()
    {
        var person = await SeedHkPersonAsync();

        using var rsp = await SendOkAsync(LiseClient(),
            PutRequest(person, new { effectiveFrom = "2026-07-01", onFlexScheme = false }, ifNoneMatchStar: true), HttpStatusCode.OK, "the future-dated save");

        Assert.Equal("\"1\"", rsp.Headers.ETag?.Tag);
        var row = Assert.Single(await ReadRowsAsync(person));
        Assert.Equal(((bool?)false, new DateOnly(2026, 7, 1), (DateOnly?)null, 1L, "ACTIVE"), (row.Flex, row.From, row.To, row.Version, row.Status));

        var today = await GetFactsAsync(LiseClient(), person, "2026-06-30");
        Assert.Equal(JsonValueKind.Null, today.GetProperty("onFlexScheme").ValueKind);
        Assert.Equal(1L, today.GetProperty("liveVersion").GetInt64());
        Assert.Equal("2026-07-01", today.GetProperty("liveEffectiveFrom").GetString());
        Assert.Equal(row.FactsId, today.GetProperty("liveFactsId").GetGuid());

        var onTheDay = await GetFactsAsync(LiseClient(), person, "2026-07-01");
        Assert.False(onTheDay.GetProperty("onFlexScheme").GetBoolean());
        Assert.Equal("2026-07-01", onTheDay.GetProperty("effectiveFrom").GetString());
    }

    /// <summary>
    /// <b>F (CI).</b> AC-1.3, P-14. A person "on" from Monday 2 March 2026 with a scheduled "off from Wednesday 1 July 2026" (version 2)
    /// is saved with a date before the scheduled row: (1) Tuesday 30 June 2026 (today, the day before it) and (2) Monday 2 March 2026
    /// (the start of the row before it). Each is refused: 400, <c>fields</c> exactly
    /// <c>[{ EffectiveFrom, BEFORE_SCHEDULED_ROW, nearestValid ["2026-07-01"] }]</c> (the scheduled row's start) and the scheduled row's
    /// id in <c>scheduledFactsId</c>; nothing written.
    /// <para><b>Red conditions (F).</b> On <c>19cf6280</c> the set-up's scheduled save answers 400 (a future date), and without the
    /// refusal a date before the open row would supersede or update the wrong row.</para>
    /// </summary>
    [Theory]
    [InlineData("2026-06-30")]
    [InlineData("2026-03-02")]
    public async Task SaveBeforeAScheduledRow_Refused_NamingIt_NothingWritten(string date)
    {
        var person = await SeedHkPersonAsync();
        await RecordOnFromMarchAsync(person);
        var scheduled = await ScheduleOffFromJulyAsync(person);
        var before = await TrailAsync(person);

        using var rsp = await LiseClient().SendAsync(PutRequest(person, new { effectiveFrom = date, onFlexScheme = true }, ifMatch: "2"));

        await EmployeeHrFactsTests.AssertFieldRefusalAsync(rsp, "EffectiveFrom", "BEFORE_SCHEDULED_ROW", new[] { "2026-07-01" });
        using var doc = JsonDocument.Parse(await rsp.Content.ReadAsStringAsync());
        Assert.Equal(scheduled, doc.RootElement.GetProperty("scheduledFactsId").GetGuid());
        Assert.Equal(before, await TrailAsync(person));
    }

    /// <summary>
    /// <b>R (CI)</b> (REF:59). A save dated exactly the scheduled row's start updates that row in place: the same person as above, the
    /// scheduled row "off from Wednesday 1 July 2026" saved "on" at 1 July (<c>If-Match: "2"</c>): 200, ETag <c>"3"</c>, the same row id,
    /// version 3, still open and not voided; one more audit row, <c>UPDATED</c>.
    /// <para><b>Red conditions (R, not F).</b> The in-place arm exists before the sprint (for a row that has started); the fact pins that
    /// the scheduled-row refusal does not take the date of the scheduled row's own start (an off-by-one in the refusal would answer
    /// <c>BEFORE_SCHEDULED_ROW</c> for 1 July).</para>
    /// </summary>
    [Fact]
    public async Task SaveOnTheScheduledRowsStart_UpdatesItInPlace()
    {
        var person = await SeedHkPersonAsync();
        await RecordOnFromMarchAsync(person);
        var scheduled = await ScheduleOffFromJulyAsync(person);
        var auditBefore = (await ReadAuditAsync(person)).Count;

        using var rsp = await SendOkAsync(LiseClient(),
            PutRequest(person, new { effectiveFrom = "2026-07-01", onFlexScheme = true }, ifMatch: "2"), HttpStatusCode.OK, "the same-date save");

        Assert.Equal("\"3\"", rsp.Headers.ETag?.Tag);
        var row = Assert.Single(await ReadRowsAsync(person), r => r.FactsId == scheduled);
        Assert.Equal(((bool?)true, new DateOnly(2026, 7, 1), (DateOnly?)null, 3L, "ACTIVE"), (row.Flex, row.From, row.To, row.Version, row.Status));
        var audit = await ReadAuditAsync(person);
        Assert.Equal(auditBefore + 1, audit.Count);
        Assert.Equal("UPDATED", audit[^1].Action);
    }

    /// <summary>
    /// <b>R (CI)</b> (REF:59). A save dated after the scheduled row's start supersedes it: the scheduled "off from Wednesday 1 July 2026"
    /// (version 2) saved "on" from Monday 3 August 2026 (<c>If-Match: "2"</c>): 200, ETag <c>"3"</c>; the scheduled row now ends on 3
    /// August and the new row is open from then (version 3), both ACTIVE.
    /// <para><b>Red conditions (R, not F).</b> It pins the supersede arm of a forward-dated chain; on <c>19cf6280</c> its set-up is
    /// refused.</para>
    /// </summary>
    [Fact]
    public async Task SaveAfterAScheduledRow_SupersedesIt()
    {
        var person = await SeedHkPersonAsync();
        await RecordOnFromMarchAsync(person);
        var scheduled = await ScheduleOffFromJulyAsync(person);

        using var rsp = await SendOkAsync(LiseClient(),
            PutRequest(person, new { effectiveFrom = "2026-08-03", onFlexScheme = true }, ifMatch: "2"), HttpStatusCode.OK, "the later save");

        Assert.Equal("\"3\"", rsp.Headers.ETag?.Tag);
        var rows = await ReadRowsAsync(person);
        Assert.Equal(3, rows.Count);
        var old = rows.Single(r => r.FactsId == scheduled);
        Assert.Equal((new DateOnly(2026, 7, 1), (DateOnly?)new DateOnly(2026, 8, 3), "ACTIVE"), (old.From, old.To, old.Status));
        var next = rows.Single(r => r.From == new DateOnly(2026, 8, 3));
        Assert.Equal(((bool?)true, (DateOnly?)null, 3L, "ACTIVE"), (next.Flex, next.To, next.Version, next.Status));
    }
}
