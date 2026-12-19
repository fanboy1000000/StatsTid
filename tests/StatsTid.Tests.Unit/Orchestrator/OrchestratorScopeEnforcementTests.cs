using System.Text.Json;
using StatsTid.Orchestrator.Contracts;
using StatsTid.Orchestrator.Services;

namespace StatsTid.Tests.Unit.Orchestrator;

/// <summary>
/// Tests for TASK-1901 (Codex BLOCKER on S18 remediation): the orchestrator's
/// <c>/api/orchestrator/execute</c> endpoint must reject requests whose
/// caller-supplied target employeeId is outside the caller's scope BEFORE any
/// task record is persisted.
///
/// The endpoint delegates the full pre-persistence gate to
/// <see cref="OrchestratorScopeHelpers.EvaluateAccessAsync"/>, so these tests
/// exercise that method directly with a fake scope-check delegate. Doing it
/// this way pins the four scope-decision branches the SPRINT-19 validation
/// criteria call out — Employee self / Employee cross-user / LocalAdmin in-scope
/// / LocalAdmin out-of-scope — without standing up the orchestrator service or
/// its DB. The actual scope-check semantics (ownership for Employee, materialized-
/// path coverage for higher roles) are encoded in
/// <c>OrgScopeValidator.ValidateEmployeeAccessAsync</c> and exhaustively pinned
/// by <c>Sprint7ScopeTests</c>; these tests cover the orchestrator-layer wiring
/// (allow-list + identity extraction + delegate invocation + decision shape).
///
/// Layered coverage:
///  1. <c>EvaluateAccessAsync_*</c> — gate decision branches.
///  2. <c>ExtractEmployeeId_*</c> — helper contract for the one allow-listed payload shape
///     (rule-evaluation); every other task type, a retired one included, extracts null.
///  3. <c>EvaluateAccessAsync_Rejects*</c> — the allow-list refusal, decided before any scope
///     check and so before anything is stored.
/// </summary>
public class OrchestratorScopeEnforcementTests
{
    // ============================================================
    // EvaluateAccessAsync — decision-branch coverage (TASK-1901 BLOCKER)
    // ============================================================

    // S150 TASK-15074-T: the one place this class spells the retired task type. The facts that name it
    // pin the retirement itself (refused by name; extracts no subject); every other fact uses rule-evaluation.
    private const string RetiredTaskType = "weekly-calculation";

    private static ExecuteRequest MakeRuleEvaluationRequest(string? employeeId)
    {
        var idMember = employeeId is null ? "" : $"\"employeeId\": \"{employeeId}\", ";
        var json = $$"""
        {
            "ruleId": "NORM_CHECK_37H",
            "profile": { {{idMember}}"agreementCode": "AC" },
            "periodStart": "2026-05-01",
            "periodEnd": "2026-05-07"
        }
        """;
        var parameters = JsonSerializer.Deserialize<Dictionary<string, object>>(json)!;
        return new ExecuteRequest { TaskType = "rule-evaluation", Parameters = parameters };
    }

    /// <summary>
    /// Scope-check stub that records the employeeId it was called with so the
    /// test can assert the gate forwarded the right target. Returns the canned
    /// outcome regardless of input.
    /// </summary>
    private sealed class FakeScopeCheck
    {
        public string? CalledWith { get; private set; }
        public int CallCount { get; private set; }

        public Func<string, CancellationToken, Task<(bool Allowed, string? Reason)>> AsDelegate(
            bool allowed, string? reason = null)
            => (id, _) =>
            {
                CalledWith = id;
                CallCount++;
                return Task.FromResult((allowed, reason));
            };
    }

    [Fact]
    public async Task EvaluateAccessAsync_EmployeeSelfScope_Allows()
    {
        // Branch 1: Employee accessing their own employeeId. The scope-check
        // delegate (production: OrgScopeValidator) returns (true, null). Gate
        // must forward the target id and return Allow.
        var request = MakeRuleEvaluationRequest("USR01");
        var scope = new FakeScopeCheck();

        var decision = await OrchestratorScopeHelpers.EvaluateAccessAsync(
            request, scope.AsDelegate(allowed: true), CancellationToken.None);

        Assert.True(decision.Allowed);
        Assert.Equal(200, decision.StatusCode);
        Assert.Null(decision.ErrorBody);
        Assert.Equal("USR01", scope.CalledWith);
        Assert.Equal(1, scope.CallCount);
    }

