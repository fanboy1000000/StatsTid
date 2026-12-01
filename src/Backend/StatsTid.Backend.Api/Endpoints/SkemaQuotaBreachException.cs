namespace StatsTid.Backend.Api.Endpoints;

/// <summary>
/// Internal signal raised inside the atomic Skema POST transaction
/// (<c>POST /api/skema/{employeeId}/save</c>) when the in-tx
/// <c>EntitlementBalanceRepository.CheckAndAdjustAsync(conn, tx, ...)</c>
/// surfaces a quota breach (concurrent modification raced past the
/// pre-validation HTTP check). Caught at the endpoint boundary, where
/// it triggers <c>tx.RollbackAsync</c> on the outer save transaction
/// (atomic bundle-rollback per ADR-018 D3 — ALL prior
/// <c>TimeEntryRegistered</c> + <c>AbsenceRegistered</c> +
/// <c>EntitlementBalanceAdjusted</c> events from the same handler
/// call are rolled back together) and a 422 response with the same
/// body shape as the pre-validation 422 path so the frontend retry
/// contract (<c>useSkema.ts</c>) is unchanged.
///
/// <para>
/// S27 TASK-2706 restoring S26 TASK-2604 shape: the original was a
/// nested-private class on <c>SkemaEndpoints</c> + (was reverted at
/// <c>62cfb20</c> along with the atomic-tx wrap). Re-introduced now
/// with the projection-table layer (<c>time_entries_projection</c> +
/// <c>absences_projection</c>, S27 TASK-2702/TASK-2704) in place so
/// the synchronous-in-tx projection writes preserve read-your-write
/// across the rolled-back-then-retried flow. Promoted to a top-level
/// internal type per S27 TASK-2706 file-scope (separate file).
/// </para>
///
/// <para>
/// Constructor argument order is <c>(EntitlementType, RequestedDays,
/// CurrentUsed, EffectiveQuota)</c>. Since S150 (R-5a-23) both throw sites
/// pass the figures the gate judged, and the endpoint catch block states
/// <c>remaining = max(0, EffectiveQuota - CurrentUsed)</c> in the 422 body,
/// the same figures as the pre-validation path's refusal.
/// </para>
/// </summary>
internal sealed class SkemaQuotaBreachException : Exception
{
    /// <summary>The entitlement type (e.g. <c>VACATION</c>, <c>CARE_DAY</c>).</summary>
    public string EntitlementType { get; }

    /// <summary>
    /// The judged change J of this save for <see cref="EntitlementType"/> (S150 R-5a-8): the rows it creates or
    /// raises, less its give-backs. A re-derived change of a row the save did not book is not part of it.
    /// </summary>
    public decimal RequestedDays { get; }

    /// <summary>
    /// The would-be use before the save, under the outer tx snapshot: <c>used</c> in an open holiday year, and
    /// <c>used</c> + <c>pending_used_delta</c> in a settled one (S150, owner Q3 = A).
    /// </summary>
    public decimal CurrentUsed { get; }

    /// <summary>The cap the gate judged against: the per-type bookable cap plus carryover (S150 R-5a-23).</summary>
    public decimal EffectiveQuota { get; }

    public SkemaQuotaBreachException(
        string entitlementType,
        decimal requestedDays,
        decimal currentUsed,
        decimal effectiveQuota)
        : base($"Skema quota breach: {entitlementType} request {requestedDays}d would exceed quota (currently used {currentUsed}d, effective quota {effectiveQuota}d)")
    {
        EntitlementType = entitlementType;
        RequestedDays = requestedDays;
        CurrentUsed = currentUsed;
        EffectiveQuota = effectiveQuota;
    }
}
