using System.Net;
using System.Text.Json;
using Npgsql;
using StatsTid.Tests.Regression.TestSupport;
using Xunit;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S154 TASK-15405-T: sending a month with blank weekdays (QUAL-335, contract K1). A blank weekday up to and
/// including today warns: the send is refused with the dates, whether each can be accepted and the hours they count
/// under the norm, and succeeds once every one of them is acknowledged. A blank day is 0 clock hours, 0 hours in time
/// entries of any kind, no absence and no closure day or paid day off that covers it.
///
/// <para>RED facts fail on today's code; GUARD facts pass today and name the mutation that turns them red. Docker-gated.</para>
/// </summary>
[Trait("Category", "Docker")]
[Collection("SendCommandMatrix")]
public sealed class SendBlankDaysTests : SendBlankDaysTestBase
{
    public SendBlankDaysTests(SendCommandMatrixFixture fx) : base(fx) { }

    /// <summary>REF's example: 0.8 of full time, Monday to Thursday 7.40 h, four Fridays blank.</summary>
    private async Task<string> SeedFridayPartTimerAsync(string emp)
    {
        var org = await SeedOrgAndEmployeeAsync(emp, partTimeFraction: 0.8m);
        await EnterHoursAsync(emp, 2026, 3, _ => 7.4m, MarchFridays);
        return org;
    }

    /// <summary>
    /// A-1. Four blank Fridays without acknowledgement: 422 <c>coverage</c>, today's five fields, each Friday
    /// acceptable and 23.68 h under the norm (4 x 37 x 0.8 / 5); nothing is stored.
    /// <para><b>Red conditions.</b> Today's 422 has no <c>kind</c>: "coverage 422 must carry kind \"coverage\"".
    /// Mutations M19 and M34 are caught by other facts.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task FourBlankFridays_Refused_NamingThemAcceptable_With23Point68Hours_NothingStored()
    {
        const string emp = "t154_a1";
        var org = await SeedFridayPartTimerAsync(emp);
        using var client = EmployeeClient(emp, org);

        var root = await ReadRefusalAsync(await PostSendAsync(client, emp));

        Assert.Equal("Ikke alle arbejdsdage er dækket", root.GetProperty("error").GetString());
        Assert.Equal("Følgende arbejdsdage mangler registreringer", root.GetProperty("message").GetString());
        Assert.Equal(22, root.GetProperty("totalWorkdays").GetInt32());
        Assert.Equal(18, root.GetProperty("coveredDays").GetInt32());
        AssertBlankDays(root, MarchFridays.Select(Ok).ToArray());
        AssertHoursUnderNorm(root, 23.68m);
        await AssertNothingStoredAsync(emp, 2026, 3);
    }

    /// <summary>
    /// A-2, month-keyed. With the four Fridays acknowledged the month is sent; extra acknowledged dates (a weekend
    /// day, a filled day) are ignored.
    /// <para><b>Red conditions.</b> Today the field is ignored and the send is refused: "expected 200, got 422".</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task AllFourAcknowledged_WithExtraDates_MonthKeyed_Sent()
    {
        const string emp = "t154_a2_month";
        var org = await SeedFridayPartTimerAsync(emp);
        using var client = EmployeeClient(emp, org);

        var rsp = await PostSendWithAckAsync(client, emp, 2026, 3, [.. MarchFridays, Mar(7), Mar(9)]);

        await AssertOkEmployeeApprovedAsync(rsp);
        var periodId = await FindPeriodIdAsync(emp, MarchStart, MarchEnd);
        Assert.Equal("EMPLOYEE_APPROVED", (await ReadRowAsync(periodId!.Value))!.Status);
    }

