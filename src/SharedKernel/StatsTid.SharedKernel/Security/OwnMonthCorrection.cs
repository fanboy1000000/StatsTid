namespace StatsTid.SharedKernel.Security;

/// <summary>
/// Nobody corrects their own month, employed or departed (owner OQ-2, S153; ADR-034, amendment 2026-12-23). The payroll
/// recalculation and HR's worklist refuse the same callers with these sentences; each route logs and answers for itself.
/// </summary>
public static class OwnMonthCorrection
{
    /// <summary>The clause's name in server logs. Never part of a response body.</summary>
    public const string ClauseName = "own-month-correction";

    /// <summary>
    /// Why <paramref name="actorId"/> may not correct a month of <paramref name="employeeId"/>, or null when they may.
    /// A sign-in without an id is refused because it cannot be told apart from the employee.
    /// </summary>
    public static string? RefusalReason(string? actorId, string employeeId) =>
        string.IsNullOrWhiteSpace(actorId) ? "The caller could not be identified"
        : DepartedSubject.IsSelf(actorId, employeeId) ? "An employee cannot correct their own month"
        : null;
}
