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

    /// <summary>The per-absence replacement set: each booking's recomputed feriedage, as an absolute value.
    /// Two shapes: an OPEN year's event lists every row of the changed (type, year) group, including rows whose
    /// value did not change; a settled-year event and a Skema save's event list only the rows whose days were
    /// rewritten. <see cref="UsedDelta"/> is always the sum of (new − recorded), so an unchanged row adds 0.</summary>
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
    /// Set on two kinds of event, null in an open year and on every earlier event.
    /// <list type="bullet">
    ///   <item><description><b>A settled-year rewrite</b> (R2, owner Q3 = A): how much the year's counted
    ///   <c>used</c> would have moved but was withheld, because the year is settled and <c>used</c> stays
    ///   frozen. It is the transaction's net change in the rows' stored days (may be negative). One event per
    ///   settled (type, year) group, and no <c>EntitlementBalanceAdjusted</c> for that year (R15); posted and
    ///   cleared rows are included; <see cref="Replacements"/> lists only existing rows whose days were
    ///   rewritten and may be empty.</description></item>
    ///   <item><description><b>A settlement reversal</b> (<see cref="TriggerKind"/> <c>SETTLEMENT_REVERSAL</c>;
    ///   S150 O-1): the release, −(the pending figure before the reversal). The withheld use enters the
    ///   counted <c>used</c>, which <see cref="UsedDelta"/> carries together with any change the reversal's
    ///   re-derivation made to the rows.</description></item>
    /// </list>
    /// </summary>
    public decimal? WithheldUsedDelta { get; init; }

    /// <summary>
    /// The balance's <c>pending_used_delta</c> after this write. Set, never incremented. Null in an open year
    /// and on every earlier event.
    /// <list type="bullet">
    ///   <item><description><b>A settled-year rewrite</b> (R2): the year's current rows' stored days minus the
    ///   frozen <c>used</c>.</description></item>
    ///   <item><description><b>A settlement reversal</b> (S150 O-1): 0, because <c>used</c> now equals the sum
    ///   of the year's rows.</description></item>
    /// </list>
    /// </summary>
    public decimal? PendingUsedDeltaAfter { get; init; }
}

/// <summary>
/// One absence's revalued feriedage within an <see cref="EntitlementBalanceRevalued"/> event.
/// </summary>
public sealed record AbsenceFeriedageReplacement(Guid AbsenceEventId, decimal NewFeriedage);
