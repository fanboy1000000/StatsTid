using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using StatsTid.Tests.Regression.Contracts;

namespace StatsTid.Tests.Regression.Balance;

/// <summary>
/// The vacation tile of the year overview says what its number rests on: <c>ferieBasis</c> and
/// <c>ferieEarnedThrough</c>, one test per state. Expected figures are worked out by hand: a whole month is
/// 2.08 days, a part month 0.07 a day, and a month counts when it has ended.
/// <para>Red conditions for every test before the two members exist: the member is missing.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class VacationTileBasisTests : IClassFixture<LeaverDebtBalanceTests.Fixture>
{
    private const string Org = "S157DEBT";

    private readonly LeaverDebtBalanceTests.Fixture _fx;

    public VacationTileBasisTests(LeaverDebtBalanceTests.Fixture fx) => _fx = fx;

    /// <summary>Employed since 1 September, read on 15 October: September, 2.08.</summary>
    [Fact]
    [Trait("S159", "RED")]
    public async Task MonthUnderWay_EarnedThroughTheLastEndedMonth()
    {
        using var host = Host(2025, 10, 15);
        var person = await PersonAsync(hired: new DateOnly(2025, 9, 1));

        AssertTile(await TilesAsync(host, person), 2.08m, "EARNED", "2025-09-30");
    }

    /// <summary>
    /// Last employed day 20 October: 2.08 on the 19th, through 30 September. On the 25th 2.08 + 20 × 0.07 =
    /// 3.48, and the date is the date read: on both days the leaving date is nowhere in the body (ADR-040 D7).
    /// </summary>
    [Fact]
    [Trait("S159", "RED")]
    public async Task Leaver_BeforeAndAfterTheLastDay_NoLeavingDateInTheBody()
    {
        using var before = Host(2025, 10, 19);
        using var after = Host(2025, 10, 25);
        var person = await PersonAsync(hired: new DateOnly(2025, 9, 1), lastDay: new DateOnly(2025, 10, 20));

        var bodyBefore = await BodyAsync(before, person);
        var bodyAfter = await BodyAsync(after, person);

        AssertTile(Tiles(bodyBefore), 2.08m, "EARNED", "2025-09-30");
        AssertTile(Tiles(bodyAfter), 3.48m, "EARNED", "2025-10-25");
        Assert.DoesNotContain("2025-10-20", bodyBefore);
        Assert.DoesNotContain("2025-10-20", bodyAfter);
    }

    /// <summary>
    /// Read on the last employed day, 20 October: 3.48, and the date read, which that day is the leaving date.
    /// </summary>
    [Fact]
    [Trait("S159", "RED")]
    public async Task Leaver_OnTheLastDay_TheDateReadIsTheLeavingDate()
    {
        using var host = Host(2025, 10, 20);
        var person = await PersonAsync(hired: new DateOnly(2025, 9, 1), lastDay: new DateOnly(2025, 10, 20));

        AssertTile(await TilesAsync(host, person), 3.48m, "EARNED", "2025-10-20");
    }

    /// <summary>
    /// Nothing earned in the vacation year yet: the number is carried 3 − used 1 = 2. On 15 September; hired
    /// 20 October, read before the hire and in the month of it; and a person who left before the year.
    /// </summary>
    [Theory]
    [Trait("S159", "RED")]
    [InlineData("2025-09-01", null, "2025-09-15")]
    [InlineData("2025-10-20", null, "2025-10-15")]
    [InlineData("2025-10-20", null, "2025-10-25")]
    [InlineData("2024-01-01", "2025-06-30", "2025-10-15")]
    public async Task NothingEarnedYet_EarnedWithoutADate(string hired, string? lastDay, string today)
    {
        using var host = _fx.Base.WithFixedToday(DateOnly.Parse(today));
        host.CreateClient().Dispose();
        var person = await PersonAsync(DateOnly.Parse(hired), lastDay is null ? null : DateOnly.Parse(lastDay));
        await _fx.BalanceAsync(person, 2025, carried: 3m, used: 1m, planned: 0m);

        AssertTile(await TilesAsync(host, person), 2m, "EARNED", null);
    }

    /// <summary>A configuration that grants the whole year at once: 25 on the first day, and no date.</summary>
    [Fact]
    [Trait("S159", "RED")]
    public async Task WholeYearConfiguration_FullYearWithoutADate()
    {
        using var host = Host(2025, 10, 15);
        var person = await PersonAsync(hired: new DateOnly(2025, 9, 1), agreement: "HK");
        Task SetModelAsync(string model) => _fx.ExecAsync(
            "UPDATE entitlement_configs SET accrual_model = @m WHERE entitlement_type = 'VACATION' AND agreement_code = 'HK'",
            ("m", model));

        await SetModelAsync("IMMEDIATE");
        try
        {
            AssertTile(await TilesAsync(host, person), 25m, "FULL_YEAR", null);
        }
        finally
        {
            await SetModelAsync("MONTHLY_ACCRUAL");
        }
    }

    [Fact]
    [Trait("S159", "RED")]
    public async Task SettledYear_SettledWithoutADate()
        => AssertTile(await TilesAsync(_fx.December, await _fx.SettledLeavingYearAsync()), 0m, "SETTLED", null);

    /// <summary>A debt of 2 days that waits for HR.</summary>
    [Fact]
    [Trait("S159", "RED")]
    public async Task DebtWaiting_UnderReviewWithoutADate()
        => AssertTile(await TilesAsync(_fx.December, await _fx.DebtLeaverAsync()), -2m, "UNDER_REVIEW", null);

    /// <summary>Days left that wait for a decision: 10 + 2 − 5 = 7, of which 4 are undecided.</summary>
    [Fact]
    [Trait("S159", "RED")]
    public async Task RemainderWaiting_UnderReviewWithoutADate()
    {
        var person = await _fx.NewLeaverAsync();
        await _fx.SettlementAsync(person, 2025, "TERMINATION", "PENDING_REVIEW", forfeit: 4m,
            LeaverDebtBalanceTests.Snapshot(earned: 10m, carried: 2m, used: 5m, planned: 0m, terminated: true));

        AssertTile(await TilesAsync(_fx.December, person), 4m, "UNDER_REVIEW", null);
    }

    /// <summary>An agreement without a vacation configuration: no number and no basis.</summary>
    [Fact]
    [Trait("S159", "RED")]
    public async Task NoConfiguration_NoNumberAndNoBasis()
    {
        using var host = Host(2025, 10, 15);
        var person = await PersonAsync(hired: new DateOnly(2025, 9, 1), agreement: "PROSA");
        Task MoveRowsAsync(string from, string to) => _fx.ExecAsync(
            "UPDATE entitlement_configs SET agreement_code = @to WHERE entitlement_type = 'VACATION' AND agreement_code = @from",
            ("from", from), ("to", to));

        await MoveRowsAsync("PROSA", "S159_AWAY");
        try
        {
            AssertTile(await TilesAsync(host, person), null, null, null);
        }
        finally
        {
            await MoveRowsAsync("S159_AWAY", "PROSA");
        }
    }

    /// <summary>
    /// The day is the server's day in Copenhagen (UTC + 2 in summer). 29 September 22:30 UTC is 30 September:
    /// the month has ended. 31 August 22:30 UTC is 1 September: a new vacation year, nothing earned.
    /// Red conditions: the UTC day gives 0 without a date, and 25 through 31 August.
    /// </summary>
    [Theory]
    [Trait("S159", "RED")]
    [InlineData("2025-09-29T22:30:00Z", "2.08", "2025-09-30")]
    [InlineData("2025-08-31T22:30:00Z", "0", null)]
    public async Task TheDayIsTheOneInCopenhagen(string instant, string days, string? through)
    {
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        using var host = _fx.Base.WithFixedInstant(DateTimeOffset.Parse(instant, invariant));
        host.CreateClient().Dispose();
        var person = await PersonAsync(hired: new DateOnly(2024, 1, 1));

        AssertTile(await TilesAsync(host, person), decimal.Parse(days, invariant), "EARNED", through);
    }

    // ── helpers ──

    /// <summary>A host with a fixed day, started before the test seeds anything (its seeders run then).</summary>
    private WebApplicationFactory<Program> Host(int year, int month, int day)
    {
        var host = _fx.Base.WithFixedToday(new DateOnly(year, month, day));
        host.CreateClient().Dispose();
        return host;
    }

    private async Task<string> PersonAsync(DateOnly hired, DateOnly? lastDay = null, string agreement = "AC")
    {
        var person = await _fx.NewPersonAsync(agreement);
        await _fx.HiredAsync(person, hired);
        if (lastDay is { } last)
            await _fx.ExecAsync("UPDATE users SET employment_end_date = @d WHERE user_id = @e", ("d", last), ("e", person));
        return person;
    }

    private static async Task<string> BodyAsync(WebApplicationFactory<Program> host, string person)
    {
        using var client = S120ContractAssert.EmployeeClient(host, person, Org);
        using var response = await client.GetAsync($"/api/balance/{person}/year-overview?year=2025");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    private static async Task<JsonElement> TilesAsync(WebApplicationFactory<Program> host, string person)
        => Tiles(await BodyAsync(host, person));

    private static JsonElement Tiles(string body)
        => JsonSerializer.Deserialize<JsonElement>(body).GetProperty("tiles");

    private static void AssertTile(JsonElement tiles, decimal? days, string? basis, string? through)
    {
        var number = tiles.GetProperty("ferieRemaining");
        Assert.Equal(days, number.ValueKind == JsonValueKind.Null ? null : number.GetDecimal());
        Assert.True(tiles.TryGetProperty("ferieBasis", out var servedBasis), "ferieBasis is missing");
        Assert.Equal(basis, servedBasis.GetString());
        Assert.True(tiles.TryGetProperty("ferieEarnedThrough", out var servedThrough), "ferieEarnedThrough is missing");
        Assert.Equal(through, servedThrough.GetString());
    }
}
