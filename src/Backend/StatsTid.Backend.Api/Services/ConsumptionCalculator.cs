using Npgsql;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Backend.Api.Services;

/// <summary>
/// S66 / TASK-6603 — the vacation-consumption ("feriedage") calculator (ADR-032 D1/D3).
/// Converts an absence's <c>Hours</c> into entitlement day-equivalents (<c>feriedage</c>)
/// against the employee's REAL per-day norm (<c>fullDayHours</c>), replacing the legacy flat
/// <c>Hours ÷ 7.4</c> divisor. A half-time employee's full work day (3.7h) now consumes a full
/// feriedag (1.0), not 0.5.
///
/// <para>
/// <b>Composition (the S65 drift-proof seam, PAT/ADR-032 D1).</b> The per-weekday norm is NOT
/// recomputed here — it is delegated to <see cref="DailyNormCalculator"/> (one shared norm impl,
/// consumed by the Skema month read, the Balance year-overview read, and now consumption). This
/// calculator only adds the ADR-032 D3 semantics on top of that norm:
/// <list type="bullet">
///   <item><description>weekend (norm == 0) ⇒ <c>fullDayHours = 0</c>;</description></item>
///   <item><description><c>ANNUAL_ACTIVITY</c> (academic, norm == null but a dated profile DOES
///     cover the day) ⇒ the engine's own academic day, <c>DayNorm.ForWeekday(37, partTimeFraction)</c>
///     (<see cref="AcademicDayHours"/>; 7.4 × fraction at 2 decimals, half to even — vacation stays
///     bookable for academics; ADR-032 D3);</description></item>
///   <item><description>no dated profile covering the day (norm == null AND profile == null) ⇒
///     <c>null</c> propagates — the caller's existing anchor-422 family handles it
///     (ADR-032 D3; do NOT relax).</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>How the two null cases are told apart without duplicating norm logic.</b>
/// <see cref="DailyNormCalculator"/> deliberately collapses BOTH "ANNUAL_ACTIVITY" and
/// "no dated profile" to a <c>null</c> norm. ADR-032 D3 needs them split (fallback vs propagate).
/// So this calculator independently resolves the dated profile for the day (the SAME
/// <see cref="IEmploymentProfileResolver"/> the Skema/norm path uses) and uses the profile's
/// presence as the discriminator: a non-null profile with a null norm is the academic case; a
/// null profile is the no-profile case. The norm VALUE itself still comes from
/// <see cref="DailyNormCalculator"/> — no second weekday/config/OK resolution lives here.
/// </para>
///
/// <para>
/// <b>Every full-day figure is at 2 decimals, half to even</b> (S150 R-5a-7): the weekday norm is
/// <c>DayNorm.ForWeekday</c> and the academic day <see cref="AcademicDayHours"/>, the figures the Rule
/// Engine plans the same day with, so the Skema day bound, the full-day guard and the quota divisor read
/// the one figure pay reads (REF:132 item 7).
/// </para>
///
/// <para>
/// <b>What is recorded, and the 4-decimal rounding (ADR-032 D1, S150 P-4).</b> A booking's recorded
/// days are the derivation's (<see cref="QuotaUseDeriver.DeriveDay"/>: allocated ÷ planned on the day as
/// it stands). <see cref="ToFeriedage"/> is the one 4-decimal rounding both use,
/// <c>Math.Round(x / fullDayHours, 4, MidpointRounding.AwayFromZero)</c>, matching the Postgres
/// <c>ROUND(.., 4)</c> backfill convention. <see cref="ComputeAsync(string, IReadOnlyList{ValueTuple{DateOnly, decimal}}, string, CancellationToken, IReadOnlySet{int})"/>'s
/// <c>hours ÷ fullDayHours</c> is the Skema save's ADVISORY figure (the pre-lock quota check), which
/// equals the recorded one whenever the booking fits its day.
/// </para>
///
/// <para>
/// <b>Per-request cache.</b> Both the resolved norm and the resolved profile are cached per date
/// within a single <see cref="ComputeAsync"/> call (an absence batch typically references few
/// distinct dates, and a date often carries several rows). No shared mutable state ⇒ singleton-safe.
/// </para>
/// </summary>
public sealed class ConsumptionCalculator
{
    private readonly DailyNormCalculator _dailyNormCalculator;
    private readonly IEmploymentProfileResolver _profileResolver;

