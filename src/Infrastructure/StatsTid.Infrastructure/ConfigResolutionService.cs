using System.Data.Common;
using Microsoft.Extensions.Logging;
using Npgsql;
using StatsTid.SharedKernel.Config;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Infrastructure;

/// <summary>
/// The agreement configuration in force on a day (ADR-014, ADR-017 D3, ADR-043 D12): the one dated,
/// fail-closed lookup the configuration reads go through — the Backend's screens (the two month figures included),
/// the compliance check's dated runs and payroll's pricing. The Rule Engine reads no configuration of its own and
/// computes with the one each request carries. The two legacy callers of the engine, the overtime-governance route
/// and the Orchestrator's weekly pipeline and rule-evaluation task, send the compiled configuration instead until
/// they retire (R-8; each read carries its shortcut comment). Both hosts register it as the same singleton
/// as <see cref="ConfigResolutionService"/>, which implements it. Of the production callers
/// <c>DailyNormCalculator</c> (the Backend's per-day norm, the two month figures, the compliance runs and the
/// Skema month's served minimum rest, each resolved once per stretch of unchanged days) and payroll's
/// <c>PeriodCalculationService</c> take this interface (so a Unit fixture can fake the lookup); the Backend
/// handlers that read a configuration themselves inject the concrete class.
/// </summary>
public interface IAgreementConfigLookup
{
    /// <summary>
    /// The full chain central → position override → local profile, each layer the one in force on
    /// <paramref name="asOf"/>. <paramref name="orgId"/> is the organisation the employee belonged to on that
    /// day (their dated record, C-13), never the live primary organisation; the local layer is always read.
    /// A null <paramref name="position"/> means no override layer. The OK version is the caller's, never
    /// derived here: a caller asking about an employee's day passes <c>OkVersionResolver.ResolveVersion(asOf)</c>
    /// (ADR-040 D4); the organisation's effective-configuration screen passes the organisation's own.
    /// </summary>
    /// <exception cref="ConfigLookupUnavailableException">A read of any layer failed with a database error.</exception>
    /// <exception cref="NoConfigInForceException">No published central version is in force on the day.</exception>
    Task<AgreementRuleConfig> ResolveAsync(
        string orgId, string agreementCode, string okVersion, string? position, DateOnly asOf,
        CancellationToken ct = default);

    /// <summary>
    /// The central layer alone, in force on <paramref name="asOf"/>: the same read and the same refusals as
    /// the first layer of <see cref="ResolveAsync"/>, with no override and no profile. For members no
    /// override or profile column can change, and for days with no employment record: its callers are the
    /// overtime routes (the compensation model and choice) and, through <c>DailyNormCalculator</c>, the
    /// balance summary's merarbejde flag and the two month figures' days when no record covers the month's
    /// end (N-2).
    /// </summary>
    /// <exception cref="ConfigLookupUnavailableException">The read failed with a database error.</exception>
    /// <exception cref="NoConfigInForceException">No published central version is in force on the day.</exception>
    Task<AgreementRuleConfig> ResolveCentralAsync(
        string agreementCode, string okVersion, DateOnly asOf, CancellationToken ct = default);
}

/// <summary>
/// The full chain in force on a day, read on the caller's transaction (S150 R14): a transaction that wrote a
/// configuration layer, or waited for an employee lock while another transaction wrote one, reads the layer it
/// holds, never a figure from another connection. The same layering, the same refusals and the same
/// definition of "in force" as <see cref="IAgreementConfigLookup.ResolveAsync"/>; only the connection differs.
/// A separate interface, so the test fakes of <see cref="IAgreementConfigLookup"/> need not implement it.
/// Implemented by <see cref="ConfigResolutionService"/>; the Backend's per-day norm reaches it through its
/// transactional entry (<c>DailyNormCalculator</c>).
/// </summary>
public interface IAgreementConfigTransactionalLookup
{
    /// <summary>
    /// <see cref="IAgreementConfigLookup.ResolveAsync"/> with every layer read on
    /// <paramref name="conn"/>/<paramref name="tx"/>. The caller owns the transaction.
    /// </summary>
    /// <exception cref="ConfigLookupUnavailableException">A read of any layer failed with a database error.</exception>
    /// <exception cref="NoConfigInForceException">No published central version is in force on the day.</exception>
    Task<AgreementRuleConfig> ResolveAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string orgId, string agreementCode, string okVersion, string? position, DateOnly asOf,
        CancellationToken ct = default);
}

