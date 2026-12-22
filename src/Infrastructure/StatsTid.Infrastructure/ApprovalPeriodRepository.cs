using Npgsql;
using NpgsqlTypes;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Infrastructure;

public sealed class ApprovalPeriodRepository
{
    private readonly DbConnectionFactory _connectionFactory;
    private readonly DesignatedApproverAuthorizer _designatedAuthorizer;
    private readonly ReportingLineRepository _reportingLineRepo;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Primary constructor (DI). The <paramref name="designatedAuthorizer"/> is the ONE
    /// canonical R5 predicate (S74 / ADR-027 D4) that the my-reports dashboard reads
    /// (<see cref="GetPendingForDesignatedReportsAsync"/> +
    /// <see cref="GetByMonthForDesignatedReportsAsync"/>) filter through, so the dashboard
    /// "see" set matches the action "act" authority exactly. It is OPTIONAL so existing
    /// tests that construct the repository with the factory alone keep compiling — when
    /// omitted, an authorizer is derived from the same factory.
    ///
    /// <para>
    /// The <paramref name="reportingLineRepo"/> is the vikar-aware resolver
    /// (<see cref="ReportingLineRepository.ResolveDesignatedApproverAsync"/>) the period-status
    /// projection (<see cref="GetPeriodStatusProjectionForTreeAsync"/>) uses to resolve the EDGE
    /// candidate of the per-authorized-approver pending tally (S106 / TASK-10604 expanded that tally
    /// to ALSO enumerate the ADR-038 D4 unit-leader path) — the SAME resolution the dashboard
    /// predicate uses, so each tile count is consistent with that manager's my-reports semantics.
    /// Also OPTIONAL/derived from the same factory for test-construction compatibility.
    /// </para>
    ///
    /// <para>
    /// S139 / TASK-13907 — <paramref name="timeProvider"/> is the server-"today" seam, appended
    /// LAST and OPTIONAL so PRODUCTION BEHAVIOUR IS UNCHANGED (it defaults to
    /// <see cref="TimeProvider.System"/>) and every existing direct test construction keeps
    /// compiling. DI fills it from the <c>TimeProvider</c> singleton registered in
    /// <c>Program.cs</c>; a date-sensitive test host may register a FIXED provider so the
    /// period-status projection's "already-ended period" cut-off (<c>period_end &lt; @today</c>)
    /// moves with the suite's clock instead of the database's.
    /// </para>
    ///
    /// <para>
    /// S142 / TASK-14203 — every business date this repository derives from that seam is the
    /// <b>Copenhagen</b> calendar day (<see cref="CopenhagenBusinessDate.Today(TimeProvider)"/>),
    /// not the UTC one. Note for tests: pinning UTC MIDNIGHT (the <c>DateOnly</c> fixed-provider
    /// constructor) makes the two calendars agree and therefore cannot discriminate the two
    /// derivations — pin an INSTANT near Danish midnight to exercise the difference.
    /// </para>
    /// </summary>
    public ApprovalPeriodRepository(
        DbConnectionFactory connectionFactory,
        DesignatedApproverAuthorizer? designatedAuthorizer = null,
        ReportingLineRepository? reportingLineRepo = null,
        TimeProvider? timeProvider = null)
    {
        _connectionFactory = connectionFactory;
        // S140 / TASK-14001 — resolve the clock FIRST, then hand it to the collaborators we DERIVE,
        // so a composition built from this constructor runs on ONE clock end to end (the derived
        // repository/authorizer now have their own optional seam). Production is unaffected: in the
        // Backend host all three collaborators come from DI and share the registered singleton, and
        // in the Payroll host, which registers TimeProvider.System as a singleton since S147
        // TASK-14703 (Payroll Program.cs:192), every branch is that same system clock.
        _timeProvider = timeProvider ?? TimeProvider.System;
        _reportingLineRepo = reportingLineRepo
            ?? new ReportingLineRepository(connectionFactory, timeProvider: _timeProvider);
        _designatedAuthorizer = designatedAuthorizer
            ?? new DesignatedApproverAuthorizer(connectionFactory, _reportingLineRepo, _timeProvider);
    }

