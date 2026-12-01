using Npgsql;
using StatsTid.Backend.Api.Services;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S150 TASK-15003-T (R-5a-7; REF:132 item 7; S145 Q2 = A) — an academic's day is the engine's figure on every Backend entry.
///
/// <para><b>Plain language.</b> An academic (annual-activity) employee has no per-weekday norm in the agreement, so the
/// system plans their day as 37 h x fraction / 5, at 2 decimals, half to even, which is how the Rule Engine plans it for pay.
/// At fraction 0.325 that is 2.405, which rounds to <b>2.40</b> (half to even), not 2.41. The Backend's vacation counter, its
/// day bound and the full-day guard must all read that same figure, so that 1.20 h counts 1.20 ÷ 2.40 = 0.5000 days and the
/// advisory check before the save equals the count recorded in it. At fraction 0.335 the day is 2.479, which is 2.48, and
/// 1.24 h counts 1.24 ÷ 2.48 = 0.5000 on both the advisory and the recorded figure (a raw 2.479 gave 0.5002).</para>
///
/// <para><b>Seam.</b> The real <see cref="ConsumptionCalculator"/> over a lookup whose agreement is ANNUAL_ACTIVITY (37 h) and a
/// resolver that returns the employee's profile; the transactional entries get <c>null!</c> connection and transaction (the fake
/// ignores them). Expected values: <see cref="DayNorm.ForWeekday"/> and hand arithmetic, never the calculator's output.</para>
///
/// <para><b>Kind N</b> (<c>AcademicDayHours</c> is new). Red by the task-local mutation <c>15003-T/M-7</c> (the academic day is
/// <c>7.4 x fraction</c> unrounded again, the pre-fix figure 2.405): the 0.325 fact turns red, with all four entries.</para>
/// </summary>
public sealed class AcademicDayParityTests
{
    private static readonly DateOnly Wed10 = new(2026, 6, 10);

    private static EmploymentProfile Academic(decimal fraction) => new()
    {
        EmployeeId = "EMP-AC",
        AgreementCode = "AC",
        OkVersion = "OK26",
        EmploymentCategory = "Standard",
        PartTimeFraction = fraction,
        OrgId = "STY01",
    };

    private static ConsumptionCalculator Build(EmploymentProfile profile)
    {
        var resolver = new FixedProfileResolver(profile);
        var lookup = new AnnualActivityLookup();
        return new ConsumptionCalculator(new DailyNormCalculator(resolver, lookup), resolver);
    }

    /// <summary>
    /// Kind N. At fraction 0.325 every Backend entry gives 2.40, which equals <c>DayNorm.ForWeekday(37, 0.325)</c> (the
    /// engine's day): the resolver path and the in-hand profile path, each on the pooled and on the transactional read. Then 1.20 h
    /// on that day counts 1.20 ÷ 2.40 = 0.5000. Red conditions: the unrounded 7.4 x 0.325 = 2.405 on any entry (the fact names it).
    /// </summary>
    [Fact]
    public async Task AcademicDay_AtMidpointFraction_IsTheEnginesFigure_OnEveryBackendEntry()
    {
        var profile = Academic(0.325m);
        var calculator = Build(profile);

        var engine = DayNorm.ForWeekday(37m, 0.325m);
        var viaResolver = await calculator.FullDayHoursAsync("EMP-AC", Wed10, "STY01");
        var viaProfile = await calculator.FullDayHoursForProfileAsync(profile, Wed10, "STY01");
        var viaResolverTx = await calculator.FullDayHoursAsync(null!, null!, "EMP-AC", Wed10, "STY01");
        var viaProfileTx = await calculator.FullDayHoursForProfileAsync(null!, null!, profile, Wed10, "STY01");
        var uses = await calculator.DeriveUseAsync(
            null!, null!, profile, Wed10, "STY01", worked: 0m,
            [new QuotaUseRow(Guid.Parse("00000000-0000-0000-0000-000000000001"), "VACATION", 1.20m, RecordedUse: null)]);

        Assert.Multiple(
            () => Assert.Equal(2.40m, engine),
            () => Assert.Equal(2.40m, viaResolver),
            () => Assert.Equal(2.40m, viaProfile),
            () => Assert.Equal(2.40m, viaResolverTx),
            () => Assert.Equal(2.40m, viaProfileTx),
            () => Assert.Equal([0.5000m], uses.ToArray()));
    }