/// <summary>
/// Resolves the agreement configuration in force on a day and merges its three layers at the service
/// layer (ADR-014, ADR-017 D3, ADR-043 D12); the rule engine never loads a configuration and receives a
/// plain <see cref="AgreementRuleConfig"/> (ADR-002).
///
/// <para>Each layer is the one in force on the day asked for — "in force" has one definition, shared with
/// the configuration writers' worklist reach (C1):</para>
/// <list type="number">
///   <item><description><b>Central</b> — <see cref="AgreementConfigRepository.GetInForceAsync"/>: the
///   published version with the latest applies-from date on or before the day (of two dated the same day,
///   the one published last, NR-P11). None in force → <see cref="NoConfigInForceException"/>.</description></item>
///   <item><description><b>Position override</b> (when a position is given) —
///   <see cref="PositionOverrideRepository.GetInForceAsync"/>: the key's newest version row on or before the
///   day across every override id (NR-P8); an ACTIVE version applies through
///   <see cref="PositionOverrideConfigs.ApplyOverride"/>, an INACTIVE one or none means no override
///   (A-9).</description></item>
///   <item><description><b>Local profile</b> — <see cref="LocalAgreementProfileRepository.GetInForceAsync"/>:
///   the organisation's row covering the day, end-exclusive (ADR-018 D8); a per-column overlay where NULL
///   inherits the post-override value. None → no local change.</description></item>
/// </list>
///
/// <para><b>Fail-closed (P-13; QUAL-184, QUAL-042).</b> No compiled value is ever substituted: a database
/// error on any layer is <see cref="ConfigLookupUnavailableException"/>, a day with no published central
/// version is <see cref="NoConfigInForceException"/>, and the lookup logs each refusal once. The tables
/// compiled into SharedKernel's configuration classes are never this lookup's answer (ADR-014; init.sql
/// seeds the database). The Backend answers both refusals through one mapping
/// (<c>ConfigLookupRefusalMiddleware</c>); payroll answers them with its own 503 and 422 (wave-5 batch-C
/// ruling 12).</para>
///
/// <para>No cache and no lock. Two ways to read: <see cref="IAgreementConfigLookup.ResolveAsync"/> opens its own
/// connection per layer, so a caller may call it before or inside its own transaction without taking the
/// pay-inputs lock (S148 PIL, rule 3); <see cref="IAgreementConfigTransactionalLookup.ResolveAsync"/> reads every
/// layer on the caller's <c>(conn, tx)</c>, for a transaction that must see a layer it wrote or waited for
/// (S150 R14, R19). Both run the one layering body below.</para>
///
/// <para>The <see cref="LocalConfigurationRepository"/> parameter is stored and never read; it stays
/// because a Unit fact constructs the service with it.</para>
/// </summary>
public sealed class ConfigResolutionService : IAgreementConfigLookup, IAgreementConfigTransactionalLookup
{
    private readonly AgreementConfigRepository _agreementConfigRepo;
    private readonly LocalConfigurationRepository _localConfigRepo;
    private readonly PositionOverrideRepository _positionOverrideRepo;
    private readonly LocalAgreementProfileRepository _localAgreementProfileRepo;
    private readonly ILogger<ConfigResolutionService> _logger;

