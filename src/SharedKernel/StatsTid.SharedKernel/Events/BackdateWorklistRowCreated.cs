namespace StatsTid.SharedKernel.Events;

/// <summary>
/// S138 / TASK-13803 (ADR-040 D8, Increment 3 — temporal editing). Emitted when a backdated
/// profile / agreement-code / employment-category correction lands a row on the HR diagnostic
/// worklist (<c>hr_backdate_worklist</c>) — OR appends a further trigger to an already-OPEN row
/// for the same key (<see cref="Appended"/> = true; same event type, so a reader of the
/// employee stream sees every trigger that touched the row in order). Since S145 (TASK-14509,
/// R5(c)) a fourth cause lands rows too: reopening a month whose next month is already exported
/// (<c>PRIOR_MONTH_REOPENED</c>), because the next month's opening week read days of the reopened one.
///
/// <para>
/// <b>Two row kinds, one event.</b> <see cref="Kind"/> is <c>EXPORTED_MONTH</c> (the correction
/// reaches a month already sent to payroll — keys <see cref="Year"/>/<see cref="Month"/>/
/// <see cref="ExportId"/>, baseline <see cref="BaselineContentHash"/>) or <c>SETTLED_YEAR</c>
/// (the correction reaches a holiday year with an ACTIVE ADR-033 settlement — keys
/// <see cref="EntitlementType"/>/<see cref="EntitlementYear"/>, baseline
/// <see cref="BaselineSettlementSequence"/> + <see cref="BaselineSettlementState"/>). The
/// baseline is captured AT APPEND TIME so "has this been recalculated / reversed since?" is
/// derivable exactly at read time (refinement rev 4, Assumption 12).
/// </para>
///
/// <para>
/// <b>Not a command.</b> This records that a worklist row exists / grew; nothing recalculates
/// automatically (ADR-013). <see cref="TriggerEventId"/> is the causing event: for the three
/// correction kinds the correction event (<c>EmployeeProfileSuperseded</c> /
/// <c>UserAgreementCodeSuperseded</c> / …), the causal link back to the dated-history write; for
/// <c>PRIOR_MONTH_REOPENED</c> the <c>PeriodReopened</c> event. Stream: <c>employee-{employeeId}</c> (ADR-018 D6).
/// </para>
/// </summary>
public sealed class BackdateWorklistRowCreated : DomainEventBase
{
    public override string EventType => "BackdateWorklistRowCreated";

    public required Guid WorklistId { get; init; }
    public required string EmployeeId { get; init; }

    /// <summary><c>EXPORTED_MONTH</c> | <c>SETTLED_YEAR</c>.</summary>
    public required string Kind { get; init; }

    // EXPORTED_MONTH keys (null for SETTLED_YEAR).
    public int? Year { get; init; }
    public int? Month { get; init; }
    /// <summary>The <c>payroll_export_records.export_id</c> this row points at — a REFERENCE, never a FK (ADR-034).</summary>
    public Guid? ExportId { get; init; }

    // SETTLED_YEAR keys (null for EXPORTED_MONTH).
    public string? EntitlementType { get; init; }
    public int? EntitlementYear { get; init; }

