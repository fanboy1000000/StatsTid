using System.Net;
using System.Text.Json;
using StatsTid.SharedKernel.Calendar;
using StatsTid.Tools.DemoSeed.Model;

namespace StatsTid.Tools.DemoSeed.Loading;

/// <summary>
/// S84 / TASK-8403 — the post-boot API loader. Reads the manifest, authenticates as the demo
/// GLOBAL_ADMIN, and drives the live API (event-emitting paths, OQ-4) to build the reporting
/// trees, grant privileged roles, set part-time profiles, create the activity slice + vikars,
/// and apply the messy-case steps. IDEMPOTENT: every write is skip-if-present (the import is a
/// TRUE no-op on re-run; profile PUT skips when already at the target fraction; vikar create
/// probes the GET first; the period stage probes GET /api/approval/by-month first — S128 — with
/// the send's 409-tolerance kept as the race safety net).
///
/// <para>S127 / TASK-12701a — the activity stage now writes a COMPLETE month: absences, self-recorded
/// work time, and the project allocations that reconcile against it day by day. Before this it wrote
/// absences ONLY, which is why exactly one of the demo world's 375 approval periods passed the
/// workday-coverage check.</para>
///
/// <para>S127 / TASK-12701b — the period call is <c>POST /api/approval/send</c> (the retired
/// <c>/submit</c> is gone), and a period that does NOT reach its manifest outcome is counted in
/// <see cref="LoadResult.PeriodOutcomeFailures"/> so it can fail the process. A warning alone never
/// could: warnings do not affect the exit code, so before this the loader returned 0 having failed
/// all 374 sends.</para>
///
/// <para>S147 / TASK-14704 (SEC-053, owner ruling OQ-1 = (a): strict four-eyes) — a month is now
/// signed by TWO people. The API refuses an approve or reject from whoever sent the month, so the
/// single demo GLOBAL_ADMIN login can no longer do both. The rule the loader follows: the demo
/// GLOBAL_ADMIN sends, and the employee's tree HR — the tree root, which holds LOCAL_HR over the
/// whole Organisation (<see cref="DemoTree.RootEmployeeId"/>, already in the manifest) — approves or
/// rejects. For the tree root's OWN month the roles swap: the root sends it themselves and the demo
/// GLOBAL_ADMIN decides (the root may not decide their own month — SEC-009). Each extra identity is a
/// separate logged-in <see cref="ApiClient"/> (<see cref="ApiClient.CreateSibling"/>), created on first
/// use and disposed at the end of the load. Months left pending (EMPLOYEE_APPROVED) are therefore
/// sent by the GLOBAL_ADMIN, so the HR and Leder personas can still approve them by hand in a demo.</para>
/// </summary>
public sealed class DemoLoader
{
    private readonly ApiClient _api;
    private readonly DemoManifest _manifest;
    private readonly int _batchSize;
    private readonly Action<string> _log;

    /// <summary>S147 / TASK-14704 — the extra signers' logged-in clients, keyed by user id (one login
    /// per identity per load). Disposed at the end of <see cref="LoadAsync"/>.</summary>
    private readonly Dictionary<string, ApiClient> _signers = new(StringComparer.Ordinal);

    public DemoLoader(ApiClient api, DemoManifest manifest, int batchSize, Action<string> log)
    {
        _api = api;
        _manifest = manifest;
        _batchSize = batchSize;
        _log = log;
    }

    public sealed class LoadResult
    {
        public int EdgesImported { get; set; }
        public int EdgesSkipped { get; set; }
        public int RolesGranted { get; set; }
        public int RolesSkipped { get; set; }
        public int ProfilesSet { get; set; }
        public int ProfilesSkipped { get; set; }
        public int AbsencesSaved { get; set; }

        /// <summary>S127 — project-allocation rows written (Skema <c>entries</c>).</summary>
        public int AllocationsSaved { get; set; }

        /// <summary>S127 — self-recorded work days written (Skema <c>workTime</c>).</summary>
        public int WorkDaysSaved { get; set; }

        /// <summary>S127 — activity months skipped whole because all three collections were already
        /// present (the re-run path).</summary>
        public int MonthsAlreadyComplete { get; set; }

        /// <summary>S127 / TASK-12701b — periods SENT this run (POST /api/approval/send → 200).</summary>
        public int PeriodsSent { get; set; }

        /// <summary>S127 / TASK-12701b — sends that 409'd because the row was already past a sendable
        /// source state. Since S128's probe-first period stage this is a RACE safety net only (someone
        /// changed the row between probe and send) — the planned re-run no-op is
        /// <see cref="PeriodsAlreadyInTargetState"/>. A skip, NOT a success: on a first load a period
        /// that never landed has no row and therefore cannot 409.</summary>
        public int PeriodsAlreadySent { get; set; }

        /// <summary>
        /// S128 / TASK-12802 (S127 FU-C) — outcome-bearing months whose by-month-probed status
        /// ALREADY equals the manifest target, so the loader issued ZERO period calls for them.
        ///
        /// <para>This is the counter that proves a re-run is write-free for the period stage: before
        /// S128 a REJECTED month was re-sent and re-rejected every re-run (REJECTED is a legitimate
        /// send source), leaving final statuses identical but appending an extra send/reject event
        /// pair each time. On a re-run over a loaded DB this must equal the count of manifest
        /// activity rows with <c>PeriodOutcome != "NONE"</c>.</para>
        /// </summary>
        public int PeriodsAlreadyInTargetState { get; set; }