    /// <summary>
    /// The one constructor: every repository is required, so a host that lost a registration refuses to
    /// build under <c>ValidateOnBuild</c> instead of silently skipping a layer (QUAL-184).
    /// </summary>
    public ConfigResolutionService(
        AgreementConfigRepository agreementConfigRepo,
        LocalConfigurationRepository localConfigRepo,
        PositionOverrideRepository positionOverrideRepo,
        LocalAgreementProfileRepository localAgreementProfileRepo,
        ILogger<ConfigResolutionService> logger)
    {
        _agreementConfigRepo = agreementConfigRepo;
        _localConfigRepo = localConfigRepo;
        _positionOverrideRepo = positionOverrideRepo;
        _localAgreementProfileRepo = localAgreementProfileRepo;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task<AgreementRuleConfig> ResolveAsync(
        string orgId, string agreementCode, string okVersion, string? position, DateOnly asOf,
        CancellationToken ct = default) =>
        ResolveLayersAsync(
            new LookupRequest(agreementCode, okVersion, position, orgId, asOf),
            () => _agreementConfigRepo.GetInForceAsync(agreementCode, okVersion, asOf, ct),
            () => _positionOverrideRepo.GetInForceAsync(agreementCode, okVersion, position!, asOf, ct),
            () => _localAgreementProfileRepo.GetInForceAsync(orgId, agreementCode, okVersion, asOf, ct));

    /// <inheritdoc />
    public Task<AgreementRuleConfig> ResolveAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string orgId, string agreementCode, string okVersion, string? position, DateOnly asOf,
        CancellationToken ct = default) =>
        ResolveLayersAsync(
            new LookupRequest(agreementCode, okVersion, position, orgId, asOf),
            () => _agreementConfigRepo.GetInForceAsync(conn, tx, agreementCode, okVersion, asOf, ct),
            () => _positionOverrideRepo.GetInForceAsync(conn, tx, agreementCode, okVersion, position!, asOf, ct),
            () => _localAgreementProfileRepo.GetInForceAsync(conn, tx, orgId, agreementCode, okVersion, asOf, ct));

    /// <inheritdoc />
    public Task<AgreementRuleConfig> ResolveCentralAsync(
        string agreementCode, string okVersion, DateOnly asOf, CancellationToken ct = default) =>
        ReadCentralAsync(
            new LookupRequest(agreementCode, okVersion, Position: null, OrgId: null, asOf),
            () => _agreementConfigRepo.GetInForceAsync(agreementCode, okVersion, asOf, ct));

    /// <summary>
    /// The one layering body of both full-chain reads: central, then the position override (when the request
    /// names a position), then the organisation's local profile, each the one in force on the request's day.
    /// The three reads are the caller's: on pooled connections, or on its <c>(conn, tx)</c>.
    /// </summary>
    private async Task<AgreementRuleConfig> ResolveLayersAsync(
        LookupRequest request,
        Func<Task<AgreementConfigEntity?>> readCentral,
        Func<Task<PositionOverrideConfigEntity?>> readPositionOverride,
        Func<Task<LocalAgreementProfile?>> readLocalProfile)
    {
        // Layer 1 — central, in force on the day.
        var config = await ReadCentralAsync(request, readCentral);

        // Layer 2 — the position override in force on the day (only when a position is supplied).
        if (request.Position is not null)
        {
            var positionOverride = await ReadAsync(readPositionOverride, "position override", request);
            if (positionOverride is not null)
                config = PositionOverrideConfigs.ApplyOverride(config, positionOverride.ToPositionConfigOverride());
        }

        // Layer 3 — the organisation's local profile in force on the day.
        var profile = await ReadAsync(readLocalProfile, "local agreement profile", request);
        return profile is null ? config : ApplyProfileOverlay(config, profile, request.OrgId!);
    }

    private async Task<AgreementRuleConfig> ReadCentralAsync(
        LookupRequest request, Func<Task<AgreementConfigEntity?>> readCentral)
    {
        var central = await ReadAsync(readCentral, "central agreement configuration", request);
        if (central is not null)
            return central.ToRuleConfig();

        _logger.LogError(
            "No published agreement configuration is in force for {AgreementCode}/{OkVersion} on {Day} " +
            "(position {Position}, organisation {OrgId}); refused as config_not_in_force",
            request.AgreementCode, request.OkVersion, request.Day, request.Position ?? "(none)",
            request.OrgId ?? "(none)");
        throw new NoConfigInForceException(request.AgreementCode, request.OkVersion, request.Day);
    }