    public async Task<ApprovalPeriod?> GetByIdAsync(Guid periodId, CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT * FROM approval_periods WHERE period_id = @periodId", conn);
        cmd.Parameters.AddWithValue("periodId", periodId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? ReadPeriod(reader) : null;
    }

    public async Task<IReadOnlyList<ApprovalPeriod>> GetByEmployeeAsync(string employeeId, CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT * FROM approval_periods WHERE employee_id = @employeeId ORDER BY period_start DESC", conn);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        return await ReadPeriodsAsync(cmd, ct);
    }

    /// <summary>
    /// Self-managed overload of
    /// <see cref="GetByEmployeeAndPeriodAsync(NpgsqlConnection, NpgsqlTransaction, string, DateOnly, DateOnly, CancellationToken)"/>:
    /// opens its own connection (no transaction). A caller that already holds a transaction —
    /// notably anything that must read AFTER acquiring <c>EmployeeConsumptionLock</c> — MUST use the
    /// in-transaction sibling, because this overload's private connection sits outside the caller's
    /// transaction and therefore outside the lock's protection.
    /// </summary>
    public async Task<ApprovalPeriod?> GetByEmployeeAndPeriodAsync(
        string employeeId, DateOnly periodStart, DateOnly periodEnd, CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT * FROM approval_periods WHERE employee_id = @employeeId AND period_start = @periodStart AND period_end = @periodEnd", conn);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.AddWithValue("periodStart", periodStart);
        cmd.Parameters.AddWithValue("periodEnd", periodEnd);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? ReadPeriod(reader) : null;
    }

    /// <summary>
    /// S127 / TASK-12702 — in-transaction sibling overload of
    /// <see cref="GetByEmployeeAndPeriodAsync(string, DateOnly, DateOnly, CancellationToken)"/>.
    /// Reuses the caller-supplied <paramref name="conn"/> + <paramref name="tx"/>; the caller commits
    /// or rolls back, this method does NOT.
    ///
    /// <para>
    /// <b>Why the natural key rather than a by-id read.</b> This is the AUTHORITATIVE in-lock read for
    /// the send command and for Skema's in-transaction re-read: both hold
    /// <c>EmployeeConsumptionLock</c> (<c>pg_advisory_xact_lock</c>, per-employee) and then need to
    /// know what row exists for (employee, month) — including the case where NO row existed at
    /// pre-transaction read time and a concurrent transaction has since committed one. A by-id read
    /// cannot express that question: the loser of a create race has no id to read by. Callers
    /// re-resolve by natural key inside the lock; no <c>GetByIdAsync</c> overload is provided.
    /// </para>
    ///
    /// <para>
    /// <b>Isolation prerequisite.</b> Seeing a concurrently-committed row requires the caller's
    /// transaction to be <c>ReadCommitted</c> — under <c>RepeatableRead</c> the snapshot is pinned
    /// before the advisory lock is granted and this read would still miss the winner's INSERT.
    /// </para>
    /// </summary>
    public async Task<ApprovalPeriod?> GetByEmployeeAndPeriodAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string employeeId, DateOnly periodStart, DateOnly periodEnd, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT * FROM approval_periods WHERE employee_id = @employeeId AND period_start = @periodStart AND period_end = @periodEnd",
            conn, tx);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.AddWithValue("periodStart", periodStart);
        cmd.Parameters.AddWithValue("periodEnd", periodEnd);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? ReadPeriod(reader) : null;
    }

    public async Task<IReadOnlyList<ApprovalPeriod>> GetPendingByOrgAsync(string orgId, CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT * FROM approval_periods WHERE org_id = @orgId AND status IN ('SUBMITTED', 'EMPLOYEE_APPROVED') ORDER BY period_start", conn);
        cmd.Parameters.AddWithValue("orgId", orgId);
        return await ReadPeriodsAsync(cmd, ct);
    }

    public async Task<IReadOnlyList<ApprovalPeriod>> GetPendingByOrgPathAsync(string orgPathPrefix, CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            SELECT ap.* FROM approval_periods ap
            JOIN organizations o ON ap.org_id = o.org_id
            WHERE o.materialized_path LIKE @pathPrefix ESCAPE '\' AND ap.status IN ('SUBMITTED', 'EMPLOYEE_APPROVED')
            ORDER BY ap.period_start
            """, conn);
        // S76: literal-prefix the (system-derived) path — a '%' or '_' in an org id/path cannot
        // widen the prefix into a wildcard (mirrors the S75 escape at :414/:572).
        cmd.Parameters.AddWithValue("pathPrefix", EscapeLike(orgPathPrefix) + "%");
        return await ReadPeriodsAsync(cmd, ct);
    }

    public async Task<IReadOnlyList<ApprovalPeriod>> GetByMonthAndOrgPathAsync(
        string orgPathPrefix, int year, int month, CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        var monthStart = new DateOnly(year, month, 1);
        var nextMonthStart = monthStart.AddMonths(1);
        await using var cmd = new NpgsqlCommand(
            """
            SELECT ap.* FROM approval_periods ap
            JOIN organizations o ON ap.org_id = o.org_id
            WHERE o.materialized_path LIKE @pathPrefix ESCAPE '\' AND ap.period_start < @nextMonthStart AND ap.period_end >= @monthStart
            ORDER BY ap.period_start
            """, conn);
        // S76: literal-prefix the (system-derived) path (mirrors the S75 escape at :414/:572).
        cmd.Parameters.AddWithValue("pathPrefix", EscapeLike(orgPathPrefix) + "%");
        cmd.Parameters.AddWithValue("monthStart", monthStart);
        cmd.Parameters.AddWithValue("nextMonthStart", nextMonthStart);
        return await ReadPeriodsAsync(cmd, ct);
    }

    public async Task<IReadOnlyList<ApprovalPeriod>> GetByMonthAndOrgAsync(
        string orgId, int year, int month, CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        var monthStart = new DateOnly(year, month, 1);
        var nextMonthStart = monthStart.AddMonths(1);
        await using var cmd = new NpgsqlCommand(
            "SELECT * FROM approval_periods WHERE org_id = @orgId AND period_start < @nextMonthStart AND period_end >= @monthStart ORDER BY period_start", conn);
        cmd.Parameters.AddWithValue("orgId", orgId);
        cmd.Parameters.AddWithValue("monthStart", monthStart);
        cmd.Parameters.AddWithValue("nextMonthStart", nextMonthStart);
        return await ReadPeriodsAsync(cmd, ct);
    }

    /// <summary>
    /// Returns approval periods (any status) for a given month for the actor's "my-reports"
    /// edge-authority view (S74 / ADR-027 D4, SPRINT-74 R6).
    ///
    /// <para>
    /// <b>Single-immediate semantics (REWRITTEN — see the before/after below).</b> An
    /// employee appears here IFF the actor is that employee's <em>single resolved effective
    /// approver</em> at <c>today</c> per the R3 precedence (admin-ACTING → vikar → PRIMARY →
    /// inactive escalation) — authoritatively decided by the shared R5 predicate
    /// (<see cref="DesignatedApproverAuthorizer.IsEffectiveDesignatedApproverAsync"/>). This
    /// makes the my-reports "see" set EXACTLY the action "act" authority (see == act at every
    /// level, including via a vikar stand-in), and removes the prior grand-manager over-grant.
    /// </para>
    ///
    /// <para>
    /// <b>Before:</b> a <c>WITH RECURSIVE managed_employees</c> that walked DOWN the report
    /// graph transitively (reports-of-reports through ACTIVE managers), intersected with the
    /// actor's RBAC <c>{orgScopeClause}</c>. A grand-manager whose grandchild had an active
    /// intermediate manager still SAW that grandchild (then 403'd on approve — the exact
    /// incoherence R7 prevents, one level up); and the org-scope intersection wrongly hid
    /// cross-afdeling edge reports the actor IS authorized for.
    /// <b>After:</b> a tree-root-bounded candidate superset (see
    /// <see cref="DesignatedCandidateEmployeesCte"/>) that descends from the actor AND from
    /// every absent approver the actor currently stands in for as a vikar, advancing into a
    /// sub-manager's reports ONLY when that sub-manager is INACTIVE (inactive-escalation
    /// only — never a grandchild whose own manager is active). The org-scope intersection is
    /// GONE — the edge grants cross-afdeling visibility within the tree. The candidate set is
    /// then filtered per-employee by the R5 predicate, which cannot drift from the action
    /// authority because it is the same code.
    /// </para>
    /// </summary>
    public async Task<List<ApprovalPeriod>> GetByMonthForDesignatedReportsAsync(
        string actorId, IReadOnlyList<RoleScope> actorScopes, int year, int month, CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);

        var monthStart = new DateOnly(year, month, 1);
        var nextMonthStart = monthStart.AddMonths(1);
        // S140 / TASK-14001 — ONE date for this read, off the injected TimeProvider seam (PAT-028 /
        // PAT-008). It is bound as @today into the candidate CTE AND passed to the R5 filter below,
        // so the candidate superset and the authority filter describe the same day by construction.
        // S142 / TASK-14203 — that day is the COPENHAGEN calendar day, the same derivation the
        // calling handlers use, so an admitted request and the rows answering it cannot describe
        // two different calendars between Danish and UTC midnight.
        var today = CopenhagenBusinessDate.Today(_timeProvider);

        var sql = $"""
            {DesignatedCandidateEmployeesCte}
            SELECT DISTINCT ap.* FROM approval_periods ap
            JOIN candidate_employees ce ON ce.employee_id = ap.employee_id
            WHERE ap.period_start < @nextMonthStart AND ap.period_end >= @monthStart
            ORDER BY ap.period_start
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("actorId", actorId);
        cmd.Parameters.AddWithValue("today", today);
        cmd.Parameters.AddWithValue("monthStart", monthStart);
        cmd.Parameters.AddWithValue("nextMonthStart", nextMonthStart);

        var candidates = new List<ApprovalPeriod>();
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
                candidates.Add(ReadPeriod(reader));
        }

        return await FilterByEffectiveApproverAsync(actorId, today, candidates, ct);
    }

    /// <summary>
    /// Returns PENDING (SUBMITTED / EMPLOYEE_APPROVED) approval periods for the actor's
    /// "my-reports" edge-authority view (S74 / ADR-027 D4, SPRINT-74 R6) — same
    /// single-immediate-effective-approver semantics as
    /// <see cref="GetByMonthForDesignatedReportsAsync"/>, restricted to the pending statuses.
    ///
    /// <para>
    /// <b>Before:</b> a transitive <c>WITH RECURSIVE managed_employees</c> (reports-of-reports
    /// through ACTIVE managers) intersected with the actor's RBAC <c>{orgScopeClause}</c> —
    /// over-granted a grand-manager (saw a grandchild with an active intermediate manager,
    /// then 403'd on approve) and under-served the actor's own cross-afdeling edge reports.
    /// <b>After:</b> the tree-root-bounded candidate superset (descend from the actor + every
    /// absent approver the actor currently stands in for as a vikar, advancing only through
    /// INACTIVE sub-managers — inactive-escalation only), filtered per-employee by the shared
    /// R5 predicate so the "see" set equals the action "act" authority and cannot drift.
    /// </para>
    /// </summary>
    public async Task<List<ApprovalPeriod>> GetPendingForDesignatedReportsAsync(
        string actorId, IReadOnlyList<RoleScope> actorScopes, CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);

        // S142 / TASK-14203 — the COPENHAGEN calendar day; same CTE, same rule as the month read above.
        var today = CopenhagenBusinessDate.Today(_timeProvider);

        var sql = $"""
            {DesignatedCandidateEmployeesCte}
            SELECT DISTINCT ap.* FROM approval_periods ap
            JOIN candidate_employees ce ON ce.employee_id = ap.employee_id
            WHERE ap.status IN ('SUBMITTED', 'EMPLOYEE_APPROVED')
            ORDER BY ap.period_start
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("actorId", actorId);
        cmd.Parameters.AddWithValue("today", today);

        var candidates = new List<ApprovalPeriod>();
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
                candidates.Add(ReadPeriod(reader));
        }

        return await FilterByEffectiveApproverAsync(actorId, today, candidates, ct);
    }

    /// <summary>
    /// Shared candidate-employee CTE for the two my-reports edge-authority reads (R6). Produces
    /// a tree-root-bounded SUPERSET of the employees for whom the actor MIGHT be the single
    /// effective approver at <c>@today</c>; the authoritative single-winner decision is made
    /// afterwards by the shared R5 predicate
    /// (<see cref="FilterByEffectiveApproverAsync"/>), so this set may over-include but never
    /// under-include.
    ///
    /// <para>
    /// Seeds: (1) the actor; (2) every <c>absent_approver_id</c> for whom the actor holds an
    /// ACTIVE <c>manager_vikar</c> covering <c>@today</c> — the actor stands in for that
    /// absent manager, so that manager's report set is the actor's too. From each seed S the
    /// recursion collects S's direct reports (PRIMARY or ACTING edge with <c>manager_id = S</c>),
    /// and continues DOWN into a report X's own reports ONLY when X is not an ACTING user —
    /// deactivated, or (S147 / TASK-14712, T5c) past their last day of employment at <c>@today</c>
    /// (inactive-escalation only — never a grandchild whose intermediate manager is acting).
    /// The walk stays within the reporting graph (intra-tree by the assign-time same-tree
    /// invariant), so it is tree-root bounded; <c>depth &lt; 10</c> mirrors the resolver's bound
    /// and stops any pre-existing cycle.
    /// </para>
    ///
    /// <para>
    /// <b>S105 / ADR-038 D4 — the SECONDARY unit-leader seed (see == act, stage a).</b> A unit member
    /// whose primary reporting edge does NOT descend from the actor never enters the reporting walk
    /// above, so a secondary unit-leader would ACT on them (D4 path-2/3) without SEEING them. The
    /// <c>unit_led_members</c> CTE adds the candidate superset for that path: the DIRECT members of units
    /// the actor leads (<c>unit_leaders.user_id = @actorId</c> on <c>E.unit_id</c>), plus the direct
    /// members of units led by a manager the actor is an active vikar for. STRICTLY <c>E.unit_id</c>-bounded
    /// (a single-table <c>unit_leaders</c> join — NO ancestor walk over <c>units.parent_unit_id</c>; the
    /// LOCKED D5 boundary). A SUPERSET only — the shared "edge OR unit-leader" predicate
    /// (<see cref="DesignatedApproverAuthorizer.IsEffectiveApproverOrUnitLeaderAsync"/>) applies the FULL
    /// floors (active actor + LeaderOrAbove + same-Organisation + active-vikar) in stage b, so a
    /// bare/expired/Employee-role row never becomes see-without-act.
    /// </para>
    /// </summary>
    private const string DesignatedCandidateEmployeesCte = """
        WITH RECURSIVE seeds AS (
            -- The actor manages their own direct reports + their inactive-escalation subtree.
            SELECT @actorId AS seed_id
            UNION
            -- The actor stands in (vikar) for these absent approvers, covering @today.
            SELECT mv.absent_approver_id
            FROM manager_vikar mv
            WHERE mv.vikar_user_id = @actorId
              AND mv.effective_to IS NULL
              AND mv.until_date >= @today
        ),
        candidate_walk AS (
            -- Level 0: direct reports of each seed (PRIMARY or ACTING manager edge = seed).
            SELECT rl.employee_id, 0 AS depth
            FROM reporting_lines rl
            JOIN seeds s ON s.seed_id = rl.manager_id
            WHERE rl.effective_to IS NULL
              AND rl.relationship IN ('PRIMARY', 'ACTING')
            UNION
            -- Descend into report X's reports ONLY when X is NOT an ACTING user
            -- (the inactive-manager escalation walk — X's reports escalate up past X).
            -- S147 / TASK-14712 (QUAL-230 T5c; NR-10): "not acting" = deactivated OR past their last
            -- day of employment at @today. This is the SQL form of DepartedSubject.IsDeparted
            -- (`!isActive || (end is d && d < today)`; a NULL end date compares NULL, i.e. not
            -- departed), the same rule the resolver's IsActingUserAsync applies, so a manager who has
            -- left is walked past from D+1 here exactly as the resolver escalates past them: the
            -- escalated manager SEES the month they may ACT on (see == act), during the 5-day grace too.
            SELECT rl2.employee_id, cw.depth + 1
            FROM reporting_lines rl2
            JOIN candidate_walk cw ON rl2.manager_id = cw.employee_id
            JOIN users ux ON ux.user_id = cw.employee_id
            WHERE rl2.effective_to IS NULL
              AND rl2.relationship = 'PRIMARY'
              AND (ux.is_active = FALSE OR ux.employment_end_date < @today)
              AND cw.depth < 10
        ),
        unit_led_members AS (
            -- S105 / ADR-038 D4 path-2: the DIRECT members of units the actor leads (single-table
            -- unit_leaders join on E.unit_id — NEVER an ancestor walk; the LOCKED D5 boundary).
            SELECT e.user_id AS employee_id
            FROM users e
            JOIN unit_leaders ul ON ul.unit_id = e.unit_id AND ul.user_id = @actorId
            WHERE e.unit_id IS NOT NULL
              AND e.is_active = TRUE
              AND e.user_id <> @actorId   -- segregation of duties: a leader never sees/acts on their OWN period via the unit-leader edge (S105 Step-7a BLOCKER)
            UNION
            -- S105 / ADR-038 D4 path-3: the direct members of units led by a manager the actor is an
            -- active vikar (manager_vikar) for, covering @today (the same single-table E.unit_id bound).
            SELECT e.user_id AS employee_id
            FROM users e
            JOIN unit_leaders ul ON ul.unit_id = e.unit_id
            JOIN manager_vikar mv ON mv.absent_approver_id = ul.user_id
              AND mv.vikar_user_id = @actorId
              AND mv.effective_to IS NULL
              AND mv.until_date >= @today
            WHERE e.unit_id IS NOT NULL
              AND e.is_active = TRUE
              AND e.user_id <> @actorId   -- segregation of duties (S105 Step-7a BLOCKER): no self-period via the vikar-of-unit-leader edge
              -- S125 / RES-003 (owner ruling 2026-07-30): a stand-in inherits the approvals the
              -- absent leader OWES, never the approval that leader RECEIVES. Going on holiday does
              -- not change who approves YOU — your own approver is unaffected by your absence — so a
              -- vikar covering leader L grants authority over L's unit MEMBERS but not over L.
              AND mv.absent_approver_id <> e.user_id
        ),
        candidate_employees AS (
            SELECT employee_id FROM candidate_walk
            UNION
            SELECT employee_id FROM unit_led_members
        )
        """;

    /// <summary>
    /// Filters <paramref name="candidates"/> to the periods whose employee resolves to
    /// <paramref name="actorId"/> as the single effective approver at <paramref name="asOf"/>,
    /// via the shared R5 predicate. The predicate is the SAME code the action endpoints
    /// authorize through (no second encoding → no see/act drift). Distinct employees are
    /// resolved once each.
    /// </summary>
    private async Task<List<ApprovalPeriod>> FilterByEffectiveApproverAsync(
        string actorId, DateOnly asOf, List<ApprovalPeriod> candidates, CancellationToken ct)
    {
        if (candidates.Count == 0)
            return candidates;

        var decisionByEmployee = new Dictionary<string, bool>(StringComparer.Ordinal);
        var result = new List<ApprovalPeriod>(candidates.Count);
        foreach (var period in candidates)
        {
            if (!decisionByEmployee.TryGetValue(period.EmployeeId, out var isApprover))
            {
                // S105 / ADR-038 D4 — the CENTRALIZED "edge OR unit-leader" predicate (stage b). The
                // candidate CTE (stage a) now over-includes the actor's unit-led members, so this filter
                // MUST authorize through the SAME edge-OR-unit-leader code the action endpoints use, else
                // a unit-led member would be filtered OUT (the two-stage half-wire). Full floors apply.
                isApprover = await _designatedAuthorizer.IsEffectiveApproverOrUnitLeaderAsync(
                    actorId, period.EmployeeId, asOf: asOf, ct: ct);
                decisionByEmployee[period.EmployeeId] = isApprover;
            }
            if (isApprover)
                result.Add(period);
        }
        return result;
    }

    // ──────────────────────────────────────────────────────────────────────
    //  S87-8701 — the team-overview roster read (read-only)
    // ──────────────────────────────────────────────────────────────────────

    /// <summary>
    /// S87-8701 — the roster backing the leader Teamoversigt aggregate
    /// (<c>GET /api/approval/team-overview</c>). One row per employee in the actor's
    /// <b>designated-act-authority set</b> (ADR-027 D13 "see == act"), for the requested
    /// (<paramref name="year"/>, <paramref name="month"/>), <b>extended to emit zero-period
    /// reports</b>: an employee the leader may act on who has NO <c>approval_periods</c> row this
    /// month still appears, with a null period (a DRAFT row, no actions).
    ///
    /// <para>
    /// <b>Roster derivation (the correctness crux — NOT <c>/reports</c>, NOT period-first):</b>
    /// <list type="number">
    /// <item><description>the shared <see cref="DesignatedCandidateEmployeesCte"/> yields the
    /// tree-root-bounded candidate SUPERSET INDEPENDENTLY of periods (descend from the actor + every
    /// approver they vikar for, advance through INACTIVE sub-managers, same-tree);</description></item>
    /// <item><description>each candidate is filtered through the canonical R5 predicate
    /// (<see cref="DesignatedApproverAuthorizer.IsEffectiveDesignatedApproverAsync"/>) at
    /// <c>today</c> — keeps EXACTLY the employees the leader can act on, the SAME code the action
    /// endpoints authorize through (no see/act drift);</description></item>
    /// <item><description>each surviving employee is LEFT JOINed (in-memory) to their (year,month)
    /// <c>approval_periods</c> row — an employee with no period emits a row with a null period.</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// Distinct from <see cref="GetByMonthForDesignatedReportsAsync"/> (period-FIRST: it joins
    /// <c>approval_periods</c> to the candidate CTE, so it can never surface a zero-period employee).
    /// This method enumerates the candidate EMPLOYEES (not their periods) and the LEFT JOIN to the
    /// month period is what makes the zero-period DRAFT row possible. <c>displayName</c> +
    /// <c>usersAgreementCode</c> come from <c>users</c> so a no-period row can still render a name +
    /// agreement. Read-only / additive — touches no write path and emits no events.
    /// </para>
    /// </summary>
    /// <param name="actorId">The acting leader (the JWT subject).</param>
    /// <param name="year">The requested year (validated by the caller).</param>
    /// <param name="month">The requested month 1–12 (validated by the caller).</param>
    public async Task<List<TeamOverviewRosterRow>> GetTeamOverviewRosterAsync(
        string actorId, int year, int month, CancellationToken ct = default)
    {
        var monthStart = new DateOnly(year, month, 1);
        var nextMonthStart = monthStart.AddMonths(1);
        // S140 / TASK-14001 — ONE date for this roster read, off the injected TimeProvider seam
        // (PAT-028 / PAT-008). Bound as @today into the candidate CTE and reused by the R5 filter.
        // S142 / TASK-14203 — the COPENHAGEN calendar day, matching the team-overview handler's own.
        var today = CopenhagenBusinessDate.Today(_timeProvider);

        // (1) Candidate EMPLOYEES (tree-root-bounded superset) + their users name/agreement, LEFT
        //     JOINed to the (year,month) period. One styrelse-tree-bounded query. The LEFT JOIN to
        //     approval_periods is what lets a candidate with NO period this month still come back
        //     (period_id NULL → the DRAFT zero-period row). DISTINCT ON (employee_id) collapses the
        //     (rare) multi-period-per-month case to the latest-starting period, deterministically.
        var sql = $"""
            {DesignatedCandidateEmployeesCte}
            SELECT DISTINCT ON (u.user_id)
                   u.user_id                AS employee_id,
                   u.display_name           AS display_name,
                   u.agreement_code         AS users_agreement_code,
                   ap.period_id             AS period_id
            FROM candidate_employees ce
            JOIN users u ON u.user_id = ce.employee_id
            LEFT JOIN approval_periods ap
                ON ap.employee_id = u.user_id
               AND ap.period_start < @nextMonthStart
               AND ap.period_end >= @monthStart
            ORDER BY u.user_id, ap.period_start DESC
            """;

        var candidateRows = new List<(string EmployeeId, string DisplayName, string UsersAgreementCode, Guid? PeriodId)>();
        await using (var conn = _connectionFactory.Create())
        {
            await conn.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("actorId", actorId);
            cmd.Parameters.AddWithValue("today", today);
            cmd.Parameters.AddWithValue("monthStart", monthStart);
            cmd.Parameters.AddWithValue("nextMonthStart", nextMonthStart);

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            var empOrd = reader.GetOrdinal("employee_id");
            var nameOrd = reader.GetOrdinal("display_name");
            var agrOrd = reader.GetOrdinal("users_agreement_code");
            var pidOrd = reader.GetOrdinal("period_id");
            while (await reader.ReadAsync(ct))
            {
                candidateRows.Add((
                    reader.GetString(empOrd),
                    reader.GetString(nameOrd),
                    reader.GetString(agrOrd),
                    reader.IsDBNull(pidOrd) ? null : reader.GetGuid(pidOrd)));
            }
        }

        if (candidateRows.Count == 0)
            return new List<TeamOverviewRosterRow>();

        // (2) Filter the candidate EMPLOYEES through the canonical R5 predicate at today — exactly
        //     the same single-effective-approver decision the action endpoints + the my-reports
        //     dashboard authorize through (see == act, no drift). One decision per distinct employee.
        var result = new List<TeamOverviewRosterRow>(candidateRows.Count);
        foreach (var row in candidateRows)
        {
            // S105 / ADR-038 D4 — the SAME centralized "edge OR unit-leader" predicate (see == act on
            // the team-overview surface too — the candidate CTE now includes the actor's unit-led
            // members, so the filter must match it through the shared helper, full floors applied).
            var isApprover = await _designatedAuthorizer.IsEffectiveApproverOrUnitLeaderAsync(
                actorId, row.EmployeeId, asOf: today, ct: ct);
            if (!isApprover)
                continue;
            result.Add(new TeamOverviewRosterRow(
                EmployeeId: row.EmployeeId,
                DisplayName: row.DisplayName,
                UsersAgreementCode: row.UsersAgreementCode,
                PeriodId: row.PeriodId));
        }
        return result;
    }

    // ──────────────────────────────────────────────────────────────────────
    //  S74-7404 R11a — per-styrelse period-status projection (read-only)
    // ──────────────────────────────────────────────────────────────────────

    /// <summary>
    /// S74-7404 R11a — the per-styrelse period-status projection for the redesigned
    /// Medarbejder-administration tree (FE Phases 2-3). For every ACTIVE employee whose
    /// <c>primary_org_id</c> sits within the styrelse subtree rooted at
    /// <paramref name="treeRootPathPrefix"/> (the tree-root org's <c>materialized_path</c>),
    /// returns:
    /// <list type="bullet">
    /// <item><description>their <b>last-closed-month</b> approval status — the
    /// <c>approval_periods</c> row with the greatest <c>period_end &lt; @today</c> (the COPENHAGEN
    /// day from the injected <see cref="TimeProvider"/> — S139 / TASK-13907 replaced the former
    /// DB-side <c>CURRENT_DATE</c>, and S142 / TASK-14203 moved the derivation off the UTC
    /// calendar, so it no longer agrees with <c>CURRENT_DATE</c> for the hours between Danish and
    /// UTC midnight; that divergence is the point, not a regression),
    /// projected to the FE's 3-state badge (OPEN / SUBMITTED / APPROVED) — or OPEN when the
    /// employee has no closed period at all;</description></item>
    /// <item><description>a <b>per-authorized-approver pending count</b> (S106 / TASK-10604 — the
    /// S105 EDGE-ONLY scope-out is CLOSED): for each employee who currently holds a
    /// SUBMITTED/EMPLOYEE_APPROVED (any-period) row awaiting a manager, the employee is tallied to
    /// EVERY user who may act on the period — the <em>resolved effective EDGE manager</em> at today
    /// (the vikar-aware R3 resolution) AND each designated leader of the employee's OWN unit + that
    /// leader's active vikar (the ADR-038 D4 secondary unit-leader path, single-table
    /// <c>E.unit_id</c>-bounded, NO ancestor walk). Each DISTINCT candidate is tallied <b>only when
    /// it passes the canonical edge-OR-unit-leader predicate</b>
    /// (<see cref="DesignatedApproverAuthorizer.IsEffectiveApproverOrUnitLeaderAsync"/> — active +
    /// LeaderOrAbove + (single-effective-edge OR direct-unit-leader) + same-Organisation), so each
    /// tile count MATCHES that manager's my-reports dashboard exactly: a role-revoked / inactive /
    /// bare-row candidate is NOT tallied (their dashboard would show zero too). <b>Semantic shift:</b>
    /// a pending employee now counts toward MULTIPLE managers' tiles (edge + each unit-leader/vikar),
    /// so Σ(tiles) ≥ pending count — NO LONGER "tallied exactly once" — which is correct (each
    /// approver who CAN act sees it). An employee whose pending period resolves to NO authorized
    /// approver at all (org-scope-only, no unit-leader) is not tallied to any manager.</description></item>
    /// </list>
    ///
    /// <para>
    /// <b>Status projection (R11a, raw → FE 3-state):</b> <c>DRAFT</c> / no closed period /
    /// <c>REJECTED</c> → <b>OPEN</b> (back to the employee); <c>SUBMITTED</c> (legacy) /
    /// <c>EMPLOYEE_APPROVED</c> → <b>SUBMITTED</b> (awaiting the manager); <c>APPROVED</c> →
    /// <b>APPROVED</b>.
    /// </para>
    ///
    /// <para>
    /// Read-only / additive — touches no write path and emits no events. The "greatest
    /// <c>period_end</c> &lt; today per employee" is a <c>DISTINCT ON (employee_id) … ORDER BY
    /// employee_id, period_end DESC</c> served by the S74 <c>idx_approval_employee_period_end</c>
    /// index <c>(employee_id, period_end DESC)</c>.
    /// </para>
    /// </summary>
    /// <param name="treeRootPathPrefix">The tree-root org's <c>materialized_path</c> (e.g.
    /// <c>/MIN01/STY02/</c>). Employees are scoped via <c>organizations.materialized_path LIKE
    /// prefix || '%'</c> — the same path-prefix idiom as <see cref="GetPendingByOrgPathAsync"/>.</param>
    public Task<TreePeriodStatusProjection> GetPeriodStatusProjectionForTreeAsync(
        string treeRootPathPrefix, CancellationToken ct = default)
        => GetPeriodStatusProjectionForTreeAsync(
            treeRootPathPrefix, CopenhagenBusinessDate.Today(_timeProvider), ct);

    /// <summary>The projection at a Copenhagen business day the caller has already read, so a caller
    /// that composes it into a larger response (<see cref="GetMedarbejderRosterForTreeAsync"/>)
    /// describes one day end to end (PAT-028).</summary>
    private async Task<TreePeriodStatusProjection> GetPeriodStatusProjectionForTreeAsync(
        string treeRootPathPrefix, DateOnly today, CancellationToken ct)
    {
        // ONE date for BOTH phases (PAT-028: one operation, one date — read it once, at the top of the
        // request, and pass it everywhere). Phase (1)'s "already ended" SQL cut-off and phase (2)'s
        // vikar-aware approver resolution are two halves of ONE response, so they must describe the
        // same effective date. Read separately they would not: a projection spanning the day boundary
        // could badge the employees against the 7th and count the manager tiles against the 8th, and
        // no instant in time would explain the page — the same skew the RepeatableRead snapshot below
        // exists to close on the DATA side, closed here on the DATE side.
        //
        // S142 / TASK-14203 — the boundary that matters is COPENHAGEN midnight, not UTC midnight.
        // `today` is the Danish calendar day: the public overload reads it from the injected clock,
        // the roster passes the one it read for its own rows.

        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);

        // ── S125 / TASK-12501 step 2 — ONE SNAPSHOT for the whole projection ────────────────────
        // A REPEATABLE READ transaction spanning BOTH phases, so the page reflects a single instant.
        //
        // This is not only what makes step 3's memoization sound (inside a snapshot "ask once" and
        // "ask every time" are provably the same answer, so caching is an optimisation rather than an
        // accepted staleness). It also closes a skew that ALREADY existed and that nobody chose:
        // phase (1) scanned the employees on one read and phase (2) then evaluated authority on
        // separate reads, so a reassignment landing mid-projection could put the page in a state that
        // matched no instant in time. The old behaviour was not "fresher", it was arbitrary.
        //
        // Read-only, so it commits at the end purely to release the snapshot; nothing is written.
        // It must stay SHORT — that is why steps 2 and 3 land together: a snapshot held across the
        // pre-step-3 loop would be ~14s at month-end scale, which is a vacuum/bloat problem. After
        // step 3 it is sub-second.
        //
        // NOTE the same-Organisation check now runs with lockRows: false. It is shared with the
        // S74-7403 write path, where SELECT … FOR UPDATE pins both homes deliberately; here those
        // locks would be HELD for the transaction's whole life, blocking writers to most of the
        // Organisation's user rows. A read must not take write locks.
        await using var snapshot = await conn.BeginTransactionAsync(
            System.Data.IsolationLevel.RepeatableRead, ct);

        // (1) The per-employee last-closed-month status + the set of employees with an
        //     outstanding (SUBMITTED/EMPLOYEE_APPROVED, any period) row awaiting a manager.
        //     One round-trip: every active employee in the styrelse LEFT-JOINed to their
        //     greatest closed period and a pending-existence flag.
        //
        // S126 / N6a — SET TRANSACTION READ ONLY is PREFIXED onto this command rather than issued as
        // its own statement, for two reasons. (a) It must cover phase (1) itself, so it has to run
        // before this SELECT. (b) DbCommandCounter counts one activity per NpgsqlCommand execution
        // regardless of statement count, so batching keeps the "zero pending costs exactly 1 command"
        // guard intact — that guard has a proven catch (it found a prefetch being built for an empty
        // pending set) and re-baselining it to absorb a bookkeeping statement would weaken it.
        //
        // The read-only declaration is what makes the memoization argument ENFORCED rather than
        // commented: ApprovalAuthorityContext is an equivalence only because nothing in this
        // transaction writes. COUPLING: PostgreSQL rejects SELECT … FOR UPDATE inside a read-only
        // transaction, so this is safe only because the same-Organisation check runs lockRows: false
        // (see the note above). Re-introducing row locks on this path would now fail at runtime.
        await using var cmd = new NpgsqlCommand(
            """
            SET TRANSACTION READ ONLY;

            SELECT
                u.user_id            AS employee_id,
                u.display_name       AS display_name,
                lc.status            AS last_closed_status,
                pend.has_pending     AS has_pending,
                pendlate.has_pending_past_deadline AS has_pending_past_deadline
            FROM users u
            JOIN organizations o ON o.org_id = u.primary_org_id
            LEFT JOIN LATERAL (
                SELECT ap.status
                FROM approval_periods ap
                WHERE ap.employee_id = u.user_id
                  AND ap.period_end < @today
                ORDER BY ap.period_end DESC
                LIMIT 1
            ) lc ON TRUE
            LEFT JOIN LATERAL (
                SELECT TRUE AS has_pending
                FROM approval_periods ap2
                WHERE ap2.employee_id = u.user_id
                  AND ap2.status IN ('SUBMITTED', 'EMPLOYEE_APPROVED')
                LIMIT 1
            ) pend ON TRUE
            -- S140 / TASK-14004 (QUAL-163) — the same pending predicate NARROWED to months whose
            -- MANAGER DEADLINE has actually passed. This is what makes the organisation page's
            -- "efter frist" ("past deadline") tile truthful: it has always counted every manager
            -- with ANY pending month while captioning it "past deadline", because nothing read the
            -- deadlines the send flow stores. A row created before the deadline columns existed
            -- holds NULL, so the ratified provisional institutional default (month-end + the bound
            -- @approveDays) is COMPUTED as the fallback — never silently treated as on time, which
            -- is the exact overclaim being fixed. period_end IS the month end for the MONTHLY rows
            -- the send flow writes; the fallback is only reached when the column is NULL.
            LEFT JOIN LATERAL (
                SELECT TRUE AS has_pending_past_deadline
                FROM approval_periods ap3
                WHERE ap3.employee_id = u.user_id
                  AND ap3.status IN ('SUBMITTED', 'EMPLOYEE_APPROVED')
                  AND COALESCE(ap3.manager_deadline, ap3.period_end + @approveDays) < @today
                LIMIT 1
            ) pendlate ON TRUE
            WHERE u.is_active = TRUE
              AND o.materialized_path LIKE @pathPrefix ESCAPE '\'
            ORDER BY u.display_name, u.user_id
            """, conn, snapshot);
        // Escape LIKE metacharacters in the (system-derived) path so a literal '%' or '_'
        // in an org id/path cannot widen the prefix into a wildcard (cross-styrelse over-match).
        cmd.Parameters.AddWithValue("pathPrefix", EscapeLike(treeRootPathPrefix) + "%");
        // S139 / TASK-13907 — "already ended" is decided by the APP clock (the injected
        // TimeProvider), not the database's CURRENT_DATE. WHY: this projection is one of the
        // date-sensitive read models the converted regression suites pin, and a DB-side date is
        // the one thing a fixed test clock cannot move. Npgsql maps DateOnly to `date`, so the
        // comparison against the `period_end` DATE column is unchanged in type and semantics.
        //
        // S142 / TASK-14203 — TASK-13907 recorded this move as behaviour-preserving because the
        // Postgres session time zone is UTC, so CURRENT_DATE and the old UTC-day derivation agreed.
        // They no longer do: `today` (hoisted to the top of the method) is now the COPENHAGEN
        // calendar day and is deliberately one day AHEAD of CURRENT_DATE between Danish and UTC
        // midnight. Reinstating a DB-side CURRENT_DATE here would silently restore the old defect.
        cmd.Parameters.AddWithValue("today", today);
        // S140 / TASK-14004 (QUAL-163) — the ratified provisional institutional approval offset,
        // bound as a PARAMETER from InstitutionalDeadlines (SharedKernel) so the computed fallback
        // above provably uses the same rule the send flow stamps the column with, and no deadline
        // arithmetic is written literally into SQL text.
        cmd.Parameters.AddWithValue("approveDays", InstitutionalDeadlines.ApproveDays);

        var employees = new List<EmployeePeriodStatus>();
        var pendingEmployeeIds = new List<string>();
        // The subset of pendingEmployeeIds whose pending month is ALSO past its manager deadline.
        // A subset by construction: both predicates require SUBMITTED / EMPLOYEE_APPROVED, so the
        // past-deadline tally can ride the SAME tally loop below and can never exceed the pending
        // tally for any manager.
        var pendingPastDeadlineEmployeeIds = new HashSet<string>(StringComparer.Ordinal);
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            // S126 / N6a — NO NextResultAsync here, deliberately, and the reason is worth recording
            // because both review lenses predicted otherwise. The internal lens argued the batched
            // `SET TRANSACTION READ ONLY` would surface as resultset #0 with zero columns, so that
            // GetOrdinal below (which runs before any ReadAsync) would throw IndexOutOfRangeException
            // without an advance. MEASURED: it does not. Npgsql does not expose a non-row-returning
            // statement as a traversable resultset, so the reader lands directly on the SELECT.
            // Adding the advance moved PAST the only resultset and produced
            // "No resultset is currently being traversed" on all four tests in this class.
            var statusOrd = reader.GetOrdinal("last_closed_status");
            var pendingOrd = reader.GetOrdinal("has_pending");
            var pendingLateOrd = reader.GetOrdinal("has_pending_past_deadline");
            while (await reader.ReadAsync(ct))
            {
                var employeeId = reader.GetString(reader.GetOrdinal("employee_id"));
                var displayName = reader.GetString(reader.GetOrdinal("display_name"));
                var rawStatus = reader.IsDBNull(statusOrd) ? null : reader.GetString(statusOrd);
                employees.Add(new EmployeePeriodStatus(employeeId, displayName, ProjectStatus(rawStatus)));
                if (!reader.IsDBNull(pendingOrd) && reader.GetBoolean(pendingOrd))
                    pendingEmployeeIds.Add(employeeId);
                if (!reader.IsDBNull(pendingLateOrd) && reader.GetBoolean(pendingLateOrd))
                    pendingPastDeadlineEmployeeIds.Add(employeeId);
            }
        }

        // (2) Per-authorized-approver pending count (S106 / TASK-10604 — the S105 EDGE-ONLY scope-out
        //     CLOSED). For each pending employee we ENUMERATE the full set of users who may act on
        //     that period — NOT a single edge manager — and tally EACH authorized approver:
        //       (a) the single resolved EDGE manager at today (the vikar-aware R3 precedence —
        //           admin-ACTING → vikar → PRIMARY → inactive escalation); AND
        //       (b) the employee's OWN unit's designated leaders (unit_leaders on E.unit_id) + the
        //           ACTIVE vikars-of-those-leaders covering today — the INVERSE of the S105
        //           `unit_led_members` CTE (a single-table E.unit_id lookup, NO ancestor walk; the
        //           LOCKED D5 boundary). Self-excluded (a leader never tallies their OWN period).
        //     Each DISTINCT candidate is then GATED by the SAME centralized "edge OR unit-leader"
        //     predicate the action endpoints + the my-reports dashboard authorize through
        //     (IsEffectiveApproverOrUnitLeaderAsync — active + LeaderOrAbove + single-effective-edge
        //     OR direct-unit-leader + same-Organisation), so a role-revoked / inactive / bare-row
        //     candidate is NOT tallied (their dashboard would be empty too) and the tile counts MATCH
        //     each manager's my-reports surface EXACTLY (no tile↔dashboard drift).
        //
        //     SEMANTIC SHIFT (vs S105): a pending employee now counts toward MULTIPLE managers' tiles
        //     — the edge manager AND each authorized unit-leader / their vikar — so Σ(tiles) ≥ pending
        //     count (NO LONGER "tallied EXACTLY once"). This is correct: every approver who CAN act on
        //     the period sees it on their tile. This is candidate ENUMERATION, not a gate swap: gating
        //     the single edge manager through the unit-leader predicate would add NOTHING (he is not a
        //     unit-leader of the employee unless he holds the row). It propagates to the roster read's
        //     reused pendingCountByManager → the medarbejder-page tiles shift accordingly (intended).
        //
        //     `today` below is the SAME value phase (1) bound as @today — hoisted to the top of the
        //     method, never re-read here (PAT-028). It threads into the authority context, the
        //     prefetches and every `asOf`, so the tiles and the badges describe one effective date.
        var pendingCountByManager = new Dictionary<string, int>(StringComparer.Ordinal);
        // S140 / TASK-14004 (QUAL-163) — the SECOND tally, over the same authorized-approver set:
        // how many of that manager's pending reports are PAST the manager deadline. Kept as its own
        // map rather than replacing pendingCountByManager, whose meaning ("awaiting me") is correct
        // and is what the tree's other surfaces consume; the tile then reads "Ikke godkendt N — heraf
        // M efter frist" with both numbers true.
        var pendingPastDeadlineCountByManager = new Dictionary<string, int>(StringComparer.Ordinal);

        // S125 / TASK-12501 step 1 — ONE connection for the whole tally pass instead of one per
        // primitive per candidate. Before this, each of the resolver, the candidate enumeration, the
        // role floor, the unit-kind lookup and the same-Organisation check opened its OWN connection:
        // 15 connection opens per pending employee, ~29,000 at month-end scale.
        //
        // It reuses `conn` (step (1)'s connection, still open) and now runs inside `snapshot`.
        //
        // The memo context is what removes the re-derivation: ~16-17 of the measured 27 statements per
        // pending employee were the SAME questions asked again — the employee's edge re-resolved once
        // per candidate, the candidate's role floor asked per pair (twice for a unit-leader candidate),
        // the same-Organisation verdict asked once per leg. The context is filled BY the authorizer's
        // own code path, so it caches one implementation rather than introducing a second.
        //
        // Its lifetime is THIS CALL ONLY — never hoist it to a field. Outside the snapshot it would
        // serve answers from before a mid-request revocation/reassignment/deactivation.
        // S126 Step-7a — `using`: the memo is spent when this projection call returns. That is what
        // makes "lifetime is ONE projection call" enforced rather than documented; a context that
        // escaped this scope (hoisted to a field, a DI singleton, a future batch approve) throws on
        // its next use instead of quietly serving authority facts from a snapshot that has ended.
        using var authorityMemo = new ApprovalAuthorityContext(today);

        // S125 / TASK-12501 step 3b — the resolver's INPUTS, prefetched in three set-based reads.
        // The resolution ALGORITHM is untouched and still lives in ReportingLineRepository; only the
        // source of its four facts changes. Inside the snapshot the prefetched rows are exactly the
        // rows a per-question read would have returned, so this is an equivalence, not a trade-off —
        // and it is differentially tested against the SQL source rather than assumed.
        //
        // GUARDED ON A NON-EMPTY PENDING SET, and that guard is load-bearing rather than tidiness:
        // the ZERO-pending case is a real, asserted property — a 2,000-user Organisation with nothing
        // awaiting approval costs exactly ONE command (phase (1)) and must stay that way. Building the
        // prefetch unconditionally took it to four, which the S106 guard caught immediately
        // (Expected: 1, Actual: 4). Paying three set-based reads to serve an empty loop is pure waste;
        // this is the fix, not a relaxation of the assertion.
        if (pendingEmployeeIds.Count > 0)
        {
            var prefetched = await PrefetchedReportingLineDataSource.BuildAsync(
                conn, snapshot, EscapeLike(treeRootPathPrefix) + "%", today,
                // Fallback for ids outside this Organisation — a cross-Organisation vikar must be
                // resolved from live SQL, not read as "inactive" from an out-of-scope map miss.
                _reportingLineRepo.CreateSqlDataSource(conn, snapshot), ct);

            // The authorizer's own three facts — role floor, home Organisation, unit-leader kind —
            // likewise prefetched. Same discipline: the DECISIONS stay in the authorizer, only the
            // lookups move. Differentially tested against the live-SQL source.
            var facts = await PrefetchedAuthorityFacts.BuildAsync(
                conn, snapshot, EscapeLike(treeRootPathPrefix) + "%", today, ct);

            // The candidate ENUMERATION, batched for the whole pending set in ONE read. This one
            // carries no decision at all — it is a superset candidate list the gate then filters — so
            // batching it is a pure `= @id` → `= ANY(@ids)` widening of the identical predicate.
            var candidatesByEmployee = await QueryUnitLeaderApproverCandidatesBatchAsync(
                conn, snapshot, pendingEmployeeIds, today, ct);

            foreach (var employeeId in pendingEmployeeIds)
            {
                // Build the DISTINCT candidate-approver set for this pending employee.
                var candidates = new HashSet<string>(StringComparer.Ordinal);

                // Goes through the memo so the authority gate's identical lookups below are cache hits.
                var (edgeManagerId, _, _) = await authorityMemo.ResolveEdgeAsync(
                    employeeId,
                    () => _reportingLineRepo.ResolveDesignatedApproverAsync(
                        prefetched, employeeId, today, ct));
                if (edgeManagerId is not null)
                    candidates.Add(edgeManagerId);

                if (candidatesByEmployee.TryGetValue(employeeId, out var unitApprovers))
                    foreach (var unitApprover in unitApprovers)
                        candidates.Add(unitApprover);

                // Tally each candidate who is an AUTHORIZED approver (edge OR unit-leader, full floors).
                foreach (var candidate in candidates)
                {
                    var authorized = await _designatedAuthorizer.IsEffectiveApproverOrUnitLeaderAsync(
                        conn, snapshot, authorityMemo, prefetched, facts, candidate, employeeId,
                        asOf: today, ct: ct);
                    if (!authorized)
                        continue;

                    pendingCountByManager.TryGetValue(candidate, out var n);
                    pendingCountByManager[candidate] = n + 1;

                    // The past-deadline tally rides the SAME authorization decision, so the two
                    // numbers on the tile are guaranteed to describe the same set of approvers and
                    // the same set of employees — the narrow one can never exceed the wide one, and
                    // no second gate can drift from this one.
                    if (pendingPastDeadlineEmployeeIds.Contains(employeeId))
                    {
                        pendingPastDeadlineCountByManager.TryGetValue(candidate, out var late);
                        pendingPastDeadlineCountByManager[candidate] = late + 1;
                    }
                }
            }
        }

        // Read-only: commit simply releases the snapshot (and its xmin) as early as possible.
        await snapshot.CommitAsync(ct);

        return new TreePeriodStatusProjection(employees, pendingCountByManager, pendingPastDeadlineCountByManager);
    }

    /// <summary>
    /// S125 / TASK-12501 step 3c — the candidate unit-leader approvers for a whole pending set in
    /// ONE read: the employee's OWN unit's designated leaders (single-table
    /// <c>unit_leaders.unit_id = users.unit_id</c> — NO ancestor walk, the LOCKED D5 boundary) plus
    /// the active vikars of those leaders covering <paramref name="today"/>.
    ///
    /// <para>Replaced a per-employee version that issued this same query once per pending employee;
    /// that method was left unreferenced by step 3c and has been REMOVED rather than kept as a
    /// second copy of the same predicate — per RES-003, an unused duplicate of an authorization
    /// predicate is exactly the thing that later gets copied without its guards.</para>
    ///
    /// <para>The predicates are character-for-character the same — the single-table
    /// <c>unit_leaders.unit_id = users.unit_id</c> bound (NO ancestor walk, the LOCKED D5 boundary),
    /// the <c>e.unit_id IS NOT NULL</c> guard, the inclusive vikar coverage window, and BOTH
    /// self-exclusions. This carries no decision of its own: the result is a SUPERSET candidate list
    /// the authority gate then filters, which is why batching it needs no differential test the way
    /// the authority lookups do.</para>
    ///
    /// <para>An employee with no unit-leader candidates is simply absent from the returned map, which
    /// the caller treats as the empty set — the same as the per-employee query returning no rows.</para>
    /// </summary>
    private static async Task<Dictionary<string, List<string>>> QueryUnitLeaderApproverCandidatesBatchAsync(
        NpgsqlConnection conn, NpgsqlTransaction? tx,
        IReadOnlyList<string> employeeIds, DateOnly today, CancellationToken ct)
    {
        var byEmployee = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (employeeIds.Count == 0)
            return byEmployee;

        await using var cmd = new NpgsqlCommand(
            """
            -- (a) each employee's OWN unit's designated leaders, self-excluded.
            SELECT e.user_id AS employee_id, ul.user_id AS approver_id
            FROM users e
            JOIN unit_leaders ul ON ul.unit_id = e.unit_id
            WHERE e.user_id = ANY(@employeeIds)
              AND e.unit_id IS NOT NULL
              AND ul.user_id <> e.user_id
            UNION
            -- (b) the ACTIVE vikars of those leaders, covering @today, self-excluded.
            SELECT e.user_id AS employee_id, mv.vikar_user_id AS approver_id
            FROM users e
            JOIN unit_leaders ul ON ul.unit_id = e.unit_id
            JOIN manager_vikar mv ON mv.absent_approver_id = ul.user_id
                 AND mv.effective_to IS NULL
                 AND mv.until_date >= @today
            WHERE e.user_id = ANY(@employeeIds)
              AND e.unit_id IS NOT NULL
              AND mv.vikar_user_id <> e.user_id
              -- S125 / RES-003 (owner ruling 2026-07-30): a stand-in inherits the approvals the
              -- absent leader OWES, never the approval that leader RECEIVES. Going on holiday does
              -- not change who approves YOU — your own approver is unaffected by your absence — so a
              -- vikar covering leader L grants authority over L's unit MEMBERS but not over L.
              AND mv.absent_approver_id <> e.user_id
            """, conn, tx);
        cmd.Parameters.AddWithValue("employeeIds", employeeIds.ToArray());
        cmd.Parameters.AddWithValue("today", today);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var employeeId = reader.GetString(0);
            if (!byEmployee.TryGetValue(employeeId, out var list))
                byEmployee[employeeId] = list = new List<string>();
            list.Add(reader.GetString(1));
        }
        return byEmployee;
    }

    // ──────────────────────────────────────────────────────────────────────
    //  S75-7500 R1-R3 — the consolidated medarbejder-roster read (read-only)
    // ──────────────────────────────────────────────────────────────────────

    /// <summary>
    /// S75-7500 (R1-R3) — the consolidated medarbejder-roster read backing the redesigned
    /// Medarbejder-administration <b>structural tree</b> (FE Phase 2). For every ACTIVE user whose
    /// <c>primary_org_id</c> sits within the styrelse subtree rooted at
    /// <paramref name="treeRootPathPrefix"/> (the tree-root org's <c>materialized_path</c>) it
    /// returns one enriched roster row, plus the styrelse <c>pendingCountByManager</c> tally REUSED
    /// from <see cref="GetPeriodStatusProjectionForTreeAsync"/> unchanged.
    ///
    /// <para>
    /// <b>The tree is STRUCTURAL, not effective-approver routed (R2).</b> Each row's
    /// <c>structuralApproverId</c> is the person's <em>raw active PRIMARY</em>
    /// <c>reporting_lines.manager_id</c> (a LEFT JOIN, <c>relationship='PRIMARY' AND effective_to
    /// IS NULL</c>) — the assigned leder, NOT a <c>ResolveDesignatedApproverAsync</c> result. The
    /// no-resolver rule applies to the TREE KEY/construction; the ONLY per-person resolver use is
    /// the pre-existing, bounded <c>pendingCountByManager</c> tally (resolved per PENDING employee
    /// only), which is reused as-is.
    /// </para>
    ///
    /// <para>
    /// <b>Composition (one styrelse-bounded, set-based query for the roster + joins):</b>
    /// <list type="bullet">
    /// <item><description><c>position</c> = the AS-OF-TODAY <c>employee_profiles.position</c> (S141 B1; for FE
    /// search; null when no live profile / unset);</description></item>
    /// <item><description><c>structuralApproverId</c> = the active PRIMARY edge's
    /// <c>manager_id</c> (null when the person has no active PRIMARY approver);</description></item>
    /// <item><description><c>outgoingVikar</c> = the person's OWN active <c>manager_vikar</c> row
    /// (where they are the <c>absent_approver_id</c>, <c>effective_to IS NULL</c>) with the vikar's
    /// resolved <c>display_name</c> — present iff THIS person is an away-manager covered by a vikar;
    /// drives the FE badge + Vikar tile. The DB's <c>uq_manager_vikar_active</c> guarantees at most
    /// one active row per absent approver, so the LEFT JOIN cannot fan-out the roster.</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <c>periodStatus</c> reuses <see cref="GetPeriodStatusProjectionForTreeAsync"/>'s
    /// last-closed-month projection (OPEN/SUBMITTED/APPROVED) — the SAME rule + roster scope —
    /// joined by employee id; a roster row with no projected status (defensive) falls back to OPEN.
    /// </para>
    ///
    /// <para>
    /// <b>R3 — the root/orphan classification (HRP-013), from <see cref="ApproverCoverage"/>, the one
    /// predicate HR's cross-organisation roll-up uses too:</b> a person the approval walk names nobody
    /// for today is an <c>isRoot</c> when they hold no open PRIMARY line of their own and another roster
    /// person's open PRIMARY line names them (a people-hierarchy top, ADR-027 D9), else an
    /// <c>isOrphan</c> (no designated approver for their month, which includes a manager whose own
    /// manager has left with nobody usable above). A person the walk names someone for is neither, so a
    /// manager who has left stops counting as cover from the day after their last day.
    /// <c>structuralApproverId</c> stays the raw edge: it is the tree's key, not the cover. Multiple roots
    /// may co-exist in messy/Phase-1 trees (the ADR-027 D9 ≤1-root invariant is a Phase-4 enforcement
    /// concern, not enforced here).
    /// </para>
    ///
    /// <para>Read-only / additive — touches no write path and emits no events.</para>
    /// </summary>
    /// <param name="treeRootPathPrefix">The tree-root org's <c>materialized_path</c> (e.g.
    /// <c>/MIN01/STY02/</c>). The roster is scoped via <c>organizations.materialized_path LIKE
    /// prefix || '%'</c> — the same path-prefix idiom as
    /// <see cref="GetPeriodStatusProjectionForTreeAsync"/>.</param>
    public async Task<MedarbejderRosterProjection> GetMedarbejderRosterForTreeAsync(
        string treeRootPathPrefix, CancellationToken ct = default)
    {
        // (1) The structural roster + all joins in ONE styrelse-bounded, set-based query:
        //     every active styrelse user LEFT-JOINed to their active PRIMARY edge (the raw
        //     structuralApproverId — NO resolver), their employee_profiles row COVERING TODAY
        //     (position), and their OWN active manager_vikar row (outgoingVikar) with the vikar's
        //     display name.
        //     (S110 / TASK-11001: the vestigial enhedLabel/primary-org-name display field is gone.)
        //
        //     S141 / TASK-14102 (refinement B1) — the profile join was
        //     `AND ep.effective_to IS NULL`. With Increment 4's future-dating that selects the row
        //     that has NOT started yet, so the roster would have shown a job title the person does
        //     not hold until November. Display-only severity, but the roster is exactly where a
        //     colleague forms a belief about someone's job — and a wrong belief here is how a wrong
        //     approval route or a wrong wage-type conversation starts.
        //
        //     S142 / TASK-14203 — "covering today" means covering the COPENHAGEN day. A job title
        //     that starts today in Denmark was still in the future on the UTC calendar for the first
        //     hours of that day, which is the same off-by-one B1 closed for the other direction.
        var today = CopenhagenBusinessDate.Today(_timeProvider);
        var rosterRows = new List<RosterRow>();
        IReadOnlyDictionary<string, ApproverCoverageKind> coverage;
        await using (var conn = _connectionFactory.Create())
        {
            await conn.OpenAsync(ct);
            // One REPEATABLE READ snapshot for the roster rows and their root/orphan classification
            // (step (3)): the classification's prefetch equals live SQL only inside one, and the rows
            // and their flags then describe the same instant.
            await using var snapshot = await conn.BeginTransactionAsync(
                System.Data.IsolationLevel.RepeatableRead, ct);
            await using var cmd = new NpgsqlCommand(
                """
                SELECT
                    u.user_id                AS employee_id,
                    u.display_name           AS display_name,
                    ep.position              AS position,
                    rl.manager_id            AS structural_approver_id,
                    rl.version               AS primary_reporting_line_version,
                    u.unit_id                AS unit_id,
                    un.name                  AS unit_name,
                    lead.leader_ids          AS leader_ids,
                    mv.vikar_user_id         AS vikar_user_id,
                    vu.display_name          AS vikar_display_name,
                    mv.until_date            AS vikar_until_date,
                    mv.reason                AS vikar_reason,
                    -- S141 / TASK-14116 (B0): the owner's heads-up. Wave 1 made this read show
                    -- TODAY's job title rather than a future one, which removed the dangerous half of
                    -- the problem; what was still missing is the roster saying that a change is
                    -- coming at all. NULL = nothing scheduled. See EmploymentTimelineSql for the rule
                    -- and for why this rides the existing statement instead of a per-row lookup.
                    sched.scheduled_change_from AS scheduled_change_from
                FROM users u
                JOIN organizations o ON o.org_id = u.primary_org_id
                LEFT JOIN reporting_lines rl
                    ON rl.employee_id = u.user_id
                    AND rl.relationship = 'PRIMARY'
                    AND rl.effective_to IS NULL
                -- S141 / TASK-14102 (B1): the profile row COVERING TODAY, end-exclusive per
                -- ADR-018 D9. A LATERAL … LIMIT 1 rather than a plain LEFT JOIN, and that is not
                -- style: the retired `effective_to IS NULL` predicate could not match twice because
                -- idx_employee_profiles_live enforced at most one open row, whereas non-overlap of
                -- dated rows is a WRITER invariant the database does not enforce. Without the LIMIT
                -- this query would trade an index-guaranteed single match for a predicate-based one
                -- — in the one query whose own comment below explains how quietly a fan-out here
                -- multiplies the roster.
                LEFT JOIN LATERAL (
                    SELECT p.position
                    FROM employee_profiles p
                    WHERE p.employee_id = u.user_id
                      AND p.effective_from <= @today
                      AND (p.effective_to IS NULL OR p.effective_to > @today)
                    ORDER BY p.effective_from DESC
                    LIMIT 1
                ) ep ON TRUE
                LEFT JOIN units un ON un.unit_id = u.unit_id
                -- S106 / TASK-10602 (Reviewer WARNING — avoid the multi-peer-leader fan-out): a unit
                -- has MULTIPLE "sideordnede" leaders, so a naive LEFT JOIN unit_leaders would yield one
                -- row per (employee × leader) and silently MULTIPLY the deliberately fan-out-free roster.
                -- The LATERAL AGGREGATES the leader ids into a single array, preserving ONE row per
                -- employee. NULL u.unit_id → no matching unit_leaders → array_agg returns NULL (→ []).
                LEFT JOIN LATERAL (
                    SELECT array_agg(ul.user_id ORDER BY ul.user_id) AS leader_ids
                    FROM unit_leaders ul
                    WHERE ul.unit_id = u.unit_id
                ) lead ON TRUE
                """ + EmploymentTimelineSql.EarliestScheduledChangeLateral + """
                LEFT JOIN manager_vikar mv
                    ON mv.absent_approver_id = u.user_id
                    AND mv.effective_to IS NULL
                LEFT JOIN users vu ON vu.user_id = mv.vikar_user_id
                WHERE u.is_active = TRUE
                  AND o.materialized_path LIKE @pathPrefix ESCAPE '\'
                ORDER BY u.display_name, u.user_id
                """, conn, snapshot);
            // Escape LIKE metacharacters in the (system-derived) path so a literal '%' or '_'
            // in an org id/path cannot widen the prefix into a wildcard (cross-styrelse over-match).
            cmd.Parameters.AddWithValue("pathPrefix", EscapeLike(treeRootPathPrefix) + "%");
            cmd.Parameters.AddWithValue("today", today);

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            var empOrd = reader.GetOrdinal("employee_id");
            var nameOrd = reader.GetOrdinal("display_name");
            var posOrd = reader.GetOrdinal("position");
            var approverOrd = reader.GetOrdinal("structural_approver_id");
            var rlVersionOrd = reader.GetOrdinal("primary_reporting_line_version");
            var unitIdOrd = reader.GetOrdinal("unit_id");
            var unitNameOrd = reader.GetOrdinal("unit_name");
            var leaderIdsOrd = reader.GetOrdinal("leader_ids");
            var vikarIdOrd = reader.GetOrdinal("vikar_user_id");
            var vikarNameOrd = reader.GetOrdinal("vikar_display_name");
            var vikarUntilOrd = reader.GetOrdinal("vikar_until_date");
            var vikarReasonOrd = reader.GetOrdinal("vikar_reason");
            var schedOrd = reader.GetOrdinal("scheduled_change_from");
            while (await reader.ReadAsync(ct))
            {
                OutgoingVikar? vikar = reader.IsDBNull(vikarIdOrd)
                    ? null
                    : new OutgoingVikar(
                        VikarUserId: reader.GetString(vikarIdOrd),
                        // Defensive: a (theoretical) dangling vikar_user_id falls back to the id.
                        VikarDisplayName: reader.IsDBNull(vikarNameOrd)
                            ? reader.GetString(vikarIdOrd)
                            : reader.GetString(vikarNameOrd),
                        UntilDate: reader.GetFieldValue<DateOnly>(vikarUntilOrd),
                        Reason: reader.GetString(vikarReasonOrd));

                // S106 / TASK-10602 — the unit tag + the etag. leader_ids is a Postgres text[]
                // (NULL → no unit / no leaders → an EMPTY list, never null, for a clean wire array).
                var leaderIds = reader.IsDBNull(leaderIdsOrd)
                    ? (IReadOnlyList<string>)Array.Empty<string>()
                    : reader.GetFieldValue<string[]>(leaderIdsOrd);

                rosterRows.Add(new RosterRow(
                    EmployeeId: reader.GetString(empOrd),
                    DisplayName: reader.GetString(nameOrd),
                    Position: reader.IsDBNull(posOrd) ? null : reader.GetString(posOrd),
                    StructuralApproverId: reader.IsDBNull(approverOrd) ? null : reader.GetString(approverOrd),
                    OutgoingVikar: vikar,
                    UnitId: reader.IsDBNull(unitIdOrd) ? null : reader.GetGuid(unitIdOrd),
                    UnitName: reader.IsDBNull(unitNameOrd) ? null : reader.GetString(unitNameOrd),
                    LeaderIds: leaderIds,
                    // The etag = the active PRIMARY reporting_lines.version (NULL when no active
                    // PRIMARY edge → root/orphan → the FE's "Ret" creates vs supersedes, S99).
                    PrimaryReportingLineVersion: reader.IsDBNull(rlVersionOrd) ? null : reader.GetInt64(rlVersionOrd),
                    // S141 / TASK-14116 (B0) — NULL = no change scheduled for this person.
                    ScheduledChangeFrom: reader.IsDBNull(schedOrd) ? null : reader.GetFieldValue<DateOnly>(schedOrd)));
            }

            // The reader must be closed before the classification reads on this connection.
            await reader.CloseAsync();
            coverage = await ApproverCoverage.ClassifyAsync(
                conn, snapshot, _reportingLineRepo, new[] { treeRootPathPrefix },
                rosterRows.Select(r => r.EmployeeId).ToList(), today, ct);
            // Read-only: the commit only releases the snapshot.
            await snapshot.CommitAsync(ct);
        }

        // (2) periodStatus + pendingCountByManager: REUSE the existing S74 projection (same roster
        //     scope + same last-closed-month rule). S106 / TASK-10604: that tally now expands to the
        //     per-authorized-approver cardinality (edge manager + each unit-leader / their vikar) — the
        //     roster reuses it unchanged, so the medarbejder-page tiles shift accordingly (intended).
        //     The roster's one `today` (PAT-028), so the badges, tiles and root/orphan flags describe
        //     the same day across Copenhagen midnight.
        var statusProjection = await GetPeriodStatusProjectionForTreeAsync(treeRootPathPrefix, today, ct);
        var statusByEmployee = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var e in statusProjection.Employees)
            statusByEmployee[e.EmployeeId] = e.Status;

        // (3) R3 root/orphan (HRP-013), classified in step (1)'s snapshot by ApproverCoverage — the
        //     one predicate HR's cross-organisation roll-up uses too, so the two cannot disagree.
        var employees = new List<MedarbejderRosterRow>(rosterRows.Count);
        foreach (var r in rosterRows)
        {
            var kind = coverage[r.EmployeeId];
            employees.Add(new MedarbejderRosterRow(
                EmployeeId: r.EmployeeId,
                DisplayName: r.DisplayName,
                Position: r.Position,
                StructuralApproverId: r.StructuralApproverId,
                // Defensive fallback to OPEN if a roster row has no projected status (rosters are
                // the same scope, so every row should be present).
                PeriodStatus: statusByEmployee.GetValueOrDefault(r.EmployeeId, "OPEN"),
                OutgoingVikar: r.OutgoingVikar,
                IsRoot: kind == ApproverCoverageKind.Root,
                IsOrphan: kind == ApproverCoverageKind.Orphan,
                UnitId: r.UnitId,
                UnitName: r.UnitName,
                LeaderIds: r.LeaderIds,
                PrimaryReportingLineVersion: r.PrimaryReportingLineVersion,
                ScheduledChangeFrom: r.ScheduledChangeFrom));
        }

        // (4) S106 / TASK-10602 — the DISPLAY-ONLY name resolution. Collect every id the roster
        //     REFERENCES (each row's structuralApproverId = the "Refererer opad til" upward-ref ∪ all
        //     unit leaderIds = the cross-unit-leader chips) and resolve their name/title/unit by id.
        //     This covers a referenced person who is NOT an active in-roster row — an inactive
        //     manager/leader, or (defensively) a leader homed outside the loaded subtree. It is a
        //     by-id name fetch ONLY (no org-scope predicate, no is_active filter) and therefore admits
        //     NObody into scope: it resolves ONLY ids already referenced by the in-scope roster rows.
        var referencedIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in rosterRows)
        {
            if (r.StructuralApproverId is not null)
                referencedIds.Add(r.StructuralApproverId);
            foreach (var leaderId in r.LeaderIds)
                referencedIds.Add(leaderId);
        }
        var nameResolution = await ResolvePersonRefsByIdAsync(referencedIds, today, ct);

        return new MedarbejderRosterProjection(
            employees,
            statusProjection.PendingCountByManager,
            // S140 / TASK-14004 (QUAL-163) — carried through UNCHANGED from the same projection, so
            // the roster tile and the period-status read can never disagree about which months are
            // late (one computation, two consumers).
            statusProjection.PendingPastDeadlineCountByManager,
            nameResolution);
    }

    /// <summary>
    /// S106 / TASK-10602 — the DISPLAY-ONLY by-id name resolver behind
    /// <see cref="MedarbejderRosterProjection.NameResolution"/>. Given the set of ids the roster
    /// REFERENCES (managers + unit leaders), returns each one's display name + position as of today
    /// + unit name. A pure <c>user_id = ANY(@ids)</c> lookup — NO org-scope predicate and NO
    /// <c>is_active</c> filter (so it resolves an inactive / out-of-subtree referenced person too).
    /// This admits NObody into scope: it only labels ids the in-scope roster already references.
    ///
    /// <para>
    /// S141 / TASK-14102 (B1): the position join reads the row COVERING TODAY, not the open row —
    /// with future-dating the two differ, and "Afdelingschef" next to a manager's name is a label a
    /// reader will act on. Same LATERAL … LIMIT 1 shape and same reasoning as the roster query.
    /// </para>
    /// </summary>
    /// <param name="today">The roster's Copenhagen business day, read once per request (PAT-028).</param>
    private async Task<IReadOnlyDictionary<string, ResolvedPersonRef>> ResolvePersonRefsByIdAsync(
        IReadOnlyCollection<string> ids, DateOnly today, CancellationToken ct)
    {
        var result = new Dictionary<string, ResolvedPersonRef>(StringComparer.Ordinal);
        if (ids.Count == 0)
            return result;

        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            SELECT
                u.user_id       AS user_id,
                u.display_name  AS display_name,
                ep.position     AS position,
                un.name         AS unit_name,
                -- S141 / TASK-14116 (B0): a referenced person's chip carries a job title, and a title
                -- is a label the reader acts on. Wave 1 made that title as-of-today; this says whether
                -- another is already scheduled. NULL = nothing scheduled. No new disclosure: the same
                -- ids, already labelled with a position, gain one date about the same employment
                -- record — and it is a profile/agreement effective date, never an employment date
                -- (ADR-040 D7). See EmploymentTimelineSql.
                sched.scheduled_change_from AS scheduled_change_from
            FROM users u
            LEFT JOIN LATERAL (
                SELECT p.position
                FROM employee_profiles p
                WHERE p.employee_id = u.user_id
                  AND p.effective_from <= @today
                  AND (p.effective_to IS NULL OR p.effective_to > @today)
                ORDER BY p.effective_from DESC
                LIMIT 1
            ) ep ON TRUE
            """ + EmploymentTimelineSql.EarliestScheduledChangeLateral + """
            LEFT JOIN units un ON un.unit_id = u.unit_id
            WHERE u.user_id = ANY(@ids)
            """, conn);
        cmd.Parameters.AddWithValue("ids", ids.ToArray());
        // S142 / TASK-14203 — @today is the COPENHAGEN calendar day. It drives BOTH the
        // covering-today profile lateral and the spliced scheduled-change marker above: on the UTC
        // day a change effective from the Danish today would still read as scheduled for the FUTURE
        // for the first hours after Danish midnight.
        // (Deliberately paraphrased rather than naming the spliced constant: ScheduledChangeMarkerTests
        // counts that identifier's occurrences in this file as a source-level "no fourth copy" guard,
        // and a mention in prose is indistinguishable from a fourth splice to a text count.)
        // The roster's one date, passed in (PAT-028), not a second clock read.
        cmd.Parameters.AddWithValue("today", today);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var idOrd = reader.GetOrdinal("user_id");
        var nameOrd = reader.GetOrdinal("display_name");
        var posOrd = reader.GetOrdinal("position");
        var unitOrd = reader.GetOrdinal("unit_name");
        var schedOrd = reader.GetOrdinal("scheduled_change_from");
        while (await reader.ReadAsync(ct))
        {
            var userId = reader.GetString(idOrd);
            result[userId] = new ResolvedPersonRef(
                UserId: userId,
                DisplayName: reader.GetString(nameOrd),
                Position: reader.IsDBNull(posOrd) ? null : reader.GetString(posOrd),
                UnitName: reader.IsDBNull(unitOrd) ? null : reader.GetString(unitOrd),
                ScheduledChangeFrom: reader.IsDBNull(schedOrd) ? null : reader.GetFieldValue<DateOnly>(schedOrd));
        }
        return result;
    }

    /// <summary>Internal pre-classification roster row (S75-7500; S106 unit tag). Holds the joined
    /// fields before the R3 root/orphan pass folds in <c>isRoot</c>/<c>isOrphan</c>.</summary>
    private sealed record RosterRow(
        string EmployeeId,
        string DisplayName,
        string? Position,
        string? StructuralApproverId,
        OutgoingVikar? OutgoingVikar,
        Guid? UnitId,
        string? UnitName,
        IReadOnlyList<string> LeaderIds,
        long? PrimaryReportingLineVersion,
        DateOnly? ScheduledChangeFrom);

    /// <summary>
    /// Maps a raw <c>approval_periods.status</c> (or <c>null</c> = no closed period) to the
    /// R11a FE 3-state badge. See <see cref="GetPeriodStatusProjectionForTreeAsync"/>.
    /// </summary>
    internal static string ProjectStatus(string? rawStatus) => rawStatus switch
    {
        "APPROVED" => "APPROVED",
        "SUBMITTED" or "EMPLOYEE_APPROVED" => "SUBMITTED",
        // DRAFT, REJECTED, null (no closed period), and any unexpected value → OPEN.
        _ => "OPEN",
    };

    // ──────────────────────────────────────────────────────────────────────
    //  S74-7404 R11b — server-side person-search (read-only, paginated)
    // ──────────────────────────────────────────────────────────────────────

    /// <summary>
    /// S74-7404 R11b — the server-side person-search backing the approver/person picker (the
    /// prototype's client-side 60-cap is not the production answer at 2000+ employees). A REAL
    /// paginated DB query (a shared <c>matched</c> CTE feeding a scalar <c>COUNT(*)</c> total +
    /// the <c>LIMIT/OFFSET</c> page in one round-trip — NOT load-all-then-filter; the scalar count
    /// reports the true total even on a valid EMPTY trailing page, which a <c>COUNT(*) OVER()</c>
    /// window over the page rows would report as <c>0</c>). Each matched user carries their primary-org
    /// name (S110 / TASK-11001 removed the vestigial <c>enhedLabel</c> display field — the
    /// <c>employee_profiles.enhed_label</c> column was dropped in S103 and the field duplicated the org
    /// name). Read-only / additive.
    ///
    /// <list type="bullet">
    /// <item><description><b>Match:</b> case-insensitive substring on <c>display_name</c> OR
    /// <c>username</c> (ILIKE <c>%q%</c>). An empty/whitespace <paramref name="q"/> matches all
    /// (in-scope) users — the picker's initial page.</description></item>
    /// <item><description><b>Scope filter:</b> <paramref name="accessibleOrgIds"/> is the actor's
    /// RBAC org-scope as resolved by <c>OrgScopeValidator.GetAccessibleOrgsAsync</c> — a
    /// <c>null</c> value is the GLOBAL/GlobalAdmin "no filter" sentinel (unrestricted), an EMPTY
    /// list admits nobody (the no-scope/Employee case the endpoint already 403s), and otherwise
    /// only users whose <c>primary_org_id = ANY(...)</c> are returned.</description></item>
    /// <item><description><b>Self + descendant exclusion:</b> <paramref name="excludedUserIds"/>
    /// (self ∪ descendants, the caller computes via
    /// <c>ReportingLineRepository.GetDescendantIdsAsync</c> — the cycle-prevention mirror for the
    /// picker) are filtered out with <c>user_id &lt;&gt; ALL(...)</c>.</description></item>
    /// <item><description><b>Pagination:</b> stable ORDER BY display_name, user_id; LIMIT/OFFSET.
    /// <paramref name="total"/> is the full match count BEFORE the page slice.</description></item>
    /// </list>
    /// </summary>
    /// <param name="q">The (possibly empty) search term.</param>
    /// <param name="accessibleOrgIds"><c>null</c> ⇒ unrestricted (GLOBAL); otherwise the set of
    /// org_ids the actor may see.</param>
    /// <param name="excludedUserIds">User ids to exclude server-side (self + descendants).</param>
    /// <param name="limit">Page size (already clamped by the caller to a sane cap).</param>
    /// <param name="offset">Page offset (>= 0).</param>
    /// <param name="organisationId">S124 / TASK-12401 — OPTIONAL caller-supplied Organisation
    /// narrowing (the approver/vikar picker scopes itself to the SUBJECT's Organisation, because
    /// <c>ValidateSameOrganisationAsync</c> would reject any cross-Organisation edge anyway).
    /// <para><b>This NARROWS; it never WIDENS.</b> It is an ADDITIONAL conjunct alongside the
    /// <paramref name="accessibleOrgIds"/> RBAC predicate, never a replacement for it. Were it
    /// applied instead of the RBAC clause, a scoped LocalHR could pass a foreign org id and
    /// enumerate that Organisation's roster — a privilege escalation. The two predicates
    /// INTERSECT, so a foreign id simply yields an empty result (and deliberately NOT a 403,
    /// which would turn the parameter into an org-existence oracle).</para>
    /// <c>null</c> ⇒ no narrowing (the pre-S124 behaviour, byte-identical for every caller that
    /// omits it).</param>
    public async Task<(IReadOnlyList<PersonSearchHit> Items, int Total)> SearchPeopleAsync(
        string q,
        IReadOnlyList<string>? accessibleOrgIds,
        IReadOnlyCollection<string> excludedUserIds,
        int limit,
        int offset,
        string? organisationId = null,
        CancellationToken ct = default)
    {
        // GLOBAL (null) = no org filter; empty list = admit nobody.
        var unrestricted = accessibleOrgIds is null;
        if (!unrestricted && accessibleOrgIds!.Count == 0)
            return (Array.Empty<PersonSearchHit>(), 0);

        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);

        var term = (q ?? string.Empty).Trim();
        var pattern = "%" + EscapeLike(term) + "%";

        // One round-trip, ONE statement, three CTEs. The filter is written ONCE (`matched`) and
        // feeds BOTH the total (`total`, an always-one-row COUNT) and the page slice (`page`,
        // LIMIT/OFFSET). The final SELECT does `total LEFT JOIN page ON TRUE`, so:
        //   • when the page has rows → one result row per page row, each carrying total_count;
        //   • when the page is EMPTY (a valid trailing page, offset >= total) → the LEFT JOIN
        //     keeps the single `total` row with NULL page columns, so the true count STILL comes
        //     back (user_id is NULL → the reader skips it as a non-item row).
        // This is what the old `COUNT(*) OVER()` window could not do: that window was attached to
        // the page rows, so an empty trailing page returned NO row and total wrongly read as 0.
        // The org-scope and exclusion predicates are bound parameters (a NULL accessibleOrgIds
        // skips the org clause). The org/profile joins live in `page` so they cost nothing for the
        // count, and the whole thing is ONE logical operation (no load-all-then-filter).
        await using var cmd = new NpgsqlCommand(
            """
            WITH matched AS (
                SELECT u.user_id, u.display_name, u.primary_org_id
                FROM users u
                WHERE u.is_active = TRUE
                  AND (@term = '' OR u.display_name ILIKE @pattern ESCAPE '\' OR u.username ILIKE @pattern ESCAPE '\')
                  AND (@unrestricted OR u.primary_org_id = ANY(@orgIds))
                  -- S124 / TASK-12401: the caller-supplied Organisation narrowing. A SEPARATE
                  -- conjunct, deliberately NOT folded into the RBAC line above: the two must
                  -- INTERSECT. A foreign @orgId therefore yields nothing instead of that org's
                  -- roster. Keeping them as distinct AND-ed lines makes the intersection visible
                  -- at review, so a later edit cannot collapse them into an either/or by accident.
                  AND (@orgId IS NULL OR u.primary_org_id = @orgId)
                  AND (cardinality(@excludedIds) = 0 OR u.user_id <> ALL(@excludedIds))
            ),
            total AS (
                SELECT COUNT(*) AS total_count FROM matched
            ),
            page AS (
                SELECT
                    m.user_id,
                    m.display_name,
                    o.org_name        AS primary_org_name
                FROM matched m
                JOIN organizations o ON o.org_id = m.primary_org_id
                ORDER BY m.display_name, m.user_id
                LIMIT @limit OFFSET @offset
            )
            SELECT
                t.total_count        AS total_count,
                p.user_id            AS user_id,
                p.display_name       AS display_name,
                p.primary_org_name   AS primary_org_name
            FROM total t
            LEFT JOIN page p ON TRUE
            ORDER BY p.display_name, p.user_id
            """, conn);
        cmd.Parameters.AddWithValue("term", term);
        cmd.Parameters.AddWithValue("pattern", pattern);
        cmd.Parameters.AddWithValue("unrestricted", unrestricted);
        cmd.Parameters.AddWithValue("orgIds", (object?)accessibleOrgIds?.ToArray() ?? Array.Empty<string>());
        // NpgsqlDbType is explicit here: AddWithValue(DBNull.Value) cannot infer a type for a
        // parameter that only ever appears in an `IS NULL` / `= text` comparison.
        cmd.Parameters.Add(new NpgsqlParameter("orgId", NpgsqlTypes.NpgsqlDbType.Text)
        {
            Value = string.IsNullOrWhiteSpace(organisationId) ? DBNull.Value : organisationId,
        });
        cmd.Parameters.AddWithValue("excludedIds", excludedUserIds.ToArray());
        cmd.Parameters.AddWithValue("limit", limit);
        cmd.Parameters.AddWithValue("offset", offset);

        // ONE result set: every row carries total_count; a row with a NULL user_id is the
        // empty-page sentinel (the `total LEFT JOIN page ON TRUE` row that survives when the page
        // slice is empty) — read its total but DON'T add it as an item.
        var items = new List<PersonSearchHit>();
        var total = 0;
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var totalOrd = reader.GetOrdinal("total_count");
        var userOrd = reader.GetOrdinal("user_id");
        while (await reader.ReadAsync(ct))
        {
            total = (int)reader.GetInt64(totalOrd); // identical on every row
            if (reader.IsDBNull(userOrd))
                continue; // the empty-page sentinel row — total only, no item.
            items.Add(new PersonSearchHit(
                UserId: reader.GetString(userOrd),
                DisplayName: reader.GetString(reader.GetOrdinal("display_name")),
                PrimaryOrgName: reader.GetString(reader.GetOrdinal("primary_org_name"))));
        }
        return (items, total);
    }

    /// <summary>
    /// S106 / TASK-10603 — the scope-bounded people SEARCH for the merged-admin overlay's MEDARBEJDERE
    /// section. A SIBLING of <see cref="SearchPeopleAsync"/> (NEW method — the existing roster/picker
    /// reads are untouched) that ADDS (a) an <c>email</c> match arm and (b) the as-of-today
    /// <c>employee_profiles.position</c> (S141 / TASK-14102 B1 — it read the open row until
    /// Increment 4 made that a possibly-not-yet-effective row)
    /// + the person's <c>unit_id</c> + <c>primary_org_id</c> so the
    /// endpoint can build the overlay's unit/Organisation PATH + the home-unit name. Case-insensitive
    /// substring (ILIKE <c>%q%</c>) on <c>display_name</c> OR <c>username</c> OR <c>email</c>; an
    /// empty/whitespace <paramref name="q"/> matches ALL in-scope people (mirrors
    /// <see cref="SearchPeopleAsync"/>). ACTIVE users only.
    ///
    /// <para><b>Scope (the SAME admission as SearchPeopleAsync + the forest):</b>
    /// <paramref name="accessibleOrgIds"/> is the actor's accessible-org set —
    /// <c>null</c> = GLOBAL/unrestricted, EMPTY = admit nobody, otherwise
    /// <c>primary_org_id = ANY(...)</c>. A scoped HR gets NO cross-Organisation people (D5: the person
    /// is admitted by their Organisation, never by a unit).</para>
    ///
    /// <para>One round-trip / one statement / three CTEs (matched → total → page) so the count is exact
    /// even on an empty trailing page (the SearchPeopleAsync pattern — a NULL <c>user_id</c> row is the
    /// count-only sentinel).</para>
    /// </summary>
    public async Task<(IReadOnlyList<OverlayPersonRow> Items, int Total)> SearchPeopleForOverlayAsync(
        string q,
        IReadOnlyList<string>? accessibleOrgIds,
        int limit,
        int offset,
        CancellationToken ct = default)
    {
        var unrestricted = accessibleOrgIds is null;
        if (!unrestricted && accessibleOrgIds!.Count == 0)
            return (Array.Empty<OverlayPersonRow>(), 0);

        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);

        var term = (q ?? string.Empty).Trim();
        var pattern = "%" + EscapeLike(term) + "%";

        await using var cmd = new NpgsqlCommand(
            """
            WITH matched AS (
                SELECT u.user_id, u.display_name, u.unit_id, u.primary_org_id
                FROM users u
                WHERE u.is_active = TRUE
                  AND (@term = ''
                       OR u.display_name ILIKE @pattern ESCAPE '\'
                       OR u.username ILIKE @pattern ESCAPE '\'
                       OR (u.email IS NOT NULL AND u.email ILIKE @pattern ESCAPE '\'))
                  AND (@unrestricted OR u.primary_org_id = ANY(@orgIds))
            ),
            total AS (
                SELECT COUNT(*) AS total_count FROM matched
            ),
            page AS (
                SELECT
                    u.user_id,
                    u.display_name,
                    u.unit_id,
                    u.primary_org_id,
                    ep.position AS position,
                    -- S141 / TASK-14116 (B0): the heads-up that a change is already dated ahead for
                    -- this person. NULL = nothing scheduled. The lateral AGGREGATES (MIN), so it
                    -- returns exactly one row per matched person BY CONSTRUCTION — which is the
                    -- property this query in particular needs, because `total` above is counted
                    -- BEFORE this join and a fan-out here would ship more rows than the count that
                    -- travels with them. See EmploymentTimelineSql for the rule and the reasoning.
                    sched.scheduled_change_from AS scheduled_change_from
                -- The matched row is aliased `u` (not `m`) because the shared scheduled-change
                -- fragment spliced below correlates on `u.user_id`. It has to: CA2100 is a build
                -- ERROR here, so the SQL must be a compile-time constant and the alias cannot be
                -- passed in. Renaming the alias is the cost of having ONE definition of "scheduled"
                -- rather than three that can drift apart. The rows are users rows, so `u` reads true.
                FROM matched u
                -- S141 / TASK-14102 (B1): the profile row COVERING TODAY, not the open row. Under
                -- future-dating the open row can be a change that has not started, so search would
                -- have labelled people with a job title they do not yet hold. LATERAL … LIMIT 1
                -- because the as-of-today predicate has no unique index behind it and this join sits
                -- inside a PAGED query — a fan-out here would corrupt the page AND disagree with the
                -- `total` CTE, which is computed before the join.
                LEFT JOIN LATERAL (
                    SELECT p.position
                    FROM employee_profiles p
                    WHERE p.employee_id = u.user_id
                      AND p.effective_from <= @today
                      AND (p.effective_to IS NULL OR p.effective_to > @today)
                    ORDER BY p.effective_from DESC
                    LIMIT 1
                ) ep ON TRUE
            """ + EmploymentTimelineSql.EarliestScheduledChangeLateral + """
                ORDER BY u.display_name, u.user_id
                LIMIT @limit OFFSET @offset
            )
            SELECT
                t.total_count           AS total_count,
                p.user_id               AS user_id,
                p.display_name          AS display_name,
                p.position              AS position,
                p.unit_id               AS unit_id,
                p.primary_org_id        AS primary_org_id,
                p.scheduled_change_from AS scheduled_change_from
            FROM total t
            LEFT JOIN page p ON TRUE
            ORDER BY p.display_name, p.user_id
            """, conn);
        cmd.Parameters.AddWithValue("term", term);
        cmd.Parameters.AddWithValue("pattern", pattern);
        cmd.Parameters.AddWithValue("unrestricted", unrestricted);
        cmd.Parameters.AddWithValue("orgIds", (object?)accessibleOrgIds?.ToArray() ?? Array.Empty<string>());
        cmd.Parameters.AddWithValue("limit", limit);
        cmd.Parameters.AddWithValue("offset", offset);
        // S142 / TASK-14203 — the COPENHAGEN calendar day, same lateral, same reason as the person
        // search above; the overlay must not disagree with the roster about what is "scheduled".
        cmd.Parameters.AddWithValue(
            "today", CopenhagenBusinessDate.Today(_timeProvider));

        var items = new List<OverlayPersonRow>();
        var total = 0;
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var totalOrd = reader.GetOrdinal("total_count");
        var userOrd = reader.GetOrdinal("user_id");
        var posOrd = reader.GetOrdinal("position");
        var unitOrd = reader.GetOrdinal("unit_id");
        var orgOrd = reader.GetOrdinal("primary_org_id");
        var schedOrd = reader.GetOrdinal("scheduled_change_from");
        while (await reader.ReadAsync(ct))
        {
            total = (int)reader.GetInt64(totalOrd); // identical on every row
            if (reader.IsDBNull(userOrd))
                continue; // the empty-page sentinel row — total only, no item.
            items.Add(new OverlayPersonRow(
                UserId: reader.GetString(userOrd),
                DisplayName: reader.GetString(reader.GetOrdinal("display_name")),
                Position: reader.IsDBNull(posOrd) ? null : reader.GetString(posOrd),
                UnitId: reader.IsDBNull(unitOrd) ? null : reader.GetGuid(unitOrd),
                PrimaryOrgId: reader.GetString(orgOrd),
                // S141 / TASK-14116 (B0) — NULL = no change scheduled for this person. The sentinel
                // row is skipped above, so this is only ever read on a real hit.
                ScheduledChangeFrom: reader.IsDBNull(schedOrd) ? null : reader.GetFieldValue<DateOnly>(schedOrd)));
        }
        return (items, total);
    }

    /// <summary>
    /// Escapes the LIKE/ILIKE wildcard metacharacters (<c>\</c>, <c>%</c>, <c>_</c>) in a raw
    /// user-supplied search term so they are matched literally (the query uses
    /// <c>ESCAPE '\'</c>). Without this, a user typing <c>%</c> or <c>_</c> would inject a
    /// wildcard into the pattern.
    /// </summary>
    private static string EscapeLike(string raw) => raw
        .Replace("\\", "\\\\")
        .Replace("%", "\\%")
        .Replace("_", "\\_");

    /// <summary>
    /// Self-managed overload of <see cref="CreateAsync(NpgsqlConnection, NpgsqlTransaction, ApprovalPeriod, CancellationToken)"/>:
    /// opens its own connection (no transaction). For atomic outbox + audit + state mutation
    /// (ADR-018 D3) call the in-transaction sibling.
    /// </summary>
    public async Task<Guid> CreateAsync(ApprovalPeriod period, CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        var periodId = Guid.NewGuid();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO approval_periods (period_id, employee_id, org_id, period_start, period_end, period_type, status, agreement_code, ok_version)
            VALUES (@periodId, @employeeId, @orgId, @periodStart, @periodEnd, @periodType, @status, @agreementCode, @okVersion)
            """, conn);
        cmd.Parameters.AddWithValue("periodId", periodId);
        cmd.Parameters.AddWithValue("employeeId", period.EmployeeId);
        cmd.Parameters.AddWithValue("orgId", period.OrgId);
        cmd.Parameters.AddWithValue("periodStart", period.PeriodStart);
        cmd.Parameters.AddWithValue("periodEnd", period.PeriodEnd);
        cmd.Parameters.AddWithValue("periodType", period.PeriodType);
        cmd.Parameters.AddWithValue("status", period.Status);
        cmd.Parameters.AddWithValue("agreementCode", period.AgreementCode);
        cmd.Parameters.AddWithValue("okVersion", period.OkVersion);
        await cmd.ExecuteNonQueryAsync(ct);
        return periodId;
    }

    /// <summary>
    /// In-transaction sibling overload of
    /// <see cref="CreateAsync(ApprovalPeriod, CancellationToken)"/>. Reuses the caller-supplied
    /// <paramref name="conn"/> + <paramref name="tx"/> so the caller can extend the same
    /// transaction across audit + outbox writes (ADR-018 D3 transactional-outbox contract).
    /// The caller commits or rolls back; this method does NOT.
    /// </summary>
    public async Task<Guid> CreateAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        ApprovalPeriod period, CancellationToken ct = default)
    {
        var periodId = Guid.NewGuid();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO approval_periods (period_id, employee_id, org_id, period_start, period_end, period_type, status, agreement_code, ok_version)
            VALUES (@periodId, @employeeId, @orgId, @periodStart, @periodEnd, @periodType, @status, @agreementCode, @okVersion)
            """, conn, tx);
        cmd.Parameters.AddWithValue("periodId", periodId);
        cmd.Parameters.AddWithValue("employeeId", period.EmployeeId);
        cmd.Parameters.AddWithValue("orgId", period.OrgId);
        cmd.Parameters.AddWithValue("periodStart", period.PeriodStart);
        cmd.Parameters.AddWithValue("periodEnd", period.PeriodEnd);
        cmd.Parameters.AddWithValue("periodType", period.PeriodType);
        cmd.Parameters.AddWithValue("status", period.Status);
        cmd.Parameters.AddWithValue("agreementCode", period.AgreementCode);
        cmd.Parameters.AddWithValue("okVersion", period.OkVersion);
        await cmd.ExecuteNonQueryAsync(ct);
        return periodId;
    }

    /// <summary>
    /// S127 / TASK-12702 — the RACE-SAFE create. Inserts the period with
    /// <c>ON CONFLICT (employee_id, period_start, period_end) DO NOTHING RETURNING period_id</c>
    /// and returns the new id on a first write, or <c>null</c> when a concurrent transaction already
    /// committed a row on that natural key. The conflict target is the exact UNIQUE constraint
    /// declared on the table (<c>docker/postgres/init.sql:892</c>).
    ///
    /// <para>
    /// <b>Why the existing <see cref="CreateAsync(NpgsqlConnection, NpgsqlTransaction, ApprovalPeriod, CancellationToken)"/>
    /// cannot serve.</b> Both <c>CreateAsync</c> overloads are plain INSERTs that return the
    /// CLIENT-generated <see cref="Guid.NewGuid"/> — a value that exists whether or not the row was
    /// written. "No id means someone else won" is structurally inexpressible through them.
    /// <paramref name="period"/>'s own <c>PeriodId</c> is ignored here for the same reason it is
    /// ignored by <c>CreateAsync</c>: the id is minted by this call.
    /// </para>
    ///
    /// <para>
    /// <b>Why <c>ON CONFLICT DO NOTHING</c> and not <c>catch (PostgresException 23505)</c>.</b> A
    /// unique-violation ABORTS the PostgreSQL transaction: every subsequent statement fails with
    /// 25P02 until rollback. The send command must keep working in the same transaction after losing
    /// the race (it re-reads by natural key and takes the transition arm), so the conflict must never
    /// raise. This is asserted directly — the AC-7c test issues further database work on the same
    /// transaction after the conflicting call and requires it to succeed.
    /// </para>
    ///
    /// <para>
    /// Mirrors the proven shape at
    /// <c>StatsTid.Integrations.Payroll/Services/PayrollExportService.cs:278-312</c>. The caller
    /// commits or rolls back; this method does NOT.
    /// </para>
    /// </summary>
    /// <returns>The newly written <c>period_id</c>, or <c>null</c> when the natural key already existed.</returns>
    public async Task<Guid?> TryCreateIfAbsentAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        ApprovalPeriod period, CancellationToken ct = default)
    {
        var periodId = Guid.NewGuid();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO approval_periods (period_id, employee_id, org_id, period_start, period_end, period_type, status, agreement_code, ok_version)
            VALUES (@periodId, @employeeId, @orgId, @periodStart, @periodEnd, @periodType, @status, @agreementCode, @okVersion)
            ON CONFLICT (employee_id, period_start, period_end) DO NOTHING
            RETURNING period_id
            """, conn, tx);
        cmd.Parameters.AddWithValue("periodId", periodId);
        cmd.Parameters.AddWithValue("employeeId", period.EmployeeId);
        cmd.Parameters.AddWithValue("orgId", period.OrgId);
        cmd.Parameters.AddWithValue("periodStart", period.PeriodStart);
        cmd.Parameters.AddWithValue("periodEnd", period.PeriodEnd);
        cmd.Parameters.AddWithValue("periodType", period.PeriodType);
        cmd.Parameters.AddWithValue("status", period.Status);
        cmd.Parameters.AddWithValue("agreementCode", period.AgreementCode);
        cmd.Parameters.AddWithValue("okVersion", period.OkVersion);

        var result = await cmd.ExecuteScalarAsync(ct);
        return result is null or DBNull ? null : (Guid)result;
    }

    /// <summary>
    /// <b>Test-only.</b> No production code calls either overload. It writes any status
    /// unconditionally: no source-state guard and none of the four-eyes refusal that
    /// <see cref="TryUpdateStatusConditionalAsync"/> adds for APPROVED and REJECTED, nor the
    /// departed checks the endpoints run before it. Production transitions go through
    /// <see cref="TryUpdateStatusConditionalAsync"/>. Kept for tests that seed a status.
    /// </summary>
    public async Task UpdateStatusAsync(
        Guid periodId, string status, string? actorId = null,
        string? rejectionReason = null,
        string? designatedApproverId = null, string? approvalMethod = null,
        CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = BuildUpdateStatusCommand(conn, null, periodId, status, actorId, rejectionReason, designatedApproverId, approvalMethod);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// In-transaction sibling overload of <see cref="UpdateStatusAsync(Guid, string, string?, string?, string?, string?, CancellationToken)"/>.
    /// Test-only, as above.
    /// </summary>
    public async Task UpdateStatusAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        Guid periodId, string status, string? actorId = null,
        string? rejectionReason = null,
        string? designatedApproverId = null, string? approvalMethod = null,
        CancellationToken ct = default)
    {
        await using var cmd = BuildUpdateStatusCommand(conn, tx, periodId, status, actorId, rejectionReason, designatedApproverId, approvalMethod);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// S78 R2 — the CONDITIONAL in-tx status transition. Identical to the in-tx
    /// <see cref="UpdateStatusAsync(NpgsqlConnection, NpgsqlTransaction, Guid, string, string?, string?, string?, string?, CancellationToken)"/>
    /// overload but the UPDATE additionally guards <c>status = ANY(allowedSourceStates)</c>, so it ONLY
    /// transitions a row that is still in an expected source state.
    ///
    /// <para>
    /// <b>S78 BLOCKER 1 — the locked-in previous status.</b> The UPDATE captures the row's pre-update
    /// status ATOMICALLY (a <c>FROM (SELECT status … FOR UPDATE)</c> snapshot + <c>RETURNING</c>), so the
    /// caller records the status that was actually present at the moment the conditional UPDATE committed —
    /// NOT a stale pre-tx read that a concurrent committed transition may have already moved past. The
    /// returned value is:
    /// <list type="bullet">
    /// <item><description>the transition (<see cref="ApprovalStatusTransition"/>) with the <b>old status
    /// string</b> (e.g. <c>"SUBMITTED"</c>, <c>"APPROVED"</c>) when
    /// the transition won the race (exactly one row matched the allowed source set); the caller uses THIS
    /// for the audit <c>previous_status</c> / the event <c>PreviousStatus</c> — accurate even when a
    /// concurrent transition committed between the pre-tx read and the locked UPDATE;</description></item>
    /// <item><description><c>null</c> when a concurrent transaction already moved the row out of every
    /// allowed source state (0 rows — the loser of a double-transition; the caller returns a clean 409).</description></item>
    /// </list>
    /// This MUST be the FIRST mutation in the action tx so a <c>null</c> (0-row) result short-circuits
    /// with NO FallbackTraversalWarning enqueue, NO audit row, and NO action outbox event written.
    /// </para>
    ///
    /// <para>
    /// <b>S147 / TASK-14704 (SEC-053) — four-eyes on the manager signatures.</b> When
    /// <paramref name="status"/> is <c>APPROVED</c> or <c>REJECTED</c> the statement also refuses a row
    /// whose sender (<c>COALESCE(employee_approved_by, submitted_by)</c>) is <paramref name="actorId"/>,
    /// so <c>null</c> then means "source state moved" OR "the actor sent this month". In that form the
    /// row stays locked to the end of the transaction even when refused, so the caller tells the two
    /// apart by re-reading the row in the same transaction. Every other target status keeps the
    /// statement it had.
    /// </para>
    ///
    /// <para>
    /// <b>The version is not judged here.</b> A caller acting on an <c>If-Match</c> version (approve,
    /// reject, reopen) compares it with <see cref="ApprovalStatusTransition.PreviousVersion"/> afterwards
    /// and rolls back when they differ, so an old version is refused last, after the status and the
    /// four-eyes rule (QUAL-309). The comparison is safe because the row stays locked until then.
    /// </para>
    /// </summary>
    public async Task<ApprovalStatusTransition?> TryUpdateStatusConditionalAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        Guid periodId, string status, IReadOnlyList<string> allowedSourceStates, string? actorId = null,
        string? rejectionReason = null,
        string? designatedApproverId = null, string? approvalMethod = null,
        CancellationToken ct = default)
    {
        await using var cmd = BuildUpdateStatusCommand(
            conn, tx, periodId, status, actorId, rejectionReason, designatedApproverId, approvalMethod,
            allowedSourceStates);
        // The conditional form RETURNs the captured pre-update status and version (BLOCKER 1) and
        // the row's new version. A NULL status or no row means 0 rows matched the allowed source set →
        // the caller returns a clean 409 (for APPROVED /
        // REJECTED: or the four-eyes predicate refused the row — the caller re-reads to tell which).
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) && !await reader.IsDBNullAsync(0, ct)
            ? new ApprovalStatusTransition(reader.GetString(0), reader.GetInt64(1), reader.GetInt64(2))
            : null;
    }

    private static NpgsqlCommand BuildUpdateStatusCommand(
        NpgsqlConnection conn, NpgsqlTransaction? tx,
        Guid periodId, string status, string? actorId, string? rejectionReason,
        string? designatedApproverId = null, string? approvalMethod = null,
        IReadOnlyList<string>? allowedSourceStates = null)
    {
        var conditional = allowedSourceStates is { Count: > 0 };

        // The SET clause per target status (the WHERE/RETURNING shape is appended below). The
        // CONDITIONAL path (S78 R2 + BLOCKER 1) aliases the target table as `t`, joins a
        // `FROM (SELECT status … FOR UPDATE)` snapshot of the row's PRE-update status, guards on the
        // allowed source set, and RETURNs that snapshotted old status — so the caller records the
        // status that was actually present at the locked UPDATE, not a stale pre-tx read.
        // Every shape adds 1 to the version, and no other statement does: a status change is what makes
        // the month a new one to whoever is looking at it (QUAL-309).
        var setClause = status switch
        {
            "SUBMITTED" => "status = 'SUBMITTED', submitted_at = NOW(), submitted_by = @actorId",
            "EMPLOYEE_APPROVED" => "status = 'EMPLOYEE_APPROVED', employee_approved_at = NOW(), employee_approved_by = @actorId",
            "APPROVED" => "status = 'APPROVED', approved_by = @actorId, approved_at = NOW(), designated_approver_id = @designatedApproverId, approval_method = @approvalMethod",
            "REJECTED" => "status = 'REJECTED', approved_by = @actorId, approved_at = NOW(), rejection_reason = @rejectionReason, designated_approver_id = @designatedApproverId, approval_method = @approvalMethod",
            "DRAFT" => "status = 'DRAFT', submitted_at = NULL, submitted_by = NULL, approved_by = NULL, approved_at = NULL, rejection_reason = NULL, employee_approved_at = NULL, employee_approved_by = NULL",
            _ => throw new ArgumentException($"Invalid status: {status}")
        };

        NpgsqlCommand cmd;
        if (conditional && (status is "APPROVED" or "REJECTED"))
        {
            // S147 / TASK-14704 (SEC-053, owner ruling OQ-1 = (a): strict four-eyes) — the two MANAGER
            // SIGNATURES (approve, reject) additionally refuse a row whose SENDER is the actor:
            // `COALESCE(t.employee_approved_by, t.submitted_by) IS DISTINCT FROM @actorId`, the same
            // expression ApprovalSenderGuard mirrors at the endpoint. It is evaluated on the row the
            // UPDATE actually writes (under READ COMMITTED a concurrently-changed row is re-checked on
            // its newest version before the write), so a month reopened and re-sent by this actor
            // between the endpoint's early check and this statement is refused here and never updated.
            //
            // The shape differs from the plain conditional form below in one respect, for the caller's
            // sake: the status snapshot is a MATERIALIZED CTE the outer SELECT always reads, so the row
            // is locked FOR UPDATE to the end of the transaction EVEN WHEN the UPDATE refuses it. (In the
            // plain form the snapshot sits on one side of a join and is not read when the target row is
            // filtered out, so a refusal there may take no lock.) The caller (approve / reject) can
            // therefore re-read the row in the same transaction and tell the four-eyes refusal (403)
            // from the source-state loser (409) against exactly the row it was refused on. The returned
            // row holds the snapshotted old status and version and the new version when the row was updated,
            // NULLs when it was refused for either reason; no row at all when the period does not exist.
            //
            // Its own command construction rather than a third value of the shared `sql` below:
            // CA2100 (a build error here) proves a command text constant by tracking the set of
            // literals it can hold, and that set is bounded. The two existing shapes already fill it
            // (five SET clauses each); a third branch on the same variable overflowed it.
            var signatureSql = $"""
                WITH prev AS MATERIALIZED (
                    SELECT status AS old_status, version AS old_version FROM approval_periods WHERE period_id = @periodId FOR UPDATE
                ), upd AS (
                    UPDATE approval_periods AS t
                    SET version = t.version + 1, {setClause}
                    FROM prev
                    WHERE t.period_id = @periodId AND t.status = ANY(@allowedSourceStates)
                      AND COALESCE(t.employee_approved_by, t.submitted_by) IS DISTINCT FROM @actorId
                    RETURNING prev.old_status, prev.old_version, t.version
                )
                SELECT upd.old_status, upd.old_version, upd.version FROM prev LEFT JOIN upd ON TRUE
                """;
            cmd = tx is null ? new NpgsqlCommand(signatureSql, conn) : new NpgsqlCommand(signatureSql, conn, tx);
        }
        else
        {
            string sql;
            if (conditional)
            {
                // BLOCKER 1: snapshot the pre-update status in-statement (FOR UPDATE row-locks it before
                // SET applies) and RETURN it, with the version before and after. The outer WHERE re-guards
                // the same period AND the allowed
                // source set, so a row already moved out of the allowed states matches 0 rows → no row
                // returned → the caller treats null as the 409 loser. `status = ANY(@allowedSourceStates)`
                // is a bound parameter (the set is data, not interpolated SQL).
                sql = $"""
                    UPDATE approval_periods AS t
                    SET version = t.version + 1, {setClause}
                    FROM (SELECT status AS old_status, version AS old_version FROM approval_periods WHERE period_id = @periodId FOR UPDATE) AS prev
                    WHERE t.period_id = @periodId AND t.status = ANY(@allowedSourceStates)
                    RETURNING prev.old_status, prev.old_version, t.version
                    """;
            }
            else
            {
                // The UNCONDITIONAL path (UpdateStatusAsync, test-only): no RETURNING, ExecuteNonQuery.
                sql = $"UPDATE approval_periods SET version = version + 1, {setClause} WHERE period_id = @periodId";
            }

            cmd = tx is null ? new NpgsqlCommand(sql, conn) : new NpgsqlCommand(sql, conn, tx);
        }
        cmd.Parameters.AddWithValue("periodId", periodId);
        cmd.Parameters.AddWithValue("actorId", (object?)actorId ?? DBNull.Value);
        if (status == "REJECTED")
            cmd.Parameters.AddWithValue("rejectionReason", (object?)rejectionReason ?? DBNull.Value);
        if (status is "APPROVED" or "REJECTED")
        {
            cmd.Parameters.AddWithValue("designatedApproverId", (object?)designatedApproverId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("approvalMethod", (object?)approvalMethod ?? DBNull.Value);
        }
        if (conditional)
            cmd.Parameters.AddWithValue("allowedSourceStates", allowedSourceStates!.ToArray());
        return cmd;
    }

    /// <summary>
    /// S127 / TASK-12702 — the send command's FOLLOW-UP UPDATE. Stamps the send act
    /// (<c>submitted_at</c> = <c>NOW()</c>, <c>submitted_by</c>) together with the three
    /// SERVER-RESOLVED dimensions (<c>org_id</c>, <c>agreement_code</c>, <c>ok_version</c>) on a row
    /// already identified by <paramref name="periodId"/>. Both send adapters run it, so a re-send
    /// after a reopen re-stamps, and a legacy row carrying wrong caller-supplied dimensions is
    /// corrected in place.
    ///
    /// <para>
    /// <b>Why this is a SEPARATE statement and not another branch of
    /// <c>BuildUpdateStatusCommand</c>'s <c>status switch</c>.</b> That switch is load-bearing in two
    /// directions: its <c>EMPLOYEE_APPROVED</c> branch deliberately does NOT touch
    /// <c>submitted_at</c>, and its <c>DRAFT</c> branch NULLs it. That pairing is exactly what makes a
    /// reopened month's null-submitted state reachable. Folding the stamp into the switch would
    /// destroy the reopen semantics to gain nothing; a second statement leaves the switch untouched.
    /// </para>
    ///
    /// <para>
    /// <b>The version is left alone:</b> the transition before it has already raised it for this send.
    /// </para>
    ///
    /// <para>
    /// <b>No source-state guard, and that is safe — not an omission.</b> The caller runs this
    /// IMMEDIATELY after
    /// <see cref="TryUpdateStatusConditionalAsync"/> returned a non-null previous status, in the SAME
    /// transaction. That statement both takes <c>FOR UPDATE</c> in its subselect and row-locks via its
    /// own UPDATE, and PostgreSQL holds row locks to END OF TRANSACTION. So between the guarded
    /// transition and this statement no other transaction can modify the row: re-asserting the source
    /// state here could not fail, and would only add a second way to be wrong. Ordering is the
    /// contract — calling this WITHOUT a preceding successful conditional transition in the same
    /// transaction is a misuse.
    /// </para>
    ///
    /// <para>
    /// In-transaction only, by design: there is no self-managed overload, because a self-managed
    /// connection could not inherit the row lock that makes the missing guard safe. The caller
    /// commits or rolls back; this method does NOT.
    /// </para>
    /// </summary>
    public async Task StampSendAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        Guid periodId, string actorId, string orgId, string agreementCode, string okVersion,
        CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            """
            UPDATE approval_periods
               SET submitted_at = NOW(), submitted_by = @actorId,
                   org_id = @orgId, agreement_code = @agreementCode, ok_version = @okVersion
             WHERE period_id = @periodId
            """, conn, tx);
        cmd.Parameters.AddWithValue("periodId", periodId);
        cmd.Parameters.AddWithValue("actorId", actorId);
        cmd.Parameters.AddWithValue("orgId", orgId);
        cmd.Parameters.AddWithValue("agreementCode", agreementCode);
        cmd.Parameters.AddWithValue("okVersion", okVersion);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Updates the employee/manager deadlines within the caller-supplied <paramref name="conn"/>
    /// + <paramref name="tx"/> (ADR-018 D3 transactional-outbox contract). The caller commits
    /// or rolls back; this method does NOT.
    /// </summary>
    public async Task UpdateDeadlinesAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        Guid periodId, DateOnly? employeeDeadline, DateOnly? managerDeadline, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            "UPDATE approval_periods SET employee_deadline = @employeeDeadline, manager_deadline = @managerDeadline WHERE period_id = @periodId",
            conn, tx);
        cmd.Parameters.AddWithValue("periodId", periodId);
        cmd.Parameters.AddWithValue("employeeDeadline", (object?)employeeDeadline ?? DBNull.Value);
        cmd.Parameters.AddWithValue("managerDeadline", (object?)managerDeadline ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Appends an approval-audit row within the caller-supplied <paramref name="conn"/> +
    /// <paramref name="tx"/> so the audit write is atomic with the business mutation + outbox
    /// event (ADR-018 D3 transactional-outbox contract). The caller commits or rolls back;
    /// this method does NOT. <paramref name="versionBefore"/> and <paramref name="versionAfter"/> are the
    /// month's versions around the action, read from the locked row (ADR-019 D8); a first send has no
    /// version before.
    /// </summary>
    public async Task AppendAuditAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        Guid periodId, string action, string actorId, string actorRole,
        long? versionBefore, long versionAfter,
        string? comment = null, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO approval_audit
                (period_id, action, actor_id, actor_role, comment, version_before, version_after)
            VALUES (@periodId, @action, @actorId, @actorRole, @comment, @versionBefore, @versionAfter)
            """, conn, tx);
        cmd.Parameters.AddWithValue("periodId", periodId);
        cmd.Parameters.AddWithValue("action", action);
        cmd.Parameters.AddWithValue("actorId", actorId);
        cmd.Parameters.AddWithValue("actorRole", actorRole);
        cmd.Parameters.AddWithValue("comment", (object?)comment ?? DBNull.Value);
        cmd.Parameters.Add(new NpgsqlParameter("versionBefore", NpgsqlDbType.Bigint)
            { Value = (object?)versionBefore ?? DBNull.Value });
        cmd.Parameters.AddWithValue("versionAfter", versionAfter);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<IReadOnlyList<ApprovalPeriod>> ReadPeriodsAsync(NpgsqlCommand cmd, CancellationToken ct)
    {
        var periods = new List<ApprovalPeriod>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            periods.Add(ReadPeriod(reader));
        return periods;
    }

    private static ApprovalPeriod ReadPeriod(NpgsqlDataReader reader) => new()
    {
        PeriodId = reader.GetGuid(reader.GetOrdinal("period_id")),
        EmployeeId = reader.GetString(reader.GetOrdinal("employee_id")),
        OrgId = reader.GetString(reader.GetOrdinal("org_id")),
        PeriodStart = DateOnly.FromDateTime(reader.GetDateTime(reader.GetOrdinal("period_start"))),
        PeriodEnd = DateOnly.FromDateTime(reader.GetDateTime(reader.GetOrdinal("period_end"))),
        PeriodType = reader.GetString(reader.GetOrdinal("period_type")),
        Status = reader.GetString(reader.GetOrdinal("status")),
        SubmittedAt = reader.IsDBNull(reader.GetOrdinal("submitted_at")) ? null : reader.GetDateTime(reader.GetOrdinal("submitted_at")),
        SubmittedBy = reader.IsDBNull(reader.GetOrdinal("submitted_by")) ? null : reader.GetString(reader.GetOrdinal("submitted_by")),
        ApprovedBy = reader.IsDBNull(reader.GetOrdinal("approved_by")) ? null : reader.GetString(reader.GetOrdinal("approved_by")),
        ApprovedAt = reader.IsDBNull(reader.GetOrdinal("approved_at")) ? null : reader.GetDateTime(reader.GetOrdinal("approved_at")),
        RejectionReason = reader.IsDBNull(reader.GetOrdinal("rejection_reason")) ? null : reader.GetString(reader.GetOrdinal("rejection_reason")),
        EmployeeApprovedAt = reader.IsDBNull(reader.GetOrdinal("employee_approved_at")) ? null : reader.GetDateTime(reader.GetOrdinal("employee_approved_at")),
        EmployeeApprovedBy = reader.IsDBNull(reader.GetOrdinal("employee_approved_by")) ? null : reader.GetString(reader.GetOrdinal("employee_approved_by")),
        EmployeeDeadline = reader.IsDBNull(reader.GetOrdinal("employee_deadline")) ? null : DateOnly.FromDateTime(reader.GetDateTime(reader.GetOrdinal("employee_deadline"))),
        ManagerDeadline = reader.IsDBNull(reader.GetOrdinal("manager_deadline")) ? null : DateOnly.FromDateTime(reader.GetDateTime(reader.GetOrdinal("manager_deadline"))),
        AgreementCode = reader.GetString(reader.GetOrdinal("agreement_code")),
        OkVersion = reader.GetString(reader.GetOrdinal("ok_version")),
        DesignatedApproverId = reader.IsDBNull(reader.GetOrdinal("designated_approver_id")) ? null : reader.GetString(reader.GetOrdinal("designated_approver_id")),
        ApprovalMethod = reader.IsDBNull(reader.GetOrdinal("approval_method")) ? null : reader.GetString(reader.GetOrdinal("approval_method")),
        CreatedAt = reader.GetDateTime(reader.GetOrdinal("created_at")),
        Version = reader.GetInt64(reader.GetOrdinal("version")),
    };
}

