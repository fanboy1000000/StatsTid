using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S152 / TASK-15210-T — the seeding the clock-time facts share: an HK employee under a designated approver
/// (STY02) whose June 2026 month is complete and balanced on its good periods alone. Every weekday except
/// Monday 8 June carries a coverage absence; Monday 8 June carries 7,4 project hours and the work-time periods
/// the fact chooses, written straight into the table (the save refuses an unreadable period).
/// </summary>
public abstract class WorkClockTestBase : SkemaCellClearTestBase
{
    protected const int Year = 2026;
    protected const int Month = 6;

    /// <summary>The good period: 26 640 s = 7,4 h.</summary>
    protected const string GoodStart = "08:00:00";
    protected const string GoodEnd = "15:24:00";

    private static long _seq = 7_000_000;

    protected WorkClockTestBase(SkemaCellClearFixture fx) : base(fx) { }

    protected Task<(string Employee, string Leader)> SeedMonthAsync(params (string Start, string End)[] intervals) =>
        SeedMonthAsync(IntervalsJson(intervals));

    /// <summary>The same month with Monday 8 June's stored JSON given as it stands.</summary>
    protected async Task<(string Employee, string Leader)> SeedMonthAsync(string intervalsJson)
    {
        CalendarAssert.NoHoliday(new DateOnly(Year, Month, 1), new DateOnly(Year, Month, 30));
        var (emp, leader) = await SeedEmployeeUnderLeaderAsync();
        for (var d = new DateOnly(Year, Month, 1); d.Month == Month; d = d.AddDays(1))
            if (d != Mon8 && d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                await InsertCoverageAbsenceAsync(emp, d);
        await InsertProjectHoursAsync(emp, Mon8, 7.4m);
        await InsertIntervalsAsync(emp, Mon8, intervalsJson);
        return (emp, leader);
    }

    protected Task InsertProjectHoursAsync(string emp, DateOnly date, decimal hours) => ExecAsync(
        """
        INSERT INTO time_entries_projection (event_id, employee_id, date, hours, task_id, activity_type, agreement_code,
                                             ok_version, voluntary_unsocial_hours, occurred_at, outbox_id)
        VALUES (gen_random_uuid(), @e, @d, @h, 'S152-TASK', 'NORMAL', 'HK', 'OK26', FALSE, NOW(), @seq)
        """, ("e", emp), ("d", date), ("h", hours), ("seq", Interlocked.Increment(ref _seq)));

    protected Task InsertIntervalsAsync(string emp, DateOnly date, params (string Start, string End)[] intervals) =>
        InsertIntervalsAsync(emp, date, IntervalsJson(intervals));

    private static string IntervalsJson((string Start, string End)[] intervals) =>
        JsonSerializer.Serialize(intervals.Select(i => new { start = i.Start, end = i.End }));

    private Task InsertIntervalsAsync(string emp, DateOnly date, string intervalsJson) => ExecAsync(
        """
        INSERT INTO work_time_projection (employee_id, date, intervals, occurred_at, outbox_id)
        VALUES (@e, @d, @i::jsonb, NOW(), @seq)
        """, ("e", emp), ("d", date),
        ("i", intervalsJson), ("seq", Interlocked.Increment(ref _seq)));

    protected HttpClient SelfClient(string emp) => ClientFor(emp, StatsTidRoles.Employee, LeaderOrg, "HK");

    protected HttpClient LeaderClient(string leader) => ClientFor(leader, StatsTidRoles.LocalLeader, LeaderOrg, "HK");

    /// <summary>The reader of the month behind the breakdown. A leader sees nothing of an unsent month, so for a
    /// draft the approver also holds HR in the organisation.</summary>
    protected async Task<HttpClient> BreakdownClientAsync(string leader, string status)
    {
        if (status != "DRAFT")
            return LeaderClient(leader);
        await ExecAsync(
            """
            INSERT INTO role_assignments (user_id, role_id, org_id, scope_type, assigned_by)
            VALUES (@l, 'LOCAL_HR', 'STY02', 'ORG_ONLY', 'TEST')
            """, ("l", leader));
        return ClientFor(leader, StatsTidRoles.LocalHR, LeaderOrg, "HK");
    }

    protected Task<JsonElement> BreakdownAsync(HttpClient client, string emp) =>
        GetJsonAsync(client, $"/api/approval/{emp}/allocation-breakdown?year={Year}&month={Month}");

    protected async Task<JsonElement> TeamRowAsync(string leader, string emp)
    {
        var body = await GetJsonAsync(LeaderClient(leader), $"/api/approval/team-overview?year={Year}&month={Month}");
        return body.GetProperty("employees").EnumerateArray().Single(r => r.GetProperty("employeeId").GetString() == emp);
    }

    protected async Task<decimal> YearOverviewWorkedAsync(string emp)
    {
        var body = await GetJsonAsync(SelfClient(emp), $"/api/balance/{emp}/year-overview?year={Year}");
        return body.GetProperty("months").EnumerateArray()
            .Single(m => m.GetProperty("month").GetInt32() == Month)
            .GetProperty("workedHours").GetDecimal();
    }

    protected Task<HttpResponseMessage> SendAsync(string emp) =>
        SelfClient(emp).PostAsJsonAsync("/api/approval/send", new { employeeId = emp, year = Year, month = Month });

    protected Task<Guid> PeriodIdAsync(string emp) => GuidAsync(
        "SELECT period_id FROM approval_periods WHERE employee_id = @e", emp);

    private async Task<Guid> GuidAsync(string sql, string emp)
    {
        await using var conn = new Npgsql.NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): the SQL is a compile-time test constant; values go through parameters.
#pragma warning disable CA2100
        await using var cmd = new Npgsql.NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        cmd.Parameters.AddWithValue("e", emp);
        return (Guid)(await cmd.ExecuteScalarAsync())!;
    }

    /// <summary>Approve as the reader of a period row written by SQL, whose version is 1 (plan C1).</summary>
    protected async Task<HttpResponseMessage> ApproveAsync(string leader, string emp)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/approval/{await PeriodIdAsync(emp)}/approve");
        request.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        return await LeaderClient(leader).SendAsync(request);
    }

    /// <summary>The names of the parts of <see cref="SkemaCellClearTestBase.StoredStateAsync"/> that differ.</summary>
    protected static string[] ChangedParts(string before, string after)
    {
        var old = JsonDocument.Parse(before).RootElement;
        return JsonDocument.Parse(after).RootElement.EnumerateObject()
            .Where(part => old.GetProperty(part.Name).GetRawText() != part.Value.GetRawText())
            .Select(part => part.Name).Order(StringComparer.Ordinal).ToArray();
    }

    /// <summary>The refusal of a send or an approval: 422 naming Monday 8 June, and nothing written.</summary>
    protected async Task AssertUnreadableAsync(HttpResponseMessage rsp, string emp, string before)
    {
        var body = await RefusalAsync(rsp, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("work_time_interval_unreadable", body.GetProperty("error").GetString());
        Assert.Equal(new[] { D(Mon8) }, body.GetProperty("days").EnumerateArray().Select(d => d.GetString()).ToArray());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("message").GetString()));
        Assert.Equal(before, await StoredStateAsync(emp));
    }
}
