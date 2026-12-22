using System.Text.Json.Serialization;
using StatsTid.SharedKernel.Models;

namespace StatsTid.SharedKernel.Segmentation;

/// <summary>
/// The frozen INPUTS of one segmented calculation, stored beside the manifest so a replay can
/// re-run the calculation on exactly what it was fed (S145 / A7). Carried by
/// <see cref="SegmentManifest.PlanInputs"/>, by the event
/// <see cref="Events.SegmentManifestCreated.PlanInputs"/> (the record of truth, because the
/// projection is rebuildable from events, ADR-016 D10) and by the
/// <c>segment_manifests.plan_inputs_jsonb</c> column.
///
/// <para>
/// In plain terms: every input the calculation was paid on is stored with it or pinned by id: each
/// piece's part-time fraction, agreement, position and organisation, the agreement configuration
/// sent with each piece (<see cref="ConfigRuns"/>), the opening flex balance, the hours rows and the
/// pay codes its lines were given (<see cref="WageTypeCodes"/>).
/// Agreement configurations are data that administrators publish and date (ADR-043 D12), so they
/// are frozen by value, and a replay sends exactly these and never looks them up again
/// (ADR-016 D10). Only the arithmetic is code: its version is recorded
/// (<see cref="EvaluationModel"/>), and a replay whose engine answers another version is refused
/// by name rather than silently recomputed.
/// </para>
///
/// <para>
/// <b>Required members (S145 ruling R-18).</b> A missing member is a damaged record, refused at
/// replay; a member that may legitimately be absent is nullable here and omitted in the JSON.
/// Every non-nullable member therefore carries <c>[JsonRequired]</c>, so decoding a stored record
/// that lacks one throws a <see cref="System.Text.Json.JsonException"/> instead of reading the
/// missing member as its default (a missing opening flex balance read as 0 would replay a
/// different month while every digest still matched). <see cref="SettlementCutoff"/> is not
/// required: a null cutoff is legitimate (R41) and is written as an omitted key.
/// <see cref="ConfigRuns"/> is not required either, for the opposite reason: its absence marks a
/// record written before the configurations were frozen, which a replay refuses by name (R-5).
/// <see cref="WageTypeCodes"/> is optional for the same reason.
/// </para>
///
/// <para>
/// Pure data; no logic. Equality is by reference for the list members (a record compares its
/// members with their own <c>Equals</c>, and a list does not compare by content), so tests
/// compare the members, not the record.
/// </para>
/// </summary>
/// <param name="Pieces">
/// One <see cref="FrozenPiece"/> per EMPLOYED segment of the plan, so the pieces cover every EMPLOYED
/// day the calculation evaluated. A manifest recorded before the opening week's context days retired
/// (ADR-043) also holds pieces before the period; a replay sends them as recorded. A replay builds
/// the employment profile from the piece covering each day; it does not ask the dated resolver.
/// </param>
/// <param name="SettlementCutoff">
/// The frozen settlement cutoff (R41): the employment window's inclusive <c>End</c> when that is
/// on or before the period end, otherwise <c>null</c>. It must be frozen because it cannot be
/// recovered from the plan: the planner turns a window end into a boundary at <c>End + 1</c>, the
/// boundary detector drops any boundary after the period end, and a planned segment carries no
/// window end. A leaver whose last day is the 30th and a stayer therefore have identical pieces
/// and segments for that month, yet only the leaver's month ends in the leaver exit (ADR-043 D6).
/// </param>
/// <param name="OpeningFlexBalance">
/// The opening flex balance the calculation used. A replay reads it from here and takes no value
/// from its caller.
/// </param>
/// <param name="EntryEventIds">
/// The <c>TimeEntryRegistered</c> event ids the calculation read, sorted ordinally by string form
/// (the same order the digest lines use). A replay re-reads exactly these rows by id; only an id
/// that is genuinely absent is refused.
/// </param>
/// <param name="AbsenceEventIds">
/// The <c>AbsenceRegistered</c> event ids the calculation read, sorted the same way.
/// </param>
/// <param name="AsOfOutboxId">
/// The highest <c>outbox_id</c> among the rows consumed: the as-of mark of the read. The
/// manifest's <c>CreatedAt</c> is a wall clock at build time, not an as-of, so the binding to
/// the data is the recorded id set together with this mark.
/// </param>
/// <param name="EntriesDigest">
/// Lowercase-hex SHA-256 of the entry rows exactly as read, before any normalization, so a
/// replay can prove the rows are unchanged.
/// </param>
/// <param name="AbsencesDigest">
/// The same digest over the absence rows.
/// </param>
/// <param name="EvaluationModel">
/// The evaluation-model marker the Rule Engine returned (for example
/// <c>monthly-norm-v1</c>). A replay is refused when it no longer matches.
/// </param>
public sealed record PlanInputs(
    [property: JsonRequired] IReadOnlyList<FrozenPiece> Pieces,
    DateOnly? SettlementCutoff,
    [property: JsonRequired] decimal OpeningFlexBalance,
    [property: JsonRequired] IReadOnlyList<Guid> EntryEventIds,
    [property: JsonRequired] IReadOnlyList<Guid> AbsenceEventIds,
    [property: JsonRequired] long AsOfOutboxId,
    [property: JsonRequired] string EntriesDigest,
    [property: JsonRequired] string AbsencesDigest,
    [property: JsonRequired] string EvaluationModel)
{
    /// <summary>
    /// The agreement configuration sent to the Rule Engine with each of <see cref="Pieces"/>, by value: one
    /// <see cref="FrozenConfigRun"/> per piece, in the pieces' order (<c>ConfigRuns[i]</c> for <c>Pieces[i]</c>),
    /// each with the key of the run the piece lies in and the full configuration in force over it (ADR-043 D12:
    /// every value a calculation used is frozen into its manifest; ADR-016 D10). A replay sends exactly these
    /// and never resolves a configuration again (R42), so a configuration published or re-dated after the
    /// calculation never changes what a replay shows; it reaches a paid month only through an explicit
    /// correction. Two pieces of one run (a part-time fraction change cuts a piece, not a run) each carry the
    /// configuration: one entry per piece keeps replay a plain index match.
    ///
    /// <para>
    /// Optional and NOT <c>[JsonRequired]</c> (S148 ruling R-5), deliberately non-positional: a record written
    /// before the configurations were frozen lacks it and decodes with it null, on the projection row and on the
    /// event alike. A required member would make the event path's decode throw, which the store reads as
    /// "not found", so the same old manifest would be refused two different ways. Instead a replay's
    /// completeness check refuses null by name (<c>replay-manifest-without-frozen-inputs</c>), before anything
    /// is evaluated. An empty list goes with an empty <see cref="Pieces"/>.
    /// </para>
    /// </summary>
    public IReadOnlyList<FrozenConfigRun>? ConfigRuns { get; init; }

    /// <summary>
    /// The frozen provenance of <see cref="OpeningFlexBalance"/> (S146): <c>LEDGER_START</c>,
    /// <c>CHAINED</c>, <c>REHIRE</c> or <c>UNTRACKED</c>. A replay copies it onto its result.
    /// Optional and NOT <c>[JsonRequired]</c>: absent in a record stored before S146, read as
    /// null. Deliberately non-positional so no existing construction changes, and deliberately
    /// outside the completeness check of a stored record.
    /// </summary>
    public string? OpeningFlexProvenance { get; init; }

    /// <summary>
    /// The person's flex-scheme membership as dated rows, frozen with the month's proof (ADR-043 D2). It runs
    /// from the window's first day to the month's last day plus one: the window starts on the ledger start's first
    /// day (the first month whose flex balance was recorded) when it exists and is before the month, otherwise on
    /// the month's first day. It holds membership facts only and is independent of employment: it covers days outside
    /// employment, which <see cref="Pieces"/> cannot (a piece is an employed stretch).
    ///
    /// <para>
    /// The rows are maximal runs of equal resolved membership (a null "on the flex scheme" resolves to on), and
    /// a row exists only where the resolved value changes, so a regime-only HR-facts row and a null to explicit-on
    /// row add no row. The first row starts exactly on the window's first day, never on the HR-facts row's own
    /// <c>effective_from</c>, so the window can be read from the manifest alone; each row runs to the day before
    /// the next row's <see cref="FrozenMembershipRow.From"/>, the last to the window's end. A month with no
    /// HR-facts row at all is one row, on. When set it is never empty: it always has at least the first row, on
    /// the window's start (R-D15). A writer never produces an empty list, and the pay-inputs recheck refuses an
    /// empty one as it refuses a missing one. Optional and NOT <c>[JsonRequired]</c>, non-positional and omitted
    /// when null: a record written before it existed reads it as null ("not set").
    /// </para>
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FrozenMembershipRow>? MembershipTimeline { get; init; }

    /// <summary>
    /// The pay codes the calculation gave its lines (QUAL-259): one <see cref="FrozenWageTypeCode"/> per segment and
    /// time type that produced a line, sorted by date, then time type. Pay codes are data that administrators edit, so
    /// a replay reads them here and never in the mapping table (ADR-016 D10): a code changed, deleted or filled in
    /// since does not change what the replay shows.
    ///
    /// <para>
    /// A month without lines holds an empty list. Null means a record written before the codes were stored, which a
    /// replay refuses by name (<c>replay-manifest-without-frozen-inputs</c>). Optional, NOT <c>[JsonRequired]</c> and
    /// omitted when null, so such a record still decodes, on the projection row and on the event alike.
    /// </para>
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FrozenWageTypeCode>? WageTypeCodes { get; init; }
}