/// <summary>
/// S74-7404 R11a — the per-styrelse period-status projection result
/// (<see cref="ApprovalPeriodRepository.GetPeriodStatusProjectionForTreeAsync"/>). Carries the
/// per-employee last-closed-month status badges and the per-manager pending-count map for the
/// FE tree + filter-tile counts. Read-only / additive.
/// </summary>
/// <param name="Employees">One row per active employee in the styrelse subtree, with their
/// projected last-closed-month status.</param>
/// <param name="PendingCountByManager">manager user_id → number of that manager's effective
/// reports currently holding a SUBMITTED/EMPLOYEE_APPROVED period awaiting them.</param>
/// <param name="PendingPastDeadlineCountByManager">S140 / TASK-14004 (QUAL-163) — the SUBSET of
/// <paramref name="PendingCountByManager"/> whose pending period is PAST its manager deadline
/// (<c>manager_deadline</c>, with the ratified provisional institutional default computed as the
/// fallback for rows created before that column existed). A manager with no late month is simply
/// absent from the map (read it as zero). This is the number the organisation page's "efter frist"
/// tile needed: before S140 the tile captioned the PENDING count as "past deadline" because nothing
/// read the stored deadlines.</param>
public sealed record TreePeriodStatusProjection(
    IReadOnlyList<EmployeePeriodStatus> Employees,
    IReadOnlyDictionary<string, int> PendingCountByManager,
    IReadOnlyDictionary<string, int> PendingPastDeadlineCountByManager);

