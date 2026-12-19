using System.ComponentModel.DataAnnotations;

namespace StatsTid.Backend.Api.Contracts;

// [property: AllowedValues] discriminators (PAT-012 strict types), each the init.sql CHECK on the flex_cap_exceptions
// column of the same name: status {ACTIVE, REVOKED} (flex_cap_exceptions_status_check); decided_via and revoked_via
// {HR_SCOPE, MANAGER_PATH} (flex_cap_exceptions_decided_via_check, flex_cap_exceptions_revoked_via_check).

/// <summary>
/// One manager's flex-cap exception (ADR-043 D6, HRP-029): for the person <c>employeeId</c> and the month
/// <c>year</c>/<c>month</c> (1 to 12), the month-end cap test removes nothing while it is <c>ACTIVE</c>. The rows of
/// GET /api/flex-cap-exceptions/{employeeId}, the grant's 201 and the revoke's 200; <c>version</c> also rides the
/// <c>ETag</c> header of the grant and the revoke, for the revoke's <c>If-Match</c>. <c>decidedVia</c> and
/// <c>revokedVia</c> record the decider's authority as the writer found it under the locks: <c>MANAGER_PATH</c> (the
/// designated approver, a stand-in or a unit leader) when the combined predicate held, else <c>HR_SCOPE</c> (HR or
/// administrator scope over the person); an actor both arms admit is recorded <c>MANAGER_PATH</c>. The three revoke members are
/// null while the exception is <c>ACTIVE</c> and set once it is <c>REVOKED</c>. Nullable members are present as null.
/// </summary>
public sealed record FlexCapExceptionResponse(
    Guid ExceptionId,
    string EmployeeId,
    int Year,
    int Month,
    [property: AllowedValues("ACTIVE", "REVOKED")] string Status,
    string DecidedBy,
    [property: AllowedValues("HR_SCOPE", "MANAGER_PATH")] string DecidedVia,
    DateTimeOffset DecidedAt,
    string? RevokedBy,
    [property: AllowedValues("HR_SCOPE", "MANAGER_PATH")] string? RevokedVia,
    DateTimeOffset? RevokedAt,
    long Version);