        public int PeriodsApproved { get; set; }
        public int PeriodsRejected { get; set; }

        /// <summary>
        /// S127 / TASK-12701b (AC-14b) — activity periods that did NOT reach their manifest outcome:
        /// a non-200/409 send, or a failed approve/reject after a successful send.
        ///
        /// <para>This exists because a WARNING is invisible to a caller: warnings never affected the
        /// exit code, so the loader used to return 0 having failed every single send. Program.cs
        /// turns a non-zero count here into a non-zero exit.</para>
        /// </summary>
        public int PeriodOutcomeFailures { get; set; }
        public int VikarsCreated { get; set; }
        public int VikarsSkipped { get; set; }
        public int MessyApplied { get; set; }

        // S114 — the unit-spine stages (units → homing → leaders, canonical order).
        public int UnitsCreated { get; set; }
        public int UnitsSkipped { get; set; }
        public int MembersHomed { get; set; }
        public int MembersHomedSkipped { get; set; }
        public int LeadersAppointed { get; set; }

        /// <summary>S114 — every 4xx the unit stages saw (ZERO expected on a clean load AND on a
        /// re-run — the probe-first design makes any 4xx a real finding).</summary>
        public int UnitStageClientErrors { get; set; }

        public List<string> Warnings { get; } = new();
    }

    public async Task<LoadResult> LoadAsync(CancellationToken ct)
    {
        var result = new LoadResult();

        _log($"Authenticating as {_manifest.AdminUserId} ...");
        await _api.LoginAsync(_manifest.AdminUserId, _manifest.Password, ct);
        _log("Authenticated.");

        try
        {
            await ImportTreesAsync(result, ct);
            await GrantRolesAsync(result, ct);

            // S114 unit-spine stages — CANONICAL order (UnitLoadPlanner.CanonicalStageOrder):
            // (a) units parent-first → (b) home ALL members probe-first → (c) leaders LAST.
            // Leaders must come last twice over: POST …/leaders 422s a non-member, and a later
            // re-home would SILENTLY strip the designation again (D3).
            await CreateUnitsAsync(result, ct);
            await HomeMembersAsync(result, ct);
            await AppointLeadersAsync(result, ct);

            await SetProfilesAsync(result, ct);
            await CreateActivityAsync(result, ct);
            await CreateVikarsAsync(result, ct);
            await ApplyMessyCasesAsync(result, ct);

            return result;
        }
        finally
        {
            // S147 / TASK-14704 — the second signers' clients (the primary client is the caller's).
            foreach (var signer in _signers.Values)
                signer.Dispose();
            _signers.Clear();
        }
    }

    /// <summary>
    /// S147 / TASK-14704 (SEC-053) — the logged-in client for <paramref name="userId"/>, created and
    /// authenticated on first use (the shared demo password, as for the GLOBAL_ADMIN). A failed login
    /// throws, as the primary login does: a signer the seeded world cannot log in as is a real
    /// failure, never a skip.
    /// </summary>
    private async Task<ApiClient> SignerAsync(string userId, CancellationToken ct)
    {
        if (_signers.TryGetValue(userId, out var existing))
            return existing;

        var client = _api.CreateSibling();
        try
        {
            await client.LoginAsync(userId, _manifest.Password, ct);
        }
        catch
        {
            client.Dispose();
            throw;
        }
        _signers[userId] = client;
        _log($"  authenticated second signer {userId}");
        return client;
    }

    // ── Reporting trees: batched import per tree ──
    private async Task ImportTreesAsync(LoadResult result, CancellationToken ct)
    {
        foreach (var tree in _manifest.Trees)
        {
            var edges = _manifest.ReportingEdges
                .Where(e => e.OrganisationId == tree.OrganisationId)
                .ToList();
            _log($"Importing {edges.Count} edges for tree {tree.OrganisationId} in batches of {_batchSize} ...");

            for (var offset = 0; offset < edges.Count; offset += _batchSize)
            {
                var batch = edges.Skip(offset).Take(_batchSize).ToList();
                var payload = new
                {
                    organisationId = tree.OrganisationId,
                    rows = batch.Select(e => new
                    {
                        employeeId = e.EmployeeId,
                        managerId = e.ManagerId,
                        effectiveFrom = e.EffectiveFrom,
                    }).ToList(),
                };
                var (status, body) = await _api.ImportReportingLinesAsync(payload, ct);
                if (status != HttpStatusCode.OK)
                    throw new InvalidOperationException(
                        $"Import batch failed for tree {tree.OrganisationId} (offset {offset}): {(int)status} {body}");

                var (imported, skipped) = ParseImportCounts(body);
                result.EdgesImported += imported;
                result.EdgesSkipped += skipped;
            }
            _log($"  tree {tree.OrganisationId}: imported so far={result.EdgesImported}, skipped={result.EdgesSkipped}");
        }
    }

