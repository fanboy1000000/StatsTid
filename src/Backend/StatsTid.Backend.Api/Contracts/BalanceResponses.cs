using System.ComponentModel.DataAnnotations;

namespace StatsTid.Backend.Api.Contracts;

// S120 / TASK-12000 (Fork B retrofit Pass 7, PAT-010/PAT-012) — named response records for the
// balance family (BalanceEndpoints: /summary, /series, /year-overview). At S120 each record was an
// EXACT shape-copy of the anonymous object its handler had returned: same member NAMES, same
// ORDER, same nullability — serialized camelCase via the minimal-API
// JsonSerializerDefaults.Web default, NO [JsonPropertyName] — byte-identical on the wire except the
// ONE owner-ruled delta (ruling #2: the year-overview empty-config category row gains
// settlement: null — see YearOverviewCategory). The family has grown since, by named members
// (S146: flexBalanceMonth; S150 TASK-15054: flexOutcome); this paragraph is the S120 history.
//
// SIBLING RULE: the /summary settled-year reader (both branches) and the /year-overview
// closed-ferieår disposition emit the IDENTICAL 8-key shape (BalanceEndpoints.cs settled/pending
// branches + the closed-settlement disposition) — ONE record (SettlementDispositionInfo) serves
// all THREE construction sites (PAT-012 paved road §1).
//
// Every decimal day-count is copied verbatim from the row/computation site — never re-rounded at
// the serialization site.

/// <summary>The recorded ADR-033 settlement disposition — the shared 8-key shape of
/// <c>entitlements[].settlement</c> (/summary) AND <c>categories[].settlement</c>
/// (/year-overview). Null-valued (never key-omitted) for an unsettled year. A CLR-nullable
/// complex member on both parents — rides the S117 allOf nullable-complex wrapper.</summary>
public sealed record SettlementDispositionInfo(
    // Authority: the vacation_settlements settlement_state DB CHECK,
    // docker/postgres/init.sql:3019 (PENDING_REVIEW / SETTLED / REVERSED).
    [property: AllowedValues("PENDING_REVIEW", "SETTLED", "REVERSED")]
    string State,
    decimal TransferDays,   // §21 — to next-year carryover_in
    decimal PayoutDays,     // §24 — auto-payout
    decimal ForfeitDays,    // §34 — the D9 expiring bucket; 0 when the waiting row is a debt
    bool ForfeitPending,    // false when the waiting row is a debt: nothing is about to lapse
    // Authority: the NAMED constraint vacation_settlements_review_disposition,
    // docker/postgres/init.sql:3081-3084 (FORFEIT / DEFER / MODREGNING / WAIVED /
    // FERIEHINDRING; nullable) + the legacy DROP/re-ADD convergence at init.sql:3773-3781.
    // `required`/`nullable` are ORTHOGONAL to the enum set (S113): null is admissible iff
    // nullable — the set constrains only non-null values.
    [property: AllowedValues("FORFEIT", "DEFER", "MODREGNING", "WAIVED", "FERIEHINDRING")]
    string? ReviewDisposition,
    decimal? ClaimDispositionDays,  // non-null iff MODREGNING/WAIVED
    decimal DaysOwed);              // a debt still waiting for a decision (VacationDebt), as a positive number; else 0

/// <summary>One element of <see cref="BalanceSummaryResponse.Entitlements"/> — the 10-member
/// per-entitlement row. <paramref name="Settlement"/> is null for an unsettled year (the S117
/// allOf wrapper's list-nested application #1).</summary>
public sealed record BalanceEntitlementRow(
    string Type,
    string Label,
    decimal TotalQuota,
    decimal Earned,
    decimal Used,
    decimal Planned,
    decimal CarryoverIn,
    decimal Remaining,
    int EntitlementYear,
    SettlementDispositionInfo? Settlement);

