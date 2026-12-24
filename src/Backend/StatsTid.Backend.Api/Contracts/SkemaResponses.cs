using System.ComponentModel.DataAnnotations;

namespace StatsTid.Backend.Api.Contracts;

// S120 / TASK-12000 (Fork B retrofit Pass 7, PAT-010/PAT-012) — named response records for the
// skema family (SkemaEndpoints: month GET — the program's LARGEST composite — save POST,
// row-preferences PUT). Each record is an EXACT shape-copy of the anonymous object its handler
// previously returned: same member NAMES, same ORDER, same nullability — serialized camelCase
// via the minimal-API JsonSerializerDefaults.Web default, NO [JsonPropertyName].
// BYTE-IDENTICAL wire JSON on every path (the skema family carries NO ruled delta).
//
// SIBLING-RULE decisions (S120 fact sheet):
//   • The 4-member project row (month `projects` / `rowPreferences.projects` /
//     `catalogs.projects` / the row-prefs PUT) is BYTE-IDENTICAL to the S119
//     ProjectResponse (projectId/projectCode/projectName/sortOrder — ProjectResponses.cs) —
//     REUSED, not minted.
//   • `dailyNorm` and `consumptionBasis` rows are the identical { date, hours|null } shape —
//     ONE record (SkemaDayHoursRow).
//   • `workTime` and `boundaryWorkTime` rows are the identical day shape — ONE record.
//   • The 3-member absence-type row (legacy `absenceTypes` + `catalogs.absenceTypes` — one
//     computation, two projections) is ONE record; the 4-member preference row (adds sortOrder)
//     is a SEPARATE sibling (never extends — the S115 lie-amplifier lesson).
//   • The `approval` member was sibling-CHECKED against the S116 ApprovalResponses.cs family:
//     no existing record has the same members — minted new (SkemaApprovalInfo).
//   • The row-preferences PUT 200 body is the month GET's `rowPreferences` member shape —
//     ONE record (SkemaRowPreferencesResponse) serves both surfaces.
//
// The save POST's 17-site 422/400/409 error fan stays UNTYPED (S120 Explicit exclusions).

/// <summary>One absence-type row — the 3-member shape served by BOTH the legacy top-level
/// <c>absenceTypes</c> field and <c>catalogs.absenceTypes</c> (one computation, two
/// projections — the S72-B1 anti-drift identity). <paramref name="Type"/> carries NO enum:
/// the skema absence-type strings are a REFUSED set (S119 precedent, re-ruled S120).</summary>
public sealed record SkemaAbsenceTypeRow(
    string Type,
    string Label,
    bool FullDayOnly);

/// <summary>One time-entry row of the month GET (<c>projectCode</c> maps the projection's
/// nullable TaskId).</summary>
public sealed record SkemaEntryRow(
    DateOnly Date,
    string? ProjectCode,
    decimal Hours);

/// <summary>One absence row of the month GET. <paramref name="Feriedage"/> is the ADR-032
/// recorded per-absence day-equivalent, nullable passthrough (null on zero-norm days /
/// non-entitlement rows). <paramref name="CreditedHours"/> is the hours the day's allocation gives the row
/// (<c>DayAllocation</c> over the day's stored rows, its planned hours, its stored worked hours and its customary
/// day; S150 DV-9, the split the recorded use is derived from): what a paid row is credited, what unpaid leave lowers
/// the norm by. Below <paramref name="Hours"/> when the day cannot hold the row; null when no dated profile covers the
/// day.</summary>
public sealed record SkemaAbsenceRow(
    DateOnly Date,
    string AbsenceType,
    decimal Hours,
    decimal? Feriedage,
    decimal? CreditedHours);

/// <summary>One wall-clock work interval ("HH:mm" / "HH:mm:ss" strings, no date part), as stored.
/// <paramref name="Invalid"/>: the period cannot be read (<c>WorkClock</c>), so it counts 0.</summary>
public sealed record SkemaWorkIntervalRow(
    string Start,
    string End,
    bool Invalid);

/// <summary>One day's self-recorded work time — the shape of BOTH <c>workTime</c> and
/// <c>boundaryWorkTime</c> rows (identical projections; sibling rule).</summary>
public sealed record SkemaWorkTimeDayRow(
    DateOnly Date,
    IReadOnlyList<SkemaWorkIntervalRow> Intervals);