/// <summary>
/// One pay code of <see cref="PlanInputs.WageTypeCodes"/>: lines of <paramref name="TimeType"/> in the segment starting
/// on <paramref name="SegmentStart"/> were exported under <paramref name="WageType"/>.
///
/// <para>
/// A calculation always stores all three. They are nullable and NOT <c>[JsonRequired]</c> on purpose: a required member
/// that is missing makes the whole event undecodable, which a replay reports as "manifest not found". As null it reaches
/// the replay's completeness check, which refuses the damaged record by name.
/// </para>
/// </summary>
/// <param name="SegmentStart">The segment's first day, the day the code was looked up on.</param>
/// <param name="TimeType">The time type of the lines.</param>
/// <param name="WageType">The pay code.</param>
public sealed record FrozenWageTypeCode(DateOnly? SegmentStart, string? TimeType, string? WageType);

/// <summary>
/// One row of <see cref="PlanInputs.MembershipTimeline"/>: from <paramref name="From"/> (inclusive) the person's
/// resolved flex-scheme membership is <paramref name="OnFlexScheme"/>, until the day before the next row's
/// <paramref name="From"/> or the timeline's end. The value is resolved (never null): a null HR fact is on.
/// </summary>
/// <param name="From">First day the membership holds.</param>
/// <param name="OnFlexScheme">The resolved membership from that day.</param>
public sealed record FrozenMembershipRow(
    [property: JsonRequired] DateOnly From,
    [property: JsonRequired] bool OnFlexScheme);

