using System.Data.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Exceptions;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Backend.Api.Services;

/// <summary>
/// S65 / TASK-6502 — the per-day "Arbejdstid"-norm resolver, consumed by the Skema month read, the Balance
/// year overview and the two screens' month figure, and the configuration seam of the planned hours
/// (<see cref="ConsumptionCalculator"/>).
///
/// <para>
/// <b>What it computes (PURE READ — no rule-engine HTTP call, no rule logic, P2).</b> For each
/// calendar day in the requested range it resolves the employee's REAL per-day norm via:
/// <list type="bullet">
///   <item><description>the dated employment profile for THAT day
///     (<see cref="IEmploymentProfileResolver.GetByEmployeeIdAtAsync"/>) — so a mid-month
///     <c>part_time_fraction</c> change is reflected day-by-day; and</description></item>
///   <item><description>the merged agreement config in force on THAT day
///     (<see cref="IAgreementConfigLookup.ResolveAsync"/> → <c>WeeklyNormHours</c>; central → position
///     override → the profile of the organisation the dated record names, ADR-043 D12), with the OK version
///     resolved PER DAY via <see cref="OkVersionResolver.ResolveVersion(DateOnly)"/> (NOT
///     <c>year &gt;= 2026</c> — the OK24→OK26 switch is 2026-04-01).</description></item>
/// </list>
/// Daily norm = <see cref="MonthNorm.ForDay"/>, the function the Rule Engine's monthly core settles flex with
/// (<c>MonthlyTimelineCore</c>; ADR-043 D1, QUAL-226): <c>WeeklyNorm × fraction / 5</c>, rounded to 2 decimals
/// half to even, on a working day, and 0 on a weekend day or a søgnehelligdag (<see cref="DanishCalendar.IsWorkingDay"/>),
/// so the Skema screen and the payslip agree to the cent on every day of employment that a dated record covers. Every
/// norm model reads it, academic (<c>ANNUAL_ACTIVITY</c>) staff included, as the engine does (S150 W2d-2; RQ-d;
/// ADR-043 provisional item 4). A working day no dated profile covers ⇒ <c>null</c> (graceful, ADR-023 D3 — blank
/// rather than a fabricated norm; e.g. days before <c>employment_start_date</c>).
/// </para>
///
/// <para>
/// <b>Outside the employment window the two can differ, by design</b> (S150 R-5a-142; QUAL-226's residual). Payroll
/// counts employed days only. Before a mid-month hire, a day no record covers is a stand-in in the screens' month
/// figure (<see cref="ComputeMonthNormAsync"/>). After an exit, a dated record can still cover a day, and this class
/// gives that day its norm and planned hours while payroll skips it as not employed. Hiding the norm there would let a
/// per-day figure reveal the exit day, an employment date, which no employee-facing response may carry (ADR-040 D7;
/// W2d-14), so the screens' figure for a month of hire or exit can exceed payroll's.
/// </para>
///
/// <para>
/// <b>One configuration per stretch of unchanged days (B6, N-3).</b> A configuration is resolved
/// once for a stretch of days on which its key — the organisation, agreement, OK version and position
/// the day's dated record gives — is the same and no layer of that key gets a new version: no
/// published agreement-config version, position-override version or local-profile activation starts
/// inside the stretch (the three date reads, <see cref="AgreementConfigRepository.GetPublishedAppliesFromDatesAsync"/>,
/// <see cref="PositionOverrideRepository.GetVersionAppliesFromDatesAsync"/>,
/// <see cref="LocalAgreementProfileRepository.GetActivationsInPeriodAsync"/>, the cuts payroll's planner
/// reads). A configuration resolved for one stretch is never used for a day outside it: each day asks with
/// its own key, and a stretch ends the day before its key's next version starts. A local profile ends only
/// when its successor starts (supersession; there is no close without one), so the activations cover every
/// change of the local layer. The stretches live for one HTTP request (<see cref="HttpContext.Items"/>),
/// so every caller in a request shares them — the Skema month's <c>dailyNorm</c>, its planned hours and
/// customs, the month-end scalar and the served minimum rest, and the year overview's twelve months — and the next
/// request reads the configuration again, so a publish is seen by the next request. The one exception is
/// the transactional entry (<see cref="ResolveConfigForProfileAsync(NpgsqlConnection, NpgsqlTransaction, EmploymentProfile, DateOnly, string, CancellationToken)"/>,
/// S150 R14), which reads on its caller's transaction, one day at a time, into stretches of its own call. Like
/// <see cref="HttpContext"/> itself, the request's stretches are used by one thread at a time. A calculator
/// built without the three date repositories (a test's direct construction) cuts at every day, and one built
/// without an HTTP context accessor keeps its stretches for one call: both resolve every day correctly,
/// only with more reads.
/// </para>
///
/// <para>
/// A lookup refusal (<see cref="ConfigLookupUnavailableException"/>, <see cref="NoConfigInForceException"/>)
/// is not caught here: it reaches the caller and the Backend's one mapping of the two
/// (<c>ConfigLookupRefusalMiddleware</c>). The one exception is <see cref="ComputeMonthNormAsync"/>'s working day
/// that no dated record covers, where <see cref="NoConfigInForceException"/> alone is answered by the rule its
/// summary states (the T14b stack's 5a ruling T2, the second ruled exception to B4's no-catch rule). A failed
/// date read is the same refusal: its database error is logged once and answered as
/// <see cref="ConfigLookupUnavailableException"/>, never as a cut not made.
/// </para>
///
/// <para>
/// <b>Determinism (P2/P4).</b> No wall-clock: every day's OK version, profile, and config are
/// resolved from the day itself and the dated stores, so two identical requests produce
/// byte-identical results.
/// </para>
/// </summary>
public sealed class DailyNormCalculator
{
    // Per instance, so two calculators in one request (a test host's own) never share stretches.
    private readonly object _requestStretchesKey = new();