    [Fact]
    public async Task EvaluateAccessAsync_EmployeeCrossUser_Denies()
    {
        // Branch 2: Employee target outside own ownership. Production validator
        // returns (false, "Employee can only access own data"); gate must turn
        // that into a 403 carrying the reason.
        var request = MakeRuleEvaluationRequest("USR02");
        var scope = new FakeScopeCheck();

        var decision = await OrchestratorScopeHelpers.EvaluateAccessAsync(
            request,
            scope.AsDelegate(allowed: false, reason: "Employee can only access own data"),
            CancellationToken.None);

        Assert.False(decision.Allowed);
        Assert.Equal(403, decision.StatusCode);
        Assert.NotNull(decision.ErrorBody);
        Assert.Equal("USR02", scope.CalledWith);
        var body = SerializeErrorBody(decision.ErrorBody!);
        Assert.Contains("Access denied", body);
        Assert.Contains("Employee can only access own data", body);
        Assert.Contains("USR02", body);
    }

    [Fact]
    public async Task EvaluateAccessAsync_LocalAdminInScope_Allows()
    {
        // Branch 3: LocalAdmin whose materialized-path scope covers the target's
        // org. Validator returns (true, null) and the gate must forward the
        // nested rule-evaluation profile.employeeId.
        var request = MakeRuleEvaluationRequest("USR42");
        var scope = new FakeScopeCheck();

        var decision = await OrchestratorScopeHelpers.EvaluateAccessAsync(
            request, scope.AsDelegate(allowed: true), CancellationToken.None);

        Assert.True(decision.Allowed);
        Assert.Equal("USR42", scope.CalledWith);
    }

    [Fact]
    public async Task EvaluateAccessAsync_LocalAdminOutOfScope_Denies()
    {
        // Branch 4: LocalAdmin whose scope does NOT cover the target's org.
        // Validator returns (false, "Actor scope does not cover target organization").
        var request = MakeRuleEvaluationRequest("USR42");
        var scope = new FakeScopeCheck();

        var decision = await OrchestratorScopeHelpers.EvaluateAccessAsync(
            request,
            scope.AsDelegate(allowed: false, reason: "Actor scope does not cover target organization"),
            CancellationToken.None);

        Assert.False(decision.Allowed);
        Assert.Equal(403, decision.StatusCode);
        Assert.Equal("USR42", scope.CalledWith);
        Assert.Contains("Actor scope does not cover target organization", SerializeErrorBody(decision.ErrorBody!));
    }

    [Fact]
    public async Task EvaluateAccessAsync_RejectsPayrollExportTaskType_WithoutCallingScopeCheck()
    {
        // Allow-list rejection: payroll-export is NOT in the /execute allow-list. (S147 SEC-054: it was once a
        // TaskDispatcher route, intentionally unreachable via /execute because it would let any Employee push a task
        // record under their own JWT before the GlobalAdminOnly guard on /api/payroll/export rejected the dispatch; the
        // task type and the route are both retired, and a retired type must stay refused.) Scope check must NOT be
        // invoked; the rejection happens before any per-employee work.
        var request = new ExecuteRequest
        {
            TaskType = "payroll-export",
            Parameters = new Dictionary<string, object> { ["employeeId"] = "USR01" }
        };
        var scope = new FakeScopeCheck();

        var decision = await OrchestratorScopeHelpers.EvaluateAccessAsync(
            request, scope.AsDelegate(allowed: true), CancellationToken.None);

        Assert.False(decision.Allowed);
        Assert.Equal(403, decision.StatusCode);
        Assert.Equal(0, scope.CallCount);
        var body = SerializeErrorBody(decision.ErrorBody!);
        Assert.Contains("Task type not allowed", body);
        Assert.Contains("payroll-export", body);
    }

