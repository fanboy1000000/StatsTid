using System.ComponentModel.DataAnnotations;

namespace StatsTid.Backend.Api.Contracts;

// Vacation days owed from a finished vacation year ("Skyldige feriedage"). No employment date is carried: only
// that a person has left (ADR-040 D7). A vacation year is named by the calendar year it starts in (2025 = 2025/26).

/// <summary>The cases of the HR caller's own organisations.</summary>
/// <param name="Items"><c>WAITING</c> and <c>CHANGED</c> first, then oldest year, then employee id.</param>
/// <param name="CannotCompute">Finished years that could not be worked out, so that no person is silently missing.</param>
public sealed record VacationDebtListResponse(
    IReadOnlyList<VacationDebtItem> Items,
    IReadOnlyList<VacationDebtCannotComputeItem> CannotCompute);

/// <summary>One person's debt from one finished vacation year, worked out when it is read.</summary>
/// <param name="State"><c>WAITING</c>: no decision yet. <c>CHANGED</c>: the numbers are no longer those the decision
/// was made on. The others are the decision, which still fits.</param>
/// <param name="DaysOwed">Today's debt; 0 when a claim stands but nothing is owed any more.</param>
/// <param name="Earned">Exactly as read, like <paramref name="BroughtIn"/> and <paramref name="Taken"/>: a decision
/// sends the three back unchanged.</param>
/// <param name="DaysMovedOn">Days the settlement moved to the next year; 0 without a settlement. Not in the debt.</param>
/// <param name="DaysPaidOut">Days the settlement paid out; 0 without a settlement. Not in the debt.</param>
/// <param name="AgeDays">Days since the vacation year ended, 31 August.</param>
/// <param name="HasLeft">The person has left and cannot see the case. Never the date.</param>
/// <param name="Corrections">The latest corrections, newest first, at most three.</param>
/// <param name="Decision">The stored decision; null when there is none.</param>
public sealed record VacationDebtItem(
    string EmployeeId,
    string EmployeeName,
    int EntitlementYear,
    [property: AllowedValues("WAITING", "CHANGED", "CLAIMED", "GIVEN_UP", "WITHDRAWN")] string State,
    decimal DaysOwed,
    decimal Earned,
    decimal BroughtIn,
    decimal Taken,
    decimal DaysMovedOn,
    decimal DaysPaidOut,
    int AgeDays,
    bool HasLeft,
    IReadOnlyList<VacationDebtCorrection> Corrections,
    VacationDebtDecisionResponse? Decision);

/// <summary>A correction that can explain the debt. A first hire date is not one.</summary>
/// <param name="On">The day the correction was made, never the hire date itself.</param>
public sealed record VacationDebtCorrection(
    [property: AllowedValues("HIRE_DATE", "DAYS_RECALCULATED")] string Kind,
    DateOnly On);

/// <summary>HR's decision: a member of the list and the answer to the PUT, where the version is also the <c>ETag</c>.</summary>
/// <param name="Reason">HR's note. Null in the reader's own case: nobody sees the reason about themselves.</param>
/// <param name="DaysOwed">The days owed when it was decided; 0 for a withdrawn claim.</param>
/// <param name="Version">Sent back as <c>If-Match</c> when the decision is changed.</param>
public sealed record VacationDebtDecisionResponse(
    [property: AllowedValues("AGREED_ADVANCE", "ERROR_OR_CORRECTION")] string Cause,
    [property: AllowedValues("CLAIMED", "GIVEN_UP", "WITHDRAWN")] string Outcome,
    string? Reason,
    decimal DaysOwed,
    long Version);

/// <summary>A finished year that could not be worked out.</summary>
/// <param name="Missing">What is missing. <c>OTHER</c> is any other fault; its detail goes to the log only.</param>
public sealed record VacationDebtCannotComputeItem(
    string EmployeeId,
    string EmployeeName,
    int EntitlementYear,
    [property: AllowedValues("AGREEMENT", "PROFILE", "VACATION_RULES", "OTHER")] string Missing);

/// <summary>
/// The body of the decision. Every member is <c>required</c>, so a number left out is refused and not read as 0.
/// </summary>
public sealed record DecideVacationDebtRequest
{
    /// <summary><c>AGREED_ADVANCE</c> or <c>ERROR_OR_CORRECTION</c>; a withdrawal sends the stored cause again.</summary>
    public required string Cause { get; init; }

    /// <summary><c>CLAIMED</c>, <c>GIVEN_UP</c> or <c>WITHDRAWN</c>.</summary>
    public required string Outcome { get; init; }

    /// <summary>HR's note for the record; must not be blank.</summary>
    public required string Reason { get; init; }

    /// <summary>The three numbers the caller was shown, unchanged.</summary>
    public required decimal Earned { get; init; }
    public required decimal BroughtIn { get; init; }
    public required decimal Taken { get; init; }
}