/// <summary>The nested <c>overtimeBalance</c> member of <see cref="BalanceSummaryResponse"/> —
/// 5 members. The parent member is CLR-nullable (null when no overtime_balances row exists for
/// the year) — the S117 allOf wrapper's application #2. <paramref name="CompensationModel"/>
/// carries the [AllowedValues] enum DECLARED at S122 citing the DB CHECK
/// overtime_balances_compensation_model_check (init.sql overtime_balances.compensation_model;
/// the S120 P6 authority gap is closed — TASK-12200).</summary>
public sealed record BalanceSummaryOvertimeInfo(
    decimal Accumulated,
    decimal PaidOut,
    decimal AfspadseringUsed,
    decimal Remaining,
    // Authority: the DB CHECK overtime_balances_compensation_model_check (init.sql
    // overtime_balances.compensation_model) — the closed model vocabulary (S122 / TASK-12200).
    [property: AllowedValues("AFSPADSERING", "UDBETALING")]
    string CompensationModel);

/// <summary>
/// The recorded flex outcome of one month: what that month's flex settlement did besides moving the
/// balance (ADR-043 D6). The shared shape of <c>flexOutcome</c> on the balance summary
/// (<see cref="BalanceSummaryResponse.FlexOutcome"/>) and on each team-overview row
/// (<see cref="TeamOverviewEmployeeRow.FlexOutcome"/>); ONE record serves both sites (PAT-012), so
/// a person's own screen and their leader's row cannot drift apart. Read from the newest
/// <c>payroll_export_records</c> row carrying balances, the month the sibling <c>flexBalanceMonth</c>
/// names, never the requested month (ADR-034 D4: the Payroll context's table, read read-only).
/// <para>The parent member is null where no month is recorded (and, on a team-overview row, where the
/// month is withheld); when it is present, a ledger record exists, and the CHECK
/// <c>payroll_export_records_balances_paired</c> guarantees <paramref name="CapState"/>,
/// <paramref name="CapRemovedHours"/> and <paramref name="DailyCapExcessHours"/> are set, so they
/// are non-null here. The exit members are all set or all null.</para>
/// </summary>
/// <param name="CapState">The outcome of the month's LAST cap test alone: <c>NO_CAP_CONFIGURED</c> (no
/// plus cap in force at that test), <c>WITHIN_CAP</c>, <c>FORFEITED</c> (that test removed the hours
/// above the plus cap), <c>PAID_1_1</c> (removed and paid out 1:1), <c>EXCEPTION</c> (the month-end
/// test of a month holding a manager's exception, ADR-043 D6: it would have removed hours above the
/// plus cap and kept them), or <c>OFF_SCHEME</c> (no day of the month on the flex scheme; no test
/// ran). It does not say whether hours were removed this month: read
/// <paramref name="CapRemovedHours"/>.</param>
/// <param name="CapRemovedHours">The hours removed above the plus cap, summed over every cap test of
/// the month; 0 when nothing was removed. Above 0 for <c>FORFEITED</c> and <c>PAID_1_1</c>, and also
/// possible under <c>WITHIN_CAP</c>, <c>NO_CAP_CONFIGURED</c> or <c>EXCEPTION</c> (never
/// <c>OFF_SCHEME</c>) when an earlier stretch of the month was capped; under <c>EXCEPTION</c> that is
/// a test just before an exit, which the exception does not change (owner answer OQ-W2e-1 = (b)). A
/// screen shows removed hours whenever this is above 0, never keyed on <paramref name="CapState"/>
/// (S150 Step 5a, R-5a-154).</param>
/// <param name="ExitKind">The month's LAST exit's kind: <c>LEAVER</c> (employment ended) or
/// <c>LEFT_SCHEME</c> (left the flex scheme); null when the month had no exit.</param>
/// <param name="ExitDate">The last exit's date, only for <c>LEFT_SCHEME</c>: the last day on the
/// scheme. Null for <c>LEAVER</c>, whose date is an employment date no response carries (ADR-040
/// D7; S150 ruling W2d-14: the screen names the month, never the day), and null when there was no
/// exit.</param>
/// <param name="ExitForfeitedHours">The positive balances the month's exits closed, summed over every
/// exit; null when the month had no exit.</param>
/// <param name="ExitDeficitHours">The negative balances the month's exits closed, summed as hours
/// owed, never deducted; null when the month had no exit.</param>
/// <param name="MinusCapBreachHours">How far the balance at the month-end cap test lay below the minus
/// cap, recorded and never deducted. 0 means the test ran within the cap; null means no month-end
/// test ran (the month's last stretch on the scheme ended in an exit, mid-month or on its last day,
/// or no day was on the scheme) or no minus cap was in force.
/// The two are different answers (R-D46 ruling 2).</param>
/// <param name="DailyCapExcessHours">The hours worked on the scheme above each day's daily credit cap,
/// summed: work that counted toward no flex; 0 when nothing was left out.</param>
public sealed record FlexOutcomeInfo(
    // Authority: the CHECK payroll_export_records_balances_paired (init.sql, payroll_export_records),
    // which admits these six states; EXCEPTION is the manager's exception's (ADR-043 D6).
    [property: AllowedValues("NO_CAP_CONFIGURED", "WITHIN_CAP", "FORFEITED", "PAID_1_1", "EXCEPTION", "OFF_SCHEME")]
    string CapState,
    decimal CapRemovedHours,
    // Authority: the same CHECK (flex_exit_kind IN ('LEAVER', 'LEFT_SCHEME'); nullable).
    [property: AllowedValues("LEAVER", "LEFT_SCHEME")]
    string? ExitKind,
    DateOnly? ExitDate,
    decimal? ExitForfeitedHours,
    decimal? ExitDeficitHours,
    decimal? MinusCapBreachHours,
    decimal DailyCapExcessHours);