/// <summary>
/// One employee's last-closed-month period status badge (S74-7404 R11a). <paramref name="Status"/>
/// is the FE 3-state projection: <c>OPEN</c> / <c>SUBMITTED</c> / <c>APPROVED</c>.
/// </summary>
public sealed record EmployeePeriodStatus(
    string EmployeeId,
    string DisplayName,
    string Status);

/// <summary>
/// S75-7500 (R1-R3) — the consolidated medarbejder-roster projection the structural Medarbejder-
/// administration tree consumes (<see cref="ApprovalPeriodRepository.GetMedarbejderRosterForTreeAsync"/>).
/// One enriched row per active styrelse user + the styrelse <c>pendingCountByManager</c> tally
/// REUSED from <see cref="TreePeriodStatusProjection"/> unchanged. Read-only / additive.
/// </summary>
/// <param name="Employees">The full styrelse roster, each enriched with the structural approver
/// (raw PRIMARY edge), position, last-closed-month status, the outgoing-vikar marker,
/// the deterministic root/orphan flags (R3), and the S106 unit tag (unit id/name + the unit's
/// leaders + the nullable primary-reporting-line etag). (S110 / TASK-11001 removed the vestigial
/// enhedLabel display field.)</param>
/// <param name="PendingCountByManager">manager user_id → number of that manager's effective reports
/// currently holding a pending period — the EXISTING S74 tally, now (S106 / TASK-10604) expanded
/// to the per-authorized-approver cardinality (edge manager + each unit-leader / their vikar).</param>
/// <param name="PendingPastDeadlineCountByManager">S140 / TASK-14004 (QUAL-163) — the SUBSET of
/// <paramref name="PendingCountByManager"/> that is past the manager deadline, REUSED from
/// <see cref="TreePeriodStatusProjection"/> unchanged. See that record for the semantics.</param>
/// <param name="NameResolution">S106 / TASK-10602 — a DISPLAY-ONLY by-id name lookup over the ids
/// the roster REFERENCES (every row's <c>structuralApproverId</c> ∪ all <c>leaderIds</c>), so the FE
/// can render the "Refererer opad til" upward-reference + the cross-unit-leader chips even when the
/// referenced person is NOT an active in-roster row (an inactive manager/leader, or — defensively —
/// a person outside the loaded subtree). Keyed by user_id. This is a by-id name fetch ONLY — it
/// admits NObody into scope (no widening); the roster's <c>materialized_path</c> bound is unchanged.</param>
public sealed record MedarbejderRosterProjection(
    IReadOnlyList<MedarbejderRosterRow> Employees,
    IReadOnlyDictionary<string, int> PendingCountByManager,
    IReadOnlyDictionary<string, int> PendingPastDeadlineCountByManager,
    IReadOnlyDictionary<string, ResolvedPersonRef> NameResolution);

