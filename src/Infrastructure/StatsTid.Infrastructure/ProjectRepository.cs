using Npgsql;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Infrastructure;

public sealed class ProjectRepository
{
    private readonly DbConnectionFactory _connectionFactory;

    public ProjectRepository(DbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <summary>
    /// The organisation's active projects in project_code order, character by character. COLLATE "C"
    /// fixes that order whatever sorting rule the database was made with; <c>sort_order</c> orders
    /// nothing here.
    /// </summary>
    public async Task<IReadOnlyList<Project>> GetByOrgAsync(string orgId, CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            SELECT * FROM projects WHERE org_id = @orgId AND is_active = TRUE
            ORDER BY project_code COLLATE "C"
            """, conn);
        cmd.Parameters.AddWithValue("orgId", orgId);
        return await ReadProjectsAsync(cmd, ct);
    }

    /// <summary>
    /// Inserts the project in the caller's transaction. Returns false, and stores nothing, when the
    /// organisation already has a project with the code, active or not. ON CONFLICT, because a
    /// unique violation would abort the caller's transaction.
    /// </summary>
    public async Task<bool> CreateAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Project project, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO projects (project_id, org_id, project_code, project_name, is_active, sort_order, created_by)
            VALUES (@projectId, @orgId, @projectCode, @projectName, @isActive, @sortOrder, @createdBy)
            ON CONFLICT (org_id, project_code) DO NOTHING
            """, conn, tx);
        cmd.Parameters.AddWithValue("projectId", project.ProjectId);
        cmd.Parameters.AddWithValue("orgId", project.OrgId);
        cmd.Parameters.AddWithValue("projectCode", project.ProjectCode);
        cmd.Parameters.AddWithValue("projectName", project.ProjectName);
        cmd.Parameters.AddWithValue("isActive", project.IsActive);
        cmd.Parameters.AddWithValue("sortOrder", project.SortOrder);
        cmd.Parameters.AddWithValue("createdBy", project.CreatedBy);
        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    }

    /// <summary>
    /// Reads one project of <paramref name="orgId"/> and locks its row until the caller's
    /// transaction ends, so two changes at once each see the name the other left. The read is bound
    /// to the organisation as well as the project id, so a caller scope-checked for one organisation
    /// cannot reach another organisation's project by its id (SEC-070). Null when no row of that
    /// organisation has the id; an inactive project of the organisation still matches.
    /// </summary>
    public async Task<Project?> LockByIdAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string orgId, Guid projectId, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT * FROM projects WHERE project_id = @projectId AND org_id = @orgId FOR UPDATE", conn, tx);
        cmd.Parameters.AddWithValue("projectId", projectId);
        cmd.Parameters.AddWithValue("orgId", orgId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? ReadProject(reader) : null;
    }