/// <summary>The GET /api/balance/{employeeId}/summary 200 body — 13 scalars + the entitlement
/// rows + the nullable overtime sub-object + the nullable recorded flex outcome.
/// <para>S146 / TASK-14607 (refinement C5, AC-C9) — the flex members come from the flex ledger:
/// <paramref name="FlexBalance"/> is the employee's latest RECORDED closing (the newest
/// <c>payroll_export_records</c> row carrying balances) and <paramref name="FlexBalanceMonth"/> is
/// that record's month as <c>"YYYY-MM"</c>. Both are null together, meaning "no settled month"
/// (the UI's "ingen afregnet måned") — never a made-up 0. Null has that one meaning here: a
/// leader reading a month the employee has not submitted gets 403 before any figure is built
/// (S128). The figure is the latest settled month whichever month is requested, which is why its
/// month travels with it. <paramref name="FlexDelta"/> keeps its type and is the flex movement
/// in the month named by <paramref name="FlexBalanceMonth"/> — <c>closing − opening</c> of that
/// same ledger record — NOT the movement in the requested <paramref name="Month"/>; 0 when
/// nothing is recorded.</para>
/// <para><paramref name="FlexOutcome"/> is that same record's flex outcome (the cap state and the
/// hours removed at the cap, the month's exits, the minus-cap breach, the daily excess; see
/// <see cref="FlexOutcomeInfo"/>), so a balance that dropped can be shown with its reason. It is
/// null exactly when <paramref name="FlexBalance"/> is: no settled month. It travels under the same
/// checks as the balance; none is added or changed (S150 TASK-15054, R11).</para>
/// <para><paramref name="PeriodVersion"/> is the version of the requested month's approval period, and belongs
/// to the figures beside it (ADR-019; QUAL-309). Null when the month has no period.</para></summary>
public sealed record BalanceSummaryResponse(
    string EmployeeId,
    int Year,
    int Month,
    decimal? FlexBalance,
    string? FlexBalanceMonth,
    decimal FlexDelta,
    int VacationDaysUsed,
    decimal VacationDaysEntitlement,
    decimal NormHoursExpected,
    decimal NormHoursActual,
    decimal OvertimeHours,
    string AgreementCode,
    bool HasMerarbejde,
    IReadOnlyList<BalanceEntitlementRow> Entitlements,
    BalanceSummaryOvertimeInfo? OvertimeBalance,
    long? PeriodVersion,
    // Last and optional so an existing construction compiles unchanged (R-D69); the handler sets it.
    FlexOutcomeInfo? FlexOutcome = null);