/// <summary>
/// One enriched medarbejder-roster row (S75-7500 R1; S106 unit tag). The tree keys on
/// <paramref name="StructuralApproverId"/> (the raw active PRIMARY <c>reporting_lines.manager_id</c>
/// — NOT a resolver result). <paramref name="OutgoingVikar"/> is the person's OWN active
/// <c>manager_vikar</c> row (present iff they are an away-manager covered by a vikar).
///
/// <para>S110 / TASK-11001: the vestigial <c>enhedLabel</c> display field (= the primary-org name,
/// the <c>employee_profiles.enhed_label</c> column dropped in S103) is REMOVED — unit-based display
/// is served by the merged-admin unit tag (<paramref name="UnitName"/> + the forest), not a per-row
/// org label.</para>
///
/// <para>S106 / TASK-10602 (Enhedsspor Phase 3a, ADR-038 D2/D4/D6): <paramref name="UnitId"/> /
/// <paramref name="UnitName"/> are the person's single structural unit (NULL when homed directly at
/// the Organisation); <paramref name="LeaderIds"/> are that unit's designated leaders (the
/// <c>unit_leaders</c> rows, AGGREGATED so the multi-peer-leader join never fans the roster out —
/// EMPTY when the person has no unit / the unit has no leaders), so the FE can group people under
/// their unit's leaders and flag a cross-unit exception (the person's reporting manager ∉ their
/// unit's leaders). <paramref name="PrimaryReportingLineVersion"/> is the active PRIMARY
/// <c>reporting_lines.version</c> (the SAME row that surfaces <paramref name="StructuralApproverId"/>)
/// — the FE etag: NULLABLE (a root/orphan has no active PRIMARY edge → null → the FE's "Ret" CREATES
/// vs SUPERSEDES, the S99 distinction). It changes only with the reporting-line row.</para>
///
/// <para>S141 / TASK-14116 (refinement B0, owner requirement): <paramref name="ScheduledChangeFrom"/>
/// is the date an already-scheduled employment change takes effect, or <c>null</c> when none is
/// scheduled. <paramref name="Position"/> is the title in force TODAY (wave 1 / B1), so the roster no
/// longer shows a future title as if it were current; this field is the other half of that fix —
/// saying that a change is coming, so the reader knows to look before acting. See
/// <see cref="EmploymentTimelineSql"/> for what counts as scheduled (a cancelled one does not).</para>
/// </summary>
public sealed record MedarbejderRosterRow(
    string EmployeeId,
    string DisplayName,
    string? Position,
    string? StructuralApproverId,
    string PeriodStatus,
    OutgoingVikar? OutgoingVikar,
    bool IsRoot,
    bool IsOrphan,
    Guid? UnitId,
    string? UnitName,
    IReadOnlyList<string> LeaderIds,
    long? PrimaryReportingLineVersion,
    DateOnly? ScheduledChangeFrom = null);

