using System.Net;
using System.Text.Json;
using StatsTid.Tests.Regression.Config;

namespace StatsTid.Tests.Regression.Worklist;

/// <summary>
/// S150 TASK-15051-T (QUAL-289's pattern as built; R-D68; AC-1.2) - a customs write that reaches a settled holiday year says so on HR's
/// worklist twice, on the one row, in a fixed order, and never merges the two.
///
/// <para><b>In plain language.</b> A holiday year that is already settled (closed with its vacation days counted and frozen) cannot have its
/// counted days changed by a later edit. When an administrator records a paid day off that falls on a day with a vacation booked in such a
/// year, the booking is rewritten to its new value (0, the day is now paid as a day off), but the year's frozen total stays; HR must
/// decide what to do about the gap. The worklist row for that year therefore carries <b>two</b> entries from the one write: first the
/// report of what the re-derivation withheld, with the figures (the frozen total, and what it would be), then the prediction from the
/// dates that a changed day lies in the settlement, with no figures. QUAL-289 stays a product question (is two lines for one change what
/// HR wants?); this fact pins what is built, so a change to it is a decision and not an accident.</para>
///
/// <para><b>Fixture.</b> <see cref="CustomaryDayWriteTestBase"/> (clock Tuesday 30 June 2026; March 2026 exported; holiday year 2025, 1 September
/// 2025 to 31 August 2026, settled with its boundary 31 December 2026). An HK employee of STY01 with a 7.40 h <c>VACATION</c> stored by SQL on
/// Wednesday 11 March 2026 (1.0000, the row the product stores at the 37-hour norm) and the year's balance at <c>used</c> 1.0, frozen. A
/// whole-day paid day off given to all is created for the 11th through the customs writer. Docker-gated: <b>CI-pending</b>.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class CustomaryDaySettledYearReportTests : CustomaryDayWriteTestBase
{
    /// <summary>
    /// <b>Kind F on <c>3f166866</c> (no customs re-derivation, so no skip-path report: one trigger, not two), pinned as built (kind R once TASK-15051 is in; TASK-15051's report; R-D68; labelled <c>// S150 R-D68</c>); QUAL-289 stays a product question.</b> The create lands on the (VACATION,
    /// 2025) <c>SETTLED_YEAR</c> row exactly <b>two</b> triggers, in this order, both of kind <c>CUSTOMARY_DAY_CHANGE</c>, both pointing at the
    /// write's own <c>CustomaryDayChanged</c> event and dated 2026-03-11, both by the actor: (1) the <b>skip-path report</b>, carrying
    /// <c>storedUse</c> <b>1.0</b> (the frozen counted total) and <c>wouldBeUse</c> <b>0.0</b> (1.0 plus the pending delta, -1.0: the booking is
    /// now worth 0); (2) the <b>date-path prediction</b>, carrying neither figure. The March 2026 <c>EXPORTED_MONTH</c> row carries one trigger
    /// (the date path only). The booking row itself is rewritten to 0, the year's <c>used</c> stays 1.0 (frozen, owner Q3 = A), and its
    /// <c>pending_used_delta</c> is -1.0.
    /// <para><b>Red conditions (R).</b> A hand-off that merged the two into one entry, appended them in the other order, or dropped either
    /// fails the count, the order or the figures; one that touched the frozen <c>used</c> fails the 1.0 assertion.</para>
    /// </summary>
    [Fact]
    public async Task CustomOverABookingInASettledYear_LandsTheSkipReportThenTheDatePrediction_NeverMerged()
    {
        var employee = await SeedPaidEmployeeAsync("STY01", "HK");
        await ExecAsync(
            """
            INSERT INTO absences_projection (event_id, employee_id, date, absence_type, hours, feriedage, agreement_code, ok_version, occurred_at, outbox_id)
            VALUES (gen_random_uuid(), @e, DATE '2026-03-11', 'VACATION', 7.4, 1.0000, 'HK', 'OK24', NOW(), 0)
            """, ("e", employee));
        await ExecAsync(
            "INSERT INTO entitlement_balances (employee_id, entitlement_type, entitlement_year, total_quota, used) VALUES (@e, 'VACATION', 2025, 25, 1.0)",
            ("e", employee));

        var (customId, _) = await CreateAsync(LocalAdmin(), "STY01", SingleDateBody("2026-03-11", validFrom: "2026-01-01"));
        var eventId = await CustomEventIdAsync("STY01", customId, "CREATED");

        var rows = await WorklistAsync(employee);
        var month = Assert.Single(rows, r => r.Kind == "EXPORTED_MONTH");
        var year = Assert.Single(rows, r => r.Kind == "SETTLED_YEAR");
        Assert.Equal(2, rows.Count);
        Assert.Single(month.Triggers);
        Assert.Equal(2, year.Triggers.Count);
        var skip = year.Triggers[0];
        var date = year.Triggers[1];
        Assert.Multiple(
            () => Assert.Equal(("VACATION", 2025), (year.EntitlementType, year.EntitlementYear)),
            // the skip-path report first, with the figures
            () => Assert.Equal(TriggerKind, skip.GetProperty("kind").GetString()),
            () => Assert.Equal(eventId, skip.GetProperty("eventId").GetGuid()),
            () => Assert.Equal("2026-03-11", skip.GetProperty("effectiveFrom").GetString()),
            () => Assert.Equal(Actor, skip.GetProperty("actorId").GetString()),
            () => Assert.Equal(1.0m, skip.GetProperty("storedUse").GetDecimal()),
            () => Assert.Equal(0.0m, skip.GetProperty("wouldBeUse").GetDecimal()),
            // then the date-path prediction, with none
            () => Assert.Equal(TriggerKind, date.GetProperty("kind").GetString()),
            () => Assert.Equal(eventId, date.GetProperty("eventId").GetGuid()),
            () => Assert.Equal("2026-03-11", date.GetProperty("effectiveFrom").GetString()),
            () => Assert.Equal(Actor, date.GetProperty("actorId").GetString()),
            () => Assert.False(date.TryGetProperty("storedUse", out _), "the date-path trigger carries no storedUse"),
            () => Assert.False(date.TryGetProperty("wouldBeUse", out _), "the date-path trigger carries no wouldBeUse"));
        AssertTrigger(month, 0, eventId, "2026-03-11");
        Assert.Equal(0.0000m, (decimal)(await ScalarDecimalAsync("SELECT feriedage FROM absences_projection WHERE employee_id = @e AND date = DATE '2026-03-11'", ("e", employee))));
        Assert.Equal(1.0m, await ScalarDecimalAsync("SELECT used FROM entitlement_balances WHERE employee_id = @e AND entitlement_year = 2025", ("e", employee)));
        Assert.Equal(-1.0m, await ScalarDecimalAsync("SELECT pending_used_delta FROM entitlement_balances WHERE employee_id = @e AND entitlement_year = 2025", ("e", employee)));
    }

    private async Task<decimal> ScalarDecimalAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new Npgsql.NpgsqlConnection(Cs);
        await conn.OpenAsync();
#pragma warning disable CA2100 // each sql is a literal at its call site; values flow through parameters (QUAL-073).
        await using var cmd = new Npgsql.NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        return Convert.ToDecimal(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// S150 TASK-15051-T (QUAL-BF-013, upgraded by ruling W2d-6; TASK-15051's declared deviation 7; R-D68) - HR's worklist lists a customary-day
/// change only for the employee-days it really changes.
///
/// <para><b>R-D24's instruction is reversed by W2d-6.</b> TASK-15011-T's class remark ("no fact asserts a missing row where precedence or
/// employment would exclude one") followed R-D24, which accepted over-listing as a bounded limit. W2d-6 upgrades the hand-off: a day is listed
/// (and re-derived) only when the written custom is the one that counts for the agreement the employee carries that day, in the state in which
/// it is in force, and the employee is employed that day (<c>users</c> start and end dates, the end date inclusive, ADR-040 D1). Where either
/// cannot be decided the day is listed. These facts pin the exclusions and the matching inclusions, each in the Facts' own world.</para>
///
/// <para><b>In plain language.</b> If 11 March is already a paid day off for HK staff, a second custom for "everyone" on the same day changes
/// nothing for an HK person, so HR must not be told to review their month; it does change an AC person's day, who is told. And a person who
/// had left, or not yet started, on the day is not told either; the last day of employment, and the first, still are.</para>
///
/// <para><b>Fixture.</b> <see cref="CustomaryDayWriteTestBase"/> (clock Tuesday 30 June 2026). Each employee of STY01 has March 2026 exported and holiday
/// year 2025 settled (boundary 31 December 2026), so a listed day shows as exactly two rows: March 2026 (<c>EXPORTED_MONTH</c>) and (<c>VACATION</c>,
/// 2025) (<c>SETTLED_YEAR</c>), one trigger each. Dates: Tuesday 10, Wednesday 11 and Thursday 12 March 2026. Docker-gated: <b>CI-pending</b>.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class CustomaryDayWorklistNarrowingTests : CustomaryDayWriteTestBase
{
    /// <summary>
    /// <b>Kind F (CI), precedence; W2d-6.</b> An HK-scoped whole-day custom for Wednesday 11 March 2026 is written first (it lists the HK
    /// employee's March and settled year). A custom for <i>every</i> agreement on the same day is then written: for the HK employee the
    /// agreement-scoped custom outranks it, so the second write changes nothing for them and lists <b>no</b> row (the worklist is exactly
    /// as it was, one trigger per row, the first write's event). For an AC employee of the same organisation no agreement-scoped custom
    /// exists, so the second custom is the one that counts: their March and settled year <b>are</b> listed (the positive case), each with one
    /// trigger of the second write's event, dated 2026-03-11.
    /// <para><b>Red conditions (F).</b> Before W2d-6 (<c>shortcut(QUAL-BF-013)</c>) the second write lists the HK employee too: a second trigger
    /// on each row fails the "as it was" assertion. Mutation <c>15051-T/L-7</c> (the precedence half of the day decision removed) does the same.</para>
    /// </summary>
    [Fact]
    public async Task CustomOutrankedByAnotherOnTheDay_ListsNoRowForThatEmployee_ButListsTheOneItWins()
    {
        var hk = await SeedPaidEmployeeAsync("STY01", "HK");
        var ac = await SeedPaidEmployeeAsync("STY01", "AC");
        var admin = LocalAdmin();
        var (first, _) = await CreateAsync(admin, "STY01", SingleDateBody("2026-03-11", validFrom: "2026-01-01", agreementCode: "HK"));
        var firstEvent = await CustomEventIdAsync("STY01", first, "CREATED");
        await AssertMarchAndSettledYearAsync(hk, (firstEvent, "2026-03-11"));
        Assert.Empty(await WorklistAsync(ac)); // set-up: an HK-scoped custom reaches no AC employee

        var (second, _) = await CreateAsync(admin, "STY01", SingleDateBody("2026-03-11", validFrom: "2026-01-01"));
        var secondEvent = await CustomEventIdAsync("STY01", second, "CREATED");

        await AssertMarchAndSettledYearAsync(hk, (firstEvent, "2026-03-11")); // unchanged: still the first write's trigger only
        await AssertMarchAndSettledYearAsync(ac, (secondEvent, "2026-03-11"));
    }

    /// <summary>
    /// <b>Kind F (CI), precedence, the booking half; W2d-6; R-5a-151 item 7.</b> An HK-scoped whole-day custom for Wednesday 11 March 2026 is in
    /// force (seeded by SQL, so nothing has recounted anything yet: that is the state a custom written before this re-derivation existed leaves, and it is
    /// what lets the fact tell a recount from a no-op). An HK employee and an AC employee of STY01 each have a 7.40 h <c>VACATION</c> stored on that day
    /// (1.0000, the row the product stores at the 37-hour norm) and holiday year 2025's <c>used</c> at 1.0 (unsettled). A custom for <i>every</i>
    /// agreement on the same day is then created (201). For the HK employee the agreement-scoped custom outranks it, so the write changes nothing for
    /// them: the booking keeps its stored use <b>1.0000</b>, the year's <c>used</c> stays <b>1.0</b> and <b>no</b> <c>EntitlementBalanceRevalued</c> is
    /// written. For the AC employee the new custom is the one that counts, so their booking <b>is</b> recounted: use <b>0</b>, <c>used</c> <b>0</b>, one
    /// <c>EntitlementBalanceRevalued</c> (<c>CUSTOMARY_DAY_CHANGE</c>, <c>usedDelta</c> -1.0).
    /// <para><b>Red conditions (F).</b> Mutation <c>15051-T/L-7</c> (the precedence half of the day decision removed) recounts the HK booking to 0: the
    /// 1.0000 assertion fails (observed). On <c>3f166866</c>, which recounts nothing, the fact fails earlier, at the AC control (the winner's booking stays 1.0000); the outranked half is what <c>L-7</c> guards.</para>
    /// </summary>
    [Fact]
    public async Task BookingUnderACustomAnotherOutranks_IsLeftUntouched_WhileTheOneItWinsIsRecounted()
    {
        var hk = await SeedPersonAsync("STY01", "HK");
        var ac = await SeedPersonAsync("STY01", "AC");
        await SeedCustomAsync("STY01", new DateOnly(2026, 3, 11), null, new DateOnly(2026, 1, 1), null, agreementCode: "HK");
        await SeedVacationAsync(hk, "HK", new DateOnly(2026, 3, 11), 2025);
        await SeedVacationAsync(ac, "AC", new DateOnly(2026, 3, 11), 2025);
        Assert.Equal((1.0000m, 1.0m, 0L), await VacationStateAsync(hk, new DateOnly(2026, 3, 11), 2025)); // premises
        Assert.Equal((1.0000m, 1.0m, 0L), await VacationStateAsync(ac, new DateOnly(2026, 3, 11), 2025));

        await CreateAsync(LocalAdmin(), "STY01", SingleDateBody("2026-03-11", validFrom: "2026-01-01"));

        Assert.Equal((1.0000m, 1.0m, 0L), await VacationStateAsync(hk, new DateOnly(2026, 3, 11), 2025)); // outranked: untouched
        Assert.Equal((0m, 0m, 1L), await VacationStateAsync(ac, new DateOnly(2026, 3, 11), 2025)); // the winner: recounted, one event
        Assert.Equal(-1.0m, await DecimalAsync(
            "SELECT (event_payload->'usedDelta')::text::numeric FROM outbox_events WHERE stream_id = @s AND event_type = 'EntitlementBalanceRevalued'",
            ("s", $"employee-{ac}")));
        Assert.Equal("CUSTOMARY_DAY_CHANGE", await CustomaryDaysTests.ScalarStringAsync(Cs,
            "SELECT event_payload->>'triggerKind' FROM outbox_events WHERE stream_id = @s AND event_type = 'EntitlementBalanceRevalued'", ("s", $"employee-{ac}")));
    }

    /// <summary>
    /// <b>Kind F (CI), employment; W2d-6.</b> The employee's last day of employment is Tuesday 10 March 2026 (<c>users.employment_end_date</c>). A
    /// whole-day custom for Wednesday 11 March, one day past the end date, lists <b>no</b> row: they were not employed that day.
    /// <para><b>Red conditions (F).</b> Before W2d-6 the custom lists the exported month and the settled year (employment was not applied).
    /// Mutation <c>15051-T/L-8</c> (the employment half removed) does the same.</para>
    /// </summary>
    [Fact]
    public async Task DayOnePastTheEndDate_ListsNoRow()
    {
        var employee = await SeedPaidEmployeeAsync("STY01", "HK");
        await SetEmploymentAsync(employee, start: null, end: "2026-03-10");

        await CreateAsync(LocalAdmin(), "STY01", SingleDateBody("2026-03-11", validFrom: "2026-01-01"));

        Assert.Empty(await WorklistAsync(employee));
    }

    /// <summary>
    /// <b>Kind R (CI), employment, the inclusive end (TASK-15051's declared deviation 7; R-D68).</b> The same employee, a whole-day custom for
    /// Tuesday 10 March 2026, the end date itself: they were employed that day, so March and the settled year <b>are</b> listed (one
    /// trigger each, the write's event, dated 2026-03-10).
    /// <para><b>Red conditions (R).</b> An exclusive end (<c>day &gt;= end</c> excluded) lists nothing and fails the row count.</para>
    /// </summary>
    [Fact]
    public async Task TheEndDateItself_IsListed()
    {
        var employee = await SeedPaidEmployeeAsync("STY01", "HK");
        await SetEmploymentAsync(employee, start: null, end: "2026-03-10");

        var (customId, _) = await CreateAsync(LocalAdmin(), "STY01", SingleDateBody("2026-03-10", validFrom: "2026-01-01"));
        var eventId = await CustomEventIdAsync("STY01", customId, "CREATED");

        await AssertMarchAndSettledYearAsync(employee, (eventId, "2026-03-10"));
    }

    /// <summary>
    /// <b>Kind F (CI), employment, before the start; W2d-6.</b> The employee starts on Thursday 12 March 2026 (<c>users.employment_start_date</c>). A
    /// whole-day custom for Wednesday 11 March, the day before, lists <b>no</b> row.
    /// <para><b>Red conditions (F).</b> As the end-date fact.</para>
    /// </summary>
    [Fact]
    public async Task DayBeforeTheStartDate_ListsNoRow()
    {
        var employee = await SeedPaidEmployeeAsync("STY01", "HK");
        await SetEmploymentAsync(employee, start: "2026-03-12", end: null);

        await CreateAsync(LocalAdmin(), "STY01", SingleDateBody("2026-03-11", validFrom: "2026-01-01"));

        Assert.Empty(await WorklistAsync(employee));
    }

    /// <summary>
    /// <b>Kind R (CI), employment, the first day.</b> The same employee, a whole-day custom for Thursday 12 March 2026, the start date itself: they
    /// were employed that day, so March and the settled year <b>are</b> listed.
    /// <para><b>Red conditions (R).</b> An exclusive start lists nothing and fails the row count.</para>
    /// </summary>
    [Fact]
    public async Task TheStartDateItself_IsListed()
    {
        var employee = await SeedPaidEmployeeAsync("STY01", "HK");
        await SetEmploymentAsync(employee, start: "2026-03-12", end: null);

        var (customId, _) = await CreateAsync(LocalAdmin(), "STY01", SingleDateBody("2026-03-12", validFrom: "2026-01-01"));
        var eventId = await CustomEventIdAsync("STY01", customId, "CREATED");

        await AssertMarchAndSettledYearAsync(employee, (eventId, "2026-03-12"));
    }

    /// <summary>
    /// <b>Kind F (CI), a transfer inside the reach; R-5a-151 item 7.</b> An HK employee of STY01 is in STY01 until Thursday 1 January 2026 (the day
    /// itself is the first day elsewhere), in STY02 from then to Monday 1 June 2026, and back in STY01 from that day; the two transfers are
    /// made by the transfer route (<c>PUT /api/admin/users/{id}</c>, dated in the past against the host's clock of 30 June 2026), before anything
    /// else is seeded, so the route's own re-derivation and worklist reach have nothing to find. The route is used, and no SQL: the return to STY01 is what
    /// puts the B day <i>inside</i> the span the re-derivation reads (a person who left for good would have no later stretch). Two 7.40 h
    /// <c>VACATION</c> bookings are stored by SQL (1.0000 each): Tuesday 11 March 2025, a day in STY01 (holiday year 2024), and Wednesday 11 March
    /// 2026, a day in STY02 (holiday year 2025); each year's <c>used</c> is 1.0 and March of each year is exported. A custom is then created in STY01,
    /// recurring on 11 March every year, valid from Wednesday 1 January 2025 (201). Expected, from the spec (a custom belongs to the organisation
    /// that wrote it and counts for the people in it that day): the 2025 booking, in STY01, <b>is recounted</b> (use 0, 2024's <c>used</c> 0, one
    /// <c>EntitlementBalanceRevalued</c>, <c>usedDelta</c> -1.0, year 2024) and March 2025 is listed with one trigger dated 2025-03-11; the 2026 booking,
    /// in STY02 that day, is <b>untouched</b> (use 1.0000, 2025's <c>used</c> 1.0, no event for 2025) and March 2026 is <b>not</b> listed.
    /// <para><b>Red conditions (F).</b> On the base before TASK-15051 the customs writer re-derives nothing, so the 2025 booking stays 1.0000.
    /// A writer that took the custom for everyone it names by agreement alone, ignoring where the person was that day, recounts the 2026 booking to 0
    /// and lists March 2026. An STY02 custom for the same day (given to all, valid from 1 January 2026) is seeded by SQL before the STY01 create, so that, as in the precedence fact,
    /// nothing has recounted yet and the fact can tell a recount from a no-op. Mutation <c>15051-T/L-10</c> alone (the stretch test removed from <c>ChangesDay</c>) turns it
    /// red (observed: the 2026 booking is recounted, so the employee's event count reads 2 where 1 was expected). Without the seed, L-10 alone, L-11 alone and
    /// L-10 + L-11 together left it green (observed on the first pass); L-11 and L-12 were not run alone with the seed. Three guards touch the 2026 booking: the stretch test
    /// of <c>ChangesDay</c> (<c>15051-T/L-10</c>), the organisation of the dated record in of <c>ChangesDay</c> (<c>15051-T/L-10</c>), the organisation of the dated record in
    /// <c>ConsumptionCalculator.BasisAsync</c> (<c>L-11</c>: <c>profile.OrgId ?? fallbackOrgId</c> becomes <c>fallbackOrgId</c>) and the same expression
    /// in <c>QuotaUseDeriver.RederiveIntervalAsync</c> (<c>L-12</c>). <b>L-10 + L-11 + L-12 together</b> turned it red on the first pass, without the seed (the 2026 booking is recounted, a second
    /// <c>EntitlementBalanceRevalued</c> is written).</para>
    /// </summary>
    [Fact]
    public async Task TransferToAnotherOrganisationAndBack_BookingOnADayInTheOtherOrganisation_IsUntouched_TheOneStillInTheWritersIsRecounted()
    {
        var employee = await SeedPersonAsync("STY01", "HK");
        using var globalAdmin = Organisation.TransferWriteTests.GlobalAdminClient(Host);
        foreach (var (target, from) in new[] { ("STY02", "2026-01-01"), ("STY01", "2026-06-01") })
        {
            using var transfer = await Organisation.TransferWriteTests.PutUserAsync(globalAdmin, Cs, employee, new { primaryOrgId = target, effectiveFrom = from });
            Assert.True(transfer.StatusCode == HttpStatusCode.OK, $"set-up: the transfer to {target} should answer 200, got {(int)transfer.StatusCode}: {await transfer.Content.ReadAsStringAsync()}");
        }
        var aDay = new DateOnly(2025, 3, 11);
        var bDay = new DateOnly(2026, 3, 11);
        await SeedVacationAsync(employee, "HK", aDay, 2024);
        await SeedVacationAsync(employee, "HK", bDay, 2025);
        await SeedExportAsync(employee, 2025, 3);
        await SeedExportAsync(employee, 2026, 3);
        await SeedCustomAsync("STY02", new DateOnly(2026, 3, 11), null, new DateOnly(2026, 1, 1), null); // the day's own custom in STY02, seeded so nothing has recounted
        Assert.Equal((1.0000m, 1.0m, 0L), await VacationStateAsync(employee, aDay, 2024)); // premises
        Assert.Equal((1.0000m, 1.0m, 0L), await VacationStateAsync(employee, bDay, 2025));

        var (customId, _) = await CreateAsync(LocalAdmin(), "STY01", RecurringBody(3, 11, validFrom: "2025-01-01"));
        var eventId = await CustomEventIdAsync("STY01", customId, "CREATED");

        Assert.Equal((0m, 0m, 1L), await VacationStateAsync(employee, aDay, 2024)); // in STY01 that day: recounted
        Assert.Equal((1.0000m, 1.0m, 1L), await VacationStateAsync(employee, bDay, 2025)); // in STY02 that day: untouched; the one event of the employee is the 2024 year's (next line)
        Assert.Equal(1L, (long)await DecimalAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @s AND event_type = 'EntitlementBalanceRevalued' AND event_payload->>'entitlementYear' = '2024'", ("s", $"employee-{employee}")));
        Assert.Equal(-1.0m, await DecimalAsync(
            "SELECT (event_payload->'usedDelta')::text::numeric FROM outbox_events WHERE stream_id = @s AND event_type = 'EntitlementBalanceRevalued' AND event_payload->>'entitlementYear' = '2024'", ("s", $"employee-{employee}")));
        var rows = await WorklistAsync(employee);
        var march2025 = Assert.Single(rows);
        Assert.Equal(("EXPORTED_MONTH", 2025, 3), (march2025.Kind, march2025.Year, march2025.Month));
        Assert.Single(march2025.Triggers);
        AssertTrigger(march2025, 0, eventId, "2025-03-11");
    }

    /// <summary>A 7.40 h <c>VACATION</c> stored on <paramref name="day"/> (1.0000, the row a save at the 37-hour norm writes) and the holiday year's <c>used</c> at 1.0, by SQL (the host has no rule-engine stub for a Skema save).</summary>
    private async Task SeedVacationAsync(string employee, string agreementCode, DateOnly day, int holidayYear)
    {
        await ExecAsync(
            """
            INSERT INTO absences_projection (event_id, employee_id, date, absence_type, hours, feriedage, agreement_code, ok_version, occurred_at, outbox_id)
            VALUES (gen_random_uuid(), @e, @d, 'VACATION', 7.4, 1.0000, @a, 'OK24', NOW(), 0)
            """, ("e", employee), ("d", day), ("a", agreementCode));
        await ExecAsync(
            "INSERT INTO entitlement_balances (employee_id, entitlement_type, entitlement_year, total_quota, used) VALUES (@e, 'VACATION', @y, 25, 1.0)",
            ("e", employee), ("y", holidayYear));
    }

    /// <summary>The stored use of the vacation on <paramref name="day"/>, the holiday year's <c>used</c>, and the count of the employee's <c>EntitlementBalanceRevalued</c> events.</summary>
    private async Task<(decimal Use, decimal Used, long Events)> VacationStateAsync(string employee, DateOnly day, int holidayYear) => (
        await DecimalAsync("SELECT feriedage FROM absences_projection WHERE employee_id = @e AND date = @d", ("e", employee), ("d", day)),
        await DecimalAsync("SELECT used FROM entitlement_balances WHERE employee_id = @e AND entitlement_type = 'VACATION' AND entitlement_year = @y", ("e", employee), ("y", holidayYear)),
        (long)await DecimalAsync("SELECT COUNT(*) FROM outbox_events WHERE stream_id = @s AND event_type = 'EntitlementBalanceRevalued'", ("s", $"employee-{employee}")));

    private async Task<decimal> DecimalAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new Npgsql.NpgsqlConnection(Cs);
        await conn.OpenAsync();
#pragma warning disable CA2100 // each sql is a literal at its call site; values flow through parameters (QUAL-073).
        await using var cmd = new Npgsql.NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        return Convert.ToDecimal(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private Task SetEmploymentAsync(string employee, string? start, string? end) => ExecAsync(
        "UPDATE users SET employment_start_date = @s, employment_end_date = @e WHERE user_id = @id",
        ("s", start is null ? DBNull.Value : DateOnly.Parse(start, System.Globalization.CultureInfo.InvariantCulture)),
        ("e", end is null ? DBNull.Value : DateOnly.Parse(end, System.Globalization.CultureInfo.InvariantCulture)),
        ("id", employee));

    /// <summary>The employee's rows are exactly March 2026 and (VACATION, 2025), each with the given one trigger (event id, effective from).</summary>
    private async Task AssertMarchAndSettledYearAsync(string employee, (Guid EventId, string EffectiveFrom) trigger)
    {
        var rows = await WorklistAsync(employee);
        Assert.Equal(2, rows.Count);
        var month = Assert.Single(rows, r => r.Kind == "EXPORTED_MONTH");
        var year = Assert.Single(rows, r => r.Kind == "SETTLED_YEAR");
        Assert.Equal((2026, 3), (month.Year, month.Month));
        Assert.Equal(("VACATION", 2025), (year.EntitlementType, year.EntitlementYear));
        foreach (var row in new[] { month, year })
        {
            Assert.Single(row.Triggers);
            AssertTrigger(row, 0, trigger.EventId, trigger.EffectiveFrom);
        }
    }
}
