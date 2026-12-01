using System.Net;
using System.Text.Json;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S150 TASK-15003-T (R-5a-8, R-5a-23; N-1 (a); M-8) — the quota gate judges what the employee books in a save, less what
/// they give back, and states what it judged.
///
/// <para><b>Plain language.</b> A Skema save can change a vacation row the employee never touched: clearing the work on a
/// day gives the day room again, so a vacation that had been squeezed counts a little more. That rise is the delayed effect
/// of the day's change, not a booking, and is never judged. The overbooking check judges only the booking itself: here 3.5 h
/// on a 7 h day is 0.5 days, so with 24.5 used of 25 it fits, and the squeezed vacation's +0.0572 then lands on top
/// (25.0572, remaining negative and visible). It must not matter whether the browser also re-sent the unchanged vacation:
/// both shapes give 200 and 25.0572. A 3.6 h booking is 3.6 / 7.0 = 0.5143 days and 24.5 + 0.5143 = 25.0143 does not fit, in both shapes.</para>
///
/// <para><b>Fixture</b> (each date checked). An HK employee employed since 2024, one 7 h day (Wednesday 10 June 2026) that
/// carries a 3.7 h vacation and 3.7 h of project work: booked while the agreement said 37 h (7.4 h day, 0.5000 each,
/// the work as a clock period too so it fills the day), then the 35 h version applies from 1 June (7.0 h day) and a save
/// clearing the clock period re-derives the vacation to 3.3 ÷ 7.0 = 0.4714 (room 7.0 - 3.7 = 3.3). The year's <c>used</c> is
/// then set to 24.5 by SQL (cap 25). The save under test clears the project work (the vacation's room becomes 7.0, use
/// 3.7 ÷ 7.0 = 0.5286, a rise of 0.0572) and books 3.5 h on Thursday 11 June (3.5 ÷ 7.0 = 0.5). Docker-gated:
/// <b>CI-pending</b>. The 35 h version is removed again in a <c>finally</c>.</para>
///
/// <para>Mutation M-8 (the gate applied to a re-derived rise): the not-re-posted twin of the success fact is red (the gate then
/// judges 0.5 + 0.0572 = 0.5572, 24.5 + 0.5572 over 25), the re-posted twin stays green.</para>
/// </summary>
[Trait("Category", "Docker")]
[Collection("QuotaUse")]
public sealed class QuotaGateJudgedChangeTests : QuotaUseTestBase
{
    private static readonly DateOnly June1 = new(2026, 6, 1);
    private static readonly DateOnly Thu11Jun = new(2026, 6, 11);
    private static readonly DateOnly Fri12Jun = new(2026, 6, 12);

    public QuotaGateJudgedChangeTests(QuotaUseFixture fx) : base(fx) { }

    private HttpClient Client(string emp) => EmployeeClient(emp, "HK");

    /// <summary>The fixture above; the caller deletes <paramref name="configId"/>.</summary>
    private async Task<(string Emp, Guid ConfigId)> SeedSqueezedDayAsync()
    {
        var emp = await SeedEmployeeAsync("HK", employmentStart: new DateOnly(2024, 1, 1));
        await SaveOkAsync(emp, Save(
            entries: new[] { (Wed10, "PRJ-1", 3.7m) },
            workTime: new[] { (Wed10, "08:00", "11:42") },
            absences: new[] { (Wed10, "VACATION", 3.7m) }), "work and a 3.7 h vacation on one Wednesday", Client(emp));
        var configId = await InsertWeeklyNormFromAsync("HK", 35.0m, June1);
        try
        {
            await AssertStatusAsync(
                await PostSaveAsync(Client(emp), emp, Save(clearWorkTime: new[] { Wed10 })),
                HttpStatusCode.OK, "setup: clearing the clock period re-derives the squeezed vacation");
            Assert.Equal(0.4714m, (await VacationOnAsync(emp, Wed10)).Feriedage); // premise: 3.3 / 7.0
            await ExecAsync(
                "UPDATE entitlement_balances SET used = 24.5 WHERE employee_id = @e AND entitlement_type = 'VACATION'", ("e", emp));
        }
        catch
        {
            await DeleteConfigAsync(configId);
            throw;
        }
        return (emp, configId);
    }

    private async Task<AbsenceRow> VacationOnAsync(string emp, DateOnly date) =>
        (await AbsencesAsync(emp)).Single(r => r.Date == date && r.Type == "VACATION" && r.SupersededBy is null);