/// <summary>
/// S106 / TASK-10602 — one DISPLAY-ONLY resolved person reference for the roster's
/// <see cref="MedarbejderRosterProjection.NameResolution"/> map. Carries the <paramref name="DisplayName"/>
/// + <paramref name="Position"/> (the as-of-today <c>employee_profiles.position</c>, S141 B1) + <paramref name="UnitName"/>
/// of an id the roster references (a manager / unit-leader) so the FE can label the upward-reference +
/// cross-unit-leader chips without a blank. A pure by-id projection — NO scope is admitted by it.
///
/// <para>S141 / TASK-14116 (B0): <paramref name="ScheduledChangeFrom"/> = the date an already-scheduled
/// employment change takes effect for this referenced person, <c>null</c> when none is. It exists for
/// the same reason <paramref name="Position"/> was moved to as-of-today in wave 1 — the chip's title is
/// acted on, so the reader must also be told when it is about to change.</para>
/// </summary>
public sealed record ResolvedPersonRef(
    string UserId,
    string DisplayName,
    string? Position,
    string? UnitName,
    DateOnly? ScheduledChangeFrom = null);

/// <summary>
/// S75-7500 (R1) — the per-away-manager outgoing-vikar marker: the active
/// <c>manager_vikar</c> row where the roster person is the <c>absent_approver_id</c>. Drives the FE
/// vikar badge on the away-manager's row + the Vikar filter tile. <paramref name="UntilDate"/> is
/// the INCLUSIVE "til og med" date; <paramref name="Reason"/> is the CHECK-constrained reason
/// (FERIE/SYGDOM/ORLOV/TJENESTEREJSE/ANDET).
/// </summary>
public sealed record OutgoingVikar(
    string VikarUserId,
    string VikarDisplayName,
    DateOnly UntilDate,
    string Reason);