    /// <summary>
    /// A-2, by id. The optional body on <c>employee-approve</c> carries the same field: a DRAFT March is sent.
    /// <para><b>Red conditions.</b> Today the route reads no body and refuses: "expected 200, got 422".</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task AllFourAcknowledged_ById_Sent()
    {
        const string emp = "t154_a2_byid";
        var org = await SeedFridayPartTimerAsync(emp);
        var periodId = await SeedApprovalRowAsync(emp, "DRAFT", MarchStart, MarchEnd, orgId: org);
        using var client = EmployeeClient(emp, org);

        var rsp = await PostEmployeeApproveWithAckAsync(client, periodId, MarchFridays);

        await AssertOkEmployeeApprovedAsync(rsp);
        Assert.Equal("EMPLOYEE_APPROVED", (await ReadRowAsync(periodId))!.Status);
    }

    /// <summary>
    /// A-2/A-3, a partial acknowledgement. Three of four Fridays acknowledged: refused on both routes with the whole
    /// list of four (the server's list, not the missing one), and nothing changes.
    /// <para><b>Red conditions.</b> Today's 422 has no <c>kind</c>. Mutation: sending when only some blank days are
    /// acknowledged answers 200.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task ThreeOfFourAcknowledged_Refused_ListingAllFour_BothRoutes()
    {
        const string emp = "t154_a2_partial";
        var org = await SeedFridayPartTimerAsync(emp);
        using var client = EmployeeClient(emp, org);

        var monthKeyed = await ReadRefusalAsync(await PostSendWithAckAsync(client, emp, 2026, 3, MarchFridays[..3]));
        AssertBlankDays(monthKeyed, MarchFridays.Select(Ok).ToArray());
        await AssertNothingStoredAsync(emp, 2026, 3);

        var periodId = await SeedApprovalRowAsync(emp, "DRAFT", MarchStart, MarchEnd, orgId: org);
        var byId = await ReadRefusalAsync(await PostEmployeeApproveWithAckAsync(client, periodId, MarchFridays[..3]));
        AssertBlankDays(byId, MarchFridays.Select(Ok).ToArray());
        Assert.Equal("DRAFT", (await ReadRowAsync(periodId))!.Status);
    }

    /// <summary>
    /// A-6. A day whose only registration is a time entry of 0 hours is blank (hours, not rows).
    /// <para><b>Red conditions.</b> Today the row covers the day and the month is sent: "expected 422, got 200".
    /// Mutation M17 (blank = no rows) does the same.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task DayWithAStoredRowOfZeroHours_IsBlank()
    {
        const string emp = "t154_a6";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 3, Mar(5));
        await AllocatedAsync(emp, Mar(5), 0m, "NORMAL", taskId: null);
        using var client = EmployeeClient(emp, org);

        var root = await ReadRefusalAsync(await PostSendAsync(client, emp));

