using System.ComponentModel.DataAnnotations;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Backend.Api.Contracts;

// S120 / TASK-12000 (Fork B retrofit Pass 7, PAT-010/PAT-012) — named response records for the
// compliance family (ComplianceEndpoints). EXACT shape-copies, camelCase Web defaults, NO
// [JsonPropertyName]. BYTE-IDENTICAL wire JSON on the 200 paths.
//
// GET /api/compliance/{employeeId}/period answers CompliancePeriodResponse: the rule engine's
// ComplianceCheckResult members unchanged, plus the month's version, which the engine
// does not know. Its enum members (violationType = ComplianceViolationType,
// severity = ComplianceSeverity) carry their authority IN CODE as the CLR enums themselves
// (SharedKernel/Models/ComplianceCheckResult.cs — 6 and 2 members respectively); Swashbuckle
// emits those CLR sets natively, so no [AllowedValues] re-declaration is needed or possible
// here. The S120 ruling-#3 null→502 guard makes the declared 200 structurally non-null.

/// <summary>The GET /api/compliance/{employeeId}/period 200 body: the members of
/// <see cref="ComplianceCheckResult"/>, and <paramref name="PeriodVersion"/>, the version of the month the check
/// was made on (ADR-019; QUAL-309), null when the month has no approval period.</summary>
public sealed record CompliancePeriodResponse(
    string RuleId,
    string EmployeeId,
    bool Success,
    IReadOnlyList<ComplianceViolation> Violations,
    IReadOnlyList<ComplianceViolation> Warnings,
    IReadOnlyList<DateOnly> RestNotCheckedDays,
    long? PeriodVersion);

/// <summary>One row of the GET /api/compliance/{employeeId}/compensatory-rest BARE ARRAY
/// (declared <c>.Produces&lt;IEnumerable&lt;CompensatoryRestItem&gt;&gt;</c>) — the 7-member
/// projection of <c>CompensatoryRestEntry</c>. <paramref name="CompensatoryDate"/> is null
/// while no compensatory day has been scheduled.</summary>
public sealed record CompensatoryRestItem(
    Guid Id,
    string EmployeeId,
    DateOnly SourceDate,
    DateOnly? CompensatoryDate,
    decimal Hours,
    // Authority: the compensatory_rest status CHECK, docker/postgres/init.sql:1419
    // (PENDING / GRANTED / EXPIRED).
    [property: AllowedValues("PENDING", "GRANTED", "EXPIRED")]
    string Status,
    DateTime CreatedAt);
