namespace StatsTid.SharedKernel.Events;

/// <summary>
/// S66 / ADR-032 D4. Emitted by any writer that revalues bookings, named by <see cref="TriggerKind"/>
/// (the profile PUT, a Skema save, a settlement reversal, ...). One event per
/// (entitlementType, entitlementYear) group of affected absences.
/// Stream: consolidated <c>employee-{employeeId}</c> (ADR-018 D6).
/// The rebuild applies <see cref="Replacements"/> only and never replays the counted <c>used</c>
/// (R25; <c>ProjectionBackfillService.cs:581-590</c>).
/// </summary>
public sealed class EntitlementBalanceRevalued : DomainEventBase
{
    public override string EventType => "EntitlementBalanceRevalued";

    public required string EmployeeId { get; init; }
    public required string EntitlementType { get; init; }
    public required int EntitlementYear { get; init; }

    /// <summary>The per-absence replacement set: each booking's recomputed feriedage.</summary>
    public required IReadOnlyList<AbsenceFeriedageReplacement> Replacements { get; init; }

    /// <summary>
    /// The aggregate used adjustment for this group (may be negative). In a settled (type, year) it is
    /// 0, because the year's counted total did not move: the rebuild applies <see cref="Replacements"/>
    /// and never replays <c>used</c> (R25; <c>ProjectionBackfillService</c>).
    /// </summary>
    public required decimal UsedDelta { get; init; }

    /// <summary>
    /// The event that caused this revaluation (R26: deterministic). A dated writer: that writer's own
    /// event. A Skema save: the first event, in append order, that the transaction emits for a date in
    /// this (type, year) group. The member keeps its name from when only profile changes revalued.
    /// </summary>
    public required Guid TriggeringProfileEventId { get; init; }

    /// <summary>
    /// What caused the revaluation: the writer's kind, one of the HR worklist's trigger kinds
    /// (<c>WorklistTriggerKinds</c>), <c>SKEMA_SAVE</c>, or <c>SETTLEMENT_REVERSAL</c>;
    /// <c>PROFILE_CHANGE</c> on events stored before S150.
    /// Optional and NOT required: an event stored before this member existed has no key and reads
    /// <c>PROFILE_CHANGE</c>, the only writer then, through this default; a JSON null reads it too.
    /// </summary>
    public string TriggerKind
    {
        get => _triggerKind;
        init => _triggerKind = value ?? DefaultTriggerKind;
    }

    private const string DefaultTriggerKind = "PROFILE_CHANGE";
    private readonly string _triggerKind = DefaultTriggerKind;

    /// <summary>
    /// Settled-year rewrite only (R2, owner Q3 = A): how much the year's counted <c>used</c> would have
    /// moved but was withheld, because the year is settled and <c>used</c> stays frozen. It is the
    /// transaction's net change in the rows' stored days (may be negative). One event per settled
    /// (type, year) group, and no <c>EntitlementBalanceAdjusted</c> for that year (R15); posted and
    /// cleared rows are included; <see cref="Replacements"/> lists only existing rows whose days were
    /// rewritten and may be empty. Null in an open year and on every earlier event.
    /// </summary>
    public decimal? WithheldUsedDelta { get; init; }

    /// <summary>
    /// Settled-year rewrite only (R2): the balance's <c>pending_used_delta</c> after this write, i.e. the
    /// year's current rows' stored days minus the frozen <c>used</c>. Set, never incremented. Null in an
    /// open year and on every earlier event.
    /// </summary>
    public decimal? PendingUsedDeltaAfter { get; init; }
}

/// <summary>
/// One absence's revalued feriedage within an <see cref="EntitlementBalanceRevalued"/> event.
/// </summary>
public sealed record AbsenceFeriedageReplacement(Guid AbsenceEventId, decimal NewFeriedage);