    /// <summary>
    /// S150 TASK-15074-T — kind F (local). The retired weekly-calculation task type is refused 403 by name before any
    /// scope check, and so before the Orchestrator stores a task record (ADR-043; the task computed with compiled rules,
    /// QUAL-262; AC-3.4 "the weekly pipeline's task type refused"). The request carries the old top-level employeeId.
    /// Red conditions: (1) on the parent the type is allow-listed, the request is allowed and the scope check runs
    /// (CallCount 1); (2) the mutation "the type put back on the allow-list only" refuses with "Missing target employeeId"
    /// (the extraction arm is gone), so only the EXACT body — the error text and the taskType — tells the two refusals
    /// apart; a status-only assertion would stay green under it.
    /// </summary>
    [Fact]
    public async Task EvaluateAccessAsync_RejectsRetiredWeeklyCalculationTaskType_ByName_WithoutCallingScopeCheck()
    {
        var request = new ExecuteRequest
        {
            TaskType = RetiredTaskType,
            Parameters = new Dictionary<string, object> { ["employeeId"] = "USR01", ["agreementCode"] = "AC" }
        };
        var scope = new FakeScopeCheck();

        var decision = await OrchestratorScopeHelpers.EvaluateAccessAsync(
            request, scope.AsDelegate(allowed: true), CancellationToken.None);

        Assert.False(decision.Allowed);
        Assert.Equal(403, decision.StatusCode);
        Assert.Equal(0, scope.CallCount);
        Assert.Equal(
            $$"""{"error":"Task type not allowed via /api/orchestrator/execute","taskType":"{{RetiredTaskType}}","allowedTaskTypes":["rule-evaluation"]}""",
            SerializeErrorBody(decision.ErrorBody!));
    }

    [Fact]
    public async Task EvaluateAccessAsync_RejectsExternalIntegrationTaskType_WithoutCallingScopeCheck()
    {
        // Allow-list rejection: external-integration → /api/external/send is now
        // floored at GlobalAdminOnly (SEC-023), but it stays excluded from /execute
        // because the Orchestrator persists a task record pre-dispatch — a non-admin
        // caller could still poison the audit log. Same null-call contract for the
        // scope-check delegate.
        var request = new ExecuteRequest
        {
            TaskType = "external-integration",
            Parameters = new Dictionary<string, object> { ["employeeId"] = "USR01" }
        };
        var scope = new FakeScopeCheck();

        var decision = await OrchestratorScopeHelpers.EvaluateAccessAsync(
            request, scope.AsDelegate(allowed: true), CancellationToken.None);

        Assert.False(decision.Allowed);
        Assert.Equal(403, decision.StatusCode);
        Assert.Equal(0, scope.CallCount);
        Assert.Contains("external-integration", SerializeErrorBody(decision.ErrorBody!));
    }

    [Fact]
    public async Task EvaluateAccessAsync_RejectsUnknownTaskType_WithoutCallingScopeCheck()
    {
        // Defence in depth: any task type not on the explicit allow-list must
        // 403. This guards against future TaskDispatcher additions silently
        // becoming reachable through /execute.
        var request = new ExecuteRequest
        {
            TaskType = "compliance-check",
            Parameters = new Dictionary<string, object> { ["employeeId"] = "USR01" }
        };
        var scope = new FakeScopeCheck();

        var decision = await OrchestratorScopeHelpers.EvaluateAccessAsync(
            request, scope.AsDelegate(allowed: true), CancellationToken.None);

        Assert.False(decision.Allowed);
        Assert.Equal(0, scope.CallCount);
    }

    [Fact]
    public async Task EvaluateAccessAsync_RejectsAllowListedTaskTypeMissingEmployeeId()
    {
        // Null-fall-through closure: an allow-listed task type whose parameters
        // lack an identity-bearing field must 403, NOT pass through. Pre-fix the
        // gate let null-id requests reach loop.ExecuteAsync — a task record
        // would be persisted before any downstream rejection. Since the
        // allow-listed task type (rule-evaluation) is required to carry an
        // identity, this is a malformed-request rejection.
        var request = MakeRuleEvaluationRequest(employeeId: null);
        var scope = new FakeScopeCheck();

        var decision = await OrchestratorScopeHelpers.EvaluateAccessAsync(
            request, scope.AsDelegate(allowed: true), CancellationToken.None);

        Assert.False(decision.Allowed);
        Assert.Equal(403, decision.StatusCode);
        Assert.Equal(0, scope.CallCount);
        Assert.Contains("Missing target employeeId", SerializeErrorBody(decision.ErrorBody!));
    }