    /// <summary>
    /// Runs one layer's read. A database error (<see cref="DbException"/>, which <c>NpgsqlException</c> is)
    /// becomes <see cref="ConfigLookupUnavailableException"/> with the original as its inner exception;
    /// <see cref="OperationCanceledException"/> and every other exception (a defect, not an outage)
    /// propagate unchanged.
    /// </summary>
    private async Task<T?> ReadAsync<T>(Func<Task<T?>> read, string layer, LookupRequest request)
        where T : class
    {
        try
        {
            return await read();
        }
        catch (DbException ex)
        {
            _logger.LogWarning(ex,
                "The {Layer} read failed for {AgreementCode}/{OkVersion} on {Day} (position {Position}, " +
                "organisation {OrgId}); refused as unavailable",
                layer, request.AgreementCode, request.OkVersion, request.Day, request.Position ?? "(none)",
                request.OrgId ?? "(none)");
            throw new ConfigLookupUnavailableException(layer, ex);
        }
    }

    private readonly record struct LookupRequest(
        string AgreementCode, string OkVersion, string? Position, string? OrgId, DateOnly Day);

    /// <summary>
    /// Applies the per-column overlay from <paramref name="profile"/> on top of
    /// <paramref name="baseConfig"/>. Each non-NULL column of the four overrides replaces
    /// the corresponding <see cref="AgreementRuleConfig"/> field; a NULL one is
    /// inherited from <paramref name="baseConfig"/>. The eighteen flex, office-hours and
    /// credit-basis settings (ADR-043 D6) are the profile's alone: the central and position-override
    /// layers carry none of them (<see cref="PositionOverrideConfigs.ApplyOverride"/>), so each member is
    /// the profile's value and a NULL column leaves it null ("not set"). No calculation reads them yet;
    /// from here they reach every resolved configuration, and so every month's frozen proof.
    ///
    /// <para>Mapping (single source of truth — schema column → AgreementRuleConfig field):</para>
    /// <list type="bullet">
    ///   <item><description><c>weekly_norm_hours</c> → <see cref="AgreementRuleConfig.WeeklyNormHours"/></description></item>
    ///   <item><description><c>max_flex_balance</c> → <see cref="AgreementRuleConfig.MaxFlexBalance"/></description></item>
    ///   <item><description><c>max_overtime_hours_per_period</c> → <see cref="AgreementRuleConfig.MaxOvertimeHoursPerPeriod"/></description></item>
    ///   <item><description><c>overtime_requires_pre_approval</c> → <see cref="AgreementRuleConfig.OvertimeRequiresPreApproval"/></description></item>
    ///   <item><description><c>flex_settlement_period</c> → <see cref="AgreementRuleConfig.FlexSettlementPeriod"/></description></item>
    ///   <item><description><c>flex_cap_test_period</c> → <see cref="AgreementRuleConfig.FlexCapTestPeriod"/></description></item>
    ///   <item><description><c>flex_plus_cap_hours</c> → <see cref="AgreementRuleConfig.FlexPlusCapHours"/></description></item>
    ///   <item><description><c>flex_minus_cap_hours</c> → <see cref="AgreementRuleConfig.FlexMinusCapHours"/></description></item>
    ///   <item><description><c>flex_daily_credit_cap_hours</c> → <see cref="AgreementRuleConfig.FlexDailyCreditCapHours"/></description></item>
    ///   <item><description><c>flex_above_cap_action</c> → <see cref="AgreementRuleConfig.FlexAboveCapAction"/></description></item>
    ///   <item><description><c>flex_leaving_action</c> → <see cref="AgreementRuleConfig.FlexLeavingAction"/></description></item>
    ///   <item><description>the ten <c>office_hours_{mon..fri}_{start,end}</c> → <see cref="AgreementRuleConfig.OfficeHours"/>
    ///     (<see cref="OfficeHoursWindows"/>)</description></item>
    ///   <item><description><c>paid_absence_credit_basis</c> → <see cref="AgreementRuleConfig.PaidAbsenceCreditBasis"/></description></item>
    /// </list>
    /// </summary>
    private AgreementRuleConfig ApplyProfileOverlay(
        AgreementRuleConfig baseConfig, LocalAgreementProfile profile, string orgId)
    {
        var weeklyNormHours = baseConfig.WeeklyNormHours;
        var maxFlexBalance = baseConfig.MaxFlexBalance;
        var maxOvertimeHoursPerPeriod = baseConfig.MaxOvertimeHoursPerPeriod;
        var overtimeRequiresPreApproval = baseConfig.OvertimeRequiresPreApproval;

        if (profile.WeeklyNormHours is { } wnh)
        {
            weeklyNormHours = wnh;
            _logger.LogInformation(
                "Local profile override applied: WeeklyNormHours = {Value} for org {OrgId} (profile {ProfileId})",
                wnh, orgId, profile.ProfileId);
        }
        if (profile.MaxFlexBalance is { } mfb)
        {
            maxFlexBalance = mfb;
            _logger.LogInformation(
                "Local profile override applied: MaxFlexBalance = {Value} for org {OrgId} (profile {ProfileId})",
                mfb, orgId, profile.ProfileId);
        }
        if (profile.MaxOvertimeHoursPerPeriod is { } mot)
        {
            maxOvertimeHoursPerPeriod = mot;
            _logger.LogInformation(
                "Local profile override applied: MaxOvertimeHoursPerPeriod = {Value} for org {OrgId} (profile {ProfileId})",
                mot, orgId, profile.ProfileId);
        }
        if (profile.OvertimeRequiresPreApproval is { } orpa)
        {
            overtimeRequiresPreApproval = orpa;
            _logger.LogInformation(
                "Local profile override applied: OvertimeRequiresPreApproval = {Value} for org {OrgId} (profile {ProfileId})",
                orpa, orgId, profile.ProfileId);
        }

        return new AgreementRuleConfig
        {
            AgreementCode = baseConfig.AgreementCode,
            OkVersion = baseConfig.OkVersion,
            WeeklyNormHours = weeklyNormHours,
            HasOvertime = baseConfig.HasOvertime,
            HasMerarbejde = baseConfig.HasMerarbejde,
            MaxFlexBalance = maxFlexBalance,
            EveningSupplementEnabled = baseConfig.EveningSupplementEnabled,
            NightSupplementEnabled = baseConfig.NightSupplementEnabled,
            WeekendSupplementEnabled = baseConfig.WeekendSupplementEnabled,
            HolidaySupplementEnabled = baseConfig.HolidaySupplementEnabled,
            EveningStart = baseConfig.EveningStart,
            EveningEnd = baseConfig.EveningEnd,
            NightStart = baseConfig.NightStart,
            NightEnd = baseConfig.NightEnd,
            EveningRate = baseConfig.EveningRate,
            NightRate = baseConfig.NightRate,
            WeekendSaturdayRate = baseConfig.WeekendSaturdayRate,
            WeekendSundayRate = baseConfig.WeekendSundayRate,
            HolidayRate = baseConfig.HolidayRate,
            OvertimeThreshold50 = baseConfig.OvertimeThreshold50,
            OvertimeThreshold100 = baseConfig.OvertimeThreshold100,
            OnCallDutyEnabled = baseConfig.OnCallDutyEnabled,
            OnCallDutyRate = baseConfig.OnCallDutyRate,
            CallInWorkEnabled = baseConfig.CallInWorkEnabled,
            CallInMinimumHours = baseConfig.CallInMinimumHours,
            CallInRate = baseConfig.CallInRate,
            TravelTimeEnabled = baseConfig.TravelTimeEnabled,
            WorkingTravelRate = baseConfig.WorkingTravelRate,
            NonWorkingTravelRate = baseConfig.NonWorkingTravelRate,
            NormPeriodWeeks = baseConfig.NormPeriodWeeks,
            NormModel = baseConfig.NormModel,
            AnnualNormHours = baseConfig.AnnualNormHours,
            MaxDailyHours = baseConfig.MaxDailyHours,
            MinimumRestHours = baseConfig.MinimumRestHours,
            RestPeriodDerogationAllowed = baseConfig.RestPeriodDerogationAllowed,
            WeeklyMaxHoursReferencePeriod = baseConfig.WeeklyMaxHoursReferencePeriod,
            VoluntaryUnsocialHoursAllowed = baseConfig.VoluntaryUnsocialHoursAllowed,
            DefaultCompensationModel = baseConfig.DefaultCompensationModel,
            EmployeeCompensationChoice = baseConfig.EmployeeCompensationChoice,
            MaxOvertimeHoursPerPeriod = maxOvertimeHoursPerPeriod,
            OvertimeRequiresPreApproval = overtimeRequiresPreApproval,
            FlexSettlementPeriod = profile.FlexSettlementPeriod,
            FlexCapTestPeriod = profile.FlexCapTestPeriod,
            FlexPlusCapHours = profile.FlexPlusCapHours,
            FlexMinusCapHours = profile.FlexMinusCapHours,
            FlexDailyCreditCapHours = profile.FlexDailyCreditCapHours,
            FlexAboveCapAction = profile.FlexAboveCapAction,
            FlexLeavingAction = profile.FlexLeavingAction,
            OfficeHours = OfficeHoursWindows(profile),
            PaidAbsenceCreditBasis = profile.PaidAbsenceCreditBasis,
        };
    }