/// <summary>
/// The per-piece profile inputs of one stretch of employed days, frozen into
/// <see cref="PlanInputs.Pieces"/> (S145 / A7): a date range, the part-time fraction and the
/// agreement in force over it, and the position. Both replay lanes build the employment profile
/// from the piece covering a day instead of reading the dated profile history.
///
/// <para>
/// <b>Required members (S145 ruling R-18).</b> A missing member is a damaged record, refused at
/// replay; a member that may legitimately be absent is nullable here and omitted in the JSON. The
/// four non-nullable members carry <c>[JsonRequired]</c>; <see cref="Position"/> does not (null
/// when no position applies, written as an omitted key).
/// </para>
/// </summary>
/// <param name="From">First day of the piece (inclusive).</param>
/// <param name="To">Last day of the piece (inclusive).</param>
/// <param name="PartTimeFraction">The part-time fraction in force over the piece.</param>
/// <param name="AgreementCode">The agreement code in force over the piece.</param>
/// <param name="Position">The position code in force over the piece, or <c>null</c> when none applies.</param>
public sealed record FrozenPiece(
    [property: JsonRequired] DateOnly From,
    [property: JsonRequired] DateOnly To,
    [property: JsonRequired] decimal PartTimeFraction,
    [property: JsonRequired] string AgreementCode,
    string? Position)
{
    /// <summary>
    /// The organisation (institution) the employee belonged to over the piece: the dated record's, never a
    /// request body's (ADR-040 D4). It selects the institution's local profile, so it is part of the key of the
    /// run whose configuration was frozen with the piece (<see cref="FrozenConfigRun.OrgId"/>, ADR-043 D12), and a
    /// replay builds the piece's profile with it without reading the employee's organisation history (R42). No
    /// rule reads it, so it is not sent to the Rule Engine. Optional, NOT <c>[JsonRequired]</c> and
    /// non-positional, so no existing construction changes (S148 ruling R-5): absent in a record written before it
    /// existed, read as null and omitted in the JSON when null, like <see cref="Position"/>; a replay refuses a
    /// piece without one as a manifest without frozen inputs.
    /// </summary>
    public string? OrgId { get; init; }

    /// <summary>
    /// Whether the person was on the flex scheme over the piece, resolved from the dated HR facts (ADR-043 D2).
    /// The frozen value is the RESOLVED one (a person with no recorded membership is on, so it is true, never
    /// null). Null appears only in a record written before it existed, and is read as on. A change of membership
    /// is a planner boundary, so one value holds over a whole piece. Optional, NOT <c>[JsonRequired]</c>,
    /// non-positional and omitted when null. Payroll sends it to the Rule Engine with the piece, where an off-scheme
    /// day's hours stay out of flex (R-D43).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? OnFlexScheme { get; init; }

    /// <summary>
    /// The RESOLVED membership on the month's last day plus one, set on the LAST piece only and null on every
    /// other piece, for a stayer as much as for a leaver (it is not tied to a settlement cutoff). It equals the
    /// <see cref="PlanInputs.MembershipTimeline"/>'s value on that day. An exit sits in the month holding the last
    /// day on the scheme (O-2), so a change starting on the 1st of M exits in M-1, and M-1 needs the day after its
    /// own last day; the exit arithmetic reads this and nothing else does. Same optionality as
    /// <see cref="OnFlexScheme"/>. Null means a record written before it existed, read as not set (not as on).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? OnFlexSchemeDayAfter { get; init; }

    /// <summary>
    /// Whether the person held a manager's flex-cap exception for the calculated month (ADR-043 D6; HRP-029): true on
    /// EVERY piece holding a day of the month when an ACTIVE exception exists for it, null on every piece otherwise, and
    /// never false (W2e-13), so a month without an exception freezes exactly the bytes it froze before this member
    /// existed. A context piece (days before the month; only in a manifest stored before S150 W3, TASK-15070) carries
    /// none: the engine settles only the period's own days and
    /// compares only the pieces holding one of them. One value holds over the whole month, so no piece is filtered (not
    /// by a leaver's cutoff, not by membership). Payroll sends it to the Rule Engine with the piece (the wire key
    /// <c>flexCapException</c>), whose month-end cap test then removes nothing (OQ-W2e-1 = (b)); the pay-inputs recheck
    /// compares it with the rest of the piece. Optional, NOT <c>[JsonRequired]</c>, non-positional and omitted when
    /// null; null is read as no exception, as in a record written before it existed.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? FlexCapException { get; init; }
}

