using Npgsql;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Backend.Api.Services;

/// <summary>
/// S66 / TASK-6603 — the vacation-consumption ("feriedage") calculator (ADR-032 D1/D3), and the Backend's one
/// reading of a day's planned hours and its customary day. Converts an absence's <c>Hours</c> into entitlement
/// day-equivalents (<c>feriedage</c>) against the day's planned hours (<c>fullDayHours</c>), replacing the legacy
/// flat <c>Hours ÷ 7.4</c> divisor. A half-time employee's full work day (3.7h) consumes a full feriedag (1.0),
/// not 0.5.
///
/// <para>
/// <b>The planned hours (ADR-043 D2, "one served planned-hours figure"; S1-5).</b> A day's full-day hours are
/// <see cref="PlannedHours.ForDay"/> under the day's configuration (<see cref="DailyNormCalculator"/>'s, the full chain
/// with the local profile's credit basis and office hours) and the dated part-time fraction: exactly the call the
/// Rule Engine credits the day with (<c>AbsenceRule.DayInputsFor</c>), so the Skema day bound, the all-types cap, the
/// full-day guard, the served <c>consumptionBasis</c> and the quota divisor read the figure pay reads. One call for
/// every norm model, academic (<c>ANNUAL_ACTIVITY</c>) staff included: the engine plans every day from the
/// configuration's weekly hours, so the two cannot diverge (S150 W2d-2, R-5a-19).
/// <list type="bullet">
///   <item><description>a weekend day or a søgnehelligdag ⇒ <c>fullDayHours = 0</c>, read without a profile;</description></item>
///   <item><description>no dated profile covering a working day ⇒ <c>null</c> propagates — the caller's existing
///     anchor-422 family handles it (ADR-032 D3; do NOT relax);</description></item>
///   <item><description>otherwise the planned hours: § 7 nr. 2 (<c>DayNorm.ForWeekday</c>, the day's norm share)
///     unless the institution credits by its office hours, where a weekday with a window is the window × the
///     fraction (ADR-043 provisional item 14).</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>The customary day</b> (<see cref="DayBasis"/>, <see cref="CustomOfTheDay"/>): a paid day off given to everyone is
/// the day's first claimant (RQ-f), so the day bound and the quota derivation take its hours before any absence
/// (<see cref="DeriveUseAsync"/> resolves it itself). A calculator built without the custom service reads no customs:
/// every day then has none (a test's direct construction).
/// </para>
///
/// <para>
/// <b>Every full-day figure is at 2 decimals, half to even</b> (S150 R-5a-7): <c>PlannedHours.ForDay</c> rounds both
/// of its branches so, and <see cref="RoundBasisTwoDp"/> keeps such a figure unchanged.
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
/// <b>Per-call cache.</b> The resolved basis is cached per date within a single <see cref="ComputeAsync"/> call (an
/// absence batch typically references few distinct dates, and a date often carries several rows), and the customs
/// per organisation within one <see cref="CustomOfTheDay.Reader"/>. No shared mutable state ⇒ singleton-safe.
/// </para>
/// </summary>
public sealed class ConsumptionCalculator
{
    private readonly DailyNormCalculator _dailyNormCalculator;
    private readonly IEmploymentProfileResolver _profileResolver;
    private readonly CustomOfTheDay? _customs;

    public ConsumptionCalculator(
        DailyNormCalculator dailyNormCalculator,
        IEmploymentProfileResolver profileResolver,
        CustomOfTheDay? customs = null)
    {
        _dailyNormCalculator = dailyNormCalculator;
        _profileResolver = profileResolver;
        _customs = customs;
    }

