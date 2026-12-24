using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S157 TASK-15704-T: the month token (PLAN-s157 contract K1; REF criteria 18, 21, 22, 22a, 23 server, 24). The month
/// read answers <c>monthToken</c>, a fingerprint of the month's content; both sends take it back and compare it for exact
/// equality under the person's lock, before any judgement of the content and before any write. A mismatch is 409
/// <c>month_changed_since_read</c>. The absent token is as today. The test months are May 2026, past on the pinned clock
/// (Monday 1 June 2026). The token's text is pinned byte for byte by <c>MonthTokenFunctionTests</c> (Unit, GATE); here
/// tokens are compared only for equal or different, through the real read. Docker-gated: <b>CI-pending</b>.
/// </summary>
public abstract class MonthTokenTestBase : SkemaCellClearTestBase
{
    protected MonthTokenTestBase(SkemaCellClearFixture fx) : base(fx) { }

    protected static DateOnly May(int day) => new(2026, 5, day);

    protected const string NotServed = "no-monthToken-served";

    protected Task<JsonElement> ReadMayAsync(string emp, HttpClient? client = null) =>
        MonthAsync(emp, client, year: 2026, month: 5);

    /// <summary>The served token; the failure text is what a RED run shows today.</summary>
    protected static string TokenOf(JsonElement month)
    {
        Assert.True(month.TryGetProperty("monthToken", out var t), "the month read serves no monthToken");
        var token = t.GetString();
        Assert.Matches("^[0-9a-f]{64}$", token!);
        return token!;
    }

    /// <summary>The token if served, else a text that matches no month: for a RED test that states the behaviour before
    /// it reads the field. Every such test asserts <see cref="TokenOf"/> afterwards.</summary>
    protected static string TokenOrPlaceholder(JsonElement month) =>
        month.TryGetProperty("monthToken", out var t) ? t.GetString()! : NotServed;

    /// <summary>Every row of the three lists as sorted text, for "the content is the same" premises.</summary>
    protected static string[] ContentOf(JsonElement month) =>
        new[] { "entries", "absences", "workTime" }
            .SelectMany(list => month.GetProperty(list).EnumerateArray().Select(e => $"{list}:{e.GetRawText()}"))
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToArray();

    protected HttpClient Admin(string actor = "admin_s157")
    {
        var client = Fx.Host.CreateClient();
        var token = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid", Audience = "statstid", SigningKey = DevFallbackSigningKey, ExpirationMinutes = 60,
        }).GenerateToken(
            employeeId: actor, name: actor, role: StatsTidRoles.GlobalAdmin, agreementCode: "AC", orgId: "/",
            scopes: new[] { new RoleScope(StatsTidRoles.GlobalAdmin, "/", "GLOBAL") });
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    // ── Seeding ──

    /// <summary>A TIME_POST VACATION row on every working day of May except <paramref name="except"/>: coverage for the
    /// send check, with no hours and no clock times, so nothing else is judged.</summary>
    protected async Task CoverMayExceptAsync(string emp, params DateOnly[] except)
    {
        for (var d = May(1); d.Month == 5; d = d.AddDays(1))
        {
            if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || DanishCalendar.IsHoliday(d) || except.Contains(d))
                continue;
            await InsertCoverageAbsenceAsync(emp, d, "AC");
        }
    }

    /// <summary>An entry with no project, written by the production path (outbox event and projection row in one
    /// transaction); the Skema save cannot post one.</summary>
    protected async Task EntryWithoutProjectAsync(string emp, DateOnly date, decimal hours)
    {
        var @event = new TimeEntryRegistered
        {
            EmployeeId = emp, Date = date, Hours = hours, TaskId = null, ActivityType = "NORMAL",
            AgreementCode = "AC", OkVersion = "OK26",
        };
        var outbox = new PostgresEventStore(Fx.Db, new OutboxServiceContext("backend-api"));
        await using var conn = Fx.Db.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var oid = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"employee-{emp}", @event);
        await new TimeEntryProjectionRepository(Fx.Db).InsertAsync(conn, tx, @event, oid);
        await tx.CommitAsync();
    }

    protected static object Periods(params (string Start, string End)[] periods) =>
        periods.Select(p => new { start = p.Start, end = p.End }).ToArray();

    /// <summary>The "rich month": Monday 4 May two entries (3.7 h PRJ-1, 3.7 h PRJ-A) and two clock periods (3 h + 4.4 h
    /// = 7.4 h); Tuesday 5 an entry without a project; Wednesday 6 a VACATION 7.4 h (1 vacation day, 7.4 / 7.4);
    /// Thursday 7 a SICK_DAY 7.4 h (no vacation days).</summary>
    protected async Task SeedRichMayAsync(string emp)
    {
        var body = new
        {
            year = 2026,
            month = 5,
            entries = new[]
            {
                new { date = D(May(4)), projectCode = "PRJ-1", hours = 3.7m },
                new { date = D(May(4)), projectCode = "PRJ-A", hours = 3.7m },
            },
            absences = new[]
            {
                new { date = D(May(6)), absenceType = "VACATION", hours = 7.4m },
                new { date = D(May(7)), absenceType = "SICK_DAY", hours = 7.4m },
            },
            workTime = new[] { new { date = D(May(4)), intervals = Periods(("08:00", "11:00"), ("11:30", "15:54")) } },
        };
        await SaveOkAsync(emp, body, "the rich month");
        await EntryWithoutProjectAsync(emp, May(5), 7.4m);
    }

    /// <summary>A whole-May approval period written by SQL.</summary>
    protected async Task<Guid> InsertMayPeriodAsync(string emp, string status)
    {
        var id = Guid.NewGuid();
        await ExecAsync(
            """
            INSERT INTO approval_periods (period_id, employee_id, org_id, period_start, period_end, period_type, status,
                                          agreement_code, ok_version)
            VALUES (@id, @e, @org, DATE '2026-05-01', DATE '2026-05-31', 'MONTHLY', @st, 'AC', 'OK26')
            """, ("id", id), ("e", emp), ("org", Org), ("st", status));
        return id;
    }

    // ── Sending ──

    /// <summary>One of the two send routes: <c>"month"</c> is POST /api/approval/send, <c>"by-id"</c> is
    /// POST /api/approval/{id}/employee-approve (which needs a period). <paramref name="token"/> null sends no
    /// <c>monthToken</c> member unless <paramref name="explicitNull"/>.</summary>
    protected async Task<HttpResponseMessage> SendAsync(
        HttpClient client, string route, string emp, Guid? periodId, string? token, DateOnly[]? ack = null,
        bool explicitNull = false)
    {
        var body = new Dictionary<string, object?>();
        if (route == "month")
        {
            body["employeeId"] = emp;
            body["year"] = 2026;
            body["month"] = 5;
        }

        if (token is not null || explicitNull)
            body["monthToken"] = token;
        if (ack is not null)
            body["acknowledgedBlankDays"] = ack.Select(D).ToArray();
        var url = route == "month" ? "/api/approval/send" : $"/api/approval/{periodId}/employee-approve";
        return await client.PostAsJsonAsync(url, body);
    }

    /// <summary>409 with exactly <c>error</c> and <c>message</c> of K1.</summary>
    protected static async Task AssertMonthChangedAsync(HttpResponseMessage rsp)
    {
        var raw = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.Conflict, $"expected 409 month_changed_since_read, got {(int)rsp.StatusCode}: {raw}");
        var root = JsonDocument.Parse(raw).RootElement;
        Assert.Equal(new[] { "error", "message" }, root.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToArray());
        Assert.Equal("month_changed_since_read", root.GetProperty("error").GetString());
        Assert.Equal("Måneden er ændret, siden den blev læst. Se timerne igennem, og send den igen.",
            root.GetProperty("message").GetString());
    }

    protected static async Task AssertSentAsync(HttpResponseMessage rsp)
    {
        var raw = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.OK, $"expected 200, got {(int)rsp.StatusCode}: {raw}");
        Assert.Equal("EMPLOYEE_APPROVED", JsonDocument.Parse(raw).RootElement.GetProperty("status").GetString());
    }

    /// <summary>No period row (or the one inserted, still DRAFT at version 1), no event on the month's stream and no
    /// audit line.</summary>
    protected async Task AssertNothingWrittenAsync(string emp, Guid? insertedPeriod)
    {
        if (insertedPeriod is null)
            Assert.Equal(0L, await ScalarLongAsync("SELECT COUNT(*) FROM approval_periods WHERE employee_id = @e", ("e", emp)));
        else
            Assert.Equal(1L, await ScalarLongAsync(
                "SELECT COUNT(*) FROM approval_periods WHERE period_id = @p AND status = 'DRAFT' AND version = 1", ("p", insertedPeriod.Value)));
        Assert.Equal(0L, await ScalarLongAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @s", ("s", $"approval-{emp}-2026-05-01")));
        Assert.Equal(0L, await ScalarLongAsync("SELECT COUNT(*) FROM approval_audit WHERE actor_id = @e", ("e", emp)));
    }
}