    [Fact]
    public async Task EvaluateAccessAsync_AllowDecisionIsTheCanonicalSingleton()
    {
        // The Allow path must return the static singleton so callers can
        // pattern-match on identity if they want. Pin the contract.
        var request = MakeRuleEvaluationRequest("USR01");
        var scope = new FakeScopeCheck();

        var decision = await OrchestratorScopeHelpers.EvaluateAccessAsync(
            request, scope.AsDelegate(allowed: true), CancellationToken.None);

        Assert.Same(OrchestratorAccessDecision.Allow, decision);
    }

    [Fact]
    public void IsAllowedExecuteTaskType_CoversAllowedAndRejectsOthers()
    {
        Assert.True(OrchestratorScopeHelpers.IsAllowedExecuteTaskType("rule-evaluation"));
        Assert.False(OrchestratorScopeHelpers.IsAllowedExecuteTaskType(RetiredTaskType));
        Assert.False(OrchestratorScopeHelpers.IsAllowedExecuteTaskType("payroll-export"));
        Assert.False(OrchestratorScopeHelpers.IsAllowedExecuteTaskType("external-integration"));
        Assert.False(OrchestratorScopeHelpers.IsAllowedExecuteTaskType(null));
        Assert.False(OrchestratorScopeHelpers.IsAllowedExecuteTaskType(""));
    }

    [Fact]
    public void AllowedExecuteTaskTypes_IsTheSingleSourceOfTruth()
    {
        // Pin the allow-list contents so any future additions are deliberate
        // (and force the corresponding identity-extraction + test work). If
        // this assertion needs updating, also update ExtractEmployeeId and
        // OrchestratorScopeEnforcementTests. S150 TASK-15074-T: exactly one type.
        Assert.Equal(
            new[] { "rule-evaluation" },
            OrchestratorScopeHelpers.AllowedExecuteTaskTypes);
    }

    private static string SerializeErrorBody(object body) =>
        JsonSerializer.Serialize(body);

    // ============================================================
    // ExtractEmployeeId — per-task-type payload-shape contract
    // ============================================================
    // These pin the helper's contract directly so the gate-level tests above
    // can rely on it without re-asserting JSON shape every time.
    //
    // Codex first-pass S19 review found that the original (task-type-blind)
    // helper preferred top-level over nested unconditionally — letting a
    // caller satisfy ValidateEmployeeAccessAsync with their own id while the
    // RuleEngine consumed `request.Profile.EmployeeId` from the nested
    // payload. The fix makes the helper task-type-aware so the gate
    // validates the SAME id the downstream consumer reads, and rejects
    // requests whose two id fields disagree.

    // ---- rule-evaluation: nested profile.employeeId only -------------------

    [Fact]
    public void ExtractEmployeeId_RuleEvaluation_ReadsNestedProfileEmployeeId()
    {
        // Production shape RuleEngine /api/rules/evaluate consumes via
        // request.Profile.EmployeeId. THIS is the field the gate must check
        // for rule-evaluation; the prior top-level-wins helper let a caller
        // satisfy the gate with one id while the rule engine used another.
        // (Historical Backend caller /api/time-entries/calculate was deleted
        // in S33 TASK-3310 per ADR-023 D6 — orchestrator /execute remains the
        // live entry point.)
        const string json = """
        {
            "ruleId": "NORM_CHECK_37H",
            "profile": {
                "employeeId": "USR01",
                "agreementCode": "AC",
                "okVersion": "OK26",
                "weeklyNormHours": 37.0,
                "employmentCategory": "Standard",
                "partTimeFraction": 1.0
            },
            "periodStart": "2026-05-01",
            "periodEnd": "2026-05-07"
        }
        """;
        var parameters = JsonSerializer.Deserialize<Dictionary<string, object>>(json)!;

        var extraction = OrchestratorScopeHelpers.ExtractEmployeeId("rule-evaluation", parameters);

        Assert.Equal("USR01", extraction.EmployeeId);
        Assert.False(extraction.Conflict);
    }

