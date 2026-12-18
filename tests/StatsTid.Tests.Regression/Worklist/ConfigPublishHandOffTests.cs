using System.Net;
using System.Text;
using System.Text.Json;
using Npgsql;
using StatsTid.Tests.Regression.Config;
using StatsTid.Tests.Regression.Contracts;
using StatsTid.Tests.Regression.Payroll;
using StatsTid.Tests.Regression.TestSupport;
using static StatsTid.Tests.Regression.Organisation.TransferWriteTests;

namespace StatsTid.Tests.Regression.Worklist;

/// <summary>
/// S148 / TASK-14823-T (AC-C2c hand-off half, AC-C2f, AC-C2g, AC-C2i, AC-C2j, AC-C2t) - a configuration change
/// dated into the past tells HR which paid months and settled holiday years it reaches.
///
/// <para>
/// <b>In plain language.</b> When an administrator saves a configuration (a new agreement version, a position
/// override, an institution's local profile) dated before today, the days from that date on may already have
/// been paid. Every month payroll already received that the change reaches, for each employee it applies to,
/// lands on HR's correction worklist with the reason "configuration changed" (<c>CONFIG_PUBLISHED</c>), once per
/// month however many ways the employee matches. A settled holiday year it reaches is flagged, never revalued.
/// Nothing is recalculated automatically: a GlobalAdmin does that. These facts pin who is listed and which
/// months, and, as importantly, who and which months are not.
/// </para>
///
/// <para>
/// <b>Fixture.</b> <see cref="DatedConfigDockerFixture"/> (one container per fact), a GlobalAdmin client on a host
/// whose clock is fixed at Tuesday 10 November 2026 and whose token's employee id is
/// <c>s148_dated_gadmin</c>. People are made by <see cref="RegressionSeed"/> (HK or AC, organisations from the
/// literal <c>'0001-01-01'</c>), exports and settlements by SQL, and every write goes through the real route.
/// Every date below is a literal whose weekday was checked; every expected kind and date is a literal, never a
/// production constant. Docker-gated: CI-pending, never locally green.
/// </para>
///
/// <para>
/// <b>Expected values come from the refinement (REF:454, :457-:461) and ADR-043 D12, not from the code.</b> A
/// bounded stretch selects exactly the months holding one of its own days (payroll pays each month on its own days,
/// ADR-043 stage 1), so a stretch ending Tuesday 31 March 2026 (exclusive end 1 April) lists March and not April. OK24
/// governs until 31 March 2026, OK26 from 1 April 2026 (the OK-version resolver).
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class ConfigPublishHandOffTests : DatedPayrollFixture
{
    /// <summary>The fixed clock: Tuesday 10 November 2026.</summary>
    private static readonly DateOnly Clock = new(2026, 11, 10);

    /// <summary>The employee id <see cref="DatedConfigDockerFixture"/>'s admin token carries.</summary>
    private const string AdminId = "s148_dated_gadmin";

    private const string Kind = "CONFIG_PUBLISHED";

    // ─── AC-C2g ──────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>F (CI).</b> AC-C2g. A person on HK in STY01, January to May 2026 exported; an HK OK24 draft published
    /// dated Monday 5 January 2026 lists January, February and March 2026, and neither April nor May. OK24 governs
    /// until Tuesday 31 March, so the publish reaches <c>[5 Jan, 1 Apr)</c>, and no day of April is changed. Each row
    /// carries one <c>CONFIG_PUBLISHED</c> trigger dated 2026-01-05, the publish event's id and the admin's id.
    /// <para>This fact was <c>Ok24PublishMonday5January2026_ListsJanuaryToApril_NotMay</c> (old: April too, because the
    /// week Monday 30 March to Sunday 5 April was paid by April); renamed, April's row removed (TASK-15071-T, AC-3.5).</para>
    /// <para><b>Red conditions (F against <c>f31d9397</c>).</b> There the bound widens to Monday 6 April and April is
    /// listed: four rows, so <c>Assert.DoesNotContain</c> on April fails. Mutation <c>15071-T/L-1</c> (a bounded reach
    /// widened to the Monday after its last week) restores that. "May not listed" holds on the base too (the reach ends
    /// with OK24); it is the half that catches a reach that ignored the end of OK24. The serial premise is the fixture's:
    /// one container per fact.</para>
    /// </summary>
    [Fact]
    public async Task Ok24PublishMonday5January2026_ListsJanuaryToMarch_NotAprilNorMay()
    {
        var admin = AdminAt(Clock);
        var person = await SeedPersonAsync(ConnectionString, "STY01", "HK");
        foreach (var month in new[] { 1, 2, 3, 4, 5 })
            await SeedExportRecordAsync(person, 2026, month);

        var (configId, version) = await CreateDraftAsync(admin, ConfigBody("HK", "OK24"));
        await PublishOkAsync(admin, configId, version, "2026-01-05");

        var rows = await ReadRowsAsync(person);
        AssertExportedMonths(rows, "2026-01-05", await EventIdAsync($"agreement-config-{configId}", "AgreementConfigPublished"),
            (2026, 1), (2026, 2), (2026, 3));
        Assert.DoesNotContain(rows, r => r.Month == 4);
        Assert.DoesNotContain(rows, r => r.Month == 5);
        Assert.Equal(3, rows.Count);
    }

    // ─── AC-C2c (recalculation) ──────────────────────────────────────────────────

    /// <summary>
    /// <b>F (CI).</b> AC-C2c, the recalculation half (S148 TASK-14828-T). An HK/OK26 full-timer in STY01 with 7.4 h on every June
    /// weekday; June 2026 is exported through the real payroll host under the seeded 37-hour version (closing flex 0.00). HK/OK26
    /// is then published with a 32-hour weekly norm applying from Monday 4 May 2026: June's worklist row lands (TASK-14823-T's
    /// half) and the export record is untouched. A GlobalAdmin's <c>POST /api/payroll/recalculate</c> of June answers 200 and pays
    /// the month under the NEW version: the correction's closing flex is <b>22.00</b> (22 weekdays x (7.40 - 6.40)), where it was
    /// 0.00. The worklist row is then resolved <c>RECALCULATED</c> (200) and the resolve is audited: one
    /// <c>BackdateWorklistRowResolved</c> outbox event and one audit row for the employee.
    ///
    /// <para>
    /// <b>Red conditions</b> (Docker-gated; CI-pending; argued statically). On the code before the stack <c>/recalculate</c>
    /// priced June on the compiled 37 h, so the closing flex after is 0.00 and the <c>22.00</c> assertion fails; the worklist
    /// assertions are TASK-14823's and pass after it.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Recalculate_PaysNewVersion_ResolvedRecalculatedAudited()
    {
        var admin = AdminAt(Clock); // boots the Backend host before anyone is seeded
        const string employeeId = "EMP-S148-RECALC-PAYS";
        var jun01 = new DateOnly(2026, 6, 1);
        var jun30 = new DateOnly(2026, 6, 30);
        await SeedEmployeeAsync(employeeId, "STY01", "HK");
        await SeedWeekdayHoursAsync(employeeId, "HK", Ok26, jun01, jun30);
        await SeedApprovedMonthAsync(employeeId, "STY01", "HK", Ok26, jun01, jun30);

        var exported = await CalculateAndExportAsync(employeeId, "HK", Ok26, "STY01", jun01, jun30);
        AssertOk(exported);
        Assert.Equal((decimal?)0.00m, ReadResult(exported.Json).ClosingFlexBalance);
        var recordBefore = await ReadExportRecordAsync(employeeId, 2026, 6);

        await CreateAndPublishAsync(admin, HkBody(32m), "2026-05-04");

        var rows = await ReadRowsAsync(employeeId);
        Assert.Single(rows, r => r.Kind == "EXPORTED_MONTH" && r.Year == 2026 && r.Month == 6);
        Assert.Equal(recordBefore, await ReadExportRecordAsync(employeeId, 2026, 6));

        var recalculated = await RecalculateAsync(employeeId, "HK", Ok26, "STY01", jun01, jun30);
        AssertOk(recalculated);
        using (var doc = JsonDocument.Parse(recalculated.Json))
        {
            Assert.Equal(0.00m, doc.RootElement.GetProperty("closingFlexBalanceBefore").GetDecimal());
            Assert.Equal(22.00m, doc.RootElement.GetProperty("closingFlexBalanceAfter").GetDecimal());
        }

        var worklistId = await ScalarAsync<Guid>(
            "SELECT worklist_id FROM hr_backdate_worklist WHERE employee_id = @e AND kind = 'EXPORTED_MONTH' AND year = 2026 AND month = 6 AND resolved_at IS NULL",
            ("e", employeeId));
        var version = await ScalarAsync<long>("SELECT version FROM hr_backdate_worklist WHERE worklist_id = @id", ("id", worklistId));
        using (var resolve = await admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
                   HttpMethod.Post, $"/api/hr/backdate-worklist/{worklistId}/resolve",
                   """{"resolution":"RECALCULATED","reason":"Recalculated June 2026 under the new HK configuration"}""", version)))
        {
            Assert.True(resolve.StatusCode == HttpStatusCode.OK,
                $"resolve expected 200, got {(int)resolve.StatusCode}: {await resolve.Content.ReadAsStringAsync()}");
        }

        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @s AND event_type = 'BackdateWorklistRowResolved'",
            ("s", $"employee-{employeeId}")));
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM audit_projection WHERE event_type = 'BackdateWorklistRowResolved' AND target_resource_id = @e",
            ("e", employeeId)));
    }

    // ─── AC-C2f ──────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>F (CI).</b> AC-C2f (override). E1 holds <c>SPECIALIST</c> all year, E2 holds <c>TEACHING_STAFF</c>; both
    /// are on AC with March 2026 exported. An (AC, OK24, <c>SPECIALIST</c>) override created dated Monday
    /// 2 March 2026 (a 4-week norm period only; S150 TASK-15041, RQ-j: was the flex cap only) lists E1's March and nothing for E2.
    /// <para><b>Red conditions.</b> Before TASK-14823 the create lands no row: <c>AssertExportedMonths</c> on E1
    /// fails with an empty list. "E2 nothing" holds today and is the discriminating half afterwards (a reach
    /// that ignored the position would list E2).</para>
    /// </summary>
    [Fact]
    public async Task OverrideListsOnlyPositionHolders()
    {
        var admin = AdminAt(Clock);
        var e1 = await SeedHolderAsync("SPECIALIST");
        var e2 = await SeedHolderAsync("TEACHING_STAFF");
        await SeedExportRecordAsync(e1, 2026, 3);
        await SeedExportRecordAsync(e2, 2026, 3);

        var (overrideId, _) = await CreateOverrideAsync(
            admin, OverrideBody("AC", "OK24", "SPECIALIST", weeklyNormHours: null, appliesFrom: "2026-03-02"));

        var eventId = await EventIdAsync($"position-override-{overrideId}", "PositionOverrideCreated");
        AssertExportedMonths(await ReadRowsAsync(e1), "2026-03-02", eventId, (2026, 3));
        Assert.Empty(await ReadRowsAsync(e2));
    }

    /// <summary>
    /// <b>F (CI).</b> AC-C2f (local profile, by the dated organisation). E3 was in STY01 until Monday 1 June 2026
    /// and then in STY02 (moved out after March); E4 was in STY02 until 1 June and then in STY01 (moved in after
    /// March); both on HK, March 2026 exported. STY01's (HK, OK24) local profile written dated Monday 2 March 2026
    /// lists E3's March and nothing for E4, although E4 is in STY01 today and E3 is not.
    /// <para><b>Red conditions.</b> Before TASK-14823 the write lands no row: E3's assertion fails with an empty
    /// list. "E4 nothing" holds today; afterwards it fails if the match reads <c>users.primary_org_id</c> (today's
    /// organisation) instead of the dated organisation.</para>
    /// </summary>
    [Fact]
    public async Task LocalProfileListsByDatedOrganisation()
    {
        var admin = AdminAt(Clock);
        var e3 = await SeedPersonAsync(ConnectionString, "STY01", "HK");
        var e4 = await SeedPersonAsync(ConnectionString, "STY02", "HK");
        await MoveOrganisationAsync(e3, "STY02", new DateOnly(2026, 6, 1));
        await MoveOrganisationAsync(e4, "STY01", new DateOnly(2026, 6, 1));
        await SeedExportRecordAsync(e3, 2026, 3);
        await SeedExportRecordAsync(e4, 2026, 3);

        using var rsp = await PutLocalProfileAsync(admin, "STY01", "HK", "OK24", "2026-03-02");
        Assert.True(rsp.StatusCode == HttpStatusCode.OK,
            $"local profile write expected 200, got {(int)rsp.StatusCode}: {await rsp.Content.ReadAsStringAsync()}");

        var eventId = await EventIdAsync("local-agreement-profile-STY01-HK-OK24", "LocalAgreementProfileChanged");
        AssertExportedMonths(await ReadRowsAsync(e3), "2026-03-02", eventId, (2026, 3));
        Assert.Empty(await ReadRowsAsync(e4));
    }

    // ─── AC-C2j ──────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>F (CI).</b> AC-C2j (1). A person on AC holds <c>SPECIALIST</c> through Tuesday 31 March 2026 and
    /// <c>TEACHING_STAFF</c> from Wednesday 1 April; January to April 2026 exported. An (AC, OK24, <c>SPECIALIST</c>)
    /// override created dated Monday 5 January 2026 lists January, February and March, and not April: the match
    /// ends on 31 March, a day of March, so no day of April is changed.
    /// <para>This fact was <c>PositionMatchEndsSunday29March_AprilNotListed</c> (old: a match ending on a Sunday, the
    /// day the retired week widening stopped at). Re-pinned on a Tuesday, where the widening would have reached April
    /// (TASK-15071-T, AC-3.5).</para>
    /// <para><b>Red conditions (F against <c>f31d9397</c>).</b> There the match's last day, Tuesday 31 March, sits in a
    /// week April paid, so the bound widens to Monday 6 April and April is listed: <c>Assert.DoesNotContain</c> fails.
    /// Mutation <c>15071-T/L-1</c> restores that. A reach that treated the 1 April position change as a match would
    /// list April too.</para>
    /// </summary>
    [Fact]
    public async Task PositionMatchEndsTuesday31March_AprilNotListed()
    {
        var admin = AdminAt(Clock);
        var person = await SeedHolderAsync("SPECIALIST");
        Assert.Equal(DayOfWeek.Tuesday, new DateOnly(2026, 3, 31).DayOfWeek);
        await ClosePositionAsync(person, new DateOnly(2026, 4, 1));
        await InsertProfileRowAsync(person, "TEACHING_STAFF", new DateOnly(2026, 4, 1), to: null);
        foreach (var month in new[] { 1, 2, 3, 4 })
            await SeedExportRecordAsync(person, 2026, month);

        var (overrideId, _) = await CreateOverrideAsync(
            admin, OverrideBody("AC", "OK24", "SPECIALIST", weeklyNormHours: null, appliesFrom: "2026-01-05"));

        var rows = await ReadRowsAsync(person);
        AssertExportedMonths(rows, "2026-01-05", await EventIdAsync($"position-override-{overrideId}", "PositionOverrideCreated"),
            (2026, 1), (2026, 2), (2026, 3));
        Assert.DoesNotContain(rows, r => r.Month == 4);
    }

    /// <summary>
    /// <b>F (CI).</b> AC-C2j (2). A person on HK in STY01 moved to STY02 effective Wednesday 1 April 2026; January to
    /// April 2026 exported. STY01's (HK, OK24) local profile written dated Monday 5 January 2026 lists January,
    /// February and March, and not April.
    /// <para>This fact was <c>OrganisationMatchEndsSunday29March_AprilNotListed</c> (old: the move on Monday 30 March, the
    /// match ending on a Sunday); re-pinned on the Tuesday 31 March end (TASK-15071-T, AC-3.5).</para>
    /// <para><b>Red conditions (F against <c>f31d9397</c>).</b> As the position arm: the match's last day, 31 March, is
    /// widened to Monday 6 April and April is listed. Mutation <c>15071-T/L-1</c> restores that.</para>
    /// </summary>
    [Fact]
    public async Task OrganisationMatchEndsTuesday31March_AprilNotListed()
    {
        var admin = AdminAt(Clock);
        var person = await SeedPersonAsync(ConnectionString, "STY01", "HK");
        await MoveOrganisationAsync(person, "STY02", new DateOnly(2026, 4, 1));
        foreach (var month in new[] { 1, 2, 3, 4 })
            await SeedExportRecordAsync(person, 2026, month);

        using var rsp = await PutLocalProfileAsync(admin, "STY01", "HK", "OK24", "2026-01-05");
        Assert.True(rsp.StatusCode == HttpStatusCode.OK,
            $"local profile write expected 200, got {(int)rsp.StatusCode}: {await rsp.Content.ReadAsStringAsync()}");

        var rows = await ReadRowsAsync(person);
        AssertExportedMonths(rows, "2026-01-05",
            await EventIdAsync("local-agreement-profile-STY01-HK-OK24", "LocalAgreementProfileChanged"),
            (2026, 1), (2026, 2), (2026, 3));
        Assert.DoesNotContain(rows, r => r.Month == 4);
    }

    // ─── AC-C2c (hand-off half) ──────────────────────────────────────────────────

    /// <summary>
    /// <b>F (CI).</b> AC-C2c, the hand-off half (the pay half is TASK-14828-T's). A person on HK in STY01 with June
    /// 2026 exported; an HK OK26 draft published dated Monday 25 May 2026 (before June) leaves June's export record
    /// exactly as it was (content hash, both line columns, exported-at), lands June's row with one
    /// <c>CONFIG_PUBLISHED</c> trigger, one <c>BackdateWorklistRowCreated</c> event on <c>employee-{person}</c>
    /// whose <c>triggerKind</c> is <c>CONFIG_PUBLISHED</c> and whose trigger event is the publish's own
    /// <c>AgreementConfigPublished</c>, and one ADR-026 audit row for that event targeting the person's
    /// organisation (STY01) and the person.
    /// <para><b>Red conditions.</b> Before TASK-14823 the publish lands no row: <c>Assert.Single</c> on the
    /// worklist rows fails with zero rows (and no event and no audit row exist). The unchanged-record assertion is
    /// an R: a hand-off that touched the record would fail it.</para>
    /// </summary>
    [Fact]
    public async Task PublishBeforeExportedMonth_LinesUnchanged_RowWithEventAndAudit()
    {
        var admin = AdminAt(Clock);
        var person = await SeedPersonAsync(ConnectionString, "STY01", "HK");
        await SeedExportRecordAsync(person, 2026, 6);
        var before = await ReadExportRecordAsync(person, 2026, 6);
        Assert.Equal("hash-2026-6", before.ContentHash);

        var (configId, version) = await CreateDraftAsync(admin, ConfigBody("HK", "OK26"));
        await PublishOkAsync(admin, configId, version, "2026-05-25");

        var publishEventId = await EventIdAsync($"agreement-config-{configId}", "AgreementConfigPublished");
        var rows = await ReadRowsAsync(person);
        AssertExportedMonths(rows, "2026-05-25", publishEventId, (2026, 6));
        Assert.Single(rows);

        Assert.Equal(before, await ReadExportRecordAsync(person, 2026, 6));

        var created = await CountAsync(
            """
            SELECT COUNT(*) FROM outbox_events
            WHERE stream_id = @s AND event_type = 'BackdateWorklistRowCreated'
              AND event_payload ->> 'triggerKind' = 'CONFIG_PUBLISHED'
              AND event_payload ->> 'triggerEventId' = @t
            """, ("s", $"employee-{person}"), ("t", publishEventId.ToString()));
        Assert.Equal(1, created);
        var createdEventId = await EventIdAsync($"employee-{person}", "BackdateWorklistRowCreated");
        Assert.Equal(1, await CountAsync(
            "SELECT COUNT(*) FROM audit_projection WHERE event_id = @e AND event_type = 'BackdateWorklistRowCreated'",
            ("e", createdEventId)));
        Assert.Equal("STY01", await ScalarAsync<string>(
            "SELECT target_org_id FROM audit_projection WHERE event_id = @e", ("e", createdEventId)));
        Assert.Equal(person, await ScalarAsync<string>(
            "SELECT target_resource_id FROM audit_projection WHERE event_id = @e", ("e", createdEventId)));
    }

    // ─── AC-C2i ──────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>F (CI).</b> AC-C2i. // S150 REF:148 (owner Q3 = A): this fact was
    /// <c>LocalProfileWriteIntoSettledYear_SettledYearRow_NoRevaluation</c>; a local-profile write now re-derives the
    /// bookings it moves, so "no revaluation" is no longer the rule. A person on HK in STY01 whose VACATION year 2025 is
    /// settled (an ACTIVE YEAR_END settlement whose valuation boundary is 2026-12-31; balance total 25, used 0.5) and holds
    /// ONE booking, 3.7 h on Wednesday 3 June 2026 stored at 3.7 / 7.40 = 0.5000; STY01's (HK, OK26) local profile written
    /// dated Monday 1 June 2026 with a 35 hour week (a 7.00 h day) lands ONE SETTLED_YEAR row (VACATION, 2025) holding TWO
    /// <c>CONFIG_PUBLISHED</c> triggers of the write's one event, both dated 2026-06-01 (the fact's original purpose; R-5a-47):
    /// the skip-path report (stored use 0.5000, would-be use 0.5286) and the date-path hand-off (no figures); the upsert appends. And the balance's counted total stays
    /// FROZEN at 25 / 0.5: the booking row is rewritten to 3.7 / 7.00 = 0.5286, pending is set to 0.5286 - 0.5 = 0.0286, and
    /// exactly ONE <c>EntitlementBalanceRevalued</c> is written (<c>usedDelta</c> 0, withheld 0.0286, trigger
    /// <c>CONFIG_PUBLISHED</c>). No month was exported, so no EXPORTED_MONTH row lands.
    /// <para><b>Red conditions.</b> Before TASK-14823 the write lands no row: <c>Assert.Single</c> on the
    /// SETTLED_YEAR rows fails with zero rows. Before TASK-15004 the write re-derives nothing: the row stays 0.5000 and no
    /// event is written.</para>
    /// </summary>
    [Fact]
    public async Task LocalProfileWriteIntoSettledYear_SettledYearRow_RowsRewritten_UsedFrozen_PendingSet()
    {
        var admin = AdminAt(Clock);
        var person = await SeedPersonAsync(ConnectionString, "STY01", "HK");
        await ExecAsync(
            """
            INSERT INTO vacation_settlements
                (employee_id, entitlement_type, entitlement_year, sequence,
                 settlement_state, trigger, snapshot)
            VALUES (@e, 'VACATION', 2025, 1, 'SETTLED', 'YEAR_END',
                    jsonb_build_object('settlementBoundaryDate', '2026-12-31'))
            """, ("e", person));
        await ExecAsync(
            """
            INSERT INTO entitlement_balances
                (balance_id, employee_id, entitlement_type, entitlement_year, total_quota, used)
            VALUES (gen_random_uuid(), @e, 'VACATION', 2025, 25, 0.5)
            """, ("e", person));
        await ExecAsync(
            """
            INSERT INTO absences_projection (event_id, employee_id, date, absence_type, hours, feriedage,
                                             agreement_code, ok_version, occurred_at, outbox_id)
            VALUES (gen_random_uuid(), @e, DATE '2026-06-03', 'VACATION', 3.7, 0.5000, 'HK', 'OK26', NOW(), 0)
            """, ("e", person));

        using var rsp = await PutLocalProfileAsync(admin, "STY01", "HK", "OK26", "2026-06-01", weeklyNormHours: 35m);
        Assert.True(rsp.StatusCode == HttpStatusCode.OK,
            $"local profile write expected 200, got {(int)rsp.StatusCode}: {await rsp.Content.ReadAsStringAsync()}");

        var rows = await ReadRowsAsync(person);
        var row = Assert.Single(rows, r => r.Kind == "SETTLED_YEAR");
        Assert.Equal(("VACATION", 2025), (row.EntitlementType, row.EntitlementYear));
        // S150 R-5a-47: the skip path (the figures) then the date path, the same kind, event and actor.
        Assert.Equal(2, row.Triggers.Count);
        var writeEvent = await EventIdAsync("local-agreement-profile-STY01-HK-OK26", "LocalAgreementProfileChanged");
        foreach (var t in row.Triggers)
        {
            Assert.Equal(Kind, t.GetProperty("kind").GetString());
            Assert.Equal("2026-06-01", t.GetProperty("effectiveFrom").GetString());
            Assert.Equal(writeEvent, t.GetProperty("eventId").GetGuid());
            Assert.Equal(AdminId, t.GetProperty("actorId").GetString());
        }
        var figures = Assert.Single(row.Triggers, t => t.TryGetProperty("storedUse", out _));
        Assert.Multiple(
            () => Assert.Equal(0.5000m, figures.GetProperty("storedUse").GetDecimal()),
            () => Assert.Equal(0.5286m, figures.GetProperty("wouldBeUse").GetDecimal()));
        Assert.Single(rows);

        // The counted total is frozen; the row is rewritten; pending holds the difference; one event reports it.
        Assert.Equal((25m, 0.5m), await ReadBalanceAsync(person));
        Assert.Equal(0.5286m, await ScalarAsync<decimal>(
            "SELECT feriedage FROM absences_projection WHERE employee_id = @e AND absence_type = 'VACATION'", ("e", person)));
        Assert.Equal(0.0286m, await ScalarAsync<decimal>(
            "SELECT pending_used_delta FROM entitlement_balances WHERE employee_id = @e AND entitlement_type = 'VACATION' AND entitlement_year = 2025",
            ("e", person)));
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @s AND event_type = 'EntitlementBalanceRevalued'",
            ("s", $"employee-{person}")));
        using var revalued = JsonDocument.Parse((await ScalarAsync<string>(
            "SELECT event_payload::text FROM outbox_events WHERE stream_id = @s AND event_type = 'EntitlementBalanceRevalued'",
            ("s", $"employee-{person}")))!);
        Assert.Multiple(
            () => Assert.Equal("CONFIG_PUBLISHED", revalued.RootElement.GetProperty("triggerKind").GetString()),
            () => Assert.Equal(0m, revalued.RootElement.GetProperty("usedDelta").GetDecimal()),
            () => Assert.Equal(0.0286m, revalued.RootElement.GetProperty("withheldUsedDelta").GetDecimal()),
            () => Assert.Equal(0.0286m, revalued.RootElement.GetProperty("pendingUsedDeltaAfter").GetDecimal()));
    }

    // ─── AC-C2t ──────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>F (CI).</b> AC-C2t (once per month; ruling A8). A person on AC holds <c>SPECIALIST</c> until Tuesday
    /// 10 February 2026, <c>TEACHING_STAFF</c> on Wednesday 11 February, and <c>SPECIALIST</c> again from Thursday
    /// 12 February; February 2026 exported. An (AC, OK24, <c>SPECIALIST</c>) override created dated Monday
    /// 5 January 2026 matches in two separate stretches that both reach February (the first ends on Tuesday
    /// 10 February, the second starts on Thursday 12 February). February's row holds exactly ONE trigger and exactly one <c>BackdateWorklistRowCreated</c>
    /// was emitted for the person.
    /// <para><b>Red conditions.</b> Before TASK-14823 no row lands: <c>Assert.Single</c> on the rows fails. After
    /// an implementation that lists per stretch, February's row would hold two triggers (and two events), so the
    /// single-trigger and single-event assertions fail.</para>
    /// </summary>
    [Fact]
    public async Task TwoMatchingIntervalsReachingOneMonth_OneTrigger()
    {
        var admin = AdminAt(Clock);
        var person = await SeedHolderAsync("SPECIALIST");
        await ClosePositionAsync(person, new DateOnly(2026, 2, 11));
        await InsertProfileRowAsync(person, "TEACHING_STAFF", new DateOnly(2026, 2, 11), to: new DateOnly(2026, 2, 12));
        await InsertProfileRowAsync(person, "SPECIALIST", new DateOnly(2026, 2, 12), to: null);
        await SeedExportRecordAsync(person, 2026, 2);

        var (overrideId, _) = await CreateOverrideAsync(
            admin, OverrideBody("AC", "OK24", "SPECIALIST", weeklyNormHours: null, appliesFrom: "2026-01-05"));

        var rows = await ReadRowsAsync(person);
        AssertExportedMonths(rows, "2026-01-05", await EventIdAsync($"position-override-{overrideId}", "PositionOverrideCreated"),
            (2026, 2));
        Assert.Single(rows);
        Assert.Equal(1, await CountAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @s AND event_type = 'BackdateWorklistRowCreated'",
            ("s", $"employee-{person}")));
    }

    // ─── R4 (fix-up 1) ──────────────────────────────────────────────────────────

    /// <summary>
    /// <b>R (CI) against the stack tip; F against master (<c>5685aa3d</c>, where no save lands a row).</b> Two saves of
    /// one key reaching the same exported month land ONE row, not two. A person on HK in STY01 with March 2026
    /// exported; STY01's (HK, OK24) local profile is created dated Monday 2 March 2026 and then saved again
    /// (<c>If-Match: "1"</c>) dated Monday 9 March 2026, so both reach March. March's worklist row carries two
    /// <c>CONFIG_PUBLISHED</c> triggers (2026-03-02, then 2026-03-09) and has version 2, and the person's stream holds
    /// two <c>BackdateWorklistRowCreated</c> events, the first with <c>appended</c> false and the second with
    /// <c>appended</c> true.
    /// <para><b>Red conditions.</b> A hand-off that inserted a second row per save fails <c>Assert.Single(rows)</c>; one
    /// that dropped the second trigger fails the trigger assertion; an upsert that did not bump the version, or an
    /// event that always said <c>appended: false</c>, fails the version and event assertions. Kind R on the tip
    /// because the shared upsert already appends; this is the first pin that a configuration save does.</para>
    /// </summary>
    [Fact]
    public async Task TwoSavesReachingOneExportedMonth_OneRowTwoTriggers_SecondEventAppended()
    {
        var admin = AdminAt(Clock);
        var person = await SeedPersonAsync(ConnectionString, "STY01", "HK");
        await SeedExportRecordAsync(person, 2026, 3);

        using (var first = await PutLocalProfileAsync(admin, "STY01", "HK", "OK24", "2026-03-02"))
            Assert.True(first.StatusCode == HttpStatusCode.OK,
                $"first local profile write expected 200, got {(int)first.StatusCode}: {await first.Content.ReadAsStringAsync()}");
        using (var second = await PutLocalProfileAsync(admin, "STY01", "HK", "OK24", "2026-03-09", ifMatchVersion: 1))
            Assert.True(second.StatusCode == HttpStatusCode.OK,
                $"second local profile write expected 200, got {(int)second.StatusCode}: {await second.Content.ReadAsStringAsync()}");

        var rows = await ReadRowsAsync(person);
        var row = Assert.Single(rows);
        Assert.Equal(("EXPORTED_MONTH", 2026, 3), (row.Kind, row.Year, row.Month));
        Assert.Equal(new[] { "2026-03-02", "2026-03-09" },
            row.Triggers.Select(t => t.GetProperty("effectiveFrom").GetString()).ToArray());
        Assert.All(row.Triggers, t => Assert.Equal(Kind, t.GetProperty("kind").GetString()));
        Assert.Equal(2L, await ScalarAsync<long>(
            "SELECT version FROM hr_backdate_worklist WHERE employee_id = @e", ("e", person)));

        var appended = new List<bool>();
        await using (var conn = new NpgsqlConnection(ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """
                SELECT (event_payload ->> 'appended')::boolean FROM outbox_events
                WHERE stream_id = @s AND event_type = 'BackdateWorklistRowCreated' ORDER BY outbox_id
                """, conn);
            cmd.Parameters.AddWithValue("s", $"employee-{person}");
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                appended.Add(reader.GetBoolean(0));
        }
        Assert.Equal(new[] { false, true }, appended.ToArray());
    }

    // ─── assertions ──────────────────────────────────────────────────────────────

    /// <summary>The person's rows are exactly the EXPORTED_MONTH rows for <paramref name="months"/> (any order), each
    /// with one trigger of kind <c>CONFIG_PUBLISHED</c> (the literal), the given date, the write's own event and the
    /// admin's id. Rows of other kinds fail the month comparison only through the callers' count assertions.</summary>
    private static void AssertExportedMonths(
        IReadOnlyList<WorklistRow> rows, string effectiveFrom, Guid eventId, params (int Year, int Month)[] months)
    {
        var exported = rows.Where(r => r.Kind == "EXPORTED_MONTH").ToList();
        Assert.Equal(months.OrderBy(m => m).ToArray(), exported.Select(r => (r.Year!.Value, r.Month!.Value)).OrderBy(m => m).ToArray());
        foreach (var row in exported)
        {
            var trigger = Assert.Single(row.Triggers);
            Assert.Equal(Kind, trigger.GetProperty("kind").GetString());
            Assert.Equal(effectiveFrom, trigger.GetProperty("effectiveFrom").GetString());
            Assert.Equal(eventId, trigger.GetProperty("eventId").GetGuid());
            Assert.Equal(AdminId, trigger.GetProperty("actorId").GetString());
        }
    }

    // ─── fixtures and reads ──────────────────────────────────────────────────────

    private sealed record WorklistRow(
        string Kind, int? Year, int? Month, string? EntitlementType, int? EntitlementYear, IReadOnlyList<JsonElement> Triggers);

    private sealed record ExportRecord(string ContentHash, string OriginalLines, string CurrentLines, DateTime ExportedAt);

    private async Task<IReadOnlyList<WorklistRow>> ReadRowsAsync(string employeeId)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT kind, year, month, entitlement_type, entitlement_year, triggers::text
            FROM hr_backdate_worklist WHERE employee_id = @e ORDER BY created_at, worklist_id
            """, conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        var rows = new List<WorklistRow>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new WorklistRow(
                reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetInt32(1),
                reader.IsDBNull(2) ? null : reader.GetInt32(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetInt32(4),
                JsonSerializer.Deserialize<JsonElement>(reader.GetString(5)).EnumerateArray().ToList()));
        }
        return rows;
    }

    /// <summary>The one event of <paramref name="eventType"/> on <paramref name="streamId"/> (a fresh container holds one).</summary>
    private async Task<Guid> EventIdAsync(string streamId, string eventType)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT event_id FROM outbox_events WHERE stream_id = @s AND event_type = @t ORDER BY outbox_id", conn);
        cmd.Parameters.AddWithValue("s", streamId);
        cmd.Parameters.AddWithValue("t", eventType);
        var ids = new List<Guid>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            ids.Add(reader.GetGuid(0));
        return Assert.Single(ids);
    }

    private Task SeedExportRecordAsync(string employeeId, int year, int month) =>
        ExecAsync(
            """
            INSERT INTO payroll_export_records
                (export_id, period_id, employee_id, year, month,
                 original_lines, current_effective_lines, content_hash)
            VALUES (gen_random_uuid(), NULL, @e, @y, @m,
                    '[{"wageType":"SLS_0110","hours":7.4}]'::jsonb, '[{"wageType":"SLS_0110","hours":7.4}]'::jsonb, @hash)
            """, ("e", employeeId), ("y", year), ("m", month), ("hash", $"hash-{year}-{month}"));

    private async Task<ExportRecord> ReadExportRecordAsync(string employeeId, int year, int month)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT content_hash, original_lines::text, current_effective_lines::text, exported_at
            FROM payroll_export_records WHERE employee_id = @e AND year = @y AND month = @m
            """, conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("y", year);
        cmd.Parameters.AddWithValue("m", month);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "expected the seeded payroll_export_records row.");
        return new ExportRecord(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetDateTime(3));
    }

    private async Task<(decimal Total, decimal Used)> ReadBalanceAsync(string employeeId)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT total_quota, used FROM entitlement_balances
            WHERE employee_id = @e AND entitlement_type = 'VACATION' AND entitlement_year = 2025
            """, conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "expected the seeded entitlement_balances row.");
        return (reader.GetDecimal(0), reader.GetDecimal(1));
    }

    /// <summary>A person on AC in STY01 holding <paramref name="position"/> from the start of time (the profile row is the seed's).</summary>
    private async Task<string> SeedHolderAsync(string position)
    {
        var userId = "usr_s148_cfg_" + Guid.NewGuid().ToString("N")[..8];
        await RegressionSeed.SeedEmployeeAsync(ConnectionString, userId, "STY01", agreementCode: "AC", position: position);
        return userId;
    }

    /// <summary>Ends the person's open profile row, end-exclusive, on <paramref name="at"/>.</summary>
    private Task ClosePositionAsync(string employeeId, DateOnly at) =>
        ExecAsync(
            "UPDATE employee_profiles SET effective_to = @at WHERE employee_id = @e AND effective_to IS NULL",
            ("e", employeeId), ("at", at));

    /// <summary>Adds a profile row at <paramref name="position"/> over [<paramref name="from"/>, <paramref name="to"/>), open when null.</summary>
    private Task InsertProfileRowAsync(string employeeId, string position, DateOnly from, DateOnly? to) =>
        ExecAsync(
            """
            INSERT INTO employee_profiles
                (profile_id, employee_id, part_time_fraction, position, effective_from, effective_to, version, employment_category)
            VALUES (gen_random_uuid(), @e, 1.000, @p, @from, @to, 1,
                    (SELECT u.employment_category FROM users u WHERE u.user_id = @e))
            """, ("e", employeeId), ("p", position), ("from", from), ("to", (object?)to ?? DBNull.Value));

    /// <summary>Moves the person to <paramref name="toOrg"/> from <paramref name="effective"/>: the open organisation row ends
    /// (end-exclusive) and a new open row starts; <c>users.primary_org_id</c> follows (every move here is before the clock).</summary>
    private async Task MoveOrganisationAsync(string employeeId, string toOrg, DateOnly effective)
    {
        await ExecAsync(
            "UPDATE user_organisations SET effective_to = @d WHERE user_id = @u AND effective_to IS NULL",
            ("u", employeeId), ("d", effective));
        await ExecAsync(
            """
            INSERT INTO user_organisations (assignment_id, user_id, org_id, effective_from, effective_to, version)
            VALUES (gen_random_uuid(), @u, @o, @d, NULL, 1)
            """, ("u", employeeId), ("o", toOrg), ("d", effective));
        await ExecAsync("UPDATE users SET primary_org_id = @o WHERE user_id = @u", ("u", employeeId), ("o", toOrg));
    }

    /// <summary>The local-profile PUT with <c>maxOvertimeHoursPerPeriod</c> only (S150 TASK-15041, RQ-j: was the retired flex cap): the first create (<c>If-None-Match: *</c>), or <c>If-Match "n"</c> when <paramref name="ifMatchVersion"/> is given.</summary>
    private static async Task<HttpResponseMessage> PutLocalProfileAsync(
        HttpClient admin, string orgId, string agreementCode, string okVersion, string effectiveFrom, long? ifMatchVersion = null,
        decimal? weeklyNormHours = null)
    {
        // S150 REF:148: a fact that must move a booking's use also sets the weekly norm.
        var norm = weeklyNormHours is { } w ? $",\"weeklyNormHours\":{w.ToString(System.Globalization.CultureInfo.InvariantCulture)}" : string.Empty;
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/config/{orgId}/profile/{agreementCode}/{okVersion}")
        {
            Content = new StringContent(
                $$"""{"effectiveFrom":"{{effectiveFrom}}","maxOvertimeHoursPerPeriod":30.0{{norm}}}""", Encoding.UTF8, "application/json"),
        };
        if (ifMatchVersion is { } version)
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        else
            request.Headers.TryAddWithoutValidation("If-None-Match", "*");
        return await admin.SendAsync(request);
    }
}
