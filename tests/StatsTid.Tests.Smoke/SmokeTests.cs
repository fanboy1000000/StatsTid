using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Config;

namespace StatsTid.Tests.Smoke;

/// <summary>
/// Smoke tests run against Docker Compose services.
/// Requires: docker compose up (from docker/ directory)
/// </summary>
public class SmokeTests
{
    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(30) };

    private const string BackendUrl = "http://localhost:5100";
    private const string RuleEngineUrl = "http://localhost:5200";
    private const string OrchestratorUrl = "http://localhost:5300";
    private const string PayrollUrl = "http://localhost:5400";
    private const string ExternalUrl = "http://localhost:5500";
    private const string MockPayrollUrl = "http://localhost:5600";
    private const string MockExternalUrl = "http://localhost:5700";

    // Matches the dev signing key in docker-compose.yml
    private const string JwtSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";

    private static string GenerateTestToken(string employeeId = "SMOKE001", string role = "GlobalAdmin", string orgId = "MIN01")
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(JwtSigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var scopes = JsonSerializer.Serialize(new[]
        {
            new { Role = role, OrgId = orgId, ScopeType = "GLOBAL" }
        });

        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(new[]
            {
                new Claim("sub", employeeId),
                new Claim("role", role),
                new Claim("org_id", orgId),
                new Claim("agreement_code", "AC"),
                new Claim("scopes", scopes),
            }),
            Expires = DateTime.UtcNow.AddHours(1),
            Issuer = "statstid",
            Audience = "statstid",
            SigningCredentials = credentials,
        };

        var handler = new JsonWebTokenHandler();
        return handler.CreateToken(descriptor);
    }

    private HttpRequestMessage WithAuth(HttpRequestMessage request)
    {
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", GenerateTestToken());
        return request;
    }

    [Fact]
    public async Task AllServices_HealthCheck_ReturnsHealthy()
    {
        var urls = new[] { BackendUrl, RuleEngineUrl, OrchestratorUrl, PayrollUrl, ExternalUrl, MockPayrollUrl, MockExternalUrl };

        foreach (var url in urls)
        {
            var response = await _client.GetAsync($"{url}/health");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("healthy", body.GetProperty("status").GetString());
        }
    }

    [Fact]
    public async Task RuleEngine_EvaluateNormCheck_ReturnsResult()
    {
        var request = new
        {
            ruleId = "NORM_CHECK_37H",
            profile = new
            {
                employeeId = "SMOKE001",
                agreementCode = "AC",
                okVersion = "OK24",
                weeklyNormHours = 37.0m,
                employmentCategory = "Standard",
                partTimeFraction = 1.0m
            },
            entries = new[]
            {
                new { employeeId = "SMOKE001", date = "2024-04-01", hours = 7.4m, agreementCode = "AC", okVersion = "OK24" },
                new { employeeId = "SMOKE001", date = "2024-04-02", hours = 7.4m, agreementCode = "AC", okVersion = "OK24" },
                new { employeeId = "SMOKE001", date = "2024-04-03", hours = 7.4m, agreementCode = "AC", okVersion = "OK24" },
                new { employeeId = "SMOKE001", date = "2024-04-04", hours = 7.4m, agreementCode = "AC", okVersion = "OK24" },
                new { employeeId = "SMOKE001", date = "2024-04-05", hours = 7.4m, agreementCode = "AC", okVersion = "OK24" },
            },
            periodStart = "2024-04-01",
            periodEnd = "2024-04-07",
            // S148 BC-P5 (ADR-043 D12): the engine computes only with the configuration the request carries and answers a
            // request without one 400; the compiled AC/OK24 config is the one the profile above names.
            config = CentralAgreementConfigs.GetConfig("AC", "OK24"),
        };

        var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{RuleEngineUrl}/api/rules/evaluate")
        {
            Content = JsonContent.Create(request)
        };
        WithAuth(httpRequest);

        var response = await _client.SendAsync(httpRequest);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(result.GetProperty("success").GetBoolean());
        Assert.Equal("NORM_CHECK_37H", result.GetProperty("ruleId").GetString());
    }

    [Fact]
    public async Task Backend_RegisterAndRetrieveTimeEntry()
    {
        // S148 R-20 re-point: POST /api/time-entries is retired; the surviving time-entry writer
        // is the Skema save. OrgScopeValidator deny-before-GLOBAL (S64 census): a GlobalAdmin
        // saving for a NEVER-SEEDED target gets 403 ("Target employee not found"), so target an
        // init.sql-seeded employee (emp001, org STY01, agreement_code AC).
        const string seededEmployeeId = "emp001";

        // A unique far-future month per run (the in-file picker) on a WEEKDAY: PayrollCalcAuditSmokeTests
        // approves emp001's February/March 2026, so a save there would answer 409 (period lock), and a
        // fresh far-future month never carries a lock or a quota from another run.
        var (year, month, ferieDay, _) = PickUniqueFutureWeekdays();
        var entryDate = AddWorkingDays(new DateOnly(year, month, ferieDay), 3); // distinct from the ferie/care days; stays in the month (S150 R-D64: the helper counts working days)
        var entryDateText = entryDate.ToString("yyyy-MM-dd");

        var saveRequest = new HttpRequestMessage(HttpMethod.Post, $"{BackendUrl}/api/skema/{seededEmployeeId}/save")
        {
            Content = JsonContent.Create(new
            {
                year = entryDate.Year,
                month = entryDate.Month,
                entries = new[] { new { date = entryDateText, projectCode = "SMOKE-PROJ", hours = 7.4m } },
            })
        };
        WithAuth(saveRequest);

        var saveResponse = await _client.SendAsync(saveRequest);
        Assert.Equal(HttpStatusCode.OK, saveResponse.StatusCode);

        var getRequest = new HttpRequestMessage(HttpMethod.Get, $"{BackendUrl}/api/time-entries/{seededEmployeeId}");
        WithAuth(getRequest);

        var getResponse = await _client.SendAsync(getRequest);
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);

        // A write round-trips: the entry just saved is in the read (not merely "some entry exists").
        var entries = await getResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(entries.EnumerateArray(), e =>
            (e.GetProperty("date").GetString() ?? string.Empty).StartsWith(entryDateText, StringComparison.Ordinal)
            && e.GetProperty("hours").GetDecimal() == 7.4m);
    }

    [Fact]
    public async Task Backend_RegisterTimeEntry_UnknownTarget_Forbidden()
    {
        // S148 R-20 re-point: the write is the Skema save (POST /api/time-entries is retired).
        // OrgScopeValidator deny-before-GLOBAL (S64 census): even a GlobalAdmin is denied a
        // save against a target employee that does not exist — the non-Employee actor's scope
        // check resolves the target user and returns "Target employee not found" (403) BEFORE the
        // GLOBAL scope short-circuit and before the subject read. SMOKE002 is never seeded, so
        // this pins the 403 contract.
        var saveRequest = new HttpRequestMessage(HttpMethod.Post, $"{BackendUrl}/api/skema/SMOKE002/save")
        {
            Content = JsonContent.Create(new
            {
                year = 2024,
                month = 4,
                entries = new[] { new { date = "2024-04-01", projectCode = "SMOKE-PROJ", hours = 7.4m } },
            })
        };
        WithAuth(saveRequest);

        var saveResponse = await _client.SendAsync(saveRequest);
        Assert.Equal(HttpStatusCode.Forbidden, saveResponse.StatusCode);
    }

    [Fact]
    public async Task MockPayroll_ReceivesExport()
    {
        var payload = new { employeeId = "SMOKE003", wageType = "SLS_0110", hours = 37.0m };
        var response = await _client.PostAsJsonAsync($"{MockPayrollUrl}/api/payroll/receive", payload);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(result.GetProperty("success").GetBoolean());
    }

    // ── S73 / TASK-7303 (R6) — the composed-stack backend→rule-engine hop probe ──
    //
    // THE test that would have caught the 2026-06-13 incident: the Backend's rule-engine
    // calls carried no bearer in the composed stack, so the rule engine answered 401 and
    // the Backend mapped that to a fail-closed 503 on the user's valid registration (and,
    // silently, on the compliance warnings — they just never loaded). TASK-7300 wired the
    // forwarding handler; this smoke test is the standing proof that the hop stays alive in
    // the COMPOSED stack at the real ports (the unit/regression suites stub the rule engine
    // and therefore could never see this wiring drift).
    //
    // THREE assertions, in a deliberate order:
    //   (1) HOP PROOF — a valid PARTIAL ferie (VACATION 3h, below the 7.4h day norm; VACATION
    //       is NOT full-day-only) persists 200 and is retrievable via the month GET. This leg
    //       and ONLY this leg discriminates the hop: VACATION routes through the rule engine's
    //       /api/rules/validate-entitlement, and the incident-verified fail-closed mapping
    //       turns a rule-engine non-2xx into a 503 here — so a 200 PROVES the rule engine
    //       answered 2xx through the forwarded bearer (R6 / Reviewer N4).
    //   (2) FULL-DAY RULE — a PARTIAL CARE_DAY (3.7h < the 7.4h norm) is rejected 422
    //       `absence_full_day_only` (TASK-7301). This is a BACKEND-LOCAL guard; it does NOT
    //       touch the rule engine and does NOT discriminate the hop (stated so the test is
    //       never misread or weakened by leg reordering).
    //   (3) COMPLIANCE HOP — the EU-WTD compliance-warnings endpoint (the SILENT half of the
    //       incident: warnings never loaded, no user-visible error) answers 200 with the result's
    //       shape, i.e. its backend→rule-engine /api/rules/check-compliance hop is alive.
    //
    // SELF-ISOLATION (R6 / Step-0b B4 + Step-7a B3): the dev stack is lived-in and this test
    // re-runs. Before S145 the absence save APPENDED a projection row and added to the VACATION
    // `used` balance on every save. Since S145 (TASK-14507) a Skema save replaces its cell and moves
    // `used` by the signed change, so a same-cell re-save costs no quota. The isolation below
    // predates that and is kept: it is harmless and still keeps reruns independent. The VACATION
    // quota is per FERIEÅR. A prior implementation walked 10 fixed dates within a SINGLE far-future
    // year, so reruns shared that one year's 25-day quota and eventually depleted it (and a
    // same-minute rerun reused a date). The fix isolates by FERIEÅR: each run derives its
    // far-future YEAR from a MONOTONIC clock source — UtcNow whole-DAYS mapped into the
    // [2100, 8999] window — so the year only repeats after ~6900 DAYS (~19 years) of wall-clock,
    // and any two reruns within that span hit a DIFFERENT ferieår (replacing the Guid-hash-modulo-800
    // whose ~50% birthday collision after ~34 runs shared dates+quota — S73 Step-7a cycle-2 B3; and
    // the cycle-2 per-SECOND derivation whose modulo wrapped every ~6900 s ≈ 1h55m — cycle-3).
    // Same-day reruns share a year+date. Since S145 the re-save replaces the cell and costs no
    // further quota (before S145 each one appended ~0.4 day against the fresh 25-day ferieår quota),
    // so same-day reruns stay green; no deletion of real data.
    [Fact]
    public async Task Backend_RuleEngineHop_AbsenceAndCompliance_ComposedStack()
    {
        // emp001 (Jesper Andersen, STY01, AC, OK24) — init.sql-seeded; the EmployeeProfileSeeder
        // backfills a full-time live profile (weekly_norm 37.0 / fraction 1.0 ⇒ 7.4h day norm)
        // covering all dates, so the partial-ferie and full-day legs are well-defined. (emp005
        // is deliberately avoided — it carries 2026-06-13 incident probe residue.)
        const string employeeId = "emp001";

        // Unique far-future YEAR per run (NOT a date within one shared year): each run hits a
        // DISTINCT future ferieår, so the 25-day VACATION quota never accumulates across runs and
        // the test is genuinely self-isolating on a lived-in stack (R6). Both the ferie and the
        // care-day rows live in the SAME month so a single month GET retrieves the ferie row.
        var (year, month, ferieDay, careDay) = PickUniqueFutureWeekdays();

        // ── (1) HOP PROOF: a valid partial ferie persists 200 + is retrievable ──
        var ferieSave = new
        {
            year,
            month,
            absences = new[] { new { date = $"{year:D4}-{month:D2}-{ferieDay:D2}", absenceType = "VACATION", hours = 3.0m } }
        };
        var ferieRequest = new HttpRequestMessage(HttpMethod.Post, $"{BackendUrl}/api/skema/{employeeId}/save")
        {
            Content = JsonContent.Create(ferieSave)
        };
        WithAuth(ferieRequest);
        var ferieResponse = await _client.SendAsync(ferieRequest);
        // 200 ⇒ the backend→rule-engine validate-entitlement hop answered 2xx through the
        // forwarded bearer (a broken hop fail-closes to 503 here — THE incident signature).
        Assert.Equal(HttpStatusCode.OK, ferieResponse.StatusCode);

        var monthRequest = new HttpRequestMessage(
            HttpMethod.Get, $"{BackendUrl}/api/skema/{employeeId}/month?year={year}&month={month}");
        WithAuth(monthRequest);
        var monthResponse = await _client.SendAsync(monthRequest);
        Assert.Equal(HttpStatusCode.OK, monthResponse.StatusCode);

        var monthBody = await monthResponse.Content.ReadFromJsonAsync<JsonElement>();
        var ferieDate = $"{year:D4}-{month:D2}-{ferieDay:D2}";
        var ferieRetrieved = monthBody.GetProperty("absences").EnumerateArray().Any(a =>
            a.GetProperty("absenceType").GetString() == "VACATION"
            && (a.GetProperty("date").GetString() ?? string.Empty).StartsWith(ferieDate, StringComparison.Ordinal));
        Assert.True(ferieRetrieved, $"Saved VACATION absence on {ferieDate} was not retrievable via the month GET.");

        // ── (2) FULL-DAY RULE (backend-local; does NOT discriminate the hop): a partial
        //         CARE_DAY (3.7h < the 7.4h day norm) is rejected 422 `absence_full_day_only`. ──
        var careSave = new
        {
            year,
            month,
            absences = new[] { new { date = $"{year:D4}-{month:D2}-{careDay:D2}", absenceType = "CARE_DAY", hours = 3.7m } }
        };
        var careRequest = new HttpRequestMessage(HttpMethod.Post, $"{BackendUrl}/api/skema/{employeeId}/save")
        {
            Content = JsonContent.Create(careSave)
        };
        WithAuth(careRequest);
        var careResponse = await _client.SendAsync(careRequest);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, careResponse.StatusCode);
        var careBody = await careResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("absence_full_day_only", careBody.GetProperty("error").GetString());

        // ── (3) COMPLIANCE HOP (the SILENT half of the incident): the EU-WTD compliance
        //         endpoint's backend→rule-engine check-compliance hop is alive ⇒ 200 with the result's shape.
        //         Not merely "not 503": a refused configuration (500) or a refused record (500) would pass that. ──
        var complianceRequest = new HttpRequestMessage(
            HttpMethod.Get, $"{BackendUrl}/api/compliance/{employeeId}/period?year={year}&month={month}");
        WithAuth(complianceRequest);
        var complianceResponse = await _client.SendAsync(complianceRequest);
        Assert.Equal(HttpStatusCode.OK, complianceResponse.StatusCode);
        var compliance = await complianceResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("REST_PERIOD_CHECK", compliance.GetProperty("ruleId").GetString());
        Assert.Equal(employeeId, compliance.GetProperty("employeeId").GetString());
        // The hop's proof is the 200 and the result's shape, not a value: `success` is false on a real rest violation,
        // which a lived-in stack could hold in the month, so only its type is asserted (5a ruling U10).
        Assert.True(compliance.GetProperty("success").ValueKind is JsonValueKind.True or JsonValueKind.False);
        Assert.Equal(JsonValueKind.Array, compliance.GetProperty("violations").ValueKind);
        Assert.Equal(JsonValueKind.Array, compliance.GetProperty("warnings").ValueKind);
    }

    /// <summary>
    /// S148 BC-P6 (the S73 recorded debt, <c>docs/WORKFLOW.md:310</c>): the Backend to Rule Engine <c>check-overtime-governance</c>
    /// hop through the composed stack. <c>GET /api/overtime/emp001/governance</c> (emp001: AC, OK24, seeded) answers
    /// <b>200</b> with <c>ruleId</c> <c>OVERTIME_GOVERNANCE_CHECK</c>. The discriminating failure is the route's <b>503</b>
    /// ("Overtime governance check service unavailable"): a broken hop, a missing forwarded bearer, or an engine refusal (the
    /// route now sends the compiled config; a request without one is answered 400 by the engine, which the route turns
    /// into this 503) all land there. Read-only.
    /// </summary>
    [Fact]
    public async Task Backend_OvertimeGovernanceHop_ComposedStack()
    {
        var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"{BackendUrl}/api/overtime/emp001/governance?periodStart=2026-03-01&periodEnd=2026-03-31&overtimeHours=5");
        WithAuth(request);

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("OVERTIME_GOVERNANCE_CHECK", body.GetProperty("ruleId").GetString());
    }

    /// <summary>
    /// S148 BC-P6 / T-BC-3 (a): the Orchestrator's <c>rule-evaluation</c> path (POST <c>/api/orchestrator/execute</c>, which
    /// dispatches the caller's parameters to the Rule Engine's <c>evaluate</c> with the compiled config of the forwarded profile
    /// added, <c>TaskDispatcher.cs</c>): a <c>NORM_CHECK_37H</c> request for emp001 (AC, OK24) answers 200 with the task's
    /// status <c>completed</c>. The discriminating failure is status <c>failed</c> (HTTP 422): a refused config marks the task
    /// failed. Read-only (the task row is the Orchestrator's own record).
    /// </summary>
    [Fact]
    public async Task Orchestrator_RuleEvaluationPath_ComposedStack()
    {
        var parameters = new
        {
            ruleId = "NORM_CHECK_37H",
            profile = new
            {
                employeeId = "emp001",
                agreementCode = "AC",
                okVersion = "OK24",
                employmentCategory = "Standard",
                partTimeFraction = 1.0m,
            },
            entries = new[]
            {
                new { employeeId = "emp001", date = "2099-01-05", hours = 7.4m, agreementCode = "AC", okVersion = "OK24" },
            },
            periodStart = "2099-01-05",
            periodEnd = "2099-01-11",
        };

        var task = await ExecuteOrchestratorTaskAsync("rule-evaluation", parameters);

        Assert.Equal("completed", task.GetProperty("status").GetString());
    }

    /// <summary>
    /// S150 TASK-15074-T — kind F (CI-pending; Smoke runs only in CI; AC-3.4 "the weekly pipeline's task type refused").
    /// The retired <c>weekly-calculation</c> task type is refused by the Orchestrator's allow-list: the same POST
    /// <c>/api/orchestrator/execute</c> the pipeline once answered 200 to now answers <b>403</b> with the body
    /// <c>{"error":"Task type not allowed via /api/orchestrator/execute","taskType":"weekly-calculation",
    /// "allowedTaskTypes":["rule-evaluation"]}</c>, decided before any task record is stored. Red conditions: on the parent
    /// the pipeline runs and the answer is 200 with a completed task. A mutation that only put the type back on the
    /// allow-list would still refuse 403 ("Missing target employeeId"), so the exact <c>error</c> and <c>taskType</c> are
    /// asserted, not the status alone.
    /// </summary>
    [Fact]
    public async Task Orchestrator_WeeklyCalculationTask_RefusedByName_ComposedStack()
    {
        var parameters = new
        {
            employeeId = "emp001",
            agreementCode = "AC",
            okVersion = "OK24",
            periodStart = "2099-01-05",
            periodEnd = "2099-01-11",
            weeklyNormHours = 37.0m,
            partTimeFraction = 1.0m,
            previousFlexBalance = 0.0m,
        };
        var request = new HttpRequestMessage(HttpMethod.Post, $"{OrchestratorUrl}/api/orchestrator/execute")
        {
            Content = JsonContent.Create(new { taskType = "weekly-calculation", parameters }),
        };
        WithAuth(request);

        var response = await _client.SendAsync(request);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"expected 403 (task type refused), got {(int)response.StatusCode}: {body}");
        Assert.Equal("Task type not allowed via /api/orchestrator/execute", body.GetProperty("error").GetString());
        Assert.Equal("weekly-calculation", body.GetProperty("taskType").GetString());
        Assert.Equal(new[] { "rule-evaluation" }, body.GetProperty("allowedTaskTypes").EnumerateArray().Select(e => e.GetString()).ToArray());
    }

    private async Task<JsonElement> ExecuteOrchestratorTaskAsync(string taskType, object parameters)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"{OrchestratorUrl}/api/orchestrator/execute")
        {
            Content = JsonContent.Create(new { taskType, parameters }),
        };
        WithAuth(request);

        var response = await _client.SendAsync(request);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{taskType} expected 200 (task completed), got {(int)response.StatusCode}: {body}");
        return body;
    }

    /// <summary>
    /// Picks a UNIQUE-per-run far-future YEAR (so every run hits a distinct VACATION ferieår whose
    /// 25-day quota is fresh — no cross-run accumulation, no same-minute date collision; the R6/B3
    /// self-isolation contract) and two distinct WORKING DAYS in the SAME early month of that year (the
    /// ferie + care-day legs, retrievable via one month GET). Both days are guaranteed working days
    /// (<see cref="DanishCalendar.IsWorkingDay"/>: Mon–Fri and not a søgnehelligdag; S150 R-D64): a
    /// VACATION on a weekend or on Nytårsdag would be a non-working-day 422, since a weekday
    /// søgnehelligdag plans 0 hours (ADR-043 D1, S1-5), and a 0 h day would not trigger the full-day rule.
    /// </summary>
    private static (int Year, int Month, int FerieDay, int CareDay) PickUniqueFutureWeekdays()
    {
        // S73 Step-7a cycle-2 B3 — MONOTONIC year derivation, replacing the prior
        // Guid-hash-modulo-800 (which had only 800 buckets ⇒ ~50% birthday-paradox collision after
        // ~34 runs; colliding runs shared dates AND ferieår quota). DateTime.UtcNow.Ticks advances
        // ~10M/second, so any two SEQUENTIAL reruns more than one second apart map to a STRICTLY
        // INCREASING second-count and therefore a DIFFERENT year — consecutive runs always advance,
        // never collide. Quantising to whole seconds keeps the source coarse enough to be stable
        // within a single run while fine enough that no realistic rerun cadence repeats. The window
        // is 6900 wide ([2100, 9000) — inside DateOnly's year≤9999 limit and far beyond any dev
        // data). Per-DAY ticks ⇒ the year only repeats after ~6900 DAYS (~19 years) of wall-clock,
        // so no two reruns within ~19 years share a ferieår.
        const int WindowStart = 2100;
        const int WindowSpan = 6900; // 2100..8999 inclusive
        var dayTick = DateTime.UtcNow.Ticks / TimeSpan.TicksPerDay;
        var year = WindowStart + (int)((ulong)dayTick % (ulong)WindowSpan);

        // Anchor on the 1st of January of that year, then advance to the first working day. January 1
        // (Nytårsdag) is never one, and January holds no other søgnehelligdag (the movable ones follow
        // Easter, at the earliest 22 March), so +0..+1 working days stay inside January (same month — one GET).
        var anchor = new DateOnly(year, 1, 1);
        var ferie = AddWorkingDays(anchor, 0); // first working day on/after Jan 1
        var care = AddWorkingDays(ferie, 1);   // the next working day (distinct date, same month)

        return (ferie.Year, ferie.Month, ferie.Day, care.Day);
    }

    // S150 R-D64: working days (DanishCalendar), not weekdays — the run no longer depends on the weekday 1 January falls on.
    private static DateOnly AddWorkingDays(DateOnly start, int workingDays)
    {
        var d = start;
        var added = 0;
        while (added < workingDays)
        {
            d = d.AddDays(1);
            if (DanishCalendar.IsWorkingDay(d))
                added++;
        }
        // Ensure the start itself is a working day (a +0 caller relies on it; the anchor, 1 January, never is).
        while (!DanishCalendar.IsWorkingDay(d))
            d = d.AddDays(1);
        return d;
    }
}
