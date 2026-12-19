using System.Net;
using System.Net.Http.Json;
using Xunit;
using static StatsTid.Tests.Regression.Organisation.TransferWriteTests;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S150 TASK-15004-T (AC-0.8; r3.1 REF:151, REF:298; Block C; owner Q3 = A) - ONE FACT PER RE-DERIVING WRITER: each
/// re-derives the quota use of the bookings it changes, in its own transaction, with the right
/// <c>EntitlementBalanceRevalued</c> trigger kind, under the lock order pay-inputs then employee.
///
/// <para><b>Plain language.</b> A vacation of 3.7 h is worth 3.7 / 7.40 = 0.5000 of a day while the agreement says 37 h a
/// week. Every screen that can change what a day is worth - the user edit (a transfer, a new agreement code), the
/// agreement-code screen, the employee profile, a published agreement version, an institution's local profile, the four
/// position-override writes, and HR's settlement reversal - must recount the bookings it affects in the same save, and
/// must lock in one fixed order so nothing waits in a circle. Each fact books 3.7 h on Wednesday 10 June 2026, lets the
/// writer move the day to 7.00 h (a 35 h week) from Monday 1 June 2026 (clock: the same day), and checks: the stored row
/// is 3.7 / 7.00 = <b>0.5286</b>; <c>used</c> follows (0.5286); exactly one new <c>EntitlementBalanceRevalued</c> carries
/// that replacement, a <c>usedDelta</c> of 0.5286 - 0.5000 = <b>0.0286</b> and the writer's trigger kind; and the lock
/// order from <c>pg_locks</c> (see <see cref="QuotaUseWriterTestBase.SendUnderLockOrderAsync"/>). The deactivation of an
/// override goes the other way (0.5286 back to 0.5000, a delta of -0.0286).</para>
///
/// <para><b>Kind F</b> on <c>43228bf7</c>, where none of these writers re-derives (the row stays 0.5000, there is no
/// new event) and where user creation and the reversal's shared take are missing; the lock-order half is kind N for the
/// writers TASK-15004 gave the employee lock. Mutation <b>M-13</b> (the publish skips the re-derivation, its lock take
/// untouched) turns <see cref="AgreementConfigPublish_Rederives"/> red and no other fact in this class.</para>
///
/// <para>Docker-gated: <b>CI-pending</b>. One container per fact (<see cref="QuotaUseWriterTestBase"/>).</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class QuotaUseWriterCensusTests : QuotaUseWriterTestBase
{
    private const string From = "2026-06-01";

    /// <summary>
    /// <b>F.</b> The user edit carrying an organisation: the employee (AC, STY01) moves to STY02 from 1 June; STY02's local
    /// profile for (AC, OK26) sets 35 h a week (seeded by SQL, in force since 5 January 2026), so the booking becomes
    /// 3.7 / 7.00 = 0.5286. Trigger <c>ORGANISATION_TRANSFER</c>. <b>Red conditions:</b> the pre-S150 edit never re-derives
    /// (the row stays 0.5000, no new event); a transaction that took the employee lock before the pay-inputs lock fails the
    /// order assertions.
    /// </summary>
    [Fact]
    public async Task UserEdit_OrganisationTransfer_Rederives()
    {
        var emp = await SeedBookedAsync();
        await SeedLocalProfileAsync("STY02", "AC", 35m);
        var before = await RevaluedCountAsync(emp);

        using var rsp = await SendUnderLockOrderAsync(emp,
            () => PutUserAsync(Admin(), Fx.ConnectionString, emp, new { primaryOrgId = "STY02", effectiveFrom = From }),
            "the user edit carrying an organisation");

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the user edit");
        await AssertRederivedAsync(emp, 0.5286m, 0.0286m, "ORGANISATION_TRANSFER", before);
    }

    /// <summary>
    /// <b>F.</b> The user edit carrying an agreement code: AC to HK from 1 June; HK's central OK26 version of 35 h applies
    /// from that day (an archived version inserted by SQL), so the booking becomes 0.5286. Trigger
    /// <c>AGREEMENT_CODE_CHANGE</c>. <b>Red conditions:</b> as above.
    /// </summary>
    [Fact]
    public async Task UserEdit_AgreementCode_Rederives()
    {
        var emp = await SeedBookedAsync();
        await InsertWeeklyNormFromAsync("HK", 35m, June1);
        var before = await RevaluedCountAsync(emp);

        using var rsp = await SendUnderLockOrderAsync(emp,
            () => PutUserAsync(Admin(), Fx.ConnectionString, emp, new { agreementCode = "HK", effectiveFrom = From }),
            "the user edit carrying an agreement code");

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the user edit");
        await AssertRederivedAsync(emp, 0.5286m, 0.0286m, "AGREEMENT_CODE_CHANGE", before);
    }

    /// <summary>
    /// <b>F.</b> A user edit changing BOTH the organisation (to STY02) and the agreement code (to HK) from 1 June runs two
    /// re-derivations (the code's, then the transfer's); each is given both changes in hand (REF:151; deviation 9 of the
    /// task), so the booking moves ONCE, to the final state's value: HK at STY02, whose local profile sets <b>36 h</b>
    /// (a 7.20 h day), so 3.7 / 7.20 = <b>0.5139</b>. HK's central version is a DIFFERENT norm, 35 h from 1 June (7.00 h,
    /// 3.7 / 7.00 = 0.5286), so a pass that dropped the organisation substitution would land on 0.5286 and fail (R-5a-55;
    /// mutation 15004-T/L-4). Spec: no booking's use is counted twice. The fact pins: the replacement 0.5139 appears in exactly
    /// ONE event across the edit's events (with one shared <c>effectiveFrom</c> the second pass finds nothing left to move, so
    /// it writes no event); the events' <c>usedDelta</c>s sum to the total move 0.5139 - 0.5000 = <b>0.0139</b>; <c>used</c>
    /// ends 0.5139. <b>Red conditions:</b> L-4 (0.5286, delta 0.0286); a second pass that re-derived under the committed
    /// (old) record would undo or repeat the move.
    /// </summary>
    [Fact]
    public async Task UserEdit_OrganisationAndAgreementCode_EachBookingMovesOnce_DeltasSumToTheTotalMove()
    {
        var emp = await SeedBookedAsync();
        await SeedLocalProfileAsync("STY02", "HK", 36m);
        await InsertWeeklyNormFromAsync("HK", 35m, June1);
        var before = await RevaluedCountAsync(emp);

        using var rsp = await PutUserAsync(Admin(), Fx.ConnectionString, emp,
            new { primaryOrgId = "STY02", agreementCode = "HK", effectiveFrom = From });

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the user edit carrying both");
        var events = (await RevaluedAsync(emp, Vac, Year)).Skip(before).ToList();
        var rowId = (await CurrentVacationAsync(emp)).EventId;
        var usedAfter = await UsedAsync(emp, Vac);
        Assert.Multiple(
            () => Assert.Equal(0.5139m, events.SelectMany(e => e.Payload.GetProperty("replacements").EnumerateArray())
                .Where(r => r.GetProperty("absenceEventId").GetGuid() == rowId)
                .Select(r => r.GetProperty("newFeriedage").GetDecimal()).Single()),
            () => Assert.Equal(0.0139m, events.Sum(e => e.Payload.GetProperty("usedDelta").GetDecimal())),
            () => Assert.Equal(0.5139m, usedAfter));
    }

    /// <summary>
    /// <b>F</b> (R-5a-55, the scheduled-change fixture). The code write ENDS where a scheduled code change begins, so its
    /// agreement reach is shorter than the transfer's open-ended one and the SECOND re-derivation has something of its own to
    /// do. The employee (AC, STY01) books 3.7 h on Wednesday 10 June (booking A) and on Wednesday 8 July 2026 (booking B),
    /// both 0.5000 at 7.40 h; then HR's scheduled change is set by SQL: AC until Wednesday 1 July, PROSA from then. One edit
    /// changes the code to HK and the organisation to STY02, both from 1 June. STY02's local profiles set 36 h for HK and for
    /// PROSA; HK's central version is 35 h. First pass (the code, reach [1 June, 1 July), both changes in hand): A becomes
    /// HK at STY02 = 3.7 / 7.20 = <b>0.5139</b>; B is outside the reach. Second pass (the transfer, from 1 June, open-ended):
    /// A derives 0.5139 again, as recorded (no move); B, under PROSA at STY02 = 3.7 / 7.20 = <b>0.5139</b>, moves.
    /// An open year's event lists EVERY row of a changed (type, year) group with its absolute value
    /// (<c>QuotaUseDeriver.ApplyOpenYearAsync</c>, remark at QuotaUseDeriver.cs:521-522), so the second event lists A at its
    /// already-moved 0.5139 as well as B; its <c>usedDelta</c> is the sum of (new - recorded), so A adds nothing.
    /// Asserted: two new events in order; the first <c>AGREEMENT_CODE_CHANGE</c> lists A only, <c>usedDelta</c>
    /// 0.5139 - 0.5000 = <b>0.0139</b>; the second <c>ORGANISATION_TRANSFER</c> lists A and B, both 0.5139 (sorted: the row
    /// order is no contract), <c>usedDelta</c> <b>0.0139</b> (B's move only); the stored rows A and B are each 0.5139 and
    /// <c>used</c> ends 0.5 + 0.5 + 0.0139 + 0.0139 = <b>1.0278</b>, so each booking moved once. <b>Red conditions:</b> a
    /// second pass that did not run (one event; B stays 0.5000; <c>used</c> 1.0139); a second pass that moved A again, or
    /// re-derived A against the committed old record (event 1's <c>usedDelta</c> or <c>used</c> differs); 15004-T/L-4 (the
    /// organisation not in hand): pass 1 derives A as HK at STY01 = 3.7 / 7.00 = 0.5286 (event 0 lists 0.5286, delta 0.0286),
    /// and pass 2 finds A (HK, 0.5286) and B (PROSA at STY01, 37 h, 0.5000) unchanged and writes no event, so the
    /// event count (1, not 2) is the first assertion to fail.
    /// </summary>
    [Fact]
    public async Task UserEdit_OrganisationAndAgreementCode_ScheduledChange_SecondPassMovesOnlyWhatTheFirstDidNotMove()
    {
        var emp = await SeedBookedAsync();
        var jul8 = new DateOnly(2026, 7, 8);
        await SaveOkAsync(emp, Save(absences: new[] { (jul8, Vac, 3.7m) }, year: 2026, month: 7), "booking B, Wednesday 8 July",
            EmployeeClient(emp, "AC"));
        await SeedLocalProfileAsync("STY02", "HK", 36m);
        await SeedLocalProfileAsync("STY02", "PROSA", 36m);
        await InsertWeeklyNormFromAsync("HK", 35m, June1);
        await ExecAsync("UPDATE user_agreement_codes SET effective_to = DATE '2026-07-01' WHERE user_id = @e AND effective_to IS NULL", ("e", emp));
        await ExecAsync(
            "INSERT INTO user_agreement_codes (assignment_id, user_id, agreement_code, effective_from, effective_to) VALUES (gen_random_uuid(), @e, 'PROSA', DATE '2026-07-01', NULL)",
            ("e", emp));
        var rowsBefore = await AbsencesAsync(emp);
        var idA = rowsBefore.Single(r => r.Date == Wed10 && r.SupersededBy is null).EventId;
        var idB = rowsBefore.Single(r => r.Date == jul8 && r.SupersededBy is null).EventId;
        var before = await RevaluedCountAsync(emp);

        using var rsp = await PutUserAsync(Admin(), Fx.ConnectionString, emp,
            new { primaryOrgId = "STY02", agreementCode = "HK", effectiveFrom = From });

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the user edit carrying both, with a scheduled change");
        var events = (await RevaluedAsync(emp, Vac, Year)).Skip(before).ToList();
        var usedAfter = await UsedAsync(emp, Vac);
        var rowsAfter = await AbsencesAsync(emp);
        Assert.Equal(2, events.Count);
        static List<(Guid Id, decimal Use)> Replacements(OutboxRow e) => e.Payload.GetProperty("replacements").EnumerateArray()
            .Select(r => (r.GetProperty("absenceEventId").GetGuid(), r.GetProperty("newFeriedage").GetDecimal()))
            .OrderBy(r => r.Item1).ToList();
        Assert.Multiple(
            () => Assert.Equal("AGREEMENT_CODE_CHANGE", events[0].Payload.GetProperty("triggerKind").GetString()),
            () => Assert.Equal(new[] { (idA, 0.5139m) }, Replacements(events[0]).ToArray()),
            () => Assert.Equal(0.0139m, events[0].Payload.GetProperty("usedDelta").GetDecimal()),
            () => Assert.Equal("ORGANISATION_TRANSFER", events[1].Payload.GetProperty("triggerKind").GetString()),
            // The whole group, order-insensitive: A unchanged at the value event 0 set, B moved.
            () => Assert.Equal(new[] { (idA, 0.5139m), (idB, 0.5139m) }.OrderBy(r => r.Item1).ToArray(), Replacements(events[1]).ToArray()),
            // 0.0139 is B's move alone: had A been moved a second time the delta would be larger.
            () => Assert.Equal(0.0139m, events[1].Payload.GetProperty("usedDelta").GetDecimal()),
            () => Assert.Equal(0.5139m, rowsAfter.Single(r => r.EventId == idA).Feriedage),
            () => Assert.Equal(0.5139m, rowsAfter.Single(r => r.EventId == idB).Feriedage),
            () => Assert.Equal(1.0278m, usedAfter));
    }

    /// <summary>
    /// <b>F.</b> <c>PUT /api/admin/users/{id}/agreement-code</c>: AC to HK from 1 June under HK's 35 h version: 0.5286,
    /// trigger <c>AGREEMENT_CODE_CHANGE</c>, lock order as above. <b>Red conditions:</b> as above.
    /// </summary>
    [Fact]
    public async Task AgreementCodeRoute_Rederives()
    {
        var emp = await SeedBookedAsync();
        await InsertWeeklyNormFromAsync("HK", 35m, June1);
        var before = await RevaluedCountAsync(emp);

        using var rsp = await SendUnderLockOrderAsync(emp,
            async () => await SendIfMatchAsync(Admin(), HttpMethod.Put, $"/api/admin/users/{emp}/agreement-code",
                new { agreementCode = "HK", effectiveFrom = From }, await UserVersionAsync(emp)),
            "the dedicated agreement-code route");

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the agreement-code route");
        await AssertRederivedAsync(emp, 0.5286m, 0.0286m, "AGREEMENT_CODE_CHANGE", before);
    }

    /// <summary>
    /// <b>F</b> (R-5a-16, TASK-15003's Step 5a; the evidence fact for the agreement passed in hand). An employee (AC) holds
    /// a 3.7 h vacation row on 10 June 2026 stored at a stale 0.4000 and NO balance row for the year 2025. HK's OK24
    /// vacation quota is set to 27 (the seeded AC quota is 25). The agreement-code route changes AC to HK dated Monday
    /// 4 August 2025, BEFORE the year starts (1 September 2025): the re-derivation moves the row to 3.7 / 7.40 = 0.5000 and
    /// creates the year's balance row, whose <c>total_quota</c> is read from the config in force at the year start under the
    /// agreement dated THERE, which is the new code's (the write's own uncommitted row, passed in hand): <b>27</b>, never the
    /// committed code's 25. <b>Red conditions:</b> a re-derivation that reads the agreement at the year start from committed
    /// history (the old code, AC) seeds 25.
    /// </summary>
    [Fact]
    public async Task AgreementCodeRoute_DatedBeforeTheYearStart_NewBalanceRowSeededFromTheNewAgreementsQuota()
    {
        var emp = await SeedEmployeeAsync("AC", employmentStart: new DateOnly(2024, 1, 1));
        await ExecAsync(
            "UPDATE entitlement_configs SET annual_quota = 27 WHERE entitlement_type = 'VACATION' AND agreement_code = 'HK' AND ok_version = 'OK24'");
        await ExecAsync(
            """
            INSERT INTO absences_projection (event_id, employee_id, date, absence_type, hours, feriedage,
                                             agreement_code, ok_version, occurred_at, outbox_id)
            VALUES (gen_random_uuid(), @e, DATE '2026-06-10', 'VACATION', 3.7, 0.4000, 'AC', 'OK26', NOW(), 0)
            """, ("e", emp));
        Assert.Equal(0L, await ScalarLongAsync(
            "SELECT COUNT(*) FROM entitlement_balances WHERE employee_id = @e AND entitlement_type = 'VACATION'", ("e", emp))); // premise

        using var rsp = await SendIfMatchAsync(Admin(), HttpMethod.Put, $"/api/admin/users/{emp}/agreement-code",
            new { agreementCode = "HK", effectiveFrom = "2025-08-04" }, await UserVersionAsync(emp));

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the backdated agreement-code route");
        Assert.Equal(0.5000m, (await CurrentVacationAsync(emp)).Feriedage); // the row was re-derived
        Assert.Equal(27m, (await BalanceAsync(emp, Vac, Year)).Total);
    }

    /// <summary>
    /// <b>F.</b> <c>PUT /api/admin/employee-profiles/{id}</c>, the fraction 1.0 to 0.8 from 1 June: the day becomes
    /// 7.40 x 0.8 = 5.92 h and the booking 3.7 / 5.92 = <b>0.6250</b> (a rise of 0.1250). Trigger <c>PROFILE_CHANGE</c>.
    /// <b>Red conditions:</b> a profile PUT that does not re-derive leaves 0.5000 (TASK-15003's writer; kept in the census
    /// for the lock order).
    /// </summary>
    [Fact]
    public async Task EmployeeProfilePut_Rederives()
    {
        var emp = await SeedBookedAsync();
        var before = await RevaluedCountAsync(emp);

        using var rsp = await SendUnderLockOrderAsync(emp,
            async () => await SendIfMatchAsync(Admin(), HttpMethod.Put, $"/api/admin/employee-profiles/{emp}",
                new { effectiveFrom = From, partTimeFraction = 0.8m, position = (string?)null, employmentCategory = (string?)null },
                await UserVersionAsync(emp)),
            "the employee-profile PUT");

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the profile PUT");
        await AssertRederivedAsync(emp, 0.6250m, 0.1250m, "PROFILE_CHANGE", before);
    }

    /// <summary>
    /// <b>F; mutation M-13's frozen red.</b> A draft of (AC, OK26) at 35 h published from 1 June: every employee on AC
    /// is covered, the booking becomes 0.5286, trigger <c>CONFIG_PUBLISHED</c>, and the covered employee's lock is taken
    /// after the pay-inputs lock. <b>Red conditions:</b> M-13 (the publish skips the re-derivation, the lock take kept)
    /// leaves 0.5000 and no event, failing <c>AssertRederivedAsync</c> and nothing before it; the lock-order half holds.
    /// </summary>
    [Fact]
    public async Task AgreementConfigPublish_Rederives()
    {
        var emp = await SeedBookedAsync();
        var admin = Admin();
        var (draftId, draftVersion) = await CreateDraftAsync(admin, "AC", 35m);
        var before = await RevaluedCountAsync(emp);

        using var rsp = await SendUnderLockOrderAsync(emp, () => PublishAsync(admin, draftId, draftVersion, From), "the agreement-config publish");

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the publish");
        await AssertRederivedAsync(emp, 0.5286m, 0.0286m, "CONFIG_PUBLISHED", before);
    }

    /// <summary>
    /// <b>F.</b> STY01's local profile for (AC, OK26), 35 h a week from 1 June, written through the route: every AC employee
    /// of STY01 is covered, the booking becomes 0.5286, trigger <c>CONFIG_PUBLISHED</c>. <b>Red conditions:</b> as above.
    /// </summary>
    [Fact]
    public async Task LocalProfileWrite_Rederives()
    {
        var emp = await SeedBookedAsync();
        var admin = Admin();
        var before = await RevaluedCountAsync(emp);

        using var rsp = await SendUnderLockOrderAsync(emp,
            () => PutLocalProfileAsync(admin, "STY01", "AC", From, 35m, ifMatchVersion: null), "the local-profile write");

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the local-profile write");
        await AssertRederivedAsync(emp, 0.5286m, 0.0286m, "CONFIG_PUBLISHED", before);
    }

    /// <summary>
    /// <b>F.</b> The override CREATE: an (AC, OK26, SPECIALIST) override of 35 h a week from 1 June; the employee holds
    /// SPECIALIST, so the booking becomes 0.5286. Trigger <c>CONFIG_PUBLISHED</c>. <b>Red conditions:</b> as above.
    /// </summary>
    [Fact]
    public async Task PositionOverrideCreate_Rederives()
    {
        var emp = await SeedBookedAsync(position: "SPECIALIST");
        var admin = Admin();
        var before = await RevaluedCountAsync(emp);

        using var rsp = await SendUnderLockOrderAsync(emp,
            () => admin.PostAsJsonAsync("/api/admin/position-overrides", OverrideBody("SPECIALIST", 35m, From)),
            "the position-override create");

        await AssertStatusAsync(rsp, HttpStatusCode.Created, "the override create");
        await AssertRederivedAsync(emp, 0.5286m, 0.0286m, "CONFIG_PUBLISHED", before);
    }

    /// <summary>
    /// <b>F.</b> The override PUT: the fact's own (AC, OK26, RESEARCHER) override (no weekly norm; created in the set-up, S150
    /// TASK-15072-T) is edited to 35 h from 1 June; the employee holds RESEARCHER: 0.5286. Trigger <c>CONFIG_PUBLISHED</c>.
    /// </summary>
    [Fact]
    public async Task PositionOverrideUpdate_Rederives()
    {
        var admin = Admin();
        var (id, version) = await CreateOwnResearcherOverrideAsync(admin);
        var emp = await SeedBookedAsync(position: "RESEARCHER");
        var before = await RevaluedCountAsync(emp);

        using var rsp = await SendUnderLockOrderAsync(emp,
            () => EditOverrideAsync(admin, id, version, OverrideBody("RESEARCHER", 35m, From)), "the position-override PUT");

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the override PUT");
        await AssertRederivedAsync(emp, 0.5286m, 0.0286m, "CONFIG_PUBLISHED", before);
    }

    /// <summary>
    /// <b>F.</b> The override DEACTIVATE, the other direction: the fact's own RESEARCHER override (S150 TASK-15072-T: created in the set-up) is set to 35 h from Monday
    /// 4 May 2026 (set-up, before any booking), the employee books 3.7 h on 10 June under it (0.5286), and the override is
    /// then deactivated from 1 June: the day goes back to 7.40 h, the booking to 0.5000, a <c>usedDelta</c> of
    /// <b>-0.0286</b>. Trigger <c>CONFIG_PUBLISHED</c>.
    /// </summary>
    [Fact]
    public async Task PositionOverrideDeactivate_Rederives()
    {
        var admin = Admin();
        var (id, version) = await CreateOwnResearcherOverrideAsync(admin);
        using (var set = await EditOverrideAsync(admin, id, version, OverrideBody("RESEARCHER", 35m, "2026-05-04")))
            await AssertStatusAsync(set, HttpStatusCode.OK, "set-up: the 35 h override");
        var emp = await SeedEmployeeAsync("AC", employmentStart: new DateOnly(2024, 1, 1));
        await ExecAsync("UPDATE employee_profiles SET position = 'RESEARCHER' WHERE employee_id = @e AND effective_to IS NULL", ("e", emp));
        await SaveOkAsync(emp, Save(absences: new[] { (Wed10, Vac, 3.7m) }), "VACATION 3.7 h under the 35 h override", EmployeeClient(emp, "AC"));
        Assert.Equal(0.5286m, (await CurrentVacationAsync(emp)).Feriedage); // premise: 3.7 / 7.00
        var before = await RevaluedCountAsync(emp);
        var current = await OverrideVersionAsync(id);

        using var rsp = await SendUnderLockOrderAsync(emp,
            () => TransitionOverrideAsync(admin, id, current, "deactivate", From), "the position-override deactivate");

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the override deactivate");
        await AssertRederivedAsync(emp, 0.5000m, -0.0286m, "CONFIG_PUBLISHED", before);
    }

    /// <summary>
    /// <b>F.</b> The override ACTIVATE: the fact's own RESEARCHER override (S150 TASK-15072-T: created in the set-up) is set to 35 h from 4 May and deactivated from Monday
    /// 11 May (set-up), the employee books 3.7 h on 10 June (0.5000, inactive), and the override is activated from 1 June:
    /// 0.5286. Trigger <c>CONFIG_PUBLISHED</c>.
    /// </summary>
    [Fact]
    public async Task PositionOverrideActivate_Rederives()
    {
        var admin = Admin();
        var (id, version) = await CreateOwnResearcherOverrideAsync(admin);
        using (var set = await EditOverrideAsync(admin, id, version, OverrideBody("RESEARCHER", 35m, "2026-05-04")))
            await AssertStatusAsync(set, HttpStatusCode.OK, "set-up: the 35 h override");
        var afterEdit = await OverrideVersionAsync(id);
        using (var off = await TransitionOverrideAsync(admin, id, afterEdit, "deactivate", "2026-05-11"))
            await AssertStatusAsync(off, HttpStatusCode.OK, "set-up: the deactivation");
        var emp = await SeedBookedAsync(position: "RESEARCHER");
        var before = await RevaluedCountAsync(emp);
        var inactive = await OverrideVersionAsync(id);

        using var rsp = await SendUnderLockOrderAsync(emp,
            () => TransitionOverrideAsync(admin, id, inactive, "activate", From), "the position-override activate");

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the override activate");
        await AssertRederivedAsync(emp, 0.5286m, 0.0286m, "CONFIG_PUBLISHED", before);
    }

    /// <summary>
    /// <b>F (S150 R-D68, TASK-15051-T; the customs writer joins the census).</b> The customs CREATE: a whole-day paid day off given to all on
    /// Wednesday 10 June 2026 (every agreement, STY01), where the employee has the 3.7 h vacation row, 0.5000. The day is now paid as the day off
    /// first (RQ-f), so the booking has nothing left to take: the stored row re-derives to <b>0</b>, <c>used</c> falls from 0.5000 to 0 (a
    /// <c>usedDelta</c> of <b>-0.5000</b>), through exactly one <c>EntitlementBalanceRevalued</c> with trigger <c>CUSTOMARY_DAY_CHANGE</c>; and the lock
    /// order, from <c>pg_locks</c>, is the pay-inputs lock first holding nothing, then the employee's lock while holding the pay-inputs lock (the
    /// organisation row and the custom's row come after, under the employee locks: <see cref="CustomaryDayEmployeeLockRaceTests"/>). Statuses: 201.
    /// <para><b>Red conditions (F).</b> On the base before TASK-15051 the customs writer takes the pay-inputs lock but never the employee's, so the second
    /// phase of <c>SendUnderLockOrderAsync</c> never sees it waiting (a timeout) and nothing re-derives (the row stays 0.5000, no event). Mutation
    /// <c>15051-T/L-1</c> (the re-derivation skipped, the lock kept) leaves the order half green and fails <c>AssertRederivedAsync</c>.</para>
    /// </summary>
    [Fact]
    public async Task CustomaryDayCreate_Rederives()
    {
        var emp = await SeedBookedAsync();
        var admin = Admin();
        var before = await RevaluedCountAsync(emp);

        using var rsp = await SendUnderLockOrderAsync(emp,
            () => admin.PostAsJsonAsync("/api/config/STY01/customary-days", new
            {
                singleDate = "2026-06-10", kind = "PAID_DAY_OFF", part = "WHOLE_DAY", paidMode = "GIVEN_TO_ALL", validFrom = "2026-01-01",
            }),
            "the customs create");

        await AssertStatusAsync(rsp, HttpStatusCode.Created, "the customs create");
        await AssertRederivedAsync(emp, 0m, -0.5000m, "CUSTOMARY_DAY_CHANGE", before);
    }

    /// <summary>
    /// <b>N; mutation M-11/M-40's neighbour (the reversal's step, every mode).</b> HK, YEAR_END-settled year 2025 with a
    /// booking saved into it (frozen <c>used</c> 1.0, rows 2.0, pending 1.0; <see cref="QuotaUseWriterTestBase.SeedSettledWithPendingAsync"/>).
    /// A bare reversal waits for the pay-inputs lock SHARED first, then the employee's lock (the order from <c>pg_locks</c>),
    /// answers 200, and re-derives: <c>used</c> = 2.0 and one <c>EntitlementBalanceRevalued</c> with trigger
    /// <c>SETTLEMENT_REVERSAL</c> (R-D2). The full figures are pinned in <see cref="SettlementReversalRederivationTests"/>.
    /// <b>Red conditions:</b> a reversal that does not re-derive leaves <c>used</c> 1.0; one that took the employee lock first
    /// fails the order assertions.
    /// </summary>
    [Fact]
    public async Task SettlementReversal_Rederives()
    {
        var emp = await SeedSettledWithPendingAsync();
        var hr = HrA();
        var before = await RevaluedCountAsync(emp);

        using var rsp = await SendUnderLockOrderAsync(emp, () => ReverseAsync(hr, emp, "BARE"), "the bare settlement reversal");

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the reversal");
        Assert.Equal(2.0m, await UsedAsync(emp, Vac));
        var events = await RevaluedAsync(emp, Vac, Year);
        Assert.Equal(before + 1, events.Count);
        Assert.Equal("SETTLEMENT_REVERSAL", events[^1].Payload.GetProperty("triggerKind").GetString());
    }
}