[Trait("Category", "Docker")]
public sealed class MonthTokenTests : MonthTokenTestBase, IClassFixture<SkemaCellClearFixture>
{
    public MonthTokenTests(SkemaCellClearFixture fx) : base(fx) { }

    // ════════════════════════════════════════════════════════════════════════════════
    //  REF criterion 21: the token table, one test per row, through the real read
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary>A new value and a changed value each change the token (row "A new or changed value").
    /// Red conditions: "the month read serves no monthToken". Mutation: the entry lines left out of the text.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task NewAndChangedValue_ChangeTheToken()
    {
        var emp = await SeedEmployeeAsync();
        await SeedRichMayAsync(emp);
        var before = await ReadMayAsync(emp);

        await SaveOkAsync(emp, Save(entries: new[] { (May(8), "PRJ-1", 2.0m) }, year: 2026, month: 5), "a new value");
        var added = await ReadMayAsync(emp);
        await SaveOkAsync(emp, Save(entries: new[] { (May(8), "PRJ-1", 3.0m) }, year: 2026, month: 5), "a changed value");
        var changed = await ReadMayAsync(emp);

        Assert.NotEqual(ContentOf(before), ContentOf(added));
        Assert.NotEqual(ContentOf(added), ContentOf(changed));
        var tokens = new[] { TokenOf(before), TokenOf(added), TokenOf(changed) };
        Assert.Equal(3, tokens.Distinct().Count());
    }

    /// <summary>Removing hours, an absence or clock times changes the token (row "A removal"): the row leaves the list.
    /// Red conditions: "the month read serves no monthToken". Mutation: cleared rows kept in the text.</summary>
    [Theory]
    [Trait("S157", "RED")]
    [InlineData("hours")]
    [InlineData("absence")]
    [InlineData("clock")]
    public async Task Removal_ChangesTheToken(string what)
    {
        var emp = await SeedEmployeeAsync();
        await SeedRichMayAsync(emp);
        var before = await ReadMayAsync(emp);

        var body = what switch
        {
            "hours" => Save(clearEntries: new[] { (May(4), "PRJ-A") }, year: 2026, month: 5),
            "absence" => Save(clearAbsences: new[] { (May(7), "SICK_DAY") }, year: 2026, month: 5),
            _ => Save(clearWorkTime: new[] { May(4) }, year: 2026, month: 5),
        };
        await SaveOkAsync(emp, body, $"clear {what}");
        var after = await ReadMayAsync(emp);

        Assert.Equal(ContentOf(before).Length - 1, ContentOf(after).Length);
        Assert.NotEqual(TokenOf(before), TokenOf(after));
    }