/// <summary>One { date, hours|null } day row — the shape of <c>dailyNorm</c> (the day's norm, the
/// month norm's share: 0 on a weekend day or a søgnehelligdag; null where no dated profile covers a working
/// day), <c>consumptionBasis</c> (the day's planned hours, the ADR-032 served==guard basis; null where no dated
/// profile covers a working day) and <c>minimumRest</c> (the minimum rest in force that day). Identical shapes —
/// ONE record (sibling rule).</summary>
public sealed record SkemaDayHoursRow(
    DateOnly Date,
    decimal? Hours);

/// <summary>
/// One day of the month GET's <c>days</c> member (S150 P-3; C3-R3, C3-R4): what the screen needs to count the day
/// as payroll does.
/// <list type="bullet">
///   <item><description><paramref name="PlannedHours"/>: the day's planned hours (ADR-043 D2), the figure the save's
///   day bound and the vacation divisor read, the same figure as <c>consumptionBasis</c>: 0 on a weekend day or a
///   søgnehelligdag, null where no dated profile covers a working day.</description></item>
///   <item><description><paramref name="ClosureDay"/>: the institution's customary day that counts this day is a
///   closure day; it credits nothing, and the day's norm counts (ADR-043 D9, RQ-h).</description></item>
///   <item><description><paramref name="CustomaryDay"/>: a paid customary day off given to everyone counts this day;
///   it is the day's first claimant (RQ-f) and is shown as the day's row.</description></item>
///   <item><description><paramref name="CustomaryDayHours"/>: that paid day off's hours before the day's room clips
///   them (unclipped, C3-R3; the screen credits min(these, max(0, planned − worked))); 0 when none counts; null when
///   one counts but its hours cannot be computed, a clock-time custom on a weekday with no office-hours window, which
///   payroll refuses until it is repaired (S150 W2d-4).</description></item>
///   <item><description><paramref name="OnFlexScheme"/>: the person is on the flex scheme that day, from HR's dated
///   record (no record, or no value, is on; C3-R4).</description></item>
///   <item><description><paramref name="FlexDailyCreditCapHours"/>: the institution's daily flex credit cap in force
///   that day, from the day's own dated configuration, the one its norm and planned hours come from and payroll
///   freezes for the day (S150 R-5a-144). On a flex-scheme day payroll counts at most this many worked hours toward
///   flex; the hours above it are the day's excess, kept out of flex (<c>FlexBalanceRule</c>). Served on every day a
///   dated record covers, weekend days and søgnehelligdage included, since work on them is capped too; null when no
///   cap is configured or no dated record covers the day. A configuration value, not an employment date (ADR-040
///   D7). It does not enter the day bound, the allocation or <c>creditedHours</c>.</description></item>
/// </list>
/// A weekend day or a søgnehelligdag carries no customary day. Configuration, membership and credit figures only: no
/// employment date (ADR-040 D7).
/// </summary>
public sealed record SkemaDayRow(
    DateOnly Date,
    decimal? PlannedHours,
    bool ClosureDay,
    bool CustomaryDay,
    decimal? CustomaryDayHours,
    bool OnFlexScheme,
    decimal? FlexDailyCreditCapHours);

/// <summary>The month GET's <c>approval</c> member — the approval-period projection.
/// CLR-nullable on the parent (null when no approval period exists for the month) — the S117
/// allOf nullable-complex wrapper's application #4. Minted NEW after the sibling-CHECK against
/// ApprovalResponses.cs (no sibling of the same shape exists). <paramref name="Version"/> belongs to the hours
/// beside it: the <c>If-Match</c> value for approve, reject and reopen (ADR-019; QUAL-309).
/// <paramref name="BlankWeekdays"/> is never null: the blank weekdays accepted at the send while the month is sent
/// (<see cref="StatsTid.Backend.Api.ApprovalVisibility.IsSubmittedToManager"/>), otherwise empty (QUAL-335).</summary>
public sealed record SkemaApprovalInfo(
    Guid PeriodId,
    // Authority: the approval_periods status CHECK, docker/postgres/init.sql:1119 (5-state) —
    // the same set the S116 ApprovalResponses records declare (re-cited per the S120 Enums row).
    [property: AllowedValues("DRAFT", "SUBMITTED", "EMPLOYEE_APPROVED", "APPROVED", "REJECTED")]
    string Status,
    DateOnly? EmployeeDeadline,
    DateOnly? ManagerDeadline,
    DateTime? EmployeeApprovedAt,
    string? RejectionReason,
    long Version,
    IReadOnlyList<DateOnly> BlankWeekdays);

/// <summary>One visible absence-type row of <see cref="SkemaRowPreferencesResponse"/> — the
/// 3-member catalog row PLUS the dense effective <c>sortOrder</c>. A SEPARATE sibling of
/// <see cref="SkemaAbsenceTypeRow"/> (different wire shape — never extends).</summary>
public sealed record SkemaRowPreferenceAbsenceRow(
    string Type,
    string Label,
    bool FullDayOnly,
    int SortOrder);