    /// <summary>
    /// The ANNUAL_ACTIVITY (academic) day's base — the standard work day (7.4h), five of which make the
    /// 37-hour week the Rule Engine credits an academic day from. Per ADR-032 this is NO LONGER the
    /// consumption divisor for the WEEKLY_HOURS case (that is the real per-day norm); it survives ONLY
    /// as the academic day's base (<see cref="AcademicDayHours"/>). Single source:
    /// <see cref="EntitlementMapping.StandardDayHours"/>.
    /// </summary>
    private const decimal StandardDayHours = EntitlementMapping.StandardDayHours;

    /// <summary>
    /// The ANNUAL_ACTIVITY (academic) day at <paramref name="partTimeFraction"/>: the Rule Engine's own
    /// figure, <c>DayNorm.ForWeekday(7.4 × 5, fraction)</c> (2 decimals, half to even; the engine's
    /// 0-hour absence day, <c>AbsenceRule.DefaultHoursForZeroHourAbsence</c>). The one place the Backend
    /// forms it, so the day bound, the full-day guard and the quota divisor plan an academic day as pay
    /// does (S150 R-5a-7; REF:132 item 7): at fraction 0.325 it is 2.40, never 7.4 × 0.325 = 2.405.
    /// </summary>
    private static decimal AcademicDayHours(decimal partTimeFraction) =>
        DayNorm.ForWeekday(StandardDayHours * DayNorm.WorkingDaysPerWeek, partTimeFraction);

    public ConsumptionCalculator(
        DailyNormCalculator dailyNormCalculator,
        IEmploymentProfileResolver profileResolver)
    {
        _dailyNormCalculator = dailyNormCalculator;
        _profileResolver = profileResolver;
    }

    /// <summary>
    /// One absence row's consumption result. <see cref="FullDayHours"/> is the resolved per-day
    /// norm under ADR-032 D3 (0 on weekends, the academic day for ANNUAL_ACTIVITY, null when no dated
    /// profile covers the day). <see cref="Feriedage"/> is the advisory day-equivalent, hours ÷ that
    /// figure, or null when <see cref="FullDayHours"/> is null (no-profile) — the caller's anchor-422
    /// handles it. A Skema save records the derivation's figure instead (<see cref="QuotaUseDeriver"/>).
    /// </summary>
    public readonly record struct Consumption(DateOnly Date, decimal? FullDayHours, decimal? Feriedage);

    /// <summary>
    /// Resolves <c>fullDayHours</c> for a single day per ADR-032 D3 (weekend 0 / ANNUAL_ACTIVITY
    /// the academic day / no-profile null), reusing <see cref="DailyNormCalculator"/> for the weekday
    /// norm. <paramref name="fallbackOrgId"/> mirrors the norm calculator's fallback org.
    /// </summary>
    public async Task<decimal?> FullDayHoursAsync(
        string employeeId,
        DateOnly date,
        string fallbackOrgId,
        CancellationToken ct = default)
    {
        // Per-weekday norm from the SHARED resolver (no duplicate norm logic here).
        var norms = await _dailyNormCalculator.ComputeRangeAsync(employeeId, date, date, fallbackOrgId, ct);
        var norm = norms[0].Hours;

        // norm has a concrete value (weekend 0 or a real weekday norm) ⇒ that IS fullDayHours.
        if (norm is not null)
            return norm;

        // norm == null: either ANNUAL_ACTIVITY (academic) OR no dated profile. Discriminate by
        // the dated profile's presence (ADR-032 D3) WITHOUT re-resolving the norm/config.
        var profile = await _profileResolver.GetByEmployeeIdAtAsync(employeeId, date, ct);
        if (profile is null)
            return null; // no profile covering the day — propagate (anchor-422 family).

        // ANNUAL_ACTIVITY: the engine's academic day at the dated part-time fraction (R-5a-7).
        return AcademicDayHours(profile.PartTimeFraction);
    }