    /// <summary>Removing an empty cell changes nothing (row "Removing an empty cell: No").
    /// Red conditions: "the month read serves no monthToken". Mutation: a clear of nothing writes a row into the text.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task ClearOfAnEmptyCell_KeepsTheToken()
    {
        var emp = await SeedEmployeeAsync();
        await SeedRichMayAsync(emp);
        var before = await ReadMayAsync(emp);

        await SaveOkAsync(emp, Save(
            clearEntries: new[] { (May(8), "PRJ-1") }, clearAbsences: new[] { (May(8), "VACATION") },
            clearWorkTime: new[] { May(8) }, year: 2026, month: 5), "clear nothing");
        var after = await ReadMayAsync(emp);

        Assert.Equal(ContentOf(before), ContentOf(after));
        Assert.Equal(TokenOf(before), TokenOf(after));
    }

    /// <summary>The same content reads to the same token: two reads, the same values saved again, and 7.4 to 8 and back
    /// to 7.4 (row "The same value saved again").
    /// Red conditions: "the month read serves no monthToken". Mutation: an event or outbox id in the text.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task SameValueAgain_KeepsTheToken()
    {
        var emp = await SeedEmployeeAsync();
        await SeedRichMayAsync(emp);
        var first = await ReadMayAsync(emp);
        var second = await ReadMayAsync(emp);

        await SeedRichSaveAgainAsync(emp);
        var again = await ReadMayAsync(emp);
        await SaveOkAsync(emp, Save(entries: new[] { (May(4), "PRJ-1", 8m) }, year: 2026, month: 5), "changed");
        await SaveOkAsync(emp, Save(entries: new[] { (May(4), "PRJ-1", 3.7m) }, year: 2026, month: 5), "and back");
        var back = await ReadMayAsync(emp);

        Assert.Equal(ContentOf(first), ContentOf(again));
        Assert.Equal(ContentOf(first), ContentOf(back));
        var token = TokenOf(first);
        Assert.Equal(token, TokenOf(second));
        Assert.Equal(token, TokenOf(again));
        Assert.Equal(token, TokenOf(back));
    }

    private Task SeedRichSaveAgainAsync(string emp) => SaveOkAsync(emp, new
    {
        year = 2026,
        month = 5,
        entries = new[]
        {
            new { date = D(May(4)), projectCode = "PRJ-1", hours = 3.7m },
            new { date = D(May(4)), projectCode = "PRJ-A", hours = 3.7m },
        },
        absences = new[] { new { date = D(May(6)), absenceType = "VACATION", hours = 7.4m } },
        workTime = new[] { new { date = D(May(4)), intervals = Periods(("08:00", "11:00"), ("11:30", "15:54")) } },
    }, "the same values again");

    /// <summary>New clock times with the same day total change the token (row "Work time").
    /// Red conditions: "the month read serves no monthToken". Mutation: work time left out, or only its day total.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task ClockTimesMoved_SameTotal_ChangeTheToken()
    {
        var emp = await SeedEmployeeAsync();
        await SeedRichMayAsync(emp);
        var before = await ReadMayAsync(emp);

        await SaveOkAsync(emp, new
        {
            year = 2026,
            month = 5,
            workTime = new[] { new { date = D(May(4)), intervals = Periods(("09:00", "12:00"), ("12:30", "16:54")) } },
        }, "the same 7.4 h, one hour later");
        var after = await ReadMayAsync(emp);

        Assert.NotEqual(ContentOf(before), ContentOf(after));
        Assert.NotEqual(TokenOf(before), TokenOf(after));
    }

    /// <summary>A project row hidden in the row preferences changes nothing, its hours still being in the list (row
    /// "A project row hidden or shown: No").
    /// Red conditions: "the month read serves no monthToken". Mutation: the text made from the visible rows.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task HidingRows_KeepsTheToken()
    {
        var emp = await SeedEmployeeAsync();
        await SeedRichMayAsync(emp);
        var before = await ReadMayAsync(emp);
        Assert.False(before.GetProperty("rowPreferences").GetProperty("configured").GetBoolean());

        var put = await EmployeeClient(emp).PutAsJsonAsync($"/api/skema/{emp}/row-preferences",
            new { projects = Array.Empty<object>(), absenceTypes = Array.Empty<object>() });
        await AssertStatusAsync(put, HttpStatusCode.OK, "hide every row");
        var after = await ReadMayAsync(emp);

        Assert.True(after.GetProperty("rowPreferences").GetProperty("configured").GetBoolean());
        Assert.Equal(0, after.GetProperty("rowPreferences").GetProperty("projects").GetArrayLength());
        Assert.Equal(ContentOf(before), ContentOf(after));
        Assert.Equal(TokenOf(before), TokenOf(after));
    }

    /// <summary>The same hours saved by HR on the person's behalf change the token (row "HR saves on behalf").
    /// Red conditions: "the month read serves no monthToken". Mutation: rows written by another actor left out.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task HrSaveOnBehalf_ChangesTheToken()
    {
        var emp = await SeedEmployeeAsync();
        await SeedRichMayAsync(emp);
        var before = await ReadMayAsync(emp);

        await SaveOkAsync(emp, Save(entries: new[] { (May(8), "PRJ-1", 2.0m) }, year: 2026, month: 5),
            "HR saves for the person", ClientFor("hr_s157", StatsTidRoles.LocalHR, Org));
        var after = await ReadMayAsync(emp);

        Assert.NotEqual(ContentOf(before), ContentOf(after));
        Assert.NotEqual(TokenOf(before), TokenOf(after));
    }