    [Fact]
    public void ExtractEmployeeId_RuleEvaluation_IgnoresUnrelatedTopLevelEmployeeId()
    {
        // Production rule-evaluation payloads do not carry a top-level
        // employeeId. If a benign caller does include one (and it matches the
        // nested id), the helper must still return the nested value — that is
        // the field the rule engine reads. The mismatch case is covered by
        // the conflict tests below.
        const string json = """
        {
            "ruleId": "NORM_CHECK_37H",
            "employeeId": "USR01",
            "profile": { "employeeId": "USR01", "agreementCode": "AC", "okVersion": "OK26" }
        }
        """;
        var parameters = JsonSerializer.Deserialize<Dictionary<string, object>>(json)!;

        var extraction = OrchestratorScopeHelpers.ExtractEmployeeId("rule-evaluation", parameters);

        Assert.Equal("USR01", extraction.EmployeeId);
        Assert.False(extraction.Conflict);
    }

    [Fact]
    public void ExtractEmployeeId_RuleEvaluation_NullWhenNestedMissing()
    {
        // For rule-evaluation, a missing nested profile.employeeId must NOT
        // fall back to a present top-level id — the rule engine reads
        // profile.employeeId regardless, so falling back would re-introduce
        // the gate/downstream-mismatch the BLOCKER fix closed.
        const string json = """{ "ruleId": "NORM_CHECK_37H", "employeeId": "USR01" }""";
        var parameters = JsonSerializer.Deserialize<Dictionary<string, object>>(json)!;

        var extraction = OrchestratorScopeHelpers.ExtractEmployeeId("rule-evaluation", parameters);

        Assert.Null(extraction.EmployeeId);
        Assert.False(extraction.Conflict);
    }

    [Fact]
    public void ExtractEmployeeId_RuleEvaluation_HandlesProfileEmployeeIdRegardlessOfCasing()
    {
        const string json = """{ "profile": { "EmployeeId": "USR42" } }""";
        var parameters = JsonSerializer.Deserialize<Dictionary<string, object>>(json)!;

        var extraction = OrchestratorScopeHelpers.ExtractEmployeeId("rule-evaluation", parameters);

        Assert.Equal("USR42", extraction.EmployeeId);
    }

    [Fact]
    public void ExtractEmployeeId_RuleEvaluation_NullWhenProfilePresentButLacksEmployeeId()
    {
        const string json = """{ "profile": { "agreementCode": "AC", "okVersion": "OK26" } }""";
        var parameters = JsonSerializer.Deserialize<Dictionary<string, object>>(json)!;

        var extraction = OrchestratorScopeHelpers.ExtractEmployeeId("rule-evaluation", parameters);

        Assert.Null(extraction.EmployeeId);
    }

    [Fact]
    public void ExtractEmployeeId_RuleEvaluation_NullWhenProfileIsNotAnObject()
    {
        const string jsonString = """{ "profile": "not-an-object" }""";
        const string jsonArray = """{ "profile": [] }""";
        const string jsonNull = """{ "profile": null }""";

        foreach (var json in new[] { jsonString, jsonArray, jsonNull })
        {
            var parameters = JsonSerializer.Deserialize<Dictionary<string, object>>(json)!;
            var extraction = OrchestratorScopeHelpers.ExtractEmployeeId("rule-evaluation", parameters);
            Assert.Null(extraction.EmployeeId);
            Assert.False(extraction.Conflict);
        }
    }

    [Fact]
    public void ExtractEmployeeId_RuleEvaluation_NullWhenNestedEmployeeIdEmptyOrNonString()
    {
        const string jsonEmpty = """{ "profile": { "employeeId": "" } }""";
        const string jsonNumber = """{ "profile": { "employeeId": 12345 } }""";
        const string jsonWhitespace = """{ "profile": { "employeeId": "   " } }""";

        Assert.Null(OrchestratorScopeHelpers.ExtractEmployeeId(
            "rule-evaluation", JsonSerializer.Deserialize<Dictionary<string, object>>(jsonEmpty)!).EmployeeId);
        Assert.Null(OrchestratorScopeHelpers.ExtractEmployeeId(
            "rule-evaluation", JsonSerializer.Deserialize<Dictionary<string, object>>(jsonNumber)!).EmployeeId);
        Assert.Null(OrchestratorScopeHelpers.ExtractEmployeeId(
            "rule-evaluation", JsonSerializer.Deserialize<Dictionary<string, object>>(jsonWhitespace)!).EmployeeId);
    }