/// <summary>
/// The agreement configuration frozen with one <see cref="FrozenPiece"/>, in
/// <see cref="PlanInputs.ConfigRuns"/>: the key of the run the piece lies in (its dates, agreement, OK
/// version, position and organisation; nothing that selects a configuration changes inside a run) and the
/// <see cref="AgreementRuleConfig"/> the calculation sent to the Rule Engine with that piece, every public
/// member by value (ADR-043 D12, ADR-016 D10). The key repeats the piece's own values, so a replay can check
/// that the entry belongs to its piece before sending the configuration; an entry that does not match is a
/// damaged record, refused by name.
///
/// <para>
/// <b>Required members (S145 ruling R-18, as on <see cref="FrozenPiece"/>).</b> The five non-nullable members
/// carry <c>[JsonRequired]</c>; <see cref="Position"/> and <see cref="OrgId"/> do not (null when none applies,
/// written as an omitted key). A record written before the configurations were frozen lacks the whole
/// <see cref="PlanInputs.ConfigRuns"/> member, never part of an entry.
/// </para>
///
/// <para>
/// <b>What "by value" covers.</b> A null member is omitted from the JSON (the event serializer by policy, the
/// nine flex members by their own attribute) and an omitted member decodes to its initializer. The members
/// with an initializer are never null: the one reference-typed one,
/// <see cref="AgreementRuleConfig.DefaultCompensationModel"/>, is <c>NOT NULL</c> in <c>agreement_configs</c>
/// and every layer copies it from the central version. The nine local flex, office-hours and credit-basis
/// members have no initializer and are null when the local profile sets none; they read back null.
/// </para>
///
/// <para>
/// <see cref="CustomaryDays"/> is optional like <see cref="PlanInputs.ConfigRuns"/>: null in a record written
/// before the customary days were frozen.
/// </para>
/// </summary>
/// <param name="From">First day of the piece (inclusive).</param>
/// <param name="To">Last day of the piece (inclusive).</param>
/// <param name="AgreementCode">The agreement code of the piece.</param>
/// <param name="OkVersion">The OK version of the piece's days (a piece lies in one OK version, ADR-003).</param>
/// <param name="Position">The position code of the piece, or <c>null</c> when none applies.</param>
/// <param name="OrgId">The organisation of the piece (<see cref="FrozenPiece.OrgId"/>).</param>
/// <param name="Config">The configuration sent with the piece: central → position override → the
/// organisation's local profile, as resolved for the piece's first day.</param>
public sealed record FrozenConfigRun(
    [property: JsonRequired] DateOnly From,
    [property: JsonRequired] DateOnly To,
    [property: JsonRequired] string AgreementCode,
    [property: JsonRequired] string OkVersion,
    string? Position,
    string? OrgId,
    [property: JsonRequired] AgreementRuleConfig Config)
{
    /// <summary>
    /// The run's days that hold a customary day, one <see cref="FrozenCustomaryDay"/> per such day, ordered by
    /// date, each the one custom that counts that day (<see cref="CustomaryDayPrecedence.Select"/>). Non-positional,
    /// NOT <c>[JsonRequired]</c> and omitted when null: null = not set (a record written before it existed); an
    /// empty list = the run holds no customary day. Payroll sends it to the Rule Engine, on the timeline call and the
    /// piece's absence call, where a paid day off given to everyone is credited (R-D43).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FrozenCustomaryDay>? CustomaryDays { get; init; }
}