        AssertBlankDays(root, Ok(Mar(5)));
        AssertHoursUnderNorm(root, 7.40m);
    }

    /// <summary>
    /// A-7. A month with both faults (5 March has clock times and no project hours; 6 March is blank) is refused for
    /// the allocation first, with or without the blank day acknowledged; 5 March is not blank.
    /// <para><b>Red conditions.</b> Today the coverage check runs first: <c>kind</c> is absent. Mutation: the blank
    /// days answered before the allocation gives <c>kind:"coverage"</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task ClockTimesWithoutProjectHours_AndABlankDay_RefusedForAllocation_AlsoWhenAcknowledged()
    {
        const string emp = "t154_a7";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 3, Mar(5), Mar(6));
        await WorkedAsync(emp, Mar(5), new[] { ("08:00", "15:24") });
        using var client = EmployeeClient(emp, org);

        foreach (var rsp in new[]
                 {
                     await PostSendAsync(client, emp),
                     await PostSendWithAckAsync(client, emp, 2026, 3, Mar(6)),
                 })
        {
            var body = await AssertAllocation422Async(rsp);
            var day = Assert.Single(body.GetProperty("unbalancedDays").EnumerateArray().ToList());
            Assert.Equal("2026-03-05", day.GetProperty("date").GetString());
        }
        await AssertNothingStoredAsync(emp, 2026, 3);
    }

    /// <summary>
    /// A-9 and M19. The profile and agreement start 10 June. 5 June (no record) cannot be accepted, 11 June can,
    /// and only 11 June's hours count (7.40). Acknowledging both is still refused and stores nothing.
    /// <para><b>Red conditions.</b> Today's 422 has no <c>kind</c>. Mutation M19 (accept a reasoned day when
    /// acknowledged) answers 200. M34 (count unacceptable days) passes here, as a day with no record has no norm;
    /// <see cref="PaidFromTimeDayWithoutOfficeHours_CannotBeAccepted_AndIsNamedBeforeAhead"/> and
    /// <see cref="BlankDaysAhead_CannotBeAccepted_TodayAndEarlierCan"/> catch it.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task DayWithNoEmploymentRecord_CannotBeAccepted_AndItsHoursAreNotCounted()
    {
        const string emp = "t154_a9_norecord";
        var org = await SeedOrgAndEmployeeAsync(emp, profileFrom: Jun10);
        var jun11 = new DateOnly(2026, 6, 11);
        await CoverMonthExceptAsync(emp, 2026, 6, Jun5, jun11);
        using var client = EmployeeClient(emp, org);

        foreach (var rsp in new[]
                 {
                     await PostSendAsync(client, emp, 2026, 6),
                     await PostSendWithAckAsync(client, emp, 2026, 6, Jun5, jun11),
                 })
        {
            var root = await ReadRefusalAsync(rsp);
            AssertBlankDays(root, No(Jun5, "no-employment-record"), Ok(jun11));
            AssertHoursUnderNorm(root, 7.40m);
        }
        await AssertNothingStoredAsync(emp, 2026, 6);
    }

    /// <summary>
    /// A-9, a paid day off counted by office hours on a weekday with none set up: <c>no-office-hours</c>, not
    /// acceptable, and it is named before <c>ahead</c> (the clock stands at 9 June, the day is 11 June). Windows exist
    /// Monday to Wednesday and Friday, not Thursday.
    /// <para><b>Red conditions.</b> Today's 422 has no <c>kind</c>. Mutation: putting <c>ahead</c> first gives the
    /// reason <c>ahead</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task PaidFromTimeDayWithoutOfficeHours_CannotBeAccepted_AndIsNamedBeforeAhead()
    {
        const string emp = "t154_a9_nooffice";
        var org = await SeedOrgAndEmployeeAsync(emp);
        var jun11 = new DateOnly(2026, 6, 11); // Thursday
        await ExecAsync(
            """
            INSERT INTO local_agreement_profiles (profile_id, org_id, agreement_code, ok_version, effective_from, effective_to,
                created_by, version, office_hours_mon_start, office_hours_mon_end, office_hours_tue_start, office_hours_tue_end,
                office_hours_wed_start, office_hours_wed_end, office_hours_fri_start, office_hours_fri_end)
            VALUES (gen_random_uuid(), @org, 'HK', 'OK26', DATE '2026-04-01', NULL, 'S154-TEST', 1,
                TIME '08:00', TIME '16:00', TIME '08:00', TIME '16:00', TIME '08:00', TIME '16:00', TIME '08:00', TIME '16:00')
            """, ("org", org));
        await CoverMonthExceptAsync(emp, 2026, 6, Jun5, jun11);
        await SeedCustomAsync(org, jun11, part: "FROM_TIME", fromTime: new TimeOnly(8, 0));
        using var host = Fx.Factory.WithFixedToday(new DateOnly(2026, 6, 9));
        using var client = EmployeeClientOn(host, emp, org);

        foreach (var rsp in new[]
                 {
                     await PostSendAsync(client, emp, 2026, 6),
                     await PostSendWithAckAsync(client, emp, 2026, 6, Jun5, jun11),
                 })
        {
            var root = await ReadRefusalAsync(rsp);
            AssertBlankDays(root, Ok(Jun5), No(jun11, "no-office-hours"));
            AssertHoursUnderNorm(root, 7.40m);
        }
        await AssertNothingStoredAsync(emp, 2026, 6);
    }

    /// <summary>
    /// K1, the order of the reasons. Today is 4 June: 5 June is still ahead and has no record, so it is named for
    /// HR (<c>no-employment-record</c>), not <c>ahead</c>; 11 June has a record and is only <c>ahead</c>.
    /// <para><b>Red conditions.</b> Before the reasons exist the 422 has no <c>kind</c>. Mutation: putting
    /// <c>ahead</c> first gives 5 June the reason <c>ahead</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task DayWithNoEmploymentRecordStillAhead_IsNamedBeforeAhead()
    {
        const string emp = "t154_order_norecord";
        var org = await SeedOrgAndEmployeeAsync(emp, profileFrom: Jun10);
        var jun11 = new DateOnly(2026, 6, 11);
        await CoverMonthExceptAsync(emp, 2026, 6, Jun5, jun11);
        using var host = Fx.Factory.WithFixedToday(new DateOnly(2026, 6, 4));
        using var client = EmployeeClientOn(host, emp, org);

        var root = await ReadRefusalAsync(await PostSendWithAckAsync(client, emp, 2026, 6, Jun5, jun11));

        AssertBlankDays(root, No(Jun5, "no-employment-record"), No(jun11, "ahead"));
        AssertHoursUnderNorm(root, null);
        await AssertNothingStoredAsync(emp, 2026, 6);
    }

    /// <summary>
    /// K1, the order of the reasons. Today is 5 March: 6 March is still ahead and has no configuration in force, so
    /// it is named for HR (<c>no-agreement-configuration</c>), not <c>ahead</c>; 20 March is only <c>ahead</c>.
    /// <para><b>Red conditions.</b> Before the reasons exist the 422 has no <c>kind</c>. Mutation: putting
    /// <c>ahead</c> first gives 6 March the reason <c>ahead</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task DayWithNoConfigurationStillAhead_IsNamedBeforeAhead()
    {
        const string emp = "t154_order_noconf", code = "T154NOCONF2";
        var org = "o_" + emp;
        await SeedOrgAsync(org);
        await RegressionSeed.SeedEmployeeAsync(Fx.ConnectionString, emp, org, code, "OK24", ensureOrg: false);
        await CopyHkConfigAsync(code, Mar(16));
        await CoverMonthExceptAsync(emp, 2026, 3, Mar(6), Mar(20));
        using var host = Fx.Factory.WithFixedToday(Mar(5));
        using var client = EmployeeClientOn(host, emp, org);

        var root = await ReadRefusalAsync(await PostSendWithAckAsync(client, emp, 2026, 3, Mar(6), Mar(20)));

        AssertBlankDays(root, No(Mar(6), "no-agreement-configuration"), No(Mar(20), "ahead"));
        AssertHoursUnderNorm(root, null);
        await AssertNothingStoredAsync(emp, 2026, 3);
    }

    /// <summary>
    /// A-25. An agreement whose only published configuration applies from 16 March: blank 6 March has no
    /// configuration in force and cannot be accepted (also when acknowledged); blank 20 March can (7.40 h).
    /// <para><b>Red conditions.</b> Today's 422 has no <c>kind</c>. Mutation: answering the day as acceptable sends
    /// the month.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task BlankDayWithNoConfigurationInForce_CannotBeAccepted()
    {
        const string emp = "t154_a25", code = "T154NOCONF";
        var org = "o_" + emp;
        await SeedOrgAsync(org);
        await RegressionSeed.SeedEmployeeAsync(Fx.ConnectionString, emp, org, code, "OK24", ensureOrg: false);
        await CopyHkConfigAsync(code, Mar(16));
        await CoverMonthExceptAsync(emp, 2026, 3, Mar(6), Mar(20));
        using var client = EmployeeClient(emp, org);

        foreach (var rsp in new[]
                 {
                     await PostSendAsync(client, emp),
                     await PostSendWithAckAsync(client, emp, 2026, 3, Mar(6), Mar(20)),
                 })
        {
            var root = await ReadRefusalAsync(rsp);
            AssertBlankDays(root, No(Mar(6), "no-agreement-configuration"), Ok(Mar(20)));
            AssertHoursUnderNorm(root, 7.40m);
        }
        await AssertNothingStoredAsync(emp, 2026, 3);
    }

    /// <summary>A second ACTIVE configuration, a copy of HK OK24 under another agreement code, applying from <paramref name="from"/>.</summary>
    private async Task CopyHkConfigAsync(string code, DateOnly from)
    {
        await using var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            CREATE TEMP TABLE t154_config AS
                SELECT * FROM agreement_configs WHERE agreement_code = 'HK' AND ok_version = 'OK24' AND status = 'ACTIVE';
            UPDATE t154_config SET config_id = gen_random_uuid(), agreement_code = @code, applies_from = @from;
            INSERT INTO agreement_configs SELECT * FROM t154_config;
            DROP TABLE t154_config;
            """, conn);
        cmd.Parameters.AddWithValue("code", code);
        cmd.Parameters.AddWithValue("from", from);
        await cmd.ExecuteNonQueryAsync();
        Assert.Equal(1L, await ScalarLongAsync("SELECT COUNT(*) FROM agreement_configs WHERE agreement_code = @c", ("c", code)));
    }

    /// <summary>
    /// A-22. Today is Wednesday 11 March: the blank 10th (yesterday) and 11th (today) can be accepted, the 12th
    /// (tomorrow) cannot, also when acknowledged. On 12 March the same month is sent.
    /// <para><b>Red conditions.</b> Today's 422 has no <c>kind</c>. Mutation M18 (today cannot be accepted)
    /// marks the 11th <c>ahead</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task BlankDaysAhead_CannotBeAccepted_TodayAndEarlierCan()
    {
        const string emp = "t154_a22";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 3, Mar(10), Mar(11), Mar(12));

        using (var host = Fx.Factory.WithFixedToday(Mar(11)))
        using (var client = EmployeeClientOn(host, emp, org))
        {
            var root = await ReadRefusalAsync(await PostSendWithAckAsync(client, emp, 2026, 3, Mar(10), Mar(11), Mar(12)));
            AssertBlankDays(root, Ok(Mar(10)), Ok(Mar(11)), No(Mar(12), "ahead"));
            AssertHoursUnderNorm(root, 14.80m);
            await AssertNothingStoredAsync(emp, 2026, 3);
        }

        using (var host = Fx.Factory.WithFixedToday(Mar(12)))
        using (var client = EmployeeClientOn(host, emp, org))
        {
            await AssertOkEmployeeApprovedAsync(await PostSendWithAckAsync(client, emp, 2026, 3, Mar(10), Mar(11), Mar(12)));
        }
    }

    /// <summary>
    /// A-22, the Danish day. At 23:30 UTC on 10 March it is 11 March in Denmark (UTC+1), so the blank 11th can be
    /// accepted and the month is sent.
    /// <para><b>Red conditions.</b> Today the field is ignored: "expected 200, got 422". Mutation: today taken from
    /// UTC marks the 11th <c>ahead</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task DayThatHasBegunInDenmark_CanBeAccepted()
    {
        const string emp = "t154_a22_instant";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 3, Mar(11));
        using var host = Fx.Factory.WithFixedInstant(new DateTimeOffset(2026, 3, 10, 23, 30, 0, TimeSpan.Zero));
        using var client = EmployeeClientOn(host, emp, org);

        await AssertOkEmployeeApprovedAsync(await PostSendWithAckAsync(client, emp, 2026, 3, Mar(11)));
    }

    /// <summary>
    /// K1, every blank day off the flex scheme: the day can be accepted but no hours
    /// are claimed (<c>hoursUnderNorm</c> null).
    /// <para><b>Red conditions.</b> Today's 422 has no <c>kind</c>. Mutation M16 (count days off the scheme)
    /// gives 7.40.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task OnlyBlankDayOffTheFlexScheme_CanBeAccepted_AndClaimsNoHours()
    {
        const string emp = "t154_offscheme";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await ExecAsync(
            "INSERT INTO employee_hr_facts (employee_id, on_flex_scheme, effective_from) VALUES (@e, FALSE, DATE '2026-03-01')",
            ("e", emp));
        await CoverMonthExceptAsync(emp, 2026, 3, Mar(6));
        using var client = EmployeeClient(emp, org);

        var root = await ReadRefusalAsync(await PostSendAsync(client, emp));

        AssertBlankDays(root, Ok(Mar(6)));
        AssertHoursUnderNorm(root, null);
    }

    /// <summary>
    /// K1, the request. <c>employee-approve</c> with no body and no content type, and with <c>{}</c>, sends a fully
    /// covered month.
    /// <para><b>Guard.</b> Passes today. Mutation M35 (the body is required) refuses the bodyless call.</para>
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("S154", "GUARD")]
    public async Task ById_NoBodyOrEmptyObject_SendsACoveredMonth(bool emptyObject)
    {
        var emp = emptyObject ? "t154_body_obj" : "t154_body_none";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 3);
        var periodId = await SeedApprovalRowAsync(emp, "DRAFT", MarchStart, MarchEnd, orgId: org);
        using var client = EmployeeClient(emp, org);

        var rsp = emptyObject
            ? await client.PostAsync($"/api/approval/{periodId}/employee-approve", EmptyJsonObject())
            : await PostEmployeeApproveAsync(client, periodId);

        await AssertOkEmployeeApprovedAsync(rsp);
    }

    /// <summary>
    /// A-8. A month outside the employment is refused also with its days acknowledged.
    /// <para><b>Guard.</b> Passes today. Mutation: an acknowledgement that skips the employment-window check sends
    /// the month.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GUARD")]
    public async Task MonthOutsideEmployment_WithAcknowledgement_StillRefused()
    {
        const string emp = "t154_a8";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await SetEmploymentWindowAsync(emp, start: new DateOnly(2026, 4, 1), end: null);
        using var client = EmployeeClient(emp, org);

        await AssertEmploymentWindow422Async(await PostSendWithAckAsync(client, emp, 2026, 3, Mar(5), Mar(6)));
        await AssertNothingStoredAsync(emp, 2026, 3);
    }

    /// <summary>
    /// A-10. A whole-day closure day and a paid day off given to everyone that fills the day are never listed; a
    /// part-day closure is.
    /// <para><b>Guard.</b> Passes today (only <c>missingDays</c> is read). Mutation: dropping the closure case of
    /// the cover rule lists 5 March; counting a part closure as covering lists nothing.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GUARD")]
    public async Task WholeClosureAndPaidDayOff_AreNeverListed_APartClosureIs()
    {
        const string emp = "t154_a10";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 3, Mar(5), Mar(6), Mar(11));
        await SeedCustomAsync(org, Mar(5), kind: "CLOSURE_DAY", paidMode: null);
        await SeedCustomAsync(org, Mar(6));
        await SeedCustomAsync(org, Mar(11), kind: "CLOSURE_DAY", paidMode: null, part: "HOURS", hours: 3.70m);
        using var client = EmployeeClient(emp, org);

        var rsp = await PostSendAsync(client, emp);

        var raw = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.UnprocessableEntity, $"expected 422: {raw}");
        var root = JsonDocument.Parse(raw).RootElement;
        Assert.Equal(new[] { "2026-03-11" }, root.GetProperty("missingDays").EnumerateArray().Select(e => e.GetString()).ToArray());
        Assert.Equal(21, root.GetProperty("coveredDays").GetInt32());
    }
}
