using System.Net.Http.Headers;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Compliance;
using StatsTid.Tests.Regression.TestSupport;
using ReportingLineModel = StatsTid.SharedKernel.Models.ReportingLine;

namespace StatsTid.Tests.Regression.Security;

/// <summary>
/// S152 TASK-15211-T (SEC-077, AC-30 to AC-32): one database and one Backend per test class (the rule engine
/// hosted in-process, so the compliance read runs end to end). Each test creates its own
/// <see cref="S152World"/>, so no two tests share a row.
/// </summary>
public sealed class S152EmployeeRoleFixture : IAsyncLifetime
{
    public RestComplianceRealEngineHarness H { get; private set; } = null!;

    public async Task InitializeAsync() => H = await RestComplianceRealEngineHarness.StartAsync();

    public async Task DisposeAsync() => await H.DisposeAsync();

    public Task<S152World> NewWorldAsync() => S152World.CreateAsync(H);
}

/// <summary>
/// A ministry with two organisations, A and B; a colleague in each; and <see cref="Me"/>, employed in B.
/// What <see cref="Me"/> may do comes from the token a test mints for them.
/// </summary>
public sealed class S152World
{
    private const string DevSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";
    private static long _outboxSeq = 8_000_000;

    private readonly RestComplianceRealEngineHarness _h;
    private readonly string _x = Guid.NewGuid().ToString("N")[..8];

    private S152World(RestComplianceRealEngineHarness h) => _h = h;

    public string OrgA => $"S152A_{_x}";
    public string OrgB => $"S152B_{_x}";
    private string Mao => $"S152M_{_x}";

    public string Me => $"s152_me_{_x}";
    public string ColleagueA => $"s152_ca_{_x}";
    public string ColleagueB => $"s152_cb_{_x}";

    public static async Task<S152World> CreateAsync(RestComplianceRealEngineHarness h)
    {
        var w = new S152World(h);
        await w.ExecAsync(
            """
            INSERT INTO organizations (org_id, org_name, org_type, parent_org_id, materialized_path, agreement_code, ok_version) VALUES
                (@mao, @mao, 'MAO',          NULL, '/' || @mao || '/',                  'HK', 'OK24'),
                (@a,   @a,   'ORGANISATION', @mao, '/' || @mao || '/' || @a || '/',     'HK', 'OK24'),
                (@b,   @b,   'ORGANISATION', @mao, '/' || @mao || '/' || @b || '/',     'HK', 'OK24')
            """, ("mao", w.Mao), ("a", w.OrgA), ("b", w.OrgB));
        await w.PersonAsync(w.Me, w.OrgB);
        await w.PersonAsync(w.ColleagueA, w.OrgA);
        await w.PersonAsync(w.ColleagueB, w.OrgB);
        return w;
    }

    public Task PersonAsync(string id, string orgId) =>
        RegressionSeed.SeedEmployeeAsync(_h.ConnectionString, id, orgId, "HK", "OK24", ensureOrg: false);

    public Task RoleAsync(string userId, string roleId, string orgId) => ExecAsync(
        "INSERT INTO role_assignments (user_id, role_id, org_id, scope_type, assigned_by) VALUES (@u, @r, @o, 'ORG_ONLY', 'TEST')",
        ("u", userId), ("r", roleId), ("o", orgId));

    // ── tokens ──