/// <summary>One point of a <see cref="BalanceSeriesItem"/> accrual curve.
/// <paramref name="MonthEnd"/> is the handler's "yyyy-MM-dd" string (shape-copy — the handler
/// formats explicitly, unlike the DateOnly members elsewhere).</summary>
public sealed record BalanceSeriesPoint(
    string MonthEnd,
    decimal Earned,
    bool IsSelected);

/// <summary>One MONTHLY_ACCRUAL series of GET /api/balance/{employeeId}/series.
/// <paramref name="FerieaarStart"/> is the handler's "yyyy-MM-dd" string (shape-copy).</summary>
public sealed record BalanceSeriesItem(
    string Type,
    string Label,
    decimal AnnualQuota,
    int EntitlementYear,
    string FerieaarStart,
    IReadOnlyList<BalanceSeriesPoint> Points);

/// <summary>The GET /api/balance/{employeeId}/series 200 envelope.</summary>
public sealed record BalanceSeriesResponse(
    string EmployeeId,
    int Year,
    int Month,
    IReadOnlyList<BalanceSeriesItem> Series);

/// <summary>The <c>header</c> member of <see cref="YearOverviewResponse"/>.
/// <paramref name="WeeklyNormHours"/> is null when no dated employment profile covers today, or it
/// has no covering agreement row (graceful, ADR-023 D3). A configuration-lookup refusal leaves no header to serve: the whole
/// response is the Backend's 503 or named 500 <c>config_not_in_force</c> (P-13).
/// <paramref name="FullDayNormHours"/> (S123 / TASK-12302) is the authoritative WEEKDAY full-day
/// norm as-of today (<c>WeeklyNorm × partTimeFraction / 5</c>, 2dp — the same scalar the Skema
/// month GET emits as <c>fullDayNormAtMonthEnd</c>): the FE's days↔hours conversion source. Null
/// for ANNUAL_ACTIVITY or no dated profile (the FE renders the native unit only); can be 0 for a
/// 0% part-time fraction (the FE guards <c>norm &gt; 0</c> before dividing).</summary>
public sealed record YearOverviewHeader(
    string EmployeeName,
    string AgreementCode,
    string OkVersion,
    decimal? WeeklyNormHours,
    decimal? FullDayNormHours);

/// <summary>The <c>tiles</c> member of <see cref="YearOverviewResponse"/> — the designed 6
/// current-balance tiles + the two eligibility affordances. The nullable remainings are null
/// when the type has no config (or the employee is ineligible).
/// <para><paramref name="FerieBasis"/> says what <paramref name="FerieRemaining"/> rests on: the days
/// earned so far (<c>EARNED</c>), the whole year's days granted at once (<c>FULL_YEAR</c>), or a settlement
/// of the vacation year, finished (<c>SETTLED</c>) or waiting for a decision (<c>UNDER_REVIEW</c>). Null when
/// the number is null. <paramref name="FerieEarnedThrough"/> ("yyyy-MM-dd") is set for <c>EARNED</c> only: all
/// that is earned up to that date is in the number; null when nothing is earned yet. Once the last
/// employed day is reached it is the date read (ADR-040 D7); on that day the two are the same.</para>
/// <para>S146 / TASK-14607 (refinement C5, AC-C9) — <paramref name="FlexBalance"/> is the
/// employee's latest RECORDED flex closing and <paramref name="FlexBalanceMonth"/> its month as
/// <c>"YYYY-MM"</c> (the same read as <c>/summary</c>). Both are null together, meaning "no settled
/// month" ("ingen afregnet måned") — never a made-up 0; null has no other meaning on this
/// tile.</para>
/// <para>The child's-sick tile is an allowance PER ILLNESS, not a yearly remainder (there is no
/// yearly cap; QUAL-236): <paramref name="ChildSickDaysPerIllness"/> is the whole sick days one
/// illness gives and <paramref name="ChildSickCallHomeDay"/> whether the call-home day applies, both
/// at today's agreement and OK version, from the same dated CHILD_SICK config the Skema save reads
/// (OK24: 2 and false; OK26: 3 and true). <paramref name="ChildSickDaysPerIllness"/> is null when
/// the employee is ineligible or no CHILD_SICK config is dated at today, and
/// <paramref name="ChildSickCallHomeDay"/> is then false.</para></summary>
public sealed record YearOverviewTiles(
    decimal? FlexBalance,
    string? FlexBalanceMonth,
    decimal? FerieRemaining,
    [property: AllowedValues("EARNED", "FULL_YEAR", "SETTLED", "UNDER_REVIEW")]
    string? FerieBasis,
    string? FerieEarnedThrough,
    decimal? CareDayRemaining,
    decimal? SeniorDayRemaining,
    int SickDaysYtd,
    int? ChildSickDaysPerIllness,
    bool ChildSickCallHomeDay,
    bool ChildSickEligible,
    bool SeniorDayEligible);