    /// <summary><c>PROFILE_CHANGE</c> | <c>AGREEMENT_CODE_CHANGE</c> | <c>EMPLOYMENT_CATEGORY_CHANGE</c> | <c>PRIOR_MONTH_REOPENED</c> (S145) | <c>ORGANISATION_TRANSFER</c> (S148) | <c>EMPLOYMENT_WINDOW_CHANGE</c> (S148) | <c>CONFIG_PUBLISHED</c> (S148) | <c>SKEMA_SAVE</c> (a Skema save into a settled holiday year) | <c>CUSTOMARY_DAY_CHANGE</c> (a customary-day write) | <c>HR_FACTS_CHANGE</c> (an HR-facts write) | <c>FLEX_CAP_EXCEPTION_CHANGE</c> (a flex-cap exception granted or revoked).</summary>
    public required string TriggerKind { get; init; }
    /// <summary>The event that caused this trigger: the correction event for the three correction kinds (the causal
    /// link into dated history), the <c>PeriodReopened</c> event for <c>PRIOR_MONTH_REOPENED</c>, the
    /// <c>UserOrganisationTransferred</c> event for <c>ORGANISATION_TRANSFER</c>, the <c>EmployeeEmploymentStartDateSet</c>
    /// or <c>EmployeeEmploymentEndDateSet</c> event for <c>EMPLOYMENT_WINDOW_CHANGE</c>, and the
    /// <c>EmployeeProfileSoftDeleted</c> event for a profile close (kind <c>PROFILE_CHANGE</c>), and for
    /// <c>CONFIG_PUBLISHED</c> the configuration write's own event: <c>AgreementConfigPublished</c>,
    /// <c>PositionOverrideCreated</c> / <c>Updated</c> / <c>Deactivated</c> / <c>Activated</c>, or
    /// <c>LocalAgreementProfileChanged</c>, for <c>CUSTOMARY_DAY_CHANGE</c> the write's own
    /// <c>CustomaryDayChanged</c>, for <c>SKEMA_SAVE</c> the settled year's <c>EntitlementBalanceRevalued</c>,
    /// for <c>HR_FACTS_CHANGE</c> the write's own <c>EmployeeHrFactsChanged</c>, and for
    /// <c>FLEX_CAP_EXCEPTION_CHANGE</c> the grant's or revoke's own <c>FlexCapExceptionChanged</c>.</summary>
    public required Guid TriggerEventId { get; init; }
    /// <summary>
    /// The EARLIEST DAY whose change can alter the flagged period — the date HR should start
    /// looking from. Its meaning is the same for every trigger kind; only its source differs (S145,
    /// widened together with <c>WorklistTrigger.EffectiveFrom</c> so the field does not fork):
    /// <list type="bullet">
    ///   <item><c>PROFILE_CHANGE</c> / <c>AGREEMENT_CODE_CHANGE</c> / <c>EMPLOYMENT_CATEGORY_CHANGE</c>:
    ///     the correction's effective date — the real backdate, NOT the flagged month's first day
    ///     (a backdate of Tue 29 Sep 2026 that also flags October, whose first week settled it,
    ///     carries 29 Sep on the October row too).</item>
    ///   <item><c>PRIOR_MONTH_REOPENED</c>: the earliest day of the REOPENED month that the flagged
    ///     next month's settlement reads — the Monday of the next month's opening week. September
    ///     2026 reopened under an exported October gives Mon 28 Sep 2026.</item>
    ///   <item><c>ORGANISATION_TRANSFER</c> (S148): the transfer's date.</item>
    ///   <item><c>EMPLOYMENT_WINDOW_CHANGE</c> (S148): the first day of the changed interval; for a start date
    ///     set from none or cleared to none, the Monday of the earliest exported month's opening week (the
    ///     exported-month row) or the earliest day a selected settlement's accrual window opens (the
    ///     settled-year row).</item>
    ///   <item>The profile close (S148; kind <c>PROFILE_CHANGE</c>): the close's own date, today.</item>
    ///   <item><c>CONFIG_PUBLISHED</c> (S148): the configuration write's own date (its applies-from or effective-from),
    ///     which can be earlier than an employee's first matching day (ruling A7).</item>
    ///   <item><c>CUSTOMARY_DAY_CHANGE</c>: the write's first reached day, one value for every row the write
    ///     lands.</item>
    ///   <item><c>SKEMA_SAVE</c>: the first changed day of the save's group in that settled year.</item>
    ///   <item><c>HR_FACTS_CHANGE</c>: the day before the earliest day whose resolved flex-scheme membership the
    ///     write changed (an exit settles on the last day on the scheme), one value for every row the write
    ///     lands.</item>
    ///   <item><c>FLEX_CAP_EXCEPTION_CHANGE</c>: the first day of the exception's month, one value for every row
    ///     the write lands.</item>
    /// </list>
    /// </summary>
    public required DateOnly TriggerEffectiveFrom { get; init; }

    /// <summary>EXPORTED_MONTH: the export record's <c>content_hash</c> at append time.</summary>
    public string? BaselineContentHash { get; init; }
    /// <summary>SETTLED_YEAR: the active settlement's <c>sequence</c> at append time.</summary>
    public int? BaselineSettlementSequence { get; init; }
    /// <summary>SETTLED_YEAR: the active settlement's <c>settlement_state</c> at append time.</summary>
    public string? BaselineSettlementState { get; init; }

    /// <summary>false = a NEW open row was inserted; true = this trigger was APPENDED to an existing open row.</summary>
    public required bool Appended { get; init; }

    /// <summary>The worklist row's version after this write (1 on insert; the ETag the resolve endpoint expects).</summary>
    public required long RowVersion { get; init; }
}