    // ---- conflict detection (Codex first-pass BLOCKER closure) -------------

    [Fact]
    public void ExtractEmployeeId_RuleEvaluation_RejectsTopLevelVsNestedMismatch()
    {
        // The BLOCKER vector: caller passes their own id at top-level (to
        // satisfy the gate against their own scope) and the victim id in the
        // nested profile (which the rule engine actually consumes). Helper
        // must report a Conflict, NOT silently pick one.
        const string json = """
        {
            "employeeId": "ATTACKER",
            "profile": { "employeeId": "VICTIM" }
        }
        """;
        var parameters = JsonSerializer.Deserialize<Dictionary<string, object>>(json)!;

        var extraction = OrchestratorScopeHelpers.ExtractEmployeeId("rule-evaluation", parameters);

        Assert.True(extraction.Conflict);
        Assert.Null(extraction.EmployeeId);
        Assert.NotNull(extraction.Reason);
    }

    [Fact]
    public async Task EvaluateAccessAsync_RuleEvaluation_RejectsTopLevelVsNestedMismatch_BeforeScopeCheck()
    {
        // End-to-end through the gate: a conflict request must 403 BEFORE
        // calling the scope-check delegate. Critical because the bypass
        // depended on the gate calling scope-check with the attacker's id and
        // returning Allow — closing the conflict at the helper level is only
        // useful if the endpoint short-circuits on it.
        const string json = """
        {
            "ruleId": "NORM_CHECK_37H",
            "employeeId": "ATTACKER",
            "profile": { "employeeId": "VICTIM" }
        }
        """;
        var parameters = JsonSerializer.Deserialize<Dictionary<string, object>>(json)!;
        var request = new ExecuteRequest { TaskType = "rule-evaluation", Parameters = parameters };
        var scope = new FakeScopeCheck();

        var decision = await OrchestratorScopeHelpers.EvaluateAccessAsync(
            request, scope.AsDelegate(allowed: true), CancellationToken.None);

        Assert.False(decision.Allowed);
        Assert.Equal(403, decision.StatusCode);
        Assert.Equal(0, scope.CallCount);  // scope check must NOT have been invoked
        var body = SerializeErrorBody(decision.ErrorBody!);
        Assert.Contains("Conflicting target employeeId", body);
    }

    // ---- general null-safety -----------------------------------------------

    [Fact]
    public void ExtractEmployeeId_NullParameters_ReturnsNullEmployeeIdNoConflict()
    {
        var extraction = OrchestratorScopeHelpers.ExtractEmployeeId("rule-evaluation", null!);

        Assert.Null(extraction.EmployeeId);
        Assert.False(extraction.Conflict);
    }

    // S150 TASK-15074-T — kind F for the retired row (local): on the parent the weekly type extracted its top-level id.
    [Theory]
    [InlineData("unknown-task-type")]
    [InlineData(RetiredTaskType)]
    public void ExtractEmployeeId_UnknownTaskType_ReturnsNullEmployeeId(string taskType)
    {
        // Defence in depth: the helper is task-type-aware and only knows
        // rule-evaluation. Any other task type, a retired one included, returns
        // null (which the endpoint treats as 403). This means future task
        // types REQUIRE deliberate addition here AND in the allow-list AND in
        // the corresponding test class — no silent default to "use top-level".
        var parameters = new Dictionary<string, object>
        {
            ["employeeId"] = "USR01",
            ["profile"] = JsonSerializer.SerializeToElement(new { employeeId = "USR01" })
        };

        var extraction = OrchestratorScopeHelpers.ExtractEmployeeId(taskType, parameters);

        Assert.Null(extraction.EmployeeId);
        Assert.False(extraction.Conflict);
    }
}