/// <summary>
/// One customary day frozen into <see cref="FrozenConfigRun.CustomaryDays"/>: the date and the form of the custom
/// that counts on it (ADR-043 D9). <paramref name="PaidMode"/> is carried so the core can credit
/// <c>GIVEN_TO_ALL</c> days only; it is null for a closure day (<c>PAID_DAY_OFF</c> has one, a closure day none).
/// <paramref name="PartFromTime"/> is set for part <c>FROM_TIME</c> and <paramref name="PartHours"/> for part
/// <c>HOURS</c>; both are null for <c>WHOLE_DAY</c>. Nullable members are omitted when null.
/// </summary>
/// <param name="Date">The day.</param>
/// <param name="Kind"><c>PAID_DAY_OFF</c> or <c>CLOSURE_DAY</c>.</param>
/// <param name="Part"><c>WHOLE_DAY</c>, <c>FROM_TIME</c> or <c>HOURS</c>.</param>
/// <param name="PartFromTime">The clock time from which the day is off, for <c>FROM_TIME</c>.</param>
/// <param name="PartHours">The full-time hours credited, for <c>HOURS</c>.</param>
/// <param name="PaidMode"><c>GIVEN_TO_ALL</c> or <c>ON_REQUEST</c> for a paid day off, null for a closure day.</param>
public sealed record FrozenCustomaryDay(
    [property: JsonRequired] DateOnly Date,
    [property: JsonRequired] string Kind,
    [property: JsonRequired] string Part,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TimeOnly? PartFromTime,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? PartHours,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PaidMode);
