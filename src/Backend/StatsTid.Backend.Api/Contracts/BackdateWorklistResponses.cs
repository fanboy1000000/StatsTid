namespace StatsTid.Backend.Api.Contracts;

// S138 / TASK-13803 (ADR-040 D8, Increment 3 — PAT-012 typed contracts) — the HR backdate
// diagnostic worklist wire shapes. HR-ONLY surface (HROrAbove + the LocalHR per-scope floor):
// nothing here reaches an Employee-facing DTO, so the correction's effectiveFrom may be carried.
// Serialized camelCase via the minimal-API JsonSerializerDefaults.Web default.

/// <summary>
/// One correction that touched a worklist row, with the baseline it captured at its own append
/// time and the per-trigger derived flags. <paramref name="RecalculatedSince"/> is non-null only
/// on EXPORTED_MONTH rows (the export's CURRENT content hash differs from
/// <paramref name="BaselineContentHash"/>); <paramref name="ReversedSince"/> only on SETTLED_YEAR
/// rows (a later settlement sequence exists, or the baseline row is now REVERSED).
/// <paramref name="StoredUse"/> and <paramref name="WouldBeUse"/> (S150, owner Q3 = A) are a SETTLED_YEAR
/// trigger's figures when its change was withheld from a settled holiday year (the skip path): the year's
/// frozen counted use, and the use it would have, counted + pending (the Σ of its bookings' days), both as they
/// stood when the trigger was appended. Null on every other trigger.
/// </summary>
public sealed record BackdateWorklistTriggerDto(
    string Kind,
    Guid EventId,
    DateOnly EffectiveFrom,
    DateTimeOffset AppendedAt,
    string ActorId,
    string? BaselineContentHash,
    int? BaselineSettlementSequence,
    string? BaselineSettlementState,
    bool? RecalculatedSince,
    bool? ReversedSince,
    decimal? StoredUse = null,
    decimal? WouldBeUse = null);

/// <summary>
/// The GET /api/hr/backdate-worklist list element. <paramref name="Kind"/> is
/// <c>EXPORTED_MONTH</c> (keys <paramref name="Year"/>/<paramref name="Month"/>/
/// <paramref name="ExportId"/>) or <c>SETTLED_YEAR</c> (keys <paramref name="EntitlementType"/>/
/// <paramref name="EntitlementYear"/>).
/// <paramref name="RecalculatedSince"/> / <paramref name="ReversedSince"/> are the row-level flags
/// (true only when EVERY trigger's baseline has been superseded); the other kind's flag is null.
/// <paramref name="Resolution"/> is <c>RECALCULATED</c>, <c>DISMISSED</c> or
/// <c>HANDLED_MANUALLY</c> once resolved (null while open).
/// <paramref name="Version"/> also rides the ETag the resolve endpoint expects as If-Match.
/// </summary>
public sealed record BackdateWorklistRow(
    Guid WorklistId,
    string EmployeeId,
    string Kind,
    int? Year,
    int? Month,
    Guid? ExportId,
    string? EntitlementType,
    int? EntitlementYear,
    IReadOnlyList<BackdateWorklistTriggerDto> Triggers,
    bool? RecalculatedSince,
    bool? ReversedSince,
    DateTimeOffset CreatedAt,
    string CreatedBy,
    DateTimeOffset? ResolvedAt,
    string? ResolvedBy,
    string? Resolution,
    string? ResolutionReason,
    long Version);

/// <summary>
/// POST /api/hr/backdate-worklist/{worklistId}/resolve body. <paramref name="Resolution"/> is
/// <c>RECALCULATED</c>, <c>DISMISSED</c> or <c>HANDLED_MANUALLY</c> — HR's assertion, recorded
/// alongside the derived flags, never replacing them. HANDLED_MANUALLY records "fixed outside the
/// system", RECALCULATED "re-planned through the correction path" (QUAL-165). On an EXPORTED_MONTH
/// row both RECALCULATED and HANDLED_MANUALLY are Global-Admin-only, and nobody may use them for their own month.
/// <paramref name="Reason"/> is required (a resolution without a reason is not an audit trail).
/// </summary>
public sealed record ResolveBackdateWorklistRequest(string Resolution, string Reason);

/// <summary>
/// The resolve 200 body — the post-write state; <paramref name="Version"/> also rides the ETag
/// header.
/// </summary>
public sealed record BackdateWorklistResolveResponse(
    Guid WorklistId,
    string EmployeeId,
    string Resolution,
    DateTimeOffset ResolvedAt,
    long Version);