    /// <summary>
    /// The profile's office hours as weekday windows: one per weekday, Monday to Friday in that order, whose
    /// start and end are both set (the table's CHECKs allow both or neither, start before end); null when no
    /// weekday has one, which <see cref="AgreementRuleConfig.OfficeHours"/> reads as "no office hours set".
    /// </summary>
    private static IReadOnlyList<OfficeHoursWindow>? OfficeHoursWindows(LocalAgreementProfile profile)
    {
        var windows = new List<OfficeHoursWindow>(5);
        Add(DayOfWeek.Monday, profile.OfficeHoursMonStart, profile.OfficeHoursMonEnd);
        Add(DayOfWeek.Tuesday, profile.OfficeHoursTueStart, profile.OfficeHoursTueEnd);
        Add(DayOfWeek.Wednesday, profile.OfficeHoursWedStart, profile.OfficeHoursWedEnd);
        Add(DayOfWeek.Thursday, profile.OfficeHoursThuStart, profile.OfficeHoursThuEnd);
        Add(DayOfWeek.Friday, profile.OfficeHoursFriStart, profile.OfficeHoursFriEnd);
        return windows.Count == 0 ? null : windows;

        void Add(DayOfWeek day, TimeOnly? start, TimeOnly? end)
        {
            if (start is { } s && end is { } e)
                windows.Add(new OfficeHoursWindow(day, s, e));
        }
    }
}