    public HttpClient Client(string userId, string primaryRole, params RoleScope[] scopes)
    {
        var token = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid", Audience = "statstid", SigningKey = DevSigningKey, ExpirationMinutes = 60,
        }).GenerateToken(userId, userId, primaryRole, "HK", OrgB, scopes);
        var client = _h.ClientAs(userId, primaryRole, scopes);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public RoleScope Leader(string orgId) => new(StatsTidRoles.LocalLeader, orgId, "ORG_ONLY");
    public RoleScope Hr(string orgId) => new(StatsTidRoles.LocalHR, orgId, "ORG_ONLY");
    public RoleScope Employee(string orgId) => new(StatsTidRoles.Employee, orgId, "ORG_ONLY");

    /// <summary>The person of AC-30 and AC-31: leader in A, plain employee in B.</summary>
    public async Task<HttpClient> LeaderInAEmployeeInBAsync()
    {
        await RoleAsync(Me, "LOCAL_LEADER", OrgA);
        await RoleAsync(Me, "EMPLOYEE", OrgB);
        return Client(Me, StatsTidRoles.LocalLeader, Leader(OrgA), Employee(OrgB));
    }

    // ── rows ──

    /// <summary>A March 2026 month the employee has sent, so a leader's month gate does not apply.</summary>
    public async Task<Guid> SentMarchAsync(string employeeId, string orgId)
    {
        var id = Guid.NewGuid();
        await ExecAsync(
            """
            INSERT INTO approval_periods (period_id, employee_id, org_id, period_start, period_end, period_type,
                                          status, agreement_code, ok_version, submitted_at, submitted_by)
            VALUES (@id, @e, @o, DATE '2026-03-01', DATE '2026-03-31', 'MONTHLY', 'EMPLOYEE_APPROVED', 'HK', 'OK24', NOW(), @e)
            """, ("id", id), ("e", employeeId), ("o", orgId));
        return id;
    }

    public async Task<Guid> PendingPreApprovalAsync(string employeeId)
    {
        var id = Guid.NewGuid();
        await ExecAsync(
            """
            INSERT INTO overtime_pre_approvals (id, employee_id, period_start, period_end, max_hours, status)
            VALUES (@id, @e, DATE '2026-03-01', DATE '2026-03-31', 5, 'PENDING')
            """, ("id", id), ("e", employeeId));
        return id;
    }

    public Task OvertimeBalanceAsync(string employeeId) => ExecAsync(
        "INSERT INTO overtime_balances (employee_id, agreement_code, period_year, accumulated) VALUES (@e, 'HK', 2026, 10)",
        ("e", employeeId));

    /// <summary>Full-day VACATION on every weekday of March 2026 (no public holiday in that month).</summary>
    public async Task CoverMarchAsync(string employeeId)
    {
        for (var d = new DateOnly(2026, 3, 1); d.Month == 3; d = d.AddDays(1))
        {
            if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                continue;
            await ExecAsync(
                """
                INSERT INTO absences_projection (event_id, employee_id, date, absence_type, hours, feriedage,
                                                 agreement_code, ok_version, occurred_at, outbox_id)
                VALUES (gen_random_uuid(), @e, @d, 'VACATION', 7.4, 1.0, 'HK', 'OK24', NOW(), @seq)
                """, ("e", employeeId), ("d", d), ("seq", Interlocked.Increment(ref _outboxSeq)));
        }
    }

    /// <summary>Makes <paramref name="leaderId"/> a unit leader of a unit in B that the employee belongs to.</summary>
    public async Task UnitLeaderOfAsync(string leaderId, string employeeId)
    {
        var unit = Guid.NewGuid();
        await ExecAsync(
            "INSERT INTO units (unit_id, organisation_id, parent_unit_id, type, name) VALUES (@u, @o, NULL, 'kontor', 'S152 unit')",
            ("u", unit), ("o", OrgB));
        await ExecAsync("UPDATE users SET unit_id = @u WHERE user_id IN (@l, @e)", ("u", unit), ("l", leaderId), ("e", employeeId));
        await ExecAsync("INSERT INTO unit_leaders (unit_id, user_id) VALUES (@u, @l)", ("u", unit), ("l", leaderId));
    }

    /// <summary>The employee reports to <paramref name="managerId"/>, whose stand-in today is <paramref name="standInId"/>.</summary>
    public async Task StandInAsync(string employeeId, string managerId, string standInId)
    {
        await new ReportingLineRepository(new DbConnectionFactory(_h.ConnectionString)).AssignAsync(null, new ReportingLineModel
        {
            ReportingLineId = Guid.Empty,
            EmployeeId = employeeId,
            ManagerId = managerId,
            OrganisationId = OrgB,
            Relationship = "PRIMARY",
            EffectiveFrom = new DateOnly(2026, 1, 1),
            Source = "MANUAL",
            Version = 0,
            CreatedBy = "TEST",
        });
        await ExecAsync(
            """
            INSERT INTO manager_vikar (absent_approver_id, vikar_user_id, until_date, reason, organisation_id, created_by)
            VALUES (@m, @v, DATE '2099-12-31', 'FERIE', @o, 'TEST')
            """, ("m", managerId), ("v", standInId), ("o", OrgB));
    }

    /// <summary>
    /// What a refused write must leave as it was, as one JSON text to compare before and after. Whole rows that
    /// name anything of this world (every id carries its suffix): overtime requests and balances, reporting lines
    /// and their audit, the audit projection, the outbox (without the publisher's own columns) and the events.
    /// The request log (<c>audit_log</c>) is left out: its only writers are the request-log middlewares, which
    /// record refused requests on purpose.
    /// </summary>
    public Task<string> StoredStateAsync() => ScalarAsync(
        """
        SELECT jsonb_build_object(
            'overtimeRequests', (SELECT jsonb_agg(to_jsonb(p) ORDER BY p.id) FROM overtime_pre_approvals p
                                 WHERE to_jsonb(p)::text ~ @x),
            'overtimeBalances', (SELECT jsonb_agg(to_jsonb(b) ORDER BY b.employee_id, b.period_year) FROM overtime_balances b
                                 WHERE to_jsonb(b)::text ~ @x),
            'lines', (SELECT jsonb_agg(to_jsonb(l) ORDER BY l.reporting_line_id) FROM reporting_lines l
                      WHERE to_jsonb(l)::text ~ @x),
            'lineAudit', (SELECT jsonb_agg(to_jsonb(a) ORDER BY to_jsonb(a)::text) FROM reporting_line_audit a
                          WHERE to_jsonb(a)::text ~ @x),
            'audit', (SELECT jsonb_agg(to_jsonb(a) ORDER BY a.event_id) FROM audit_projection a
                      WHERE to_jsonb(a)::text ~ @x),
            'outbox', (SELECT jsonb_agg(to_jsonb(o) - ARRAY['published_at', 'stream_version', 'attempts', 'last_error',
                                                            'last_attempt_at'] ORDER BY o.outbox_id)
                       FROM outbox_events o WHERE to_jsonb(o)::text ~ @x),
            'events', (SELECT jsonb_agg(to_jsonb(v) ORDER BY v.event_id) FROM events v
                       WHERE to_jsonb(v)::text ~ @x))::text
        """, ("x", _x));

    // ── SQL ──

    public async Task ExecAsync(string sql, params (string Name, object Value)[] args)
    {
        await using var conn = new NpgsqlConnection(_h.ConnectionString);
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): the SQL text is written in the tests; values go in as parameters.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in args)
            cmd.Parameters.AddWithValue(name, value);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<string> ScalarAsync(string sql, params (string Name, object Value)[] args)
    {
        await using var conn = new NpgsqlConnection(_h.ConnectionString);
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): the SQL text is written in the tests; values go in as parameters.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in args)
            cmd.Parameters.AddWithValue(name, value);
        return Convert.ToString(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) ?? "";
    }
}
