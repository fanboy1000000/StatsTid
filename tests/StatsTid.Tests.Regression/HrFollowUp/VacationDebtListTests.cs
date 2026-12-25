using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Security;
using static StatsTid.Tests.Regression.HrFollowUp.VacationDebtWorld;

namespace StatsTid.Tests.Regression.HrFollowUp;

/// <summary>
/// HR's list of vacation days owed from a finished vacation year,
/// <c>GET /api/hr/follow-up/vacation-debts</c> (REFINEMENT-15706-r3, criteria 1-5, 7, 8, 20, 21, 24, 25).
/// Expected numbers are worked out by hand in each test. No settlement close runs in this class
/// ("the close is off"). <para>Red on the base: the route does not exist (404 where 200 is expected).</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class VacationDebtListTests : IClassFixture<VacationDebtWorld>
{
    private readonly VacationDebtWorld _w;

    public VacationDebtListTests(VacationDebtWorld w) => _w = w;

    /// <summary>Criterion 1: recorded as hired 1 September, took 25; HR corrects the hire date to 15 October
    /// through the real PUT. Earned 17 x 0.07 + 10 x 2.08 = 21.99, so 3.01 owed, the same day.
    /// <para><b>Red:</b> the list reads settlement rows (there are none).</para></summary>
    [Fact]
    public async Task HireDateCorrection_PutsTheDebtOnTheList_WithTheCloseOff()
    {
        var org = NewOrg();
        var host = _w.At(Noon(2026, 10, 12));
        var person = await _w.PersonAsync(org, hired: new DateOnly(2025, 9, 1));
        await _w.TakenAsync(person, 2025, 25m);
        using var hr = Hr(host, org);
        Assert.Empty(Items(await ListAsync(hr), person)); // 12 whole months = 25 earned, nothing owed

        var put = new HttpRequestMessage(HttpMethod.Put, $"/api/admin/employees/{person}/employment-start-date")
        {
            Content = System.Net.Http.Json.JsonContent.Create(new { employmentStartDate = "2025-10-15" }),
        };
        put.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        using var corrected = await SendAsync(hr, put);
        await ExpectAsync(corrected, HttpStatusCode.OK);

        var item = Item(await ListAsync(hr), person);
        Assert.Equal(2025, item.GetProperty("entitlementYear").GetInt32());
        Assert.Equal("WAITING", item.GetProperty("state").GetString());
        Assert.Equal(3.01m, Number(item, "daysOwed"));
        Assert.Equal(21.99m, Number(item, "earned"));
        Assert.Equal(0m, Number(item, "broughtIn"));
        Assert.Equal(25m, Number(item, "taken"));
        Assert.Equal(0m, Number(item, "daysMovedOn"));
        Assert.Equal(0m, Number(item, "daysPaidOut"));
        Assert.Equal(42, item.GetProperty("ageDays").GetInt32()); // 31 Aug to 12 Oct: 30 + 12 days
        Assert.False(item.GetProperty("hasLeft").GetBoolean());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("decision").ValueKind);
        Assert.Equal($"Seeded {person}", item.GetProperty("employeeName").GetString());
    }

    /// <summary>Criterion 2: the year 2025/26 has no case on 30 August 2026 and one on 31 August, when August is
    /// earned; the day is Copenhagen's (30 August 22:30 UTC is already the 31st there).
    /// <para><b>Red:</b> a year counted from 30 August, from 1 September, or by the UTC day.</para></summary>
    [Theory]
    [InlineData("2026-08-30T10:00:00Z", false)]
    [InlineData("2026-08-30T22:30:00Z", true)]
    [InlineData("2026-08-31T10:00:00Z", true)]
    public async Task ACase_ExistsFrom31August(string instant, bool hasCase)
    {
        var org = NewOrg();
        var host = _w.At(DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture));
        var person = await _w.MetteAsync(org);
        using var hr = Hr(host, org);

        var rows = Items(await ListAsync(hr), person);

        if (!hasCase)
        {
            Assert.Empty(rows);
            return;
        }

        var row = Assert.Single(rows);
        Assert.Equal(3.01m, Number(row, "daysOwed"));
        Assert.Equal(0, row.GetProperty("ageDays").GetInt32()); // the year ended on the day read
    }

    /// <summary>Criterion 3: settled with 22 taken and 3 days moved on (or paid out), then the hire date is
    /// corrected: 21.99 + 0 - 22 = 0.01 owed, with no new settlement, and the row says what was moved. The
    /// stored snapshot still says 25 earned.
    /// <para><b>Red:</b> the stored snapshot is used (no debt); the moved or paid days are left out.</para></summary>
    [Theory]
    [InlineData(3, 0, 0, 3, 0)]
    [InlineData(0, 3, 0, 0, 3)]
    [InlineData(2, 0, 1, 3, 0)] // 2 moved by agreement and 1 for feriehindring: 3 moved on
    public async Task SettledYear_WorkedOutOnTodaysNumbers_AndSaysWhatWasMoved(
        int transfer, int payout, int rescued, int movedOn, int paidOut)
    {
        var org = NewOrg();
        var host = _w.At(Noon(2026, 10, 12));
        var person = await _w.PersonAsync(org, hired: new DateOnly(2025, 10, 15));
        await _w.TakenAsync(person, 2025, 22m);
        await _w.SettlementAsync(person, 2025, "YEAR_END", "SETTLED",
            transfer: transfer, payout: payout, rescued: rescued, earned: 25m, used: 22m);
        using var hr = Hr(host, org);

        var item = Item(await ListAsync(hr), person);

        Assert.Equal(0.01m, Number(item, "daysOwed"));
        Assert.Equal(movedOn, Number(item, "daysMovedOn"));
        Assert.Equal(paidOut, Number(item, "daysPaidOut"));
    }

    /// <summary>Criterion 4: settled with nothing taken; then 10 days registered (kept in
    /// <c>pending_used_delta</c>) and the hire date corrected to 1 August 2026: only August is earned, 2.08,
    /// so 10 - 2.08 = 7.92.
    /// <para><b>Red:</b> the years looked at are chosen by <c>used</c> alone.</para></summary>
    [Fact]
    public async Task DaysRegisteredAfterTheSettlement_AreSeen()
    {
        var org = NewOrg();
        var host = _w.At(Noon(2026, 10, 12));
        var person = await _w.PersonAsync(org, hired: new DateOnly(2026, 8, 1));
        await _w.TakenAsync(person, 2025, used: 0m, delta: 10m);
        await _w.SettlementAsync(person, 2025, "YEAR_END", "SETTLED", earned: 25m);
        using var hr = Hr(host, org);

        var item = Item(await ListAsync(hr), person);

        Assert.Equal(2.08m, Number(item, "earned"));
        Assert.Equal(10m, Number(item, "taken"));
        Assert.Equal(7.92m, Number(item, "daysOwed"));
    }

    /// <summary>Criterion 5: Mette's 3.01 days were claimed, then all her vacation that year becomes sick days:
    /// the row is back, "3,01 dage dengang, 0 nu".
    /// <para><b>Red:</b> a year with a decision is set aside because nothing is taken.</para></summary>
    [Fact]
    public async Task EverythingGoneAfterAClaim_ComesBackAsChanged()
    {
        var org = NewOrg();
        var host = _w.At(Noon(2026, 10, 12));
        var person = await _w.MetteAsync(org);
        using var hr = Hr(host, org);
        await DecideAsync(hr, person, 2025, "CLAIMED", 21.99m, 0m, 25m);
        await _w.TakenAsync(person, 2025, 0m);

        var item = Item(await ListAsync(hr), person);

        Assert.Equal("CHANGED", item.GetProperty("state").GetString());
        Assert.Equal(0m, Number(item, "daysOwed"));
        Assert.Equal(3.01m, Number(item.GetProperty("decision"), "daysOwed"));
    }

    /// <summary>Criterion 7: Jonas left on 15 November 2026 after taking 10 days of 2026/27: earned
    /// 2 x 2.08 + 15 x 0.07 = 5.21, so 4.79 owed. The leaving year is not on the list before it has ended.
    /// <para><b>Red:</b> the leaving year is always left out, or listed while it runs.</para></summary>
    [Theory]
    [InlineData("2027-08-30T10:00:00Z", false)]
    [InlineData("2027-08-31T10:00:00Z", true)]
    [InlineData("2027-09-01T10:00:00Z", true)]
    public async Task LeavingYear_ListedOnceItHasEnded(string instant, bool listed)
    {
        var org = NewOrg();
        var host = _w.At(DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture));
        var jonas = await _w.PersonAsync(org, hired: new DateOnly(2025, 10, 1), lastDay: new DateOnly(2026, 11, 15));
        await _w.TakenAsync(jonas, 2026, 10m);
        using var hr = Hr(host, org);

        var rows = Items(await ListAsync(hr), jonas);

        if (!listed)
        {
            Assert.Empty(rows);
            return;
        }

        var row = Assert.Single(rows);
        Assert.Equal(2026, row.GetProperty("entitlementYear").GetInt32());
        Assert.Equal(5.21m, Number(row, "earned"));
        Assert.Equal(4.79m, Number(row, "daysOwed"));
        Assert.True(row.GetProperty("hasLeft").GetBoolean());
    }

    /// <summary>Criterion 7: with an active TERMINATION row and no decision the leaving year is on the review
    /// list, not this one, whether that row is waiting or waived; reversed, it is here as waiting.
    /// <para><b>Red:</b> the case is shown twice.</para></summary>
    [Theory]
    [InlineData("PENDING_REVIEW", false)]
    [InlineData("SETTLED", false)] // waived: HR has decided there
    [InlineData("REVERSED", true)]
    public async Task LeavingYear_WithATerminationRow(string state, bool listed)
    {
        var org = NewOrg();
        var host = _w.At(Noon(2027, 9, 1));
        var jonas = await _w.PersonAsync(org, hired: new DateOnly(2025, 10, 1), lastDay: new DateOnly(2026, 11, 15));
        await _w.TakenAsync(jonas, 2026, 10m);
        await _w.SettlementAsync(jonas, 2026, "TERMINATION", state,
            forfeit: state == "SETTLED" ? 0m : 4.79m, earned: 5.21m, used: 10m);
        if (state == "SETTLED")
            await _w.ExecAsync(
                "UPDATE vacation_settlements SET review_disposition = 'WAIVED', claim_disposition_days = 4.79 " +
                "WHERE employee_id = @e", ("e", jonas));
        using var hr = Hr(host, org);

        var rows = Items(await ListAsync(hr), jonas);

        if (listed)
            Assert.Equal("WAITING", Assert.Single(rows).GetProperty("state").GetString());
        else
            Assert.Empty(rows);
    }

    /// <summary>Criterion 8: a whole year earned (25) and 25.005 taken is -0.005, no debt (half to even);
    /// 25.006 is -0.006, 0.01 owed. The decision and the employee's page say the same.
    /// <para><b>Red:</b> the rule rounded in SQL (PostgreSQL rounds the half away from zero), or repeated in a
    /// second place.</para></summary>
    [Theory]
    [InlineData("25.005", false)]
    [InlineData("25.006", true)]
    public async Task Rounding_TheSameOnListDecisionAndEmployeePage(string takenText, bool owes)
    {
        var taken = decimal.Parse(takenText, System.Globalization.CultureInfo.InvariantCulture);
        var org = NewOrg();
        var host = _w.At(Noon(2026, 10, 12));
        var person = await _w.PersonAsync(org);
        await _w.TakenAsync(person, 2025, taken);
        using var hr = Hr(host, org);

        var rows = Items(await ListAsync(hr), person);
        using var self = Contracts.S120ContractAssert.EmployeeClient(host, person, org);
        var overview = await ReadOkAsync(self, $"/api/balance/{person}/year-overview?year=2026");
        var debts = Member(overview, "vacationDebts").EnumerateArray().ToList();
        using var decided = await SendAsync(hr, Decision(person, 2025, "CLAIMED", 25m, 0m, taken));

        if (owes)
        {
            Assert.Equal(0.01m, Number(Assert.Single(rows), "daysOwed"));
            Assert.Equal(0.01m, Number(Assert.Single(debts), "daysOwed"));
            await ExpectAsync(decided, HttpStatusCode.OK);
        }
        else
        {
            Assert.Empty(rows);
            Assert.Empty(debts);
            await ExpectAsync(decided, HttpStatusCode.UnprocessableEntity); // no case
            Assert.Equal("0", await _w.DecisionCountAsync(person));
        }
    }

    /// <summary>Criterion 20: a year that cannot be worked out names the person, the year and what is missing,
    /// with no date; the others are still listed.
    /// <para><b>Red:</b> one failure empties the list (500), or the person is silently missing.</para></summary>
    [Fact]
    public async Task UnworkableYears_AreNamed_AndTheRestListed()
    {
        var org = NewOrg();
        var host = _w.At(Noon(2026, 10, 12));
        var fine = await _w.MetteAsync(org);
        var noAgreement = await _w.PersonAsync(org, prefix: "noagr");
        await _w.TakenAsync(noAgreement, 2025, 26m);
        await _w.ExecAsync("DELETE FROM user_agreement_codes WHERE user_id = @e", ("e", noAgreement));
        var noProfile = await _w.PersonAsync(org, prefix: "noprof");
        await _w.TakenAsync(noProfile, 2025, 26m);
        await _w.ExecAsync("DELETE FROM employee_profiles WHERE employee_id = @e", ("e", noProfile));
        using var hr = Hr(host, org);

        var list = await ListAsync(hr);

        Assert.Equal(("WAITING", 3.01m), StateAndDays(list, fine));
        var failed = list.GetProperty("cannotCompute").EnumerateArray().ToList();
        Assert.Equal(2, failed.Count);
        AssertCannot(failed, noAgreement, "AGREEMENT");
        AssertCannot(failed, noProfile, "PROFILE");
        Assert.Empty(Items(list, noAgreement));
        Assert.Empty(Items(list, noProfile));
    }

    /// <summary>Days are registered in a year that ended before the person was hired: nothing is missing, but the
    /// year cannot be worked out. The entry says OTHER, and the hire date stays out of it.
    /// <para><b>Red:</b> the fault is reported as a missing input.</para></summary>
    [Fact]
    public async Task HiredAfterTheYearEnded_CannotBeWorkedOut_Other()
    {
        var org = NewOrg();
        var host = _w.At(Noon(2026, 10, 12));
        var person = await _w.PersonAsync(org, hired: new DateOnly(2026, 9, 15), prefix: "late");
        await _w.TakenAsync(person, 2025, 2m);
        using var hr = Hr(host, org);

        var list = await ListAsync(hr);

        AssertCannot(list.GetProperty("cannotCompute").EnumerateArray().ToList(), person, "OTHER");
        Assert.Empty(Items(list, person));
    }

    private static void AssertCannot(List<JsonElement> failed, string person, string missing)
    {
        var entry = Assert.Single(failed, f => f.GetProperty("employeeId").GetString() == person);
        Assert.Equal(missing, entry.GetProperty("missing").GetString());
        Assert.Equal(2025, entry.GetProperty("entitlementYear").GetInt32());
        // Nothing else travels: no date, no fault text.
        Assert.Equal(
            new[] { "employeeId", "employeeName", "entitlementYear", "missing" },
            entry.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray());
    }

    /// <summary>Criterion 21: an agreement whose only vacation rules start on 1 December 2025 (after the year's
    /// start). A leaver is not valued by today's rules; a person still employed is, as the close does.
    /// <para><b>Red:</b> the reader falls back to today's rules for a leaver (the leaver is listed as a case).</para></summary>
    [Fact]
    public async Task LeaverWithNoDatedVacationRules_CannotBeWorkedOut()
    {
        var org = NewOrg();
        var host = _w.At(Noon(2026, 10, 12));
        var agreement = "VDNOCFG";
        await _w.ExecAsync(
            """
            INSERT INTO entitlement_configs (
                config_id, entitlement_type, agreement_code, ok_version, annual_quota, accrual_model,
                reset_month, carryover_max, pro_rate_by_part_time, is_per_episode, min_age, description,
                effective_from, effective_to)
            SELECT gen_random_uuid(), 'VACATION', @a, ok, 25, 'MONTHLY_ACCRUAL', 9, 5, TRUE, FALSE, NULL,
                   'VACATION VDNOCFG', DATE '2025-12-01', NULL
            FROM unnest(ARRAY['OK24','OK26']) AS ok
            """, ("a", agreement));
        var leaver = await _w.PersonAsync(org, lastDay: new DateOnly(2026, 9, 15), agreement: agreement, prefix: "gone");
        await _w.TakenAsync(leaver, 2025, 30m);
        var employed = await _w.PersonAsync(org, agreement: agreement, prefix: "here");
        await _w.TakenAsync(employed, 2025, 30m);
        using var hr = Hr(host, org);

        var list = await ListAsync(hr);

        Assert.Equal(("WAITING", 5m), StateAndDays(list, employed)); // 30 - 25, by the live rules
        Assert.Empty(Items(list, leaver));
        AssertCannot(list.GetProperty("cannotCompute").EnumerateArray().ToList(), leaver, "VACATION_RULES");
    }

    /// <summary>Criterion 24 (the list): one waiting (two of them, years apart), one changed, one claimed, and
    /// one given up whose debt is now 0: waiting and changed come first, then the oldest year, then the
    /// employee id; the closed one is not shown.
    /// <para><b>Red:</b> the decided or closed case shown first or shown at all.</para></summary>
    [Fact]
    public async Task Order_AndWhatIsListed()
    {
        var org = NewOrg();
        var host = _w.At(Noon(2026, 10, 12));
        var claimed = await _w.MetteAsync(org, "a");
        var waiting = await _w.MetteAsync(org, "b");
        var changed = await _w.MetteAsync(org, "c");
        var older = await _w.PersonAsync(org, prefix: "d");
        await _w.TakenAsync(older, 2024, 27m); // 25 earned, 2 owed
        var closed = await _w.MetteAsync(org, "e");
        using var hr = Hr(host, org);
        await DecideAsync(hr, claimed, 2025, "CLAIMED", 21.99m, 0m, 25m);
        await DecideAsync(hr, changed, 2025, "CLAIMED", 21.99m, 0m, 25m);
        await DecideAsync(hr, closed, 2025, "GIVEN_UP", 21.99m, 0m, 25m);
        await _w.TakenAsync(changed, 2025, 26m);
        await _w.HiredAsync(closed, null); // 25 earned, 25 taken: nothing owed

        var list = await ListAsync(hr);

        Assert.Equal(
            new[] { (older, "WAITING"), (waiting, "WAITING"), (changed, "CHANGED"), (claimed, "CLAIMED") },
            list.GetProperty("items").EnumerateArray()
                .Select(i => (i.GetProperty("employeeId").GetString()!, i.GetProperty("state").GetString()!))
                .ToArray());
    }

    /// <summary>Criterion 25: the latest corrections. A hire-date change on 12 October 2026 is "on" that day and
    /// the hire date is nowhere in the answer; a first hire date is no correction; of four recalculations of the
    /// year's days the three newest are shown, newest first; another year's recalculation is not.
    /// <para>The events are written as the product writes them (outbox and audit projection, one transaction),
    /// with their own time of occurrence, so no date comes from the wall clock.</para>
    /// <para><b>Red:</b> <c>on</c> holds the hire date; a first hire date is listed; more than three.</para></summary>
    [Fact]
    public async Task LatestCorrections_ThreeAtMost_NewestFirst_NoEmploymentDate()
    {
        var org = NewOrg();
        var host = _w.At(Noon(2026, 11, 2));
        var mette = await _w.MetteAsync(org);
        var firstOnly = await _w.MetteAsync(org, "first");
        var many = await _w.MetteAsync(org, "many");
        await EmitStartDateAsync(host.Services, mette, org, new DateOnly(2025, 9, 1), new DateOnly(2025, 10, 15),
            new DateTime(2026, 10, 12, 10, 0, 0, DateTimeKind.Utc));
        await EmitStartDateAsync(host.Services, firstOnly, org, null, new DateOnly(2025, 10, 15),
            new DateTime(2026, 10, 12, 10, 0, 0, DateTimeKind.Utc));
        foreach (var day in new[] { 5, 6, 7, 8 })
            await EmitRevaluedAsync(host.Services, many, org, 2025, new DateTime(2026, 10, day, 10, 0, 0, DateTimeKind.Utc));
        await EmitRevaluedAsync(host.Services, many, org, 2024, new DateTime(2026, 10, 20, 10, 0, 0, DateTimeKind.Utc));
        using var hr = Hr(host, org);

        using var response = await hr.GetAsync("/api/hr/follow-up/vacation-debts");
        await ExpectAsync(response, HttpStatusCode.OK);
        var raw = await response.Content.ReadAsStringAsync();
        var list = JsonDocument.Parse(raw).RootElement;

        Assert.Equal(new[] { ("HIRE_DATE", "2026-10-12") }, Corrections(list, mette));
        Assert.Empty(Corrections(list, firstOnly));
        Assert.Equal(
            new[] { ("DAYS_RECALCULATED", "2026-10-08"), ("DAYS_RECALCULATED", "2026-10-07"),
                    ("DAYS_RECALCULATED", "2026-10-06") },
            Corrections(list, many));
        Assert.DoesNotContain("2025-10-15", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("2025-09-01", raw, StringComparison.Ordinal);
    }

    /// <summary>A hire date corrected from one day in 2015 to another cannot have touched the year 2025/26: it is
    /// not listed, and it takes no place from the recalculations.
    /// <para><b>Red:</b> every change of the hire date is listed.</para></summary>
    [Fact]
    public async Task HireDateCorrectedBeforeTheYearBegan_IsNotListed()
    {
        var org = NewOrg();
        var host = _w.At(Noon(2026, 11, 2));
        var longAgo = await _w.PersonAsync(org, hired: new DateOnly(2015, 4, 1), prefix: "long");
        await _w.TakenAsync(longAgo, 2025, 27m); // 25 earned, 2 owed
        foreach (var day in new[] { 5, 6, 7 })
            await EmitRevaluedAsync(host.Services, longAgo, org, 2025, new DateTime(2026, 10, day, 10, 0, 0, DateTimeKind.Utc));
        await EmitStartDateAsync(host.Services, longAgo, org, new DateOnly(2015, 3, 1), new DateOnly(2015, 4, 1),
            new DateTime(2026, 10, 12, 10, 0, 0, DateTimeKind.Utc));
        using var hr = Hr(host, org);

        Assert.Equal(
            new[] { ("DAYS_RECALCULATED", "2026-10-07"), ("DAYS_RECALCULATED", "2026-10-06"),
                    ("DAYS_RECALCULATED", "2026-10-05") },
            Corrections(await ListAsync(hr), longAgo));
    }

    private static (string, string)[] Corrections(JsonElement list, string person) =>
        Item(list, person).GetProperty("corrections").EnumerateArray()
            .Select(c => (c.GetProperty("kind").GetString()!, c.GetProperty("on").GetString()!))
            .ToArray();

    private static Task EmitStartDateAsync(
        IServiceProvider services, string person, string org, DateOnly? from, DateOnly to, DateTime at) =>
        EmitAsync(services, person, org, new EmployeeEmploymentStartDateSet
        {
            EmployeeId = person,
            OldStartDate = from,
            NewStartDate = to,
            VersionBefore = 1,
            VersionAfter = 2,
            ActorId = "hr_" + org,
            ActorRole = StatsTidRoles.LocalHR,
            OccurredAt = at,
        });

    private static Task EmitRevaluedAsync(IServiceProvider services, string person, string org, int year, DateTime at) =>
        EmitAsync(services, person, org, new EntitlementBalanceRevalued
        {
            EmployeeId = person,
            EntitlementType = "VACATION",
            EntitlementYear = year,
            Replacements = Array.Empty<AbsenceFeriedageReplacement>(),
            UsedDelta = 0m,
            TriggeringProfileEventId = Guid.NewGuid(),
            ActorId = "hr_" + org,
            ActorRole = StatsTidRoles.LocalHR,
            OccurredAt = at,
        });

    /// <summary>The write every producer makes (outbox row and audit projection row in one transaction), then
    /// waits until the publisher has copied it to <c>events</c>.</summary>
    private static async Task EmitAsync<TEvent>(IServiceProvider services, string person, string org, TEvent @event)
        where TEvent : DomainEventBase
    {
        var factory = services.GetRequiredService<DbConnectionFactory>();
        await using var conn = factory.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var outboxId = await services.GetRequiredService<IOutboxEnqueue>()
            .EnqueueAndReturnIdAsync(conn, tx, $"employee-{person}", @event, default);
        var context = new AuditProjectionContext(
            ActorId: @event.ActorId!,
            ActorPrimaryOrgId: org,
            CorrelationId: null,
            OccurredAt: new DateTimeOffset(@event.OccurredAt),
            ResolvedTargetOrgId: org);
        var row = services.GetRequiredService<IAuditProjectionMapper<TEvent>>().Map(@event, context);
        await services.GetRequiredService<AuditProjectionRepository>()
            .InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, row, context, default);
        await tx.CommitAsync();

        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (true)
        {
            await using var check = new NpgsqlCommand("SELECT 1 FROM events WHERE event_id = @id", conn);
            check.Parameters.AddWithValue("id", @event.EventId);
            if (await check.ExecuteScalarAsync() is not null)
                return;
            Assert.True(DateTime.UtcNow < deadline, "the publisher did not copy the event to events");
            await Task.Delay(100);
        }
    }
}