    /// <summary>
    /// S66 / TASK-6604 (ADR-032 D4) — the IN-HAND sibling of <see cref="FullDayHoursAsync"/>:
    /// resolves <c>fullDayHours</c> for a single day from a CALLER-SUPPLIED
    /// <paramref name="profile"/> (its part-time-fraction / position / agreement / org) instead of
    /// the dated resolver. The profile-change revaluation needs the norm under the NEW (uncommitted)
    /// profile values, which the resolver cannot observe mid-tx (separate connection — ADR-032 D4),
    /// so the PUT passes the in-hand profile here.
    ///
    /// <para>
    /// Same ADR-032 D3 semantics as the resolver path, WITHOUT a second copy of the norm formula:
    /// the weekday norm is delegated to <see cref="DailyNormCalculator.ComputeNormForProfileAsync"/>
    /// (weekend ⇒ 0, ANNUAL_ACTIVITY ⇒ null, else <c>WeeklyNorm × fraction / 5</c>). A null norm here
    /// means ANNUAL_ACTIVITY (the caller already HOLDS the covering profile, so the "no dated profile"
    /// branch of the resolver path is N/A) ⇒ the academic day, <see cref="AcademicDayHours"/>.
    /// </para>
    /// </summary>
    public async Task<decimal?> FullDayHoursForProfileAsync(
        EmploymentProfile profile,
        DateOnly date,
        string fallbackOrgId,
        CancellationToken ct = default)
    {
        var norm = await _dailyNormCalculator.ComputeNormForProfileAsync(profile, date, fallbackOrgId, ct);

        // Concrete value (weekend 0 or a real weekday norm) ⇒ that IS fullDayHours.
        if (norm is not null)
            return norm;

        // norm == null: ANNUAL_ACTIVITY (academic) — the caller HOLDS the profile, so this is never
        // the no-profile case here. The engine's academic day at the dated fraction (R-5a-7).
        return AcademicDayHours(profile.PartTimeFraction);
    }