/// <summary>
/// One person-search hit (S74-7404 R11b,
/// <see cref="ApprovalPeriodRepository.SearchPeopleAsync"/>). The picker displays
/// <paramref name="PrimaryOrgName"/> (S110 / TASK-11001 removed the vestigial <c>enhedLabel</c>
/// field — the <c>employee_profiles.enhed_label</c> column was dropped in S103 and the field was a
/// redundant duplicate of the org name).
/// </summary>
public sealed record PersonSearchHit(
    string UserId,
    string DisplayName,
    string PrimaryOrgName);

/// <summary>
/// S106 / TASK-10603 — one matched person from the merged-admin overlay SEARCH
/// (<see cref="ApprovalPeriodRepository.SearchPeopleForOverlayAsync"/>). Carries the as-of-today
/// <paramref name="Position"/> (nullable) + the person's <paramref name="UnitId"/> (nullable =
/// Organisation-homed) + <paramref name="PrimaryOrgId"/> so the endpoint builds the overlay's
/// home-unit name + the Organisation/unit PATH in memory from the cheap unit/org maps (units ≪ people).
///
/// <para>S141 / TASK-14116 (B0): <paramref name="Position"/> is the title in force TODAY (wave 1 / B1 —
/// before that, search could label someone with a job title they do not yet hold), and
/// <paramref name="ScheduledChangeFrom"/> is the other half: the date an already-scheduled employment
/// change takes effect, <c>null</c> when none is. Both ride the one paged statement; see
/// <see cref="EmploymentTimelineSql"/> for why the marker is an aggregate and not a second query.</para>
/// </summary>
public sealed record OverlayPersonRow(
    string UserId,
    string DisplayName,
    string? Position,
    Guid? UnitId,
    string PrimaryOrgId,
    DateOnly? ScheduledChangeFrom = null);

/// <summary>
/// S87-8701 — one roster entry for the leader Teamoversigt aggregate
/// (<see cref="ApprovalPeriodRepository.GetTeamOverviewRosterAsync"/>). One per employee in the
/// leader's designated-act-authority set for the requested month. <paramref name="PeriodId"/> is
/// <c>null</c> when the employee has NO <c>approval_periods</c> row that month (the zero-period
/// DRAFT row — no actions). <paramref name="DisplayName"/> + <paramref name="UsersAgreementCode"/>
/// come from <c>users</c> so a no-period row can still render a name + agreement (the endpoint
/// prefers the PERIOD's agreement_code when a period exists, else this users fallback).
/// </summary>
public sealed record TeamOverviewRosterRow(
    string EmployeeId,
    string DisplayName,
    string UsersAgreementCode,
    Guid? PeriodId);

/// <summary>
/// A status change that was carried out
/// (<see cref="ApprovalPeriodRepository.TryUpdateStatusConditionalAsync"/>): the status
/// and version of the locked row before it, and the version the month has now.
/// </summary>
public sealed record ApprovalStatusTransition(string PreviousStatus, long PreviousVersion, long Version);