    private readonly IEmploymentProfileResolver _profileResolver;
    private readonly IAgreementConfigLookup _configLookup;
    private readonly IAgreementConfigTransactionalLookup? _transactionalLookup;
    private readonly AgreementConfigRepository? _agreementConfigRepo;
    private readonly PositionOverrideRepository? _positionOverrideRepo;
    private readonly LocalAgreementProfileRepository? _localAgreementProfileRepo;
    private readonly IHttpContextAccessor? _httpContextAccessor;
    private readonly ILogger<DailyNormCalculator> _logger;

    /// <summary>
    /// The Backend host supplies every parameter (each is registered). The trailing six are optional so a
    /// test can build the calculator from the resolver and the lookup alone; see the class remark for what
    /// such a calculator does. Without <paramref name="transactionalLookup"/> the transactional entry reads
    /// through <paramref name="configLookup"/> when that also implements
    /// <see cref="IAgreementConfigTransactionalLookup"/> (the real <see cref="ConfigResolutionService"/> does),
    /// and refuses otherwise: it never falls back to a pooled read (S150 R24).
    /// </summary>
    public DailyNormCalculator(
        IEmploymentProfileResolver profileResolver,
        IAgreementConfigLookup configLookup,
        AgreementConfigRepository? agreementConfigRepo = null,
        PositionOverrideRepository? positionOverrideRepo = null,
        LocalAgreementProfileRepository? localAgreementProfileRepo = null,
        IHttpContextAccessor? httpContextAccessor = null,
        ILogger<DailyNormCalculator>? logger = null,
        IAgreementConfigTransactionalLookup? transactionalLookup = null)
    {
        _profileResolver = profileResolver;
        _configLookup = configLookup;
        _transactionalLookup = transactionalLookup ?? configLookup as IAgreementConfigTransactionalLookup;
        _agreementConfigRepo = agreementConfigRepo;
        _positionOverrideRepo = positionOverrideRepo;
        _localAgreementProfileRepo = localAgreementProfileRepo;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger ?? NullLogger<DailyNormCalculator>.Instance;
    }

    /// <summary>
    /// One day's resolved norm (<see cref="MonthNorm.ForDay"/>). <see cref="Hours"/> is <c>0</c> on a weekend
    /// day or a søgnehelligdag, and <c>null</c> only on a working day no dated profile covers.
    /// </summary>
    public readonly record struct DailyNorm(DateOnly Date, decimal? Hours);

    /// <summary>One day's configuration in force; <c>null</c> where no dated record covers the day.</summary>
    public readonly record struct DailyConfig(DateOnly Date, AgreementRuleConfig? Config);

    /// <summary>
    /// Resolves the per-day norm for every day in the inclusive range
    /// <c>[rangeStart, rangeEnd]</c>. <paramref name="fallbackOrgId"/> is the employee's primary
    /// org id, used when the dated profile has no <c>OrgId</c> (matches the inline loop's
    /// <c>profile.OrgId ?? user.PrimaryOrgId</c>).
    /// </summary>
    public async Task<IReadOnlyList<DailyNorm>> ComputeRangeAsync(
        string employeeId,
        DateOnly rangeStart,
        DateOnly rangeEnd,
        string fallbackOrgId,
        CancellationToken ct = default)
    {
        var stretches = RequestStretches();
        var result = new List<DailyNorm>();

        for (var day = rangeStart; day <= rangeEnd; day = day.AddDays(1))
        {
            // A weekend day or a søgnehelligdag carries 0 whatever the record says (MonthNorm), so no record
            // is read for it.
            if (!DanishCalendar.IsWorkingDay(day))
            {
                result.Add(new DailyNorm(day, 0m));
                continue;
            }

            // Dated profile for THIS day (part_time_fraction, position, agreement, org).
            var profile = await _profileResolver.GetByEmployeeIdAtAsync(employeeId, day, ct);
            if (profile is null)
            {
                // No dated profile covering this day — graceful: blank norm rather than
                // fabricating one (mirrors the ADR-023 D3 graceful-fallback split for HTTP
                // read consumers).
                result.Add(new DailyNorm(day, null));
                continue;
            }

            var config = await ConfigForProfileAsync(profile, day, fallbackOrgId, rangeEnd, stretches, ct);
            result.Add(new DailyNorm(day, MonthNorm.ForDay(day, config.WeeklyNormHours, profile.PartTimeFraction)));
        }

        return result;
    }

    /// <summary>
    /// The configuration in force on <paramref name="day"/> for a dated record held in hand
    /// (<paramref name="profile"/>: its agreement, position and organisation; the organisation falls back to
    /// <paramref name="fallbackOrgId"/> when the profile carries none), at the day's OK version: the one core every
    /// per-profile figure here reads, the norm, the planned hours and the month-end scalar alike. The configuration
    /// is the one of the day's stretch, which may reach as far as <paramref name="horizonEnd"/> (the caller's last
    /// day), read through <paramref name="resolve"/> when given (the transactional entry).
    /// </summary>
    private Task<AgreementRuleConfig> ConfigForProfileAsync(
        EmploymentProfile profile,
        DateOnly day,
        string fallbackOrgId,
        DateOnly horizonEnd,
        RequestStretchSet stretches,
        CancellationToken ct,
        StretchResolver? resolve = null) =>
        ConfigInForceAsync(
            FullChainKey(profile.OrgId ?? fallbackOrgId, profile.AgreementCode, profile.Position, day),
            day, horizonEnd, stretches, ct, resolve);