    /// <summary>
    /// S150 R14, R19 — <see cref="FullDayHoursForProfileAsync(EmploymentProfile, DateOnly, string, CancellationToken)"/>
    /// with the configuration read on the caller's <paramref name="conn"/>/<paramref name="tx"/>, through
    /// <see cref="DailyNormCalculator"/>'s transactional entry (no pooled read, no request cache). For a
    /// transaction that re-derives quota use, or the Skema save after its employee lock.
    /// </summary>
    public async Task<decimal?> FullDayHoursForProfileAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        EmploymentProfile profile,
        DateOnly date,
        string fallbackOrgId,
        CancellationToken ct = default)
    {
        var norm = await _dailyNormCalculator.ComputeNormForProfileAsync(conn, tx, profile, date, fallbackOrgId, ct);
        return norm ?? AcademicDayHours(profile.PartTimeFraction); // null norm: ANNUAL_ACTIVITY, as above.
    }

    /// <summary>
    /// S150 R19 — <see cref="FullDayHoursAsync(string, DateOnly, string, CancellationToken)"/> on the caller's
    /// transaction: the same ADR-032 D3 answers (weekend 0, ANNUAL_ACTIVITY the academic day, no dated profile
    /// null). The dated profile is read through the resolver, which sees the committed state after the caller's
    /// lock (obligation 6), and handed to the transactional entry, which makes no pooled read.
    /// </summary>
    public async Task<decimal?> FullDayHoursAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        DateOnly date,
        string fallbackOrgId,
        CancellationToken ct = default)
    {
        if (!DayNorm.IsWeekday(date))
            return 0m; // the weekend answer of the pooled path, which reads no profile for it either.

        var profile = await _profileResolver.GetByEmployeeIdAtAsync(employeeId, date, ct);
        return profile is null
            ? null // no profile covering the day — propagate (anchor-422 family).
            : await FullDayHoursForProfileAsync(conn, tx, profile, date, fallbackOrgId, ct);
    }

    /// <summary>
    /// S150 P-4 — one day's quota use under <paramref name="profile"/>, the configuration read on the caller's
    /// transaction: <see cref="QuotaUseDeriver.DeriveDay"/> over this day's full-day hours
    /// (<see cref="FullDayHoursForProfileAsync(NpgsqlConnection, NpgsqlTransaction, EmploymentProfile, DateOnly, string, CancellationToken)"/>).
    /// Index for index with <paramref name="rows"/>; null for a row that draws on no quota.
    /// </summary>
    public async Task<IReadOnlyList<decimal?>> DeriveUseAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        EmploymentProfile profile,
        DateOnly date,
        string fallbackOrgId,
        decimal worked,
        IReadOnlyList<QuotaUseRow> rows,
        CancellationToken ct = default) =>
        QuotaUseDeriver.DeriveDay(
            await FullDayHoursForProfileAsync(conn, tx, profile, date, fallbackOrgId, ct), worked, rows);

    /// <summary>
    /// Computes the per-row consumed feriedage for a batch of (date, hours) absence rows.
    /// Resolves <c>fullDayHours</c> per distinct date (cached) and applies the ADR-032 D1
    /// rounding. A row on a no-profile day yields a null <see cref="Consumption.Feriedage"/>.
    ///
    /// <para>
    /// The returned list is index-aligned with <paramref name="rows"/> (one result per input row,
    /// same order) so the caller can pair each result with the absence it computed it from.
    /// </para>
    ///
    /// <para>
    /// <b>What the figures are for.</b> <see cref="Consumption.FullDayHours"/> is the day's basis, which
    /// the Skema save's guards read (the all-types cap, the full-day guard, the day bound) both before
    /// and inside its lock. <see cref="Consumption.Feriedage"/> is <c>hours ÷ basis</c>, the advisory
    /// figure of the pre-lock quota check only; the save records the derivation's figure
    /// (<see cref="QuotaUseDeriver.DeriveDay"/>), which equals it whenever the booking fits its day.
    /// </para>
    ///
    /// <para>
    /// <b>The full-day-only rows</b> (<paramref name="fullDayOnlyRowIndices"/>; S73 / TASK-7301 Step-7a B1)
    /// divide by <see cref="RoundBasisTwoDp"/>(basis), the figure the full-day guard requires the booked
    /// hours to equal, so an exact full day reads 1.0. Every basis is now at 2 decimals half to even
    /// (<c>DayNorm</c>, <see cref="AcademicDayHours"/>; S150 R-5a-7), so that divisor equals the basis and
    /// the indices change no figure; the parameter stays for its callers.
    /// </para>
    /// </summary>
    public Task<IReadOnlyList<Consumption>> ComputeAsync(
        string employeeId,
        IReadOnlyList<(DateOnly Date, decimal Hours)> rows,
        string fallbackOrgId,
        CancellationToken ct = default,
        IReadOnlySet<int>? fullDayOnlyRowIndices = null) =>
        ComputeCoreAsync(rows, date => FullDayHoursAsync(employeeId, date, fallbackOrgId, ct), fullDayOnlyRowIndices);

    /// <summary>
    /// S150 R19 — <see cref="ComputeAsync(string, IReadOnlyList{ValueTuple{DateOnly, decimal}}, string, CancellationToken, IReadOnlySet{int})"/>
    /// with each day's full-day hours read on the caller's transaction
    /// (<see cref="FullDayHoursAsync(NpgsqlConnection, NpgsqlTransaction, string, DateOnly, string, CancellationToken)"/>):
    /// the Skema save's in-lock reading of its posted rows' basis.
    /// </summary>
    public Task<IReadOnlyList<Consumption>> ComputeAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        IReadOnlyList<(DateOnly Date, decimal Hours)> rows,
        string fallbackOrgId,
        CancellationToken ct = default,
        IReadOnlySet<int>? fullDayOnlyRowIndices = null) =>
        ComputeCoreAsync(rows, date => FullDayHoursAsync(conn, tx, employeeId, date, fallbackOrgId, ct), fullDayOnlyRowIndices);

    // The loop behind both ComputeAsync overloads: one full-day read per distinct date.
    private static async Task<IReadOnlyList<Consumption>> ComputeCoreAsync(
        IReadOnlyList<(DateOnly Date, decimal Hours)> rows,
        Func<DateOnly, Task<decimal?>> fullDayHoursOn,
        IReadOnlySet<int>? fullDayOnlyRowIndices)
    {
        var fullDayCache = new Dictionary<DateOnly, decimal?>();
        var result = new List<Consumption>(rows.Count);

        for (var i = 0; i < rows.Count; i++)
        {
            var (date, hours) = rows[i];
            if (!fullDayCache.TryGetValue(date, out var fullDay))
            {
                fullDay = await fullDayHoursOn(date);
                fullDayCache[date] = fullDay;
            }

            // FULL-DAY-ONLY rows divide by the rounded basis the full-day guard requires (B1); with
            // every basis at 2 decimals that is the basis itself, the divisor of every other row.
            var divisor = fullDayOnlyRowIndices is not null && fullDayOnlyRowIndices.Contains(i)
                ? RoundBasisTwoDp(fullDay)
                : fullDay;

            result.Add(new Consumption(date, fullDay, ToFeriedage(hours, divisor)));
        }

        return result;
    }

    /// <summary>
    /// The 2-decimal projection of the per-day basis, half to even (<c>DayNorm</c>'s convention, so the
    /// Rule Engine and every Backend reader round a day alike; S150 R-5a-7, REF:132 item 7). The ONE
    /// rounding site behind the Skema full-day guard's <c>requiredHours</c> and day bound
    /// (<c>RoundBasis</c>), the month GET's served <c>consumptionBasis</c>, the full-day consumption
    /// divisor and the quota derivation's planned hours (<see cref="QuotaUseDeriver.DeriveDay"/>). Every
    /// basis the calculator forms is already at 2 decimals half to even (<c>DayNorm.ForWeekday</c>,
    /// <see cref="AcademicDayHours"/>), so it returns that figure unchanged; it stays the single site a
    /// caller rounds through. Null / non-positive passes through (the caller's anchor / weekend guards
    /// own those).
    /// </summary>
    public static decimal? RoundBasisTwoDp(decimal? fullDayHours)
        => fullDayHours is { } fdh && fdh > 0m
            ? Math.Round(fdh, 2, MidpointRounding.ToEven)
            : fullDayHours;

    /// <summary>
    /// ADR-032 D1 consumption conversion: <c>Math.Round(hours / fullDayHours, 4,
    /// MidpointRounding.AwayFromZero)</c>. Null/zero <paramref name="fullDayHours"/> ⇒ null
    /// (no meaningful divisor: no-profile null propagates; a 0-norm weekend never carries an
    /// entitlement-consuming row past the D3 guard, so it is never divided here).
    /// </summary>
    public static decimal? ToFeriedage(decimal hours, decimal? fullDayHours)
    {
        if (fullDayHours is not { } fdh || fdh <= 0m)
            return null;
        return Math.Round(hours / fdh, 4, MidpointRounding.AwayFromZero);
    }
}
