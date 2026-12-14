namespace StatsTid.SharedKernel.Events;

/// <summary>
/// ADR-043 D6 (HRP-029). A manager's flex-cap exception for one person and one calendar month was granted or
/// revoked: while it is ACTIVE, that month's month-end cap test removes nothing. Carries the
/// <c>flex_cap_exceptions</c> row's state AFTER the write. Emitted on the stream <c>flex-cap-exception-{employeeId}</c>
/// by the exception's grant and revoke routes (<c>FlexCapExceptionEndpoints</c>); rides ONE transaction with the row,
/// its audit-projection row and the worklist rows (ADR-018 D3). Every nullable member is NON-required (S66
/// round-trip lesson).
/// </summary>
public sealed class FlexCapExceptionChanged : DomainEventBase
{
    public override string EventType => "FlexCapExceptionChanged";

    public required string EmployeeId { get; init; }
    public required Guid ExceptionId { get; init; }

    /// <summary>GRANTED (the row created, ACTIVE) or REVOKED (the row set REVOKED; it is never deleted).</summary>
    public required string Action { get; init; }

    /// <summary>The month the exception covers: its year and its month (1 to 12).</summary>
    public required int Year { get; init; }
    public required int Month { get; init; }

    /// <summary>ACTIVE or REVOKED, after the write.</summary>
    public required string Status { get; init; }

    public required string DecidedBy { get; init; }
    /// <summary>The decider's recorded authority, from the grant's in-lock evaluation of the combined predicate:
    /// MANAGER_PATH (the designated approver, a stand-in or a unit leader) when that predicate held under the locks, else
    /// HR_SCOPE (the org-scope arm, LocalHR or above). An actor both arms admit is recorded MANAGER_PATH, the approve
    /// route's precedence.</summary>
    public required string DecidedVia { get; init; }
    public required DateTimeOffset DecidedAt { get; init; }

    /// <summary>Who revoked the exception; null while it is ACTIVE.</summary>
    public string? RevokedBy { get; init; }
    /// <summary>HR_SCOPE or MANAGER_PATH, as the revoke's in-lock evaluation found it; null while ACTIVE.</summary>
    public string? RevokedVia { get; init; }
    public DateTimeOffset? RevokedAt { get; init; }

    /// <summary>The row's version before the write; null on a grant.</summary>
    public long? VersionBefore { get; init; }
    public required long VersionAfter { get; init; }
}