    /// <summary>
    /// S66 / TASK-6604 (ADR-032 D4) — single-day in-hand norm: <see cref="MonthNorm.ForDay"/> for
    /// <paramref name="day"/> under the caller-supplied <paramref name="profile"/> (its part-time fraction,
    /// position, agreement and organisation), the range loop's rule: 0 on a weekend day or a søgnehelligdag, else
    /// the configured weekly norm × the fraction ÷ 5. Never null: the caller holds the record.
    /// </summary>
    public async Task<decimal?> ComputeNormForProfileAsync(
        EmploymentProfile profile,
        DateOnly day,
        string fallbackOrgId,
        CancellationToken ct = default)
    {
        if (!DanishCalendar.IsWorkingDay(day))
            return 0m;

        var config = await ConfigForProfileAsync(profile, day, fallbackOrgId, day, RequestStretches(), ct);
        return MonthNorm.ForDay(day, config.WeeklyNormHours, profile.PartTimeFraction);
    }

    /// <summary>
    /// The configuration in force on <paramref name="day"/> for a dated record held in hand, read through the
    /// request's stretches (the pooled lookup): what <see cref="ConsumptionCalculator"/> forms a day's planned hours
    /// and its custom's worth from. <paramref name="profile"/> is the dated record of the day, or a writer's own
    /// change in hand; its organisation falls back to <paramref name="fallbackOrgId"/> when it carries none.
    /// </summary>
    public Task<AgreementRuleConfig> ResolveConfigForProfileAsync(
        EmploymentProfile profile,
        DateOnly day,
        string fallbackOrgId,
        CancellationToken ct = default) =>
        ConfigForProfileAsync(profile, day, fallbackOrgId, day, RequestStretches(), ct);

