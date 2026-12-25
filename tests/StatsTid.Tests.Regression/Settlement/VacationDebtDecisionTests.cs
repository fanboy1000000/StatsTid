using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using StatsTid.Backend.Api.Services;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Contracts;
using StatsTid.Tests.Regression.HrFollowUp;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Outbox;
using StatsTid.Tests.Regression.TestSupport;
using static StatsTid.Tests.Regression.HrFollowUp.VacationDebtWorld;

namespace StatsTid.Tests.Regression.Settlement;

/// <summary>
/// HR's decision <c>PUT /api/vacation-debts/{employeeId}/{entitlementYear}/decision</c>
/// (REFINEMENT-15706-r3, criteria 9-16 and 23). Mette: 21.99 earned, 25 taken, 3.01 owed. Jonas: left on
/// 15 November 2026 with 10 days of 2026/27 taken and 5.21 earned, 4.79 owed.
/// <para>Red on the base: the route does not exist (404 where the expected status is named).</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class VacationDebtDecisionTests : IClassFixture<VacationDebtWorld>
{
    private static readonly DateTimeOffset Clock = Noon(2026, 10, 12);

    private readonly VacationDebtWorld _w;

    public VacationDebtDecisionTests(VacationDebtWorld w) => _w = w;

    // ═══ 9: the state table ═══

    /// <summary>Criterion 9: given up on 21.99 / 0 / 25. The same three numbers stay decided; any other number
    /// is changed, larger or smaller alike; nothing owed is no case.
    /// <para><b>Red:</b> only the days are compared (25 / 0 / 28.01 counts as decided); "given up covers any
    /// debt"; three numbers rounded when stored (the last step shows CHANGED).</para></summary>
    [Fact]
    public async Task GivenUp_IsDecidedOnlyWhileTheThreeNumbersStand()
    {
        var org = NewOrg();
        var host = _w.At(Clock);
        var person = await _w.MetteAsync(org);
        using var hr = Hr(host, org);
        await DecideAsync(hr, person, 2025, "GIVEN_UP", 21.99m, 0m, 25m);
        Assert.Equal(("GIVEN_UP", 3.01m), StateAndDays(await ListAsync(hr), person));

        await _w.HiredAsync(person, null); // the correction undone: 25 earned, 25 taken
        Assert.Empty(Items(await ListAsync(hr), person));

        await _w.HiredAsync(person, new DateOnly(2025, 10, 15)); // made again
        Assert.Equal(("GIVEN_UP", 3.01m), StateAndDays(await ListAsync(hr), person));

        await _w.TakenAsync(person, 2025, 24m);
        Assert.Equal(("CHANGED", 2.01m), StateAndDays(await ListAsync(hr), person));

        await _w.TakenAsync(person, 2025, 26m);
        Assert.Equal(("CHANGED", 4.01m), StateAndDays(await ListAsync(hr), person));

        await _w.HiredAsync(person, null); // 25 earned, 28.01 taken: 3.01 again, on other facts
        await _w.TakenAsync(person, 2025, 28.01m);
        Assert.Equal(("CHANGED", 3.01m), StateAndDays(await ListAsync(hr), person));

        await _w.HiredAsync(person, new DateOnly(2025, 10, 15));
        await _w.TakenAsync(person, 2025, 25m);
        Assert.Equal(("GIVEN_UP", 3.01m), StateAndDays(await ListAsync(hr), person));
    }

    /// <summary>Criterion 9 and 10: a claim whose debt becomes 0 is changed ("the claim must be withdrawn"),
    /// only "withdrawn" is then possible, a withdrawn claim at 0 stays listed as withdrawn, and a new debt, even
    /// of the same size, is changed.
    /// <para><b>Red:</b> a withdrawn claim covers a later debt.</para></summary>
    [Fact]
    public async Task ClaimThenNothingOwed_IsWithdrawn_AndAWithdrawnClaimCoversNoLaterDebt()
    {
        var org = NewOrg();
        var host = _w.At(Clock);
        var person = await _w.MetteAsync(org);
        using var hr = Hr(host, org);
        await DecideAsync(hr, person, 2025, "CLAIMED", 21.99m, 0m, 25m);
        Assert.Equal(("CLAIMED", 3.01m), StateAndDays(await ListAsync(hr), person));
        await _w.HiredAsync(person, null);
        Assert.Equal(("CHANGED", 0m), StateAndDays(await ListAsync(hr), person));

        foreach (var outcome in new[] { "CLAIMED", "GIVEN_UP" })
        {
            using var refused = await SendAsync(hr, Decision(person, 2025, outcome, 25m, 0m, 25m, version: 1));
            await ExpectAsync(refused, HttpStatusCode.UnprocessableEntity);
        }

        await DecideAsync(hr, person, 2025, "WITHDRAWN", 25m, 0m, 25m, version: 1);
        var item = Item(await ListAsync(hr), person);
        Assert.Equal("WITHDRAWN", item.GetProperty("state").GetString());
        Assert.Equal(0m, Number(item.GetProperty("decision"), "daysOwed"));
        Assert.Equal(2, item.GetProperty("decision").GetProperty("version").GetInt64());

        await _w.HiredAsync(person, new DateOnly(2025, 10, 15));
        Assert.Equal(("CHANGED", 3.01m), StateAndDays(await ListAsync(hr), person));
    }

    /// <summary>A withdrawal keeps the claim's cause.
    /// <para><b>Red:</b> the stored cause is replaced.</para></summary>
    [Fact]
    public async Task Withdrawal_WithAnotherCause_422_NothingStored()
    {
        var org = NewOrg();
        var host = _w.At(Clock);
        var person = await _w.MetteAsync(org);
        using var hr = Hr(host, org);
        await DecideAsync(hr, person, 2025, "CLAIMED", 21.99m, 0m, 25m);
        await _w.HiredAsync(person, null); // nothing owed now

        using var refused = await SendAsync(
            hr, Decision(person, 2025, "WITHDRAWN", 25m, 0m, 25m, version: 1, cause: "AGREED_ADVANCE"));

        await ExpectAsync(refused, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("CLAIMED|ERROR_OR_CORRECTION|1", await _w.ScalarAsync(
            "SELECT outcome || '|' || cause || '|' || version FROM vacation_debt_decisions WHERE employee_id = @e",
            ("e", person)));
    }

    /// <summary>A withdrawn claim cannot be withdrawn again.
    /// <para><b>Red:</b> the second withdrawal is stored over the first.</para></summary>
    [Fact]
    public async Task Withdrawal_OfAWithdrawnClaim_422_NothingStored()
    {
        var org = NewOrg();
        var host = _w.At(Clock);
        var person = await _w.MetteAsync(org);
        using var hr = Hr(host, org);
        await DecideAsync(hr, person, 2025, "CLAIMED", 21.99m, 0m, 25m);
        await _w.HiredAsync(person, null); // nothing owed now
        await DecideAsync(hr, person, 2025, "WITHDRAWN", 25m, 0m, 25m, version: 1);

        using var refused = await SendAsync(
            hr, Decision(person, 2025, "WITHDRAWN", 25m, 0m, 25m, version: 2, reason: "igen"));

        await ExpectAsync(refused, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("besluttet af HR|2", await _w.ScalarAsync(
            "SELECT reason || '|' || version FROM vacation_debt_decisions WHERE employee_id = @e", ("e", person)));
    }

    /// <summary>The reason may be 1,000 characters, as the other reasons in the system.
    /// <para><b>Red:</b> no limit.</para></summary>
    [Theory]
    [InlineData(1000, HttpStatusCode.OK, "1")]
    [InlineData(1001, HttpStatusCode.UnprocessableEntity, "0")]
    public async Task Reason_AtMost1000Characters(int length, HttpStatusCode expected, string stored)
    {
        var org = NewOrg();
        var host = _w.At(Clock);
        var person = await _w.MetteAsync(org);
        using var hr = Hr(host, org);

        using var response = await SendAsync(
            hr, Decision(person, 2025, "CLAIMED", 21.99m, 0m, 25m, reason: new string('x', length)));

        await ExpectAsync(response, expected);
        Assert.Equal(stored, await _w.DecisionCountAsync(person));
    }

    // ═══ 10: which decision is possible ═══

    /// <summary>Criterion 10: with a debt "withdrawn" is refused; a blank reason or an unknown cause or outcome is
    /// refused; nothing is stored.
    /// <para><b>Red:</b> the check is only on the page.</para></summary>
    [Theory]
    [InlineData("WITHDRAWN", "ERROR_OR_CORRECTION", "besluttet")]
    [InlineData("CLAIMED", "ERROR_OR_CORRECTION", "   ")]
    [InlineData("CLAIMED", "ERROR_OR_CORRECTION", "\t\n")]
    [InlineData("CLAIMED", "SOMETHING_ELSE", "besluttet")]
    [InlineData("WAIVED", "ERROR_OR_CORRECTION", "besluttet")]
    public async Task WithADebt_RefusedDecisions_StoreNothing(string outcome, string cause, string reason)
    {
        var org = NewOrg();
        var host = _w.At(Clock);
        var person = await _w.MetteAsync(org);
        using var hr = Hr(host, org);

        using var refused = await SendAsync(
            hr, Decision(person, 2025, outcome, 21.99m, 0m, 25m, cause: cause, reason: reason));

        await ExpectAsync(refused, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("0", await _w.DecisionCountAsync(person));
    }

    /// <summary>Criterion 10: nothing owed and no claim made: any decision is refused (there is no case).
    /// The same for a year that has not ended.</summary>
    [Theory]
    [InlineData("CLAIMED", 2025)]
    [InlineData("GIVEN_UP", 2025)]
    [InlineData("WITHDRAWN", 2025)]
    [InlineData("CLAIMED", 2026)]
    public async Task NoCase_AnyDecisionIsRefused(string outcome, int year)
    {
        var org = NewOrg();
        var host = _w.At(Clock);
        var person = await _w.PersonAsync(org);
        await _w.TakenAsync(person, year, year == 2026 ? 30m : 25m);
        using var hr = Hr(host, org);

        using var refused = await SendAsync(hr, Decision(person, year, outcome, 25m, 0m, year == 2026 ? 30m : 25m));

        await ExpectAsync(refused, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("0", await _w.DecisionCountAsync(person));
    }

    // ═══ 11: numbers and version checked under the lock ═══

    /// <summary>Criterion 11: the number sent is stale: 409 with code NUMBERS_CHANGED and the new days owed
    /// (26 - 21.99 = 4.01); nothing is stored.</summary>
    [Theory]
    [InlineData("21.00", "0", "25")] // earned
    [InlineData("21.99", "1", "25")] // brought in
    [InlineData("21.99", "0", "26")] // taken
    public async Task StaleNumbers_409_NumbersChanged(string earned, string broughtIn, string taken)
    {
        var org = NewOrg();
        var host = _w.At(Clock);
        var person = await _w.MetteAsync(org);
        using var hr = Hr(host, org);

        using var refused = await SendAsync(hr, Decision(person, 2025, "CLAIMED", Dec(earned), Dec(broughtIn), Dec(taken)));

        await ExpectAsync(refused, HttpStatusCode.Conflict);
        var body = await refused.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("NUMBERS_CHANGED", body.GetProperty("code").GetString());
        Assert.Equal(3.01m, Number(body, "daysOwed"));
        Assert.Equal("0", await _w.DecisionCountAsync(person));
    }

    /// <summary>Criterion 11: the numbers change while the request waits for the person's lock: 409, nothing
    /// stored.
    /// <para><b>Red:</b> the numbers are read before the lock (200, stored on the old numbers).</para></summary>
    [Fact]
    public async Task NumbersChangedWhileWaitingForTheLock_409_NothingStored()
    {
        var org = NewOrg();
        var host = _w.At(Clock);
        var person = await _w.MetteAsync(org);
        using var hr = Hr(host, org);

        var responses = await WhileHoldingTheLockAsync(
            person,
            async () => await _w.TakenAsync(person, 2025, 26m),
            () => SendAsync(hr, Decision(person, 2025, "CLAIMED", 21.99m, 0m, 25m)));

        await ExpectAsync(responses[0], HttpStatusCode.Conflict);
        Assert.Equal("0", await _w.DecisionCountAsync(person));
    }

    /// <summary>Criterion 11: two first decisions at once: one is stored, the other gets 412.
    /// <para><b>Red:</b> the version is read before the lock (the second insert fails on the primary key).</para></summary>
    [Fact]
    public async Task TwoAtOnce_OneStored_TheOther412()
    {
        var org = NewOrg();
        var host = _w.At(Clock);
        var person = await _w.MetteAsync(org);
        using var first = Hr(host, org, "hr_one");
        using var second = Hr(host, org, "hr_two");

        var responses = await WhileHoldingTheLockAsync(
            person,
            () => Task.CompletedTask,
            () => SendAsync(first, Decision(person, 2025, "CLAIMED", 21.99m, 0m, 25m)),
            () => SendAsync(second, Decision(person, 2025, "GIVEN_UP", 21.99m, 0m, 25m)));

        Assert.Equal(
            new[] { HttpStatusCode.OK, HttpStatusCode.PreconditionFailed },
            responses.Select(r => r.StatusCode).Order().ToArray());
        Assert.Equal("1", await _w.DecisionCountAsync(person));
    }

    /// <summary>Criterion 11: a second first-time decision and a stale version both get 412.</summary>
    [Fact]
    public async Task WrongVersion_412()
    {
        var org = NewOrg();
        var host = _w.At(Clock);
        var person = await _w.MetteAsync(org);
        using var hr = Hr(host, org);
        using var created = await SendAsync(hr, Decision(person, 2025, "CLAIMED", 21.99m, 0m, 25m));
        await ExpectAsync(created, HttpStatusCode.OK);
        Assert.Equal("\"1\"", created.Headers.ETag?.Tag);

        using var again = await SendAsync(hr, Decision(person, 2025, "GIVEN_UP", 21.99m, 0m, 25m));
        await ExpectAsync(again, HttpStatusCode.PreconditionFailed);
        using var stale = await SendAsync(hr, Decision(person, 2025, "GIVEN_UP", 21.99m, 0m, 25m, version: 7));
        await ExpectAsync(stale, HttpStatusCode.PreconditionFailed);

        Assert.Equal("CLAIMED", await _w.ScalarAsync(
            "SELECT outcome FROM vacation_debt_decisions WHERE employee_id = @e", ("e", person)));
    }

    /// <summary>Criterion 11: a missing, doubled or malformed version header: 428, nothing stored.</summary>
    [Theory]
    [InlineData(null, null)]
    [InlineData("\"1\"", "*")]
    [InlineData("abc", null)]
    [InlineData(null, "\"1\"")]
    public async Task BadVersionHeader_428(string? ifMatch, string? ifNoneMatch)
    {
        var org = NewOrg();
        var host = _w.At(Clock);
        var person = await _w.MetteAsync(org);
        using var hr = Hr(host, org);
        var request = Decision(person, 2025, "CLAIMED", 21.99m, 0m, 25m);
        request.Headers.Remove("If-None-Match");
        if (ifMatch is not null)
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        if (ifNoneMatch is not null)
            request.Headers.TryAddWithoutValidation("If-None-Match", ifNoneMatch);

        using var refused = await SendAsync(hr, request);

        await ExpectAsync(refused, HttpStatusCode.PreconditionRequired);
        Assert.Equal("0", await _w.DecisionCountAsync(person));
    }

    // ═══ 12-13: who may decide ═══

    /// <summary>Criterion 12: one's own case, HR of another organisation, a leader, and HR in A who is leader in
    /// B for somebody in B: 403, nothing stored.
    /// <para><b>Red:</b> the check follows the role and not the scope; one's own case is let through.</para></summary>
    [Theory]
    [InlineData("own")]
    [InlineData("otherHr")]
    [InlineData("leader")]
    [InlineData("hrAleaderB")]
    public async Task NotAllowedToDecide_403_NothingStored(string who)
    {
        var org = NewOrg();
        var other = NewOrg();
        var host = _w.At(Clock);
        var person = await _w.MetteAsync(org);
        await _w.PersonAsync(other); // the other organisation exists
        using var client = who switch
        {
            "own" => Hr(host, org, person),
            "otherHr" => Hr(host, other),
            "leader" => S120ContractAssert.LeaderClient(host, "leader_" + org, org),
            _ => S120ContractAssert.ActorClient(
                host, "mixed_" + org, StatsTidRoles.LocalHR, other,
                new RoleScope(StatsTidRoles.LocalHR, other, "ORG_ONLY"),
                new RoleScope(StatsTidRoles.LocalLeader, org, "ORG_ONLY")),
        };

        using var refused = await SendAsync(client, Decision(person, 2025, "GIVEN_UP", 21.99m, 0m, 25m));

        await ExpectAsync(refused, HttpStatusCode.Forbidden);
        Assert.Equal("0", await _w.DecisionCountAsync(person));
    }

    /// <summary>An unknown person gets the scope check's 403, like somebody outside the caller's organisations, so
    /// the answer does not tell whether the person exists.
    /// <para><b>Red:</b> another answer than the 403.</para></summary>
    [Fact]
    public async Task UnknownPerson_403_NothingStored()
    {
        var org = NewOrg();
        var host = _w.At(Clock);
        await _w.PersonAsync(org); // the organisation exists
        using var hr = Hr(host, org);

        using var refused = await SendAsync(hr, Decision("nobody_" + org, 2025, "GIVEN_UP", 21.99m, 0m, 25m));

        await ExpectAsync(refused, HttpStatusCode.Forbidden);
        Assert.Equal("0", await _w.DecisionCountAsync("nobody_" + org));
    }

    /// <summary>Criterion 12: HR without a LocalHR scope has no list either (403), and a leaver is decided by HR
    /// while the row says the person has left, with no date.</summary>
    [Fact]
    public async Task Leaver_HrDecides_RowSaysLeft_WithoutADate()
    {
        var org = NewOrg();
        var host = _w.At(Noon(2027, 9, 1));
        var jonas = await _w.PersonAsync(org, hired: new DateOnly(2025, 10, 1), lastDay: new DateOnly(2026, 11, 15));
        await _w.TakenAsync(jonas, 2026, 10m);
        using var leader = S120ContractAssert.LeaderClient(host, "leader_" + org, org);
        using var listed = await leader.GetAsync("/api/hr/follow-up/vacation-debts");
        await ExpectAsync(listed, HttpStatusCode.Forbidden);

        using var hr = Hr(host, org);
        await DecideAsync(hr, jonas, 2026, "CLAIMED", 5.21m, 0m, 10m);
        using var response = await hr.GetAsync("/api/hr/follow-up/vacation-debts");
        await ExpectAsync(response, HttpStatusCode.OK);
        var raw = await response.Content.ReadAsStringAsync();
        var item = Item(JsonDocument.Parse(raw).RootElement, jonas);
        Assert.True(item.GetProperty("hasLeft").GetBoolean());
        Assert.DoesNotContain("2026-11-15", raw, StringComparison.Ordinal);
    }

    /// <summary>Criterion 13: after a move, the new organisation's HR sees case and decision, the old one does
    /// not and may not change it.
    /// <para><b>Red:</b> the scope is taken from the organisation at the decision.</para></summary>
    [Fact]
    public async Task AfterAMove_TheNewHrSeesCaseAndDecision_TheOldDoesNot()
    {
        var oldOrg = NewOrg();
        var newOrg = NewOrg();
        var host = _w.At(Clock);
        var person = await _w.MetteAsync(oldOrg);
        await _w.PersonAsync(newOrg);
        using var oldHr = Hr(host, oldOrg);
        using var newHr = Hr(host, newOrg);
        await DecideAsync(oldHr, person, 2025, "CLAIMED", 21.99m, 0m, 25m);

        await _w.ExecAsync("UPDATE users SET primary_org_id = @o WHERE user_id = @e", ("o", newOrg), ("e", person));
        await _w.ExecAsync("UPDATE user_organisations SET org_id = @o WHERE user_id = @e", ("o", newOrg), ("e", person));

        var item = Item(await ListAsync(newHr), person);
        Assert.Equal("CLAIMED", item.GetProperty("state").GetString());
        Assert.Equal(3.01m, Number(item.GetProperty("decision"), "daysOwed"));
        Assert.Empty(Items(await ListAsync(oldHr), person));
        using var refused = await SendAsync(oldHr, Decision(person, 2025, "GIVEN_UP", 21.99m, 0m, 25m, version: 1));
        await ExpectAsync(refused, HttpStatusCode.Forbidden);
    }

    // ═══ 14-16: what a decision is made of ═══

    /// <summary>Criterion 14: reversing the settlement leaves case and decision unchanged.</summary>
    [Fact]
    public async Task SettlementReversed_CaseAndDecisionUnchanged()
    {
        var org = NewOrg();
        var host = _w.At(Clock);
        var person = await _w.MetteAsync(org);
        await _w.SettlementAsync(person, 2025, "YEAR_END", "SETTLED", used: 25m, earned: 25m);
        using var hr = Hr(host, org);
        await DecideAsync(hr, person, 2025, "CLAIMED", 21.99m, 0m, 25m);
        var before = Item(await ListAsync(hr), person).GetRawText();

        await _w.ExecAsync("UPDATE vacation_settlements SET settlement_state = 'REVERSED' WHERE employee_id = @e", ("e", person));

        Assert.Equal(before, Item(await ListAsync(hr), person).GetRawText());
    }

    /// <summary>Criterion 15: a decision writes its row, an audit row, one event and one audit projection; a
    /// correction keeps both versions; the reason is in neither event nor projection.
    /// <para><b>Red:</b> the reason added to the event; the audit row left out.</para></summary>
    [Fact]
    public async Task Decision_WritesAllFour_ReasonStaysInTheTables()
    {
        var org = NewOrg();
        var host = _w.At(Clock);
        var person = await _w.MetteAsync(org);
        using var hr = Hr(host, org);
        await DecideAsync(hr, person, 2025, "CLAIMED", 21.99m, 0m, 25m, reason: "hemmelig-begrundelse-1");
        await DecideAsync(hr, person, 2025, "GIVEN_UP", 21.99m, 0m, 25m, version: 1,
            cause: "AGREED_ADVANCE", reason: "hemmelig-begrundelse-2");

        Assert.Equal("GIVEN_UP|AGREED_ADVANCE|hemmelig-begrundelse-2|2", await _w.ScalarAsync(
            "SELECT concat_ws('|', outcome, cause, reason, version) FROM vacation_debt_decisions WHERE employee_id = @e",
            ("e", person)));
        Assert.Equal("2026-10-12 10:00:00+00", await _w.ScalarAsync(
            "SELECT to_char(decided_at AT TIME ZONE 'UTC', 'YYYY-MM-DD HH24:MI:SS') || '+00' " +
            "FROM vacation_debt_decisions WHERE employee_id = @e", ("e", person)));
        Assert.Equal("CREATED:hemmelig-begrundelse-1,UPDATED:hemmelig-begrundelse-2", await _w.ScalarAsync(
            "SELECT string_agg(action || ':' || (new_data->>'reason'), ',' ORDER BY audit_id) " +
            "FROM vacation_debt_decision_audit WHERE employee_id = @e", ("e", person)));
        Assert.Equal("2", await _w.ScalarAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = 'employee-' || @e AND event_type = 'VacationDebtDecided'",
            ("e", person)));
        Assert.Equal("2", await _w.ScalarAsync(
            "SELECT COUNT(*) FROM audit_projection WHERE target_resource_id = @e AND event_type = 'VacationDebtDecided'",
            ("e", person)));
        Assert.Equal("0", await _w.ScalarAsync(
            "SELECT (SELECT COUNT(*) FROM outbox_events WHERE stream_id = 'employee-' || @e " +
            "AND event_payload::text LIKE '%hemmelig%') + (SELECT COUNT(*) FROM audit_projection " +
            "WHERE target_resource_id = @e AND details::text LIKE '%hemmelig%')", ("e", person)));
        using var payload = JsonDocument.Parse(await _w.ScalarAsync(
            "SELECT event_payload FROM outbox_events WHERE stream_id = 'employee-' || @e " +
            "AND event_type = 'VacationDebtDecided' ORDER BY outbox_id DESC LIMIT 1", ("e", person)));
        Assert.Equal("GIVEN_UP", payload.RootElement.GetProperty("outcome").GetString());
        Assert.Equal("AGREED_ADVANCE", payload.RootElement.GetProperty("cause").GetString());
        Assert.Equal(2025, payload.RootElement.GetProperty("entitlementYear").GetInt32());
        Assert.Equal(3.01m, Number(payload.RootElement, "daysOwed"));
    }

    /// <summary>Criterion 15: the event cannot be queued: nothing is stored at all.
    /// <para><b>Red:</b> the event is queued outside the transaction (row or audit left behind).</para></summary>
    [Fact]
    public async Task OutboxFails_NothingStored()
    {
        var org = NewOrg();
        var host = _w.At(Clock);
        var person = await _w.MetteAsync(org);
        using var throwing = host.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.RemoveAll<IOutboxEnqueue>();
            services.AddSingleton<IOutboxEnqueue>(new ForcedRollbackHarness.ThrowingOutboxEnqueue());
        }));
        using var hr = Hr(throwing, org);

        HttpStatusCode? status = null;
        try
        {
            using var response = await SendAsync(hr, Decision(person, 2025, "CLAIMED", 21.99m, 0m, 25m));
            status = response.StatusCode;
        }
        catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException)
        {
            // the test server rethrows an unhandled fault
        }

        Assert.True(status is null || (int)status >= 500, $"expected a server fault, got {(int?)status}");
        Assert.Equal("0|0|0", await _w.ScalarAsync(
            "SELECT concat_ws('|', (SELECT COUNT(*) FROM vacation_debt_decisions WHERE employee_id = @e), " +
            "(SELECT COUNT(*) FROM vacation_debt_decision_audit WHERE employee_id = @e), " +
            "(SELECT COUNT(*) FROM audit_projection WHERE target_resource_id = @e))", ("e", person)));
    }

    /// <summary>Criterion 16: after a decision the balance (next year's days brought in too), settlement rows,
    /// pay lines and every other event are unchanged.
    /// <para><b>Red:</b> StatsTid moves or deducts.</para></summary>
    [Fact]
    public async Task Decisions_MoveNoDaysAndDeductNoPay()
    {
        var org = NewOrg();
        var host = _w.At(Clock);
        var person = await _w.MetteAsync(org);
        await _w.TakenAsync(person, 2026, 0m, broughtIn: 0m);
        await _w.SettlementAsync(person, 2025, "YEAR_END", "SETTLED", used: 25m);
        const string snapshot =
            "SELECT concat_ws(' # ', " +
            "(SELECT string_agg(concat_ws(',', entitlement_year, used, planned, carryover_in, pending_used_delta), ';' " +
            "   ORDER BY entitlement_year) FROM entitlement_balances WHERE employee_id = @e), " +
            "(SELECT string_agg(concat_ws(',', sequence, settlement_state, transfer_days, payout_days, forfeit_days, version), ';') " +
            "   FROM vacation_settlements WHERE employee_id = @e), " +
            "(SELECT COUNT(*) FROM settlement_export_lines WHERE employee_id = @e), " +
            "(SELECT COUNT(*) FROM outbox_events WHERE stream_id = 'employee-' || @e AND event_type <> 'VacationDebtDecided'))";
        var before = await _w.ScalarAsync(snapshot, ("e", person));
        using var hr = Hr(host, org);

        await DecideAsync(hr, person, 2025, "CLAIMED", 21.99m, 0m, 25m);
        await DecideAsync(hr, person, 2025, "GIVEN_UP", 21.99m, 0m, 25m, version: 1);

        Assert.Equal(before, await _w.ScalarAsync(snapshot, ("e", person)));
    }

    // ═══ 23: the hand-over between the two lists ═══

    /// <summary>Criterion 23: Jonas's 4.79 days are claimed, then the year is settled again. The case stays on
    /// the debt list, the review row names the outcome, and the waiver is refused with nothing stored. After
    /// "given up" the waiver goes through. With the settlement waived, "claimed" is refused.
    /// <para><b>Red:</b> the waiver does not look at the decision; "claimed" does not look at the waiver.</para></summary>
    [Fact]
    public async Task ClaimedThenSettledAgain_TheWaiverAndTheClaimExcludeEachOther()
    {
        var org = NewOrg();
        var host = _w.At(Noon(2027, 9, 1));
        var jonas = await _w.PersonAsync(org, hired: new DateOnly(2025, 10, 1), lastDay: new DateOnly(2026, 11, 15));
        await _w.TakenAsync(jonas, 2026, 10m);
        using var hr = Hr(host, org);
        await DecideAsync(hr, jonas, 2026, "CLAIMED", 5.21m, 0m, 10m);
        await _w.SettlementAsync(jonas, 2026, "TERMINATION", "PENDING_REVIEW", forfeit: 4.79m, earned: 5.21m, used: 10m);

        Assert.Equal(("CLAIMED", 4.79m), StateAndDays(await ListAsync(hr), jonas));
        Assert.Equal("CLAIMED", Member(await ReviewRowAsync(hr, jonas), "debtDecisionOutcome").GetString());

        using var refused = await WaiveAsync(hr, jonas, 2026);
        await ExpectAsync(refused, HttpStatusCode.Conflict);
        await AssertNotWaivedAsync(jonas);

        await DecideAsync(hr, jonas, 2026, "GIVEN_UP", 5.21m, 0m, 10m, version: 1);
        Assert.Equal("GIVEN_UP", Member(await ReviewRowAsync(hr, jonas), "debtDecisionOutcome").GetString());
        using var waived = await WaiveAsync(hr, jonas, 2026);
        await ExpectAsync(waived, HttpStatusCode.OK);

        using var claim = await SendAsync(hr, Decision(jonas, 2026, "CLAIMED", 5.21m, 0m, 10m, version: 2));
        await ExpectAsync(claim, HttpStatusCode.Conflict);
        Assert.Equal("SETTLEMENT_WAIVED",
            (await claim.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Equal("GIVEN_UP", await _w.ScalarAsync(
            "SELECT outcome FROM vacation_debt_decisions WHERE employee_id = @e", ("e", jonas)));
    }

    /// <summary>Criterion 23, without the PUT: a hand-written claim is enough for the waiver to be refused.
    /// <para><b>Red on the base:</b> the waiver answers 200.</para></summary>
    [Fact]
    public async Task HandWrittenClaim_RefusesTheWaiver_AndNamesItselfOnTheReviewRow()
    {
        var org = NewOrg();
        var host = _w.At(Noon(2027, 9, 1));
        var jonas = await _w.PersonAsync(org, hired: new DateOnly(2025, 10, 1), lastDay: new DateOnly(2026, 11, 15));
        await _w.TakenAsync(jonas, 2026, 10m);
        await _w.DecisionAsync(jonas, 2026, "CLAIMED", 5.21m, 0m, 10m);
        await _w.SettlementAsync(jonas, 2026, "TERMINATION", "PENDING_REVIEW", forfeit: 4.79m, earned: 5.21m, used: 10m);
        using var hr = Hr(host, org);

        using var refused = await WaiveAsync(hr, jonas, 2026);
        await ExpectAsync(refused, HttpStatusCode.Conflict);
        Assert.Equal(
            "Under Skyldige feriedage er det besluttet at kræve løn tilbage. Ret den afgørelse først. Intet er gemt.",
            (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
        await AssertNotWaivedAsync(jonas);
        Assert.Equal("CLAIMED", Member(await ReviewRowAsync(hr, jonas), "debtDecisionOutcome").GetString());
    }

    /// <summary>A claimed leaving year, then settled by the close itself: both lists show the same days, though
    /// the debt list reads what was taken from the balance and the close from the registered days.
    /// <para><b>Red:</b> the two count differently.</para></summary>
    [Fact]
    public async Task LeavingYearOnBothLists_ShowsTheSameDays()
    {
        var org = NewOrg();
        var host = _w.At(Noon(2027, 9, 1));
        var jonas = await _w.PersonAsync(org, hired: new DateOnly(2025, 10, 1), lastDay: new DateOnly(2026, 11, 15));
        await _w.TakenAsync(jonas, 2026, 10m);
        await _w.ExecAsync(
            """
            INSERT INTO absences_projection
                (event_id, employee_id, date, absence_type, hours, feriedage, agreement_code, ok_version, occurred_at, outbox_id)
            SELECT gen_random_uuid(), @e, d::date, 'VACATION', 7.4, 1, 'AC', 'OK24', NOW(), 0
            FROM generate_series(DATE '2026-09-07', DATE '2026-09-18', INTERVAL '1 day') AS d
            WHERE EXTRACT(ISODOW FROM d) < 6
            """, ("e", jonas));
        using var hr = Hr(host, org);
        await DecideAsync(hr, jonas, 2026, "CLAIMED", 5.21m, 0m, 10m);
        await using (var conn = new NpgsqlConnection(_w.ConnectionString))
        {
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
            await host.Services.GetRequiredService<VacationSettlementService>()
                .SettleAsync(jonas, "VACATION", 2026, "TERMINATION", conn, tx);
            await tx.CommitAsync();
        }

        Assert.Equal(("CLAIMED", 4.79m), StateAndDays(await ListAsync(hr), jonas));
        Assert.Equal(4.79m, Number(await ReviewRowAsync(hr, jonas), "flaggedDays"));
    }

    /// <summary>A review row without a decision says null; a leaving year a TERMINATION row carries without a
    /// decision is not a case (422).</summary>
    [Fact]
    public async Task ReviewRowWithoutADecision_SaysNull_AndIsNoDebtCase()
    {
        var org = NewOrg();
        var host = _w.At(Noon(2027, 9, 1));
        var jonas = await _w.PersonAsync(org, hired: new DateOnly(2025, 10, 1), lastDay: new DateOnly(2026, 11, 15));
        await _w.TakenAsync(jonas, 2026, 10m);
        await _w.SettlementAsync(jonas, 2026, "TERMINATION", "PENDING_REVIEW", forfeit: 4.79m, earned: 5.21m, used: 10m);
        using var hr = Hr(host, org);

        Assert.Equal(JsonValueKind.Null, Member(await ReviewRowAsync(hr, jonas), "debtDecisionOutcome").ValueKind);
        using var refused = await SendAsync(hr, Decision(jonas, 2026, "CLAIMED", 5.21m, 0m, 10m));
        await ExpectAsync(refused, HttpStatusCode.UnprocessableEntity);
    }

    // ═══ helpers ═══

    private static decimal Dec(string value) => decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<JsonElement> ReviewRowAsync(HttpClient hr, string person)
    {
        var list = await ReadOkAsync(hr, "/api/hr/follow-up/settlement-reviews");
        return Assert.Single(list.GetProperty("items").EnumerateArray()
            .Where(i => i.GetProperty("employeeId").GetString() == person));
    }

    private static Task<HttpResponseMessage> WaiveAsync(HttpClient hr, string person, int year)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post, $"/api/vacation-settlements/{person}/VACATION/{year}/resolve")
        {
            Content = JsonContent.Create(new { disposition = "WAIVED" }),
        };
        request.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        return SendAsync(hr, request);
    }

    private async Task AssertNotWaivedAsync(string person)
    {
        Assert.Equal("PENDING_REVIEW|1", await _w.ScalarAsync(
            "SELECT settlement_state || '|' || version FROM vacation_settlements WHERE employee_id = @e", ("e", person)));
        Assert.Equal("0", await _w.ScalarAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = 'employee-' || @e AND event_type = 'TerminationClaimWaived'",
            ("e", person)));
    }

    /// <summary>Holds the person's consumption lock, sends the requests, waits until PostgreSQL shows all of them
    /// waiting for it (a request that answers first never asked for it), runs <paramref name="whileWaiting"/>,
    /// releases, and returns the answers.</summary>
    private async Task<HttpResponseMessage[]> WhileHoldingTheLockAsync(
        string person, Func<Task> whileWaiting, params Func<Task<HttpResponseMessage>>[] sends)
    {
        await using var side = new NpgsqlConnection(_w.ConnectionString);
        await side.OpenAsync();
        await using var tx = await side.BeginTransactionAsync();
        await EmployeeConsumptionLock.AcquireAsync(side, tx, person);

        var requests = sends.Select(send => send()).ToList();
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (true)
        {
            var waiting = long.Parse(await _w.ScalarAsync(
                "SELECT COUNT(*) FROM pg_stat_activity WHERE datname = current_database() " +
                "AND wait_event_type = 'Lock' AND wait_event = 'advisory'"), System.Globalization.CultureInfo.InvariantCulture);
            if (waiting >= requests.Count)
                break;
            var done = requests.FirstOrDefault(r => r.IsCompleted);
            if (done is not null)
            {
                var early = await done;
                Assert.Fail($"a request answered {(int)early.StatusCode} without waiting for the person's lock: " +
                            await early.Content.ReadAsStringAsync());
            }
            Assert.True(DateTime.UtcNow < deadline, "no request was seen waiting for the person's lock");
            await Task.Delay(25);
        }

        await whileWaiting();
        await tx.CommitAsync();
        return await Task.WhenAll(requests);
    }
}
