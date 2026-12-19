namespace StatsTid.SharedKernel.Exceptions;

/// <summary>
/// A record gap: thrown by the resolver itself (<c>EmploymentProfileResolver</c>) when a profile row
/// covers the day but no organisation or agreement-code row does (S34, S148 C-13), and by PCS-routed
/// callers (PeriodCalculationService, ComplianceEndpoints) when
/// <see cref="StatsTid.SharedKernel.Interfaces.IEmploymentProfileResolver.GetByEmployeeIdAtAsync"/>
/// returns null. Callers that can name it catch it (<c>employment_record_gap</c>; the send check refuses
/// the day by name, S150 TASK-15023); escaping, it maps to HTTP 500 per ADR-023 D3 fail-closed. Its
/// message carries a date, so it is never logged or echoed where an employment date is redacted (ADR-040 D7).
/// </summary>
public sealed class EmployeeProfileNotFoundException : Exception
{
    public string EmployeeId { get; }
    public DateOnly AsOfDate { get; }

    public EmployeeProfileNotFoundException(string employeeId, DateOnly asOfDate)
        : base($"No employee profile found for employee_id='{employeeId}' as of {asOfDate:yyyy-MM-dd}.")
    {
        EmployeeId = employeeId;
        AsOfDate = asOfDate;
    }
}
