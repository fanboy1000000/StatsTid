namespace StatsTid.Integrations.Payroll.Services;

/// <summary>
/// Payroll's one question about a manager's flex-cap exception (ADR-043 D6; HRP-029): does this person hold an ACTIVE
/// exception for this calendar month? <see cref="PeriodCalculationService"/> asks it once per derivation of a month's
/// evaluation inputs (a forward calculation, and the pay-inputs recheck under the lock) and freezes the answer on every
/// piece holding a day of the month (<see cref="StatsTid.SharedKernel.Segmentation.FrozenPiece.FlexCapException"/>).
///
/// <para>
/// <b>Why it matters (plain language).</b> A manager may decide that, for one person and one month, the flex cap removes
/// nothing at the month's end: the hours above the plus cap stand. Payroll sends that decision to the rule engine with the
/// month's pieces, and the engine's month-end cap test honours it (OQ-W2e-1 = (b): a cap test just before an exit is not
/// changed). The month's proof freezes the answer, so a replay proves the month without reading the table again
/// (ADR-016 D10), and a grant or revoke that commits between calculation and recording changes a frozen piece, which the
/// recording's recheck refuses as <c>payroll-inputs-changed</c>.
/// </para>
///
/// <para>
/// <b>The rows it reads.</b> Only an ACTIVE <c>flex_cap_exceptions</c> row of the person and month counts; a month whose
/// only row is REVOKED has no exception, and so has a month with no row. The table is read whatever the person's
/// employment (a departed person's row counts like anyone's): the engine decides what an exception changes.
/// </para>
///
/// <para>
/// <b>Why an interface (the <see cref="ICustomaryDayReader"/> precedent).</b> Calculation fixtures that are not about the
/// exception pass a fake answering "no exception" and say so in a comment. Optional in the service's constructor but never
/// silent: a calculation that reaches the exception on a service without it throws <see cref="InvalidOperationException"/>
/// naming the missing registration, because a month frozen without its exception would remove hours a manager decided
/// should stand. Production registers <see cref="PostgresFlexCapExceptionReader"/>.
/// </para>
/// </summary>
public interface IFlexCapExceptionReader
{
    /// <summary>
    /// Whether <paramref name="employeeId"/> holds an ACTIVE exception for the calendar month <paramref name="month"/> of
    /// <paramref name="year"/>: <c>true</c> when an ACTIVE row exists, <c>false</c> when there is none (no row, or REVOKED
    /// rows only). Read on a connection of its own, outside any transaction, taking no lock.
    /// </summary>
    Task<bool> HasActiveAsync(string employeeId, int year, int month, CancellationToken ct = default);
}
