using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using StatsTid.Tests.Regression.Organisation;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S150 TASK-15011-T (AC-1.3; P-11, REF:172; R-D12, R-D18, R-D23, R-D24) - a custom not yet started can be voided.
///
/// <para>
/// <b>In plain language.</b> An administrator who recorded a custom by mistake, before it started, can void it. The row stays,
/// marked <c>VOIDED</c> with its dates, so the history shows it; it no longer blocks a corrected custom on the same day. Voiding
/// writes the same four records every customs write does (the row, an audit row, an event, an audit-projection row) and, like any
/// customs write, lists on HR's worklist the paid months and settled years its days reach: none when the custom lies beyond them. A
/// custom that has started cannot be voided (withdraw it instead), and a voided one cannot be withdrawn, reinstated or voided again.
/// </para>
///
/// <para>
/// <b>Fixture.</b> <see cref="CustomaryDayWriteTestBase"/> (clock Tuesday 30 June 2026; a custom not yet started is valid from
/// Wednesday 1 July 2026). The customs rows are seeded by SQL so no earlier write adds records. Docker-gated: <b>CI-pending</b>.
/// </para>
///
/// <para>
/// <b>Expected values come from the spec</b> (AC-1.3, REF:172, R-D18, R-D23, R-D24), not from the code. "Not yet started" is a start
/// after today (the clock). The void reaches the custom's own days from its start; when those lie in no exported month and no
/// settled year nothing else is written, and when one lies in a settled year's window and on or before its boundary the year is
/// listed (R-D12; the same date rule every dated writer uses).
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class CustomaryDayVoidTests : CustomaryDayWriteTestBase
{
    private static readonly DateOnly July1 = new(2026, 7, 1);

    /// <summary>
    /// <b>F (CI).</b> Voiding a custom not yet started (Thursday 24 December 2027, valid from Wednesday 1 July 2026), a day beyond every
    /// paid month and every settled year (the employee's only export is March 2026; year 2025 ends 31 December 2026), answers 200 with
    /// status <c>VOIDED</c>, its dates kept and version 2, and writes exactly: one audit row (<c>VOIDED</c>, version 1 to 2, the actor),
    /// one <c>CustomaryDayChanged</c> event (action <c>VOIDED</c>, the dates) on the institution's stream, one audit-projection row for
    /// it (tenant-targeted at STY01, resource the custom), and nothing else: no worklist row and no worklist event.
    /// <para><b>Red conditions (F).</b> On <c>f717007d</c> the void route does not exist: the request answers 404 and the first assertion
    /// (200) fails. Under mutation <c>15011-T/L-5</c> (no pay-inputs lock) this fact stays green (the lock fact is red); under
    /// <c>L-6</c> (the settled-year half of the hand-off dropped) it stays green too, which is why the next fact exists.</para>
    /// </summary>
    [Fact]
    public async Task VoidANotYetStartedCustom_BeyondEveryPaidMonthAndSettledYear_WritesTheFourRecordsAndNothingElse()
    {
        var employee = await SeedPaidEmployeeAsync();
        var customId = await SeedCustomAsync("STY01", new DateOnly(2027, 12, 24), recurring: null, July1, validTo: null);
        var projectionBefore = await CustomaryDaysTests.ScalarLongAsync(Cs, "SELECT COUNT(*) FROM audit_projection");

        var body = await PostOkAsync(LocalAdmin(), $"/api/config/STY01/customary-days/{customId}/void", null, HttpStatusCode.OK, "the void");

        Assert.Multiple(
            () => Assert.Equal("VOIDED", body.GetProperty("status").GetString()),
            () => Assert.Equal("2026-07-01", body.GetProperty("validFrom").GetString()),
            () => Assert.Equal(JsonValueKind.Null, body.GetProperty("validTo").ValueKind),
            () => Assert.Equal(2L, body.GetProperty("version").GetInt64()));
        Assert.Equal("VOIDED", await CustomaryDaysTests.ScalarStringAsync(Cs, "SELECT status FROM customary_days WHERE custom_id = @c", ("c", customId)));

        var audit = Assert.Single(await CustomaryDaysTests.ReadAuditAsync(Cs, customId));
        Assert.Equal(("VOIDED", (long?)1L, (long?)2L, Actor), (audit.Action, audit.VersionBefore, audit.VersionAfter, audit.ActorId));
        Assert.Equal("2026-07-01", audit.NewData!.Value.GetProperty("validFrom").GetString());
        Assert.Equal(JsonValueKind.Null, audit.NewData.Value.GetProperty("validTo").ValueKind);

        var events = await CustomaryDaysTests.ReadEventsAsync(Cs, "STY01", customId);
        var voidEvent = Assert.Single(events);
        Assert.Equal("VOIDED", voidEvent.Payload.GetProperty("action").GetString());
        Assert.Equal("2026-07-01", voidEvent.Payload.GetProperty("validFrom").GetString());
        Assert.Equal(1L, await CustomaryDaysTests.ScalarLongAsync(Cs, "SELECT COUNT(*) FROM audit_projection WHERE event_id = @e", ("e", voidEvent.EventId)));
        Assert.Equal("TENANT_TARGETED", await CustomaryDaysTests.ScalarStringAsync(Cs, "SELECT visibility_scope FROM audit_projection WHERE event_id = @e", ("e", voidEvent.EventId)));
        Assert.Equal("STY01", await TransferWriteTests.ProjectionTargetOrgAsync(Cs, voidEvent.EventId));
        Assert.Equal(customId.ToString(), await TransferWriteTests.ProjectionTargetResourceAsync(Cs, voidEvent.EventId));

        // Nothing else: no worklist row or event for the employee, and exactly one new audit-projection row (the void's own).
        Assert.Empty(await WorklistAsync(employee));
        Assert.Equal(0L, await CustomaryDaysTests.ScalarLongAsync(Cs, "SELECT COUNT(*) FROM outbox_events WHERE event_type = 'BackdateWorklistRowCreated'"));
        Assert.Equal(1L, await CustomaryDaysTests.ScalarLongAsync(Cs, "SELECT COUNT(*) FROM outbox_events WHERE stream_id = 'customary-days-STY01'"));
        Assert.Equal(projectionBefore + 1, await CustomaryDaysTests.ScalarLongAsync(Cs, "SELECT COUNT(*) FROM audit_projection"));
    }

    /// <summary>
    /// <b>F (CI).</b> R-D12, R-D24. A not-yet-started custom's days can still lie inside a settled year: a custom for Wednesday 8 July
    /// 2026, valid from Wednesday 1 July 2026, voided, lies in holiday year 2025's window (1 September 2025 to 31 August 2026) and on
    /// or before its valuation boundary (31 December 2026), so the void lists that year: exactly one row, (<c>VACATION</c>, 2025)
    /// (<c>SETTLED_YEAR</c>), with ONE trigger of kind <c>CUSTOMARY_DAY_CHANGE</c> pointing at the void's own event, <c>EffectiveFrom</c>
    /// 2026-07-08 (the first day reached), no figures. No exported-month row lands: the employee's only export is March 2026, and
    /// 8 July 2026 is after the end of the current month (the clock is 30 June).
    /// <para><b>Red conditions (F).</b> On <c>f717007d</c> the void route does not exist (404), so the 200 assertion fails. Under
    /// mutation <c>15011-T/L-6</c> (the settled-year half of the hand-off dropped) the void answers 200 and lists nothing:
    /// <c>Assert.Single</c> on the rows fails with an empty list.</para>
    /// </summary>
    [Fact]
    public async Task VoidANotYetStartedCustom_InsideASettledYear_ListsTheSettledYear_OneTrigger()
    {
        var employee = await SeedPaidEmployeeAsync();
        var customId = await SeedCustomAsync("STY01", new DateOnly(2026, 7, 8), recurring: null, July1, validTo: null);

        await PostOkAsync(LocalAdmin(), $"/api/config/STY01/customary-days/{customId}/void", null, HttpStatusCode.OK, "the void");

        var eventId = await CustomEventIdAsync("STY01", customId, "VOIDED");
        var row = Assert.Single(await WorklistAsync(employee));
        Assert.Equal(("SETTLED_YEAR", "VACATION", 2025), (row.Kind, row.EntitlementType, row.EntitlementYear));
        Assert.Single(row.Triggers);
        AssertTrigger(row, 0, eventId, "2026-07-08");
    }

    /// <summary>
    /// <b>F (CI).</b> Voiding a custom that has started is refused with 409 <c>Customary day has already started</c> and nothing is
    /// written (no row change, audit row, event, projection row or worklist row): a custom valid from Thursday 1 January 2026, and one
    /// valid from today, Tuesday 30 June 2026 (a custom in force today has started).
    /// <para><b>Red conditions (F).</b> On <c>f717007d</c> the void route does not exist: it answers 404 and the 409 assertion fails.
    /// A void that tested "valid from before today" (not "on or before") would void the today-dated custom and fail its arm.</para>
    /// </summary>
    [Fact]
    public async Task VoidAStartedCustom_Refused409_NothingWritten()
    {
        await SeedPaidEmployeeAsync();
        var started = await SeedCustomAsync("STY01", new DateOnly(2026, 3, 11), recurring: null, new DateOnly(2026, 1, 1), validTo: null);
        var startsToday = await SeedCustomAsync("STY01", new DateOnly(2026, 12, 24), recurring: null, Clock, validTo: null);
        var before = await SnapshotAsync("STY01", started, startsToday);

        foreach (var customId in new[] { started, startsToday })
        {
            using var rsp = await LocalAdmin().PostAsync($"/api/config/STY01/customary-days/{customId}/void", content: null);
            Assert.Equal(HttpStatusCode.Conflict, rsp.StatusCode);
            await CustomaryDaysTests.AssertBodyAsync(rsp, ("error", "Customary day has already started"));
            Assert.Equal(before, await SnapshotAsync("STY01", started, startsToday));
        }
    }

    /// <summary>
    /// <b>F (CI).</b> A voided custom no longer blocks its day. A custom for Thursday 24 December 2026 (valid from 1 July 2026) is seeded;
    /// a second create for the same day, scope and start is refused 409 (the overlap guard: the precondition); the first is voided; the
    /// same create is then accepted, 201.
    /// <para><b>Red conditions (F).</b> On <c>f717007d</c> the void route does not exist (404), so the void assertion fails. Under
    /// mutation <c>15011-T/L-9</c> (the overlap guard no longer skips a voided row) the final create answers 409 and fails the 201
    /// assertion.</para>
    /// </summary>
    [Fact]
    public async Task AVoidedCustom_NoLongerBlocksItsDay()
    {
        var admin = LocalAdmin();
        var first = await SeedCustomAsync("STY01", new DateOnly(2026, 12, 24), recurring: null, July1, validTo: null);
        var again = SingleDateBody("2026-12-24", validFrom: "2026-07-01");

        using (var blocked = await admin.PostAsJsonAsync("/api/config/STY01/customary-days", again))
        {
            Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
            Assert.Equal(first, (await blocked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("conflictingCustomId").GetGuid());
        }

        await PostOkAsync(admin, $"/api/config/STY01/customary-days/{first}/void", null, HttpStatusCode.OK, "the void");

        var (second, _) = await CreateAsync(admin, "STY01", again);
        Assert.NotEqual(first, second);
        Assert.Equal("ACTIVE", await CustomaryDaysTests.ScalarStringAsync(Cs, "SELECT status FROM customary_days WHERE custom_id = @c", ("c", second)));
    }

    /// <summary>
    /// <b>F (CI).</b> R-D23. The list returns a voided row with <c>status: "VOIDED"</c> (and its dates), next to an active row with
    /// <c>status: "ACTIVE"</c>; and withdraw, reinstate and void of the voided row each answer 409 <c>Customary day is voided</c> and
    /// write nothing.
    /// <para><b>Red conditions (F).</b> On <c>f717007d</c> the list rows carry no <c>status</c> (<c>GetProperty("status")</c> throws) and
    /// the three writes answer 409 with another body or 404 for the void route. A list that hid voided rows fails the
    /// "voided row is listed" assertion; a write that answered 404 (a lock that skipped voided rows) fails the body assertion.</para>
    /// </summary>
    [Fact]
    public async Task AVoidedCustom_IsListedWithItsStatus_AndRefusesWithdrawReinstateAndVoid_NothingWritten()
    {
        var admin = LocalAdmin();
        var voided = await SeedCustomAsync("STY01", new DateOnly(2026, 12, 24), recurring: null, July1, validTo: null, status: "VOIDED");
        var active = await SeedCustomAsync("STY01", new DateOnly(2026, 12, 31), recurring: null, July1, validTo: null);

        var list = (await admin.GetFromJsonAsync<JsonElement>("/api/config/STY01/customary-days")).EnumerateArray().ToList();
        var listedVoided = Assert.Single(list, e => e.GetProperty("customId").GetGuid() == voided);
        Assert.Equal("VOIDED", listedVoided.GetProperty("status").GetString());
        Assert.Equal("2026-07-01", listedVoided.GetProperty("validFrom").GetString());
        Assert.Equal("ACTIVE", Assert.Single(list, e => e.GetProperty("customId").GetGuid() == active).GetProperty("status").GetString());

        var before = await SnapshotAsync("STY01", voided, active);
        var calls = new (string Action, object? Body)[]
        {
            ("withdraw", new { validTo = "2026-08-01" }),
            ("reinstate", new { validFrom = "2026-08-01" }),
            ("void", null),
        };
        foreach (var (action, body) in calls)
        {
            using var rsp = body is null
                ? await admin.PostAsync($"/api/config/STY01/customary-days/{voided}/{action}", content: null)
                : await admin.PostAsJsonAsync($"/api/config/STY01/customary-days/{voided}/{action}", body);
            Assert.True(rsp.StatusCode == HttpStatusCode.Conflict, $"{action} of a voided custom should answer 409, got {(int)rsp.StatusCode}");
            await CustomaryDaysTests.AssertBodyAsync(rsp, ("error", "Customary day is voided"));
            Assert.Equal(before, await SnapshotAsync("STY01", voided, active));
        }
    }

    /// <summary>
    /// <b>F (CI).</b> The void's self-scope answers are the LocalAdmin floor's, as the withdraw's: a LocalAdmin of STY02 voiding STY01's
    /// custom through STY01's address is 403 (<c>Actor scope does not cover target organization</c>); through STY02's own address it is
    /// 404 (<c>Customary day not found</c>: the row is bound to the address's organisation); a LocalAdmin of STY02 who also holds a
    /// LocalLeader scope over STY01 is 403 at STY01's address; a LocalHR of STY01 is refused at the policy (403); a GlobalAdmin addressing
    /// the unseeded STY99 is 403 (<c>Organization not found</c>). Each writes nothing, and the custom is still ACTIVE.
    /// <para><b>Red conditions (F).</b> On <c>f717007d</c> the void route does not exist, so arm 1 answers 404 and
    /// <c>Assert.Equal(HttpStatusCode.Forbidden, …)</c> fails first. A void whose scope check admitted a non-admin scope would answer 200
    /// on arm 3 or 4.</para>
    /// </summary>
    [Fact]
    public async Task Void_SelfScope_TheLocalAdminFloorHolds_NothingWritten()
    {
        var customId = await SeedCustomAsync("STY01", new DateOnly(2027, 12, 24), recurring: null, July1, validTo: null);
        var sty02Admin = CustomaryDaysTests.LocalAdminClient(Host, "LADM_S150_VOID_O", "STY02");
        var mixed = CustomaryDaysTests.MixedRoleClient(Host, "LADM_S150_VOID_M");
        var hr = TransferWriteTests.LocalHrClient(Host, "LHR_S150_VOID", "STY01");
        var global = TransferWriteTests.GlobalAdminClient(Host, "GADM_S150_VOID");
        var before = await SnapshotAsync("STY01", customId);

        var r1 = await sty02Admin.PostAsync($"/api/config/STY01/customary-days/{customId}/void", content: null);
        Assert.Equal(HttpStatusCode.Forbidden, r1.StatusCode);
        await CustomaryDaysTests.AssertBodyAsync(r1, ("error", "Access denied"), ("reason", "Actor scope does not cover target organization"));

        var r2 = await sty02Admin.PostAsync($"/api/config/STY02/customary-days/{customId}/void", content: null);
        Assert.Equal(HttpStatusCode.NotFound, r2.StatusCode);
        await CustomaryDaysTests.AssertBodyAsync(r2, ("error", "Customary day not found"));

        var r3 = await mixed.PostAsync($"/api/config/STY01/customary-days/{customId}/void", content: null);
        Assert.Equal(HttpStatusCode.Forbidden, r3.StatusCode);
        await CustomaryDaysTests.AssertBodyAsync(r3, ("error", "Access denied"), ("reason", "Actor scope does not cover target organization"));

        var r4 = await hr.PostAsync($"/api/config/STY01/customary-days/{customId}/void", content: null);
        Assert.Equal(HttpStatusCode.Forbidden, r4.StatusCode);

        var r5 = await global.PostAsync($"/api/config/STY99/customary-days/{customId}/void", content: null);
        Assert.Equal(HttpStatusCode.Forbidden, r5.StatusCode);
        await CustomaryDaysTests.AssertBodyAsync(r5, ("error", "Access denied"), ("reason", "Organization not found"));

        Assert.Equal(before, await SnapshotAsync("STY01", customId));
        Assert.Equal("ACTIVE", await CustomaryDaysTests.ScalarStringAsync(Cs, "SELECT status FROM customary_days WHERE custom_id = @c", ("c", customId)));
    }
}