    private static (int Imported, int Skipped) ParseImportCounts(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            int imported = root.TryGetProperty("imported", out var i) && i.TryGetInt32(out var iv) ? iv : 0;
            int superseded = root.TryGetProperty("superseded", out var su) && su.TryGetInt32(out var suv) ? suv : 0;
            int skipped = root.TryGetProperty("skipped", out var s) && s.TryGetInt32(out var sv) ? sv : 0;
            return (imported + superseded, skipped);
        }
        catch (JsonException) { return (0, 0); }
    }

    // ── Privileged role grants (LOCAL_HR / LOCAL_LEADER). Idempotent: the role_assignments
    //    UNIQUE(user_id, role_id, org_id) makes a duplicate grant fail; we treat a non-OK as a
    //    likely-already-present skip (logged) rather than fatal. ──
    private async Task GrantRolesAsync(LoadResult result, CancellationToken ct)
    {
        if (_manifest.RoleGrants.Count == 0)
        {
            _log("Privileged roles: none to grant via API (SQL-seeded in 99-demo-seed.sql — the grant endpoint has a product bug; see SPRINT-84).");
            return;
        }
        _log($"Granting {_manifest.RoleGrants.Count} privileged roles ...");
        foreach (var g in _manifest.RoleGrants)
        {
            var (status, body) = await _api.GrantRoleAsync(new
            {
                userId = g.UserId,
                roleId = g.RoleId,
                orgId = g.OrgId,
                scopeType = g.ScopeType,
            }, ct);
            if (status == HttpStatusCode.OK || status == HttpStatusCode.Created)
                result.RolesGranted++;
            else if (status == HttpStatusCode.Conflict)
                // A duplicate grant trips the role_assignments UNIQUE(user_id, role_id, org_id)
                // constraint → treat as already-present (idempotent re-run).
                result.RolesSkipped++;
            else
                // A 500 here is the known product bug in POST /api/admin/roles/grant
                // (its role_assignment_audit INSERT targets columns the schema does not have:
                // performed_by/performed_at + a TEXT details + action 'GRANT' vs 'GRANTED').
                // Surface it as a WARNING rather than masking it as a skip.
                result.Warnings.Add($"grant role {g.RoleId} for {g.UserId} → {(int)status} {Trunc(body)}");
        }
        _log($"  roles granted={result.RolesGranted}, skipped(existing)={result.RolesSkipped}");
    }

    // ═══════════════════════════════════════════════════════════════════════════════════════
    //  S114 / TASK-11400 — the unit-spine stages. All three are PROBE-FIRST idempotent: a
    //  re-run against an already-loaded DB makes zero mutating calls (and zero 4xx).
    // ═══════════════════════════════════════════════════════════════════════════════════════

    /// <summary>unitKey (anchor manager id) → SERVER unit GUID, filled by stage (a) and consumed
    /// by stages (b)+(c).</summary>
    private readonly Dictionary<string, Guid> _unitIdByKey = new(StringComparer.Ordinal);

    // ── Stage (a): create units PARENT-FIRST via forest-probe-then-create. One forest GET per
    //    org; match existing by org + parent-chain + name; create only the missing; capture the
    //    server GUIDs; NEVER delete (an owner-renamed unit simply doesn't match and is left alone). ──
    private async Task CreateUnitsAsync(LoadResult result, CancellationToken ct)
    {
        if (_manifest.UnitPlans is not { Count: > 0 })
        {
            _log("Units: no unit plans in this manifest (pre-S114 or no-override) — stages skipped.");
            return;
        }

        _log($"[{UnitLoadPlanner.CanonicalStageOrder[0]}] creating unit spines for {_manifest.UnitPlans.Count} orgs ...");
        foreach (var plan in _manifest.UnitPlans)
        {
            var (fStatus, fBody) = await _api.GetUnitsForestAsync(ct);
            if (fStatus != HttpStatusCode.OK)
                throw new InvalidOperationException($"Forest probe failed for {plan.OrganisationId}: {(int)fStatus} {Trunc(fBody)}");

            var existing = ParseExistingUnits(fBody, plan.OrganisationId);
            var actions = UnitLoadPlanner.PlanUnitCreates(plan, existing);

            var done = 0;
            foreach (var action in actions)
            {
                if (action.AlreadyExists)
                {
                    _unitIdByKey[action.Unit.UnitKey] = action.ExistingUnitId!.Value;
                    result.UnitsSkipped++;
                }
                else
                {
                    Guid? parentId = null;
                    if (action.Unit.ParentUnitKey is string pk)
                    {
                        if (!_unitIdByKey.TryGetValue(pk, out var resolved))
                        {
                            result.Warnings.Add($"unit {plan.OrganisationId}/{action.Unit.Name}: parent {pk} unresolved — skipped");
                            continue;
                        }
                        parentId = resolved;
                    }

                    var (status, body) = await _api.CreateUnitAsync(new
                    {
                        organisationId = plan.OrganisationId,
                        parentUnitId = parentId,
                        type = action.Unit.Type,
                        name = action.Unit.Name,
                    }, ct);

                    if (status == HttpStatusCode.Created && TryParseUnitId(body, out var unitId))
                    {
                        _unitIdByKey[action.Unit.UnitKey] = unitId;
                        result.UnitsCreated++;
                    }
                    else
                    {
                        if ((int)status is >= 400 and < 500) result.UnitStageClientErrors++;
                        result.Warnings.Add($"unit create {plan.OrganisationId}/{action.Unit.Name} → {(int)status} {Trunc(body)}");
                    }
                }

                if (++done % _batchSize == 0)
                    _log($"  {plan.OrganisationId}: {done}/{actions.Count} units processed ...");
            }
            _log($"  {plan.OrganisationId}: units created={result.UnitsCreated} matched-existing={result.UnitsSkipped} (running totals)");
        }
    }

    // ── Stage (b): home ALL members PROBE-FIRST. One roster GET per org supplies every person's
    //    CURRENT unitId (skip when already correct — a re-run makes zero writes); each actual
    //    homing PUT carries the FRESHLY-FETCHED user ETag (never a blanket If-Match "1"). ──
    private async Task HomeMembersAsync(LoadResult result, CancellationToken ct)
    {
        if (_manifest.UnitPlans is not { Count: > 0 })
            return;

        _log($"[{UnitLoadPlanner.CanonicalStageOrder[1]}] homing members ...");
        foreach (var plan in _manifest.UnitPlans)
        {
            var (rStatus, rBody) = await _api.GetRosterAsync(plan.OrganisationId, ct);
            if (rStatus != HttpStatusCode.OK)
                throw new InvalidOperationException($"Roster probe failed for {plan.OrganisationId}: {(int)rStatus} {Trunc(rBody)}");

            var currentUnitByUser = ParseRosterUnits(rBody);
            var actions = UnitLoadPlanner.PlanHomingActions(plan, _unitIdByKey, currentUnitByUser);
            var skipped = plan.Units.Sum(u => u.MemberUserIds.Count) - actions.Count;
            result.MembersHomedSkipped += skipped;

            var done = 0;
            foreach (var (userId, unitKey) in actions)
            {
                var (gStatus, version, gBody) = await _api.GetUserAsync(userId, ct);
                if (gStatus != HttpStatusCode.OK || version is null)
                {
                    if ((int)gStatus is >= 400 and < 500) result.UnitStageClientErrors++;
                    result.Warnings.Add($"homing GET {userId} → {(int)gStatus} {Trunc(gBody)}");
                    continue;
                }

                var (pStatus, pBody) = await _api.PutUserUnitAsync(userId,
                    new { unitId = _unitIdByKey[unitKey] }, version.Value, ct);
                if (pStatus == HttpStatusCode.OK)
                {
                    result.MembersHomed++;
                }
                else
                {
                    if ((int)pStatus is >= 400 and < 500) result.UnitStageClientErrors++;
                    result.Warnings.Add($"homing PUT {userId} → {unitKey} → {(int)pStatus} {Trunc(pBody)}");
                }

                if (++done % _batchSize == 0)
                    _log($"  {plan.OrganisationId}: {done}/{actions.Count} homings applied ...");
            }
            _log($"  {plan.OrganisationId}: homed={result.MembersHomed} skipped(already-correct)={result.MembersHomedSkipped} (running totals)");
        }
    }

    // ── Stage (c): appoint leaders LAST (the API 422s a non-member; homing preceded, so every
    //    designee is a member; POST is idempotent — 200 whether fresh or already designated). ──
    private async Task AppointLeadersAsync(LoadResult result, CancellationToken ct)
    {
        if (_manifest.UnitPlans is not { Count: > 0 })
            return;

        _log($"[{UnitLoadPlanner.CanonicalStageOrder[2]}] appointing leaders ...");
        foreach (var plan in _manifest.UnitPlans)
        {
            foreach (var (unitKey, leaderUserId) in UnitLoadPlanner.PlanLeaderAppointments(plan))
            {
                if (!_unitIdByKey.TryGetValue(unitKey, out var unitId))
                {
                    result.Warnings.Add($"leader {leaderUserId}: unit {unitKey} unresolved — skipped");
                    continue;
                }
                var (status, body) = await _api.DesignateUnitLeaderAsync(unitId, new { userId = leaderUserId }, ct);
                if (status == HttpStatusCode.OK)
                {
                    result.LeadersAppointed++;
                }
                else
                {
                    if ((int)status is >= 400 and < 500) result.UnitStageClientErrors++;
                    result.Warnings.Add($"leader {leaderUserId} on {unitKey} → {(int)status} {Trunc(body)}");
                }
            }
            _log($"  {plan.OrganisationId}: leaders appointed={result.LeadersAppointed} (deliberately leaderless={plan.LeaderlessUnitKeys.Count}; running total)");
        }
    }

    /// <summary>Flattens ONE Organisation's unit sub-forest out of the GET /api/admin/units/forest
    /// envelope ({ forest: [maoNode { organisations: [orgNode { units: [nested…] }] }] }).</summary>
    private static List<UnitLoadPlanner.ExistingUnit> ParseExistingUnits(string forestBody, string organisationId)
    {
        var result = new List<UnitLoadPlanner.ExistingUnit>();
        using var doc = JsonDocument.Parse(forestBody);
        if (!doc.RootElement.TryGetProperty("forest", out var forest) || forest.ValueKind != JsonValueKind.Array)
            return result;

        foreach (var mao in forest.EnumerateArray())
        {
            if (!mao.TryGetProperty("organisations", out var orgs) || orgs.ValueKind != JsonValueKind.Array)
                continue;
            foreach (var org in orgs.EnumerateArray())
            {
                if (!org.TryGetProperty("orgId", out var orgId) || orgId.GetString() != organisationId)
                    continue;
                if (org.TryGetProperty("units", out var units) && units.ValueKind == JsonValueKind.Array)
                    foreach (var u in units.EnumerateArray())
                        FlattenUnitNode(u, result);
            }
        }
        return result;
    }

    private static void FlattenUnitNode(JsonElement node, List<UnitLoadPlanner.ExistingUnit> into)
    {
        var unitId = node.GetProperty("unitId").GetGuid();
        Guid? parentId = node.TryGetProperty("parentUnitId", out var p) && p.ValueKind == JsonValueKind.String
            ? p.GetGuid()
            : null;
        var type = node.GetProperty("type").GetString() ?? "";
        var name = node.GetProperty("name").GetString() ?? "";
        into.Add(new UnitLoadPlanner.ExistingUnit(unitId, parentId, type, name));

        if (node.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
            foreach (var child in children.EnumerateArray())
                FlattenUnitNode(child, into);
    }

    /// <summary>employeeId → current unitId (null = homed at the Organisation) from the unit-tagged
    /// roster read GET /api/admin/reporting-lines/tree/{org}/medarbejdere.</summary>
    private static Dictionary<string, Guid?> ParseRosterUnits(string rosterBody)
    {
        var map = new Dictionary<string, Guid?>(StringComparer.Ordinal);
        using var doc = JsonDocument.Parse(rosterBody);
        if (!doc.RootElement.TryGetProperty("employees", out var employees) || employees.ValueKind != JsonValueKind.Array)
            return map;
        foreach (var e in employees.EnumerateArray())
        {
            var id = e.GetProperty("employeeId").GetString();
            if (id is null) continue;
            Guid? unitId = e.TryGetProperty("unitId", out var u) && u.ValueKind == JsonValueKind.String
                ? u.GetGuid()
                : null;
            map[id] = unitId;
        }
        return map;
    }

    private static bool TryParseUnitId(string body, out Guid unitId)
    {
        unitId = Guid.Empty;
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.TryGetProperty("unitId", out var u) && u.TryGetGuid(out unitId);
        }
        catch (JsonException) { return false; }
    }

    // ── Part-time / position via the profile PUT (GET version → If-Match PUT, EffectiveFrom=today) ──
    private async Task SetProfilesAsync(LoadResult result, CancellationToken ct)
    {
        // S142 / TASK-14210 (owner ruling OQ-10, 2026-09-16): `effectiveFrom` is a BUSINESS date —
        // the day a profile change takes effect — so it is the COPENHAGEN calendar day, not the UTC
        // one. This used to read DateOnly.FromDateTime(DateTime.UtcNow), which between Copenhagen
        // midnight and UTC midnight (the last 1h in winter / 2h in summer of every Danish day)
        // stamped the change as effective YESTERDAY. Instants stay UTC; only business dates move.
        // Future-dated `effectiveFrom` is legal since S141 / TASK-14104, so no server-side rule is
        // tripped when the Danish day is already ahead of the host's UTC day.
        var today = CopenhagenBusinessDate.Today(TimeProvider.System).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        _log($"Setting {_manifest.ProfileEdits.Count} part-time/position profiles ...");
        foreach (var p in _manifest.ProfileEdits)
        {
            var (getStatus, version, getBody) = await _api.GetEmployeeProfileAsync(p.EmployeeId, ct);
            if (getStatus != HttpStatusCode.OK || version is null)
            {
                result.Warnings.Add($"profile GET {p.EmployeeId} → {(int)getStatus} (seeder may not have created the row yet)");
                continue;
            }

            // Idempotency: skip if already at the target fraction.
            if (ProfileAlreadyMatches(getBody, p.PartTimeFraction, p.Position))
            {
                result.ProfilesSkipped++;
                continue;
            }

            var (putStatus, putBody) = await _api.PutEmployeeProfileAsync(p.EmployeeId, new
            {
                effectiveFrom = today,
                partTimeFraction = p.PartTimeFraction,
                position = p.Position,
                // S103 / TASK-10305 (Enhedsspor Phase 1a): the enhed_label display column was dropped
                // with the legacy Enhed model, so the profile PUT no longer carries it (unit-based
                // display returns in S104+).
            }, version.Value, ct);

            if (putStatus == HttpStatusCode.OK)
                result.ProfilesSet++;
            else
                result.Warnings.Add($"profile PUT {p.EmployeeId} → {(int)putStatus} {Trunc(putBody)}");
        }
        _log($"  profiles set={result.ProfilesSet}, skipped(matching)={result.ProfilesSkipped}");
    }

    private static bool ProfileAlreadyMatches(string body, decimal fraction, string position)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (!root.TryGetProperty("partTimeFraction", out var f)) return false;
            var current = f.GetDecimal();
            return Math.Abs(current - fraction) < 0.0005m;
        }
        catch (JsonException) { return false; }
    }

    // ── Activity: the complete skema month (absences + allocations + work time) + a period
    //    transition. S127 / TASK-12701a added the allocation + work-time collections;
    //    TASK-12701b converted the period call to POST /api/approval/send. ──
    private async Task CreateActivityAsync(LoadResult result, CancellationToken ct)
    {
        _log($"Creating activity for {_manifest.Activity.Count} employees ...");

        // S128 / TASK-12802 (S127 FU-C) — the period stage is now PROBE-FIRST like the unit stages:
        // ONE GET /api/approval/by-month per distinct outcome-bearing (year, month) — in practice one
        // call, all manifest activity shares a single month — and every row whose observed status
        // already equals its manifest target plans ZERO period calls (PeriodsAlreadyInTargetState).
        // Before this the stage was only conflict-tolerant, and because REJECTED is a legitimate send
        // source, every re-run re-sent + re-rejected every REJECTED month: same final statuses, one
        // extra send/reject event pair per rejected month per re-run in the event stream.
        // A failed probe degrades to the pre-S128 behaviour (plan-as-fresh; the 409 branch below
        // stays as the race/fallback safety net).
        var observedByMonth = new Dictionary<(int Year, int Month), Dictionary<string, PeriodLoadPlanner.ObservedPeriod>>();
        foreach (var (year, month) in _manifest.Activity
                     .Where(x => x.PeriodOutcome != "NONE")
                     .Select(x => (x.Year, x.Month))
                     .Distinct())
        {
            var (pStatus, periods, pBody) = await _api.GetPeriodsByMonthAsync(year, month, ct);
            if (pStatus == HttpStatusCode.OK)
            {
                observedByMonth[(year, month)] = periods;
                _log($"  period probe {year}-{month:00}: {periods.Count} existing period(s) observed");
            }
            else
            {
                result.Warnings.Add($"period probe {year}-{month:00} → {(int)pStatus} {Trunc(pBody)} — " +
                                    "falling back to send-and-tolerate-409 for that month");
            }
        }

        // S147 / TASK-14704 — Organisation → its tree root (the tree's LOCAL_HR, the second signer).
        // Every demo user sits directly on its Organisation, so an activity row's OrgId names its tree.
        var treeRootByOrg = _manifest.Trees
            .GroupBy(t => t.OrganisationId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (string?)g.First().RootEmployeeId, StringComparer.Ordinal);

        foreach (var a in _manifest.Activity)
        {
            // 1. Save the month — absences, project allocations and self-recorded work time — but
            //    IDEMPOTENTLY, and PER COLLECTION.
            //
            //    The skema save is event-sourced: every call appends a fresh event. Until S145 the
            //    projections appended too, so a blind re-save doubled the allocations while work
            //    time stayed put (a latest-wins upsert), leaving every day UNBALANCED for the S127
            //    submit-time gate. Since S145 (TASK-14507) a Skema save replaces its cell, so a
            //    re-save no longer doubles anything. The probe is kept to avoid appending redundant
            //    events on a re-run: the month is probed first and each collection is sent only if
            //    it is short. The save is one atomic transaction, so a collection is either
            //    fully present or fully absent — the count comparison is exact, never partial.
            // Null ⇒ an unfilled month (a pre-S127 manifest, which must still load).
            var allocations = a.Allocations ?? new List<DemoAllocation>();
            var workDays = a.WorkTime ?? new List<DemoWorkDay>();
            var wantAbsences = a.Absences.Count;
            var wantAllocations = allocations.Count;
            var wantWorkDays = workDays.Count;

            if (wantAbsences + wantAllocations + wantWorkDays > 0)
            {
                var (probeStatus, haveAbsences, haveEntries, haveWorkDays) =
                    await _api.GetSkemaMonthCountsAsync(a.EmployeeId, a.Year, a.Month, ct);
                var probed = probeStatus == HttpStatusCode.OK;

                var sendAbsences = !(probed && haveAbsences >= wantAbsences);
                var sendAllocations = !(probed && haveEntries >= wantAllocations);
                var sendWorkDays = !(probed && haveWorkDays >= wantWorkDays);

                if (!sendAbsences && !sendAllocations && !sendWorkDays)
                {
                    result.MonthsAlreadyComplete++;
                }
                else
                {
                    var (skStatus, skBody) = await _api.SkemaSaveAsync(a.EmployeeId, new
                    {
                        year = a.Year,
                        month = a.Month,
                        absences = sendAbsences
                            ? a.Absences.Select(ab => new
                            {
                                date = ab.Date,
                                absenceType = ab.AbsenceType,
                                hours = ab.Hours,
                            }).ToList<object>()
                            : new List<object>(),
                        // The allocation side of the gate: NORMAL entries with a non-null TaskId.
                        // The server takes TaskId from projectCode (SkemaEndpoints.cs:1609), so the
                        // code must name a project in the employee's OWN org — the generator picks
                        // from that org's catalogue.
                        entries = sendAllocations
                            ? allocations.Select(al => new
                            {
                                date = al.Date,
                                projectCode = al.ProjectCode,
                                hours = al.Hours,
                            }).ToList<object>()
                            : new List<object>(),
                        // The worked side of the gate: interval hours alone, so the persisted
                        // total is exactly the interval duration.
                        workTime = sendWorkDays
                            ? workDays.Select(w => new
                            {
                                date = w.Date,
                                intervals = new[] { new { start = w.Start, end = w.End } },
                            }).ToList<object>()
                            : new List<object>(),
                    }, ct);

                    if (skStatus == HttpStatusCode.OK)
                    {
                        if (sendAbsences) result.AbsencesSaved += wantAbsences;
                        if (sendAllocations) result.AllocationsSaved += wantAllocations;
                        if (sendWorkDays) result.WorkDaysSaved += wantWorkDays;
                    }
                    else if (skStatus == HttpStatusCode.Conflict)
                        { /* period already locked (APPROVED) on a prior run — idempotent skip */ }
                    else
                        result.Warnings.Add($"skema save {a.EmployeeId} {a.Year}-{a.Month} → {(int)skStatus} {Trunc(skBody)}");
                }
            }

            // 2. The SEND act (S127 / TASK-12701b — POST /api/approval/send).
            //
            //    Month-keyed: {employeeId, year, month}. The server derives [monthStart, monthEnd]
            //    and resolves org / agreement / okVersion itself, so the manifest's stored OrgId /
            //    AgreementCode / OkVersion are NOT sent — they are generation-time values and a
            //    caller-supplied dimension is the P4 hole the send command closed.
            //    S128 / TASK-12802 — the decision is a PURE plan (PeriodLoadPlanner) over the
            //    manifest outcome + the probed status. Observed == target ⇒ ZERO calls (including
            //    the REJECTED case, the S127 FU-C event-pollution fix); no row ⇒ the full sequence;
            //    observed EMPLOYEE_APPROVED with an APPROVED/REJECTED target ⇒ the manager act only,
            //    addressed at the PROBED period id.
            PeriodLoadPlanner.ObservedPeriod? observed = null;
            if (observedByMonth.TryGetValue((a.Year, a.Month), out var monthPeriods))
                monthPeriods.TryGetValue(a.EmployeeId, out observed);

            var plan = PeriodLoadPlanner.PlanPeriodActions(a, observed);
            if (plan.Skip == PeriodLoadPlanner.PeriodSkipReason.NoneOutcome)
                continue;
            if (plan.Skip == PeriodLoadPlanner.PeriodSkipReason.AlreadyInTargetState)
            {
                result.PeriodsAlreadyInTargetState++;
                continue;
            }

            // S147 / TASK-14704 (SEC-053, four-eyes) — the two signers of this month. The demo
            // GLOBAL_ADMIN sends and the employee's tree HR (the tree root, LOCAL_HR over the whole
            // Organisation) decides; for the tree root's OWN month the two swap, because nobody
            // decides their own month (SEC-009). Either way the decider is never the sender and never
            // the employee. A month that needs a decision but whose Organisation has no tree in the
            // manifest cannot be given a second signer: that is a failed outcome, never a reason to
            // sign twice. (The extra login happens only when this month actually needs it.)
            treeRootByOrg.TryGetValue(a.OrgId, out var treeRoot);
            var needsDecision = plan.Steps.Any(s => s != PeriodLoadPlanner.PeriodStep.Send);
            if (needsDecision && treeRoot is null)
            {
                result.PeriodOutcomeFailures++;
                result.Warnings.Add($"period {a.EmployeeId} {a.Year}-{a.Month:00} → no tree for org {a.OrgId}; no second signer to decide it");
                continue;
            }
            var employeeIsTreeRoot = treeRoot is not null
                && string.Equals(a.EmployeeId, treeRoot, StringComparison.Ordinal);
            var sender = _api;
            var decider = _api;
            if (employeeIsTreeRoot)
            {
                if (plan.Steps.Contains(PeriodLoadPlanner.PeriodStep.Send))
                    sender = await SignerAsync(treeRoot!, ct);
            }
            else if (needsDecision)
            {
                decider = await SignerAsync(treeRoot!, ct);
            }

            // Steps run in order; a Send supplies the period id and version for the acts that follow it,
            // and a plan that starts with an act targets the OBSERVED ones (the resume-without-re-send
            // path). The version is never read again before the act: the loader decides on the month it
            // sent or observed, so a month changed since then is refused (412) and counted as a failure.
            var currentPeriodId = observed?.PeriodId;
            var currentVersion = observed?.Version;
            foreach (var step in plan.Steps)
            {
                if (step == PeriodLoadPlanner.PeriodStep.Send)
                {
                    var (sendStatus, periodId, version, sendBody) = await sender.SendPeriodAsync(a.EmployeeId, a.Year, a.Month, ct);

                    if (sendStatus == HttpStatusCode.Conflict)
                    {
                        // The row is already past a sendable source state (EMPLOYEE_APPROVED or
                        // APPROVED). Since S128's probe this is the RACE safety net (or the
                        // probe-failed fallback), no longer the routine re-run path.
                        //
                        // ⚠ A 409 is a skip and NOT evidence of success. On a FIRST load a period that
                        // never landed produces no row at all, so it cannot 409 — it re-attempts and
                        // fails again. The proof that the world is right is the verifier's
                        // manifest-derived status-count check (DemoVerifier check 21), never this branch.
                        result.PeriodsAlreadySent++;
                        break;
                    }
                    if (sendStatus != HttpStatusCode.OK || periodId is null)
                    {
                        // 422 = coverage or allocation refused the month; 403 = the floor; anything
                        // else is worse. None of them is a skip: the manifest says this month must
                        // reach a manager-visible state and it did not.
                        result.PeriodOutcomeFailures++;
                        result.Warnings.Add($"send {a.EmployeeId} {a.Year}-{a.Month:00} → {(int)sendStatus} {Trunc(sendBody)}");
                        break;
                    }
                    result.PeriodsSent++;
                    currentPeriodId = periodId;
                    currentVersion = version;
                    continue;
                }

                if (currentPeriodId is not Guid actTarget || currentVersion is not long actVersion)
                {
                    // Defensive: an act step with no id or no version to name. A plan either starts with
                    // Send or was derived from an observed row, and both answers carry the two.
                    result.PeriodOutcomeFailures++;
                    result.Warnings.Add($"{step} {a.EmployeeId} {a.Year}-{a.Month:00} → no period id or version available");
                    break;
                }

                if (step == PeriodLoadPlanner.PeriodStep.Approve)
                {
                    var (apStatus, apBody) = await decider.ApprovePeriodAsync(actTarget, actVersion, ct);
                    if (apStatus == HttpStatusCode.OK) result.PeriodsApproved++;
                    else
                    {
                        result.PeriodOutcomeFailures++;
                        result.Warnings.Add($"approve {a.EmployeeId} → {(int)apStatus} {Trunc(apBody)}");
                    }
                }
                else // PeriodStep.Reject
                {
                    var (rjStatus, rjBody) = await decider.RejectPeriodAsync(actTarget, "Demo: returneret til korrektion.", actVersion, ct);
                    if (rjStatus == HttpStatusCode.OK) result.PeriodsRejected++;
                    else
                    {
                        result.PeriodOutcomeFailures++;
                        result.Warnings.Add($"reject {a.EmployeeId} → {(int)rjStatus} {Trunc(rjBody)}");
                    }
                }
            }
        }
        _log($"  absences={result.AbsencesSaved}, allocations={result.AllocationsSaved}, workDays={result.WorkDaysSaved}, " +
             $"monthsAlreadyComplete={result.MonthsAlreadyComplete}, sent={result.PeriodsSent}, " +
             $"alreadyInTargetState={result.PeriodsAlreadyInTargetState}, alreadySent(409)={result.PeriodsAlreadySent}, " +
             $"approved={result.PeriodsApproved}, rejected={result.PeriodsRejected}, outcomeFailures={result.PeriodOutcomeFailures}");
    }

    // ── Vikars: probe the GET first (idempotent), then create ──
    private async Task CreateVikarsAsync(LoadResult result, CancellationToken ct)
    {
        _log($"Creating {_manifest.Vikars.Count} vikar assignments ...");
        foreach (var v in _manifest.Vikars)
        {
            var (getStatus, getBody) = await _api.GetVikarAsync(v.ManagerId, ct);
            if (getStatus == HttpStatusCode.OK && VikarAlreadyActive(getBody))
            {
                result.VikarsSkipped++;
                continue;
            }

            var (status, body) = await _api.CreateVikarAsync(v.ManagerId, new
            {
                vikarUserId = v.VikarUserId,
                effectiveTo = v.EffectiveTo,
                reason = v.Reason,
            }, ct);
            if (status == HttpStatusCode.OK || status == HttpStatusCode.Created)
                result.VikarsCreated++;
            else if (status == HttpStatusCode.Conflict)
                result.VikarsSkipped++;
            else
                result.Warnings.Add($"vikar {v.ManagerId}->{v.VikarUserId} → {(int)status} {Trunc(body)}");
        }
        _log($"  vikars created={result.VikarsCreated}, skipped(existing)={result.VikarsSkipped}");
    }

    private static bool VikarAlreadyActive(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            // The GET returns the active vikar row when present; a null/empty vikar field ⇒ none.
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("vikarUserId", out var vu) && vu.ValueKind == JsonValueKind.String)
                    return true;
                if (root.TryGetProperty("activeVikar", out var av) && av.ValueKind == JsonValueKind.Object)
                    return true;
            }
            return false;
        }
        catch (JsonException) { return false; }
    }

    // ── Messy cases: most are FLAGS in the manifest (durable notes) the loader records as
    //    applied without further API calls; the cross-styrelse + agreement-change scripts would
    //    require destructive multi-step flows that are intentionally left as documented manual
    //    follow-ups (so re-running load never corrupts state). We count them as "present". ──
    private Task ApplyMessyCasesAsync(LoadResult result, CancellationToken ct)
    {
        result.MessyApplied = _manifest.MessyCases.Count;
        _log($"  messy cases present in manifest={result.MessyApplied} (scripted/flagged; destructive steps are documented manual follow-ups)");
        return Task.CompletedTask;
    }

    private static string Trunc(string s) => s.Length > 200 ? s[..200] + "…" : s;
}
