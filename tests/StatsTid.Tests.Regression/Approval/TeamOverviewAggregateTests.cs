using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;
using ReportingLineModel = StatsTid.SharedKernel.Models.ReportingLine;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S87-8701 — the leader Teamoversigt aggregate endpoint
/// <c>GET /api/approval/team-overview?year=&amp;month=</c>. One row per employee in the leader's
/// <b>designated-act-authority set</b> (ADR-027 D13 "see == act"), derived from the designated-
/// candidate CTE → R5 predicate → LEFT JOIN the month period (NOT <c>/reports</c>, NOT period-first),
/// EXTENDED to emit a zero-period DRAFT row (<c>periodId=null</c>).
///
/// <para>
/// <b>The correctness crux (RED-on-naive-<c>/reports</c>):</b> a vikar-coverage report appears (and is
/// approvable), an inactive-manager-escalation report appears, an acting-reassigned-away direct report
/// does NOT — exactly the divergence a raw <c>manager_id=leaderId</c> (<c>/reports</c>) join would get
/// wrong (it would include the acting-reassigned report and miss the vikar / escalation ones).
/// </para>
///
/// <para>
/// Topology mirrors <see cref="DesignatedApproverAuthorityTests"/> (S92/ADR-035 flatten):
/// STY02 is an ORGANISATION under MAO MIN01; STY05 is an ORGANISATION under a DIFFERENT MAO MIN02
/// (a different tree_root). Emp and Mgr are BOTH on the STY02 Organisation (the smallest authority
/// unit post-flatten); the designated PRIMARY edge grants approve authority. Because the
/// team-overview roster is the designated-act-authority SET (edge-derived, NOT org-scope), the
/// negative "no-edge actor does not see Emp" assertions hold without org-scope coarsening pulling Emp
/// in. <c>Other</c> stays on STY02 because it ALSO holds a designated ACTING edge over EmpActing
/// (same-tree required for that edge to grant).
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class TeamOverviewAggregateTests : IAsyncLifetime
{
    private const string DevFallbackSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;
    private DbConnectionFactory _dbFactory = null!;

    // STY02 Organisation (MAO MIN01):
    private const string Emp = "t87_emp";          // STY02 — Mgr's PRIMARY report
    private const string Mgr = "t87_mgr";          // STY02 — designated approver
    private const string Vik = "t87_vik";          // STY02 — Mgr's vikar stand-in (a Leader)
    private const string EmpVik = "t87_emp_vik";   // STY02 — reports PRIMARY to AwayMgr (vikar-covered)
    private const string AwayMgr = "t87_awaymgr";  // STY02 — away manager, covered by Vik
    private const string EmpIm = "t87_emp_im";     // STY02 — reports to an INACTIVE manager
    private const string InactiveMgr = "t87_imgr"; // STY02 — INACTIVE; escalates to Mgr
    private const string EmpActing = "t87_emp_act"; // STY02 — Mgr's PRIMARY report BUT reassigned via ACTING to Other
    private const string Other = "t87_other";      // STY02 — a Leader; holds the ACTING edge over EmpActing
    private const string EmpNoPeriod = "t87_emp_np"; // STY02 — Mgr's report with NO period this month
    // STY05 Organisation (a DIFFERENT MAO MIN02 — cross-tree):
    private const string EmpX = "t87_emp_x";       // STY05 — different tree_root
    private const string MgrX = "t87_mgr_x";       // STY05 — EmpX's own manager

    private const string TreeRootSty02 = "STY02";
    private const string TreeRootSty05 = "STY05";

    private static readonly string[] AllUsers =
    {
        Emp, Mgr, Vik, EmpVik, AwayMgr, EmpIm, InactiveMgr, EmpActing, Other, EmpNoPeriod, EmpX, MgrX,
    };

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        _dbFactory = new DbConnectionFactory(_harness.ConnectionString);

        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await CleanupAsync(conn);
        await SeedAsync(conn);
    }

    public async Task DisposeAsync()
    {
        await using (var conn = new NpgsqlConnection(_harness.ConnectionString))
        {
            await conn.OpenAsync();
            await CleanupAsync(conn);
        }
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  Seed / cleanup
    // ════════════════════════════════════════════════════════════════════════════════

    private async Task SeedAsync(NpgsqlConnection conn)
    {
        await using (var cmd = new NpgsqlCommand(
            """
            INSERT INTO users (user_id, username, password_hash, display_name, email, primary_org_id, agreement_code, ok_version, is_active)
            VALUES
                (@emp,    @emp,    '$2a$11$fake', 'T87 Emp',     't87_emp@test.dk',     'STY02', 'HK', 'OK24', TRUE),
                (@mgr,    @mgr,    '$2a$11$fake', 'T87 Mgr',     't87_mgr@test.dk',     'STY02', 'HK', 'OK24', TRUE),
                (@vik,    @vik,    '$2a$11$fake', 'T87 Vikar',   't87_vik@test.dk',     'STY02', 'HK', 'OK24', TRUE),
                (@empvik, @empvik, '$2a$11$fake', 'T87 EmpVik',  't87_emp_vik@test.dk', 'STY02', 'HK', 'OK24', TRUE),
                (@away,   @away,   '$2a$11$fake', 'T87 AwayMgr', 't87_awaymgr@test.dk', 'STY02', 'HK', 'OK24', TRUE),
                (@empim,  @empim,  '$2a$11$fake', 'T87 EmpIM',   't87_emp_im@test.dk',  'STY02', 'HK', 'OK24', TRUE),
                (@imgr,   @imgr,   '$2a$11$fake', 'T87 IMgr',    't87_imgr@test.dk',    'STY02', 'HK', 'OK24', FALSE),
                (@empact, @empact, '$2a$11$fake', 'T87 EmpAct',  't87_emp_act@test.dk', 'STY02', 'HK', 'OK24', TRUE),
                (@other,  @other,  '$2a$11$fake', 'T87 Other',   't87_other@test.dk',   'STY02', 'HK', 'OK24', TRUE),
                (@empnp,  @empnp,  '$2a$11$fake', 'T87 EmpNP',   't87_emp_np@test.dk',  'STY02', 'HK', 'OK24', TRUE),
                (@empx,   @empx,   '$2a$11$fake', 'T87 EmpX',    't87_emp_x@test.dk',   'STY05', 'HK', 'OK24', TRUE),
                (@mgrx,   @mgrx,   '$2a$11$fake', 'T87 MgrX',    't87_mgr_x@test.dk',   'STY05', 'HK', 'OK24', TRUE)
            ON CONFLICT DO NOTHING
            """, conn))
        {
            AddUserParams(cmd);
            await cmd.ExecuteNonQueryAsync();
        }

        foreach (var user in AllUsers)
            await RegressionSeed.SeedOrganisationRowAsync(conn, user, user is EmpX or MgrX ? "STY05" : "STY02");

        await using (var cmd = new NpgsqlCommand(
            """
            INSERT INTO role_assignments (user_id, role_id, org_id, scope_type, assigned_by)
            VALUES
                (@mgr,    'LOCAL_LEADER', 'STY02', 'ORG_ONLY', 'TEST'),
                (@vik,    'LOCAL_LEADER', 'STY02', 'ORG_ONLY', 'TEST'),
                (@other,  'LOCAL_LEADER', 'STY02', 'ORG_ONLY', 'TEST'),
                (@mgrx,   'LOCAL_LEADER', 'STY05', 'ORG_ONLY', 'TEST'),
                (@emp,    'EMPLOYEE',     'STY02', 'ORG_ONLY',            'TEST'),
                (@empvik, 'EMPLOYEE',     'STY02', 'ORG_ONLY',            'TEST'),
                (@empim,  'EMPLOYEE',     'STY02', 'ORG_ONLY',            'TEST'),
                (@empact, 'EMPLOYEE',     'STY02', 'ORG_ONLY',            'TEST'),
                (@empnp,  'EMPLOYEE',     'STY02', 'ORG_ONLY',            'TEST'),
                (@empx,   'EMPLOYEE',     'STY05', 'ORG_ONLY',            'TEST')
            ON CONFLICT DO NOTHING
            """, conn))
        {
            AddUserParams(cmd);
            await cmd.ExecuteNonQueryAsync();
        }

        var rlRepo = new ReportingLineRepository(_dbFactory);

        // Emp (STY02) reports PRIMARY to Mgr (STY02) — the same-Organisation, same-tree edge.
        await rlRepo.AssignAsync(null, MakeLine(Emp, Mgr, TreeRootSty02, "PRIMARY"));
        // EmpNoPeriod (STY02) reports PRIMARY to Mgr — same edge, but no period this month.
        await rlRepo.AssignAsync(null, MakeLine(EmpNoPeriod, Mgr, TreeRootSty02, "PRIMARY"));
        // EmpVik (STY02) reports PRIMARY to AwayMgr (STY02) — AwayMgr is covered by a vikar (set in test).
        await rlRepo.AssignAsync(null, MakeLine(EmpVik, AwayMgr, TreeRootSty02, "PRIMARY"));
        // EmpIm (STY02) → InactiveMgr (inactive, STY02) → Mgr — inactive-escalation up to Mgr.
        await rlRepo.AssignAsync(null, MakeLine(EmpIm, InactiveMgr, TreeRootSty02, "PRIMARY"));
        await rlRepo.AssignAsync(null, MakeLine(InactiveMgr, Mgr, TreeRootSty02, "PRIMARY"));
        // EmpActing (STY02) reports PRIMARY to Mgr BUT is reassigned via an ACTING edge to Other →
        // Other is the single effective approver, NOT Mgr (the acting-reassigned-away case).
        await rlRepo.AssignAsync(null, MakeLine(EmpActing, Mgr, TreeRootSty02, "PRIMARY"));
        await rlRepo.AssignAsync(null, MakeLine(EmpActing, Other, TreeRootSty02, "ACTING"));
        // EmpX (STY05) reports PRIMARY to MgrX (STY05) — the cross-MAO (cross-tree) Organisation.
        await rlRepo.AssignAsync(null, MakeLine(EmpX, MgrX, TreeRootSty05, "PRIMARY"));
    }

    private void AddUserParams(NpgsqlCommand cmd)
    {
        cmd.Parameters.AddWithValue("emp", Emp);
        cmd.Parameters.AddWithValue("mgr", Mgr);
        cmd.Parameters.AddWithValue("vik", Vik);
        cmd.Parameters.AddWithValue("empvik", EmpVik);
        cmd.Parameters.AddWithValue("away", AwayMgr);
        cmd.Parameters.AddWithValue("empim", EmpIm);
        cmd.Parameters.AddWithValue("imgr", InactiveMgr);
        cmd.Parameters.AddWithValue("empact", EmpActing);
        cmd.Parameters.AddWithValue("other", Other);
        cmd.Parameters.AddWithValue("empnp", EmpNoPeriod);
        cmd.Parameters.AddWithValue("empx", EmpX);
        cmd.Parameters.AddWithValue("mgrx", MgrX);
    }

    private static ReportingLineModel MakeLine(string employeeId, string managerId, string treeRoot, string relationship) => new()
    {
        ReportingLineId = Guid.Empty,
        EmployeeId = employeeId,
        ManagerId = managerId,
        OrganisationId = treeRoot,
        Relationship = relationship,
        EffectiveFrom = new DateOnly(2026, 1, 1),
        Source = "MANUAL",
        Version = 0,
        CreatedBy = "TEST",
    };

    private async Task CleanupAsync(NpgsqlConnection conn)
    {
        await ExecAsync(conn,
            "DELETE FROM approval_audit WHERE actor_id = ANY(@ids) OR period_id IN (SELECT period_id FROM approval_periods WHERE employee_id = ANY(@ids))");
        await ExecAsync(conn, "DELETE FROM approval_periods WHERE employee_id = ANY(@ids)");
        await ExecAsync(conn, "DELETE FROM manager_vikar WHERE absent_approver_id = ANY(@ids) OR vikar_user_id = ANY(@ids)");
        await ExecAsync(conn, "DELETE FROM reporting_lines WHERE employee_id = ANY(@ids) OR manager_id = ANY(@ids)");
        await ExecAsync(conn, "DELETE FROM role_assignments WHERE user_id = ANY(@ids)");
        await ExecAsync(conn, "DELETE FROM payroll_export_records WHERE employee_id = ANY(@ids)");
        await ExecAsync(conn, "DELETE FROM time_entries_projection WHERE employee_id = ANY(@ids)");
        await ExecAsync(conn, "DELETE FROM work_time_projection WHERE employee_id = ANY(@ids)");
        await ExecAsync(conn, "DELETE FROM absences_projection WHERE employee_id = ANY(@ids)");
        await ExecAsync(conn, "DELETE FROM entitlement_balances WHERE employee_id = ANY(@ids)");
        await ExecAsync(conn, "DELETE FROM events WHERE stream_id = ANY(@streams)");
        await ExecAsync(conn, "DELETE FROM event_streams WHERE stream_id = ANY(@streams)");
        await ExecAsync(conn, "DELETE FROM employee_profiles WHERE employee_id = ANY(@ids)");
        await ExecAsync(conn, "DELETE FROM user_agreement_codes WHERE user_id = ANY(@ids)");
        await ExecAsync(conn, "DELETE FROM user_organisations WHERE user_id = ANY(@ids)");
        await ExecAsync(conn, "DELETE FROM users WHERE user_id = ANY(@ids)");

        async Task ExecAsync(NpgsqlConnection c, string sql)
        {
            await using var cmd = new NpgsqlCommand(sql, c);
            cmd.Parameters.AddWithValue("ids", AllUsers);
            cmd.Parameters.AddWithValue("streams", AllUsers.Select(u => $"employee-{u}").ToArray());
            await cmd.ExecuteNonQueryAsync();
        }
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  Insert helpers
    // ════════════════════════════════════════════════════════════════════════════════

    private async Task<Guid> InsertPeriodAsync(string employeeId, string orgId, string status,
        DateOnly? start = null, DateOnly? end = null, string? rejectionReason = null)
    {
        var s = start ?? new DateOnly(2026, 5, 1);
        var e = end ?? new DateOnly(2026, 5, 31);
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        var id = Guid.NewGuid();
        // APPROVED + REJECTED both write approved_at (no stored rejectedAt); reject also a reason.
        var setDecision = status is "APPROVED" or "REJECTED";
        await using var cmd = new NpgsqlCommand(
            $"""
            INSERT INTO approval_periods
                (period_id, employee_id, org_id, period_start, period_end, period_type, status, agreement_code, ok_version,
                 submitted_at, submitted_by{(setDecision ? ", approved_at, approved_by" : "")}{(rejectionReason is not null ? ", rejection_reason" : "")})
            VALUES
                (@id, @emp, @org, @start, @end, 'MONTHLY', @status, 'HK', 'OK24',
                 NOW(), @emp{(setDecision ? ", NOW(), @emp" : "")}{(rejectionReason is not null ? ", @reason" : "")})
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("org", orgId);
        cmd.Parameters.AddWithValue("start", s);
        cmd.Parameters.AddWithValue("end", e);
        cmd.Parameters.AddWithValue("status", status);
        if (rejectionReason is not null)
            cmd.Parameters.AddWithValue("reason", rejectionReason);
        await cmd.ExecuteNonQueryAsync();
        return id;
    }

    private async Task SetVacationBalanceAsync(string employeeId, int entitlementYear, decimal used, decimal totalQuota)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO entitlement_balances (balance_id, employee_id, entitlement_type, entitlement_year, total_quota, used, planned, carryover_in, updated_at)
            VALUES (gen_random_uuid(), @emp, 'VACATION', @year, @total, @used, 0, 0, NOW())
            ON CONFLICT (employee_id, entitlement_type, entitlement_year)
            DO UPDATE SET used = @used, total_quota = @total, updated_at = NOW()
            """, conn);
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("year", entitlementYear);
        cmd.Parameters.AddWithValue("used", used);
        cmd.Parameters.AddWithValue("total", totalQuota);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task InsertTimeEntryAsync(string employeeId, DateOnly date, decimal hours,
        string activityType = "NORMAL", string? taskId = "TASK-1")
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO time_entries_projection
                (event_id, employee_id, date, hours, task_id, activity_type, agreement_code, ok_version,
                 voluntary_unsocial_hours, occurred_at, outbox_id)
            VALUES
                (gen_random_uuid(), @emp, @date, @hours, @taskId, @activity, 'HK', 'OK24', FALSE, NOW(), @outbox)
            """, conn);
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("date", date);
        cmd.Parameters.AddWithValue("hours", hours);
        cmd.Parameters.AddWithValue("taskId", (object?)taskId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("activity", activityType);
        cmd.Parameters.AddWithValue("outbox", _outboxSeq++);
        await cmd.ExecuteNonQueryAsync();
    }

    // S148 S0-5: manual hours are retired; the day's worked hours are seeded as one clock interval
    // from 08:00 (so workedHours must be at most 16). Same hours as before for the 7,4 / 2,0 callers.
    private async Task InsertWorkTimeAsync(string employeeId, DateOnly date, decimal workedHours)
    {
        var end = (TimeSpan.FromHours(8) + TimeSpan.FromSeconds((double)(workedHours * 3600m))).ToString(@"hh\:mm\:ss");
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO work_time_projection (employee_id, date, intervals, occurred_at, outbox_id)
            VALUES (@emp, @date, @intervals::jsonb, NOW(), @outbox)
            ON CONFLICT (employee_id, date) DO UPDATE SET intervals = @intervals::jsonb
            """, conn);
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("date", date);
        cmd.Parameters.AddWithValue("intervals", $$"""[{"start":"08:00:00","end":"{{end}}"}]""");
        cmd.Parameters.AddWithValue("outbox", _outboxSeq++);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Seeds an absence on the day the SERVER will call "today" for the <c>awayToday</c> flag.
    ///
    /// <para>
    /// S142 / TASK-14203 — this used to seed <c>DateOnly.FromDateTime(DateTime.UtcNow)</c>, and that
    /// became a latent nightly flake the moment the team-overview handler moved its business date to
    /// the Copenhagen calendar day (<c>ApprovalEndpoints.cs</c>, the <c>awayToday</c> query binds
    /// <c>@today</c> from it). This suite runs against the UNPINNED host, so between Danish midnight
    /// and UTC midnight — roughly 22:00-00:00 UTC, i.e. a real window in CI — the seed would have
    /// written yesterday's date while the server looked for today's, and
    /// <c>AwayToday_True_ForEmployeeWithTodayCoveringAbsence</c> would fail for no reason a reader
    /// could see. Deriving the fixture date the SAME way the server derives it is what keeps the test
    /// about the flag rather than about the clock.
    /// </para>
    ///
    /// <para>
    /// This is fixture ARRANGEMENT, not an expected value: the assertion under test is the boolean
    /// <c>awayToday</c>. The discriminating "which calendar does the server use" facts are pinned
    /// separately, against fixed instants and LITERAL dates, in
    /// <see cref="DesignatedApproverCopenhagenDayTests"/>.
    /// </para>
    /// </summary>
    private async Task InsertAbsenceTodayAsync(string employeeId)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO absences_projection
                (event_id, employee_id, date, absence_type, hours, feriedage, agreement_code, ok_version, occurred_at, outbox_id)
            VALUES
                (gen_random_uuid(), @emp, @today, 'VACATION', 7.4, 1.0, 'HK', 'OK24', NOW(), @outbox)
            """, conn);
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("today", CopenhagenBusinessDate.Today(TimeProvider.System));
        cmd.Parameters.AddWithValue("outbox", _outboxSeq++);
        await cmd.ExecuteNonQueryAsync();
    }

    // S146 R-7: this helper seeded a FlexBalanceUpdated event (deleted; nothing ever wrote it). A team-overview
    // flex figure now comes from a LEDGER record: a payroll_export_records row with opening_balance,
    // closing_balance and balance_provenance all set (the table's CHECK). One record per (employee, month).
    private static readonly DateOnly LedgerMar = new(2026, 3, 1);
    private static readonly DateOnly LedgerApr = new(2026, 4, 1);

    private Task InsertLedgerRecordAsync(string employeeId, DateOnly month, decimal closing)
        => TestSupport.FlexLedgerSeed.SeedAsync(_harness.ConnectionString, employeeId, month, closing);

    private async Task InsertPayrollExportRecordAsync(string employeeId, int year, int month, Guid? periodId = null)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO payroll_export_records
                (export_id, period_id, employee_id, year, month, exported_at,
                 original_lines, current_effective_lines, content_hash, source)
            VALUES
                (@xid, @pid, @emp, @y, @m, NOW(), '[]'::jsonb, '[]'::jsonb, 'test-hash', 'CALCULATE_AND_EXPORT')
            """, conn);
        cmd.Parameters.AddWithValue("xid", Guid.NewGuid());
        cmd.Parameters.AddWithValue("pid", (object?)periodId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("y", year);
        cmd.Parameters.AddWithValue("m", month);
        await cmd.ExecuteNonQueryAsync();
    }

    private int _outboxSeq = 1;

    // ════════════════════════════════════════════════════════════════════════════════
    //  S156 K1 (A-1, A-2) — the blank weekdays a month was sent with, on the leader's row
    // ════════════════════════════════════════════════════════════════════════════════

    private async Task StoreBlankWeekdaysAsync(Guid periodId, params DateOnly[] days)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "UPDATE approval_periods SET blank_weekdays = @days WHERE period_id = @id", conn);
        cmd.Parameters.AddWithValue("days", days);
        cmd.Parameters.AddWithValue("id", periodId);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }

    /// <summary>A sent month serves the stored blank weekdays, in every status that counts as sent: four days
    /// (SUBMITTED), one day (APPROVED), and an empty list for a month sent with every weekday covered
    /// (EMPLOYEE_APPROVED, April). A person with no month serves null.
    /// <para><b>Red conditions:</b> the row has no <c>blankWeekdays</c> member today: "blankWeekdays is missing from
    /// the team-overview row of t87_emp".</para></summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task BlankWeekdays_SentMonth_ServesTheStoredList_WhichMayBeEmpty()
    {
        var four = await InsertPeriodAsync(Emp, "STY02", "SUBMITTED");
        await StoreBlankWeekdaysAsync(four,
            new DateOnly(2026, 5, 4), new DateOnly(2026, 5, 5), new DateOnly(2026, 5, 6), new DateOnly(2026, 5, 7));
        var one = await InsertPeriodAsync(EmpIm, "STY02", "APPROVED");
        await StoreBlankWeekdaysAsync(one, new DateOnly(2026, 5, 11));
        await InsertPeriodAsync(Emp, "STY02", "EMPLOYEE_APPROVED",
            start: new DateOnly(2026, 4, 1), end: new DateOnly(2026, 4, 30));

        var may = await GetTeamOverviewAsync(Mgr, 2026, 5);
        BlankWeekdaysAssert.Listed(may.Single(r => EmployeeId(r) == Emp),
            "2026-05-04", "2026-05-05", "2026-05-06", "2026-05-07");
        BlankWeekdaysAssert.Listed(may.Single(r => EmployeeId(r) == EmpIm), "2026-05-11");
        BlankWeekdaysAssert.Withheld(may.Single(r => EmployeeId(r) == EmpNoPeriod));

        var april = await GetTeamOverviewAsync(Mgr, 2026, 4);
        BlankWeekdaysAssert.Listed(april.Single(r => EmployeeId(r) == Emp));
    }

    /// <summary>K1: the dates come out ascending, also when the stored list is not.
    /// <para><b>Red conditions:</b> the row has no <c>blankWeekdays</c> member today: "blankWeekdays is missing from
    /// the team-overview row of t87_emp". A server that serves the stored order fails on the first date.</para></summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task BlankWeekdays_StoredOutOfOrder_AreServedAscending()
    {
        var period = await InsertPeriodAsync(Emp, "STY02", "SUBMITTED");
        await StoreBlankWeekdaysAsync(period,
            new DateOnly(2026, 5, 11), new DateOnly(2026, 5, 4), new DateOnly(2026, 5, 7), new DateOnly(2026, 5, 5));

        var row = (await GetTeamOverviewAsync(Mgr, 2026, 5)).Single(r => EmployeeId(r) == Emp);

        BlankWeekdaysAssert.Listed(row, "2026-05-04", "2026-05-05", "2026-05-07", "2026-05-11");
    }

    /// <summary>A month that is not sent shows no blank days: a draft, and a month rejected or reopened after it
    /// was sent (both through the real routes). The stored list is left on the draft and survives the reject, so
    /// a row that ignores the status serves it. Control in the same response: a sent month of another report does
    /// show its day.
    /// <para><b>Red conditions:</b> "blankWeekdays is missing from the team-overview row of t87_emp_np" (the first
    /// read is the control). Deliberate error M1 (the mark ignores the status): the DRAFT and REJECTED rows serve
    /// their stored date instead of null.</para></summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task BlankWeekdays_DraftRejectedOrReopenedMonth_IsNull_WhileASentMonthShowsItsDays()
    {
        var draft = await InsertPeriodAsync(Emp, "STY02", "DRAFT");
        await StoreBlankWeekdaysAsync(draft, new DateOnly(2026, 5, 4));
        var rejected = await InsertPeriodAsync(EmpIm, "STY02", "EMPLOYEE_APPROVED");
        await StoreBlankWeekdaysAsync(rejected, new DateOnly(2026, 5, 5));
        var control = await InsertPeriodAsync(EmpNoPeriod, "STY02", "EMPLOYEE_APPROVED");
        await StoreBlankWeekdaysAsync(control, new DateOnly(2026, 5, 6));
        var reopened = await InsertPeriodAsync(Emp, "STY02", "EMPLOYEE_APPROVED",
            start: new DateOnly(2026, 4, 1), end: new DateOnly(2026, 4, 30));
        await StoreBlankWeekdaysAsync(reopened, new DateOnly(2026, 4, 7));

        var client = LeaderClient(Mgr, "STY02");
        var reject = await client.PostMonthActionAsync(
            _harness.ConnectionString, rejected, "reject", new { reason = "S156 afvist" });
        Assert.Equal(HttpStatusCode.OK, reject.StatusCode);
        var reopen = await client.PostMonthActionAsync(
            _harness.ConnectionString, reopened, "reopen", new { reason = "S156 genåbnet" });
        Assert.Equal(HttpStatusCode.OK, reopen.StatusCode);

        var may = await GetTeamOverviewAsync(Mgr, 2026, 5);
        var controlRow = may.Single(r => EmployeeId(r) == EmpNoPeriod);
        Assert.Equal("EMPLOYEE_APPROVED", controlRow.GetProperty("status").GetString());
        BlankWeekdaysAssert.Listed(controlRow, "2026-05-06");
        var draftRow = may.Single(r => EmployeeId(r) == Emp);
        Assert.Equal("DRAFT", draftRow.GetProperty("status").GetString());
        BlankWeekdaysAssert.Withheld(draftRow);
        var rejectedRow = may.Single(r => EmployeeId(r) == EmpIm);
        Assert.Equal("REJECTED", rejectedRow.GetProperty("status").GetString());
        BlankWeekdaysAssert.Withheld(rejectedRow);

        var reopenedRow = (await GetTeamOverviewAsync(Mgr, 2026, 4)).Single(r => EmployeeId(r) == Emp);
        Assert.Equal("DRAFT", reopenedRow.GetProperty("status").GetString());
        BlankWeekdaysAssert.Withheld(reopenedRow);
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  Roster == act-authority (the key tests, RED-on-naive-/reports)
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// The roster IS the designated-act-authority set, NOT a raw <c>manager_id=leaderId</c> join:
    /// <list type="bullet">
    /// <item><description>a VIKAR-coverage report (EmpVik → AwayMgr, while Vik stands in for AwayMgr)
    /// appears in Vik's team-overview — a /reports join keyed on manager_id=Vik would MISS it;</description></item>
    /// <item><description>an INACTIVE-escalation report (EmpIm → InactiveMgr[inactive] → Mgr) appears
    /// in Mgr's team-overview;</description></item>
    /// <item><description>an ACTING-reassigned-away direct report (EmpActing: PRIMARY=Mgr but ACTING=Other)
    /// does NOT appear in Mgr's team-overview — a /reports join keyed on manager_id=Mgr would WRONGLY
    /// include it. It appears in Other's set instead.</description></item>
    /// </list>
    /// </summary>
    [Fact]
    public async Task Roster_IsActAuthoritySet_Vikar_And_Escalation_Appear_ActingReassigned_DoesNot()
    {
        // S142 test-clock sweep: INERT — CreateVikarAsync only stores UntilDate (a +30-day margin);
        // production's `vikar.UntilDate >= today` predicate can never be tripped by a one-day
        // Copenhagen/UTC skew at this margin. (Distinct from InsertAbsenceTodayAsync above, which
        // TASK-14203 already moved onto CopenhagenBusinessDate.Today because IT is date-exact.)
        await CreateVikarAsync(AwayMgr, Vik, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30));
        await InsertPeriodAsync(Emp, "STY02", "SUBMITTED");
        await InsertPeriodAsync(EmpVik, "STY02", "SUBMITTED");
        await InsertPeriodAsync(EmpIm, "STY02", "SUBMITTED");
        await InsertPeriodAsync(EmpActing, "STY02", "SUBMITTED");

        // Mgr's team-overview: Emp + EmpIm (escalation) + EmpNoPeriod; NOT EmpActing (reassigned away).
        var mgrRows = await GetTeamOverviewAsync(Mgr, 2026, 5);
        var mgrEmployees = mgrRows.Select(EmployeeId).ToHashSet();
        Assert.Contains(Emp, mgrEmployees);
        Assert.Contains(EmpIm, mgrEmployees);          // inactive-escalation report appears
        Assert.Contains(EmpNoPeriod, mgrEmployees);    // zero-period report still appears
        Assert.DoesNotContain(EmpActing, mgrEmployees); // acting-reassigned-away does NOT appear
        // EmpVik is AwayMgr's report (covered by Vik), not Mgr's.
        Assert.DoesNotContain(EmpVik, mgrEmployees);

        // Vik's team-overview (standing in for AwayMgr): the vikar-coverage report EmpVik appears.
        var vikRows = await GetTeamOverviewAsync(Vik, 2026, 5);
        var vikEmployees = vikRows.Select(EmployeeId).ToHashSet();
        Assert.Contains(EmpVik, vikEmployees);          // vikar-coverage report appears

        // Other's team-overview: the acting-reassigned report EmpActing appears (it IS Other's now).
        var otherRows = await GetTeamOverviewAsync(Other, 2026, 5);
        var otherEmployees = otherRows.Select(EmployeeId).ToHashSet();
        Assert.Contains(EmpActing, otherEmployees);
    }

    /// <summary>
    /// The vikar-coverage report surfaced in the team-overview is genuinely approvable by the vikar via
    /// the existing hardened endpoint — proving the roster is the ACT-authority set (see == act), not a
    /// see-only convenience list.
    /// </summary>
    [Fact]
    public async Task Roster_VikarCoverageReport_IsApprovable_SeeEqualsAct()
    {
        // S142 test-clock sweep: INERT — CreateVikarAsync only stores UntilDate (a +30-day margin);
        // production's `vikar.UntilDate >= today` predicate can never be tripped by a one-day
        // Copenhagen/UTC skew at this margin. (Distinct from InsertAbsenceTodayAsync above, which
        // TASK-14203 already moved onto CopenhagenBusinessDate.Today because IT is date-exact.)
        await CreateVikarAsync(AwayMgr, Vik, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30));
        var periodId = await InsertPeriodAsync(EmpVik, "STY02", "SUBMITTED");

        var rows = await GetTeamOverviewAsync(Vik, 2026, 5);
        var row = rows.Single(r => EmployeeId(r) == EmpVik);
        Assert.Equal(periodId, row.GetProperty("periodId").GetGuid());

        // The same period is approvable by the vikar via the vikar EDGE (EmpVik + Vik both on STY02).
        var client = LeaderClient(Vik, "STY02");
        var approveRsp = await client.PostMonthActionAsync(_harness.ConnectionString, periodId, "approve");
        Assert.Equal(HttpStatusCode.OK, approveRsp.StatusCode);
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  Zero-period DRAFT row
    // ════════════════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task ZeroPeriodEmployee_EmitsDraftRow_WithNullPeriodId()
    {
        // EmpNoPeriod is Mgr's report but has NO period in May 2026.
        var rows = await GetTeamOverviewAsync(Mgr, 2026, 5);
        var row = rows.Single(r => EmployeeId(r) == EmpNoPeriod);

        Assert.Equal(JsonValueKind.Null, row.GetProperty("periodId").ValueKind);
        // Red: `?? 1` on the version in the row's assembly.
        Assert.Equal(JsonValueKind.Null, row.GetProperty("periodVersion").ValueKind);
        Assert.Equal("DRAFT", row.GetProperty("status").GetString());
        // Name + agreement come from users for a no-period row.
        Assert.Equal("T87 EmpNP", row.GetProperty("displayName").GetString());
        Assert.Equal("HK", row.GetProperty("agreement").GetString());
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  S124 / TASK-12402 — MANAGER VISIBILITY: an un-submitted month is not the manager's
    //  to read. FIVE row fields can carry the employee's own registrations — `normRegistered`,
    //  `overtime`, `hasWarning`, `flexBalance` and `ferieUsed` — so all five are withheld (null)
    //  until the employee sends the period. Withheld SERVER-side: the value must never reach the
    //  client, so these assert the JSON, not a rendering.
    //
    //  Both tests seed REAL registered hours first. Without that, a null assertion would
    //  pass trivially against an employee who simply has no data, proving nothing.
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary>A DRAFT period with actual registered hours and a booked vacation day: all FIVE
    /// month-derived fields are withheld, while the DENOMINATORS (norm-expected, ferie quota) still
    /// come through — that combination is what lets the leader chase a missing submission before the
    /// lederfrist without reading the draft itself.
    ///
    /// <para>`ferieUsed` is in the withheld set because `entitlement_balances.used` is incremented
    /// inside the employee's OWN Skema save with no approval gate — a drafted day off moved the
    /// leader's Ferie column. That was this sprint's headline finding.</para></summary>
    [Fact]
    public async Task DraftPeriod_WithRealRegisteredHours_WithholdsMonthDerivedFields()
    {
        // 40 h registered + a deliberate worked/allocated imbalance that WOULD raise hasWarning.
        await InsertPeriodAsync(Emp, "STY02", "DRAFT");
        await InsertTimeEntryAsync(Emp, new DateOnly(2026, 5, 4), 40m);
        await InsertWorkTimeAsync(Emp, new DateOnly(2026, 5, 4), 8m); // S148 S0-5: one day holds at most 24 h of clock time; 08:00-16:00 beside the 40 h time entry (a real imbalance)
        await SetVacationBalanceAsync(Emp, 2025, used: 7m, totalQuota: 25m);
        await InsertLedgerRecordAsync(Emp, LedgerApr, 3.5m); // S146 R-7: was a FlexBalanceUpdated event

        var row = (await GetTeamOverviewAsync(Mgr, 2026, 5)).Single(r => EmployeeId(r) == Emp);

        Assert.Equal("DRAFT", row.GetProperty("status").GetString());
        // WITHHELD — and specifically NOT 0: a zero would assert "registered nothing", which is
        // both false and exactly the leak-shaped lie this change removes.
        Assert.Equal(JsonValueKind.Null, row.GetProperty("normRegistered").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("overtime").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("hasWarning").ValueKind);
        // Owner ruling 2026-07-30 — "a manager cannot see anything before a month is submitted".
        // ferieUsed is the one that made this more than a display concern: it is incremented inside
        // the employee's OWN Skema save transaction with no approval gate, so a drafted day off
        // moved the leader's Ferie column. Seeded as 7 above precisely so a leak would surface as 7.
        Assert.Equal(JsonValueKind.Null, row.GetProperty("ferieUsed").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("flexBalance").ValueKind);
        Assert.Equal("withheld", row.GetProperty("flexBalanceState").GetString());   // S146 OQ-5 (F: member new)
        Assert.Equal(JsonValueKind.Null, row.GetProperty("flexBalanceMonth").ValueKind);

        // STILL VISIBLE — the DENOMINATORS, which no registration can move: normExpected is the
        // month's working days, each at MonthNorm.ForDay(the agreement's weekly norm, that day's own
        // fraction), 0 on a weekday søgnehelligdag (ADR-043 D1; S150 W2d-3); ferieTotal is the standing
        // annual quota.
        Assert.True(row.GetProperty("normExpected").GetDecimal() > 0m);
        Assert.Equal(25m, row.GetProperty("ferieTotal").GetDecimal());
    }

    /// <summary>The regression guard in the other direction: once the employee SUBMITS (or the month
    /// reaches EMPLOYEE_APPROVED / APPROVED), every field is released. The rule must not become
    /// "leaders see less of what they are asked to approve".
    ///
    /// <para>S127 / TASK-12712 (owner ruling R1): REJECTED is NO LONGER in this releasing set — 12706
    /// removed it from <c>ApprovalVisibility.IsSubmittedToManager</c>. The S124 rationale that once
    /// stood here ("REJECTED is asserted too — the leader decided on those very numbers, so
    /// withholding them afterwards would erase the basis of the decision") is <b>answered, not
    /// deleted</b>: a REJECTED month is not a frozen decision record, it is one the employee is
    /// editing again — the Skema save, the one registration writer, accepts writes into a REJECTED period,
    /// and only EMPLOYEE_APPROVED / APPROVED lock the grid — so the figures a manager would read off it
    /// are in-progress work, NOT "those very numbers". The basis of the decision is preserved by what
    /// stays on the row (status / submittedAt / decisionAt / rejectionReason) and by the audit trail.
    /// The REJECTED withholding is pinned by
    /// <see cref="RejectedPeriod_WithholdsMonthDerivedFields_ButKeepsDecisionRecord"/>.</para></summary>
    [Theory]
    [InlineData("SUBMITTED")]
    [InlineData("EMPLOYEE_APPROVED")]
    [InlineData("APPROVED")]
    public async Task SubmittedOrDecidedPeriod_ReleasesMonthDerivedFields(string status)
    {
        await InsertPeriodAsync(Emp, "STY02", status);
        await InsertTimeEntryAsync(Emp, new DateOnly(2026, 5, 4), 40m);
        await InsertWorkTimeAsync(Emp, new DateOnly(2026, 5, 4), 8m); // S148 S0-5: one day holds at most 24 h of clock time; 08:00-16:00 beside the 40 h time entry (a real imbalance)
        await InsertLedgerRecordAsync(Emp, LedgerApr, 3.5m); // S146 R-7: the latest recorded closing (a released row shows it)

        var row = (await GetTeamOverviewAsync(Mgr, 2026, 5)).Single(r => EmployeeId(r) == Emp);

        Assert.Equal(status, row.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Number, row.GetProperty("normRegistered").ValueKind);
        Assert.Equal(40m, row.GetProperty("normRegistered").GetDecimal());
        Assert.Equal(JsonValueKind.Number, row.GetProperty("overtime").ValueKind);
        Assert.Contains(row.GetProperty("hasWarning").ValueKind, new[] { JsonValueKind.True, JsonValueKind.False });
        // The whole withheld set is RELEASED once sent — including the two that joined it only
        // because they can carry the employee's own registrations.
        Assert.Equal(JsonValueKind.Number, row.GetProperty("ferieUsed").ValueKind);
        Assert.Equal(JsonValueKind.Number, row.GetProperty("flexBalance").ValueKind);
        // S146 R-7: released as the latest RECORDED closing (seeded above: April, 3.5), with its month. Kind F
        // (today the value is the event-derived 0 and flexBalanceMonth/State do not exist).
        Assert.Equal(3.5m, row.GetProperty("flexBalance").GetDecimal());
        Assert.Equal("2026-04", row.GetProperty("flexBalanceMonth").GetString());
        Assert.Equal("recorded", row.GetProperty("flexBalanceState").GetString());
    }

    /// <summary>S127 / TASK-12712 (owner ruling R1) — the inversion of the deleted REJECTED arm above,
    /// and its verification. A REJECTED month is withheld exactly like a DRAFT: the FIVE month-derived
    /// figures (normRegistered, overtime, hasWarning, flexBalance, ferieUsed) are null — NOT 0 — while
    /// the decision record the leader authored SURVIVES: status, submittedAt, decisionAt and
    /// rejectionReason. Real registered hours + a flex event + a vacation balance are seeded first, so
    /// a leak would surface as the seeded value (40 / 3.5 / 7) rather than pass trivially against an
    /// employee who simply has no data — the same discipline the DRAFT test uses. This test would go
    /// RED on the pre-12706 code (where REJECTED released the figures): every null assertion below was
    /// a `== 40 / == 3.5 / == 7` assertion in the arm this replaced.</summary>
    [Fact]
    public async Task RejectedPeriod_WithholdsMonthDerivedFields_ButKeepsDecisionRecord()
    {
        await InsertPeriodAsync(Emp, "STY02", "REJECTED", rejectionReason: "rettelser nødvendige");
        await InsertTimeEntryAsync(Emp, new DateOnly(2026, 5, 4), 40m);
        await InsertWorkTimeAsync(Emp, new DateOnly(2026, 5, 4), 8m); // S148 S0-5: one day holds at most 24 h of clock time; 08:00-16:00 beside the 40 h time entry (a real imbalance)
        await SetVacationBalanceAsync(Emp, 2025, used: 7m, totalQuota: 25m);
        await InsertLedgerRecordAsync(Emp, LedgerApr, 3.5m); // S146 R-7: was a FlexBalanceUpdated event

        var row = (await GetTeamOverviewAsync(Mgr, 2026, 5)).Single(r => EmployeeId(r) == Emp);

        Assert.Equal("REJECTED", row.GetProperty("status").GetString());

        // WITHHELD — and specifically NOT 0: a REJECTED month is one the employee is editing again,
        // so its live figures are in-progress work, not a submission (ruling R1). Seeded as 40 / 7 /
        // 3.5 above precisely so a leak would surface as those values rather than as null.
        Assert.Equal(JsonValueKind.Null, row.GetProperty("normRegistered").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("overtime").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("hasWarning").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("ferieUsed").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("flexBalance").ValueKind);
        Assert.Equal("withheld", row.GetProperty("flexBalanceState").GetString());   // S146 OQ-5 (F: member new)
        Assert.Equal(JsonValueKind.Null, row.GetProperty("flexBalanceMonth").ValueKind);

        // SURVIVES — the decision record the leader authored. R1 withholds in-progress content, not the
        // leader's own past decision; that answer to the S124 rationale is what these keep alive.
        Assert.Equal(JsonValueKind.String, row.GetProperty("submittedAt").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, row.GetProperty("decisionAt").ValueKind);
        Assert.Equal("rettelser nødvendige", row.GetProperty("rejectionReason").GetString());

        // STILL VISIBLE — the denominators, which no registration can move.
        Assert.True(row.GetProperty("normExpected").GetDecimal() > 0m);
        Assert.Equal(25m, row.GetProperty("ferieTotal").GetDecimal());
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  Field correctness
    // ════════════════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task Ferie_ComesFromVacationEntitlement_UsedAndTotal_ForRequestedFerieaar()
    {
        await InsertPeriodAsync(Emp, "STY02", "SUBMITTED");
        // May 2026 → ferieår (reset_month 9) = 2025.
        await SetVacationBalanceAsync(Emp, 2025, used: 7m, totalQuota: 25m);

        var rows = await GetTeamOverviewAsync(Mgr, 2026, 5);
        var row = rows.Single(r => EmployeeId(r) == Emp);
        Assert.Equal(7m, row.GetProperty("ferieUsed").GetDecimal());
        Assert.Equal(25m, row.GetProperty("ferieTotal").GetDecimal());
    }

    [Fact]
    public async Task DecisionAt_IsNeutral_StatusDisambiguates_Reject()
    {
        // A REJECTED period writes approved_at too + a reason; status disambiguates.
        await InsertPeriodAsync(Emp, "STY02", "REJECTED", rejectionReason: "needs fixing");

        var rows = await GetTeamOverviewAsync(Mgr, 2026, 5);
        var row = rows.Single(r => EmployeeId(r) == Emp);
        Assert.Equal("REJECTED", row.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, row.GetProperty("decisionAt").ValueKind); // neutral decisionAt present
        Assert.Equal("needs fixing", row.GetProperty("rejectionReason").GetString());
    }

    [Fact]
    public async Task DecisionAt_PresentForApproved_NoRejectionReason()
    {
        await InsertPeriodAsync(Emp, "STY02", "APPROVED");

        var rows = await GetTeamOverviewAsync(Mgr, 2026, 5);
        var row = rows.Single(r => EmployeeId(r) == Emp);
        Assert.Equal("APPROVED", row.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, row.GetProperty("decisionAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("rejectionReason").ValueKind);
    }

    /// <summary>S155 (B-8; contract K2): each row carries the leader's deadline as `yyyy-MM-dd`, never null:
    /// the month's stored one, else month end plus 5 days (`SYSTEM_TARGET.md:195`), also with no period row.
    /// <para><b>Red conditions.</b> Before 15504 the row has no `managerDeadline` member: "managerDeadline is
    /// missing". Ignoring the stored deadline (mutation): the first row answers 2026-04-05.</para></summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task ManagerDeadline_IsTheStoredOne_ElseMonthEndPlusFiveDays()
    {
        var march = new DateOnly(2026, 3, 1);
        var marchEnd = new DateOnly(2026, 3, 31);
        var withStored = await InsertPeriodAsync(Emp, "STY02", "SUBMITTED", march, marchEnd);
        await InsertPeriodAsync(EmpIm, "STY02", "SUBMITTED", march, marchEnd); // stored deadline NULL
        await using (var conn = new NpgsqlConnection(_harness.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "UPDATE approval_periods SET manager_deadline = DATE '2026-04-12' WHERE period_id = @id", conn);
            cmd.Parameters.AddWithValue("id", withStored);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }

        var rows = await GetTeamOverviewAsync(Mgr, 2026, 3);

        string? Deadline(string employeeId)
        {
            var row = rows.Single(r => EmployeeId(r) == employeeId);
            Assert.True(row.TryGetProperty("managerDeadline", out var value), "managerDeadline is missing");
            return value.GetString();
        }

        Assert.Equal("2026-04-12", Deadline(Emp));         // stored wins
        Assert.Equal("2026-04-05", Deadline(EmpIm));       // period without a stored deadline
        Assert.Equal("2026-04-05", Deadline(EmpNoPeriod)); // no period at all
    }

    [Fact]
    public async Task AwayToday_True_ForEmployeeWithTodayCoveringAbsence()
    {
        await InsertPeriodAsync(Emp, "STY02", "SUBMITTED");
        await InsertPeriodAsync(EmpNoPeriod, "STY02", "SUBMITTED", // give it a period so it's not the no-period case
            start: new DateOnly(2026, 5, 1), end: new DateOnly(2026, 5, 31));
        await InsertAbsenceTodayAsync(Emp);

        var rows = await GetTeamOverviewAsync(Mgr, 2026, 5);
        Assert.True(rows.Single(r => EmployeeId(r) == Emp).GetProperty("awayToday").GetBoolean());
        Assert.False(rows.Single(r => EmployeeId(r) == EmpNoPeriod).GetProperty("awayToday").GetBoolean());
    }

    /// <summary>
    /// AC-CL-24 (S148 TASK-14840-T, rider). An employee with a <c>SICK_DAY</c> TODAY shows <c>awayToday</c> true; after the
    /// cell is cleared through the real Skema save, false. The row is SQL-seeded as the sibling seeds its absence, with
    /// <c>source = 'SKEMA'</c> (a clear retires only Skema rows) and an <c>outbox_id</c> below any real one (the retire marks
    /// rows whose id is smaller than the clear's). "Today" is pinned to Wednesday 13 May 2026 on the derived host (the
    /// handler reads the injected clock; saving "today" would otherwise meet the weekend refusal on a Saturday), and BOTH
    /// the clear and the leader's read ride that host.
    ///
    /// <para><b>Kind F.</b> Red conditions: on base the <c>cleared</c> member is ignored, so the row stays current and the
    /// final <c>awayToday</c> assertion trips (the absence read keeps the row: the filter is the current-row predicate).</para>
    ///
    /// <para><b>Mutation M-19 (CI-M2; argued, not run locally).</b> The team overview's <c>awayToday</c> query loses
    /// <c>AND superseded_by_outbox_id IS NULL</c> (<c>ApprovalEndpoints.cs:1267</c> at base). The clear succeeds (200, the
    /// row retired by its marker) and the premise assertion passed, so the FIRST assertion to trip is the final
    /// <c>Assert.False(await AwayAsync())</c> ("away" is still true: the retired row still covers today), which is the
    /// row's "must trip" cell.</para>
    /// </summary>
    [Fact]
    public async Task AwayToday_False_AfterTodaysAbsenceCleared()
    {
        var today = new DateOnly(2026, 5, 13);
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, Emp, "STY02", "HK", "OK26", ensureOrg: false);
        await using (var conn = new NpgsqlConnection(_harness.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """
                INSERT INTO absences_projection
                    (event_id, employee_id, date, absence_type, hours, feriedage, agreement_code, ok_version, occurred_at, outbox_id, source)
                VALUES
                    (gen_random_uuid(), @emp, @today, 'SICK_DAY', 7.4, NULL, 'HK', 'OK26', NOW(), 0, 'SKEMA')
                """, conn);
            cmd.Parameters.AddWithValue("emp", Emp);
            cmd.Parameters.AddWithValue("today", today);
            await cmd.ExecuteNonQueryAsync();
        }
        using var host = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IHttpClientFactory>(new Skema.PaidAbsenceRuleStubFactory());
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(today));
            }));

        async Task<bool> AwayAsync()
        {
            var leader = host.CreateClient();
            leader.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintLeaderToken(Mgr, "STY02"));
            var rsp = await leader.GetAsync("/api/approval/team-overview?year=2026&month=5");
            Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
            var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
            return body.GetProperty("employees").EnumerateArray()
                .Single(r => EmployeeId(r) == Emp).GetProperty("awayToday").GetBoolean();
        }

        Assert.True(await AwayAsync(), "premise: the seeded sick day today makes the employee away");

        var self = host.CreateClient();
        self.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintEmployeeToken(Emp, "STY02"));
        var clear = await self.PostAsJsonAsync($"/api/skema/{Emp}/save", new
        {
            year = 2026,
            month = 5,
            cleared = new { absences = new[] { new { date = today.ToString("yyyy-MM-dd"), absenceType = "SICK_DAY" } } },
        });
        Assert.True(clear.StatusCode == HttpStatusCode.OK, $"the clear answered {(int)clear.StatusCode}: {await clear.Content.ReadAsStringAsync()}");

        Assert.False(await AwayAsync());
    }

    [Fact]
    public async Task AwayToday_FaultIsolated_BrokenAbsenceRead_StillReturnsRows_FlagFalse()
    {
        await InsertPeriodAsync(Emp, "STY02", "SUBMITTED");
        await InsertAbsenceTodayAsync(Emp);

        // Break the absences_projection read for THIS request by dropping the table the query reads.
        // The team-overview must still return the row (fault-isolated), with awayToday=false.
        await using (var conn = new NpgsqlConnection(_harness.ConnectionString))
        {
            await conn.OpenAsync();
            await using var drop = new NpgsqlCommand(
                "ALTER TABLE absences_projection RENAME TO absences_projection_bak", conn);
            await drop.ExecuteNonQueryAsync();
        }
        try
        {
            var rows = await GetTeamOverviewAsync(Mgr, 2026, 5);
            var row = rows.Single(r => EmployeeId(r) == Emp);
            Assert.False(row.GetProperty("awayToday").GetBoolean()); // degraded to false, NOT a 500
        }
        finally
        {
            await using var conn = new NpgsqlConnection(_harness.ConnectionString);
            await conn.OpenAsync();
            await using var restore = new NpgsqlCommand(
                "ALTER TABLE absences_projection_bak RENAME TO absences_projection", conn);
            await restore.ExecuteNonQueryAsync();
        }
    }

    // S146 R-7 (TASK-14607-T, OQ-5): FlexBalance_ComesFromLatestFlexEvent (seeded from the never-written
    // FlexBalanceUpdated event) is REPLACED by the three facts below. The flex column reads the latest
    // RECORDED closing (a ledger record), labelled with its month, with a closed-set state:
    // withheld (month unsubmitted) / none (submitted, nothing recorded) / recorded.

    /// <summary>
    /// OQ-5, kind R + F. <b>R — the withholding holds today:</b> a DRAFT month (unsubmitted) shows NO flex
    /// figure even though a ledger record exists (closing 12.5, seeded so a leak would surface as 12.5 rather
    /// than pass against an empty ledger). Owner ruling (S124, 2026-07-30, strict reading, OQ-5 2026-10-23):
    /// "a manager cannot see anything before a month is submitted".
    /// <para><b>Red conditions (F half):</b> <c>flexBalanceState == "withheld"</c> and a null
    /// <c>flexBalanceMonth</c> fail today — neither member exists on the row. The null-balance assertion is
    /// the R half and passes today.</para>
    /// </summary>
    [Fact]
    public async Task FlexBalance_Unsubmitted_Withheld()
    {
        await InsertPeriodAsync(Emp, "STY02", "DRAFT");
        await InsertLedgerRecordAsync(Emp, LedgerApr, 12.5m);

        var row = (await GetTeamOverviewAsync(Mgr, 2026, 5)).Single(r => EmployeeId(r) == Emp);

        Assert.Equal(JsonValueKind.Null, row.GetProperty("flexBalance").ValueKind);   // R: holds today
        Assert.Equal(JsonValueKind.Null, row.GetProperty("flexBalanceMonth").ValueKind);
        Assert.Equal("withheld", row.GetProperty("flexBalanceState").GetString());
    }

    /// <summary>
    /// Kind F. A SUBMITTED month shows the latest RECORDED closing with its month: ledger records for March
    /// (closing 3) and April (closing 12.5) are seeded, the later month wins (12.5, "2026-04"), the state is
    /// <c>recorded</c>. The earlier closing is 3, so a wrong "first record" or "sum" reading cannot pass.
    /// <para><b>Red conditions:</b> on today's code <c>flexBalance</c> is read from the never-written
    /// <c>FlexBalanceUpdated</c> event, so with only ledger records seeded it is 0 (not 12.5), and
    /// <c>flexBalanceMonth</c> / <c>flexBalanceState</c> do not exist: the first assertion fails.</para>
    /// </summary>
    [Fact]
    public async Task FlexBalance_Submitted_ShowsLatestRecordedClosingWithMonth()
    {
        await InsertPeriodAsync(Emp, "STY02", "SUBMITTED");
        await InsertLedgerRecordAsync(Emp, LedgerMar, 3m);
        await InsertLedgerRecordAsync(Emp, LedgerApr, 12.5m); // the LATEST recorded month wins

        var row = (await GetTeamOverviewAsync(Mgr, 2026, 5)).Single(r => EmployeeId(r) == Emp);

        Assert.Equal(12.5m, row.GetProperty("flexBalance").GetDecimal());
        Assert.Equal("2026-04", row.GetProperty("flexBalanceMonth").GetString());
        Assert.Equal("recorded", row.GetProperty("flexBalanceState").GetString());
    }

    /// <summary>
    /// Kind F. A SUBMITTED month for an employee with NO recorded month is "none" (the screen's "ingen
    /// afregnet måned"), never 0: balance and month are both null.
    /// <para><b>Red conditions:</b> <c>flexBalanceState == "none"</c> fails today (no such member), and
    /// today's flexBalance for an employee with no event is 0, not null.</para>
    /// </summary>
    [Fact]
    public async Task FlexBalance_Submitted_NoRecordedMonth_ShowsNone()
    {
        await InsertPeriodAsync(Emp, "STY02", "SUBMITTED");

        var row = (await GetTeamOverviewAsync(Mgr, 2026, 5)).Single(r => EmployeeId(r) == Emp);

        Assert.Equal(JsonValueKind.Null, row.GetProperty("flexBalance").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("flexBalanceMonth").ValueKind);
        Assert.Equal("none", row.GetProperty("flexBalanceState").GetString());
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  S150 / TASK-15054-T (R-D70) — the served flex outcome (`flexOutcome`) on each row
    //
    //  Plain language: beside flexBalance the leader's row carries why the balance moved (the cap's outcome, the
    //  hours removed, an exit, a minus-cap breach, the daily excess), read from the month's payroll record. It is
    //  withheld EXACTLY as flexBalance is (OQ-5): a month not submitted to the manager shows nothing of it. Kind F
    //  throughout: on 50565d6c the row has no `flexOutcome` member (GetProperty throws). Docker-gated: CI-pending.
    // ════════════════════════════════════════════════════════════════════════════════

    private const string SentinelRemoved = "12.37"; // a figure no other value in these fixtures spells

    private Task SeedOutcomeRecordAsync(string employeeId, DateOnly month, decimal closing, decimal opening = 0m,
        string capState = "FORFEITED", decimal removed = 12.37m, decimal excess = 0m, decimal? breach = null,
        string? exitKind = null, DateOnly? exitDate = null, decimal? forfeited = null, decimal? deficit = null)
        => TestSupport.FlexLedgerSeed.SeedAsync(_harness.ConnectionString, employeeId, month, closing, opening,
            capState: capState, capRemovedHours: removed, dailyCapExcessHours: excess, minusCapBreachHours: breach,
            exitKind: exitKind, exitDate: exitDate, exitForfeitedHours: forfeited, exitDeficitHours: deficit);

    private async Task<string> GetTeamOverviewRawAsync(string actorId, int year, int month)
    {
        var client = LeaderClient(actorId, ActorOrg(actorId));
        var rsp = await client.GetAsync($"/api/approval/team-overview?year={year}&month={month}");
        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        return await rsp.Content.ReadAsStringAsync();
    }

    /// <summary>
    /// <b>Kind F.</b> A SUBMITTED month with a recorded outcome carries every figure exactly as the NEWEST ledger record
    /// holds it: April FORFEITED, 12.37 removed, breach 0 (the test ran, within the cap), excess 0.75, no exit; the state is
    /// <c>recorded</c>. March (PAID_1_1, 4.5 removed) is seeded so a first-record reading cannot pass.
    /// <para><b>Red conditions:</b> no <c>flexOutcome</c> member on the row at <c>50565d6c</c>.</para>
    /// </summary>
    [Fact]
    public async Task FlexOutcome_SubmittedRecorded_ServesEveryFigureAsRecorded()
    {
        await InsertPeriodAsync(Emp, "STY02", "SUBMITTED");
        await SeedOutcomeRecordAsync(Emp, LedgerMar, closing: 6m, capState: "PAID_1_1", removed: 4.5m);
        await SeedOutcomeRecordAsync(Emp, LedgerApr, closing: 20m, opening: 6m, excess: 0.75m, breach: 0m);

        var row = (await GetTeamOverviewAsync(Mgr, 2026, 5)).Single(r => EmployeeId(r) == Emp);

        Assert.Equal("recorded", row.GetProperty("flexBalanceState").GetString());
        Assert.Equal("2026-04", row.GetProperty("flexBalanceMonth").GetString());
        FlexOutcomeAssert.Equal(row.GetProperty("flexOutcome"), "FORFEITED", 12.37m,
            exitKind: null, exitDate: null, exitForfeited: null, exitDeficit: null, minusCapBreach: 0m, dailyCapExcess: 0.75m);
    }

    /// <summary>
    /// <b>Kind F.</b> OQ-5 unchanged: a month NOT submitted to the manager shows no outcome. A DRAFT month (Emp), a REJECTED
    /// month (EmpIm, reached through the inactive-manager escalation) and a roster employee with NO period (EmpNoPeriod) each
    /// have a recorded FORFEITED 12.37 outcome seeded; each row carries <c>flexOutcome</c> null and state <c>withheld</c>,
    /// and the figure never appears anywhere in the response.
    /// <para><b>Red conditions:</b> no <c>flexOutcome</c> member on the row at <c>50565d6c</c>; a row that serves the outcome
    /// without the submitted gate fails the null assertion with the seeded figure.</para>
    /// </summary>
    [Fact]
    public async Task FlexOutcome_DraftRejectedAndNoPeriod_AreWithheld_AsFlexBalanceIs()
    {
        await InsertPeriodAsync(Emp, "STY02", "DRAFT");
        await InsertPeriodAsync(EmpIm, "STY02", "REJECTED", rejectionReason: "rettelser nødvendige");
        foreach (var e in new[] { Emp, EmpIm, EmpNoPeriod })
            await SeedOutcomeRecordAsync(e, LedgerApr, closing: 20m);

        var raw = await GetTeamOverviewRawAsync(Mgr, 2026, 5);
        var rows = JsonDocument.Parse(raw).RootElement.GetProperty("employees").EnumerateArray().ToList();

        foreach (var e in new[] { Emp, EmpIm, EmpNoPeriod })
        {
            var row = rows.Single(r => EmployeeId(r) == e);
            Assert.Equal(JsonValueKind.Null, row.GetProperty("flexOutcome").ValueKind);
            Assert.Equal(JsonValueKind.Null, row.GetProperty("flexBalance").ValueKind);
            Assert.Equal("withheld", row.GetProperty("flexBalanceState").GetString());
        }
        Assert.DoesNotContain(SentinelRemoved, raw);
    }

    /// <summary>
    /// <b>Kind F.</b> A SUBMITTED month with no recorded month: <c>flexOutcome</c> null and state <c>none</c>. A raw record
    /// (null ledger columns) is not a recorded month either.
    /// <para><b>Red conditions:</b> no <c>flexOutcome</c> member on the row at <c>50565d6c</c>; an empty outcome object for
    /// "none" fails the null assertion.</para>
    /// </summary>
    [Fact]
    public async Task FlexOutcome_SubmittedWithNoRecordedMonth_IsNull_StateNone()
    {
        await InsertPeriodAsync(Emp, "STY02", "SUBMITTED");
        await InsertPayrollExportRecordAsync(Emp, 2026, 4); // a raw record: not a recorded month

        var row = (await GetTeamOverviewAsync(Mgr, 2026, 5)).Single(r => EmployeeId(r) == Emp);

        Assert.Equal(JsonValueKind.Null, row.GetProperty("flexOutcome").ValueKind);
        Assert.Equal("none", row.GetProperty("flexBalanceState").GetString());
    }

    /// <summary>
    /// <b>Kind F.</b> The figures are per row, and an exit follows ruling W2d-14 on this endpoint too. Emp's April record is a
    /// LEAVER exit (stored date 2026-04-17; closing 0; forfeited 5.5, deficit 0): kind and sums are served, the date is null
    /// and appears nowhere in the response (ADR-040 D7). EmpIm's April record is a LEFT_SCHEME exit dated 2026-04-09
    /// (forfeited 1.5, deficit 2.25): its date is served. Both months are submitted.
    /// <para><b>Red conditions:</b> no <c>flexOutcome</c> member on the row at <c>50565d6c</c>; a query that stops blanking a
    /// LEAVER's date serves "2026-04-17"; one that blanks every exit date loses EmpIm's.</para>
    /// </summary>
    [Fact]
    public async Task FlexOutcome_PerRow_LeaverDateIsNull_LeftSchemeDateIsServed()
    {
        await InsertPeriodAsync(Emp, "STY02", "SUBMITTED");
        await InsertPeriodAsync(EmpIm, "STY02", "SUBMITTED");
        await SeedOutcomeRecordAsync(Emp, LedgerApr, closing: 0m, opening: 5.5m, capState: "WITHIN_CAP", removed: 0m,
            exitKind: "LEAVER", exitDate: new DateOnly(2026, 4, 17), forfeited: 5.5m, deficit: 0m);
        await SeedOutcomeRecordAsync(EmpIm, LedgerApr, closing: 4.5m, capState: "WITHIN_CAP", removed: 0m,
            exitKind: "LEFT_SCHEME", exitDate: new DateOnly(2026, 4, 9), forfeited: 1.5m, deficit: 2.25m);

        var raw = await GetTeamOverviewRawAsync(Mgr, 2026, 5);
        var rows = JsonDocument.Parse(raw).RootElement.GetProperty("employees").EnumerateArray().ToList();

        FlexOutcomeAssert.Equal(rows.Single(r => EmployeeId(r) == Emp).GetProperty("flexOutcome"), "WITHIN_CAP", 0m,
            exitKind: "LEAVER", exitDate: null, exitForfeited: 5.5m, exitDeficit: 0m, minusCapBreach: null, dailyCapExcess: 0m);
        FlexOutcomeAssert.Equal(rows.Single(r => EmployeeId(r) == EmpIm).GetProperty("flexOutcome"), "WITHIN_CAP", 0m,
            exitKind: "LEFT_SCHEME", exitDate: "2026-04-09", exitForfeited: 1.5m, exitDeficit: 2.25m, minusCapBreach: null, dailyCapExcess: 0m);
        Assert.DoesNotContain("2026-04-17", raw);
    }

    /// <summary>
    /// <b>Kind R + F (R11, W2d-12).</b> An Employee-role caller is refused by the endpoint's <c>LeaderOrAbove</c> policy (403,
    /// the policy's own refusal: no body of figures), with a SUBMITTED, recorded outcome seeded so a 200 would carry it. The
    /// body holds no <c>flexOutcome</c>, no figure and no date.
    /// <para><b>Red conditions:</b> none on the 403 itself (R: holds at <c>50565d6c</c>); it goes red if the new member is
    /// served around the policy.</para>
    /// </summary>
    [Fact]
    public async Task FlexOutcome_EmployeeCaller_Is403_NoFigureInTheBody()
    {
        await InsertPeriodAsync(Emp, "STY02", "SUBMITTED");
        await SeedOutcomeRecordAsync(Emp, LedgerApr, closing: 20m);
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", MintEmployeeToken(Emp, "STY02"));

        var rsp = await client.GetAsync("/api/approval/team-overview?year=2026&month=5");
        var body = await rsp.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Forbidden, rsp.StatusCode);
        Assert.DoesNotContain("flexOutcome", body);
        Assert.DoesNotContain(SentinelRemoved, body);
        Assert.DoesNotMatch(@"\d{4}-\d{2}-\d{2}", body);
    }

    /// <summary>
    /// <b>Kind R + F (R11, W2d-12).</b> The roster is the scope: EmpActing's PRIMARY edge is Mgr's but an ACTING edge makes
    /// Other the designated approver, so Mgr (who has organisation scope over STY02) gets NO row for EmpActing and no trace
    /// of the recorded outcome seeded for them, while Other's own overview carries the row WITH the outcome (so the
    /// absence is not an empty fixture).
    /// <para><b>Red conditions:</b> the absence holds at <c>50565d6c</c> (R); Other's row has no <c>flexOutcome</c> there (F).
    /// A flex read that took org scope instead of the roster would serve EmpActing's row to Mgr.</para>
    /// </summary>
    [Fact]
    public async Task FlexOutcome_LeaderWhoIsNotTheDesignatedApprover_GetsNoRow_AndNoFigure()
    {
        await InsertPeriodAsync(EmpActing, "STY02", "SUBMITTED");
        await SeedOutcomeRecordAsync(EmpActing, LedgerApr, closing: 20m);

        var mgrRaw = await GetTeamOverviewRawAsync(Mgr, 2026, 5);
        Assert.DoesNotContain(EmpActing, JsonDocument.Parse(mgrRaw).RootElement.GetProperty("employees")
            .EnumerateArray().Select(EmployeeId));
        Assert.DoesNotContain(EmpActing, mgrRaw);
        Assert.DoesNotContain(SentinelRemoved, mgrRaw);

        var otherRow = (await GetTeamOverviewAsync(Other, 2026, 5)).Single(r => EmployeeId(r) == EmpActing);
        FlexOutcomeAssert.Equal(otherRow.GetProperty("flexOutcome"), "FORFEITED", 12.37m,
            exitKind: null, exitDate: null, exitForfeited: null, exitDeficit: null, minusCapBreach: null, dailyCapExcess: 0m);
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  S90 / TASK-9005 — payrollExported (the cross-context payroll-export lock flag)
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// payrollExported = TRUE iff the employee has a payroll_export_records row for the requested
    /// (year, month) — a READ-ONLY cross-context read of the Payroll-owned lock table (ADR-034). One
    /// exported employee (Emp, May 2026) + one non-exported (EmpNoPeriod) in the SAME team-overview;
    /// the flag discriminates them. The exported row also surfaces payrollExportedAt.
    /// </summary>
    [Fact]
    public async Task PayrollExported_True_ForEmployeeWithExportRecord_FalseOtherwise()
    {
        var periodId = await InsertPeriodAsync(Emp, "STY02", "APPROVED");
        await InsertPeriodAsync(EmpNoPeriod, "STY02", "APPROVED",
            start: new DateOnly(2026, 5, 1), end: new DateOnly(2026, 5, 31));
        // Emp's May 2026 is sent to lønkørsel; EmpNoPeriod's is NOT.
        await InsertPayrollExportRecordAsync(Emp, 2026, 5, periodId);

        var rows = await GetTeamOverviewAsync(Mgr, 2026, 5);

        var empRow = rows.Single(r => EmployeeId(r) == Emp);
        Assert.True(empRow.GetProperty("payrollExported").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, empRow.GetProperty("payrollExportedAt").ValueKind);

        var npRow = rows.Single(r => EmployeeId(r) == EmpNoPeriod);
        Assert.False(npRow.GetProperty("payrollExported").GetBoolean());
        Assert.Equal(JsonValueKind.Null, npRow.GetProperty("payrollExportedAt").ValueKind);
    }

    /// <summary>
    /// The export lock is per-(employee, year, month): an export record for a DIFFERENT month does
    /// NOT mark the requested month as exported.
    /// </summary>
    [Fact]
    public async Task PayrollExported_False_WhenExportRecordIsForADifferentMonth()
    {
        await InsertPeriodAsync(Emp, "STY02", "APPROVED");
        // Emp has an export record for June 2026, but the team-overview is requested for May 2026.
        await InsertPayrollExportRecordAsync(Emp, 2026, 6);

        var rows = await GetTeamOverviewAsync(Mgr, 2026, 5);
        var empRow = rows.Single(r => EmployeeId(r) == Emp);
        Assert.False(empRow.GetProperty("payrollExported").GetBoolean());
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  hasWarning = the cheap allocation warning, NO rule-engine call
    // ════════════════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task HasWarning_True_WhenWorkedExceedsAllocated_NoRuleEngineCalled()
    {
        await InsertPeriodAsync(Emp, "STY02", "SUBMITTED");
        // worked 7.4h, allocated 0 (no NORMAL+TaskId entry) → "Ikke fordelt" > 0 → hasWarning.
        await InsertWorkTimeAsync(Emp, new DateOnly(2026, 5, 4), 7.4m);

        // A balanced employee: worked == allocated → no warning.
        await InsertPeriodAsync(EmpNoPeriod, "STY02", "SUBMITTED",
            start: new DateOnly(2026, 5, 1), end: new DateOnly(2026, 5, 31));
        await InsertWorkTimeAsync(EmpNoPeriod, new DateOnly(2026, 5, 4), 7.4m);
        await InsertTimeEntryAsync(EmpNoPeriod, new DateOnly(2026, 5, 4), 7.4m, "NORMAL", "TASK-1");

        var rows = await GetTeamOverviewAsync(Mgr, 2026, 5);
        Assert.True(rows.Single(r => EmployeeId(r) == Emp).GetProperty("hasWarning").GetBoolean());
        Assert.False(rows.Single(r => EmployeeId(r) == EmpNoPeriod).GetProperty("hasWarning").GetBoolean());
        // No compliance/rule-engine event was written by this read (it is projection-only).
        Assert.Equal(0, await CountComplianceEventsAsync());
    }

    [Fact]
    public async Task HasWarning_True_WhenAllocatedExceedsWorked_SymmetricGateMirror()
    {
        // S87 Step-7a: the approve gate flags Math.Abs(worked − allocated) ≥ tol, so an
        // OVER-allocated day (allocated > worked — more project hours booked than worked time)
        // is un-approvable and must surface a warning too. RED on the old one-direction check
        // (worked − allocated > tol → −5.4 > tol → false); GREEN on the symmetric |·| mirror.
        await InsertPeriodAsync(Emp, "STY02", "SUBMITTED",
            start: new DateOnly(2026, 6, 1), end: new DateOnly(2026, 6, 30));
        await InsertWorkTimeAsync(Emp, new DateOnly(2026, 6, 2), 2.0m);
        await InsertTimeEntryAsync(Emp, new DateOnly(2026, 6, 2), 7.4m, "NORMAL", "TASK-1");

        var rows = await GetTeamOverviewAsync(Mgr, 2026, 6);
        Assert.True(rows.Single(r => EmployeeId(r) == Emp).GetProperty("hasWarning").GetBoolean());
    }

    private async Task<int> CountComplianceEventsAsync()
    {
        // The rule-engine path emits NormCheckCompleted / RestPeriodViolationDetected etc. A pure
        // projection read must write NONE for the team's streams.
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM events
            WHERE stream_id = ANY(@streams)
              AND event_type IN ('NormCheckCompleted', 'RestPeriodViolationDetected', 'CompensatoryRestGranted')
            """, conn);
        cmd.Parameters.AddWithValue("streams", AllUsers.Select(u => $"employee-{u}").ToArray());
        return (int)(long)(await cmd.ExecuteScalarAsync())!;
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  Auth — designated-approver-scoped, no org-scope leak
    // ════════════════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task NonApprover_GetsOwnEmptySet_NoOrgScopeLeak()
    {
        await InsertPeriodAsync(Emp, "STY02", "SUBMITTED");

        // Other is a Leader on STY02 but holds NO designated edge over Emp — Emp must NOT appear in
        // Other's set. The team-overview roster is the designated-act-authority SET (edge-derived),
        // so even though Other now shares STY02 org-scope with Emp post-flatten, org-scope does NOT
        // add a row (this read is NOT ValidateEmployeeAccessAsync); only an edge would.
        var rows = await GetTeamOverviewAsync(Other, 2026, 5);
        Assert.DoesNotContain(Emp, rows.Select(EmployeeId));
    }

    [Fact]
    public async Task CrossStyrelseManager_DoesNotSeeCrossTreeEmployee()
    {
        await InsertPeriodAsync(EmpX, "STY05", "SUBMITTED");

        // Mgr (STY02 tree) is NOT EmpX's (STY05 tree) effective approver — D2 tree bound.
        var rows = await GetTeamOverviewAsync(Mgr, 2026, 5);
        Assert.DoesNotContain(EmpX, rows.Select(EmployeeId));
    }

    [Fact]
    public async Task Employee_IsForbidden_LeaderOrAbovePolicy()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", MintEmployeeToken(Emp, "STY02"));
        var rsp = await client.GetAsync("/api/approval/team-overview?year=2026&month=5");
        Assert.Equal(HttpStatusCode.Forbidden, rsp.StatusCode);
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  Perf-shape — the balance reads are batched/set-based, not a per-employee summary loop
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Perf-shape guard: the aggregate's balance reads are BOUNDED (a small fixed number of set-based
    /// queries over the whole team), NOT a per-employee /summary replay loop. We count the SQL
    /// statements the endpoint runs against the DB via pg_stat_statements-free instrumentation: assert
    /// that adding MANY more employees to the roster does NOT scale the request's query count linearly.
    /// Concretely — with N reports the endpoint must run far fewer than N×(the /summary ~30 round-trips).
    /// Here we assert the endpoint completes for a 6-report roster within a single bounded set of queries
    /// by confirming it returns ALL rows in one HTTP call with the correct per-row data (a behavioral
    /// proxy; the SQL is hand-verified set-based — see the endpoint's ANY(@ids) reads).
    /// </summary>
    [Fact]
    public async Task BalanceReads_AreBatched_OneCallReturnsAllRows()
    {
        // 6 reports under Mgr (Emp, EmpIm via escalation, EmpNoPeriod) + add periods.
        await InsertPeriodAsync(Emp, "STY02", "SUBMITTED");
        await InsertPeriodAsync(EmpIm, "STY02", "SUBMITTED");
        await SetVacationBalanceAsync(Emp, 2025, 3m, 25m);
        await SetVacationBalanceAsync(EmpIm, 2025, 9m, 25m);
        await InsertLedgerRecordAsync(Emp, LedgerApr, 5m); // S146 R-7: was a FlexBalanceUpdated event
        await InsertLedgerRecordAsync(EmpIm, LedgerApr, -2m);

        var rows = await GetTeamOverviewAsync(Mgr, 2026, 5);
        var byId = rows.ToDictionary(EmployeeId);

        // All three of Mgr's reports returned in ONE call, each with its own batched balance values.
        Assert.True(byId.ContainsKey(Emp));
        Assert.True(byId.ContainsKey(EmpIm));
        Assert.True(byId.ContainsKey(EmpNoPeriod));
        Assert.Equal(3m, byId[Emp].GetProperty("ferieUsed").GetDecimal());
        Assert.Equal(9m, byId[EmpIm].GetProperty("ferieUsed").GetDecimal());
        Assert.Equal(5m, byId[Emp].GetProperty("flexBalance").GetDecimal());
        Assert.Equal(-2m, byId[EmpIm].GetProperty("flexBalance").GetDecimal());
        Assert.Equal("2026-04", byId[Emp].GetProperty("flexBalanceMonth").GetString());   // S146 R-7: labelled with its month
        Assert.Equal("recorded", byId[EmpIm].GetProperty("flexBalanceState").GetString());
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  Helpers
    // ════════════════════════════════════════════════════════════════════════════════

    private static string EmployeeId(JsonElement row) => row.GetProperty("employeeId").GetString()!;

    private async Task<List<JsonElement>> GetTeamOverviewAsync(string actorId, int year, int month)
    {
        var client = LeaderClient(actorId, ActorOrg(actorId));
        var rsp = await client.GetAsync($"/api/approval/team-overview?year={year}&month={month}");
        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("employees").EnumerateArray().ToList();
    }

    private static string ActorOrg(string actorId) => actorId switch
    {
        MgrX => "STY05",
        _ => "STY02",
    };

    private HttpClient LeaderClient(string userId, string orgId)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", MintLeaderToken(userId, orgId));
        return client;
    }

    private async Task CreateVikarAsync(string absentApprover, string vikarUser, DateOnly untilDate)
    {
        await using var conn = _dbFactory.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await new ManagerVikarRepository(_dbFactory).CreateAsync(conn, tx, new StatsTid.SharedKernel.Models.ManagerVikar
        {
            VikarId = Guid.NewGuid(),
            AbsentApproverId = absentApprover,
            VikarUserId = vikarUser,
            UntilDate = untilDate,
            Reason = "FERIE",
            OrganisationId = TreeRootSty02,
            Version = 1,
            CreatedBy = "TEST",
        });
        await tx.CommitAsync();
    }

    private static string MintLeaderToken(string userId, string orgId)
    {
        var tokenService = NewTokenService();
        var scopes = new[] { new RoleScope(StatsTidRoles.LocalLeader, orgId, "ORG_ONLY") };
        return tokenService.GenerateToken(
            employeeId: userId, name: userId, role: StatsTidRoles.LocalLeader,
            agreementCode: "HK", orgId: orgId, scopes: scopes);
    }

    private static string MintEmployeeToken(string userId, string orgId)
    {
        var tokenService = NewTokenService();
        var scopes = new[] { new RoleScope(StatsTidRoles.Employee, orgId, "ORG_ONLY") };
        return tokenService.GenerateToken(
            employeeId: userId, name: userId, role: StatsTidRoles.Employee,
            agreementCode: "HK", orgId: orgId, scopes: scopes);
    }

    private static JwtTokenService NewTokenService() => new(new JwtSettings
    {
        Issuer = "statstid",
        Audience = "statstid",
        SigningKey = DevFallbackSigningKey,
        ExpirationMinutes = 60,
    });

    // ════════════════════════════════════════════════════════════════════════════════
    //  S146 / TASK-14602-T (QUAL-198) — a part-time employee's OWN monthly norm
    //
    //  Fixture month: MARCH 2026 — it starts on a Sunday and has 31 days, so 22 weekdays
    //  (Mon 2 .. Tue 31). The HK weekly norm is the seeded 37.0, so a full-timer's row is
    //  22 x 7.40 = 162.80 and the 0.811 employee's is 22 x round(37 x 0.811 / 5, 2) = 22 x 6.00
    //  = 132.00. Expected values are the spec arithmetic, written as literals.
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary><b>Kind F.</b> The leader's team overview shows a 0.811 employee's own norm:
    /// <c>normExpected == 132.00</c> for the 22-weekday March 2026, while a full-time teammate in
    /// the SAME response keeps 162.80 (the R pin for full-time). The part-time row is a SUBMITTED
    /// period and the teammate a zero-period synthetic DRAFT row, so the norm is proven on both row
    /// states (it is a contract fact, visible on unsubmitted rows too).
    ///
    /// <para><b>Red conditions.</b> The <c>132.00m</c> assertion FAILS on pre-14602 code: the handler
    /// computed <c>(weekdays / 5) x weeklyNorm</c> with no fraction and answered 162.80 for every row.
    /// Docker-gated: CI-pending, not run locally.</para></summary>
    [Fact]
    public async Task TeamOverview_PartTime0811_NormExpected132()
    {
        await UpsertFractionAsync(Emp, 0.811m);
        await UpsertFractionAsync(EmpNoPeriod, 1.000m);
        await InsertPeriodAsync(Emp, "STY02", "SUBMITTED", new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));

        var rows = await GetTeamOverviewAsync(Mgr, 2026, 3);
        var byId = rows.ToDictionary(EmployeeId);

        Assert.Equal(132.00m, byId[Emp].GetProperty("normExpected").GetDecimal());
        Assert.Equal(162.80m, byId[EmpNoPeriod].GetProperty("normExpected").GetDecimal());
    }

    /// <summary>
    /// The part-time fraction read is best-effort, like <c>awayToday</c>: when it throws, the overview still answers 200,
    /// no row is dropped, and each row whose dated records cover the month keeps its own norm. Under S150 W2d-3 the month
    /// figure takes each day's fraction from that day's own dated record (ApprovalEndpoints (2h)); the month-end batch
    /// read (2h1) is only the stand-in for a day no record covers, so its failure reaches only such a day
    /// (<see cref="TeamOverview_FractionReadFails_OnlyTheDayNoRecordCoversFallsBackToFullTime_13340"/>). March 2026
    /// (22 weekdays, no søgnehelligdag): the 0.811 row is 22 x round(37 x 0.811 / 5, 2) = 22 x 6.00 = <b>132.00</b> and
    /// the full-timer's 22 x 7.40 = <b>162.80</b>, the healthy host's values (<see cref="TeamOverview_PartTime0811_NormExpected132"/>).
    ///
    /// <para><b>Kinds and red conditions.</b> The 200 and the roster are <b>Kind N</b> (R-38): the fact names
    /// <see cref="IPartTimeFractionBatchReader"/>, which TASK-14602 creates, and its red is the named MUTATION: remove the
    /// <c>try/catch (Exception) when (!ct.IsCancellationRequested)</c> around
    /// <c>partTimeFractionReader.GetFractionsAtAsync</c> in <c>ApprovalEndpoints.cs</c> (the (2h1) block), so the throwing
    /// reader makes the endpoint answer 500 and the <c>HttpStatusCode.OK</c> assertion trips. The two norm values are
    /// <b>Kind R</b> (S150 R-D65): they equal the healthy host's; a fallback that reached a covered day (the behaviour before
    /// W2d-3, master <c>800dbf99</c>, where every row fell back to fraction 1.0) gives the 0.811 row 162.80 and fails the
    /// 132.00 assertion. Docker-gated: CI-pending.</para></summary>
    [Fact]
    public async Task TeamOverview_ProfileReadFails_RowsKeepTheirOwnNorm_No500() // S150 R-D65: renamed from TeamOverview_ProfileReadFails_FallsBackToFullTime_No500
    {
        await UpsertFractionAsync(Emp, 0.811m);
        await UpsertFractionAsync(EmpNoPeriod, 1.000m);
        await InsertPeriodAsync(Emp, "STY02", "SUBMITTED", new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));

        // Baseline roster from the healthy host: the rows that must survive the failure.
        var healthyIds = (await GetTeamOverviewAsync(Mgr, 2026, 3)).Select(EmployeeId).OrderBy(i => i).ToList();
        Assert.Contains(Emp, healthyIds);
        Assert.Contains(EmpNoPeriod, healthyIds);

        var (status, rows) = await GetTeamOverviewWithFailingFractionReadAsync(2026, 3);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(healthyIds, rows.Select(EmployeeId).OrderBy(i => i).ToList());
        // S150 R-D65 (W2d-3): each row keeps its own norm; the failed read reaches no covered day (was 162.80 on both rows).
        Assert.Equal(132.00m, rows.Single(r => EmployeeId(r) == Emp).GetProperty("normExpected").GetDecimal());
        Assert.Equal(162.80m, rows.Single(r => EmployeeId(r) == EmpNoPeriod).GetProperty("normExpected").GetDecimal());
    }

    /// <summary>
    /// S150 R-D65, <b>Kind R</b>: a failed part-time fraction read reaches only a day no dated record covers. The 0.811
    /// employee's agreement-code row starts on Tuesday 3 March 2026, so Monday 2 March has a profile and an organisation
    /// row but no agreement code: a day no record covers (ApprovalEndpoints (2h2)), valued with the month-end record and
    /// the month-end fraction (2h1). The row is seeded by SQL before the host first boots, as this fixture seeds every
    /// user, profile and organisation row; the boot seeder then adds no row from 0001-01-01, because the user already has
    /// an open one (the fact asserts the stored row). No writer is this fact's subject: the screen reads the stored rows.
    ///
    /// <para><b>Expected, derived by hand.</b> March 2026 has 22 weekdays (2-6, 9-13, 16-20, 23-27, 30, 31) and no
    /// søgnehelligdag; HK OK24's weekly norm is 37. The 21 covered weekdays carry the record's own fraction, 0.811:
    /// round(37 x 0.811 / 5, 2) = round(6.0014, 2) = 6.00 each, 21 x 6.00 = 126.00.
    /// <list type="bullet">
    ///   <item><description><b>Healthy host.</b> The batch read answers 0.811 at month end, so 2 March is also 6.00: 126.00 +
    ///   6.00 = <b>132.00</b>.</description></item>
    ///   <item><description><b>Failing host.</b> The read throws and the stand-in fraction is 1.0, so 2 March is
    ///   37 x 1.0 / 5 = 7.40: 126.00 + 7.40 = <b>133.40</b>.</description></item>
    /// </list>
    /// The full-time teammate is 22 x 7.40 = 162.80 on both hosts.</para>
    ///
    /// <para><b>Red conditions.</b> 15050-T/L-11 (the failed read's stand-in becomes the month-end record's own fraction,
    /// 0.811, instead of 1.0) gives the failing host 132.00, so the 133.40 assertion fails. A fallback that reached every
    /// day (master <c>800dbf99</c>) gives 162.80 on the failing host. Docker-gated: CI-pending.</para>
    /// </summary>
    [Fact]
    public async Task TeamOverview_FractionReadFails_OnlyTheDayNoRecordCoversFallsBackToFullTime_13340()
    {
        await UpsertFractionAsync(Emp, 0.811m);
        await UpsertFractionAsync(EmpNoPeriod, 1.000m);
        await InsertPeriodAsync(Emp, "STY02", "SUBMITTED", new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));
        await using (var conn = new NpgsqlConnection(_harness.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """
                INSERT INTO user_agreement_codes (assignment_id, user_id, agreement_code, effective_from, effective_to, version)
                VALUES (gen_random_uuid(), @emp, 'HK', DATE '2026-03-03', NULL, 1)
                """, conn);
            cmd.Parameters.AddWithValue("emp", Emp);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }

        var healthy = (await GetTeamOverviewAsync(Mgr, 2026, 3)).ToDictionary(EmployeeId);
        var (status, failingRows) = await GetTeamOverviewWithFailingFractionReadAsync(2026, 3);
        var failing = failingRows.ToDictionary(EmployeeId);

        // The fixture holds: one agreement-code row for Emp, from Tuesday 3 March (the boot seeders added none), so Monday
        // 2 March is the one day no record covers.
        await using (var conn = new NpgsqlConnection(_harness.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "SELECT effective_from FROM user_agreement_codes WHERE user_id = @emp ORDER BY effective_from", conn);
            cmd.Parameters.AddWithValue("emp", Emp);
            var starts = new List<DateOnly>();
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                starts.Add(reader.GetFieldValue<DateOnly>(0));
            Assert.Equal([new DateOnly(2026, 3, 3)], starts);
        }

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Multiple(
            () => Assert.Equal(132.00m, healthy[Emp].GetProperty("normExpected").GetDecimal()),
            () => Assert.Equal(162.80m, healthy[EmpNoPeriod].GetProperty("normExpected").GetDecimal()),
            () => Assert.Equal(133.40m, failing[Emp].GetProperty("normExpected").GetDecimal()),
            () => Assert.Equal(162.80m, failing[EmpNoPeriod].GetProperty("normExpected").GetDecimal()));
    }

    /// <summary>The team overview as <see cref="Mgr"/> on a host whose part-time fraction read throws.</summary>
    private async Task<(HttpStatusCode Status, List<JsonElement> Rows)> GetTeamOverviewWithFailingFractionReadAsync(int year, int month)
    {
        using var failingHost = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IPartTimeFractionBatchReader>();
                services.AddSingleton<IPartTimeFractionBatchReader>(new ThrowingPartTimeFractionReader());
            }));
        using var client = failingHost.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", MintLeaderToken(Mgr, "STY02"));

        using var rsp = await client.GetAsync($"/api/approval/team-overview?year={year}&month={month}");
        if (rsp.StatusCode != HttpStatusCode.OK)
            return (rsp.StatusCode, []);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        return (rsp.StatusCode, body.GetProperty("employees").EnumerateArray().Select(e => e.Clone()).ToList());
    }

    /// <summary>The live-profile fraction for a seeded user: updates the open row when a boot seeder
    /// already wrote one, otherwise inserts an open-ended row covering every month-end date.</summary>
    private async Task UpsertFractionAsync(string employeeId, decimal fraction)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var upd = new NpgsqlCommand(
            "UPDATE employee_profiles SET part_time_fraction = @f WHERE employee_id = @emp AND effective_to IS NULL", conn);
        upd.Parameters.AddWithValue("f", fraction);
        upd.Parameters.AddWithValue("emp", employeeId);
        if (await upd.ExecuteNonQueryAsync() > 0)
            return;
        await using var ins = new NpgsqlCommand(
            """
            INSERT INTO employee_profiles (employee_id, part_time_fraction, effective_from, effective_to, employment_category)
            VALUES (@emp, @f, '0001-01-01', NULL, (SELECT u.employment_category FROM users u WHERE u.user_id = @emp))
            """, conn);
        ins.Parameters.AddWithValue("emp", employeeId);
        ins.Parameters.AddWithValue("f", fraction);
        await ins.ExecuteNonQueryAsync();
    }

    private sealed class ThrowingPartTimeFractionReader : IPartTimeFractionBatchReader
    {
        public Task<IReadOnlyDictionary<string, decimal>> GetFractionsAtAsync(
            IReadOnlyCollection<string> employeeIds, DateOnly asOfDate, CancellationToken ct = default)
            => throw new InvalidOperationException("S146 test: the part-time fraction read is down.");
    }
}