    /// <summary>
    /// One absence row's consumption result. <see cref="FullDayHours"/> is the day's planned hours (0 on a weekend
    /// day or a søgnehelligdag, null when no dated profile covers a working day). <see cref="Feriedage"/> is the
    /// advisory day-equivalent, hours ÷ that figure, or null when <see cref="FullDayHours"/> is null (no-profile) —
    /// the caller's anchor-422 handles it. A Skema save records the derivation's figure instead
    /// (<see cref="QuotaUseDeriver"/>). <see cref="Custom"/> is the day's customary day, read with the basis.
    /// </summary>
    public readonly record struct Consumption(
        DateOnly Date, decimal? FullDayHours, decimal? Feriedage, DayCustom Custom = default);

    /// <summary>
    /// One day's planned hours (<see cref="Planned"/>; 0 on a weekend day or a søgnehelligdag, null when no dated
    /// profile covers a working day) and its customary day (<see cref="Custom"/>), both under the day's dated record
    /// and configuration.
    /// </summary>
    public readonly record struct DayBasis(decimal? Planned, DayCustom Custom);

    /// <summary>A reader of customs on pooled connections, or one that reads none when the calculator was built
    /// without the custom service.</summary>
    public CustomOfTheDay.Reader CustomReader() => _customs?.OnPool() ?? CustomOfTheDay.Reader.None;

    /// <summary>A reader of customs on the caller's <paramref name="conn"/>/<paramref name="tx"/>; made after the
    /// caller's lock, so it never holds a custom read before the wait (Block C, R14).</summary>
    public CustomOfTheDay.Reader CustomReader(NpgsqlConnection conn, NpgsqlTransaction tx) =>
        _customs?.On(conn, tx) ?? CustomOfTheDay.Reader.None;

    /// <summary>
    /// The day's planned hours under <paramref name="config"/> and <paramref name="partTimeFraction"/>:
    /// <see cref="PlannedHours.ForDay"/>, read as the engine reads it (<c>AbsenceRule.DayInputsFor</c>), the
    /// configuration's weekly hours for every norm model. Pure.
    /// </summary>
    /// <exception cref="ArgumentException">What <see cref="PlannedHours.ForDay"/> refuses on a working day: an
    /// unknown credit basis, or under office hours a malformed window (the profile save and the database CHECK refuse
    /// both, so it propagates).</exception>
    public static decimal PlannedHoursOn(DateOnly day, AgreementRuleConfig config, decimal partTimeFraction) =>
        PlannedHours.ForDay(day, config.WeeklyNormHours, partTimeFraction, CreditBasisOf(config), config.OfficeHours);

    /// <summary>The configuration's paid-absence credit basis, an empty string read as not set, as the engine reads it
    /// (<c>AbsenceRule.DayInputsFor</c>).</summary>
    internal static string? CreditBasisOf(AgreementRuleConfig config) =>
        config.PaidAbsenceCreditBasis is "" ? null : config.PaidAbsenceCreditBasis;

    /// <summary>
    /// The day's planned hours (the class summary's rule) for the employee's dated record of the day, read on pooled
    /// connections. <paramref name="fallbackOrgId"/> is the organisation a record without one keys on.
    /// </summary>
    public async Task<decimal?> FullDayHoursAsync(
        string employeeId,
        DateOnly date,
        string fallbackOrgId,
        CancellationToken ct = default) =>
        (await DayBasisAsync(employeeId, date, fallbackOrgId, CustomOfTheDay.Reader.None, ct)).Planned;

    /// <summary>
    /// S66 / TASK-6604 (ADR-032 D4) — the IN-HAND sibling of <see cref="FullDayHoursAsync(string, DateOnly, string, CancellationToken)"/>:
    /// the planned hours from a CALLER-SUPPLIED <paramref name="profile"/> (its part-time fraction, position,
    /// agreement and organisation) instead of the dated resolver, for a writer whose own change the resolver cannot
    /// yet see (ADR-032 D4). Never null: the caller holds the record.
    /// </summary>
    public async Task<decimal?> FullDayHoursForProfileAsync(
        EmploymentProfile profile,
        DateOnly date,
        string fallbackOrgId,
        CancellationToken ct = default)
    {
        if (!DanishCalendar.IsWorkingDay(date))
            return 0m;

        var config = await _dailyNormCalculator.ResolveConfigForProfileAsync(profile, date, fallbackOrgId, ct);
        return PlannedHoursOn(date, config, profile.PartTimeFraction);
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
        CancellationToken ct = default) =>
        (await DayBasisForProfileAsync(conn, tx, profile, date, fallbackOrgId, CustomOfTheDay.Reader.None, ct)).Planned;

