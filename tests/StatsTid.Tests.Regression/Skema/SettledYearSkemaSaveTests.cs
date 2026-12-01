using System.Net;
using System.Text.Json;
using StatsTid.Infrastructure;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S150 TASK-15003-T (AC-0.7, AC-0.12 (3) and (4); r3.1 REF:152-159, REF:279; owner Q3 = A, R2, R15, R20; M-9, M-10,
/// M-37, M-45) — a Skema save into a holiday year that is already settled.
///
/// <para><b>Plain language.</b> When a holiday year has been settled (its balance frozen, its leftovers paid out or
/// carried over), a Skema save can still reach it: the only date gate is the month lock, and March 2026 is unsent. The
/// rules the owner ruled (Q3 = A): the save is never refused because of the settlement; the new booking is stored with
/// its own true days; the year's counted total (<c>used</c>) stays frozen; the difference since the freeze is a separate
/// "pending" figure (stored days of all current bookings minus the frozen total); the overbooking check reads frozen
/// plus pending, so a booking beyond what is left is refused exactly as in an open year; clearing a booking lowers
/// pending again; and every change is reported to HR on the settled-year worklist row, with the stored and the would-be
/// figure. In an open year each such change would also post an "adjusted" balance event; in a settled year the single
/// <c>EntitlementBalanceRevalued</c> (counted total unchanged, the difference as "withheld") replaces it.</para>
///
/// <para><b>Dates and fixture</b> (each checked). Tuesday 10, Wednesday 11 and Thursday 12 March 2026 (1 March 2026 is
/// a Sunday), the entitlement year 2025 (1 Sept 2025 to 31 Aug 2026) of an HK employee employed since 2024, settled
/// <c>YEAR_END</c>, March unsent (no approval period). The year's quota is 25 days. The frozen balance is set by SQL
/// together with one filler booking row dated Monday 2 March 2026 that carries exactly the frozen days, so that the
/// identity "frozen total + pending = stored days of the current rows" holds from the start; a day is 7.4 h and 1.0 day
/// at full time. Expected values are worked from r3.1, never from a run. Docker-gated: <b>CI-pending</b>.</para>
///
/// <para>Mutations (CI-M0, run by the Orchestrator): M-9, M-10, M-37, M-45; each fact's red conditions are on the fact.</para>
/// </summary>
[Trait("Category", "Docker")]
[Collection("QuotaUse")]
public sealed class SettledYearSkemaSaveTests : QuotaUseTestBase
{
    private static readonly DateOnly Tue10Mar = new(2026, 3, 10);
    private static readonly DateOnly Wed11Mar = new(2026, 3, 11);

    private const string Vac = "VACATION";
    private const int Year = 2025;

    public SettledYearSkemaSaveTests(QuotaUseFixture fx) : base(fx) { }

    /// <summary>
    /// An HK employee whose (VACATION, 2025) is settled YEAR_END with <paramref name="frozenUsed"/> days counted; the
    /// year's quota is 25. With <paramref name="withBalance"/> false there is no balance row and no booking (a year
    /// settled before anything was booked); otherwise the balance row is frozen at <paramref name="frozenUsed"/> and one
    /// filler row dated Monday 2 March 2026 carries those days.
    /// </summary>
    private async Task<string> SeedSettledAsync(decimal frozenUsed, bool withBalance = true)
    {
        var emp = await SeedEmployeeAsync("HK", employmentStart: new DateOnly(2024, 1, 1));
        if (withBalance)
        {
            await ExecAsync(
                """
                INSERT INTO entitlement_balances (balance_id, employee_id, entitlement_type, entitlement_year, total_quota, used)
                VALUES (gen_random_uuid(), @e, 'VACATION', 2025, 25, @u)
                """, ("e", emp), ("u", frozenUsed));
            await ExecAsync(
                """
                INSERT INTO absences_projection (event_id, employee_id, date, absence_type, hours, feriedage,
                                                 agreement_code, ok_version, occurred_at, outbox_id)
                VALUES (gen_random_uuid(), @e, DATE '2026-03-02', 'VACATION', 7.4, @u, 'HK', 'OK24', NOW(), 0)
                """, ("e", emp), ("u", frozenUsed));
        }
        await ExecAsync(
            """
            INSERT INTO vacation_settlements (employee_id, entitlement_type, entitlement_year, sequence,
                                              settlement_state, trigger, snapshot)
            VALUES (@e, 'VACATION', 2025, 1, 'SETTLED', 'YEAR_END',
                    jsonb_build_object('settlementBoundaryDate', '2026-08-31'))
            """, ("e", emp));
        return emp;
    }

    private HttpClient Client(string emp) => EmployeeClient(emp, "HK");

    private Task<HttpResponseMessage> PostAsync(string emp, params (DateOnly Date, decimal Hours)[] vacation) =>
        PostSaveAsync(Client(emp), emp, Save(
            absences: vacation.Select(v => (v.Date, "VACATION", v.Hours)).ToArray(), year: 2026, month: 3));

    private Task<HttpResponseMessage> ClearAsync(string emp, params DateOnly[] dates) =>
        PostSaveAsync(Client(emp), emp, Save(
            clearAbsences: dates.Select(d => (d, "VACATION")).ToArray(), year: 2026, month: 3));

    private async Task<(decimal Feriedage, decimal Hours)> RowOnAsync(string emp, DateOnly date)
    {
        var row = (await AbsencesAsync(emp)).Single(r => r.Date == date && r.Type == Vac && r.SupersededBy is null);
        return (row.Feriedage!.Value, row.Hours);
    }

    /// <summary>
    /// AC-0.7 (a) (kind F). 1.5 days left (frozen <c>used</c> 23.5 of 25). A 7.4 h vacation on Tuesday 10 March is within N: the save
    /// is a 200; the row stores its own days, 1.0; <c>used</c> is untouched, 23.5; pending is set to Σ rows - used =
    /// 24.5 - 23.5 = 1.0; and the change is reported on the (VACATION, 2025) SETTLED_YEAR worklist row with the trigger
    /// <c>SKEMA_SAVE</c>, the stored use 23.5 (frozen <c>used</c>) and the would-be use 24.5 (stored + pending). Red
    /// conditions: pre-S150 the save skips the settled year (no pending column; the 1.0 is added to <c>used</c> as in an
    /// open year, 24.5).
    /// </summary>
    [Fact]
    public async Task WithinRemaining_Succeeds_RowStoresOwnDays_UsedUntouched_PendingSet_ReportedWithStoredAndWouldBe()
    {
        var emp = await SeedSettledAsync(23.5m);

        await AssertStatusAsync(await PostAsync(emp, (Tue10Mar, 7.4m)), HttpStatusCode.OK, "a booking within what is left");

        Assert.Equal((1.0m, 7.4m), await RowOnAsync(emp, Tue10Mar));
        var balance = await BalanceAsync(emp, Vac, Year);
        Assert.Multiple(
            () => Assert.Equal(23.5m, balance.Used),
            () => Assert.Equal(1.0m, balance.Pending));
        var worklist = await ScalarAsync(
            "SELECT triggers::text FROM hr_backdate_worklist WHERE employee_id = @e AND kind = 'SETTLED_YEAR' AND entitlement_type = 'VACATION' AND entitlement_year = 2025",
            ("e", emp));
        Assert.NotNull(worklist);
        var triggers = JsonDocument.Parse((string)worklist!).RootElement.EnumerateArray().ToList();
        var trigger = Assert.Single(triggers);
        Assert.Multiple(
            () => Assert.Equal("SKEMA_SAVE", trigger.GetProperty("kind").GetString()),
            () => Assert.Equal(23.5m, trigger.GetProperty("storedUse").GetDecimal()),
            () => Assert.Equal(24.5m, trigger.GetProperty("wouldBeUse").GetDecimal()));
    }

    /// <summary>
    /// AC-0.7 (b), <c>SecondSaveBeyondRemaining_RefusedWithOrdinaryQuotaError</c> (kind N; mutation M-9: in a settled
    /// year the gate reads frozen <c>used</c> without pending). It asserts <b>only</b> the refusal. 1.5 days left; a 1.0 day
    /// booking is within N (setup, asserted 200); a second 1.0 day booking on Wednesday 11 March is beyond the 0.5 left
    /// (23.5 frozen + 1.0 pending + 1.0 = 25.5 over 25): refused 422 with the ordinary quota error, as in an open year.
    /// Red conditions: M-9 (the gate sees the frozen 23.5 + 1.0 requested = 24.5, within 25) lets it through with a 200; pre-S150 there is no
    /// pending figure and the settled year was skipped, so this refusal did not exist.
    /// </summary>
    [Fact]
    public async Task SecondSaveBeyondRemaining_RefusedWithOrdinaryQuotaError()
    {
        var emp = await SeedSettledAsync(23.5m);
        await AssertStatusAsync(await PostAsync(emp, (Tue10Mar, 7.4m)), HttpStatusCode.OK, "setup: within N");

        var rsp = await PostAsync(emp, (Wed11Mar, 7.4m));

        var raw = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.UnprocessableEntity, $"expected the quota 422, got {(int)rsp.StatusCode}: {raw}");
        Assert.Contains("quota", raw, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// AC-0.7 (c), <c>ClearInSettledYear_PendingEqualsRowsSumMinusUsed</c> (kind N; mutation M-10: a clear in a settled year
    /// does not re-set pending). It asserts <b>only</b> the pending value after the clear. 3.5 days left (frozen <c>used</c>
    /// 21.5); two 1.0 day bookings (Tuesday and Wednesday, setup, 200) make pending 2.0; clearing Tuesday's gives that row's
    /// days back: pending = Σ rows - used = (21.5 + 1.0) - 21.5 = <b>1.0</b>. Red conditions: M-10 leaves pending at 2.0.
    /// </summary>
    [Fact]
    public async Task ClearInSettledYear_PendingEqualsRowsSumMinusUsed()
    {
        var emp = await SeedSettledAsync(21.5m);
        await AssertStatusAsync(await PostAsync(emp, (Tue10Mar, 7.4m), (Wed11Mar, 7.4m)), HttpStatusCode.OK, "setup: two bookings");
        Assert.Equal(2.0m, (await BalanceAsync(emp, Vac, Year)).Pending); // premise

        await AssertStatusAsync(await ClearAsync(emp, Tue10Mar), HttpStatusCode.OK, "the clear");

        Assert.Equal(1.0m, (await BalanceAsync(emp, Vac, Year)).Pending);
    }

    /// <summary>
    /// AC-0.7 (d), <c>AfterTheClear_ALaterBookingFits</c> (kind N). 1.0 day left (frozen <c>used</c> 24.0). A 1.0 day booking
    /// on Tuesday fits exactly (setup, 200; pending 1.0, nothing left); the clear gives it back (pending 0); a later 1.0
    /// day booking on Wednesday then fits: 200, pending 1.0 again, and the frozen <c>used</c> is 24.0 throughout. Red
    /// conditions: a clear that does not give the days back leaves pending 1.0, so the Wednesday booking is judged at 24.0 +
    /// 1.0 + 1.0 = 26.0 over 25 and is refused.
    /// </summary>
    [Fact]
    public async Task AfterTheClear_ALaterBookingFits()
    {
        var emp = await SeedSettledAsync(24.0m);
        await AssertStatusAsync(await PostAsync(emp, (Tue10Mar, 7.4m)), HttpStatusCode.OK, "setup: the booking that uses the last day");
        await AssertStatusAsync(await ClearAsync(emp, Tue10Mar), HttpStatusCode.OK, "setup: the clear");

        await AssertStatusAsync(await PostAsync(emp, (Wed11Mar, 7.4m)), HttpStatusCode.OK, "a later booking after the clear");

        var balance = await BalanceAsync(emp, Vac, Year);
        Assert.Multiple(
            () => Assert.Equal(24.0m, balance.Used),
            () => Assert.Equal(1.0m, balance.Pending));
    }

    /// <summary>
    /// AC-0.7 (R15 as amended by R20; M-45's frozen list, with <see cref="SettledYearSequence_EachStepEmitsRevaluedWithheld_NoAdjusted"/>).
    /// 3.5 days left (frozen <c>used</c> 21.5). One 7.4 h vacation on Tuesday 10 March: exactly one
    /// <c>EntitlementBalanceRevalued</c> for (VACATION, 2025) with <c>usedDelta</c> 0, withheld use = pending after - pending
    /// before = 1.0 - 0 = 1.0, pending after 1.0 and trigger <c>SKEMA_SAVE</c>; and no <c>EntitlementBalanceAdjusted</c> for
    /// that year. Kind F. Red conditions: pre-S150 the settled year is skipped silently (no Revalued) and M-45 emits an
    /// Adjusted for the year.
    /// </summary>
    [Fact]
    public async Task SettledYearSave_EmitsRevaluedWithheld_NoAdjusted()
    {
        var emp = await SeedSettledAsync(21.5m);

        await AssertStatusAsync(await PostAsync(emp, (Tue10Mar, 7.4m)), HttpStatusCode.OK, "the booking");

        var revalued = Assert.Single(await RevaluedAsync(emp, Vac, Year)).Payload;
        var adjustedForTheYear = (await AdjustedAsync(emp, Vac, Year)).Count;
        Assert.Multiple(
            () => Assert.Equal(0m, revalued.GetProperty("usedDelta").GetDecimal()),
            () => Assert.Equal(1.0m, revalued.GetProperty("withheldUsedDelta").GetDecimal()),
            () => Assert.Equal(1.0m, revalued.GetProperty("pendingUsedDeltaAfter").GetDecimal()),
            () => Assert.Equal("SKEMA_SAVE", revalued.GetProperty("triggerKind").GetString()),
            () => Assert.Equal(0, adjustedForTheYear));
    }

    /// <summary>
    /// AC-0.7 (R15, R20; M-45's frozen list). The sequence of three saves, 3.5 days left (frozen <c>used</c> 21.5): book Tuesday
    /// (pending 0 → 1.0), book Wednesday (1.0 → 2.0), clear Tuesday (2.0 → 1.0). Each step emits exactly one
    /// <c>EntitlementBalanceRevalued</c> for (VACATION, 2025), with <c>usedDelta</c> 0 and the withheld use equal to
    /// pending after - pending before (+1.0, +1.0, -1.0), and the year never gets an <c>EntitlementBalanceAdjusted</c>.
    /// Kind F. Red conditions: M-45; M-10 (the clear's withheld would be 0, not -1.0).
    /// </summary>
    [Fact]
    public async Task SettledYearSequence_EachStepEmitsRevaluedWithheld_NoAdjusted()
    {
        var emp = await SeedSettledAsync(21.5m);

        await AssertStatusAsync(await PostAsync(emp, (Tue10Mar, 7.4m)), HttpStatusCode.OK, "step 1: book Tuesday");
        await AssertStatusAsync(await PostAsync(emp, (Wed11Mar, 7.4m)), HttpStatusCode.OK, "step 2: book Wednesday");
        await AssertStatusAsync(await ClearAsync(emp, Tue10Mar), HttpStatusCode.OK, "step 3: clear Tuesday");

        var events = await RevaluedAsync(emp, Vac, Year);
        Assert.Equal(3, events.Count);
        var withheld = new[] { 1.0m, 1.0m, -1.0m };
        var pendingAfter = new[] { 1.0m, 2.0m, 1.0m };
        for (var i = 0; i < 3; i++)
        {
            var p = events[i].Payload;
            var step = i + 1;
            Assert.Multiple(
                () => Assert.Equal(0m, p.GetProperty("usedDelta").GetDecimal()),
                () => Assert.Equal(withheld[step - 1], p.GetProperty("withheldUsedDelta").GetDecimal()),
                () => Assert.Equal(pendingAfter[step - 1], p.GetProperty("pendingUsedDeltaAfter").GetDecimal()),
                () => Assert.Equal("SKEMA_SAVE", p.GetProperty("triggerKind").GetString()));
        }

        Assert.Empty(await AdjustedAsync(emp, Vac, Year));
        Assert.Equal(21.5m, (await BalanceAsync(emp, Vac, Year)).Used);
    }

    /// <summary>
    /// AC-0.12 (3), R2's fact 3 (mutation M-37: a balance row created in a settled year seeds <c>used</c> from the sum of
    /// rows). A year settled with no balance row and no booking: the first save, a 7.4 h vacation on a 7.4 h day (1.0), creates
    /// the row with the frozen <c>used</c> 0 (nothing was booked when the year was settled) and pending 1.0; the next
    /// booking within N (Wednesday 11 March, 1.0 against 25) fits: 200, pending 2.0, <c>used</c> still 0. Kind F. Red
    /// conditions: M-37 and the pre-S150 created row seed <c>used</c> with the 1.0 booked (1.0, not 0), so the first
    /// <c>used</c> assertion fails.
    /// </summary>
    [Fact]
    public async Task FirstSaveIntoSettledYearWithoutBalanceRow_UsedZero_PendingOne_NextBookingFits()
    {
        var emp = await SeedSettledAsync(0m, withBalance: false);

        await AssertStatusAsync(await PostAsync(emp, (Tue10Mar, 7.4m)), HttpStatusCode.OK, "the first booking");

        var first = await BalanceAsync(emp, Vac, Year);
        Assert.Multiple(
            () => Assert.Equal(0m, first.Used),
            () => Assert.Equal(1.0m, first.Pending),
            () => Assert.Equal(25m, first.Total));

        await AssertStatusAsync(await PostAsync(emp, (Wed11Mar, 7.4m)), HttpStatusCode.OK, "the next booking within N");
        var second = await BalanceAsync(emp, Vac, Year);
        Assert.Multiple(
            () => Assert.Equal(0m, second.Used),
            () => Assert.Equal(2.0m, second.Pending));
    }

    /// <summary>
    /// AC-0.12 (4), R2's fact 4. After every write of a sequence in the settled year, the frozen <c>used</c> plus pending
    /// equals the stored days of the year's current rows: frozen 21.5, filler row 21.5. (1) book Tuesday 7.4 h (1.0): Σ 22.5;
    /// (2) book Wednesday 3.7 h (0.5): Σ 23.0; (3) re-post Tuesday at 3.7 h (0.5): Σ 22.5; (4) clear Wednesday: Σ 22.0.
    /// Each step asserts the identity and the literal Σ, and <c>used</c> stays 21.5. Kind F. Red conditions: pre-S150 pending
    /// does not exist (the pending column read is 0 and the identity fails at step 1).
    /// </summary>
    [Fact]
    public async Task SettledYear_AfterEveryWrite_UsedPlusPendingEqualsRowsSum()
    {
        var emp = await SeedSettledAsync(21.5m);
        var expectedSums = new[] { 22.5m, 23.0m, 22.5m, 22.0m };
        var steps = new Func<Task<HttpResponseMessage>>[]
        {
            () => PostAsync(emp, (Tue10Mar, 7.4m)),
            () => PostAsync(emp, (Wed11Mar, 3.7m)),
            () => PostAsync(emp, (Tue10Mar, 3.7m)),
            () => ClearAsync(emp, Wed11Mar),
        };

        for (var i = 0; i < steps.Length; i++)
        {
            await AssertStatusAsync(await steps[i](), HttpStatusCode.OK, $"step {i + 1}");

            var sum = await VacationRowsSum2025Async(emp);
            var balance = await BalanceAsync(emp, Vac, Year);
            Assert.Multiple(
                () => Assert.Equal(21.5m, balance.Used),
                () => Assert.Equal(balance.Used + balance.Pending, sum));
            Assert.Equal(expectedSums[i], sum);
        }
    }

    /// <summary>
    /// R-5a-11 (i), kind N; mutation <c>15003-T/M-6</c> (the in-lock settled-year check removed). The validation stub
    /// ALWAYS allows, so the advisory pre-check cannot refuse and only the in-lock gate can. 1.5 days left (frozen
    /// <c>used</c> 23.5, no pending): a first save of 2.0 days (two 7.4 h vacations, Tuesday and Wednesday) is refused
    /// 422 with the ordinary quota error, stating <c>requested</c> 2.0 (J) and <c>remaining</c> 25 - 23.5 = 1.5, and writes
    /// nothing (no row on either date, no event, <c>used</c> 23.5, pending 0). Red conditions: with the in-lock check
    /// removed the save is a 200 (pending 2.0). M-9 leaves this fact green: pending is 0 here, so frozen <c>used</c> alone
    /// is the would-be use, 23.5 + 2.0 = 25.5 over 25 in the in-lock check either way.
    /// </summary>
    [Fact]
    public async Task InLockGate_FirstSaveOfTwoDays_WithOneAndAHalfLeft_Refused_WritesNothing()
    {
        var emp = await SeedSettledAsync(23.5m);
        var (client, host) = AlwaysAllowClientFor(emp, "HK");
        using var _ = host;

        var rsp = await PostSaveAsync(client, emp, Save(
            absences: new[] { (Tue10Mar, "VACATION", 7.4m), (Wed11Mar, "VACATION", 7.4m) }, year: 2026, month: 3));

        var raw = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.UnprocessableEntity, $"expected the quota 422, got {(int)rsp.StatusCode}: {raw}");
        var body = JsonDocument.Parse(raw).RootElement;
        Assert.Multiple(
            () => Assert.Contains("quota", body.GetProperty("error").GetString()!, StringComparison.OrdinalIgnoreCase),
            () => Assert.Equal(2.0m, body.GetProperty("requested").GetDecimal()),
            () => Assert.Equal(1.5m, body.GetProperty("remaining").GetDecimal()));
        var balance = await BalanceAsync(emp, Vac, Year);
        var rows = await AbsencesAsync(emp);
        var events = await RevaluedAsync(emp, Vac, Year);
        Assert.Multiple(
            () => Assert.Equal(23.5m, balance.Used),
            () => Assert.Equal(0m, balance.Pending),
            () => Assert.DoesNotContain(rows, r => r.Date == Tue10Mar || r.Date == Wed11Mar),
            () => Assert.Empty(events));
    }

    /// <summary>
    /// R-5a-11 (ii), kind N; mutation <c>15003-T/M-6</c>, and M-9 (pending ignored). On the always-allow host, 1.5 days left (frozen
    /// 23.5): booking 1.0 on Tuesday is a 200 (pending 1.0); a further 1.0 on Wednesday is refused 422 by the in-lock gate alone
    /// (would-be use before the save 23.5 + 1.0 = 24.5, + J 1.0 = 25.5 over 25): <c>requested</c> 1.0, <c>remaining</c> 25 - 24.5 =
    /// 0.5, no row on Wednesday, pending still 1.0. Red conditions: the in-lock check removed (200); M-9 (24.5 - 1.0 pending
    /// ignored: 23.5 + 1.0 = 24.5 fits).
    /// </summary>
    [Fact]
    public async Task InLockGate_SecondBooking_BeyondRemaining_Refused_AfterOneIsBooked()
    {
        var emp = await SeedSettledAsync(23.5m);
        var (client, host) = AlwaysAllowClientFor(emp, "HK");
        using var _ = host;
        await AssertStatusAsync(
            await PostSaveAsync(client, emp, Save(absences: new[] { (Tue10Mar, "VACATION", 7.4m) }, year: 2026, month: 3)),
            HttpStatusCode.OK, "setup: within N");

        var rsp = await PostSaveAsync(client, emp, Save(absences: new[] { (Wed11Mar, "VACATION", 7.4m) }, year: 2026, month: 3));

        var raw = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.UnprocessableEntity, $"expected the quota 422, got {(int)rsp.StatusCode}: {raw}");
        var body = JsonDocument.Parse(raw).RootElement;
        Assert.Multiple(
            () => Assert.Equal(1.0m, body.GetProperty("requested").GetDecimal()),
            () => Assert.Equal(0.5m, body.GetProperty("remaining").GetDecimal()));
        Assert.DoesNotContain(await AbsencesAsync(emp), r => r.Date == Wed11Mar);
        Assert.Equal(1.0m, (await BalanceAsync(emp, Vac, Year)).Pending);
    }

    /// <summary>
    /// R-5a-27, the settled-year in-lock gate with carryover (kind N; mutation <c>15003-T/L-5</c>, carryover dropped from the gate and its
    /// refusal). Always-allow host. Frozen <c>used</c> 23.5, total quota 25, carryover 3.0 (cap with carryover 28). A save of three days (J =
    /// 3.0) is within: 23.5 + 3.0 = 26.5 over 25 but under 28, so it is a 200 (pending 3.0). A save of two more days (J = 2.0) is refused 422:
    /// would-be use before 23.5 + 3.0 = 26.5, + 2.0 = 28.5 over 28; <c>requested</c> 2.0, <c>remaining</c> 28 - 26.5 = <b>1.5</b>; nothing
    /// written (no row on 16 or 17 March, pending 3.0). Red conditions: under L-5 the save refuses the three days (26.5 over 25) with <c>remaining</c> 1.5, so the fact fails at its expected 200; M-9 (pending ignored)
    /// lets the two days through (frozen 23.5 + 2.0 fits 28), failing the second step; the in-lock check removed (M-6) answers 200 to the two days.
    /// </summary>
    [Fact]
    public async Task InLockGate_SettledYear_WithCarryover_CountsItInTheCap_AndInTheRefusal()
    {
        var emp = await SeedSettledAsync(23.5m);
        await ExecAsync(
            "UPDATE entitlement_balances SET carryover_in = 3.0 WHERE employee_id = @e AND entitlement_type = 'VACATION'", ("e", emp));
        var (client, host) = AlwaysAllowClientFor(emp, "HK");
        using var _ = host;
        var mon16 = new DateOnly(2026, 3, 16);
        var tue17 = new DateOnly(2026, 3, 17);
        var thu12 = new DateOnly(2026, 3, 12);

        await AssertStatusAsync(
            await PostSaveAsync(client, emp, Save(
                absences: new[] { (Tue10Mar, "VACATION", 7.4m), (Wed11Mar, "VACATION", 7.4m), (thu12, "VACATION", 7.4m) },
                year: 2026, month: 3)),
            HttpStatusCode.OK, "three days within the cap with carryover");
        Assert.Equal(3.0m, (await BalanceAsync(emp, Vac, Year)).Pending);

        var rsp = await PostSaveAsync(client, emp, Save(
            absences: new[] { (mon16, "VACATION", 7.4m), (tue17, "VACATION", 7.4m) }, year: 2026, month: 3));

        var raw = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.UnprocessableEntity, $"expected the quota 422, got {(int)rsp.StatusCode}: {raw}");
        var body = JsonDocument.Parse(raw).RootElement;
        var rows = await AbsencesAsync(emp);
        Assert.Multiple(
            () => Assert.Equal(2.0m, body.GetProperty("requested").GetDecimal()),
            () => Assert.Equal(1.5m, body.GetProperty("remaining").GetDecimal()),
            () => Assert.DoesNotContain(rows, r => r.Date == mon16 || r.Date == tue17));
        Assert.Equal(3.0m, (await BalanceAsync(emp, Vac, Year)).Pending);
    }

    /// <summary>
    /// R11, the pending column's round trip (kind N: the column and <c>SetPendingUsedDeltaAsync</c> are new in S150). A fresh
    /// balance row reads pending 0 (the column's default). With <c>used</c> 1.0 and one current VACATION row of 2.5 days in
    /// the year, setting pending writes Σ rows - used = 1.5, returns (used 1.0, before 0, after 1.5), leaves <c>used</c> at
    /// 1.0, and the repository reads it back as <c>PendingUsedDelta</c> 1.5. Red conditions: a column the read does not map
    /// reads 0; a write that adds instead of sets, or touches <c>used</c>, changes the returned or read-back figures.
    /// </summary>
    [Fact]
    public async Task PendingColumn_DefaultsToZero_IsSetAbsolutely_AndReadsBack()
    {
        var emp = await SeedEmployeeAsync("HK", employmentStart: new DateOnly(2024, 1, 1));
        await ExecAsync(
            """
            INSERT INTO entitlement_balances (balance_id, employee_id, entitlement_type, entitlement_year, total_quota, used)
            VALUES (gen_random_uuid(), @e, 'VACATION', 2025, 25, 1.0)
            """, ("e", emp));
        await ExecAsync(
            """
            INSERT INTO absences_projection (event_id, employee_id, date, absence_type, hours, feriedage,
                                             agreement_code, ok_version, occurred_at, outbox_id)
            VALUES (gen_random_uuid(), @e, DATE '2026-03-02', 'VACATION', 7.4, 2.5, 'HK', 'OK24', NOW(), 0)
            """, ("e", emp));
        var repo = new EntitlementBalanceRepository(Fx.Db);

        var fresh = await repo.GetByEmployeeAndTypeAsync(emp, Vac, Year);
        Assert.Equal(0m, fresh!.PendingUsedDelta);

        await using var conn = Fx.Db.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        var set = await repo.SetPendingUsedDeltaAsync(conn, tx, emp, Vac, Year, 25m, 9, new[] { "VACATION" });
        await tx.CommitAsync();

        Assert.Equal((1.0m, 0m, 1.5m), set);
        var back = await repo.GetByEmployeeAndTypeAsync(emp, Vac, Year);
        Assert.Multiple(
            () => Assert.Equal(1.5m, back!.PendingUsedDelta),
            () => Assert.Equal(1.0m, back!.Used));
    }
}