/// <summary>The R4 row-preference container — served as the month GET's <c>rowPreferences</c>
/// member AND as the PUT /api/skema/{employeeId}/row-preferences 200 body (the PUT always
/// serves <c>configured: true</c>; sibling rule — one shape, two surfaces). Project rows REUSE
/// the S119 <see cref="ProjectResponse"/> (byte-identical 4-member shape).</summary>
public sealed record SkemaRowPreferencesResponse(
    bool Configured,
    IReadOnlyList<ProjectResponse> Projects,
    IReadOnlyList<SkemaRowPreferenceAbsenceRow> AbsenceTypes);

/// <summary>The month GET's <c>catalogs</c> member — the selection-INDEPENDENT addable sets
/// (org project catalog + the filtered absence-type chain).</summary>
public sealed record SkemaCatalogs(
    IReadOnlyList<ProjectResponse> Projects,
    IReadOnlyList<SkemaAbsenceTypeRow> AbsenceTypes);

/// <summary>The GET /api/skema/{employeeId}/month 200 body — the composite monthly spreadsheet
/// payload (20 top-level members). <paramref name="FullDayNormAtMonthEnd"/> is the nullable R10
/// scalar; <paramref name="Approval"/> is the nullable-complex member (S117 wrapper).
/// <paramref name="Days"/> is one <see cref="SkemaDayRow"/> per day of the month (S150 P-3).
/// <paramref name="MinimumRest"/> is the minimum rest (<c>MinimumRestHours</c>) of the agreement
/// configuration in force on each day of <c>[monthStart, monthEnd + 1]</c>, one row per day, for the day's
/// own dated record: the screen's instant rest warning judges each work end by the value of its own date
/// (S0-4, RR-7), and a finding can fall on the next month's first day but never before the month.
/// <c>hours</c> is null where no dated record covers the day, and on <c>monthEnd + 1</c> also where no
/// configuration is in force yet. <paramref name="MonthToken"/> is the fingerprint of the content served
/// (<see cref="StatsTid.Backend.Api.Services.MonthContent"/>), never null; a send that carries it back is refused when
/// the month has changed since.</summary>
public sealed record SkemaMonthResponse(
    int Year,
    int Month,
    int DaysInMonth,
    IReadOnlyList<ProjectResponse> Projects,
    IReadOnlyList<SkemaAbsenceTypeRow> AbsenceTypes,
    IReadOnlyList<SkemaEntryRow> Entries,
    IReadOnlyList<SkemaAbsenceRow> Absences,
    IReadOnlyList<SkemaWorkTimeDayRow> WorkTime,
    IReadOnlyList<SkemaDayHoursRow> DailyNorm,
    SkemaApprovalInfo? Approval,
    DateOnly EmployeeDeadline,
    DateOnly ManagerDeadline,
    SkemaRowPreferencesResponse RowPreferences,
    SkemaCatalogs Catalogs,
    IReadOnlyList<SkemaWorkTimeDayRow> BoundaryWorkTime,
    decimal? FullDayNormAtMonthEnd,
    IReadOnlyList<SkemaDayHoursRow> ConsumptionBasis,
    IReadOnlyList<SkemaDayHoursRow> MinimumRest,
    IReadOnlyList<SkemaDayRow> Days,
    string MonthToken);

/// <summary>The POST /api/skema/{employeeId}/save 200 receipt. <paramref name="Saved"/> is the count of
/// emitted registration events (entries + work-time days + absences). <paramref name="Days"/> is the days this save
/// changed, ascending, each once, and empty when it changed nothing: the save can revalue an absence it did not post,
/// and the page must learn of it from the save itself.</summary>
public sealed record SkemaSaveResponse(
    int Saved,
    IReadOnlyList<SkemaSavedDay> Days);

/// <summary>One day a save changed, with every absence stored on it after the save; an empty list when none is.</summary>
public sealed record SkemaSavedDay(
    DateOnly Date,
    IReadOnlyList<SkemaSavedAbsence> Absences);

/// <summary>One stored absence of a <see cref="SkemaSavedDay"/>. <paramref name="Feriedage"/> is the recorded
/// vacation days (ADR-032), null as on <see cref="SkemaAbsenceRow"/>.</summary>
public sealed record SkemaSavedAbsence(
    DateOnly Date,
    string AbsenceType,
    decimal Hours,
    decimal? Feriedage);