    /// <summary>
    /// S150 R14, R19, R24 — the TRANSACTIONAL entry: <see cref="ResolveConfigForProfileAsync(EmploymentProfile, DateOnly, string, CancellationToken)"/>
    /// with every configuration layer read on the caller's <paramref name="conn"/>/<paramref name="tx"/>
    /// (<see cref="IAgreementConfigTransactionalLookup"/>). A transaction that re-derives quota use, or the
    /// Skema save after its employee lock, reads the day's configuration here, so it sees a layer it wrote or
    /// waited for, never a figure from another connection or from before the wait.
    ///
    /// <para><b>No pooled read at all</b> (R24). The configuration is resolved with horizon = the day
    /// itself, so no version-start date is read (the three date reads open their own connections, and a
    /// version start is an input a writer may have written); each call resolves its day alone.
    /// <b>A call-local stretch set</b> (R14): the request's set (<see cref="RequestStretches"/>) may hold a
    /// configuration read before this transaction wrote or waited, so this entry neither reads nor fills it.
    /// <paramref name="profile"/> is the employee's record as the caller holds it: its own change in hand,
    /// or the dated record read after the lock (obligation 6).</para>
    ///
    /// <para><paramref name="conn"/> and <paramref name="tx"/> are passed through unchecked to the lookup;
    /// a calculator built on neither a <see cref="IAgreementConfigTransactionalLookup"/> nor a lookup that
    /// is one refuses (<see cref="InvalidOperationException"/>).</para>
    /// </summary>
    public Task<AgreementRuleConfig> ResolveConfigForProfileAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        EmploymentProfile profile,
        DateOnly day,
        string fallbackOrgId,
        CancellationToken ct = default)
    {
        // shortcut(F12): the transactional entry resolves each day alone (three layer reads per day and key, no
        // stretch reuse across days); upgrade when a measured re-derivation's layer reads exceed its fixed
        // per-employee cost (F12, Medium), or with F13's upgrade
        var lookup = _transactionalLookup ?? throw new InvalidOperationException(
            "DailyNormCalculator was built without a transactional configuration lookup " +
            "(IAgreementConfigTransactionalLookup); the transactional entry never falls back to a pooled read.");
        return ConfigForProfileAsync(
            profile, day, fallbackOrgId, horizonEnd: day, new RequestStretchSet(), ct,
            (key, asOf) => lookup.ResolveAsync(conn, tx, key.OrgId!, key.AgreementCode, key.OkVersion, key.Position, asOf, ct));
    }

    /// <summary>
    /// S72 / TASK-7201 (SPRINT-72 R10) — the employee's WEEKDAY full-day norm as-of
    /// <paramref name="day"/>, INDEPENDENT of that day's weekend placement: the dated profile
    /// + merged config are resolved AT <paramref name="day"/> (the month GET passes the viewed
    /// month's LAST day) and the weekday formula <c>WeeklyNorm × fraction / 5</c> (rounded to
    /// 2 decimals) is applied with NO weekend-0 short-circuit — a month ending on a Sunday
    /// yields the same scalar as one ending on a Wednesday, by construction. This backs the
    /// month GET's <c>fullDayNormAtMonthEnd</c> scalar (the D-A hours-first balance-card
    /// conversion source — the FE never does client-side norm math).
    ///
    /// <para>
    /// Fail-soft (R10): returns <c>null</c> when no dated profile covers the day, when the
    /// resolved config is <c>ANNUAL_ACTIVITY</c> (a per-weekday split is not meaningful), or
    /// when the resolver fail-louds on the S34 data-integrity contract
    /// (<see cref="EmployeeProfileNotFoundException"/> — profile row without a covering
    /// agreement-code row). The FE renders the hours headline em-dashed on <c>null</c>; a
    /// read-only display scalar must never 500 the whole month GET over a data gap in the
    /// employee's record. A configuration-lookup refusal is not that: it propagates like every
    /// other read of the configuration, so the screen names it (P-13). The configuration comes from
    /// the same <see cref="ConfigForProfileAsync"/> core as the range loop. Unlike the per-day norm it
    /// keeps the annual-activity null and reads no holiday: it is a display scalar of the weekday's
    /// amount, which no S150 W2d ruling changes (W2d-2).
    /// </para>
    /// </summary>
    public async Task<decimal?> ComputeWeekdayNormAtAsync(
        string employeeId,
        DateOnly day,
        string fallbackOrgId,
        CancellationToken ct = default)
    {
        var profile = await ProfileOrNullAsync(employeeId, day, ct);
        if (profile is null)
            return null;

        // Deliberately NO weekend short-circuit: the weekday formula applies regardless of
        // where the anchor day falls in the week (R10 "weekend placement irrelevant").
        var config = await ConfigForProfileAsync(profile, day, fallbackOrgId, day, RequestStretches(), ct);
        return config.NormModel == NormModel.ANNUAL_ACTIVITY
            ? null
            : DayNorm.ForWeekday(config.WeeklyNormHours, profile.PartTimeFraction);
    }

    /// <summary>
    /// The configuration in force on every day of <c>[rangeStart, rangeEnd]</c>, weekends included, for the
    /// employee's dated record of that day (the full chain, the same resolution as <see cref="ComputeRangeAsync"/>).
    /// <c>null</c> where no dated record covers the day, or the record lacks its agreement-code or organisation
    /// row (<see cref="EmployeeProfileNotFoundException"/>, fail-soft as the month-end scalar). Backs the Skema
    /// month's served minimum rest (S0-4). On the month's own days the Skema month reaches that second null on
    /// a weekend day or a søgnehelligdag only: a working-day gap fails the month through the daily-norm rows, since
    /// <see cref="ComputeRangeAsync"/> resolves every working day without catching it (5a ruling T8). On the day after
    /// the month, which the daily-norm rows do not cover, it is reached on any day.
    /// </summary>
    public async Task<IReadOnlyList<DailyConfig>> ResolveConfigsAsync(
        string employeeId,
        DateOnly rangeStart,
        DateOnly rangeEnd,
        string fallbackOrgId,
        CancellationToken ct = default)
    {
        var stretches = RequestStretches();
        var result = new List<DailyConfig>();
        for (var day = rangeStart; day <= rangeEnd; day = day.AddDays(1))
        {
            var profile = await ProfileOrNullAsync(employeeId, day, ct);
            result.Add(new DailyConfig(day, profile is null
                ? null
                : await ConfigInForceAsync(
                    FullChainKey(profile.OrgId ?? fallbackOrgId, profile.AgreementCode, profile.Position, day),
                    day, rangeEnd, stretches, ct)));
        }

        return result;
    }

    /// <summary>
    /// The full chain (central → position override → the organisation's local profile) in force on
    /// <paramref name="day"/> for a dated record's organisation, agreement and position, at the day's OK version,
    /// reused for the day's stretch, which may reach as far as <paramref name="horizonEnd"/>.
    /// </summary>
    public Task<AgreementRuleConfig> ResolveConfigAsync(
        string orgId, string agreementCode, string? position, DateOnly day, DateOnly horizonEnd,
        CancellationToken ct = default) =>
        ConfigInForceAsync(FullChainKey(orgId, agreementCode, position, day), day, horizonEnd, RequestStretches(), ct);

    /// <summary>
    /// The central agreement configuration alone in force on <paramref name="day"/> at the day's OK version
    /// (<see cref="IAgreementConfigLookup.ResolveCentralAsync"/>), reused for the day's stretch, which may reach
    /// as far as <paramref name="horizonEnd"/>.
    /// </summary>
    public Task<AgreementRuleConfig> ResolveCentralConfigAsync(
        string agreementCode, DateOnly day, DateOnly horizonEnd, CancellationToken ct = default) =>
        ConfigInForceAsync(CentralKey(agreementCode, day), day, horizonEnd, RequestStretches(), ct);

    /// <summary>
    /// The hours expected in a month on Teamoversigt and on the balance summary (ADR-043 D1; QUAL-226; N-2): over
    /// the month's days d, the sum of <c>MonthNorm.ForDay(d, W_d, f_d)</c>, the function the engine's monthly core
    /// settles flex with, each day rounded by the helper, never once over the month. A weekend day or a
    /// søgnehelligdag counts 0, so a month with a weekday holiday is a day short, as on the payslip. Every norm
    /// model reads it, academic (<c>ANNUAL_ACTIVITY</c>) staff included, as the engine does (S150 W2d-2).
    /// <list type="bullet">
    ///   <item><description><b>W_d</b> is the weekly norm of the full chain in force on d for d's own dated
    ///   record (<paramref name="recordOn"/>), at d's OK version; on a day no record covers, for the month-end
    ///   record's organisation, agreement and position.</description></item>
    ///   <item><description><b>f_d</b> is the part-time fraction of d's own dated record, each day's own, as payroll
    ///   sums it (S150 W2d-3 under ADR-043 D1, which replaces the month-end fraction of the QUAL-198 answer). On a day
    ///   no record covers it is <paramref name="monthEndFraction"/>, the fraction at month end as the screen reads
    ///   it: such a day is a stand-in (rulings T2 and U3). The figure agrees with payroll's on every day of
    ///   employment a record covers; in a month of hire or exit it can exceed payroll's (QUAL-226's residual, S150
    ///   R-5a-142): before a mid-month hire through that stand-in, and after an exit through a record that still
    ///   covers a day payroll skips as not employed (the class remark says why that day keeps its norm). A record
    ///   built by hand without a fraction (never <see cref="DatedRecordTimeline"/>'s) reads it too.</description></item>
    ///   <item><description><b>No record at month end</b> (N-2; a profile closed before it, or none at all):
    ///   on a day no record covers, W_d is the central configuration alone in force on d for
    ///   <paramref name="noRecordAgreementCode"/> (the screen's agreement source), at d's OK version, and f_d = 1.0
    ///   (ADR-023 D3: a graceful absence, the screen renders).</description></item>
    ///   <item><description><b>A working day no dated record covers whose key has no configuration in force that
    ///   day</b> (a new agreement published from a later date; the T14b stack's 5a ruling T2, N-2): W_d is the
    ///   same key's configuration in force at month end, and the day counts 0.00 h when none is in force at month
    ///   end either. Such a day is already a stand-in (QUAL-226), so it never fails the screen. This is the second
    ///   ruled exception to B4's no-catch rule: exactly <see cref="NoConfigInForceException"/>, exactly on such a
    ///   day, here only. A day a record covers still refuses by name, and
    ///   <see cref="ConfigLookupUnavailableException"/> always propagates. A refusal on such a day d
    ///   is remembered for the request on every day on or before the day before the agreement's next published
    ///   central version start, at most month end (from the date reads the stretch already makes): no published
    ///   version applies on d, so none applies on an earlier day either (5a ruling U1). So in the wired host such
    ///   days ask the lookup a question it refuses at most once per agreement and OK version per month computed,
    ///   however many employees the month is computed for, and both of today's callers (Teamoversigt, the balance
    ///   summary) compute one month per request: a roster does not pay one refused read and one Error log line
    ///   per person per day. A calculator built without the date repositories remembers a refusal on d through d
    ///   only: no day on or before a refused one asks again, so each refused working day asks once and each later
    ///   no-record working day asks anew, except that a refused month-end fallback question is remembered through
    ///   month end, so no later day of the month asks. Without an HTTP context accessor the memo, like the stretches, lasts one call
    ///   (the class remark).</description></item>
    /// </list>
    /// No compiled value and no floor: any other lookup refusal propagates (P-13). Every configuration is resolved
    /// once per stretch (the class remark).
    /// </summary>
    public async Task<decimal> ComputeMonthNormAsync(
        Func<DateOnly, DatedRecord?> recordOn,
        DateOnly monthStart,
        DateOnly monthEnd,
        decimal monthEndFraction,
        string noRecordAgreementCode,
        CancellationToken ct = default)
    {
        var stretches = RequestStretches();
        var monthEndRecord = recordOn(monthEnd);

        // The fraction of a day no record covers: the month end's, or 1.0 when no record covers month end (N-2).
        var standInFraction = monthEndRecord is null ? 1.0m : monthEndFraction;
        var sum = 0m;
        for (var day = monthStart; day <= monthEnd; day = day.AddDays(1))
        {
            // A weekend day or a søgnehelligdag counts 0 (MonthNorm), so no configuration is read for it.
            if (!DanishCalendar.IsWorkingDay(day))
                continue;

            var dayRecord = recordOn(day);
            var record = dayRecord ?? monthEndRecord;
            var key = record is null
                ? CentralKey(noRecordAgreementCode, day)
                : FullChainKey(record.OrgId, record.AgreementCode, record.Position, day);

            // The OK version changes only on 1 April, so the key built for d is the month end's key too.
            var config = dayRecord is not null
                ? await ConfigInForceAsync(key, day, monthEnd, stretches, ct)
                : await NoRecordConfigAsync(key, day) ?? await NoRecordConfigAsync(key, monthEnd);
            if (config is not null)
                sum += MonthNorm.ForDay(day, config.WeeklyNormHours, dayRecord?.PartTimeFraction ?? standInFraction);
        }

        return sum;

        // The configuration of a no-record working day's key in force on asOf, or null when none is (5a ruling T2).
        async Task<AgreementRuleConfig?> NoRecordConfigAsync(StretchKey key, DateOnly asOf)
        {
            if (stretches.NoneInForce(key, asOf))
                return null;

            var plan = await PlanStretchAsync(key, asOf, monthEnd, stretches, ct);
            if (plan.Config is not null)
                return plan.Config;

            try
            {
                return await ResolveStretchAsync(key, asOf, plan.To, stretches, ct);
            }
            catch (NoConfigInForceException)
            {
                // 5a ruling T2: the second ruled catch of a lookup refusal (B4's exception), this type on a working day
                // no dated record covers only. The lookup's Error log line for this refusal is expected: the screen
                // is still served (5a ruling T11). No published central version applies on asOf, so none applies on
                // an earlier day or before the agreement's next central version starts: the request asks no more
                // for a no-record day on or before CentralTo (5a ruling U1).
                stretches.AddNoneInForce(key, plan.CentralTo);
                return null;
            }
        }
    }

    /// <summary>The dated profile, or <c>null</c> when none covers the day or it lacks its agreement-code or
    /// organisation row (<see cref="EmployeeProfileNotFoundException"/>; fail-soft for a display read, the
    /// authoritative write paths keep fail-louding).</summary>
    private async Task<EmploymentProfile?> ProfileOrNullAsync(string employeeId, DateOnly day, CancellationToken ct)
    {
        try
        {
            return await _profileResolver.GetByEmployeeIdAtAsync(employeeId, day, ct);
        }
        catch (EmployeeProfileNotFoundException)
        {
            return null;
        }
    }

    private static StretchKey FullChainKey(string orgId, string agreementCode, string? position, DateOnly day) =>
        new(orgId, agreementCode, OkVersionResolver.ResolveVersion(day), position, CentralOnly: false);

    private static StretchKey CentralKey(string agreementCode, DateOnly day) =>
        new(null, agreementCode, OkVersionResolver.ResolveVersion(day), null, CentralOnly: true);

    /// <summary>
    /// The configuration of <paramref name="key"/> in force on <paramref name="day"/>: from a stretch of the
    /// request that covers the day, else resolved through the lookup for a new stretch from the day to the day
    /// before the key's next version starts, at most <paramref name="horizonEnd"/>. The key's latest stretch
    /// ending before the day is extended instead when no version starts after its end, up to and including the
    /// day (its configuration is then the day's too): the year overview's next month, or a month whose first
    /// weekday follows a weekend.
    /// </summary>
    private async Task<AgreementRuleConfig> ConfigInForceAsync(
        StretchKey key, DateOnly day, DateOnly horizonEnd, RequestStretchSet stretches, CancellationToken ct,
        StretchResolver? resolve = null)
    {
        var plan = await PlanStretchAsync(key, day, horizonEnd, stretches, ct);
        return plan.Config ?? await ResolveStretchAsync(key, day, plan.To, stretches, ct, resolve);
    }

    /// <summary>
    /// <see cref="ConfigInForceAsync"/> before its lookup: the configuration of a stretch of the request that covers
    /// the day or of the extended earlier stretch, else none yet, with <c>To</c> the last day a new stretch from the
    /// day may reach. <c>CentralTo</c> is that bound counted on the central layer's version starts alone, the one
    /// layer whose absence refuses (<see cref="NoConfigInForceException"/>), so a refusal on the day holds through it.
    /// </summary>
    private async Task<StretchPlan> PlanStretchAsync(
        StretchKey key, DateOnly day, DateOnly horizonEnd, RequestStretchSet stretches, CancellationToken ct)
    {
        if (stretches.Covering(key, day) is { } covering)
            return new StretchPlan(covering.Config, covering.To, covering.To);

        var to = day;
        var centralTo = day;
        ConfigStretch? extended = null;
        if (horizonEnd > day
            && _agreementConfigRepo is not null && _positionOverrideRepo is not null && _localAgreementProfileRepo is not null)
        {
            // The strict lower bound is the earlier stretch's last day, else the day before, so a version
            // starting on the day itself (or between the two) is seen: it ends the earlier stretch, which is
            // then not extended.
            var earlier = stretches.LatestEndingBefore(key, day);
            var starts = await VersionStartsAsync(key, earlier?.To ?? day.AddDays(-1), horizonEnd, ct);
            var next = horizonEnd.AddDays(1);
            var nextCentral = next;
            var startsByDay = false;
            foreach (var (start, central) in starts)
            {
                if (start <= day)
                {
                    startsByDay = true;
                    continue;
                }

                if (start < next)
                    next = start;
                if (central && start < nextCentral)
                    nextCentral = start;
            }

            to = next.AddDays(-1);
            centralTo = nextCentral.AddDays(-1);
            if (!startsByDay)
                extended = earlier;
        }

        if (extended is not null)
        {
            extended.To = to;
            return new StretchPlan(extended.Config, to, to);
        }

        return new StretchPlan(null, to, centralTo);
    }

    /// <summary>Resolves <paramref name="key"/> as of <paramref name="day"/> and keeps it in
    /// <paramref name="stretches"/> as the stretch <c>[day, to]</c>: through <paramref name="resolve"/> when given
    /// (the transactional entry's read on its caller's transaction), else through the pooled lookup.</summary>
    private async Task<AgreementRuleConfig> ResolveStretchAsync(
        StretchKey key, DateOnly day, DateOnly to, RequestStretchSet stretches, CancellationToken ct,
        StretchResolver? resolve = null)
    {
        var config = resolve is not null
            ? await resolve(key, day)
            : key.CentralOnly
                ? await _configLookup.ResolveCentralAsync(key.AgreementCode, key.OkVersion, day, ct)
                : await _configLookup.ResolveAsync(key.OrgId!, key.AgreementCode, key.OkVersion, key.Position, day, ct);
        stretches.Add(key, new ConfigStretch(day, to, config));
        return config;
    }

    /// <summary>A read of one full-chain key's configuration as of a day, other than the pooled lookup's.</summary>
    private delegate Task<AgreementRuleConfig> StretchResolver(StretchKey key, DateOnly asOf);

    /// <summary>
    /// The dates inside <c>(<paramref name="afterExclusive"/>, <paramref name="toInclusive"/>]</c> on which a
    /// new version of one of <paramref name="key"/>'s layers comes into force, each marked whether it is the
    /// central layer's: the central layer's published versions, and for the full chain the position override's
    /// versions (when a position is given) and the organisation's local-profile activations.
    /// </summary>
    private async Task<List<(DateOnly Start, bool Central)>> VersionStartsAsync(
        StretchKey key, DateOnly afterExclusive, DateOnly toInclusive, CancellationToken ct)
    {
        var starts = (await ReadDatesAsync(
                () => _agreementConfigRepo!.GetPublishedAppliesFromDatesAsync(
                    key.AgreementCode, key.OkVersion, afterExclusive, toInclusive, ct),
                "central agreement configuration", key))
            .Select(start => (start, true))
            .ToList();
        if (key.CentralOnly)
            return starts;

        if (key.Position is not null)
        {
            starts.AddRange((await ReadDatesAsync(
                    () => _positionOverrideRepo!.GetVersionAppliesFromDatesAsync(
                        key.AgreementCode, key.OkVersion, key.Position, afterExclusive, toInclusive, ct),
                    "position override", key))
                .Select(start => (start, false)));
        }

        var activations = await ReadDatesAsync(
            () => _localAgreementProfileRepo!.GetActivationsInPeriodAsync(
                key.OrgId!, key.AgreementCode, key.OkVersion, afterExclusive, toInclusive, ct),
            "local agreement profile", key);
        starts.AddRange(activations.Select(activation => (activation.EffectiveFrom, false)));
        return starts;
    }

    /// <summary>
    /// Runs one date read. A database error is logged once and refused as
    /// <see cref="ConfigLookupUnavailableException"/>, the lookup's own outcome for a failed configuration read
    /// (P-13); every other exception propagates unchanged.
    /// </summary>
    private async Task<T> ReadDatesAsync<T>(Func<Task<T>> read, string layer, StretchKey key)
    {
        try
        {
            return await read();
        }
        catch (DbException ex)
        {
            _logger.LogWarning(ex,
                "The {Layer} version-date read failed for {AgreementCode}/{OkVersion} (position {Position}, " +
                "organisation {OrgId}); refused as unavailable",
                layer, key.AgreementCode, key.OkVersion, key.Position ?? "(none)", key.OrgId ?? "(none)");
            throw new ConfigLookupUnavailableException($"{layer} version-date", ex);
        }
    }

    /// <summary>The request's stretches, or a set for this call alone when there is no HTTP request.</summary>
    private RequestStretchSet RequestStretches()
    {
        var items = _httpContextAccessor?.HttpContext?.Items;
        if (items is null)
            return new RequestStretchSet();
        if (items.TryGetValue(_requestStretchesKey, out var existing) && existing is RequestStretchSet set)
            return set;
        var created = new RequestStretchSet();
        items[_requestStretchesKey] = created;
        return created;
    }

    /// <summary>What a configuration is resolved for: the full chain for an organisation, agreement, OK version
    /// and position, or the central layer alone (no organisation, no position).</summary>
    private readonly record struct StretchKey(
        string? OrgId, string AgreementCode, string OkVersion, string? Position, bool CentralOnly);

    /// <summary>One resolved stretch: <c>[From, To]</c>, inclusive, and the configuration in force on each of
    /// its days.</summary>
    private sealed class ConfigStretch(DateOnly from, DateOnly to, AgreementRuleConfig config)
    {
        public DateOnly From { get; } = from;
        public DateOnly To { get; set; } = to;
        public AgreementRuleConfig Config { get; } = config;
    }

    /// <summary>What <see cref="PlanStretchAsync"/> found: the configuration when a stretch already holds the day,
    /// else <c>null</c>; the last day a new stretch from the day may reach; and that bound on central starts
    /// alone.</summary>
    private readonly record struct StretchPlan(AgreementRuleConfig? Config, DateOnly To, DateOnly CentralTo);

    private sealed class RequestStretchSet
    {
        private readonly Dictionary<StretchKey, List<ConfigStretch>> _byKey = new();

        // 5a rulings T2 and U1's memo, written and read by ComputeMonthNormAsync's no-record working days only: per
        // agreement and OK version, the last day on or before which no published central version is in force. A
        // refusal on d proves it through the day before the next central version start (CentralTo; d itself for a
        // calculator without the date repositories) and on every earlier day, since the in-force read takes the
        // published version dated on or before the day (AgreementConfigRepository.GetInForceAsync): none for d is
        // none for an earlier day. The central layer alone decides that refusal (ConfigResolutionService), so the
        // day holds for every key of the pair, and the latest day proved covers every earlier one.
        private readonly Dictionary<(string AgreementCode, string OkVersion), DateOnly> _noneInForceThrough = new();

        public bool NoneInForce(StretchKey key, DateOnly day) =>
            _noneInForceThrough.TryGetValue((key.AgreementCode, key.OkVersion), out var through) && day <= through;

        public void AddNoneInForce(StretchKey key, DateOnly through)
        {
            var pair = (key.AgreementCode, key.OkVersion);
            if (!_noneInForceThrough.TryGetValue(pair, out var known) || through > known)
                _noneInForceThrough[pair] = through;
        }

        public ConfigStretch? Covering(StretchKey key, DateOnly day) =>
            _byKey.TryGetValue(key, out var stretches)
                ? stretches.Find(stretch => stretch.From <= day && day <= stretch.To)
                : null;

        public ConfigStretch? LatestEndingBefore(StretchKey key, DateOnly day) =>
            _byKey.TryGetValue(key, out var stretches)
                ? stretches.Where(stretch => stretch.To < day).MaxBy(stretch => stretch.To)
                : null;

        public void Add(StretchKey key, ConfigStretch stretch)
        {
            if (!_byKey.TryGetValue(key, out var stretches))
                _byKey[key] = stretches = new List<ConfigStretch>();
            stretches.Add(stretch);
        }
    }
}

