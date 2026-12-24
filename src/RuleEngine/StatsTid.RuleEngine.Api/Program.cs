using StatsTid.Auth;
using StatsTid.RuleEngine.Api.Contracts;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Models;

// The Copenhagen time-zone startup gate, first, as in the Backend (owner ruling OQ-11): a host
// that cannot resolve Europe/Copenhagen refuses to boot instead of failing a compliance call. The
// daily rest check measures elapsed hours in that zone, which this host passes to the rule; the
// rule never looks it up itself (ADR-002).
CopenhagenBusinessDate.EnsureHostZoneResolves();

var builder = WebApplication.CreateBuilder(args);

// QUAL-008 render fold-in — render the ambient CorrelationId log scope in the default console sink.
builder.Logging.AddSimpleConsole(options => options.IncludeScopes = true);

builder.Services.AddSingleton<RuleRegistry>();
builder.Services.AddStatsTidJwtAuth(builder.Configuration, builder.Environment);
builder.Services.AddStatsTidPolicies();

var app = builder.Build();

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "rule-engine" })).AllowAnonymous(); // containers probe it without a token

app.MapPost("/api/rules/evaluate", (EvaluateRequest request, RuleRegistry registry) =>
{
    // The six routes that read an agreement configuration take it from the request (ADR-043
    // D12, R-8) and answer a refused one 400 { success: false, error } with a fixed, value-free
    // sentence (SEC-039; RuleRegistry.ProfileConfig, ComplianceConfigForDay, EvaluateTimeline).
    CalculationResult result;
    try
    {
        result = registry.Evaluate(
            request.RuleId,
            request.Profile,
            request.Entries,
            request.PeriodStart,
            request.PeriodEnd,
            request.Config);
    }
    catch (AgreementConfigRefusedException ex)
    {
        return Results.BadRequest(new { success = false, error = ex.Message });
    }

    return result.Success ? Results.Ok(result) : Results.BadRequest(result);
}).RequireAuthorization("Authenticated");

app.MapPost("/api/rules/evaluate-absence", (EvaluateAbsenceRequest request, RuleRegistry registry) =>
{
    // With the segment's config and entries, each line carries the hours its day allocates the
    // absence after the day's customary day (QUAL-284; ADR-043 D9); a request missing either of the
    // two, with a fraction outside (0, 1], or with a day's configured value that cannot be read gets a
    // fixed 400.
    CalculationResult result;
    try
    {
        result = registry.EvaluateAbsenceRule(
            request.Profile,
            request.Absences,
            request.PeriodStart,
            request.PeriodEnd,
            request.Config,
            request.Entries,
            request.CustomaryDays);
    }
    catch (AgreementConfigRefusedException ex)
    {
        return Results.BadRequest(new { success = false, error = ex.Message });
    }

    return result.Success ? Results.Ok(result) : Results.BadRequest(result);
}).RequireAuthorization("Authenticated");

app.MapPost("/api/rules/evaluate-flex", (EvaluateFlexRequest request, RuleRegistry registry) =>
{
    // S145 R8: a one-piece timeline on the core, cap-tested on the period's last day; a FLEX_PAYOUT
    // line comes only from the configured 1:1 cash action, dated on that day (ADR-043 D6).
    FlexBalanceResult result;
    IReadOnlyList<CalculationLineItem> payouts;
    IReadOnlyList<ClippedAbsence> clipped;
    try
    {
        (result, payouts, clipped) = registry.EvaluateFlexBalanceWithPayout(
            request.Profile,
            request.Entries,
            request.Absences,
            request.PeriodStart,
            request.PeriodEnd,
            request.PreviousBalance,
            request.Config);
    }
    catch (AgreementConfigRefusedException ex)
    {
        return Results.BadRequest(new { success = false, error = ex.Message });
    }

    if (!result.Success)
    {
        return Results.BadRequest(ToFlexResponse(result, [], [], "Flex balance evaluation failed"));
    }

    return Results.Ok(ToFlexResponse(result, payouts, clipped, null));
}).RequireAuthorization("Authenticated");

// The evaluation payroll calls once per plan, on the monthly core (ADR-043 stage 1): the overtime row
// with no lines, the norm check over the period's own covered days, and flex over the calendar month's
// norm for the days on the flex scheme, settled one stretch on the scheme at a time at the
// institution's own caps, with an exit closing a leaver's or scheme-leaver's balance to 0 (ADR-043 D6).
// Each piece carries its own config, which must name the piece's agreement code and the OK version of
// its days (ADR-043 D12, A-10), its flex membership, and whether a manager's flex-cap exception covers
// its month (honoured at the month-end cap test only, ADR-043 D6); the request carries the period's customary
// days, the leaver's settlement cutoff and the membership on the day after the period.
// Payroll freezes what it sent, and the response carries the evaluation-model marker, which payroll
// records for replay (ADR-016 D10). Pure apart from HTTP: the registry and the core do no I/O (ADR-002).
app.MapPost("/api/rules/evaluate-timeline", (EvaluateTimelineRequest request, RuleRegistry registry) =>
{
    TimelineEvaluation evaluation;
    try
    {
        evaluation = registry.EvaluateTimeline(request);
    }
    catch (TimelineInputException ex)
    {
        // Fixed, value-free sentences only (no employee id, dates or hours echoed — SEC-039).
        return Results.BadRequest(new { success = false, error = ex.Message });
    }
    catch (AgreementConfigRefusedException ex)
    {
        // A day's credit basis, office-hours window or customary day, or a cap test's flex setting, the
        // core cannot read; also fixed and value-free (AbsenceRule.DayInputsFor, AbsenceRule.CustomsByDate,
        // FlexBalanceRule.Settle).
        return Results.BadRequest(new { success = false, error = ex.Message });
    }

    var core = evaluation.Core;

    return Results.Ok(new TimelineEvaluationResponse
    {
        Results =
        [
            core.Overtime,
            core.Norm,
            new CalculationResult
            {
                RuleId = FlexBalanceRule.RuleId,
                EmployeeId = core.Flex.EmployeeId,
                Success = core.Flex.Success,
                LineItems = core.FlexPayouts.ToList()
            },
        ],
        Flex = ToFlexResponse(core.Flex, core.FlexPayouts, core.ClippedAbsences, null),
        EvaluationModel = evaluation.EvaluationModel
    });
}).RequireAuthorization("Authenticated");