    /// <summary>Vacation days revalued under unchanged hours (1 to 2, by SQL: the column an administrator's change
    /// overwrites) change the token (row "Vacation days revalued").
    /// Red conditions: "the month read serves no monthToken". Mutation: vacation days left out of the text (M7).</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task VacationDaysRevalued_ChangeTheToken()
    {
        var emp = await SeedEmployeeAsync();
        await SeedRichMayAsync(emp);
        var before = await ReadMayAsync(emp);

        await ExecAsync("UPDATE absences_projection SET feriedage = 2 WHERE employee_id = @e AND absence_type = 'VACATION'", ("e", emp));
        var after = await ReadMayAsync(emp);

        var vacation = after.GetProperty("absences").EnumerateArray().Single(a => a.GetProperty("absenceType").GetString() == "VACATION");
        Assert.Equal((7.4m, 2m), (vacation.GetProperty("hours").GetDecimal(), vacation.GetProperty("feriedage").GetDecimal()));
        Assert.NotEqual(TokenOf(before), TokenOf(after));
    }

    /// <summary>A month sent, then rejected, and a month sent, then reopened, by somebody else, read differently at each
    /// step (row "The month sent, rejected or reopened").
    /// Red conditions: "the month read serves no monthToken". Mutation: the period line left out of the text.</summary>
    [Theory]
    [Trait("S157", "RED")]
    [InlineData("reject")]
    [InlineData("reopen")]
    public async Task SentAndReturnedBySomebodyElse_ChangesTheToken(string action)
    {
        var emp = await SeedEmployeeAsync();
        await CoverMayExceptAsync(emp);
        var open = await ReadMayAsync(emp);

        await AssertSentAsync(await SendAsync(Admin(), "month", emp, null, token: null));
        var sent = await ReadMayAsync(emp);
        var periodId = sent.GetProperty("approval").GetProperty("periodId").GetGuid();
        // Another administrator: the sender of a month cannot approve or reject it.
        var rsp = await Admin("admin_s157_other").PostMonthActionAsync(Fx.ConnectionString, periodId, action, new { reason = "S157" });
        await AssertStatusAsync(rsp, HttpStatusCode.OK, action);
        var returned = await ReadMayAsync(emp);

        Assert.NotEqual(sent.GetProperty("approval").GetProperty("status").GetString(),
            returned.GetProperty("approval").GetProperty("status").GetString());
        Assert.Equal(ContentOf(sent), ContentOf(returned));
        Assert.Equal(3, new[] { TokenOf(open), TokenOf(sent), TokenOf(returned) }.Distinct().Count());
    }

