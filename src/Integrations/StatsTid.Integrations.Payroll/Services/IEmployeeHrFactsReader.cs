namespace StatsTid.Integrations.Payroll.Services;

/// <summary>
/// Payroll's one question about a person's HR facts (ADR-043 D2, D4; ADR-040 D4): on which days was the person on
/// the flex scheme? <see cref="PeriodCalculationService"/> asks it once per calculation, beside the organisation
/// history read, and uses the answer three ways: a change of the RESOLVED membership inside the month cuts the month
/// (through the existing <c>EmployeeProfileChange</c> boundary, no boundary kind of its own); each frozen piece
/// records its membership; and the month's proof freezes the person's membership timeline from the ledger start to
/// the month's last day plus one.
///
/// <para>
/// <b>Why it matters (plain language).</b> Flex is settled only for days on the scheme, and a person who leaves the
/// scheme settles their balance in the month holding their last day on it. Since S150 TASK-15043 payroll sends each
/// piece's membership and the day after to the rule engine, which settles by it, so the month's proof holds it and a
/// replay proves the settlement without reading today's HR record.
/// </para>
///
/// <para>
/// <b>The rows it reads.</b> Every ACTIVE <c>employee_hr_facts</c> row of the person, unclipped by period, with its
/// half-open <c>[effective_from, effective_to)</c> dates and its membership answer; a VOIDED row (a change cancelled
/// before it started) is skipped. A null answer is "not recorded" and resolves to on, as does a day no row covers. The
/// overtime regime is not read: no calculation uses it yet.
/// </para>
///
/// <para>
/// <b>Why an interface (the <see cref="IOrganisationHistoryReader"/> precedent).</b> Many calculation fixtures run with
/// no database; a fixture not about membership passes a fake answering "no HR-facts rows" and says so in a comment.
/// The dependency is optional in the service's constructor but never silent: a planning or calculating call on a
/// service without it throws <see cref="InvalidOperationException"/> naming the missing registration, because a month
/// planned without its membership cuts, or frozen without its membership, would be settled wrongly. Production registers <see cref="PostgresEmployeeHrFactsReader"/>.
/// </para>
/// </summary>
public interface IEmployeeHrFactsReader
{
    /// <summary>
    /// Every ACTIVE <c>employee_hr_facts</c> row of <paramref name="employeeId"/>, ordered by <c>effective_from</c>;
    /// empty when there is none. VOIDED rows are skipped. Read on a connection of its own, outside any transaction,
    /// taking no lock.
    /// </summary>
    Task<IReadOnlyList<HrFactsMembershipRow>> GetMembershipRowsAsync(string employeeId, CancellationToken ct = default);
}

/// <summary>
/// One <c>employee_hr_facts</c> row as payroll reads it: its dates (<paramref name="EffectiveTo"/> end-exclusive,
/// ADR-018 D8, null while the row is open) and its flex-scheme answer (null = not recorded, which resolves to on).
/// </summary>
public sealed record HrFactsMembershipRow(DateOnly EffectiveFrom, DateOnly? EffectiveTo, bool? OnFlexScheme);
