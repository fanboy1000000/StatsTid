using System.Net;
using System.Text.Json;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Tests.Regression.HrFollowUp;

/// <summary>
/// S153 / TASK-15316 (PLAN-s153 C9; REFINEMENT-s153-r3 section 7, P-9) — HR's list of what payroll
/// has not received: undelivered messages and given-up payouts. Waiting payouts are in
/// <see cref="HrFollowUpPayrollWaitingTests"/>.
///
/// <para>
/// <b>Red conditions (GATE).</b> Before TASK-15316 the route does not exist (404 where 200 or 403 is
/// expected), and before TASK-15310 seeding fails on <c>relation "payroll_deliveries" does not
/// exist</c>. Each test names the mutation of the finished code that must fail it.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class HrFollowUpPayrollEndpointTests : HrPayrollUndeliveredFixture
{
    /// <summary>Red conditions: swap the 4xx and 5xx reasons; give a reason to a message not yet
    /// tried; map by 4xx/5xx only (the 302 row); leave out the CORRECTION kind.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task Messages_ReasonFollowsTheLastAnswer()
    {
        var cases = new (string Id, int Attempts, int? Status, string? Reason)[]
        {
            ("msg_400", 1, 400, "REFUSED"),
            ("msg_422", 3, 422, "REFUSED"),
            ("msg_499", 1, 499, "REFUSED"),
            ("msg_500", 2, 500, "PAYROLL_FAULT"),
            ("msg_503", 1, 503, "PAYROLL_FAULT"),
            ("msg_302", 1, 302, "PAYROLL_FAULT"),
            ("msg_noanswer", 4, null, "UNREACHABLE"),
            ("msg_untried", 0, null, null),
        };
        var created = At("2025-11-10T09:00:00Z");
        foreach (var c in cases)
        {
            await SeedEmployeeAsync(c.Id, OrgA);
            await SeedMessageAsync(c.Id, created = created.AddMinutes(1), attempts: c.Attempts, status: c.Status,
                error: c.Attempts == 0 ? null : $"raw error of {c.Id}");
        }
        // Waiting behind msg_422's export: listed, not yet tried, its own kind and month.
        await SeedMessageAsync("msg_422", At("2025-11-10T12:00:00Z"), kind: "CORRECTION", month: 9);

        var root = await ReadAsync(Hr());

        Assert.Equal(cases.Length + 1, root.GetProperty("count").GetInt32());
        var items = Items(root);
        foreach (var c in cases)
        {
            var item = Assert.Single(items, i => i.GetProperty("employeeId").GetString() == c.Id
                && i.GetProperty("kind").GetString() == "EXPORT");
            Assert.Equal(c.Reason, item.GetProperty("reason").GetString());
            Assert.Equal(c.Attempts, item.GetProperty("attempts").GetInt32());
            Assert.Equal($"Seeded {c.Id}", item.GetProperty("displayName").GetString());
            Assert.Equal(OrgA, item.GetProperty("orgId").GetString());
            Assert.Equal(2025, item.GetProperty("year").GetInt32());
            Assert.Equal(10, item.GetProperty("month").GetInt32());
            AssertNull(item, "entitlementType", "entitlementYear", "missingPayCode", "errorDetail");
        }

        var correction = Assert.Single(items, i => i.GetProperty("kind").GetString() == "CORRECTION");
        Assert.Equal("msg_422", correction.GetProperty("employeeId").GetString());
        Assert.Equal(9, correction.GetProperty("month").GetInt32());
        Assert.Equal(0, correction.GetProperty("attempts").GetInt32());
        AssertNull(correction, "reason", "errorDetail");
    }

    /// <summary>Red conditions: order by employee, kind or newest first; take "today" or a row's day
    /// from the UTC calendar; count elapsed 24-hour periods; return items with <c>summary=true</c>;
    /// list a delivered message.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task Waiting_OldestFirst_InCopenhagenCalendarDays_AndSummaryHasNoItems()
    {
        await SeedEmployeeAsync("age_b", OrgA);
        await SeedEmployeeAsync("age_a", OrgA);
        await SeedEmployeeAsync("age_c", OrgA);
        await SeedEmployeeAsync("age_d", OrgA);
        await SeedEmployeeAsync("age_done", OrgA);

        // 10 Nov 00:30 in Copenhagen: two days.
        await SeedMessageAsync("age_a", At("2025-11-09T23:30:00Z"));
        // 9 Nov 00:30 in Copenhagen, though 8 Nov in UTC: the oldest, three days.
        await SeedSettlementAsync("age_b");
        await SeedGivenUpAsync("age_b", At("2025-11-08T23:30:00Z"));
        // Noon on 10 Nov: two days, though only 35 hours and one UTC calendar day.
        await SeedMessageAsync("age_d", At("2025-11-10T12:00:00Z"));
        // 12 Nov 00:10 in Copenhagen: today.
        await SeedMessageAsync("age_c", At("2025-11-11T23:10:00Z"));
        await SeedMessageAsync("age_done", At("2025-11-01T08:00:00Z"), attempts: 1, status: 200,
            deliveredAt: At("2025-11-01T08:00:05Z"));

        var root = await ReadAsync(Hr());

        Assert.Equal("2025-11-12", root.GetProperty("today").GetString());
        Assert.Equal(4, root.GetProperty("count").GetInt32());
        Assert.Equal("2025-11-09", root.GetProperty("oldestAnchor").GetString());
        Assert.Equal(new[] { "age_b", "age_a", "age_d", "age_c" }, Employees(root));
        Assert.Equal(new[] { 3, 2, 2, 0 }, Items(root).Select(i => i.GetProperty("daysWaiting").GetInt32()).ToArray());
        Assert.Equal(
            new[] { At("2025-11-08T23:30:00Z"), At("2025-11-09T23:30:00Z"), At("2025-11-10T12:00:00Z"), At("2025-11-11T23:10:00Z") },
            Items(root).Select(i => i.GetProperty("waitingSince").GetDateTimeOffset()).ToArray());

        var summary = await ReadAsync(Hr(), "?summary=true");
        Assert.Equal(4, summary.GetProperty("count").GetInt32());
        Assert.Equal("2025-11-09", summary.GetProperty("oldestAnchor").GetString());
        AssertNull(summary, "items");

        var empty = await ReadAsync(Hr(OrgB));
        Assert.Equal(0, empty.GetProperty("count").GetInt32());
        AssertNull(empty, "oldestAnchor");
        Assert.Empty(Items(empty));
    }

    /// <summary>Red conditions: drop the organisation filter (HR sees org B); scope by every role the
    /// caller holds, not the HR one; filter on active people (the leaver disappears); return
    /// <c>errorDetail</c> to HR.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task Scope_OwnOrganisationsAndLeavers_RawErrorOnlyForGlobalScope()
    {
        await SeedEmployeeAsync("scope_a", OrgA);
        await SeedEmployeeAsync("scope_left", OrgA);
        await SeedEmployeeAsync("scope_b", OrgB);
        await MarkLeaverAsync("scope_left");

        await SeedMessageAsync("scope_a", At("2025-11-07T09:00:00Z"), attempts: 1, status: 500, error: "RAW-A");
        await SeedMessageAsync("scope_left", At("2025-11-08T09:00:00Z"), attempts: 5, status: 500, error: "RAW-LEFT");
        await SeedMessageAsync("scope_b", At("2025-11-09T09:00:00Z"), attempts: 1, status: 400, error: "RAW-B");
        await SeedSettlementAsync("scope_left");
        await SeedGivenUpAsync("scope_left", At("2025-11-10T09:00:00Z"), error: "RAW-PAYOUT");

        var hrRoot = await ReadAsync(Hr());
        Assert.Equal(new[] { "scope_a", "scope_left", "scope_left" }, Employees(hrRoot));
        Assert.Equal(3, hrRoot.GetProperty("count").GetInt32());
        foreach (var item in Items(hrRoot))
            AssertNull(item, "errorDetail");
        Assert.DoesNotContain("RAW-", hrRoot.GetRawText());

        // HR in A who is also a leader in B sees A only.
        var mixed = Client(Token("mixed_s153", StatsTidRoles.LocalHR,
            new RoleScope(StatsTidRoles.LocalHR, OrgA, "ORG_ONLY"),
            new RoleScope(StatsTidRoles.LocalLeader, OrgB, "ORG_ONLY")));
        Assert.Equal(new[] { "scope_a", "scope_left", "scope_left" }, Employees(await ReadAsync(mixed)));

        var adminRoot = await ReadAsync(Admin());
        Assert.Equal(new[] { "scope_a", "scope_left", "scope_b", "scope_left" }, Employees(adminRoot));
        Assert.Equal(
            new[] { "RAW-A", "RAW-LEFT", "RAW-B", "RAW-PAYOUT" },
            Items(adminRoot).Select(i => i.GetProperty("errorDetail").GetString()).ToArray());
    }

    /// <summary>Red conditions: allow the route below <c>HROrAbove</c>; answer an empty 200 to HR
    /// without an HR organisation.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task EmployeeLeaderAndHrWithoutOrganisation_403()
    {
        foreach (var role in new[] { StatsTidRoles.Employee, StatsTidRoles.LocalLeader })
        {
            var client = Client(Token("low_s153", role, new RoleScope(role, OrgA, "ORG_ONLY")));
            var response = await client.GetAsync(Route);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        // Passes the policy, but its one scope type contributes no organisation.
        var noScope = Client(Token("noscope_s153", StatsTidRoles.LocalHR,
            new RoleScope(StatsTidRoles.LocalHR, OrgA, "ORG_AND_DESCENDANTS")));
        var refused = await noScope.GetAsync(Route);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        using var doc = JsonDocument.Parse(await refused.Content.ReadAsStringAsync());
        Assert.Equal("Access denied", doc.RootElement.GetProperty("error").GetString());
        Assert.Equal("No HR-level organisation scope", doc.RootElement.GetProperty("reason").GetString());
    }

    /// <summary>Given-up payouts HR can clear itself. Red conditions: show a fixed 10 tries; drop the
    /// special-holiday row; look for a prepared line by employee without the settlement's sequence;
    /// fill <c>year</c>/<c>month</c> or <c>missingPayCode</c> for a payout.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task GivenUpPayout_ThatHrCanClear_IsShownToHr()
    {
        await SeedEmployeeAsync("up_vac", OrgA);
        await SeedSettlementAsync("up_vac", sequence: 1, state: "REVERSED");
        await SeedPreparedLineAsync("up_vac", sequence: 1); // the earlier generation's line
        await SeedSettlementAsync("up_vac", sequence: 3); // settlement rows are odd, reversals even
        await SeedGivenUpAsync("up_vac", At("2025-11-07T09:00:00Z"), sequence: 3, attempts: 10);
        await SeedEmployeeAsync("up_special", OrgA);
        await SeedSettlementAsync("up_special", type: SpecialHoliday);
        await SeedGivenUpAsync("up_special", At("2025-11-08T09:00:00Z"), type: SpecialHoliday, attempts: 1);

        var root = await ReadAsync(Hr());

        Assert.Equal(new[] { "up_vac", "up_special" }, Employees(root));
        foreach (var (id, type, attempts) in new[] { ("up_vac", Vacation, 10), ("up_special", SpecialHoliday, 1) })
        {
            var item = Item(root, id);
            Assert.Equal("PAYOUT", item.GetProperty("kind").GetString());
            Assert.Equal("GIVEN_UP", item.GetProperty("reason").GetString());
            Assert.Equal(attempts, item.GetProperty("attempts").GetInt32());
            Assert.Equal(type, item.GetProperty("entitlementType").GetString());
            Assert.Equal(2024, item.GetProperty("entitlementYear").GetInt32());
            Assert.Equal($"Seeded {id}", item.GetProperty("displayName").GetString());
            Assert.Equal(OrgA, item.GetProperty("orgId").GetString());
            AssertNull(item, "year", "month", "missingPayCode", "errorDetail");
        }
    }

    /// <summary>Red conditions: show HR a termination, a settlement that is not SETTLED, one without
    /// payout days, or one already prepared (the collision); drop the unreadable event from the global
    /// list (an inner join on the person or the settlement).</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task GivenUpPayout_ThatHrCannotClear_IsForGlobalScopeOnly()
    {
        var ids = new[] { "no_term", "no_review", "no_days", "no_collided" };
        foreach (var id in ids)
            await SeedEmployeeAsync(id, OrgA);

        await SeedSettlementAsync("no_term", trigger: "TERMINATION");
        await SeedGivenUpAsync("no_term", At("2025-11-05T09:00:00Z"));
        await SeedSettlementAsync("no_review", state: "PENDING_REVIEW");
        await SeedGivenUpAsync("no_review", At("2025-11-06T09:00:00Z"));
        await SeedSettlementAsync("no_days", payoutDays: 0m);
        await SeedGivenUpAsync("no_days", At("2025-11-07T09:00:00Z"));
        // Given up after one try: the payout collided with a line that is already there.
        await SeedSettlementAsync("no_collided");
        await SeedPreparedLineAsync("no_collided");
        await SeedGivenUpAsync("no_collided", At("2025-11-08T09:00:00Z"), attempts: 1);
        // Given up after one try: the event could not be read, so it names nobody.
        await SeedGivenUpAsync(null, At("2025-11-09T09:00:00Z"), attempts: 1);

        var hrRoot = await ReadAsync(Hr());
        Assert.Empty(Items(hrRoot));
        Assert.Equal(0, hrRoot.GetProperty("count").GetInt32());

        var adminRoot = await ReadAsync(Admin());
        Assert.Equal(ids.Append("(unreadable)").ToArray(), Employees(adminRoot));
        Assert.Equal(5, adminRoot.GetProperty("count").GetInt32());
        foreach (var item in Items(adminRoot))
        {
            Assert.Equal("PAYOUT", item.GetProperty("kind").GetString());
            Assert.Equal("GIVEN_UP", item.GetProperty("reason").GetString());
        }

        var unreadable = Items(adminRoot)[4];
        Assert.Equal(1, unreadable.GetProperty("attempts").GetInt32());
        AssertNull(unreadable, "employeeId", "displayName", "orgId", "year", "month",
            "entitlementType", "entitlementYear", "missingPayCode");
        Assert.Equal(1, Items(adminRoot)[3].GetProperty("attempts").GetInt32());
    }

    /// <summary>The list reads the settlement row: payroll's inbox still says <c>DEAD_LETTER</c> here.
    /// Red conditions: decide "reversed" or "settled by hand" from the inbox; drop the reversal check
    /// or the reconciled check for global scope.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task GivenUpPayout_LeavesAtOnce_WhenReversedOrSettledByHand()
    {
        foreach (var id in new[] { "leave_hand", "leave_rev", "leave_stays" })
        {
            await SeedEmployeeAsync(id, OrgA);
            await SeedSettlementAsync(id);
        }
        await SeedGivenUpAsync("leave_hand", At("2025-11-07T09:00:00Z"));
        await SeedGivenUpAsync("leave_rev", At("2025-11-08T09:00:00Z"));
        await SeedGivenUpAsync("leave_stays", At("2025-11-09T09:00:00Z"));
        Assert.Equal(new[] { "leave_hand", "leave_rev", "leave_stays" }, Employees(await ReadAsync(Hr())));

        var request = new HttpRequestMessage(HttpMethod.Post,
            $"/api/vacation-settlements/leave_hand/{Vacation}/2024/reconcile-payout");
        request.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        var reconciled = await Hr().SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, reconciled.StatusCode);
        await ExecAsync("UPDATE vacation_settlements SET settlement_state = 'REVERSED' WHERE employee_id = @p0", "leave_rev");

        Assert.Equal(new[] { "leave_stays" }, Employees(await ReadAsync(Hr())));
        Assert.Equal(new[] { "leave_stays" }, Employees(await ReadAsync(Admin())));
    }
}
