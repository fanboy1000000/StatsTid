using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S150 TASK-15051-T (AC-2.13; r3.1 REF:310; ADR-043 D9, D2; R7; rulings R-D24, R-D68) - a customary-day write recounts the vacation days
/// it changes, and a local office-hours change recounts them too, through the real Backend and (for the pay half) the real Payroll host
/// and the real Rule Engine.
///
/// <para><b>In plain language.</b> "24 December off for everyone" must stop costing a vacation day the moment it is recorded. A vacation
/// of 7.40 h booked on Thursday 24 December 2026 counts <b>1.0000</b> of a vacation day while 24 December is an ordinary working day. Once
/// the institution records 24 December as a paid day off for everyone, the day is paid as that day off first (RQ-f), so the vacation has
/// nothing left to take: it must count <b>0</b>, the year's use must fall by 1.0, and payroll must pay no vacation line for it but name
/// the row as clipped (stored 7.40, credited 0). Withdrawing the custom, or voiding it before it starts, must bring the 1.0000 back. And
/// an office-hours profile that makes the working day 6.00 h instead of 7.40 h makes a 3.70 h vacation worth 3.70 / 6.00 = 0.6167 of a
/// day, not 0.5000.</para>
///
/// <para><b>Fixture.</b> <see cref="Qual284PayrollFixture"/>: a fresh database, the real Backend host (its clock pinned at Monday 6 July
/// 2026, so every date below is future or past as written), the real Payroll host with the real Rule Engine. HK, OK26, a full-timer of
/// STY01, 7.40 h on every working day. <b>The booked vacation is stored by SQL</b>, exactly the row the product stores when it saves
/// 7.40 h at the 37-hour norm (<c>feriedage</c> 1.0000, the year's <c>used</c> 1.0): this fixture's Backend host has no rule-engine
/// stub, so a Skema save is not available here, and the stored row is what the save would have written. Every <i>change</i> goes through
/// its writer: the customs POST, withdraw and void, and the profile PUT. Dates, each checked: Thursday 24 December 2026 (holiday year
/// 2026, 1 September 2026 to 31 August 2027); Monday 1 June 2026 (holiday year 2025). Docker-gated: <b>CI-pending</b>, never locally green.</para>
///
/// <para><b>Kinds.</b> The re-derivation assertions are <b>F</b>: on a customs writer that re-derives nothing (the base before
/// TASK-15051) the stored use stays 1.0000 and there is no <c>EntitlementBalanceRevalued</c>. Mutation <c>15051-T/L-1</c> (the customs
/// writer skips the re-derivation) turns every fact in this class except the profile one red. The pay half of fact (a) is <b>R</b> on the
/// merge base (payroll has credited customs since TASK-15043); it is asserted so the two halves, the stored use and the pay line, are
/// shown to agree.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class CustomaryDayRederivationTests : Qual284PayrollFixture
{
    private static readonly DateOnly Dec24 = new(2026, 12, 24); // Thursday
    private static readonly DateOnly Nov01 = new(2026, 11, 1);
    private static readonly DateOnly Nov30 = new(2026, 11, 30);
    private static readonly DateOnly Dec01 = new(2026, 12, 1);
    private static readonly DateOnly Dec31 = new(2026, 12, 31);

    private const string Employee = "EMP-S150-CUSTOM-REDERIVE";

    // ─── (a) the custom over a vacation ────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>Kind F (CI), AC-2.13, REF:310 (a).</b> A 7.40 h <c>VACATION</c> is booked on Thursday 24 December 2026 (stored 1.0000, the
    /// year's <c>used</c> 1.0; asserted as the premise). A whole-day paid <c>GIVEN_TO_ALL</c> custom is then created for that day
    /// through the customs writer (201). Expected, from the spec: the row's use re-derives <b>1.0000 to 0</b>; the year's
    /// <c>used</c> falls by 1.0 to <b>0</b>; exactly <b>one</b> <c>EntitlementBalanceRevalued</c> carries it, <c>TriggerKind</c>
    /// <c>CUSTOMARY_DAY_CHANGE</c>, <c>usedDelta</c> <b>-1.0</b>, the one replacement 0, and <c>TriggeringProfileEventId</c> the id of the
    /// write's own <c>CustomaryDayChanged</c> event (TASK-15051's declared deviation 3, R-D68: the event is enqueued before the
    /// re-derivation, so it names it).
    /// <para>Then payroll calculates December 2026 for the same person (every other weekday worked 7.40 h, the 25th a holiday): there is
    /// <b>no <c>ABSENCE_CALC</c> line</b> for 24 December and no <c>VACATION</c> export line, and the result's <c>ClippedAbsences</c> names
    /// the row: (24 December, <c>VACATION</c>, stored <b>7.40</b>, credited <b>0</b>).</para>
    /// <para><b>Red conditions (F).</b> On the base before TASK-15051 the customs writer re-derives nothing: the use stays 1.0000, the
    /// year's <c>used</c> 1.0 and no event is written, so the first use assertion fails. Mutation <c>15051-T/L-1</c> gives the same
    /// failure. The pay half is not red on the merge base (R).</para>
    /// </summary>
    [Fact]
    public async Task CustomOverAVacation_RederivesTheUseToZero_AndPayStopsPayingItAsVacation()
    {
        using var admin = AdminAt(PublishClock); // boots the Backend host before anyone is seeded (PAT-008)
        await ArrangeVacationOn24DecemberAsync();

        var (customId, _) = await CreateWholeDayCustomAsync(admin, Dec24.ToString("yyyy-MM-dd"), "2026-01-01");

        var created = await CustomEventIdAsync(customId, "CREATED");
        Assert.Equal(new[] { (Dec24, (decimal?)0m) }, (await StoredUseAsync(Employee, AbsenceTypes.Vacation)).ToArray());
        Assert.Equal(0m, await UsedAsync(2026));
        var revalued = await RevaluedAsync();
        AssertRevalued(Assert.Single(revalued), year: 2026, usedDelta: -1.0m, newFeriedage: 0m, triggerEventId: created);

        await SeedDecemberPayrollWorldAsync();
        var response = await CalculateAndExportAsync(Employee, "HK", Ok26, OrgId, Dec01, Dec31);

        AssertOk(response);
        var result = ReadResult(response.Json);
        Assert.Multiple(
            () => Assert.Empty(result.RuleResults.Where(r => r.RuleId == "ABSENCE_CALC").SelectMany(r => r.LineItems)),
            () => Assert.DoesNotContain(result.RuleResults.SelectMany(r => r.LineItems), l => l.TimeType == AbsenceTypes.Vacation),
            () => Assert.DoesNotContain(result.ExportLines, l => l.SourceTimeType == AbsenceTypes.Vacation),
            () => Assert.Equal(new[] { (Dec24, AbsenceTypes.Vacation, 7.40m, 0m) }, Clipped(result.ClippedAbsences).ToArray()));
    }

    // ─── (b) withdrawn again ───────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>Kind F (CI), AC-2.13 (b).</b> The state of fact (a), then the custom is withdrawn from Thursday 24 December 2026 (200): the
    /// day is an ordinary working day again, so the use comes back to <b>1.0000</b> and the year's <c>used</c> to <b>1.0</b>, through a
    /// second <c>EntitlementBalanceRevalued</c> (<c>CUSTOMARY_DAY_CHANGE</c>, <c>usedDelta</c> <b>+1.0</b>, replacement 1.0000, naming the
    /// write's own <c>WITHDRAWN</c> event).
    /// <para><b>Red conditions (F).</b> On the base (and under mutation <c>15051-T/L-1</c>) the create re-derives nothing either, so the
    /// set-up premise (use 0 after the create) fails first. A writer that re-derived on create but not on withdraw leaves the use at 0 and
    /// fails the 1.0000 assertion.</para>
    /// </summary>
    [Fact]
    public async Task WithdrawingTheCustom_BringsTheUseBackToOne()
    {
        using var admin = AdminAt(PublishClock);
        await ArrangeVacationOn24DecemberAsync();
        var (customId, _) = await CreateWholeDayCustomAsync(admin, Dec24.ToString("yyyy-MM-dd"), "2026-01-01");
        Assert.Equal(new[] { (Dec24, (decimal?)0m) }, (await StoredUseAsync(Employee, AbsenceTypes.Vacation)).ToArray()); // premise: counted 0

        using var rsp = await admin.PostAsJsonAsync($"/api/config/{OrgId}/customary-days/{customId}/withdraw", new { validTo = "2026-12-24" });
        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the withdraw");

        var withdrawn = await CustomEventIdAsync(customId, "WITHDRAWN");
        Assert.Equal(new[] { (Dec24, (decimal?)1.0000m) }, (await StoredUseAsync(Employee, AbsenceTypes.Vacation)).ToArray());
        Assert.Equal(1.0m, await UsedAsync(2026));
        var revalued = await RevaluedAsync();
        Assert.Equal(2, revalued.Count);
        AssertRevalued(revalued[1], year: 2026, usedDelta: 1.0m, newFeriedage: 1.0000m, triggerEventId: withdrawn);
    }

    // ─── (b2) reinstated ───────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>Kind F (CI), AC-2.13; R-5a-151 item 7 (the recount of the reinstate route).</b> The custom of fact (a) is created for Thursday 24 December
    /// 2026 and withdrawn from that day (200): the day is an ordinary working day again, so the use is back at <b>1.0000</b> and the year's
    /// <c>used</c> at <b>1.0</b> (the premise). The custom is then reinstated from Thursday 24 December 2026 (201, a new row, the same whole-day paid
    /// day off given to all): the day is a paid day off again, so the vacation has nothing left to take. Expected, from the spec: the use re-derives
    /// <b>1.0000 to 0</b>, <c>used</c> falls by 1.0 to <b>0</b>, through <b>one more</b> <c>EntitlementBalanceRevalued</c> (three in all: the create's,
    /// the withdraw's, this one) with <c>TriggerKind</c> <c>CUSTOMARY_DAY_CHANGE</c>, <c>usedDelta</c> <b>-1.0</b>, the one replacement 0, and
    /// <c>TriggeringProfileEventId</c> the id of the reinstate's own <c>REINSTATED</c> <c>CustomaryDayChanged</c> event (carried by the new row's id).
    /// <para><b>Red conditions (F).</b> A reinstate that re-derives nothing leaves 1.0000 and 1.0 and writes no third event: mutation
    /// <c>15051-T/L-1</c> (the customs writer skips the re-derivation) and the base before TASK-15051 give that. A reinstate that re-derived the day
    /// but named the wrong event fails the trigger assertion.</para>
    /// </summary>
    [Fact]
    public async Task ReinstatingTheWithdrawnCustom_TakesTheUseBackToZero()
    {
        using var admin = AdminAt(PublishClock);
        await ArrangeVacationOn24DecemberAsync();
        var (customId, _) = await CreateWholeDayCustomAsync(admin, Dec24.ToString("yyyy-MM-dd"), "2026-01-01");
        using var withdraw = await admin.PostAsJsonAsync($"/api/config/{OrgId}/customary-days/{customId}/withdraw", new { validTo = "2026-12-24" });
        await AssertStatusAsync(withdraw, HttpStatusCode.OK, "the withdraw");
        Assert.Equal(new[] { (Dec24, (decimal?)1.0000m) }, (await StoredUseAsync(Employee, AbsenceTypes.Vacation)).ToArray()); // premise: counted 1.0000 again
        Assert.Equal(1.0m, await UsedAsync(2026));

        using var rsp = await admin.PostAsJsonAsync($"/api/config/{OrgId}/customary-days/{customId}/reinstate", new { validFrom = "2026-12-24" });
        var text = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.Created, $"the reinstate should answer 201, got {(int)rsp.StatusCode}: {text}");
        var reinstatedId = JsonSerializer.Deserialize<JsonElement>(text).GetProperty("customId").GetGuid();

        var reinstated = await CustomEventIdAsync(reinstatedId, "REINSTATED");
        Assert.Equal(new[] { (Dec24, (decimal?)0m) }, (await StoredUseAsync(Employee, AbsenceTypes.Vacation)).ToArray());
        Assert.Equal(0m, await UsedAsync(2026));
        var revalued = await RevaluedAsync();
        Assert.Equal(3, revalued.Count);
        AssertRevalued(revalued[2], year: 2026, usedDelta: -1.0m, newFeriedage: 0m, triggerEventId: reinstated);
    }

    // ─── (c) voided ────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>Kind F (CI), AC-2.13 (c); R-D24's void reach.</b> A custom for 24 December 2026 that has not started (valid from Tuesday 1 December
    /// 2026; the host's clock is 6 July 2026) is created over the booked vacation (use 0, as in (a)), then voided (200): the use returns
    /// to <b>1.0000</b>, <c>used</c> to <b>1.0</b>, through a second <c>EntitlementBalanceRevalued</c> (<c>CUSTOMARY_DAY_CHANGE</c>,
    /// <c>usedDelta</c> +1.0, naming the write's own <c>VOIDED</c> event). The void reaches only the custom's own day.
    /// <para><b>Red conditions (F).</b> A void that re-derives nothing leaves 0 (mutation <c>15051-T/L-1</c> and the base).</para>
    /// </summary>
    [Fact]
    public async Task VoidingANotYetStartedCustom_BringsTheUseBackToOne()
    {
        using var admin = AdminAt(PublishClock);
        await ArrangeVacationOn24DecemberAsync();
        var (customId, _) = await CreateWholeDayCustomAsync(admin, Dec24.ToString("yyyy-MM-dd"), "2026-12-01");
        Assert.Equal(new[] { (Dec24, (decimal?)0m) }, (await StoredUseAsync(Employee, AbsenceTypes.Vacation)).ToArray()); // premise: counted 0

        using var rsp = await admin.PostAsync($"/api/config/{OrgId}/customary-days/{customId}/void", content: null);
        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the void");

        var voided = await CustomEventIdAsync(customId, "VOIDED");
        Assert.Equal(new[] { (Dec24, (decimal?)1.0000m) }, (await StoredUseAsync(Employee, AbsenceTypes.Vacation)).ToArray());
        Assert.Equal(1.0m, await UsedAsync(2026));
        var revalued = await RevaluedAsync();
        Assert.Equal(2, revalued.Count);
        AssertRevalued(revalued[1], year: 2026, usedDelta: 1.0m, newFeriedage: 1.0000m, triggerEventId: voided);
    }

    // ─── (d) the office-hours change ───────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>Kind R on the merge base (CI), AC-2.13 (d); cut 4 is not taken.</b> A 3.70 h <c>VACATION</c> is booked on Monday 1 June 2026
    /// (stored 3.70 / 7.40 = <b>0.5000</b>, the year 2025's <c>used</c> 0.5000; the premise). The organisation's HK profile (OK26) then sets
    /// the credit basis <c>OFFICE_HOURS</c> with a Monday window 08:00-14:00 (360 minutes = <b>6.00 h</b>), effective Monday 4 May 2026,
    /// before the booked day, through the profile writer (200). The use re-derives to 3.70 / 6.00 = 0.61666... = <b>0.6167</b> (four
    /// decimals, away from zero) and <c>used</c> to 0.6167, through one <c>EntitlementBalanceRevalued</c> (<c>CONFIG_PUBLISHED</c>,
    /// <c>usedDelta</c> 0.6167 - 0.5000 = <b>0.1167</b>).
    /// <para><b>Which of the two this proves.</b> Both halves of the chain, end to end: the local-profile writer's re-derivation
    /// (TASK-15004), reading the planned figure the office-hours basis gives (TASK-15050's). It is <b>not</b> TASK-15051's code (the
    /// profile writer re-derived before this task), so it is kind R on the merge base; it was F before TASK-15050 (the planned day
    /// stayed 7.40 h and nothing changed).</para>
    /// <para><b>Red conditions (R).</b> A profile writer that did not re-derive, or a planned day that ignored the window, leaves 0.5000
    /// and no event.</para>
    /// </summary>
    [Fact]
    public async Task OfficeHoursBasisFromBeforeTheDay_RederivesAThreeSevenVacationToSixTwentyTwoHundredths()
    {
        using var admin = AdminAt(PublishClock);
        await SeedEmployeeAsync(Employee, OrgId, "HK");
        await SeedStoredAbsenceAsync(Employee, new DateOnly(2026, 6, 1), AbsenceTypes.Vacation, 3.7m, feriedage: 0.5m);
        await SeedVacationBalanceAsync(Employee, used: 0.5m); // holiday year 2025, which holds 1 June 2026
        Assert.Equal(new[] { (new DateOnly(2026, 6, 1), (decimal?)0.5000m) }, (await StoredUseAsync(Employee, AbsenceTypes.Vacation)).ToArray());

        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/config/{OrgId}/profile/HK/{Ok26}")
        {
            Content = JsonContent.Create(new
            {
                effectiveFrom = "2026-05-04",
                officeHoursMonStart = "08:00:00",
                officeHoursMonEnd = "14:00:00",
                paidAbsenceCreditBasis = "OFFICE_HOURS",
            }),
        };
        request.Headers.TryAddWithoutValidation("If-None-Match", "*");
        using var rsp = await admin.SendAsync(request);
        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the profile save");

        Assert.Equal(new[] { (new DateOnly(2026, 6, 1), (decimal?)0.6167m) }, (await StoredUseAsync(Employee, AbsenceTypes.Vacation)).ToArray());
        Assert.Equal(0.6167m, await UsedAsync(2025));
        var p = Assert.Single(await RevaluedAsync());
        Assert.Multiple(
            () => Assert.Equal("CONFIG_PUBLISHED", p.GetProperty("triggerKind").GetString()),
            () => Assert.Equal(2025, p.GetProperty("entitlementYear").GetInt32()),
            () => Assert.Equal(0.1167m, p.GetProperty("usedDelta").GetDecimal()),
            () => Assert.Equal(0.6167m, p.GetProperty("replacements").EnumerateArray().Single().GetProperty("newFeriedage").GetDecimal()));
    }

    // ─── helpers ───────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// An HK full-timer of STY01 with a 7.40 h <c>VACATION</c> stored on Thursday 24 December 2026 at 1.0000 (the row a save at the 37-hour
    /// norm writes) and the holiday year 2026's balance at <c>used</c> 1.0 (by SQL; see the class remark). The premise is asserted.
    /// </summary>
    private async Task ArrangeVacationOn24DecemberAsync()
    {
        await SeedEmployeeAsync(Employee, OrgId, "HK");
        await SeedStoredAbsenceAsync(Employee, Dec24, AbsenceTypes.Vacation, 7.4m, feriedage: 1.0000m);
        await ExecAsync(
            """
            INSERT INTO entitlement_balances (employee_id, entitlement_type, entitlement_year, total_quota, used)
            VALUES (@emp, 'VACATION', 2026, 25, 1.0)
            """, ("emp", Employee));
        Assert.Equal(new[] { (Dec24, (decimal?)1.0000m) }, (await StoredUseAsync(Employee, AbsenceTypes.Vacation)).ToArray());
        Assert.Equal(1.0m, await UsedAsync(2026));
    }

    /// <summary>A whole-day paid day off given to all on <paramref name="singleDate"/>, valid from <paramref name="validFrom"/>, through the customs writer; asserts 201.</summary>
    private static async Task<(Guid CustomId, JsonElement Body)> CreateWholeDayCustomAsync(HttpClient admin, string singleDate, string validFrom)
    {
        using var rsp = await admin.PostAsJsonAsync($"/api/config/{OrgId}/customary-days", new
        {
            singleDate, kind = "PAID_DAY_OFF", part = "WHOLE_DAY", paidMode = "GIVEN_TO_ALL", validFrom,
        });
        var text = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.Created, $"the customary-day create should answer 201, got {(int)rsp.StatusCode}: {text}");
        var json = JsonSerializer.Deserialize<JsonElement>(text);
        return (json.GetProperty("customId").GetGuid(), json);
    }

    private static async Task AssertStatusAsync(HttpResponseMessage rsp, HttpStatusCode expected, string what)
    {
        var text = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == expected, $"{what} should answer {(int)expected}, got {(int)rsp.StatusCode}: {text}");
    }

    /// <summary>The <c>CustomaryDayChanged</c> event id of the write whose action is <paramref name="action"/> on <paramref name="customId"/> (exactly one).</summary>
    private async Task<Guid> CustomEventIdAsync(Guid customId, string action)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT event_id FROM outbox_events
            WHERE stream_id = @s AND event_type = 'CustomaryDayChanged'
              AND event_payload->>'customId' = @c AND event_payload->>'action' = @a
            """, conn);
        cmd.Parameters.AddWithValue("s", $"customary-days-{OrgId}");
        cmd.Parameters.AddWithValue("c", customId.ToString());
        cmd.Parameters.AddWithValue("a", action);
        var ids = new List<Guid>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            ids.Add(reader.GetGuid(0));
        return Assert.Single(ids);
    }

    /// <summary>The employee's <c>EntitlementBalanceRevalued</c> payloads, oldest first.</summary>
    private async Task<List<JsonElement>> RevaluedAsync()
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT event_payload::text FROM outbox_events WHERE stream_id = @s AND event_type = 'EntitlementBalanceRevalued' ORDER BY outbox_id", conn);
        cmd.Parameters.AddWithValue("s", $"employee-{Employee}");
        var payloads = new List<JsonElement>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            payloads.Add(JsonDocument.Parse(reader.GetString(0)).RootElement.Clone());
        return payloads;
    }

    private static void AssertRevalued(JsonElement p, int year, decimal usedDelta, decimal newFeriedage, Guid triggerEventId) =>
        Assert.Multiple(
            () => Assert.Equal("CUSTOMARY_DAY_CHANGE", p.GetProperty("triggerKind").GetString()),
            () => Assert.Equal("VACATION", p.GetProperty("entitlementType").GetString()),
            () => Assert.Equal(year, p.GetProperty("entitlementYear").GetInt32()),
            () => Assert.Equal(usedDelta, p.GetProperty("usedDelta").GetDecimal()),
            () => Assert.Equal(newFeriedage, p.GetProperty("replacements").EnumerateArray().Single().GetProperty("newFeriedage").GetDecimal()),
            () => Assert.Equal(triggerEventId, p.GetProperty("triggeringProfileEventId").GetGuid()));

    private async Task<decimal> UsedAsync(int year) => await ScalarAsync<decimal>(
        "SELECT used FROM entitlement_balances WHERE employee_id = @e AND entitlement_type = 'VACATION' AND entitlement_year = @y",
        ("e", Employee), ("y", year));

    /// <summary>
    /// December 2026 for payroll: November closed (a recorded ledger month, so December opens CHAINED at 0), November and December
    /// approved (seeded after the write, as every dated payroll fact does, so no approved month is in the writer's reach), and 7.40 h
    /// worked on every weekday except Thursday 24 December (the vacation) and Friday 25 December (Juledag, a holiday).
    /// </summary>
    private async Task SeedDecemberPayrollWorldAsync()
    {
        await FlexLedgerSeed.SeedAsync(ConnectionString, Employee, Nov01, closing: 0m);
        await SeedApprovedMonthAsync(Employee, OrgId, "HK", Ok26, Nov01, Nov30);
        await SeedApprovedMonthAsync(Employee, OrgId, "HK", Ok26, Dec01, Dec31);
        for (var day = Dec01; day <= Dec31; day = day.AddDays(1))
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && day != Dec24 && day != new DateOnly(2026, 12, 25))
                await SeedHoursOnAsync(Employee, "HK", Ok26, day, 7.4m);
    }
}
