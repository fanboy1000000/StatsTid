using System.ComponentModel.DataAnnotations;

namespace StatsTid.Backend.Api.Contracts;

/// <summary>
/// The months, corrections and payouts payroll has not received, for the HR caller's own organisations.
/// </summary>
/// <param name="Today">The Copenhagen day the waiting days are counted to.</param>
/// <param name="OldestAnchor">The Copenhagen day the oldest item began to wait. Null when there is none.</param>
/// <param name="Items">Oldest first. NULL when <c>?summary=true</c>.</param>
public sealed record HrPayrollUndeliveredResponse(
    DateOnly Today,
    int Count,
    DateOnly? OldestAnchor,
    IReadOnlyList<HrPayrollUndeliveredItem>? Items);

/// <summary>One month, correction or payout payroll has not received.</summary>
/// <param name="Kind"><c>EXPORT</c>, <c>CORRECTION</c> or <c>PAYOUT</c>.</param>
/// <param name="EmployeeId">Null only for an event that could not be read, which global scope alone sees.</param>
/// <param name="DisplayName">Null, as <paramref name="OrgId"/> is, when there is no user row to read it from.</param>
/// <param name="Year">The month's year; null for a payout.</param>
/// <param name="Month">Null for a payout.</param>
/// <param name="EntitlementType">A payout's holiday type; otherwise null.</param>
/// <param name="EntitlementYear">A payout's holiday year; otherwise null.</param>
/// <param name="DaysWaiting">Copenhagen calendar days since <paramref name="WaitingSince"/>.</param>
/// <param name="Reason"><c>REFUSED</c>, <c>PAYROLL_FAULT</c>, <c>UNREACHABLE</c>, <c>WAITING_PAY_CODE</c> or
/// <c>GIVEN_UP</c>. Null for a message not tried yet.</param>
/// <param name="MissingPayCode">Only with <c>WAITING_PAY_CODE</c>.</param>
/// <param name="ErrorDetail">Payroll's raw error. Always null unless the caller has global scope.</param>
public sealed record HrPayrollUndeliveredItem(
    [property: AllowedValues("EXPORT", "CORRECTION", "PAYOUT")] string Kind,
    string? EmployeeId,
    string? DisplayName,
    string? OrgId,
    int? Year,
    int? Month,
    string? EntitlementType,
    int? EntitlementYear,
    DateTimeOffset WaitingSince,
    int DaysWaiting,
    int Attempts,
    [property: AllowedValues("REFUSED", "PAYROLL_FAULT", "UNREACHABLE", "WAITING_PAY_CODE", "GIVEN_UP")] string? Reason,
    string? MissingPayCode,
    string? ErrorDetail);