    private static Dictionary<string, object> MixedSave(bool repostUnchanged, decimal bookingHours)
    {
        var absences = repostUnchanged
            ? new[] { (Wed10, "VACATION", 3.7m), (Thu11Jun, "VACATION", bookingHours) }
            : new[] { (Thu11Jun, "VACATION", bookingHours) };
        return Save(clearEntries: new[] { (Wed10, "PRJ-1") }, absences: absences);
    }

    /// <summary>
    /// R-5a-8, both shapes (kind N; M-8 for the not-re-posted one). 24.5 used of 25; the save clears the project work on
    /// Wednesday and books 3.5 h on Thursday (J = 0.5, 24.5 + 0.5 = 25.0 fits): 200, and <c>used</c> ends at
    /// 24.5 + 0.5 + (0.5286 - 0.4714) = <b>25.0572</b>, Wednesday's vacation 0.5286, Thursday's 0.5. The unchanged vacation
    /// re-posted at the same 3.7 h is not judged either way (its +0.0572 is excluded as a same-hours re-post). Red conditions:
    /// a gate that judged the whole signed change (0.5572) refuses 24.5 + 0.5572 = 25.0572; M-8 does so for the not-re-posted shape.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MixedSave_ClearWorkAndBookWithinRemaining_Succeeds_UsedEnds250572(bool repostUnchanged)
    {
        var (emp, configId) = await SeedSqueezedDayAsync();
        try
        {
            await AssertStatusAsync(
                await PostSaveAsync(Client(emp), emp, MixedSave(repostUnchanged, 3.5m)),
                HttpStatusCode.OK, "the mixed save");
        }
        finally
        {
            await DeleteConfigAsync(configId);
        }

        Assert.Equal(25.0572m, await UsedAsync(emp, "VACATION"));
        Assert.Multiple(
            () => Assert.Equal(0.5286m, VacationOnAsync(emp, Wed10).GetAwaiter().GetResult().Feriedage),
            () => Assert.Equal(0.5m, VacationOnAsync(emp, Thu11Jun).GetAwaiter().GetResult().Feriedage));
    }