/// <summary>A dated employment record on one day: the agreement, the position and the organisation it names, and
/// its part-time fraction (<see cref="DatedRecordTimeline"/> always fills it; null only on a record built by hand,
/// which <see cref="DailyNormCalculator.ComputeMonthNormAsync"/> then values at its month-end fraction).</summary>
public sealed record DatedRecord(string AgreementCode, string? Position, string OrgId, decimal? PartTimeFraction = null);

/// <summary>
/// The dated employment records of a set of employees over a range, read set-based in three statements on the
/// caller's connection (<c>employee_profiles</c>, <c>user_agreement_codes</c> and <c>user_organisations</c> rows
/// overlapping the range, <c>= ANY(@ids)</c>), so a screen reads each employee's records once for the month
/// instead of once per day (N-3). A day's record follows <see cref="EmploymentProfileResolver"/>'s rules: the
/// profile row covering the day (joined to its user), end-exclusive (ADR-018 D8), then the organisation row and
/// the agreement-code row covering it, the latest start winning where rows overlap, on all three tables and in
/// both readers (QUAL-263 closed the profile divergence). A covering profile row without either of the other two
/// is a record gap, as the resolver's
/// <see cref="EmployeeProfileNotFoundException"/> is; the caller decides what a gap means (ADR-023 D3).
/// </summary>
public sealed class DatedRecordTimeline
{
    private readonly Dictionary<string, List<DatedRow>> _profiles;
    private readonly Dictionary<string, List<DatedRow>> _agreementCodes;
    private readonly Dictionary<string, List<DatedRow>> _organisations;

