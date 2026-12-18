using StatsTid.Tests.Regression.Config;
using StatsTid.Tests.Regression.Organisation;

namespace StatsTid.Tests.Regression.Worklist;

/// <summary>
/// S150 TASK-15011-T (AC-1.2; P-9, REF:170; R-D12, R-D22, R-D24) - a change to an institution's customary days tells HR which
/// paid months and settled holiday years it reaches.
///
/// <para>
/// <b>In plain language.</b> A customary day (11 March off, say) will change what that day is worth once pay reads it, and
/// nothing recalculates by itself. So when an administrator creates, withdraws or reinstates a custom, every month payroll
/// has already received and every settled holiday year that holds a day the change touches goes on HR's correction worklist
/// under the reason "customary day changed" (<c>CUSTOMARY_DAY_CHANGE</c>), for each employee of that institution the custom
/// applies to: once per month and once per year per write however many of its days land there, pointing at that write's own
/// event. A person of another institution, even a sibling under the same ministry, and a custom narrowed to one agreement
/// for a person of another agreement, get nothing. Nothing is recalculated and no quota is recounted; it is a flag.
/// </para>
///
/// <para>
/// <b>Fixture.</b> <see cref="CustomaryDayWriteTestBase"/> (clock Tuesday 30 June 2026; March 2026 exported; holiday year 2025
/// settled with its boundary 31 December 2026). Docker-gated: <b>CI-pending</b>.
/// </para>
///
/// <para>
/// <b>Expected values come from the spec</b> (REF:170, the plan's P-9 rows and rulings R-A8, R-5a-47/58, R-D12, R-D22, R-D24), not
/// from the code: a write lists the exported months and the settled years its reached days fall in, each once; the trigger's
/// kind is <c>CUSTOMARY_DAY_CHANGE</c> and its event id is the write's own <c>CustomaryDayChanged</c>; <c>EffectiveFrom</c> is the
/// write's first reached day, one value on every row the write lands; a withdrawal reaches the days from its new end on, a
/// creation or reinstatement the days from its start. The accepted limit (customs precedence and the employment window are
/// not applied, so the list may carry a line HR then dismisses) is not pinned: no fact below asserts a missing row where
/// precedence or employment would exclude one. <b>S150 R-D68:</b> W2d-6 reversed that limit (QUAL-BF-013 is upgraded); the exclusions and their
/// matching inclusions are pinned in <c>CustomaryDayWorklistNarrowingTests</c>, and every fact below is unchanged and still holds.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class CustomaryDayWorklistTests : CustomaryDayWriteTestBase
{
    /// <summary>
    /// <b>F (CI).</b> A custom for Wednesday 11 March 2026, valid from Thursday 1 January 2026, is created, withdrawn from Monday
    /// 2 March 2026 and reinstated from Monday 9 March 2026. Each write lands, for the employee of STY01 whose March 2026 is exported
    /// and whose holiday year 2025 is settled, exactly two rows: March 2026 (<c>EXPORTED_MONTH</c>) and (<c>VACATION</c>, 2025)
    /// (<c>SETTLED_YEAR</c>), and appends exactly ONE trigger to each (one per month and per year per write, ruling A8): of kind
    /// <c>CUSTOMARY_DAY_CHANGE</c>, whose event id is that write's own <c>CustomaryDayChanged</c> (CREATED, WITHDRAWN, REINSTATED),
    /// with <c>EffectiveFrom</c> 2026-03-11 (the first day the write reaches: for the withdrawal the custom's day inside
    /// [2 March, for ever), not 2 March) and the actor; no figures (no skip-path report). A person of STY02 (the same
    /// ministry), with the same paid month and settled year, gets no row. The week of 11 March (Monday 9 to Sunday 15) lies wholly
    /// in March, so April is not listed.
    /// <para><b>Red conditions (F).</b> On <c>f717007d</c> no customs write lands a worklist row: the first
    /// <c>Assert.Equal(2, rows.Count)</c> fails with an empty list. A hand-off that listed per day or per route would fail the
    /// one-trigger-per-write counts; one that points its trigger at another event fails the event-id assertion (mutation
    /// <c>15011-T/L-7</c>); one that loses the settled-year half fails the row count (mutation <c>L-6</c>).</para>
    /// </summary>
    [Fact]
    public async Task CreateWithdrawReinstate_EachWriteListsMarchAndTheSettledYear_OneTriggerEach()
    {
        var employee = await SeedPaidEmployeeAsync("STY01", "HK");
        var otherOrg = await SeedPaidEmployeeAsync("STY02", "HK");
        var admin = LocalAdmin();
        const string day = "2026-03-11";

        // 1. Create.
        var (c1, _) = await CreateAsync(admin, "STY01", SingleDateBody(day, validFrom: "2026-01-01"));
        var created = await CustomEventIdAsync("STY01", c1, "CREATED");
        await AssertMarchAndSettledYearAsync(employee, expectedTriggers: 1, (created, day));

        // 2. Withdraw from Monday 2 March: the custom's day lies inside [2 March, for ever).
        await PostOkAsync(admin, $"/api/config/STY01/customary-days/{c1}/withdraw", new { validTo = "2026-03-02" },
            System.Net.HttpStatusCode.OK, "the withdraw");
        var withdrawn = await CustomEventIdAsync("STY01", c1, "WITHDRAWN");
        await AssertMarchAndSettledYearAsync(employee, expectedTriggers: 2, (created, day), (withdrawn, day));

        // 3. Reinstate from Monday 9 March.
        var reinstated = await PostOkAsync(admin, $"/api/config/STY01/customary-days/{c1}/reinstate", new { validFrom = "2026-03-09" },
            System.Net.HttpStatusCode.Created, "the reinstate");
        var c2 = reinstated.GetProperty("customId").GetGuid();
        var reinstateEvent = await CustomEventIdAsync("STY01", c2, "REINSTATED");
        await AssertMarchAndSettledYearAsync(employee, expectedTriggers: 3, (created, day), (withdrawn, day), (reinstateEvent, day));

        // The other institution's person (same ministry) gets nothing from any of the three writes.
        Assert.Empty(await WorklistAsync(otherOrg));
    }

    /// <summary>The employee's rows are exactly March 2026 and (VACATION, 2025), each with the given triggers in order (event id, effective from).</summary>
    private async Task AssertMarchAndSettledYearAsync(string employee, int expectedTriggers, params (Guid EventId, string EffectiveFrom)[] triggers)
    {
        var rows = await WorklistAsync(employee);
        Assert.Equal(2, rows.Count);
        var month = Assert.Single(rows, r => r.Kind == "EXPORTED_MONTH");
        var year = Assert.Single(rows, r => r.Kind == "SETTLED_YEAR");
        Assert.Equal((2026, 3), (month.Year, month.Month));
        Assert.Equal(("VACATION", 2025), (year.EntitlementType, year.EntitlementYear));
        foreach (var row in new[] { month, year })
        {
            Assert.Equal(expectedTriggers, row.Triggers.Count);
            for (var i = 0; i < triggers.Length; i++)
                AssertTrigger(row, i, triggers[i].EventId, triggers[i].EffectiveFrom);
        }
    }

    /// <summary>
    /// <b>F (CI).</b> A recurring custom (11 March every year, valid from Wednesday 1 January 2025) created for an employee of STY01
    /// whose March 2025 and March 2026 are exported and whose holiday years 2024 (boundary 31 December 2025) and 2025 (boundary
    /// 31 December 2026) are settled reaches 11 March 2025 and 11 March 2026 (the days up to the first of July 2026; later years'
    /// days are not paid months yet and lie after both boundaries). The write lands four rows, each with exactly ONE trigger of the
    /// write's own event: March 2025 and March 2026 (<c>EXPORTED_MONTH</c>), and (<c>VACATION</c>, 2024) and (<c>VACATION</c>, 2025)
    /// (<c>SETTLED_YEAR</c>; each year's date rule: the day lies in that year's window and on or before its boundary). Every row carries
    /// <c>EffectiveFrom</c> <b>2025-03-11</b>, the write's FIRST reached day, including the later year's rows.
    /// <para><b>Red conditions (F).</b> On <c>f717007d</c> no row lands: the row-set assertion fails with an empty list. A hand-off
    /// that dated each row by its own day would carry 2026-03-11 on the 2026 and 2025-year rows and fail the date assertion; one
    /// that listed per reached day and not per month would append a second trigger and fail the one-trigger assertion.</para>
    /// </summary>
    [Fact]
    public async Task RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow()
    {
        var employee = await SeedPersonAsync("STY01", "HK");
        await SeedExportAsync(employee, 2025, 3);
        await SeedExportAsync(employee, 2026, 3);
        await SeedSettledYearAsync(employee, 2024, "2025-12-31");
        await SeedSettledYearAsync(employee, 2025, "2026-12-31");

        var (customId, _) = await CreateAsync(LocalAdmin(), "STY01", RecurringBody(3, 11, validFrom: "2025-01-01"));

        var eventId = await CustomEventIdAsync("STY01", customId, "CREATED");
        var rows = await WorklistAsync(employee);
        Assert.Equal(
            new[] { "EXPORTED_MONTH 2025-3", "EXPORTED_MONTH 2026-3", "SETTLED_YEAR VACATION-2024", "SETTLED_YEAR VACATION-2025" },
            rows.Select(r => r.Kind == "EXPORTED_MONTH" ? $"{r.Kind} {r.Year}-{r.Month}" : $"{r.Kind} {r.EntitlementType}-{r.EntitlementYear}").ToArray());
        foreach (var row in rows)
        {
            Assert.Single(row.Triggers);
            AssertTrigger(row, 0, eventId, "2025-03-11");
        }
    }

    /// <summary>
    /// <b>F (CI).</b> A custom narrowed to one agreement (HK) in STY01 lists the HK employee of STY01 (March 2026 and (VACATION, 2025)) and
    /// nobody else: an AC employee of STY01 with the same paid month and settled year, and an HK employee of STY02, get no row.
    /// <para><b>Red conditions (F).</b> On <c>f717007d</c> no row lands, so the HK employee's assertion fails. A hand-off that ignored
    /// the agreement scope would list the AC employee; one that ignored the organisation would list the STY02 employee.</para>
    /// </summary>
    [Fact]
    public async Task AgreementScopedCustom_ListsOnlyThatAgreementsEmployeesOfTheOrganisation()
    {
        var hk = await SeedPaidEmployeeAsync("STY01", "HK");
        var ac = await SeedPaidEmployeeAsync("STY01", "AC");
        var hkElsewhere = await SeedPaidEmployeeAsync("STY02", "HK");

        var (customId, _) = await CreateAsync(LocalAdmin(), "STY01", SingleDateBody("2026-03-11", validFrom: "2026-01-01", agreementCode: "HK"));

        var eventId = await CustomEventIdAsync("STY01", customId, "CREATED");
        var rows = await WorklistAsync(hk);
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal(TriggerKind, Assert.Single(r.Triggers).GetProperty("kind").GetString()));
        AssertTrigger(Assert.Single(rows, r => r.Kind == "EXPORTED_MONTH"), 0, eventId, "2026-03-11");
        Assert.Empty(await WorklistAsync(ac));
        Assert.Empty(await WorklistAsync(hkElsewhere));
    }

    /// <summary>
    /// <b>F (CI), TASK-15071-T (AC-3.5, a customary day).</b> A custom for Tuesday 31 March 2026 (valid from Thursday
    /// 1 January 2026) is created for an employee whose only exported month is April 2026: the write lists NOTHING, no row and no
    /// <c>BackdateWorklistRowCreated</c> event. The day belongs to March, and payroll pays each month on its own days (ADR-043
    /// stage 1), so April's figure does not change.
    /// <para>This fact was <c>BoundaryWeek_31March_IsPaidByApril_ListsAprilWithTheDayAsEffectiveFrom</c> (old: one row, April,
    /// because April's opening week held 31 March); it is renamed and its expectation reversed. The mutations
    /// <c>15011-T/L-11</c> and <c>L-12</c> in its old docstring lose their target (the Monday-of-the-opening-week start and the
    /// week-settling selection are gone) and are not claimed again.</para>
    /// <para><b>Red conditions (F against <c>f31d9397</c>).</b> There 31 March selects the month that paid its week, April
    /// (examination began on Monday 30 March), so one row lands and <c>Assert.Empty</c> fails. Mutation <c>15071-T/L-1</c>
    /// (each day also reaches the month that settles its week) restores that.</para>
    /// </summary>
    [Fact]
    public async Task Custom31March_OnlyAprilExported_ListsNothing_TheDayIsMarchs()
    {
        Assert.Equal(DayOfWeek.Tuesday, new DateOnly(2026, 3, 31).DayOfWeek);
        var employee = await SeedPersonAsync("STY01", "HK");
        await SeedExportAsync(employee, 2026, 4);

        await CreateAsync(LocalAdmin(), "STY01", SingleDateBody("2026-03-31", validFrom: "2026-01-01"));

        Assert.Empty(await WorklistAsync(employee));
        Assert.Equal(0L, await CustomaryDaysTests.ScalarLongAsync(Cs,
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @s AND event_type = 'BackdateWorklistRowCreated'", ("s", $"employee-{employee}")));
    }

    /// <summary>
    /// <b>F (CI), TASK-15071-T (AC-3.5, a customary day).</b> The same custom (Tuesday 31 March 2026) for an employee whose
    /// March AND April 2026 are exported lists exactly one row, <c>EXPORTED_MONTH</c> 2026-3, with one trigger of the write's
    /// own event and <c>EffectiveFrom</c> 2026-03-31. April is not listed. No settled-year row (none is settled).
    /// <para><b>Red conditions (F against <c>f31d9397</c>).</b> There April is listed beside March (the week holding 31 March
    /// is paid by April), so <c>Assert.Single</c> fails with two rows. Mutation <c>15071-T/L-1</c> restores that.</para>
    /// </summary>
    [Fact]
    public async Task Custom31March_MarchAndAprilExported_ListsMarchOnly_WithTheDayAsEffectiveFrom()
    {
        var employee = await SeedPersonAsync("STY01", "HK");
        await SeedExportAsync(employee, 2026, 3);
        await SeedExportAsync(employee, 2026, 4);

        var (customId, _) = await CreateAsync(LocalAdmin(), "STY01", SingleDateBody("2026-03-31", validFrom: "2026-01-01"));

        var eventId = await CustomEventIdAsync("STY01", customId, "CREATED");
        var row = Assert.Single(await WorklistAsync(employee));
        Assert.Equal(("EXPORTED_MONTH", 2026, 3), (row.Kind, row.Year, row.Month));
        Assert.Single(row.Triggers);
        AssertTrigger(row, 0, eventId, "2026-03-31");
    }

    /// <summary>
    /// <b>N (CI; mutation <c>15011-T/L-25</c>), R-5a-72.</b> The canonical row order. One employee has March 2026 exported and two
    /// settled years of different types: (<c>SPECIAL_HOLIDAY</c>, 2024) (taking window 1 May 2025 to 30 April 2026, boundary
    /// 2026-04-30) and (<c>VACATION</c>, 2025) (1 September 2025 to 31 December 2026, boundary 2026-12-31). A custom for Wednesday 11 March
    /// 2026 reaches all three. The write appends its three rows in the canonical order: the exported month first, then the settled
    /// years by entitlement type (ordinal) then year, so <c>SPECIAL_HOLIDAY</c> 2024 before <c>VACATION</c> 2025. A Skema save appends to
    /// the same employee's settled-year rows in the same order under a different lock, so the two cannot wait on each other's rows. The
    /// order is read from the <c>BackdateWorklistRowCreated</c> events by <c>outbox_id</c> (one event per row landed).
    /// <para><b>Red conditions (N).</b> The real type names sort the same by collation and by ordinal, so only a reversal shows a
    /// difference: under <c>15011-T/L-25</c> (the writer sorts its settled years descending) the events come out
    /// <c>VACATION 2025</c> before <c>SPECIAL_HOLIDAY 2024</c> and the sequence assertion fails. It cannot fail on the code before the
    /// canonical order was added (that also appended in type order), so it is a pin, not F.</para>
    /// </summary>
    [Fact]
    public async Task TwoSettledYearsOfDifferentTypes_AreAppendedInCanonicalOrder_AfterTheExportedMonth()
    {
        var employee = await SeedPersonAsync("STY01", "HK");
        await SeedExportAsync(employee, 2026, 3);
        await SeedSettledYearAsync(employee, 2025, "2026-12-31", "VACATION");
        await SeedSettledYearAsync(employee, 2024, "2026-04-30", "SPECIAL_HOLIDAY");

        await CreateAsync(LocalAdmin(), "STY01", SingleDateBody("2026-03-11", validFrom: "2026-01-01"));

        Assert.Equal(
            new[] { "EXPORTED_MONTH 2026-3", "SETTLED_YEAR SPECIAL_HOLIDAY-2024", "SETTLED_YEAR VACATION-2025" },
            await WorklistEventOrderAsync(employee));
    }

    /// <summary>
    /// <b>R (CI).</b> R-D22. A custom recorded on the ministry that holds both institutions (MIN01, created by a GlobalAdmin) reaches
    /// no employee: an employee of STY01 (under MIN01), with the paid month and settled year, gets no row. Coverage is the employee's
    /// own organisation, exactly, and not a parent's; the payroll reader reads one organisation's customs the same way, so the worklist
    /// never lists less than pay reads.
    /// <para><b>Red conditions (R, not F).</b> No customs write lists anything on <c>f717007d</c>, so this holds there too; it pins the
    /// ruling. A coverage that walked the hierarchy (a ministry's custom reaching its institutions' employees) would list March 2026
    /// and the settled year and fail <c>Assert.Empty</c>. No mutation is claimed (it needs a rewritten coverage query). Its
    /// precondition, that the create at MIN01 answers 201, is asserted.</para>
    /// </summary>
    [Fact]
    public async Task CustomOnTheMinistry_ReachesNoEmployeeOfItsInstitutions()
    {
        var employee = await SeedPaidEmployeeAsync("STY01", "HK");

        var (customId, _) = await CreateAsync(
            TransferWriteTests.GlobalAdminClient(Host), "MIN01", SingleDateBody("2026-03-11", validFrom: "2026-01-01"));

        Assert.Equal(1, await CustomaryDaysTests.ScalarLongAsync(Cs, "SELECT COUNT(*) FROM customary_days WHERE org_id = 'MIN01' AND custom_id = @c", ("c", customId)));
        Assert.Empty(await WorklistAsync(employee));
    }

    /// <summary>
    /// <b>N (CI; mutation <c>15011-T/L-8</c>).</b> A withdrawal reaches the days from its new end on, not the custom's whole life. A custom
    /// for Wednesday 11 March 2026 (valid from Thursday 1 January 2026) withdrawn from Thursday 12 March 2026 still covers 11 March, so
    /// the write changes no day: nothing is listed for the employee whose March 2026 is exported and whose year 2025 is settled, and no
    /// worklist event is written.
    /// <para><b>Red conditions.</b> It cannot fail on <c>f717007d</c> (nothing is listed there either), so it is not F; its twin above (a
    /// withdrawal from 2 March) is the F fact. It names the withdraw's reach, which the sprint creates: under mutation
    /// <c>15011-T/L-8</c> the withdraw's reach starts at the custom's own start instead of the new end, so 11 March is reached and
    /// March 2026 and the settled year are listed: <c>Assert.Empty</c> fails.</para>
    /// </summary>
    [Fact]
    public async Task WithdrawFromAfterTheDay_ReachesNoDay_ListsNothing()
    {
        var employee = await SeedPaidEmployeeAsync("STY01", "HK");
        var customId = await SeedCustomAsync("STY01", new DateOnly(2026, 3, 11), recurring: null,
            validFrom: new DateOnly(2026, 1, 1), validTo: null);

        await PostOkAsync(LocalAdmin(), $"/api/config/STY01/customary-days/{customId}/withdraw", new { validTo = "2026-03-12" },
            System.Net.HttpStatusCode.OK, "the withdraw");

        Assert.Empty(await WorklistAsync(employee));
        Assert.Equal(0L, await CustomaryDaysTests.ScalarLongAsync(Cs,
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @s AND event_type = 'BackdateWorklistRowCreated'", ("s", $"employee-{employee}")));
    }
}

/// <summary>
/// S150 TASK-15011-T (5a c2, R-5a-80, R-5a-89) - the customs hand-off is bounded by the employee's exported months, never by today.
///
/// <para>
/// <b>In plain language.</b> Nothing in the product stops a month that has not begun from being sent, approved and exported, so on
/// Wednesday 2 December 2026 January 2027 can already be paid. A custom for Saturday 2 January 2027 changes what that January is
/// worth, so it must be listed, even though the calendar says January has not come. The hand-off therefore looks at the days up to
/// the end of the employee's latest exported month, not up to the end of the current month. A month that was never exported is
/// never listed, by construction: rows come only from the employee's export records, so no fact here pins it.
/// </para>
///
/// <para>
/// <b>Fixture.</b> <see cref="CustomaryDayWriteTestBase"/> with the clock at Wednesday 2 December 2026. Dates checked: Saturday 2 January
/// 2027 lies in January 2027, though the Monday 28 December 2026 to Sunday 3 January 2027 week it sits in starts in December;
/// Thursday 31 December 2026 is December's last day. Docker-gated: <b>CI-pending</b>.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class CustomaryDayWorklistAheadTests : CustomaryDayWriteTestBase
{
    protected override DateOnly HostClock => new(2026, 12, 2);

    /// <summary>
    /// <b>F (CI), R-5a-80 (a).</b> November 2026 and January 2027 are exported (December 2026 is not). A custom for Saturday 2 January
    /// 2027, valid from Wednesday 2 December 2026, is created. The write lists exactly one row, <c>EXPORTED_MONTH</c> (2027, 1), with one
    /// trigger of kind <c>CUSTOMARY_DAY_CHANGE</c>, the CREATED event's id, <c>EffectiveFrom</c> 2027-01-02 and the actor. Nothing for
    /// November (the day's own month is January) and nothing settled.
    /// <para><b>Red conditions (F against <c>3b73556f</c>).</b> There the examined days stop at the end of the current month
    /// (1 January 2027, exclusive), so 2 January is never examined and the list is empty: <c>Assert.Single</c> fails. Mutations
    /// <c>15011-T/L-26</c> (that clip restored), <c>L-27</c> (<c>examinedUntil</c> is the latest month's start, an exclusive end one
    /// month early) and <c>L-29</c> (the span read returns the earliest month as the latest; the second exported month is seeded
    /// so that it matters) each drop 2 January.</para>
    /// </summary>
    [Fact]
    public async Task CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary()
    {
        var employee = await SeedPersonAsync("STY01", "HK");
        await SeedExportAsync(employee, 2026, 11);
        await SeedExportAsync(employee, 2027, 1);

        var (customId, _) = await CreateAsync(LocalAdmin(), "STY01", SingleDateBody("2027-01-02", validFrom: "2026-12-02"));

        var eventId = await CustomEventIdAsync("STY01", customId, "CREATED");
        var row = Assert.Single(await WorklistAsync(employee));
        Assert.Equal(("EXPORTED_MONTH", 2027, 1), (row.Kind, row.Year, row.Month));
        Assert.Single(row.Triggers);
        AssertTrigger(row, 0, eventId, "2027-01-02");
    }

    /// <summary>
    /// <b>F (CI), R-5a-80 (c); R-5a-92.</b> A January day selects January, never the December its week starts in. November, December 2026
    /// and January 2027 are all exported. The custom for Saturday 2 January 2027 (valid from Wednesday 2 December 2026) lists exactly one
    /// row, <c>EXPORTED_MONTH</c> (2027, 1): the day's own month. Its week (Monday 28 December to Sunday 3 January) starts in December,
    /// which is exported, but a month is selected by the day's own month, never by the
    /// week's first day. This fact was <c>CustomOnSaturday2January_WithNoJanuaryExport_ListsNothing</c> (November and December exported,
    /// no January): there the latest exported month ended on 31 December, so the day was never examined and the per-day selection was
    /// never reached, and no mutation of it could turn the fact red. It is re-seeded here, not kept beside, because its old premise
    /// ("nothing is listed for a month that was never exported") is true by construction and pins nothing.
    /// <para><b>Red conditions.</b> F against <c>3b73556f</c>: January is exported ahead, the old clip (1 January 2027) dropped the day, and
    /// the list is empty, so <c>Assert.Single</c> fails. And N under mutation <c>15011-T/L-30r</c> (the customs selection's lower bound is the month of
    /// the day's week start): the selection for 2 January reaches back to 1 December, December is exported, and the list is
    /// <c>[(2026, 12), (2027, 1)]</c>, so <c>Assert.Single</c> fails.</para>
    /// </summary>
    [Fact]
    public async Task CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn()
    {
        var employee = await SeedPersonAsync("STY01", "HK");
        await SeedExportAsync(employee, 2026, 11);
        await SeedExportAsync(employee, 2026, 12);
        await SeedExportAsync(employee, 2027, 1);

        await CreateAsync(LocalAdmin(), "STY01", SingleDateBody("2027-01-02", validFrom: "2026-12-02"));

        var row = Assert.Single(await WorklistAsync(employee));
        Assert.Equal(("EXPORTED_MONTH", 2027, 1), (row.Kind, row.Year, row.Month));
    }
}
