using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Backend.Api.Http;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Security;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;
using ReportingLineModel = StatsTid.SharedKernel.Models.ReportingLine;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S152 / TASK-15213-T - the world of the five-read race facts: one container per test (the facts lock
/// tables and, for AC-41, replace one, so no database is ever shared), the real Backend with its rule-engine
/// client routed to the real rule engine in-process, one HK employee in STY01 and their designated leader.
/// HTTP and SQL only: nothing here names a member Sprint 152 creates.
/// </summary>
public sealed class S152MonthRaceHarness : IAsyncDisposable
{
    public const string Emp = "s152race_emp";
    public const string Leader = "s152race_leader";
    public const string Org = "STY01";
    public const string Sent = "EMPLOYEE_APPROVED";
    public const string Task = "S152-TASK";

    /// <summary>When the month was sent the first time, and when it was sent again.</summary>
    public static readonly DateTime SentFirst = new(2025, 11, 1, 8, 0, 0, DateTimeKind.Utc);
    public static readonly DateTime SentAgain = new(2025, 11, 2, 9, 0, 0, DateTimeKind.Utc);

    private const string DevKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";

    private TestFixtures.DockerHarness _db = null!;
    private StatsTidWebApplicationFactory _factory = null!;
    private RuleClassificationsLeastPrivilegeAcceptTests.RuleEngineHostFactory _engine = null!;
    private WebApplicationFactory<Program> _host = null!;
    private bool _hasVersion;
    private long _outbox = 5_000_000;

    public string ConnectionString => _db.ConnectionString;

    /// <param name="today">Pins the Backend's business date (AC-41 "away today"); null keeps the clock.</param>
    public static async Task<S152MonthRaceHarness> StartAsync(DateOnly? today = null)
    {
        var h = new S152MonthRaceHarness();
        h._db = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(h.ConnectionString);
        // No leaver job: a background reader of a locked table must never pass for the paused request.
        h._factory = new StatsTidWebApplicationFactory(h.ConnectionString, withoutLeaverJob: true);
        _ = h._factory.CreateClient();
        await h._factory.StopPublisherAsync();

        h._engine = new RuleClassificationsLeastPrivilegeAcceptTests.RuleEngineHostFactory();
        var engineHandler = h._engine.Server.CreateHandler();
        h._host = h._factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                if (today is { } day)
                    services.AddSingleton<TimeProvider>(new FixedTimeProvider(day));
                services.Configure<HttpClientFactoryOptions>(RuleEngineClient.Name, o =>
                {
                    o.HandlerLifetime = Timeout.InfiniteTimeSpan;
                    o.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = engineHandler);
                });
            }));
        _ = h._host.CreateClient();

        h._hasVersion = await h.ScalarAsync(
            "SELECT count(*) FROM information_schema.columns " +
            "WHERE table_name = 'approval_periods' AND column_name = 'version'") is 1L;

        await h.SeedPeopleAsync(Emp);
        return h;
    }

    public async ValueTask DisposeAsync()
    {
        _host?.Dispose();
        _engine?.Dispose();
        _factory?.Dispose();
        if (_db is not null)
            await _db.DisposeAsync();
    }

    // ── HTTP ────────────────────────────────────────────────────────────────

    /// <summary>A read by the employee's designated leader, who also holds a covering leader scope.</summary>
    public Task<HttpResponseMessage> GetAsLeaderAsync(string url)
    {
        var client = _host.CreateClient();
        var token = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = DevKey,
            ExpirationMinutes = 60,
        }).GenerateToken(
            employeeId: Leader, name: Leader, role: StatsTidRoles.LocalLeader,
            agreementCode: "HK", orgId: Org,
            scopes: new[] { new RoleScope(StatsTidRoles.LocalLeader, Org, "ORG_ONLY") });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.GetAsync(url);
    }

    public static string TeamOverviewUrl(int year, int month) => $"/api/approval/team-overview?year={year}&month={month}";

    public static string BreakdownUrl(int year, int month) =>
        $"/api/approval/{Emp}/allocation-breakdown?year={year}&month={month}";

    public static string ComplianceUrl(int year, int month) => $"/api/compliance/{Emp}/period?year={year}&month={month}";

    public static string BalanceUrl(int year, int month) => $"/api/balance/{Emp}/summary?year={year}&month={month}";

    public static string SkemaUrl(int year, int month) => $"/api/skema/{Emp}/month?year={year}&month={month}";

    /// <summary>
    /// Sends the leader's read, stops it where it reaches <paramref name="table"/>, writes
    /// <paramref name="change"/> in the blocker's transaction, commits and returns the answer.
    /// </summary>
    public async Task<HttpResponseMessage> ReadPausedAtAsync(
        string table, string url, Func<TableLockPause, System.Threading.Tasks.Task> change)
    {
        await using var pause = await TableLockPause.HoldAsync(ConnectionString, table);
        var request = GetAsLeaderAsync(url);
        await pause.WaitForRequestAsync(request);
        await change(pause);
        await pause.CommitAsync();
        return await request.WaitAsync(TimeSpan.FromSeconds(30));
    }

    /// <summary>"Handover": the first stop at <paramref name="table"/> is released unchanged, and the change
    /// is made at the request's NEXT read of the same table.</summary>
    public async Task<HttpResponseMessage> ReadPausedAtSecondAsync(
        string table, string url, Func<TableLockPause, System.Threading.Tasks.Task> change)
    {
        await using var first = await TableLockPause.HoldAsync(ConnectionString, table);
        var request = GetAsLeaderAsync(url);
        await first.WaitForRequestAsync(request);
        await using var second = await TableLockPause.QueueAsync(ConnectionString, table);
        await first.CommitAsync();
        await second.WaitForRequestAsync(request);
        await change(second);
        await second.CommitAsync();
        return await request.WaitAsync(TimeSpan.FromSeconds(30));
    }

    public static async Task<JsonElement> OkAsync(HttpResponseMessage rsp)
    {
        var body = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.OK, $"Expected 200, got {(int)rsp.StatusCode}: {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    /// <summary>403 with the month gate's own body, so a broken seed cannot pass as a withheld month.</summary>
    public static async System.Threading.Tasks.Task AssertMonthNotSentAsync(HttpResponseMessage rsp)
    {
        Assert.Equal(HttpStatusCode.Forbidden, rsp.StatusCode);
        Assert.Contains("The month has not been submitted for approval", await rsp.Content.ReadAsStringAsync());
    }

    public static JsonElement EmployeeRow(JsonElement teamOverview, string employeeId = Emp) =>
        teamOverview.GetProperty("employees").EnumerateArray()
            .Single(e => e.GetProperty("employeeId").GetString() == employeeId);

    public static DateTime Utc(JsonElement value) => value.GetDateTime().ToUniversalTime();

    public static decimal SkemaHours(JsonElement skema) =>
        skema.GetProperty("entries").EnumerateArray().Sum(e => e.GetProperty("hours").GetDecimal());

    public static List<string?> BoundaryDates(JsonElement skema) =>
        skema.GetProperty("boundaryWorkTime").EnumerateArray().Select(w => w.GetProperty("date").GetString()).ToList();

    // ── Data ────────────────────────────────────────────────────────────────

    /// <summary>An employee with the leader as designated approver (seeds the leader once).</summary>
    public async System.Threading.Tasks.Task SeedPeopleAsync(string employeeId)
    {
        await RegressionSeed.SeedEmployeeAsync(ConnectionString, employeeId, Org, "HK", "OK24");
        await ExecuteAsync(
            """
            INSERT INTO users (user_id, username, password_hash, display_name, email, primary_org_id, agreement_code, ok_version, is_active)
            VALUES (@leader, @leader, '$2a$11$fake', 'S152 Leader', 's152race_leader@test.dk', @org, 'HK', 'OK24', TRUE)
            ON CONFLICT DO NOTHING
            """, ("leader", Leader), ("org", Org));
        await ExecuteAsync(
            """
            INSERT INTO role_assignments (user_id, role_id, org_id, scope_type, assigned_by) VALUES
                (@leader, 'LOCAL_LEADER', @org, 'ORG_ONLY', 'TEST'),
                (@emp,    'EMPLOYEE',     @org, 'ORG_ONLY', 'TEST')
            ON CONFLICT DO NOTHING
            """, ("leader", Leader), ("emp", employeeId), ("org", Org));
        await new ReportingLineRepository(new DbConnectionFactory(ConnectionString)).AssignAsync(null, new ReportingLineModel
        {
            ReportingLineId = Guid.Empty,
            EmployeeId = employeeId,
            ManagerId = Leader,
            OrganisationId = Org,
            Relationship = "PRIMARY",
            EffectiveFrom = new DateOnly(2020, 1, 1),
            Source = "MANUAL",
            Version = 0,
            CreatedBy = "TEST",
        });
    }

    public System.Threading.Tasks.Task SeedSentMonthAsync(int year, int month) => ExecuteAsync(
        """
        INSERT INTO approval_periods
            (period_id, employee_id, org_id, period_start, period_end, period_type, status,
             agreement_code, ok_version, submitted_at, submitted_by, employee_approved_at, employee_approved_by)
        VALUES
            (gen_random_uuid(), @emp, @org, @start, @end, 'MONTHLY', @status, 'HK', 'OK24', @sent, @emp, @sent, @emp)
        """,
        ("emp", Emp), ("org", Org), ("status", Sent), ("sent", SentFirst),
        ("start", new DateOnly(year, month, 1)),
        ("end", new DateOnly(year, month, DateTime.DaysInMonth(year, month))));

    /// <summary>One day's registration: project hours on the task, and one clock period of the same length
    /// from <paramref name="start"/>.</summary>
    public async System.Threading.Tasks.Task SeedDayAsync(DateOnly date, decimal hours, string start = "07:00")
    {
        await ExecuteAsync(
            """
            INSERT INTO time_entries_projection
                (event_id, employee_id, date, hours, task_id, activity_type, agreement_code, ok_version,
                 voluntary_unsocial_hours, occurred_at, outbox_id, source)
            VALUES
                (gen_random_uuid(), @emp, @date, @hours, @task, 'NORMAL', 'HK', 'OK24', FALSE, NOW(), @outbox, 'SKEMA')
            """, ("emp", Emp), ("date", date), ("hours", hours), ("task", Task), ("outbox", _outbox++));
        await ExecuteAsync(
            """
            INSERT INTO work_time_projection (employee_id, date, intervals, occurred_at, outbox_id)
            VALUES (@emp, @date, @intervals::jsonb, NOW(), @outbox)
            """,
            ("emp", Emp), ("date", date), ("intervals", Intervals(start, EndOf(start, hours))),
            ("outbox", _outbox++));
    }

    private static string EndOf(string start, decimal hours) =>
        TimeOnly.Parse(start, CultureInfo.InvariantCulture).AddHours((double)hours).ToString("HH:mm", CultureInfo.InvariantCulture);

    private static string Intervals(string start, string end) => $$"""[{"start":"{{start}}","end":"{{end}}"}]""";

    // ── The employee's changes, written in the blocker's transaction ────────

    /// <summary>The employee saves the day with new figures: project hours and the clock period.</summary>
    public async System.Threading.Tasks.Task SaveDayAsync(
        TableLockPause pause, DateOnly date, decimal hours, string start = "07:00")
    {
        await SaveProjectHoursAsync(pause, date, hours);
        await SaveClockTimeAsync(pause, date, start, EndOf(start, hours));
    }

    public System.Threading.Tasks.Task SaveProjectHoursAsync(TableLockPause pause, DateOnly date, decimal hours) =>
        pause.ExecuteAsync(
            "UPDATE time_entries_projection SET hours = @hours WHERE employee_id = @emp AND date = @date",
            ("emp", Emp), ("date", date), ("hours", hours));

    public System.Threading.Tasks.Task SaveClockTimeAsync(TableLockPause pause, DateOnly date, string start, string end) =>
        pause.ExecuteAsync(
            "UPDATE work_time_projection SET intervals = @intervals::jsonb WHERE employee_id = @emp AND date = @date",
            ("emp", Emp), ("date", date), ("intervals", Intervals(start, end)));

    /// <summary>The month goes back to DRAFT (the version, once the column exists, goes up).</summary>
    public System.Threading.Tasks.Task ReopenAsync(TableLockPause pause, int year, int month) =>
        pause.ExecuteAsync(
            "UPDATE approval_periods SET status = 'DRAFT', submitted_at = NULL, submitted_by = NULL, " +
            "employee_approved_at = NULL, employee_approved_by = NULL" + Bump(1) +
            " WHERE employee_id = @emp AND period_start = @start",
            ("emp", Emp), ("start", new DateOnly(year, month, 1)));

    /// <summary>Reopened and sent again: still a sent status, new sent times, a higher version.</summary>
    public System.Threading.Tasks.Task SendAgainAsync(TableLockPause pause, int year, int month) =>
        pause.ExecuteAsync(
            "UPDATE approval_periods SET status = @status, submitted_at = @sent, employee_approved_at = @sent" +
            Bump(2) + " WHERE employee_id = @emp AND period_start = @start",
            ("emp", Emp), ("start", new DateOnly(year, month, 1)), ("status", Sent), ("sent", SentAgain));

    private string Bump(int by) => _hasVersion ? $", version = version + {by}" : "";

    /// <summary>The month's version as stored. Needs the column (GATE facts only).</summary>
    public async Task<long> VersionAsync(int year, int month) => (long)(await ScalarAsync(
        $"SELECT version FROM approval_periods WHERE employee_id = '{Emp}' " +
        $"AND period_start = DATE '{year:0000}-{month:00}-01'"))!;

    /// <summary>AC-41: from here every read of the month finds a new version. The table is renamed and a
    /// view with the same rows, its columns listed by name and a sequence value as <c>version</c>, takes its
    /// place. This database is the test's own.</summary>
    public System.Threading.Tasks.Task MakeEveryReadFindANewVersionAsync() => ExecuteAsync(
        """
        ALTER TABLE approval_periods RENAME TO approval_periods_real;
        CREATE SEQUENCE s152_month_version START 1000;
        CREATE VIEW approval_periods AS
            SELECT period_id, employee_id, org_id, period_start, period_end, period_type, status,
                   submitted_at, submitted_by, approved_by, approved_at, rejection_reason,
                   agreement_code, ok_version, created_at, employee_approved_at, employee_approved_by,
                   employee_deadline, manager_deadline, designated_approver_id, approval_method,
                   blank_weekdays,
                   nextval('s152_month_version') AS version
            FROM approval_periods_real;
        """);

    public async System.Threading.Tasks.Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): the SQL text is written in the tests; values go in as parameters.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<object?> ScalarAsync(string sql)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): the SQL text is written in the tests; values go in as parameters.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        return await cmd.ExecuteScalarAsync();
    }
}
