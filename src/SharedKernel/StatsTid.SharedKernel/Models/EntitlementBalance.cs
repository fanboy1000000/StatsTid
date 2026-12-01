namespace StatsTid.SharedKernel.Models;

public sealed class EntitlementBalance
{
    public required Guid BalanceId { get; init; }
    public required string EmployeeId { get; init; }
    public required string EntitlementType { get; init; }
    public required int EntitlementYear { get; init; }
    public required decimal TotalQuota { get; init; }
    public decimal Used { get; init; }
    public decimal Planned { get; init; }
    public decimal CarryoverIn { get; init; }

    /// <summary>
    /// Settled holiday year only (R2, owner Q3 = A): the year's current booking rows' stored days minus
    /// the frozen <see cref="Used"/>. Absolute: it is set at every write, never incremented, and 0 in an
    /// open year. The would-be use is <c>Used + PendingUsedDelta</c>.
    /// </summary>
    public decimal PendingUsedDelta { get; init; }
    public decimal Remaining => TotalQuota + CarryoverIn - Used - Planned;
    public DateTime UpdatedAt { get; init; } = DateTime.UtcNow;
}
