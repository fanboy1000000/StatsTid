using System.Net;
using System.Text.Json;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Approval;
using Xunit;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S154 TASK-15405-T, the month read (contract K1, A-19 server and A-20): <c>approval.blankWeekdays</c> holds the
/// stored blank days of a sent month and is empty otherwise, never null. The page never works them out itself.
///
/// <para>GATE: the field and the column are created by the sprint, so these join CI at CI-2. Docker-gated.</para>
/// </summary>
[Trait("Category", "Docker")]
[Collection("SendCommandMatrix")]
public sealed class SkemaBlankWeekdaysReadTests : SendBlankDaysTestBase
{
    public SkemaBlankWeekdaysReadTests(SendCommandMatrixFixture fx) : base(fx) { }

    private static async Task<string[]> ReadBlankWeekdaysAsync(HttpClient client, string emp)
    {
        var rsp = await client.GetAsync($"/api/skema/{emp}/month?year=2026&month=3");
        var raw = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.OK, $"month read: {(int)rsp.StatusCode}: {raw}");
        var approval = JsonDocument.Parse(raw).RootElement.GetProperty("approval");
        Assert.Equal(JsonValueKind.Object, approval.ValueKind);
        var blank = approval.GetProperty("blankWeekdays");
        Assert.Equal(JsonValueKind.Array, blank.ValueKind);
        return blank.EnumerateArray().Select(e => e.GetString()!).ToArray();
    }

    /// <summary>
    /// A-19. A leaver whose last day is Friday 13 March, sent by HR with 6 and 13 March blank: the month read holds
    /// exactly those two, and nothing for 16 to 31 March.
    /// <para><b>Gate.</b> A list built without the employment window adds 16 to 31 March.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GATE")]
    public async Task LeaverWhoLeft13March_SentMonth_ListsOnlyTheDaysEmployed()
    {
        const string emp = "t154_rd_leaver";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await SetEmploymentWindowAsync(emp, start: null, end: Mar(13));
        for (var d = Mar(2); d <= Mar(12); d = d.AddDays(1))
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && d != Mar(6))
                await InsertAbsenceAsync(emp, d, "VACATION", 7.4m);
        using var hr = ClientForRole("t154_rd_leaver_hr", StatsTidRoles.LocalHR, org);

        await AssertOkEmployeeApprovedAsync(await PostSendWithAckAsync(hr, emp, 2026, 3, Mar(6), Mar(13)));

        Assert.Equal(new[] { "2026-03-06", "2026-03-13" }, await ReadBlankWeekdaysAsync(hr, emp));
    }

    /// <summary>
    /// A-20. A sent month shows its stored days to its owner, HR and a leader (the control); once returned, and once
    /// reopened, no reader gets them.
    /// <para><b>Gate.</b> Mutation M20 (serve the stored days in every status) leaks them on the returned month, where
    /// the column still holds them.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GATE")]
    public async Task ReturnedOrReopenedMonth_ShowsNoStoredDaysToAnyReader()
    {
        const string emp = "t154_rd_return";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 3, Mar(6));
        using var owner = EmployeeClient(emp, org);
        using var hr = ClientForRole("t154_rd_return_hr", StatsTidRoles.LocalHR, org);
        using var leader = ClientForRole("t154_rd_return_leader", StatsTidRoles.LocalLeader, org);
        using var admin = GlobalAdminClient("t154_rd_return_admin");

        await AssertOkEmployeeApprovedAsync(await PostSendWithAckAsync(owner, emp, 2026, 3, Mar(6)));
        var periodId = (await FindPeriodIdAsync(emp, MarchStart, MarchEnd))!.Value;
        foreach (var reader in new[] { owner, hr, leader })
            Assert.Equal(new[] { "2026-03-06" }, await ReadBlankWeekdaysAsync(reader, emp));

        await AssertStatusAsync(
            await admin.PostMonthActionAsync(Fx.ConnectionString, periodId, "reject", new { reason = "S154 return" }),
            HttpStatusCode.OK);
        foreach (var reader in new[] { owner, hr })
            Assert.Empty(await ReadBlankWeekdaysAsync(reader, emp));
        await AssertLeaderGetsNoDaysAsync(leader, emp);

        await AssertOkEmployeeApprovedAsync(await PostSendWithAckAsync(owner, emp, 2026, 3, Mar(6)));
        await AssertStatusAsync(await PostReopenAsync(owner, periodId, "S154 reopen"), HttpStatusCode.OK);
        foreach (var reader in new[] { owner, hr })
            Assert.Empty(await ReadBlankWeekdaysAsync(reader, emp));
        await AssertLeaderGetsNoDaysAsync(leader, emp);
    }

    /// <summary>A leader may not read an unsent month at all (403), or gets it with no days: either way none.</summary>
    private static async Task AssertLeaderGetsNoDaysAsync(HttpClient leader, string emp)
    {
        var rsp = await leader.GetAsync($"/api/skema/{emp}/month?year=2026&month=3");
        if (rsp.StatusCode != HttpStatusCode.Forbidden)
            Assert.Empty(await ReadBlankWeekdaysAsync(leader, emp));
    }
}