/// <summary>One month row of <see cref="YearOverviewResponse.Months"/>.
/// <paramref name="NormHours"/> is null when any norm-bearing day resolves null.
/// <paramref name="Diff"/> is the sum of Skema's day difference over the days that count and are on the flex
/// scheme, and <paramref name="CreditedAbsenceHours"/> the absence and paid customary days counted on the same
/// days. Both are null for a future month, a month with no day that counts, a month wholly off the flex scheme,
/// and, for a leader, a month the employee has not sent or that changed while it was read.
/// The daily flex cap and the days left out mean that
/// <paramref name="WorkedHours"/> + <paramref name="CreditedAbsenceHours"/> − <paramref name="NormHours"/> is not
/// <paramref name="Diff"/> in general.</summary>
public sealed record YearOverviewMonth(
    int Month,
    decimal WorkedHours,
    decimal? NormHours,
    decimal? Diff,
    decimal? CreditedAbsenceHours);

/// <summary>One category row of <see cref="YearOverviewResponse.Categories"/>.
/// <paramref name="Saldo"/> is the 12-element end-of-month remaining array (null entries for
/// config-less months); <paramref name="Settlement"/> is the recorded closed-ferieår disposition
/// (null when unsettled — the S117 allOf wrapper's list-nested application #3).
/// S120 ruling #2 (branch-normalization class, 2nd instance): the empty-config graceful row now
/// ALSO carries <c>settlement: null</c> (pre-S120 it omitted the key; the configured rows always
/// emitted it) — every other member of the empty row is byte-identical.</summary>
public sealed record YearOverviewCategory(
    string Type,
    string Label,
    IReadOnlyList<decimal?> Saldo,
    IReadOnlyList<decimal> Afholdt,
    decimal Expiring,
    int BoundaryMonth,
    SettlementDispositionInfo? Settlement);

/// <summary>One finished vacation year with a debt case, as the employee sees it: never HR's reason.
/// <paramref name="EntitlementYear"/> is the calendar year the vacation year starts in. The states are those of
/// <see cref="VacationDebtItem"/>. <paramref name="DaysOwed"/> is today's debt, and <paramref name="DecidedOn"/>
/// the day of the decision, null when there is none.</summary>
public sealed record YearOverviewVacationDebt(
    int EntitlementYear,
    [property: AllowedValues("WAITING", "CHANGED", "CLAIMED", "GIVEN_UP", "WITHDRAWN")] string State,
    decimal DaysOwed,
    DateOnly? DecidedOn);

/// <summary>The GET /api/balance/{employeeId}/year-overview 200 body.
/// <paramref name="Today"/> is the handler's "yyyy-MM-dd" string (TimeProvider-derived).
/// <paramref name="VacationDebts"/> holds <c>WAITING</c> and <c>CHANGED</c> cases whichever year is asked for, the
/// others only when <paramref name="Year"/> is the year the vacation year ended. Empty for a leader. A vacation year
/// that cannot be worked out is left out.</summary>
public sealed record YearOverviewResponse(
    string EmployeeId,
    int Year,
    string Today,
    YearOverviewHeader Header,
    YearOverviewTiles Tiles,
    IReadOnlyList<YearOverviewMonth> Months,
    IReadOnlyList<YearOverviewCategory> Categories,
    IReadOnlyList<YearOverviewVacationDebt> VacationDebts);