app.MapGet("/api/rules/available/{okVersion}", (string okVersion, RuleRegistry registry) =>
{
    var rules = registry.GetAvailableRules(okVersion);
    return Results.Ok(new { okVersion, rules });
}).RequireAuthorization("Authenticated");

// Read-only passthrough of the in-memory ADR-016 classification inventory used by
// the segmentation planner. Consumed by Payroll's HTTP-backed
// IRuleClassificationProvider (TASK-2010) so PeriodPlanner.Plan() / FromManifest()
// see the resolved (Span, SplitBehavior, Family, MergeStrategy, SnapshotContract)
// triple per rule. ADR-002 purity holds — RuleRegistry is in-memory; no I/O.
app.MapGet("/api/rules/classifications", (RuleRegistry registry) =>
{
    return Results.Ok(registry.GetAll());
}).RequireAuthorization("Authenticated");

app.MapPost("/api/rules/validate-entitlement", (ValidateEntitlementRequest request) =>
{
    var result = EntitlementValidationRule.Evaluate(request);
    return Results.Ok(result);
}).RequireAuthorization("Authenticated");

app.MapPost("/api/rules/check-compliance", (CheckComplianceRequest request) =>
{
    // Each check reads the config in force on its own day, from the request's dated runs (RR-7).
    Func<DateOnly, AgreementRuleConfig> configForDay;
    try
    {
        configForDay = RuleRegistry.ComplianceConfigForDay(request);
    }
    catch (AgreementConfigRefusedException ex)
    {
        return Results.BadRequest(new { success = false, error = ex.Message });
    }

    var result = RestPeriodRule.Evaluate(
        request.Profile, request.Entries, request.PeriodStart, request.PeriodEnd, configForDay,
        request.WorkIntervals, CopenhagenBusinessDate.Zone);
    return Results.Ok(result);
}).RequireAuthorization("Authenticated");

app.MapPost("/api/rules/check-overtime-governance", (CheckOvertimeGovernanceRequest request) =>
{
    AgreementRuleConfig config;
    try
    {
        config = RuleRegistry.ProfileConfig(request.Profile, request.Config);
    }
    catch (AgreementConfigRefusedException ex)
    {
        return Results.BadRequest(new { success = false, error = ex.Message });
    }

    var result = OvertimeGovernanceRule.Evaluate(
        request.Profile, request.OvertimeHoursInPeriod, request.HasPreApproval,
        request.PeriodStart, request.PeriodEnd, config);
    return Results.Ok(result);
}).RequireAuthorization("Authenticated");

app.Run();

static FlexEvaluationResponse ToFlexResponse(
    FlexBalanceResult result,
    IReadOnlyList<CalculationLineItem> payouts,
    IReadOnlyList<ClippedAbsence> clipped,
    string? errorMessage) =>
    new()
    {
        RuleId = FlexBalanceRule.RuleId,
        EmployeeId = result.EmployeeId,
        Success = result.Success,
        LineItems = payouts.ToList(),
        ErrorMessage = errorMessage,
        PreviousBalance = result.PreviousBalance,
        NewBalance = result.NewBalance,
        Delta = result.Delta,
        WorkedHours = result.WorkedHours,
        AbsenceNormCredits = result.AbsenceNormCredits,
        EffectiveNorm = result.NormHours,
        ExcessForPayout = result.ExcessForPayout,
        // Null when nothing was clipped, so the member is left out of the JSON (QUAL-284).
        ClippedAbsences = clipped.Count > 0 ? clipped.ToList() : null,
        // The stretch settlement (ADR-043 D6), each member null, and so left out of the JSON, when it
        // does not apply (FlexEvaluationResponse says when).
        CapState = result.CapState,
        CapRemovedHours = result.CapRemovedHours,
        Exits = result.Exits.Count > 0 ? result.Exits.ToList() : null,
        ExitForfeitedHours = result.ExitForfeitedHours,
        ExitDeficitHours = result.ExitDeficitHours,
        LastExitKind = result.LastExitKind,
        LastExitDate = result.LastExitDate,
        MinusCapBreachHours = result.MinusCapBreachHours,
        DailyCapExcessHours = result.DailyCapExcessHours,
    };

// Program is internal by design: in the test projects, `Program` means Backend.Api's public Program
// alone. ASP.NET Core's PublicProgramSourceGenerator makes a top-level Program public unless the app
// declares Program itself, so this declaration keeps it internal (ADR-045).
internal partial class Program { }
