using System.Net;
using H = StatsTid.Tests.Regression.Approval.S152MonthRaceHarness;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S152 / TASK-15213-T, the GUARD half of AC-28 and AC-41: behaviour that holds on the code before Sprint
/// 152 and must still hold after it. Skema reads the month's status last today, so these two schedules are
/// harmless now; once the status is read first, only the second status read keeps them so.
/// </summary>
[Trait("Category", "Docker")]
public sealed class S152MonthRaceGuardTests : IAsyncLifetime
{
    private const int Year = 2025;
    private const int Month = 10;
    private static readonly DateOnly Day = new(2025, 10, 1); // Wednesday

    private H? _h;

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (_h is not null)
            await _h.DisposeAsync();
    }

    private async Task<H> StartSentMonthAsync(DateOnly? today = null)
    {
        _h = await H.StartAsync(today);
        await _h.SeedSentMonthAsync(Year, Month);
        await _h.SeedDayAsync(Day, 7.0m);
        return _h;
    }

    /// <summary>AC-28 (a), Skema: reopened and saved while the project hours are being read.
    /// <para><b>Red conditions (mutation):</b> drop the second status read from the Skema re-read; the answer
    /// is 200 with the unsent 9.0 h: "Expected: Forbidden" / "Actual: OK".</para></summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task Skema_ReopenedAndSaved_IsRefused()
    {
        var h = await StartSentMonthAsync();

        var rsp = await h.ReadPausedAtAsync("time_entries_projection", H.SkemaUrl(Year, Month), async p =>
        {
            await h.ReopenAsync(p, Year, Month);
            await h.SaveDayAsync(p, Day, 9.0m);
        });

        await H.AssertMonthNotSentAsync(rsp);
    }

    /// <summary>AC-28 (b), Skema: changed and sent again while the project hours are being read. Both new.
    /// <para><b>Red conditions (mutation):</b> drop the second status read from the Skema re-read; the new
    /// 9.0 h carry the old <c>employeeApprovedAt</c>: "Expected: 2025-11-02T09:00:00Z" /
    /// "Actual: 2025-11-01T08:00:00Z".</para></summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task Skema_SentAgainBeforeTheHoursWereRead_NeverNewHoursWithTheOldSentTime()
    {
        var h = await StartSentMonthAsync();

        var body = await H.OkAsync(await h.ReadPausedAtAsync(
            "time_entries_projection", H.SkemaUrl(Year, Month), async p =>
            {
                await h.SaveDayAsync(p, Day, 9.0m);
                await h.SendAgainAsync(p, Year, Month);
            }));

        Assert.Equal(9.0m, H.SkemaHours(body));
        Assert.Equal(H.SentAgain, H.Utc(body.GetProperty("approval").GetProperty("employeeApprovedAt")));
    }

    /// <summary>AC-41: "away today" may fail on its own and the team overview still works, with the flag off
    /// on every row. The first read proves the flag is on for the absent employee when the read works.
    /// Today is pinned to Wednesday 11 March 2026.
    /// <para><b>Red conditions (mutation):</b> remove the savepoint around the "away today" read inside the
    /// snapshot transaction; the statements after it fail and the status is not 200.</para></summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task TeamOverview_AwayTodayReadFails_StillAnswersWithTheFlagOff()
    {
        var today = new DateOnly(2026, 3, 11);
        var h = await StartSentMonthAsync(today);
        const string present = "s152race_emp2";
        await h.SeedPeopleAsync(present);
        await h.ExecuteAsync(
            """
            INSERT INTO absences_projection
                (event_id, employee_id, date, absence_type, hours, agreement_code, ok_version, occurred_at, outbox_id, source)
            VALUES (gen_random_uuid(), @emp, @date, 'VACATION', 7.4, 'HK', 'OK24', NOW(), 9000000, 'SKEMA')
            """, ("emp", H.Emp), ("date", today));

        var before = await H.OkAsync(await h.GetAsLeaderAsync(H.TeamOverviewUrl(Year, Month)));
        Assert.True(H.EmployeeRow(before).GetProperty("awayToday").GetBoolean());

        await h.ExecuteAsync("ALTER TABLE absences_projection RENAME TO absences_projection_gone");
        var rsp = await h.GetAsLeaderAsync(H.TeamOverviewUrl(Year, Month));

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        var after = await H.OkAsync(rsp);
        Assert.False(H.EmployeeRow(after).GetProperty("awayToday").GetBoolean());
        Assert.False(H.EmployeeRow(after, present).GetProperty("awayToday").GetBoolean());
        Assert.Equal(7.0m, H.EmployeeRow(after).GetProperty("normRegistered").GetDecimal());
    }
}
