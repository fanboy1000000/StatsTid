using System.Net;
using System.Text.Json;
using H = StatsTid.Tests.Regression.Approval.S152MonthRaceHarness;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S152 / TASK-15213-T, the GATE half of AC-28 and AC-41: facts that need what the sprint creates (the
/// month's version and the 409 "the month is changing"), written over HTTP and SQL so that they compile
/// today. A failure for a missing column or field is not their RED; each is proved by the mutation named in
/// its docstring.
/// </summary>
[Trait("Category", "Docker")]
public sealed class S152MonthRaceGateTests : IAsyncLifetime
{
    private const int Year = 2025;
    private const int Month = 10;
    private static readonly DateOnly Day = new(2025, 10, 1); // Wednesday
    private const decimal OldHours = 7.0m;
    private const decimal NewHours = 9.0m;

    private H _h = null!;

    public async Task InitializeAsync()
    {
        _h = await H.StartAsync();
        await _h.SeedSentMonthAsync(Year, Month);
    }

    public async Task DisposeAsync() => await _h.DisposeAsync();

    /// <summary>AC-28 (b), breakdown: hours and <c>periodVersion</c> are both from before.
    /// <para><b>Red conditions (mutation):</b> read the hours outside the snapshot; <c>allocated</c> is 9
    /// with the old version: "Expected: 7" / "Actual: 9". (Reading the version outside it instead fails the
    /// <c>periodVersion</c> equality.)</para></summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task Breakdown_SentAgain_HoursAndVersionBothOld()
    {
        await _h.SeedDayAsync(Day, OldHours);
        var version = await _h.VersionAsync(Year, Month);

        var body = await ReadWhileSentAgainAsync("time_entries_projection", H.BreakdownUrl(Year, Month));

        Assert.Equal(OldHours, body.GetProperty("allocated").GetDecimal());
        Assert.Equal(OldHours, body.GetProperty("worked").GetDecimal());
        Assert.Equal(version, body.GetProperty("periodVersion").GetInt64());
    }

    /// <summary>AC-28 (b), team overview: the row's <c>periodVersion</c> belongs to the hours beside it.
    /// <para><b>Red conditions (mutation):</b> read the version after the snapshot has ended; it is the new
    /// one and the equality fails.</para></summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task TeamOverview_SentAgain_HoursAndVersionBothOld()
    {
        await _h.SeedDayAsync(Day, OldHours);
        var version = await _h.VersionAsync(Year, Month);

        var body = await ReadWhileSentAgainAsync("time_entries_projection", H.TeamOverviewUrl(Year, Month));

        var row = H.EmployeeRow(body);
        Assert.Equal(OldHours, row.GetProperty("normRegistered").GetDecimal());
        Assert.Equal(version, row.GetProperty("periodVersion").GetInt64());
    }

    /// <summary>AC-28 (b), compliance: the answer is judged on the new clock times and carries the new
    /// version. The changed days 2 and 3 October leave 9 hours of rest.
    /// <para><b>Red conditions (mutation):</b> drop the second status read; the finding is there but
    /// <c>periodVersion</c> is the old one, so the equality fails.</para></summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task Compliance_SentAgain_FindingsAndVersionBothNew()
    {
        var second = new DateOnly(2025, 10, 2); // Thursday
        var third = new DateOnly(2025, 10, 3);
        await _h.SeedDayAsync(second, 8m, "07:00");
        await _h.SeedDayAsync(third, 8m, "07:00");
        var oldVersion = await _h.VersionAsync(Year, Month);

        var body = await H.OkAsync(await _h.ReadPausedAtAsync(
            "time_entries_projection", H.ComplianceUrl(Year, Month), async p =>
            {
                await _h.SaveDayAsync(p, second, 8m, "14:00");
                await _h.SendAgainAsync(p, Year, Month);
            }));

        var newVersion = await _h.VersionAsync(Year, Month);
        Assert.Equal(oldVersion + 2, newVersion);
        const int dailyRest = (int)StatsTid.SharedKernel.Models.ComplianceViolationType.DAILY_REST;
        var finding = Assert.Single(new[] { "violations", "warnings" }
            .SelectMany(list => body.GetProperty(list).EnumerateArray()),
            f => f.GetProperty("violationType").GetInt32() == dailyRest);
        Assert.Equal("2025-10-03", finding.GetProperty("date").GetString());
        Assert.Equal(9.0m, finding.GetProperty("actualValue").GetDecimal());
        Assert.Equal(newVersion, body.GetProperty("periodVersion").GetInt64());
    }

    /// <summary>AC-28 (b), balance summary.
    /// <para><b>Red conditions (mutation):</b> drop the second status read; the new 9 h carry the old
    /// <c>periodVersion</c>, so the equality fails.</para></summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task Balance_SentAgain_HoursAndVersionBothNew()
    {
        await _h.SeedDayAsync(Day, OldHours);

        var body = await ReadWhileSentAgainAsync("time_entries_projection", H.BalanceUrl(Year, Month));

        Assert.Equal(NewHours, body.GetProperty("normHoursActual").GetDecimal());
        Assert.Equal(await _h.VersionAsync(Year, Month), body.GetProperty("periodVersion").GetInt64());
    }

    /// <summary>AC-28 (b), Skema, new hours with an old status: <c>approval.version</c> is the new one.
    /// <para><b>Red conditions (mutation):</b> drop the second status read; <c>approval.version</c> is the
    /// old one.</para></summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task Skema_SentAgain_HoursAndVersionBothNew()
    {
        await _h.SeedDayAsync(Day, OldHours);

        var body = await ReadWhileSentAgainAsync("time_entries_projection", H.SkemaUrl(Year, Month));

        Assert.Equal(NewHours, H.SkemaHours(body));
        Assert.Equal(await _h.VersionAsync(Year, Month),
            body.GetProperty("approval").GetProperty("version").GetInt64());
    }

    /// <summary>AC-41, the endpoint's 409 on Skema: every read finds a new version.
    /// <para><b>Red conditions (mutation):</b> return the content when the helper's outcome is
    /// <c>Changing</c>: "Expected: Conflict" / "Actual: OK".</para></summary>
    [Fact]
    [Trait("S152", "GATE")]
    public Task Skema_MonthThatKeepsChanging_Is409_WithNoHours() => AssertMonthChangingAsync(H.SkemaUrl(Year, Month));

    /// <summary>AC-41, compliance. Same mutation as Skema.</summary>
    [Fact]
    [Trait("S152", "GATE")]
    public Task Compliance_MonthThatKeepsChanging_Is409_WithNoHours() =>
        AssertMonthChangingAsync(H.ComplianceUrl(Year, Month));

    /// <summary>AC-41, balance summary. Same mutation as Skema.</summary>
    [Fact]
    [Trait("S152", "GATE")]
    public Task Balance_MonthThatKeepsChanging_Is409_WithNoHours() =>
        AssertMonthChangingAsync(H.BalanceUrl(Year, Month));

    private async Task AssertMonthChangingAsync(string url)
    {
        await _h.SeedDayAsync(Day, OldHours);
        await _h.MakeEveryReadFindANewVersionAsync();

        var rsp = await _h.GetAsLeaderAsync(url);

        Assert.Equal(HttpStatusCode.Conflict, rsp.StatusCode);
        var body = JsonDocument.Parse(await rsp.Content.ReadAsStringAsync()).RootElement;
        // Exactly these two members: the answer holds no hours.
        Assert.Equal(new[] { "error", "message" }, body.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("month_changing", body.GetProperty("error").GetString());
        Assert.Equal("Måneden er ved at blive ændret. Prøv igen.", body.GetProperty("message").GetString());
    }

    private async Task<JsonElement> ReadWhileSentAgainAsync(string table, string url) =>
        await H.OkAsync(await _h.ReadPausedAtAsync(table, url, async p =>
        {
            await _h.SaveDayAsync(p, Day, NewHours);
            await _h.SendAgainAsync(p, Year, Month);
        }));
}