    /// <summary>
    /// Kind N. At fraction 0.335 the academic day is 2.48 (2.479, no midpoint) and 1.24 h counts 0.5000 on the advisory figure
    /// (<see cref="ConsumptionCalculator.ComputeAsync(string, IReadOnlyList{ValueTuple{DateOnly, decimal}}, string, CancellationToken, IReadOnlySet{int})"/>,
    /// the pre-lock check) and on the recorded derivation alike: 1.24 ÷ 2.48. Red conditions: a raw 2.479 divisor gives the advisory
    /// 0.5002 against the recorded 0.5000.
    /// </summary>
    [Fact]
    public async Task AcademicDay_At0335_AdvisoryEqualsRecorded_PointFiveThousand()
    {
        var profile = Academic(0.335m);
        var calculator = Build(profile);

        var advisory = await calculator.ComputeAsync("EMP-AC", [(Wed10, 1.24m)], "STY01");
        var recorded = await calculator.DeriveUseAsync(
            null!, null!, profile, Wed10, "STY01", worked: 0m,
            [new QuotaUseRow(Guid.Parse("00000000-0000-0000-0000-000000000001"), "VACATION", 1.24m, RecordedUse: null)]);

        Assert.Multiple(
            () => Assert.Equal(2.48m, advisory.Single().FullDayHours),
            () => Assert.Equal(0.5000m, advisory.Single().Feriedage),
            () => Assert.Equal([0.5000m], recorded.ToArray()));
    }

    private sealed class FixedProfileResolver(EmploymentProfile profile) : IEmploymentProfileResolver
    {
        public Task<EmploymentProfile?> GetByEmployeeIdAtAsync(string employeeId, DateOnly asOfDate, CancellationToken ct = default) =>
            Task.FromResult<EmploymentProfile?>(profile);
    }

    /// <summary>An ANNUAL_ACTIVITY agreement of 37 h on both the pooled and the transactional path.</summary>
    private sealed class AnnualActivityLookup : IAgreementConfigLookup, IAgreementConfigTransactionalLookup
    {
        public Task<AgreementRuleConfig> ResolveAsync(
            string orgId, string agreementCode, string okVersion, string? position, DateOnly asOf, CancellationToken ct = default) =>
            Task.FromResult(Config(agreementCode, okVersion));

        public Task<AgreementRuleConfig> ResolveCentralAsync(
            string agreementCode, string okVersion, DateOnly asOf, CancellationToken ct = default) =>
            Task.FromResult(Config(agreementCode, okVersion));

        public Task<AgreementRuleConfig> ResolveAsync(
            NpgsqlConnection conn, NpgsqlTransaction tx, string orgId, string agreementCode, string okVersion,
            string? position, DateOnly asOf, CancellationToken ct = default) =>
            Task.FromResult(Config(agreementCode, okVersion));

        private static AgreementRuleConfig Config(string agreementCode, string okVersion) => new()
        {
            AgreementCode = agreementCode,
            OkVersion = okVersion,
            WeeklyNormHours = 37m,
            NormModel = NormModel.ANNUAL_ACTIVITY,
            HasOvertime = false,
            HasMerarbejde = false,
            MaxFlexBalance = 0m,
            EveningSupplementEnabled = false,
            NightSupplementEnabled = false,
            WeekendSupplementEnabled = false,
            HolidaySupplementEnabled = false,
        };
    }
}