    private DatedRecordTimeline(
        Dictionary<string, List<DatedRow>> profiles,
        Dictionary<string, List<DatedRow>> agreementCodes,
        Dictionary<string, List<DatedRow>> organisations)
    {
        _profiles = profiles;
        _agreementCodes = agreementCodes;
        _organisations = organisations;
    }

    /// <summary>Reads the rows of <paramref name="employeeIds"/> overlapping <c>[from, to]</c>.</summary>
    public static async Task<DatedRecordTimeline> ReadAsync(
        NpgsqlConnection conn, IReadOnlyCollection<string> employeeIds, DateOnly from, DateOnly to,
        CancellationToken ct = default)
    {
        const string profilesSql =
            """
            SELECT ep.employee_id, ep.effective_from, ep.effective_to, ep.position, ep.part_time_fraction
            FROM employee_profiles ep
            INNER JOIN users u ON u.user_id = ep.employee_id
            WHERE ep.employee_id = ANY(@ids)
              AND ep.effective_from <= @to AND (ep.effective_to IS NULL OR ep.effective_to > @from)
            """;
        const string agreementCodesSql =
            """
            SELECT user_id, effective_from, effective_to, agreement_code
            FROM user_agreement_codes
            WHERE user_id = ANY(@ids)
              AND effective_from <= @to AND (effective_to IS NULL OR effective_to > @from)
            """;
        const string organisationsSql =
            """
            SELECT user_id, effective_from, effective_to, org_id
            FROM user_organisations
            WHERE user_id = ANY(@ids)
              AND effective_from <= @to AND (effective_to IS NULL OR effective_to > @from)
            """;

        var ids = employeeIds.ToArray();
        await using var profiles = new NpgsqlCommand(profilesSql, conn);
        await using var agreementCodes = new NpgsqlCommand(agreementCodesSql, conn);
        await using var organisations = new NpgsqlCommand(organisationsSql, conn);
        return new DatedRecordTimeline(
            await ReadRowsAsync(profiles, ids, from, to, ct),
            await ReadRowsAsync(agreementCodes, ids, from, to, ct),
            await ReadRowsAsync(organisations, ids, from, to, ct));
    }

