using System.Text.Json;
using H = StatsTid.Tests.Regression.Approval.S152MonthRaceHarness;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S152 / TASK-15213-T, AC-28, the RED half. In plain language: a leader must only ever see a sent month.
/// Each fact stops the leader's read halfway with a table lock, lets the employee change the month, lets the
/// read go on, and checks that the answer holds neither unsent hours nor hours and send data from two
/// different moments. The month is October 2025, the employee HK/OK24; 7.0 h is the sent figure and 9.0 h
/// the changed one. All of these fail on the code before Sprint 152.
/// </summary>
[Trait("Category", "Docker")]
public sealed class S152MonthRaceRedTests : IAsyncLifetime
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

    /// <summary>(a), team overview: reopened and saved while the hours are being read. The row is the sent
    /// month as it was.
    /// <para><b>Red conditions:</b> on the old code the status is read before the hours, so the row says
    /// sent and carries the unsent figure: "Expected: 7" / "Actual: 9" on <c>normRegistered</c>.</para></summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task TeamOverview_ReopenedAndSaved_ShowsTheSentMonthAsItWas()
    {
        await _h.SeedDayAsync(Day, OldHours);

        var body = await H.OkAsync(await _h.ReadPausedAtAsync(
            "time_entries_projection", H.TeamOverviewUrl(Year, Month), async p =>
            {
                await _h.ReopenAsync(p, Year, Month);
                await _h.SaveDayAsync(p, Day, NewHours);
            }));

        var row = H.EmployeeRow(body);
        Assert.Equal(H.Sent, row.GetProperty("status").GetString());
        Assert.Equal(OldHours, row.GetProperty("normRegistered").GetDecimal());
        Assert.Equal(H.SentFirst, H.Utc(row.GetProperty("submittedAt")));
    }

    /// <summary>(b), team overview: changed and sent again while the hours are being read. Hours and sent
    /// time are both from before (the read is one snapshot).
    /// <para><b>Red conditions:</b> on the old code the row holds the old <c>submittedAt</c> with the new
    /// hours: "Expected: 7" / "Actual: 9" on <c>normRegistered</c>.</para></summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task TeamOverview_SentAgain_NeverNewHoursWithTheOldSentTime()
    {
        await _h.SeedDayAsync(Day, OldHours);

        var body = await H.OkAsync(await _h.ReadPausedAtAsync(
            "time_entries_projection", H.TeamOverviewUrl(Year, Month), async p =>
            {
                await _h.SaveDayAsync(p, Day, NewHours);
                await _h.SendAgainAsync(p, Year, Month);
            }));

        var row = H.EmployeeRow(body);
        Assert.Equal(H.SentFirst, H.Utc(row.GetProperty("submittedAt")));
        Assert.Equal(OldHours, row.GetProperty("normRegistered").GetDecimal());
    }

    /// <summary>(a), the panel's allocation breakdown.
    /// <para><b>Red conditions:</b> on the old code 200 with the unsent figures: "Expected: 7" /
    /// "Actual: 9" on <c>allocated</c>.</para></summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task Breakdown_ReopenedAndSaved_ShowsTheSentMonthAsItWas()
    {
        await _h.SeedDayAsync(Day, OldHours);

        var body = await H.OkAsync(await _h.ReadPausedAtAsync(
            "time_entries_projection", H.BreakdownUrl(Year, Month), async p =>
            {
                await _h.ReopenAsync(p, Year, Month);
                await _h.SaveDayAsync(p, Day, NewHours);
            }));

        Assert.Equal(OldHours, body.GetProperty("allocated").GetDecimal());
        Assert.Equal(OldHours, body.GetProperty("worked").GetDecimal());
    }

    /// <summary>(a), compliance: the month is no longer sent when the read ends, so it is refused.
    /// <para><b>Red conditions:</b> on the old code the month gate has already passed: "Expected: Forbidden"
    /// / "Actual: OK".</para></summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task Compliance_ReopenedAndSaved_IsRefused()
    {
        await _h.SeedDayAsync(Day, OldHours);

        var rsp = await _h.ReadPausedAtAsync(
            "time_entries_projection", H.ComplianceUrl(Year, Month), async p =>
            {
                await _h.ReopenAsync(p, Year, Month);
                await _h.SaveDayAsync(p, Day, NewHours);
            });

        await H.AssertMonthNotSentAsync(rsp);
    }

    /// <summary>(a), balance summary.
    /// <para><b>Red conditions:</b> on the old code 200 with the unsent figure: "Expected: Forbidden" /
    /// "Actual: OK".</para></summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task Balance_ReopenedAndSaved_IsRefused()
    {
        await _h.SeedDayAsync(Day, OldHours);

        var rsp = await _h.ReadPausedAtAsync(
            "time_entries_projection", H.BalanceUrl(Year, Month), async p =>
            {
                await _h.ReopenAsync(p, Year, Month);
                await _h.SaveDayAsync(p, Day, NewHours);
            });

        await H.AssertMonthNotSentAsync(rsp);
    }

    /// <summary>(b), Skema: stopped at the clock times, after the project hours have been read; the project
    /// hours change and the month is sent again. The answer is new in both.
    /// <para><b>Red conditions:</b> on the old code the status is read last, so the old hours carry the new
    /// <c>employeeApprovedAt</c>: the sent-time assertion holds and the hours fail, "Expected: 9" /
    /// "Actual: 7".</para></summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task Skema_SentAgainAfterTheHoursWereRead_NeverOldHoursWithTheNewSentTime()
    {
        await _h.SeedDayAsync(Day, OldHours);

        var body = await H.OkAsync(await _h.ReadPausedAtAsync(
            "work_time_projection", H.SkemaUrl(Year, Month), async p =>
            {
                await _h.SaveProjectHoursAsync(p, Day, NewHours);
                await _h.SendAgainAsync(p, Year, Month);
            }));

        Assert.Equal(H.SentAgain, H.Utc(body.GetProperty("approval").GetProperty("employeeApprovedAt")));
        Assert.Equal(NewHours, H.SkemaHours(body));
    }

    /// <summary>(c), compliance: the previous month is reopened and its last day changed after its status was
    /// read. No finding may rest on the new clock times; the leader is told the 1st was not checked, as for
    /// any unsent previous month.
    /// <para><b>Red conditions:</b> on the old code the 30 September 14:00-22:00 shift is judged and a
    /// DAILY_REST finding dated 2025-10-01 is returned, so <c>Assert.DoesNotContain</c> fails. After the fix,
    /// leaving the neighbour months out of the second status read gives the same failure.</para></summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task Compliance_PreviousMonthReopenedDuringTheRead_ShowsNothingBuiltOnItsNewTimes()
    {
        var lastOfSeptember = new DateOnly(2025, 9, 30);
        await _h.SeedSentMonthAsync(2025, 9);
        await _h.SeedDayAsync(lastOfSeptember, 8m, "07:00");
        await _h.SeedDayAsync(Day, 8m, "07:00");

        var body = await H.OkAsync(await _h.ReadPausedAtAsync(
            "work_time_projection", H.ComplianceUrl(Year, Month), async p =>
            {
                await _h.ReopenAsync(p, 2025, 9);
                await _h.SaveClockTimeAsync(p, lastOfSeptember, "14:00", "22:00");
            }));

        const int dailyRest = (int)StatsTid.SharedKernel.Models.ComplianceViolationType.DAILY_REST;
        Assert.DoesNotContain(new[] { "violations", "warnings" }
            .SelectMany(list => body.GetProperty(list).EnumerateArray()),
            f => f.GetProperty("violationType").GetInt32() == dailyRest);
        Assert.Equal(new[] { "2025-10-01" },
            body.GetProperty("restNotCheckedDays").EnumerateArray().Select(e => e.GetString()));
    }

    /// <summary>(c), Skema, the previous month: reopened and changed after its status was read. Its new edge
    /// day is not served; the still-sent next month's is.
    /// <para><b>Red conditions:</b> on the old code <c>boundaryWorkTime</c> holds 2025-09-30 with the new
    /// times, so the date list is ["2025-09-30","2025-11-01"].</para></summary>
    /// <remarks>After the fix, leaving the neighbour months out of the second status read gives the same
    /// failure.</remarks>
    [Fact]
    [Trait("S152", "RED")]
    public async Task Skema_PreviousMonthReopenedDuringTheRead_OmitsItsNewEdgeDay() =>
        await AssertNeighbourWithheldAsync(2025, 9, new DateOnly(2025, 9, 30), expected: "2025-11-01");

    /// <summary>(c), Skema, the next month.
    /// <para><b>Red conditions:</b> on the old code <c>boundaryWorkTime</c> holds 2025-11-01 with the new
    /// times, so the date list is ["2025-09-30","2025-11-01"].</para></summary>
    /// <remarks>After the fix, leaving the neighbour months out of the second status read gives the same
    /// failure.</remarks>
    [Fact]
    [Trait("S152", "RED")]
    public async Task Skema_NextMonthReopenedDuringTheRead_OmitsItsNewEdgeDay() =>
        await AssertNeighbourWithheldAsync(2025, 11, new DateOnly(2025, 11, 1), expected: "2025-09-30");

    /// <summary>(d), balance: stopped at the vacation balance, after the hours have been read; the month is
    /// reopened, a vacation day saved and the used total raised.
    /// <para><b>Red conditions:</b> on the old code 200 with the raised total: "Expected: Forbidden" /
    /// "Actual: OK". After the fix, moving the second status read to just after the hours gives the same
    /// failure, with the new total.</para></summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task Balance_VacationSavedAfterTheHoursWereRead_IsNeverShown()
    {
        await _h.SeedDayAsync(Day, OldHours);
        await _h.ExecuteAsync(
            """
            INSERT INTO entitlement_balances (employee_id, entitlement_type, entitlement_year, total_quota, used)
            VALUES (@emp, 'VACATION', 2025, 25, 3)
            """, ("emp", H.Emp));

        var rsp = await _h.ReadPausedAtAsync("entitlement_balances", H.BalanceUrl(Year, Month), async p =>
        {
            await _h.ReopenAsync(p, Year, Month);
            await p.ExecuteAsync(
                """
                INSERT INTO absences_projection
                    (event_id, employee_id, date, absence_type, hours, feriedage, agreement_code, ok_version,
                     occurred_at, outbox_id, source)
                VALUES
                    (gen_random_uuid(), @emp, DATE '2025-10-15', 'VACATION', 7.4, 1, 'HK', 'OK24', NOW(), 9000000, 'SKEMA')
                """, ("emp", H.Emp));
            await p.ExecuteAsync(
                "UPDATE entitlement_balances SET used = 4 WHERE employee_id = @emp AND entitlement_type = 'VACATION'",
                ("emp", H.Emp));
        });

        await H.AssertMonthNotSentAsync(rsp);
    }

    /// <summary>October's read with both neighbours sent; the change hits the neighbour between its status
    /// read and its clock-time read (handover on <c>work_time_projection</c>).</summary>
    private async Task AssertNeighbourWithheldAsync(int year, int month, DateOnly edgeDay, string expected)
    {
        await _h.SeedSentMonthAsync(2025, 9);
        await _h.SeedSentMonthAsync(2025, 11);
        await _h.SeedDayAsync(new DateOnly(2025, 9, 30), 8m, "07:00");
        await _h.SeedDayAsync(new DateOnly(2025, 11, 1), 4m, "08:00");
        await _h.SeedDayAsync(Day, 8m, "07:00");

        var body = await H.OkAsync(await _h.ReadPausedAtSecondAsync(
            "work_time_projection", H.SkemaUrl(Year, Month), async p =>
            {
                await _h.ReopenAsync(p, year, month);
                await _h.SaveClockTimeAsync(p, edgeDay, "14:00", "22:00");
            }));

        Assert.Equal(new[] { expected }, H.BoundaryDates(body));
    }
}
