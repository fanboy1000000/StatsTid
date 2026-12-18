using System.Text.Json.Serialization;
using StatsTid.SharedKernel.Segmentation;

namespace StatsTid.Integrations.Payroll.Services;

/// <summary>
/// S144 / TASK-14403 — the HTTP problem body the payroll host returns (as a 422) when a month cannot be
/// calculated or exported automatically, <c>kind = payroll-recalc-blocked</c>: <b>the planner's split
/// refusal</b> (S144, unchanged), a whole-period rule that would have to be evaluated in two or more pieces
/// (the ADR-016 D4 split refusal). It names the rule (<c>ruleId</c>) and the EMPLOYED segment count. Since
/// S145 Stage B payroll hands the planner only the classifications of the rules it evaluates, none of which
/// refuses a split, so it answers only for a rule set that still holds a Reject or AlignedWindow rule (a test
/// fixture set, today). (S145 Stage B added a variant for the raw export routes, deleted with those routes in
/// S147 TASK-14716; the week check's variant retired with the weekly settlement, ADR-043, QUAL-209.)
///
/// <para>
/// <b>Why it exists (plain language).</b> A month can contain a change that splits it into
/// segments — since S144 a mid-month change of the employee's agreement code, since S137 a
/// mid-month profile change. Before S144 a refused month escaped the endpoints as a bare 500: the
/// operator learned nothing and could not tell it from a crash. Since S144 the payroll routes turn the
/// refusal into a 422 saying, in effect, "this month cannot be handled here, and this is why". Since
/// S145 Stage B the calculating routes (<c>/api/payroll/recalculate</c> and
/// <c>/api/payroll/calculate-and-export</c>) pay a split month part by part, a mid-month agreement change
/// included, so no refusal of this kind remains for payroll's own rule set.
/// </para>
///
/// <para>
/// <b>What it deliberately leaves out.</b> The exception messages are free text for
/// diagnosis (logs, tests); they name the employee id and dates. A response body is a
/// client contract, and a stable one needs a fixed shape rather than forwarded free text, so this
/// body is built ONLY from the exception's structured members plus a fixed sentence — never from
/// <see cref="Exception.Message"/>. (The period and employee id are the caller's own input, but
/// the message is not a contract; ADR-040 D7 separately keeps employment and change dates out of
/// client bodies.) The shape is QUAL-149's register sub-item: counts and causes, no dates.
/// </para>
///
/// <para>
/// <b>Bugs stay bugs.</b> Only a genuine split refusal (<see cref="PlannerInvariantViolation.IsSplitRefusal"/>)
/// carrying the members the body needs maps to a problem. Every other planner
/// violation (a gap, an overlap, a missing snapshot, a merger contract breach) is a defect in the system,
/// not a month that needs manual handling; <c>TryCreate</c> returns <c>null</c> for it and
/// the handlers let it propagate as a 500.
/// </para>
///
/// <para>
/// Wire shape (web-default JSON, camelCase), byte for byte as in S144:
/// <c>{ "success": false, "error": "&lt;fixed sentence&gt;", "kind": "payroll-recalc-blocked",
/// "employedSegmentCount": 2, "interiorBoundaryCauses": ["AgreementCodeChange"], "ruleId": "OVERTIME_CALC" }</c>.
/// </para>
/// </summary>
public sealed class PayrollPlanRefusalProblem
{
    /// <summary>The discriminator a client branches on (sibling of <c>payroll-not-exported</c>).</summary>
    public const string KindValue = "payroll-recalc-blocked";

    /// <summary>
    /// The body's fixed, plain-language sentence. It contains no date, no id and no digit, so
    /// it can never leak one; the specifics travel in the structured fields.
    /// </summary>
    public const string ErrorSentence =
        "This period cannot be calculated automatically: a change inside the period splits it into " +
        "segments, and a whole-period rule cannot be evaluated in separate segments. The period " +
        "must be handled manually.";

    private PayrollPlanRefusalProblem(
        string error,
        int? employedSegmentCount,
        IReadOnlyList<string> interiorBoundaryCauses,
        string? ruleId)
    {
        Error = error;
        EmployedSegmentCount = employedSegmentCount;
        InteriorBoundaryCauses = interiorBoundaryCauses;
        RuleId = ruleId;
    }

    /// <summary>Always <c>false</c> — matches the host's other failure bodies.</summary>
    public bool Success => false;

    /// <summary>The fixed sentence — never an exception message.</summary>
    public string Error { get; }

    /// <summary>Always <see cref="KindValue"/>.</summary>
    public string Kind => KindValue;

    /// <summary>
    /// How many EMPLOYED segments the period has.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? EmployedSegmentCount { get; }

    /// <summary>The distinct interior boundary cause NAMES, in date order (e.g. <c>AgreementCodeChange</c>).</summary>
    public IReadOnlyList<string> InteriorBoundaryCauses { get; }

    /// <summary>The whole-period rule that refused the split.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RuleId { get; }

    /// <summary>
    /// Maps a planner violation to the problem body, or <c>null</c> when the violation is not a
    /// split refusal (a bug — let it propagate as a 500). Reads only the structured members.
    /// </summary>
    public static PayrollPlanRefusalProblem? TryCreate(PlannerInvariantViolation ex)
    {
        ArgumentNullException.ThrowIfNull(ex);

        if (!ex.IsSplitRefusal || ex.EmployedSegmentCount is not { } segmentCount || ex.SplitRefusalRuleId is null)
            return null;

        return new PayrollPlanRefusalProblem(
            ErrorSentence,
            segmentCount,
            ex.InteriorBoundaryCauses.Select(cause => cause.ToString()).ToArray(),
            ex.SplitRefusalRuleId);
    }
}