    /// <summary>
    /// The employee's record on <paramref name="day"/>, or <c>null</c> with the missing table named
    /// (<c>employment_profile</c>, <c>organisation</c> or <c>agreement_code</c>; server log only, no date).
    /// </summary>
    public (DatedRecord? Record, string? MissingRecord) On(string employeeId, DateOnly day)
    {
        var profile = Covering(_profiles, employeeId, day);
        if (profile is null)
            return (null, "employment_profile");
        var organisation = Covering(_organisations, employeeId, day);
        if (organisation?.Value is null)
            return (null, "organisation");
        var agreementCode = Covering(_agreementCodes, employeeId, day);
        if (agreementCode?.Value is null)
            return (null, "agreement_code");
        return (new DatedRecord(agreementCode.Value, profile.Value, organisation.Value, profile.Fraction), null);
    }

    private static DatedRow? Covering(Dictionary<string, List<DatedRow>> rows, string employeeId, DateOnly day)
    {
        if (!rows.TryGetValue(employeeId, out var list))
            return null;
        DatedRow? covering = null;
        foreach (var row in list)
        {
            if (row.From <= day && (row.To is null || row.To > day) && (covering is null || row.From > covering.From))
                covering = row;
        }

        return covering;
    }

    private static async Task<Dictionary<string, List<DatedRow>>> ReadRowsAsync(
        NpgsqlCommand cmd, string[] ids, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var rows = new Dictionary<string, List<DatedRow>>(StringComparer.Ordinal);
        cmd.Parameters.AddWithValue("ids", ids);
        cmd.Parameters.AddWithValue("from", from);
        cmd.Parameters.AddWithValue("to", to);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var employeeId = reader.GetString(0);
            if (!rows.TryGetValue(employeeId, out var list))
                rows[employeeId] = list = new List<DatedRow>();
            list.Add(new DatedRow(
                reader.GetFieldValue<DateOnly>(1),
                reader.IsDBNull(2) ? null : reader.GetFieldValue<DateOnly>(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.FieldCount > 4 ? reader.GetDecimal(4) : null));
        }

        return rows;
    }

    /// <summary>One dated row: <c>[From, To)</c>, end-exclusive, and its value (the position, which may be null,
    /// the agreement code or the organisation); a profile row also carries its part-time fraction (the column is
    /// NOT NULL), the other two tables none.</summary>
    private sealed record DatedRow(DateOnly From, DateOnly? To, string? Value, decimal? Fraction);
}