    /// <summary>Accepted blank days reach the token through the month's version: send a DRAFT month with a blank day
    /// accepted, reopen it, and it is DRAFT again with the same content, the same id and a higher version (row
    /// "Accepted blank days: Yes, through the version").
    /// Red conditions: "the month read serves no monthToken". Mutation: the version left out of the period line.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task BlankDaysAcceptedThenReopened_ChangesTheTokenThroughTheVersion()
    {
        var emp = await SeedEmployeeAsync();
        await CoverMayExceptAsync(emp, May(8));
        var periodId = await InsertMayPeriodAsync(emp, "DRAFT");
        var before = await ReadMayAsync(emp);

        await AssertSentAsync(await SendAsync(EmployeeClient(emp), "by-id", emp, periodId, token: null, ack: new[] { May(8) }));
        var rsp = await EmployeeClient(emp).PostMonthActionAsync(Fx.ConnectionString, periodId, "reopen", new { reason = "S157" });
        await AssertStatusAsync(rsp, HttpStatusCode.OK, "reopen");
        var after = await ReadMayAsync(emp);

        Assert.Equal("DRAFT", after.GetProperty("approval").GetProperty("status").GetString());
        Assert.Equal(1L, before.GetProperty("approval").GetProperty("version").GetInt64());
        Assert.Equal(3L, after.GetProperty("approval").GetProperty("version").GetInt64());
        Assert.Equal(ContentOf(before), ContentOf(after));
        Assert.NotEqual(TokenOf(before), TokenOf(after));
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  REF criterion 21: one test per field of the model, and the fields that are not in it
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary>Each field of K1's text changed alone, by SQL, changes the served token. Each case first asserts that
    /// exactly one row changed.
    /// Red conditions: "the month read serves no monthToken". Mutation: that field left out of the text.</summary>
    [Theory]
    [Trait("S157", "RED")]
    [InlineData("entry date", "UPDATE time_entries_projection SET date = DATE '2026-05-08' WHERE employee_id = @e AND task_id = 'PRJ-1'")]
    [InlineData("entry project", "UPDATE time_entries_projection SET task_id = 'PRJ-B' WHERE employee_id = @e AND task_id = 'PRJ-1'")]
    [InlineData("entry project removed", "UPDATE time_entries_projection SET task_id = NULL WHERE employee_id = @e AND task_id = 'PRJ-1'")]
    [InlineData("entry hours", "UPDATE time_entries_projection SET hours = 3.8 WHERE employee_id = @e AND task_id = 'PRJ-1'")]
    [InlineData("absence date", "UPDATE absences_projection SET date = DATE '2026-05-08' WHERE employee_id = @e AND absence_type = 'SICK_DAY'")]
    [InlineData("absence type", "UPDATE absences_projection SET absence_type = 'CARE_DAY' WHERE employee_id = @e AND absence_type = 'SICK_DAY'")]
    [InlineData("absence hours", "UPDATE absences_projection SET hours = 3.7 WHERE employee_id = @e AND absence_type = 'SICK_DAY'")]
    [InlineData("vacation days from none to 0", "UPDATE absences_projection SET feriedage = 0 WHERE employee_id = @e AND absence_type = 'SICK_DAY'")]
    [InlineData("work date", "UPDATE work_time_projection SET date = DATE '2026-05-08' WHERE employee_id = @e")]
    [InlineData("work period end", """UPDATE work_time_projection SET intervals = '[{"start":"08:00","end":"11:01"},{"start":"11:30","end":"15:54"}]'::jsonb WHERE employee_id = @e""")]
    [InlineData("work periods swapped", """UPDATE work_time_projection SET intervals = '[{"start":"11:30","end":"15:54"},{"start":"08:00","end":"11:00"}]'::jsonb WHERE employee_id = @e""")]
    [InlineData("month status", "UPDATE approval_periods SET status = 'REJECTED' WHERE employee_id = @e")]
    [InlineData("month version", "UPDATE approval_periods SET version = 2 WHERE employee_id = @e")]
    [InlineData("month id", "UPDATE approval_periods SET period_id = gen_random_uuid() WHERE employee_id = @e")]
    public async Task EachModelField_ChangedAlone_ChangesTheToken(string field, string sql)
    {
        var emp = await SeedEmployeeAsync();
        await SeedRichMayAsync(emp);
        await InsertMayPeriodAsync(emp, "DRAFT");
        var before = await ReadMayAsync(emp);

        Assert.True(await RowsChangedAsync(sql, emp) == 1, $"premise: '{field}' changed one row");
        var after = await ReadMayAsync(emp);

        Assert.NotEqual(TokenOf(before), TokenOf(after));
    }

    /// <summary>An entry's activity type and its start and end time are not in the token: the month never shows them
    /// (ruling 34).
    /// Red conditions: "the month read serves no monthToken". Mutation: activity type or times added to the text.</summary>
    [Theory]
    [Trait("S157", "RED")]
    [InlineData("UPDATE time_entries_projection SET activity_type = 'TRAVEL' WHERE employee_id = @e AND task_id = 'PRJ-1'")]
    [InlineData("UPDATE time_entries_projection SET start_time = '09:00', end_time = '10:00' WHERE employee_id = @e AND task_id = 'PRJ-1'")]
    public async Task FieldsTheMonthNeverShows_KeepTheToken(string sql)
    {
        var emp = await SeedEmployeeAsync();
        await SeedRichMayAsync(emp);
        var before = await ReadMayAsync(emp);

        Assert.Equal(1, await RowsChangedAsync(sql, emp));
        var after = await ReadMayAsync(emp);

        Assert.Equal(TokenOf(before), TokenOf(after));
    }

    private async Task<int> RowsChangedAsync(string sql, string emp)
    {
        await using var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): the SQL text is written in this class's InlineData; values go in as parameters.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        cmd.Parameters.AddWithValue("e", emp);
        return await cmd.ExecuteNonQueryAsync();
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  REF criterion 22a: an unchanged real month is accepted by both real sends
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary>Several entries on one day, an entry without a project, absences with and without vacation days and two
    /// clock periods: the read's token is accepted by the send, on each route.
    /// Red conditions: "the month read serves no monthToken". Mutation: the send makes the token from other rows than
    /// the read (another order, rounding or field), so the unchanged month is refused.</summary>
    [Theory]
    [Trait("S157", "RED")]
    [InlineData("month")]
    [InlineData("by-id")]
    public async Task UnchangedRichMonth_IsAcceptedWithItsToken(string route)
    {
        var emp = await SeedEmployeeAsync();
        await SeedRichMayAsync(emp);
        await CoverMayExceptAsync(emp, May(4), May(5), May(6), May(7));
        Guid? period = route == "by-id" ? await InsertMayPeriodAsync(emp, "DRAFT") : null;
        var month = await ReadMayAsync(emp);
        Assert.Equal(3, month.GetProperty("entries").GetArrayLength());
        Assert.Equal(1, month.GetProperty("workTime").GetArrayLength());
        Assert.Equal(2, month.GetProperty("workTime")[0].GetProperty("intervals").GetArrayLength());

        var rsp = await SendAsync(EmployeeClient(emp), route, emp, period, TokenOrPlaceholder(month));

        await AssertSentAsync(rsp);
        TokenOf(month);
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  REF criterion 18: the server's check
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary>The 7 lands after the page's read and before the send: a save changes a day (7.4 h to 8 h, clock times
    /// with it), the send with the old token is 409 and writes nothing; the new read's token is accepted.
    /// Red conditions: "expected 409 month_changed_since_read, got 200". Mutation: the send does not compare.</summary>
    [Theory]
    [Trait("S157", "RED")]
    [InlineData("month")]
    [InlineData("by-id")]
    public async Task SavedBetweenReadAndSend_IsRefused_AndNothingIsWritten(string route)
    {
        var emp = await SeedEmployeeAsync();
        await CoverMayExceptAsync(emp, May(4));
        await SaveOkAsync(emp, Save(entries: new[] { (May(4), "PRJ-1", 7.4m) },
            workTime: new[] { (May(4), "08:00", "15:24") }, year: 2026, month: 5), "7.4 h");
        Guid? period = route == "by-id" ? await InsertMayPeriodAsync(emp, "DRAFT") : null;
        var read = await ReadMayAsync(emp);
        await SaveOkAsync(emp, Save(entries: new[] { (May(4), "PRJ-1", 8m) },
            workTime: new[] { (May(4), "08:00", "16:00") }, year: 2026, month: 5), "8 h");

        var stale = await SendAsync(EmployeeClient(emp), route, emp, period, TokenOrPlaceholder(read));

        await AssertMonthChangedAsync(stale);
        TokenOf(read);
        await AssertNothingWrittenAsync(emp, period);
        var fresh = await ReadMayAsync(emp);
        await AssertSentAsync(await SendAsync(EmployeeClient(emp), route, emp, period, TokenOf(fresh)));
    }

    /// <summary>The check is made under the person's lock. A second connection holds the lock, the send is seen waiting
    /// for it, a row is changed and committed with the lock's release: 409.
    /// Red conditions: "expected 409 month_changed_since_read, got 200". Mutation (M9): the send reads and compares
    /// before it takes the lock, so it reads the old row and answers 200.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task ChangedWhileTheSendWaitsForTheLock_IsRefused()
    {
        var emp = await SeedEmployeeAsync();
        await CoverMayExceptAsync(emp);
        var read = await ReadMayAsync(emp);

        await using var holder = new NpgsqlConnection(Fx.ConnectionString);
        await holder.OpenAsync();
        await using var tx = await holder.BeginTransactionAsync();
        await using (var take = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext('employee-' || @e))", holder, tx))
        {
            take.Parameters.AddWithValue("e", emp);
            await take.ExecuteNonQueryAsync();
        }

        var send = SendAsync(EmployeeClient(emp), "month", emp, null, TokenOrPlaceholder(read));
        await WaitUntilBlockedByAsync(holder.ProcessID, send);
        await using (var change = new NpgsqlCommand(
            "UPDATE absences_projection SET hours = 3.7 WHERE employee_id = @e AND date = DATE '2026-05-04'", holder, tx))
        {
            change.Parameters.AddWithValue("e", emp);
            Assert.Equal(1, await change.ExecuteNonQueryAsync());
        }

        await tx.CommitAsync();

        await AssertMonthChangedAsync(await send.WaitAsync(TimeSpan.FromSeconds(30)));
        TokenOf(read);
        await AssertNothingWrittenAsync(emp, null);
    }

    private async Task WaitUntilBlockedByAsync(int holderPid, Task<HttpResponseMessage> request)
    {
        await using var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            await using var cmd = new NpgsqlCommand(
                "SELECT COUNT(*) FROM pg_stat_activity WHERE @p = ANY(pg_blocking_pids(pid)) AND wait_event = 'advisory'", conn);
            cmd.Parameters.AddWithValue("p", holderPid);
            if ((long)(await cmd.ExecuteScalarAsync())! > 0)
                return;
            if (request.IsCompleted)
                Assert.Fail($"the send answered {(int)(await request).StatusCode} instead of waiting for the person's lock");
            await Task.Delay(50);
        }

        Assert.Fail("timed out after 20 s: the send was never seen waiting for the person's lock");
    }

    /// <summary>An empty or made-up text is a token that does not match; nothing is written. Another employee with the
    /// same text is refused by access (403) first, the control being the owner's own 409.
    /// Red conditions: "expected 409 month_changed_since_read, got 200". Mutation: an empty text is treated as absent.
    /// </summary>
    [Theory]
    [Trait("S157", "RED")]
    [InlineData("month", "")]
    [InlineData("month", "0000000000000000000000000000000000000000000000000000000000000000")]
    [InlineData("by-id", "made-up")]
    [InlineData("by-id", "")]
    public async Task EmptyOrMadeUpToken_IsRefused(string route, string token)
    {
        var emp = await SeedEmployeeAsync();
        var other = await SeedEmployeeAsync();
        await CoverMayExceptAsync(emp);
        Guid? period = route == "by-id" ? await InsertMayPeriodAsync(emp, "DRAFT") : null;

        var stranger = await SendAsync(EmployeeClient(other), route, emp, period, token);
        await AssertStatusAsync(stranger, HttpStatusCode.Forbidden, "another employee's send");
        var rsp = await SendAsync(EmployeeClient(emp), route, emp, period, token);

        await AssertMonthChangedAsync(rsp);
        await AssertNothingWrittenAsync(emp, period);
    }

    /// <summary>The status check comes first: a month already sent answers its own 409, not the token's.
    /// Mutation: the token check placed before the source-state gate.</summary>
    [Fact]
    [Trait("S157", "GUARD")]
    public async Task AlreadySentMonth_AnswersTheStatusRefusal_NotTheToken()
    {
        var emp = await SeedEmployeeAsync();
        await CoverMayExceptAsync(emp);
        await AssertSentAsync(await SendAsync(EmployeeClient(emp), "month", emp, null, token: null));

        var rsp = await SendAsync(EmployeeClient(emp), "month", emp, null, "made-up");

        var root = await RefusalAsync(rsp, HttpStatusCode.Conflict);
        Assert.StartsWith("Cannot send period with status EMPLOYEE_APPROVED", root.GetProperty("error").GetString());
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  REF criterion 23 (server): the token is judged before the content
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary>A refused token wins over blank days, and over unbalanced hours (contract K1: before any judgement of
    /// the content).
    /// Red conditions: "expected 409 month_changed_since_read, got 422". Mutation: the token check after the
    /// allocation or blank-day gate.</summary>
    [Theory]
    [Trait("S157", "RED")]
    [InlineData("blank day")]
    [InlineData("unbalanced day")]
    public async Task RefusedToken_WinsOverTheContent(string content)
    {
        var emp = await SeedEmployeeAsync();
        if (content == "blank day")
        {
            await CoverMayExceptAsync(emp, May(8));
        }
        else
        {
            await CoverMayExceptAsync(emp, May(4));
            await SaveOkAsync(emp, Save(workTime: new[] { (May(4), "08:00", "15:24") }, year: 2026, month: 5), "work without project hours");
        }

        // Premise: without a token the content is refused with 422.
        var plain = await SendAsync(EmployeeClient(emp), "month", emp, null, token: null);
        await AssertStatusAsync(plain, HttpStatusCode.UnprocessableEntity, "the content refusal");

        var rsp = await SendAsync(EmployeeClient(emp), "month", emp, null, "made-up");

        await AssertMonthChangedAsync(rsp);
        await AssertNothingWrittenAsync(emp, null);
    }

    /// <summary>The blank-day dialog: a value stored while it was open stops "Send alligevel" (409, nothing sent); the
    /// new read's token with the same accepted day is sent.
    /// Red conditions: "expected 409 month_changed_since_read, got 200". Mutation: an acknowledgement skips the token.
    /// </summary>
    [Theory]
    [Trait("S157", "RED")]
    [InlineData("month")]
    [InlineData("by-id")]
    public async Task ValueStoredWhileTheBlankDayDialogIsOpen_IsNotSent(string route)
    {
        var emp = await SeedEmployeeAsync();
        await CoverMayExceptAsync(emp, May(8), May(11));
        await SaveOkAsync(emp, Save(entries: new[] { (May(11), "PRJ-1", 7.4m) },
            workTime: new[] { (May(11), "08:00", "15:24") }, year: 2026, month: 5), "7.4 h on 11 May");
        Guid? period = route == "by-id" ? await InsertMayPeriodAsync(emp, "DRAFT") : null;
        var read = await ReadMayAsync(emp);
        var dialog = await SendAsync(EmployeeClient(emp), route, emp, period, TokenOrPlaceholder(read));
        await AssertStatusAsync(dialog, HttpStatusCode.UnprocessableEntity, "the blank-day dialog");
        await SaveOkAsync(emp, Save(entries: new[] { (May(11), "PRJ-1", 8m) },
            workTime: new[] { (May(11), "08:00", "16:00") }, year: 2026, month: 5), "stored under the dialog");

        var rsp = await SendAsync(EmployeeClient(emp), route, emp, period, TokenOrPlaceholder(read), ack: new[] { May(8) });

        await AssertMonthChangedAsync(rsp);
        await AssertNothingWrittenAsync(emp, period);
        TokenOf(read);
        var fresh = await ReadMayAsync(emp);
        await AssertSentAsync(await SendAsync(EmployeeClient(emp), route, emp, period, TokenOf(fresh), ack: new[] { May(8) }));
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  REF criterion 24: a send without a token works as today
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary>No member and an explicit null: no check, on both routes, even after the month changed since any read.
    /// Mutation: the token is required.</summary>
    [Theory]
    [Trait("S157", "GUARD")]
    [InlineData("month", false)]
    [InlineData("month", true)]
    [InlineData("by-id", false)]
    [InlineData("by-id", true)]
    public async Task WithoutAToken_IsSentAsToday(string route, bool explicitNull)
    {
        var emp = await SeedEmployeeAsync();
        await CoverMayExceptAsync(emp);
        Guid? period = route == "by-id" ? await InsertMayPeriodAsync(emp, "DRAFT") : null;

        var rsp = await SendAsync(EmployeeClient(emp), route, emp, period, token: null, explicitNull: explicitNull);

        await AssertSentAsync(rsp);
    }

    /// <summary>HR's follow-up list sends a leaver's last month with no token (no hours are shown there).
    /// Mutation: the token is required.</summary>
    [Fact]
    [Trait("S157", "GUARD")]
    public async Task HrSendsALeaversLastMonth_WithoutAToken()
    {
        var emp = await SeedEmployeeAsync(employmentStart: new DateOnly(2024, 1, 1));
        await CoverMayExceptAsync(emp);
        await ExecAsync(
            "UPDATE users SET employment_end_date = DATE '2026-05-29', is_active = FALSE WHERE user_id = @e", ("e", emp));

        var rsp = await SendAsync(ClientFor("hr_s157", StatsTidRoles.LocalHR, Org), "month", emp, null, token: null);

        await AssertSentAsync(rsp);
    }
    // ════════════════════════════════════════════════════════════════════════════════
    //  HR and the last month of a person who has left
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary>A May with 7.4 h on the 4th, the rest covered, read by the person and then closed by their leaving on
    /// Friday 29 May (deactivated).</summary>
    private async Task<(string Emp, JsonElement OwnRead)> SeedLeaversMayAsync()
    {
        var emp = await SeedEmployeeAsync(employmentStart: new DateOnly(2024, 1, 1));
        await CoverMayExceptAsync(emp, May(4));
        await SaveOkAsync(emp, Save(entries: new[] { (May(4), "PRJ-1", 7.4m) },
            workTime: new[] { (May(4), "08:00", "15:24") }, year: 2026, month: 5), "7.4 h");
        var own = await ReadMayAsync(emp);
        await ExecAsync(
            "UPDATE users SET employment_end_date = DATE '2026-05-29', is_active = FALSE WHERE user_id = @e", ("e", emp));
        return (emp, own);
    }

    /// <summary>HR's read of a leaver's month gives the token of the stored month, the same as another reader's and as the
    /// person's own read of that content, and HR's send with it is accepted.
    /// Red conditions: "the month read serves no monthToken". Mutation: the token made from what the reader's tier is
    /// served or from the reader, so HR's differs or its send is refused.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task HrReadsALeaversMonth_AndSendsItWithThatToken()
    {
        var (emp, own) = await SeedLeaversMayAsync();
        var hr = ClientFor("hr_s157", StatsTidRoles.LocalHR, Org);

        var read = await ReadMayAsync(emp, hr);
        var other = await ReadMayAsync(emp, Admin());

        Assert.Equal(ContentOf(own), ContentOf(read));
        Assert.Equal(TokenOf(own), TokenOf(read));
        Assert.Equal(TokenOf(other), TokenOf(read));
        await AssertSentAsync(await SendAsync(hr, "month", emp, null, TokenOf(read)));
    }

    /// <summary>Somebody else changes the leaver's month after HR read it: HR's send with the old token is 409 and writes
    /// nothing; the new read's token is accepted.
    /// Red conditions: "expected 409 month_changed_since_read, got 200". Mutation: the check skipped for a send on
    /// another person's behalf or for a leaver.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task LeaversMonthChangedAfterHrReadIt_HrsSendIsRefused()
    {
        var (emp, _) = await SeedLeaversMayAsync();
        var hr = ClientFor("hr_s157", StatsTidRoles.LocalHR, Org);
        var read = await ReadMayAsync(emp, hr);
        await SaveOkAsync(emp, Save(entries: new[] { (May(4), "PRJ-1", 8m) },
            workTime: new[] { (May(4), "08:00", "16:00") }, year: 2026, month: 5),
            "another HR officer's correction", ClientFor("hr_s157_other", StatsTidRoles.LocalHR, Org));

        var rsp = await SendAsync(hr, "month", emp, null, TokenOrPlaceholder(read));

        await AssertMonthChangedAsync(rsp);
        TokenOf(read);
        await AssertNothingWrittenAsync(emp, null);
        await AssertSentAsync(await SendAsync(hr, "month", emp, null, TokenOf(await ReadMayAsync(emp, hr))));
    }

}

/// <summary>
/// S157 TASK-15704-T: REF criterion 22, a rebuild of the read tables and the token. Its own database: the rebuild replays
/// the whole event log, so it must not share one with tests that alter rows by hand.
/// </summary>
[Trait("Category", "Docker")]
public sealed class MonthTokenRebuildTests : MonthTokenTestBase, IClassFixture<SkemaCellClearFixture>
{
    public MonthTokenRebuildTests(SkemaCellClearFixture fx) : base(fx) { }

    /// <summary>Every working day of May recorded through the product (18 days of 7.4 h with clock times, a VACATION on
    /// the 29th) and an entry without a project on Thursday 14 May (a holiday: no gate reads it).</summary>
    private async Task SeedWholeMayAsync(string emp)
    {
        var days = new List<DateOnly>();
        for (var d = May(1); d.Month == 5; d = d.AddDays(1))
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !DanishCalendar.IsHoliday(d) && d != May(29))
                days.Add(d);
        Assert.Equal(18, days.Count);
        await SaveOkAsync(emp, Save(
            entries: days.Select(d => (d, "PRJ-1", 7.4m)).ToArray(),
            absences: new[] { (May(29), "VACATION", 7.4m) },
            workTime: days.Select(d => (d, "08:00", "15:24")).ToArray(),
            year: 2026, month: 5), "the whole month");
        await EntryWithoutProjectAsync(emp, May(14), 1m);
    }

    private async Task DrainAsync(string emp)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (await ScalarLongAsync(
                   "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @s AND published_at IS NULL", ("s", $"employee-{emp}")) > 0)
        {
            if (sw.Elapsed > TimeSpan.FromSeconds(30))
                throw new TimeoutException($"the outbox of employee-{emp} did not drain within 30 s");
            await Task.Delay(100);
        }
    }

    private async Task EmptyAndRebuildAsync(string emp)
    {
        await DrainAsync(emp);
        await ExecAsync("DELETE FROM absences_projection WHERE employee_id = @e", ("e", emp));
        await ExecAsync("DELETE FROM time_entries_projection WHERE employee_id = @e", ("e", emp));
        await ExecAsync("DELETE FROM work_time_projection WHERE employee_id = @e", ("e", emp));
        await new ProjectionBackfillService(Fx.Db, NullLogger<ProjectionBackfillService>.Instance).RunAsync();
    }

    /// <summary>Read, empty, rebuild to the same content, send with the old token: accepted.
    /// Red conditions: "the month read serves no monthToken". Mutation: an id that a rebuild changes is in the text.
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task RebuiltWithTheSameContent_TheOldTokenIsAccepted()
    {
        var emp = await SeedEmployeeAsync();
        await SeedWholeMayAsync(emp);
        var before = await ReadMayAsync(emp);

        await EmptyAndRebuildAsync(emp);
        var after = await ReadMayAsync(emp);

        Assert.Equal(ContentOf(before), ContentOf(after));
        var rsp = await SendAsync(EmployeeClient(emp), "month", emp, null, TokenOrPlaceholder(before));
        await AssertSentAsync(rsp);
        Assert.Equal(TokenOf(before), TokenOf(after));
    }

    /// <summary>The rebuild comes back one row short (the entry without a project, which no send gate reads): the old
    /// token is refused; the new read's is accepted.
    /// Red conditions: "expected 409 month_changed_since_read, got 200". Mutation: the check switched off after a
    /// rebuild, or the token made from anything but the rows.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task RebuiltWithARowLost_TheOldTokenIsRefused()
    {
        var emp = await SeedEmployeeAsync();
        await SeedWholeMayAsync(emp);
        var before = await ReadMayAsync(emp);

        await EmptyAndRebuildAsync(emp);
        await ExecAsync("DELETE FROM time_entries_projection WHERE employee_id = @e AND date = DATE '2026-05-14'", ("e", emp));

        var rsp = await SendAsync(EmployeeClient(emp), "month", emp, null, TokenOrPlaceholder(before));
        await AssertMonthChangedAsync(rsp);
        TokenOf(before);
        await AssertNothingWrittenAsync(emp, null);
        await AssertSentAsync(await SendAsync(EmployeeClient(emp), "month", emp, null, TokenOf(await ReadMayAsync(emp))));
    }
}