    /// <summary>
    /// R-5a-8, both shapes (kind N). The same save with a 3.6 h booking: J = 3.6 ÷ 7.0 = 0.5143, 24.5 + 0.5143 = 25.0143 over 25: refused
    /// 422 with the ordinary quota error, <c>requested</c> 0.51 (J at 2 decimals) and <c>remaining</c> 25 - 24.5 = 0.5; nothing is
    /// written (the project work is not cleared, no row on Thursday, Wednesday's vacation still 0.4714, <c>used</c> 24.5).
    /// Red conditions: a gate that does not judge the booking, or judges a different figure.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MixedSave_BookingBeyondRemaining_Refused_WritesNothing(bool repostUnchanged)
    {
        var (emp, configId) = await SeedSqueezedDayAsync();
        HttpResponseMessage rsp;
        try
        {
            rsp = await PostSaveAsync(Client(emp), emp, MixedSave(repostUnchanged, 3.6m));
        }
        finally
        {
            await DeleteConfigAsync(configId);
        }

        var raw = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.UnprocessableEntity, $"expected the quota 422, got {(int)rsp.StatusCode}: {raw}");
        var body = JsonDocument.Parse(raw).RootElement;
        var rows = await AbsencesAsync(emp);
        var entries = await EntriesAsync(emp);
        Assert.Multiple(
            () => Assert.Contains("quota", body.GetProperty("error").GetString()!, StringComparison.OrdinalIgnoreCase),
            () => Assert.Equal(0.51m, body.GetProperty("requested").GetDecimal()),
            () => Assert.Equal(0.5m, body.GetProperty("remaining").GetDecimal()),
            () => Assert.DoesNotContain(rows, r => r.Date == Thu11Jun),
            () => Assert.Null(entries.Single(e => e.Date == Wed10).SupersededBy),
            () => Assert.Equal(0.4714m, rows.Single(r => r.Date == Wed10 && r.SupersededBy is null).Feriedage));
        Assert.Equal(24.5m, await UsedAsync(emp, "VACATION"));
    }

    /// <summary>
    /// R-5a-27, the open-year in-lock gate alone (kind N; mutations <c>15003-T/L-4</c>, <c>15003-T/L-5</c>). The validation stub
    /// ALWAYS allows, so only the in-lock gate can refuse. Total quota 25, carryover 3.0 (cap with carryover 28), used 27.0: two 7.4 h
    /// days (J = 2.0) are refused 422 with <c>requested</c> 2.0 and <c>remaining</c> 28 - 27 = <b>1.0</b>, and nothing is written (no row,
    /// used 27.0). Red conditions: L-4 (the guard's cap loses J: 27 + 2 fits 25 + 2 + 3) gives a 200; L-5 (carryover dropped from the refusal)
    /// states <c>remaining</c> 0.
    /// </summary>
    [Fact]
    public async Task InLockGate_OpenYear_TwoDaysBeyondRemainingWithCarryover_Refused_WritesNothing()
    {
        var emp = await SeedEmployeeAsync("HK", employmentStart: new DateOnly(2024, 1, 1));
        await ExecAsync(
            """
            INSERT INTO entitlement_balances (balance_id, employee_id, entitlement_type, entitlement_year, total_quota, used, carryover_in)
            VALUES (gen_random_uuid(), @e, 'VACATION', 2025, 25, 27.0, 3.0)
            """, ("e", emp));
        var (client, host) = AlwaysAllowClientFor(emp, "HK");
        using var _ = host;

        var rsp = await PostSaveAsync(client, emp, Save(
            absences: new[] { (Thu11Jun, "VACATION", 7.4m), (Fri12Jun, "VACATION", 7.4m) }));

        var raw = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.UnprocessableEntity, $"expected the quota 422, got {(int)rsp.StatusCode}: {raw}");
        var body = JsonDocument.Parse(raw).RootElement;
        var rows = await AbsencesAsync(emp);
        Assert.Multiple(
            () => Assert.Equal(2.0m, body.GetProperty("requested").GetDecimal()),
            () => Assert.Equal(1.0m, body.GetProperty("remaining").GetDecimal()),
            () => Assert.Empty(rows));
        Assert.Equal(27.0m, await UsedAsync(emp, "VACATION"));
    }

    private async Task SeedBalanceAsync(string emp, decimal used) => await ExecAsync(
        """
        INSERT INTO entitlement_balances (balance_id, employee_id, entitlement_type, entitlement_year, total_quota, used)
        VALUES (gen_random_uuid(), @e, 'VACATION', 2025, 25, @u)
        """, ("e", emp), ("u", used));

    private async Task<HttpResponseMessage> WorkAndVacationAsync(HttpClient client, string emp, decimal work, decimal vacation) =>
        await PostSaveAsync(client, emp, Save(
            entries: new[] { (Wed10, "PRJ-1", work) }, absences: new[] { (Wed10, "VACATION", vacation) }));

    /// <summary>
    /// R-5a-26, the refusal (kind F on the base; mutation <c>15003-T/L-3</c>, the rounding removed from the day bound). A 7.4 h day (full time)
    /// with 3.706 h of work, which the allocation reads as 3.71 h, leaves 7.4 - 3.71 = 3.69 h: a vacation of 3.694 h is refused with the
    /// paid-absence day bound's 422: <c>plannedHours</c> 7.4, <c>workedHours</c> 3.71, <c>maxHours</c> 3.69, and nothing is written. Red conditions:
    /// the raw room 7.4 - 3.706 = 3.694 accepts it (a 200), and the allocation would then clip it to 3.69 h.
    /// </summary>
    [Fact]
    public async Task DayBound_WorkThreePointSevenZeroSix_VacationThreePointSixNineFour_Refused_WritesNothing()
    {
        var emp = await SeedEmployeeAsync("HK", employmentStart: new DateOnly(2024, 1, 1));

        var rsp = await WorkAndVacationAsync(Client(emp), emp, 3.706m, 3.694m);

        var raw = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.UnprocessableEntity, $"expected the day bound 422, got {(int)rsp.StatusCode}: {raw}");
        var body = JsonDocument.Parse(raw).RootElement;
        var rows = await AbsencesAsync(emp);
        var entries = await EntriesAsync(emp);
        Assert.Multiple(
            () => Assert.Equal("paid-absence-day-bound", body.GetProperty("kind").GetString()),
            () => Assert.Equal(7.4m, body.GetProperty("plannedHours").GetDecimal()),
            () => Assert.Equal(3.71m, body.GetProperty("workedHours").GetDecimal()),
            () => Assert.Equal(3.69m, body.GetProperty("maxHours").GetDecimal()),
            () => Assert.Empty(rows),
            () => Assert.Empty(entries));
    }

    /// <summary>
    /// R-5a-26, the acceptance (kind F; mutation <c>15003-T/L-3</c>). Work 3.704 h reads 3.70 h, so the room is 7.4 - 3.70 = 3.70 h and a vacation
    /// of 3.70 h fits: 200, and it records 3.70 ÷ 7.4 = 0.5000. Red conditions: the raw room 7.4 - 3.704 = 3.696 refuses 3.70 (422).
    /// </summary>
    [Fact]
    public async Task DayBound_WorkThreePointSevenZeroFour_VacationThreePointSeven_Accepted_RecordsHalfADay()
    {
        var emp = await SeedEmployeeAsync("HK", employmentStart: new DateOnly(2024, 1, 1));

        var rsp = await WorkAndVacationAsync(Client(emp), emp, 3.704m, 3.70m);

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "work 3.704 + vacation 3.70");
        Assert.Equal(0.5000m, (await AbsencesAsync(emp)).Single(r => r.Type == "VACATION" && r.SupersededBy is null).Feriedage);
    }

    /// <summary>
    /// R-5a-26, parity (kind R: the advisory pre-check is never stricter than the in-lock gate). Used seeded at 24.501 of 25. Work 3.706 h and a
    /// vacation of 3.69 h (room 3.69, it fits): the allocation gives it all 3.69 h, 3.69 ÷ 7.4 = 0.4986, and 24.501 + 0.4986 = 24.9996 fits 25. Both the
    /// ordinary host (real rule behind the advisory check) and the always-allow host (only the in-lock gate) answer 200 with used 24.9996.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DayBound_VacationFittingTheRoundedRoom_NearTheCap_Accepted_OnBothHosts(bool alwaysAllowHost)
    {
        var emp = await SeedEmployeeAsync("HK", employmentStart: new DateOnly(2024, 1, 1));
        await SeedBalanceAsync(emp, 24.501m);
        HttpClient client = Client(emp);
        IDisposable? host = null;
        if (alwaysAllowHost)
            (client, host) = AlwaysAllowClientFor(emp, "HK");
        using var _ = host;

        var rsp = await WorkAndVacationAsync(client, emp, 3.706m, 3.69m);

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "work 3.706 + vacation 3.69 near the cap");
        Assert.Equal(24.9996m, await UsedAsync(emp, "VACATION"));
    }

    /// <summary>
    /// R-5a-23 (kind N). The refusal's <c>remaining</c> is the cap with carryover less the would-be use before the save, never
    /// below 0. An HK employee's (VACATION, 2025) has total quota 25 and carryover 3.0 (cap with carryover 28). (1) <c>used</c> 27.0:
    /// two 7.4 h days (J = 2.0) do not fit: 422, <c>requested</c> 2.0, <c>remaining</c> 28 - 27 = <b>1.0</b>. (2) <c>used</c> 28.5, over
    /// the cap by 0.5: one 7.4 h day (J = 1.0) is refused with <c>requested</c> 1.0 and <c>remaining</c> max(0, 28 - 28.5) = <b>0</b>,
    /// never -0.5. Red conditions: a figure without the carryover (25 - 27 gives 0 for (1)), or an unclamped negative for (2).
    /// </summary>
    [Fact]
    public async Task Refusal_WithCarryover_RemainingIsCapPlusCarryoverMinusUsed_NeverNegative()
    {
        var emp = await SeedEmployeeAsync("HK", employmentStart: new DateOnly(2024, 1, 1));
        await ExecAsync(
            """
            INSERT INTO entitlement_balances (balance_id, employee_id, entitlement_type, entitlement_year, total_quota, used, carryover_in)
            VALUES (gen_random_uuid(), @e, 'VACATION', 2025, 25, 27.0, 3.0)
            """, ("e", emp));

        var first = await PostSaveAsync(Client(emp), emp, Save(
            absences: new[] { (Thu11Jun, "VACATION", 7.4m), (Fri12Jun, "VACATION", 7.4m) }));
        var firstRaw = await first.Content.ReadAsStringAsync();
        Assert.True(first.StatusCode == HttpStatusCode.UnprocessableEntity, $"(1) expected the quota 422, got {(int)first.StatusCode}: {firstRaw}");
        var firstBody = JsonDocument.Parse(firstRaw).RootElement;
        Assert.Multiple(
            () => Assert.Equal(2.0m, firstBody.GetProperty("requested").GetDecimal()),
            () => Assert.Equal(1.0m, firstBody.GetProperty("remaining").GetDecimal()));

        await ExecAsync("UPDATE entitlement_balances SET used = 28.5 WHERE employee_id = @e AND entitlement_type = 'VACATION'", ("e", emp));
        var second = await PostSaveAsync(Client(emp), emp, Save(absences: new[] { (Thu11Jun, "VACATION", 7.4m) }));
        var secondRaw = await second.Content.ReadAsStringAsync();
        Assert.True(second.StatusCode == HttpStatusCode.UnprocessableEntity, $"(2) expected the quota 422, got {(int)second.StatusCode}: {secondRaw}");
        var secondBody = JsonDocument.Parse(secondRaw).RootElement;
        Assert.Multiple(
            () => Assert.Equal(1.0m, secondBody.GetProperty("requested").GetDecimal()),
            () => Assert.Equal(0m, secondBody.GetProperty("remaining").GetDecimal()));
    }
}
