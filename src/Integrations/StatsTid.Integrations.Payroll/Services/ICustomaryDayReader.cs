using StatsTid.SharedKernel.Models;

namespace StatsTid.Integrations.Payroll.Services;

/// <summary>
/// Payroll's one question about an institution's customary days (ADR-043 D9): which customs does the organisation
/// have? <see cref="PeriodCalculationService"/> asks it once per organisation a calculation's pieces lie in, and
/// freezes, for each configuration run, the run's days that hold a custom, each the one custom that counts that day
/// for the run's agreement (<see cref="CustomaryDayPrecedence.Select"/>, P-12), with its paid mode.
///
/// <para>
/// <b>Why it matters (plain language).</b> A paid day off given to everyone (for example the afternoon of Christmas
/// Eve) is credited toward the norm; a closure day is not. Nothing computes with customs yet, but the month's proof
/// must already hold the customs in force on its days, so a later stage can credit them and a replay can prove it
/// without reading today's list.
/// </para>
///
/// <para>
/// <b>The rows it reads.</b> Every ACTIVE <c>customary_days</c> row of the organisation, with its agreement scope
/// (null = every agreement), unclipped by period; a VOIDED row (a custom cancelled before it started) is skipped. A
/// custom is in force on <c>[valid_from, valid_to)</c>, end-exclusive (ADR-018 D8); that test, the scope test and the
/// day-form test are the precedence function's, applied per day.
/// </para>
///
/// <para>
/// <b>Why an interface (the <see cref="IOrganisationHistoryReader"/> precedent).</b> Calculation fixtures that are not
/// about customs pass a fake answering "no customs" and say so in a comment. Optional in the service's constructor but
/// never silent: a calculation that reaches the customs on a service without it throws
/// <see cref="InvalidOperationException"/> naming the missing registration, because a month frozen without its customs
/// would be credited wrongly once customs reach pay. Production registers <see cref="PostgresCustomaryDayReader"/>.
/// </para>
/// </summary>
public interface ICustomaryDayReader
{
    /// <summary>
    /// Every ACTIVE <c>customary_days</c> row of <paramref name="orgId"/>, as <see cref="CustomaryDay"/> values
    /// (<see cref="CustomaryDay.IsVoided"/> is always false: VOIDED rows are skipped), in a fixed order; empty when
    /// there is none. Read on a connection of its own, outside any transaction, taking no lock.
    /// </summary>
    Task<IReadOnlyList<CustomaryDay>> GetByOrgAsync(string orgId, CancellationToken ct = default);
}