/// <summary>
/// A read of the agreement configuration failed with a database error (P-13): the lookup refuses rather
/// than substitute a compiled value. The original exception is <see cref="Exception.InnerException"/>. The
/// Backend answers it with a fixed 503 (<c>ConfigLookupRefusalMiddleware</c>); payroll with its own 503
/// (wave-5 batch-C ruling 12).
/// </summary>
public sealed class ConfigLookupUnavailableException : Exception
{
    public ConfigLookupUnavailableException(string layer, Exception innerException)
        : base($"The {layer} read failed; the agreement configuration is unavailable.", innerException)
    {
        Layer = layer;
    }

    /// <summary>The layer whose read failed (server log only).</summary>
    public string Layer { get; }
}

/// <summary>
/// No published central version of (<see cref="AgreementCode"/>, <see cref="OkVersion"/>) is in force on
/// <see cref="Day"/> (P-13): refused by name, never answered with a compiled value. The members serve the
/// server log only; no response body carries them (ADR-040 D7). The Backend answers it with a fixed named
/// 500 (<c>config_not_in_force</c>, <c>ConfigLookupRefusalMiddleware</c>), except in two ruled places: on the day
/// after a Skema month, where it serves no minimum rest (ruling 17), and on a weekday no dated record covers in
/// the month's expected hours, where the day reads its key's month-end configuration or counts 0.00 h (the T14b
/// stack's 5a ruling T2). Payroll answers it with its own 422 (wave-5 batch-C ruling 12).
/// </summary>
public sealed class NoConfigInForceException : Exception
{
    public NoConfigInForceException(string agreementCode, string okVersion, DateOnly day)
        : base($"No published agreement configuration of {agreementCode}/{okVersion} is in force on {day:yyyy-MM-dd}.")
    {
        AgreementCode = agreementCode;
        OkVersion = okVersion;
        Day = day;
    }

    public string AgreementCode { get; }

    public string OkVersion { get; }

    public DateOnly Day { get; }
}