    /// <summary>
    /// Renames one project of <paramref name="orgId"/> in the caller's transaction; the caller holds
    /// the row through <see cref="LockByIdAsync"/>. Writes only the name.
    /// </summary>
    public async Task RenameAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string orgId, Guid projectId, string projectName,
        CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            "UPDATE projects SET project_name = @projectName WHERE project_id = @projectId AND org_id = @orgId", conn, tx);
        cmd.Parameters.AddWithValue("projectId", projectId);
        cmd.Parameters.AddWithValue("orgId", orgId);
        cmd.Parameters.AddWithValue("projectName", projectName);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Soft-deactivates one project of <paramref name="orgId"/> in the caller's transaction; the
    /// caller holds the row through <see cref="LockByIdAsync"/>.
    /// </summary>
    public async Task DeactivateAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string orgId, Guid projectId, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            "UPDATE projects SET is_active = FALSE WHERE project_id = @projectId AND org_id = @orgId", conn, tx);
        cmd.Parameters.AddWithValue("projectId", projectId);
        cmd.Parameters.AddWithValue("orgId", orgId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// The employee's selected projects (catalog ∩ selections by construction — the JOIN
    /// filters to the org's ACTIVE projects, so stale selections for deactivated /
    /// other-org projects never surface).
    ///
    /// <para>The order depends on whether the employee has a <c>user_skema_preferences</c> row,
    /// which the CALLER passes (the endpoint already knows it):</para>
    /// <list type="bullet">
    ///   <item><paramref name="orderByUserPreference"/> = true (the row exists): the employee's own
    ///     <c>ups.sort_order</c>, with <c>p.project_code</c> as the tiebreak.</item>
    ///   <item><paramref name="orderByUserPreference"/> = false (no row): project_code order, as in
    ///     <see cref="GetByOrgAsync"/>. <c>ups.sort_order</c> is not consulted, because without the
    ///     row it is a backfilled number the employee never chose.</item>
    /// </list>
    /// </summary>
    public async Task<IReadOnlyList<Project>> GetSelectedByEmployeeAsync(
        string employeeId, string orgId, bool orderByUserPreference, CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        // The ORDER BY is selected from two fixed literals (never user input).
        var orderBy = orderByUserPreference
            ? "ORDER BY ups.sort_order, p.project_code COLLATE \"C\""
            : "ORDER BY p.project_code COLLATE \"C\"";
        await using var cmd = new NpgsqlCommand(
            $"""
            SELECT p.project_id, p.org_id, p.project_code, p.project_name, p.is_active, p.sort_order, p.created_by, p.created_at
            FROM projects p
            INNER JOIN user_project_selections ups ON p.project_id = ups.project_id
            WHERE ups.employee_id = @employeeId
              AND p.org_id = @orgId
              AND p.is_active = TRUE
            {orderBy}
            """, conn);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.AddWithValue("orgId", orgId);
        return await ReadProjectsAsync(cmd, ct);
    }

    // S147 / TASK-14710 (QUAL-230 T5a; rulings R-23, R-33) — AddSelectionAsync and
    // RemoveSelectionAsync, the S72 R14-aligned single-row legacy writes behind the deprecated
    // POST / DELETE /api/projects/{orgId}/select/{projectId}, were RETIRED with those routes: no
    // screen had called them since the S72 R9 sweep, and they keyed on the caller with no subject
    // row, so the leaver's self-service write floor had nothing to read. The one selection writer
    // is PUT /api/skema/{employeeId}/row-preferences (SkemaRowPreferenceRepository.ReplaceAsync).

    /// <summary>
    /// S72 / Step-5a B4 — per-employee serialization for EVERY preference mutation: the
    /// established ADR-032 D4 employee advisory lock (<c>pg_advisory_xact_lock</c> on
    /// <c>hashtext('employee-' || employeeId)</c> — the SAME key scheme the consumption /
    /// settlement writers acquire), taken FIRST inside the mutation transaction and held to
    /// commit. It was added (S72) because a row-preferences PUT could race the legacy
    /// single-row add, whose <c>MAX(sort_order)</c> and reindex read the pre-delete snapshot.
    /// That add was retired with its route in S147 (TASK-14710, the note above this summary),
    /// so today the lock serialises concurrent row-preferences PUTs for one employee, the only
    /// selection writer. (The canonical helper lives in Backend.Api, out of this assembly's scope; the
    /// lock VALUE is what matters for mutual exclusion, so the identical SQL is inlined —
    /// the established <c>VacationSettlementService</c> precedent.)
    /// </summary>
    internal static async Task AcquireEmployeeLockAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string employeeId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtext('employee-' || @employeeId))", conn, tx);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        await cmd.ExecuteScalarAsync(ct);
    }

    public async Task<HashSet<Guid>> GetSelectionIdsAsync(string employeeId, CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT project_id FROM user_project_selections WHERE employee_id = @employeeId", conn);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        var ids = new HashSet<Guid>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            ids.Add(reader.GetGuid(0));
        return ids;
    }

    private static async Task<IReadOnlyList<Project>> ReadProjectsAsync(NpgsqlCommand cmd, CancellationToken ct)
    {
        var projects = new List<Project>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            projects.Add(ReadProject(reader));
        return projects;
    }

    private static Project ReadProject(NpgsqlDataReader reader) => new()
    {
        ProjectId = reader.GetGuid(reader.GetOrdinal("project_id")),
        OrgId = reader.GetString(reader.GetOrdinal("org_id")),
        ProjectCode = reader.GetString(reader.GetOrdinal("project_code")),
        ProjectName = reader.GetString(reader.GetOrdinal("project_name")),
        IsActive = reader.GetBoolean(reader.GetOrdinal("is_active")),
        SortOrder = reader.GetInt32(reader.GetOrdinal("sort_order")),
        CreatedBy = reader.GetString(reader.GetOrdinal("created_by")),
        CreatedAt = reader.GetDateTime(reader.GetOrdinal("created_at"))
    };
}
