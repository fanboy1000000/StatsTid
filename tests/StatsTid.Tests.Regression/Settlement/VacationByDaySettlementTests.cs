using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Regression.Settlement;

/// <summary>
/// S156 / TASK-15609 (QUAL-308, QUAL-360) — what the settlement stores when vacation is counted by the
/// day (REFINEMENT-s156-r3 C-7, C-7a, C-7b, C-7e; rulings 28 to 30, 62). Every number is a literal
/// worked out by hand: a whole vacation month is 2.08, a day of a part month 0.07 (at most 2.08 in a part
/// month); særlige feriedage 0.42 a month, a part month 0.42 x days / days in the month.
///
/// <para>Vacation ferieår 2025 runs 1 September 2025 to 31 August 2026.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class VacationByDaySettlementTests : IClassFixture<VacationByDayDatabase>
{
    private const string Vacation = "VACATION";
    private const string SpecialHoliday = "SPECIAL_HOLIDAY";
    private const string Termination = "TERMINATION";
    private const string YearEnd = "YEAR_END";
    private const string NewBasis = "S26_PART_MONTH_BY_DAY";
    private const int Ferieaar = 2025;

    private readonly VacationByDayDatabase _db;

    public VacationByDaySettlementTests(VacationByDayDatabase db) => _db = db;

    /// <summary>
    /// C-7. Last day 15 March 2026, no hire date: September to February 6 x 2.08 = 12.48, March 15 days
    /// x 0.07 = 1.05; 13.53. The termination stores 13.53 under the new basis name, and HR's payout request
    /// copies the 13.53.
    /// <para>Red conditions: today March counts whole, 25 x 7/12 = 14.5833..., so the first assertion
    /// reads Expected: (13.53, 13.53) Actual: (14.5833..., 14.58).</para>
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task C7_TerminationOn15March_Stores13Point53_AndThePayoutRequestCopiesIt()
    {
        using var host = _db.Host(new DateOnly(2026, 5, 20));
        var employeeId = await _db.SeedEmployeeAsync("s156_c7");
        var lastDay = new DateOnly(2026, 3, 15);
        await _db.MarkLeaverAsync(employeeId, lastDay);

        Assert.True((await _db.SettleAsync(host, employeeId, Vacation, Ferieaar, Termination)).DidSettle);

        var row = (await _db.ReadRowAsync(employeeId, Vacation, Ferieaar))!;
        Assert.Equal((13.53m, 13.53m), (row.Number("earned"), row.Number("crystallizedDays")));
        Assert.Equal("SETTLED", row.State);
        Assert.Equal(NewBasis, row.Text("crystallizationBasis"));

        var response = await PostPayoutRequestAsync(host, employeeId, new DateOnly(2026, 3, 20));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(13.53m, body.GetProperty("crystallizedDays").GetDecimal());
        var requested = Assert.Single(await _db.ReadEventsAsync(employeeId, "TerminationPayoutRequested"));
        Assert.Equal(13.53m, requested.GetProperty("crystallizedDays").GetDecimal());
    }

    /// <summary>
    /// C-7a. Hired 31 March 2026, last day 1 May 2026, 5 vacation days used in April. Earned: 31 March
    /// 0.07 + April 2.08 + 1 May 0.07 = 2.22. 2.22 - 5 = -2.78: a debt for HR to review, nothing to pay
    /// out, a review event, and no payout can be requested.
    /// <para>Red conditions: today 25 x 3/12 = 6.25, minus 5 = 1.25 to pay out, so the first assertion
    /// reads Expected: (PENDING_REVIEW, 2.78, 0) Actual: (SETTLED, 0, 1.25).</para>
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task C7a_ShortEmploymentWithFiveDaysUsed_IsADebtOf2Point78_WithNothingToPayOut()
    {
        using var host = _db.Host(new DateOnly(2026, 5, 20));
        var employeeId = await _db.SeedEmployeeAsync("s156_c7a", hired: new DateOnly(2026, 3, 31));
        // Monday 13 to Friday 17 April 2026.
        await _db.SeedVacationDaysAsync(employeeId,
            Enumerable.Range(13, 5).Select(d => new DateOnly(2026, 4, d)).ToArray());
        await _db.MarkLeaverAsync(employeeId, new DateOnly(2026, 5, 1));

        Assert.True((await _db.SettleAsync(host, employeeId, Vacation, Ferieaar, Termination)).DidSettle);

        var row = (await _db.ReadRowAsync(employeeId, Vacation, Ferieaar))!;
        Assert.Equal(("PENDING_REVIEW", 2.78m, 0m), (row.State, row.Forfeit, row.Number("crystallizedDays")));
        Assert.Equal(2.22m, row.Number("earned"));
        Assert.Equal(5m, row.Number("used"));
        Assert.Equal(0m, row.Payout);

        var review = Assert.Single(await _db.ReadEventsAsync(employeeId, "SettlementManualReviewFlagged"));
        Assert.Equal(2.78m, review.GetProperty("flaggedDays").GetDecimal());

        var response = await PostPayoutRequestAsync(host, employeeId, new DateOnly(2026, 5, 10));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(0L, await _db.CountPayoutRequestsAsync(employeeId));
        Assert.Empty(await _db.ReadEventsAsync(employeeId, "TerminationPayoutRequested"));
    }

    /// <summary>
    /// C-7b (ruling 29). The same leaver as C-7 under an agreement that grants the whole year at once
    /// ("IMMEDIATE"; HK's vacation row is switched to it in this database only, no other test here uses
    /// HK). The card says 25, what may be taken; the settlement stores 13.53, what was earned. The
    /// difference is on purpose.
    /// <para>Red conditions: today the settlement stores 25 x 7/12 = 14.5833... (Expected: 13.53). The card
    /// assertion passes today (GUARD part; M7, the IMMEDIATE branch ahead of the termination, makes the
    /// settlement 25).</para>
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task C7b_ImmediateGrant_CardShows25_SettlementStores13Point53()
    {
        var employeeId = await _db.SeedEmployeeAsync("s156_c7b", agreementCode: "HK");
        var lastDay = new DateOnly(2026, 3, 15);

        using (var before = _db.Host(new DateOnly(2026, 3, 10)))
        {
            await _db.ExecAsync(
                "UPDATE entitlement_configs SET accrual_model = 'IMMEDIATE' " +
                "WHERE entitlement_type = 'VACATION' AND agreement_code = 'HK'");
            await _db.SetLastDayAsync(employeeId, lastDay);

            var card = await VacationByDayDatabase.HrClient(before).GetFromJsonAsync<JsonElement>(
                $"/api/balance/{employeeId}/summary?year=2026&month=3");
            var vacation = Assert.Single(card.GetProperty("entitlements").EnumerateArray(),
                e => e.GetProperty("type").GetString() == Vacation);
            Assert.Equal(25m, vacation.GetProperty("earned").GetDecimal());
        }

        using var host = _db.Host(new DateOnly(2026, 5, 20));
        await _db.MarkLeaverAsync(employeeId, lastDay);
        Assert.True((await _db.SettleAsync(host, employeeId, Vacation, Ferieaar, Termination)).DidSettle);

        var row = (await _db.ReadRowAsync(employeeId, Vacation, Ferieaar))!;
        Assert.Equal((13.53m, 13.53m), (row.Number("earned"), row.Number("crystallizedDays")));
        Assert.Equal(NewBasis, row.Text("crystallizationBasis"));
    }

    /// <summary>
    /// Ruling 81. The year that holds the last day (15 March 2026) is never settled as YEAR_END, also when
    /// the poller chose YEAR_END before the last day was recorded: nothing is due, no row, no event. The
    /// next poll asks for TERMINATION, where a debt is shown and can be waived. Earned 13.53 (6 x 2.08 = 12.48,
    /// plus 15 x 0.07 = 1.05), 20 days used: 13.53 - 20 = -6.47, so 6.47 flagged for review and nothing paid out.
    /// <para>Red conditions: without the check under the lock the YEAR_END pass writes a review row with the
    /// debt shown as 0, so the first assertion reads Expected: True Actual: False.</para>
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task C7e_LeavingYearAskedAsYearEnd_IsNotDue_ThenTerminationShowsTheDebtOf6Point47()
    {
        using var host = _db.Host(new DateOnly(2027, 1, 15));
        var employeeId = await _db.SeedEmployeeAsync("s156_c7e");
        // 20 weekdays: Monday 5 January to Friday 30 January 2026.
        var used = Enumerable.Range(0, 26).Select(i => new DateOnly(2026, 1, 5).AddDays(i))
            .Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)).ToArray();
        Assert.Equal(20, used.Length);
        await _db.SeedVacationDaysAsync(employeeId, used);
        await _db.SeedUsedAsync(employeeId, Ferieaar, 20m);
        await _db.MarkLeaverAsync(employeeId, new DateOnly(2026, 3, 15));

        var yearEnd = await _db.SettleAsync(host, employeeId, Vacation, Ferieaar, YearEnd);

        await AssertNothingSettledAsync(yearEnd, employeeId);

        Assert.True((await _db.SettleAsync(host, employeeId, Vacation, Ferieaar, Termination)).DidSettle);

        var row = (await _db.ReadRowAsync(employeeId, Vacation, Ferieaar))!;
        Assert.Equal((13.53m, 6.47m), (row.Number("earned"), row.Forfeit));
        Assert.Equal("PENDING_REVIEW", row.State);
        Assert.Equal((0m, 0m), (row.Payout, row.Number("crystallizedDays")));
        Assert.Equal(NewBasis, row.Text("crystallizationBasis"));
        Assert.Single(await _db.ReadEventsAsync(employeeId, "SettlementManualReviewFlagged"));
    }

    /// <summary>
    /// Ruling 82 (a). A vacation year that starts after the last day is never settled either. Last day
    /// 15 March 2025 lies in the year 1 September 2024 to 31 August 2025; YEAR_END asked for the year after
    /// it, as a poll does that ran before the last day was recorded: nothing is due, no row, no event.
    /// <para>Red conditions: a check that refuses only the year holding the last day writes a review row
    /// with 0 earned for a year the person was never employed in, so the first assertion reads Expected:
    /// True Actual: False.</para>
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task YearAfterTheLeavingYear_AskedAsYearEnd_IsNotDue()
    {
        using var host = _db.Host(new DateOnly(2027, 1, 15));
        var employeeId = await _db.SeedEmployeeAsync("s156_c7el");
        await _db.MarkLeaverAsync(employeeId, new DateOnly(2025, 3, 15));

        var yearEnd = await _db.SettleAsync(host, employeeId, Vacation, Ferieaar, YearEnd);

        await AssertNothingSettledAsync(yearEnd, employeeId);
    }

    /// <summary>
    /// Ruling 82 (b). The answer follows the last day, not the login: three days after the last day
    /// (15 March 2026) the person is still switched on, and YEAR_END for the leaving year is not due.
    /// <para>GUARD: passes before ruling 82. Mutation: the leaver fork or its year check also asks for
    /// is_active = FALSE; the pass then settles the year as YEAR_END and the first assertion fails.</para>
    /// </summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public async Task LeavingYearAskedAsYearEnd_PersonStillActiveInTheGracePeriod_IsNotDue()
    {
        using var host = _db.Host(new DateOnly(2026, 3, 18));
        var employeeId = await _db.SeedEmployeeAsync("s156_c7eg");
        await _db.SetLastDayAsync(employeeId, new DateOnly(2026, 3, 15));

        var yearEnd = await _db.SettleAsync(host, employeeId, Vacation, Ferieaar, YearEnd);

        await AssertNothingSettledAsync(yearEnd, employeeId);
    }

    /// <summary>
    /// Ruling 81's other half: an earlier year of the same leaver is still settled as YEAR_END. Last day
    /// 15 March 2026; the year 1 September 2024 to 31 August 2025 was worked in full: 25 earned, all 25 to
    /// HR's review, nothing paid out.
    /// <para>GUARD: passes before the check. Mutation: the check answers "not due" for every year of a
    /// leaver, or compares with the calendar year of the last day minus two.</para>
    /// </summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public async Task LeaversEarlierYear_IsStillSettledAsYearEnd_ForReview()
    {
        using var host = _db.Host(new DateOnly(2027, 1, 15));
        var employeeId = await _db.SeedEmployeeAsync("s156_c7ep");
        await _db.MarkLeaverAsync(employeeId, new DateOnly(2026, 3, 15));

        Assert.True((await _db.SettleAsync(host, employeeId, Vacation, Ferieaar - 1, YearEnd)).DidSettle);

        var row = (await _db.ReadRowAsync(employeeId, Vacation, Ferieaar - 1))!;
        Assert.Equal((25m, 25m), (row.Number("earned"), row.Forfeit));
        Assert.Equal("PENDING_REVIEW", row.State);
        Assert.Equal(0m, row.Payout);
        Assert.Null(row.Text("crystallizationBasis"));
    }

    /// <summary>
    /// C-7e through the valuation that settles nothing (VacationSettlementService.ValuateForReadAsync).
    /// It is internal and the only HTTP reader of it (HR's §21 list) leaves leavers out, so it is called
    /// by reflection; the signature is read, not copied, so a change to it fails here with a message.
    /// <para>Red conditions: today Expected: 13.53 Actual: 25. M6 does the same.</para>
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task C7e_ReadOnlyValuation_WithLastDayInsideTheYear_Is13Point53()
    {
        using var host = _db.Host(new DateOnly(2027, 1, 15));
        var employeeId = await _db.SeedEmployeeAsync("s156_c7er");
        await _db.MarkLeaverAsync(employeeId, new DateOnly(2026, 3, 15));

        var method = typeof(VacationSettlementService).GetMethod(
            "ValuateForReadAsync", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(method);
        var service = host.Services.GetRequiredService<VacationSettlementService>();
        await using var conn = host.Services.GetRequiredService<DbConnectionFactory>().Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var valuation = (Task<VacationSettlementSnapshot>)method!.Invoke(
            service, new object[] { conn, tx, employeeId, Vacation, Ferieaar, CancellationToken.None, false })!;
        var snapshot = await valuation;
        await tx.RollbackAsync();

        Assert.Equal(13.53m, snapshot.Earned);
    }

    /// <summary>
    /// Ruling 62: a særlige feriedage settlement whose number vacation's formula would not give. Accrual
    /// year 2021, last day 15 June 2021, settled with the clock on that day: January to May 5 x 0.42 = 2.10,
    /// June 15 of 30 days 0.42 x 15/30 = 0.21; 2.31. Vacation's formula on a quota of 5 (2.08 x 5/25 a
    /// month, 0.07 x 5/25 a day) would give 2.29: a swapped type is seen.
    /// <para>Red conditions: today June counts whole, 5 x 6/12 = 2.5, so Expected: (2.31, 2.31) Actual:
    /// (2.5, 2.5).</para>
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task SpecialHoliday_LeaverOn15June_Settles2Point31()
    {
        var lastDay = new DateOnly(2021, 6, 15);
        using var host = _db.Host(lastDay);
        var employeeId = await _db.SeedEmployeeAsync("s156_sh");
        await _db.SetLastDayAsync(employeeId, lastDay);

        Assert.True((await _db.SettleAsync(host, employeeId, SpecialHoliday, 2021, YearEnd)).DidSettle);

        var row = (await _db.ReadRowAsync(employeeId, SpecialHoliday, 2021))!;
        Assert.Equal((2.31m, 2.31m), (row.Number("earned"), row.Payout));
        Assert.Equal("SETTLED", row.State);
    }

    /// <summary>Not due: no row for the year and no settlement event.</summary>
    private async Task AssertNothingSettledAsync(SettlementOutcome outcome, string employeeId)
    {
        Assert.True(outcome.NotDue);
        Assert.False(outcome.DidSettle);
        Assert.Null(await _db.ReadRowAsync(employeeId, Vacation, Ferieaar));
        foreach (var type in new[]
            { "SettlementManualReviewFlagged", "TerminationSettled", "VacationAutoPaidOut", "VacationCarryoverExecuted" })
            Assert.Empty(await _db.ReadEventsAsync(employeeId, type));
    }

    private static async Task<HttpResponseMessage> PostPayoutRequestAsync(
        WebApplicationFactory<Program> host, string employeeId, DateOnly requestDate)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post, $"/api/admin/employees/{employeeId}/termination-payout-request")
        {
            Content = JsonContent.Create(new
            {
                entitlementYear = Ferieaar,
                expectedSettlementSequence = 1,
                requestDate,
            }),
        };
        request.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        return await VacationByDayDatabase.HrClient(host).SendAsync(request);
    }
}