    /// <summary>
    /// S150 R19 — <see cref="FullDayHoursAsync(string, DateOnly, string, CancellationToken)"/> on the caller's
    /// transaction: the same answers (0 on a weekend day or a søgnehelligdag, null when no dated profile covers a
    /// working day). The dated profile is read through the resolver, which sees the committed state after the
    /// caller's lock (obligation 6), and handed to the transactional entry, which makes no pooled read.
    /// </summary>
    public async Task<decimal?> FullDayHoursAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        DateOnly date,
        string fallbackOrgId,
        CancellationToken ct = default) =>
        (await DayBasisAsync(conn, tx, employeeId, date, fallbackOrgId, CustomOfTheDay.Reader.None, ct)).Planned;

    /// <summary>
    /// The day's <see cref="DayBasis"/> for the employee's dated record of the day, on pooled connections: no read on a
    /// weekend day or a søgnehelligdag; the dated profile, the configuration through the request's stretches and the
    /// custom through <paramref name="customs"/> otherwise. A record gap
    /// (<see cref="StatsTid.SharedKernel.Exceptions.EmployeeProfileNotFoundException"/>) propagates, as the resolver
    /// throws it.
    /// </summary>
    public async Task<DayBasis> DayBasisAsync(
        string employeeId,
        DateOnly date,
        string fallbackOrgId,
        CustomOfTheDay.Reader customs,
        CancellationToken ct = default)
    {
        if (!DanishCalendar.IsWorkingDay(date))
            return new DayBasis(0m, default);

        var profile = await _profileResolver.GetByEmployeeIdAtAsync(employeeId, date, ct);
        if (profile is null)
            return new DayBasis(null, default); // no profile covering the day — propagate (anchor-422 family).

        var config = await _dailyNormCalculator.ResolveConfigForProfileAsync(profile, date, fallbackOrgId, ct);
        return await BasisAsync(profile, date, fallbackOrgId, config, customs, ct);
    }

    /// <summary>
    /// S150 R19 — <see cref="DayBasisAsync(string, DateOnly, string, CustomOfTheDay.Reader, CancellationToken)"/> on the
    /// caller's transaction: the dated profile through the resolver (committed state after the caller's lock), the
    /// configuration through the transactional entry, the custom through <paramref name="customs"/>, a reader made on
    /// the same transaction after the lock.
    /// </summary>
    public async Task<DayBasis> DayBasisAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        DateOnly date,
        string fallbackOrgId,
        CustomOfTheDay.Reader customs,
        CancellationToken ct = default)
    {
        if (!DanishCalendar.IsWorkingDay(date))
            return new DayBasis(0m, default); // the pooled path's answer, which reads no profile for it either.

        var profile = await _profileResolver.GetByEmployeeIdAtAsync(employeeId, date, ct);
        return profile is null
            ? new DayBasis(null, default) // no profile covering the day — propagate (anchor-422 family).
            : await DayBasisForProfileAsync(conn, tx, profile, date, fallbackOrgId, customs, ct);
    }

    /// <summary>
    /// The day's <see cref="DayBasis"/> under <paramref name="profile"/> (the record as the caller holds it), the
    /// configuration read on <paramref name="conn"/>/<paramref name="tx"/> through the transactional entry and the
    /// custom through <paramref name="customs"/>. Never a null planned figure: the caller holds the record.
    /// </summary>
    public async Task<DayBasis> DayBasisForProfileAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        EmploymentProfile profile,
        DateOnly date,
        string fallbackOrgId,
        CustomOfTheDay.Reader customs,
        CancellationToken ct = default)
    {
        if (!DanishCalendar.IsWorkingDay(date))
            return new DayBasis(0m, default);

        var config = await _dailyNormCalculator.ResolveConfigForProfileAsync(conn, tx, profile, date, fallbackOrgId, ct);
        return await BasisAsync(profile, date, fallbackOrgId, config, customs, ct);
    }

    // The planned hours and the custom of a working day under its configuration. The custom is keyed on the record's
    // organisation and agreement, the organisation the configuration is keyed on (payroll's keys, R-D30).
    private static async Task<DayBasis> BasisAsync(
        EmploymentProfile profile, DateOnly date, string fallbackOrgId, AgreementRuleConfig config,
        CustomOfTheDay.Reader customs, CancellationToken ct) =>
        new(PlannedHoursOn(date, config, profile.PartTimeFraction),
            await customs.OnDayAsync(
                profile.OrgId ?? fallbackOrgId, profile.AgreementCode, date, config, profile.PartTimeFraction, ct));

    /// <summary>
    /// S150 P-4 — one day's quota use under <paramref name="profile"/>, the configuration and the day's customs read
    /// on the caller's transaction: <see cref="QuotaUseDeriver.DeriveDay"/> over this day's planned hours and its
    /// custom's claim, so a paid day off given to everyone is allocated first (RQ-f; AC-2.13). Index for index with
    /// <paramref name="rows"/>; null for a row that draws on no quota.
    /// </summary>
    public async Task<IReadOnlyList<decimal?>> DeriveUseAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        EmploymentProfile profile,
        DateOnly date,
        string fallbackOrgId,
        decimal worked,
        IReadOnlyList<QuotaUseRow> rows,
        CancellationToken ct = default)
    {
        // shortcut(pending): a re-deriving writer calls this once per day, and each call reads the organisation's
        // customs again on (conn, tx) (one read per working day re-derived, beside F12's three layer reads); upgrade
        // with F12's upgrade, by a transaction-scoped read set handed in by the caller
        var basis = await DayBasisForProfileAsync(conn, tx, profile, date, fallbackOrgId, CustomReader(conn, tx), ct);
        return QuotaUseDeriver.DeriveDay(basis.Planned, worked, rows, basis.Custom.Credit);
    }

    /// <summary>
    /// Computes the per-row consumed feriedage for a batch of (date, hours) absence rows.
    /// Resolves each distinct date's basis once (cached) and applies the ADR-032 D1
    /// rounding. A row on a no-profile day yields a null <see cref="Consumption.Feriedage"/>.
    ///
    /// <para>
    /// The returned list is index-aligned with <paramref name="rows"/> (one result per input row,
    /// same order) so the caller can pair each result with the absence it computed it from.
    /// </para>
    ///
    /// <para>
    /// <b>What the figures are for.</b> <see cref="Consumption.FullDayHours"/> is the day's planned hours and
    /// <see cref="Consumption.Custom"/> its customary day, which the Skema save's guards read (the all-types cap, the
    /// full-day guard, the day bound) both before and inside its lock. <see cref="Consumption.Feriedage"/> is
    /// <c>hours ÷ basis</c>, the advisory figure of the pre-lock quota check only; the save records the derivation's
    /// figure (<see cref="QuotaUseDeriver.DeriveDay"/>), which equals it whenever the booking fits its day.
    /// </para>
    ///
    /// <para>
    /// <b>The full-day-only rows</b> (<paramref name="fullDayOnlyRowIndices"/>; S73 / TASK-7301 Step-7a B1)
    /// divide by <see cref="RoundBasisTwoDp"/>(basis), the figure the full-day guard requires the booked
    /// hours to equal, so an exact full day reads 1.0. Every basis is at 2 decimals half to even
    /// (<c>PlannedHours</c>; S150 R-5a-7), so that divisor equals the basis and the indices change no figure;
    /// the parameter stays for its callers.
    /// </para>
    /// </summary>
    public Task<IReadOnlyList<Consumption>> ComputeAsync(
        string employeeId,
        IReadOnlyList<(DateOnly Date, decimal Hours)> rows,
        string fallbackOrgId,
        CancellationToken ct = default,
        IReadOnlySet<int>? fullDayOnlyRowIndices = null)
    {
        var customs = CustomReader();
        return ComputeCoreAsync(
            rows, date => DayBasisAsync(employeeId, date, fallbackOrgId, customs, ct), fullDayOnlyRowIndices);
    }

    /// <summary>
    /// S150 R19 — <see cref="ComputeAsync(string, IReadOnlyList{ValueTuple{DateOnly, decimal}}, string, CancellationToken, IReadOnlySet{int})"/>
    /// with each day's basis read on the caller's transaction
    /// (<see cref="DayBasisAsync(NpgsqlConnection, NpgsqlTransaction, string, DateOnly, string, CustomOfTheDay.Reader, CancellationToken)"/>):
    /// the Skema save's in-lock reading of its posted rows' basis and customs.
    /// </summary>
    public Task<IReadOnlyList<Consumption>> ComputeAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        IReadOnlyList<(DateOnly Date, decimal Hours)> rows,
        string fallbackOrgId,
        CancellationToken ct = default,
        IReadOnlySet<int>? fullDayOnlyRowIndices = null)
    {
        var customs = CustomReader(conn, tx);
        return ComputeCoreAsync(
            rows, date => DayBasisAsync(conn, tx, employeeId, date, fallbackOrgId, customs, ct), fullDayOnlyRowIndices);
    }

    // The loop behind both ComputeAsync overloads: one basis read per distinct date.
    private static async Task<IReadOnlyList<Consumption>> ComputeCoreAsync(
        IReadOnlyList<(DateOnly Date, decimal Hours)> rows,
        Func<DateOnly, Task<DayBasis>> basisOn,
        IReadOnlySet<int>? fullDayOnlyRowIndices)
    {
        var basisCache = new Dictionary<DateOnly, DayBasis>();
        var result = new List<Consumption>(rows.Count);

        for (var i = 0; i < rows.Count; i++)
        {
            var (date, hours) = rows[i];
            if (!basisCache.TryGetValue(date, out var basis))
            {
                basis = await basisOn(date);
                basisCache[date] = basis;
            }

            // FULL-DAY-ONLY rows divide by the rounded basis the full-day guard requires (B1); with
            // every basis at 2 decimals that is the basis itself, the divisor of every other row.
            var divisor = fullDayOnlyRowIndices is not null && fullDayOnlyRowIndices.Contains(i)
                ? RoundBasisTwoDp(basis.Planned)
                : basis.Planned;

            result.Add(new Consumption(date, basis.Planned, ToFeriedage(hours, divisor), basis.Custom));
        }

        return result;
    }

    /// <summary>
    /// The 2-decimal projection of the per-day basis, half to even (<c>DayNorm</c>'s and <c>PlannedHours</c>'
    /// convention, so the Rule Engine and every Backend reader round a day alike; S150 R-5a-7, REF:132 item 7). The ONE
    /// rounding site behind the Skema full-day guard's <c>requiredHours</c> and day bound
    /// (<c>RoundBasis</c>), the month GET's served <c>consumptionBasis</c>, the full-day consumption
    /// divisor and the quota derivation's planned hours (<see cref="QuotaUseDeriver.DeriveDay"/>). Every
    /// basis the calculator forms is already at 2 decimals half to even (<see cref="PlannedHours.ForDay"/>), so it
    /// returns that figure unchanged; it stays the single site a caller rounds through. Null / non-positive passes
    /// through (the caller's anchor / weekend guards own those).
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
