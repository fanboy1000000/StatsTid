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
        Assert.Equal(1, month.Triggers.Count);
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
            Assert.Equal(1, row.Triggers.Count);
            AssertTrigger(row, 0, trigger.EventId, trigger.EffectiveFrom);
        }
    }
}
