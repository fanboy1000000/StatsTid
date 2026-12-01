using Microsoft.AspNetCore.Http;
using Npgsql;
using StatsTid.Backend.Api.Services;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S150 TASK-15003-T (R14, R19, R20, R24; AC-0.4, M-44, M-46) — a vacation booking's use is re-derived inside the
/// saving transaction from the configuration that transaction sees, never from a figure another connection read
/// or the request kept from before.
///
/// <para><b>Plain language.</b> When a Skema save, or an HR change of someone's working hours, re-counts a
/// vacation day, it must read the agreement's weekly hours the way the writing transaction sees them: through
/// that transaction's own connection. A read on another connection can miss a configuration the transaction wrote
/// or waited for, and a figure the request cached earlier can be older than that wait. Here the agreement says 35 h
/// a week to the transaction (day = 7.0 h) and 37 h to anyone else (day = 7.4 h). A 3.7 h vacation booking on
/// Wednesday 10 June 2026 is then 3.7 / 7.0 = <b>0.5286</b> days; read from the wrong place it would be
/// 3.7 / 7.4 = 0.5000. Both figures are worked by hand from the day allocation (r3.1 REF:148), never from a run.</para>
///
/// <para><b>Seam.</b> The real <see cref="DailyNormCalculator"/> and <see cref="ConsumptionCalculator"/> over a
/// fake lookup that implements both the pooled and the transactional interface and counts every call of each. The
/// transactional entry passes its connection and transaction through unchecked (the fake ignores them), so the
/// facts drive it with <c>null!</c>: no database. Facts 1 and 2 also assert that the entry made no pooled read of
/// its own (R24).</para>
///
/// <para><b>Kind N</b> (the transactional entry and the interface are new in S150). Proved red by named
/// mutations (never a revert; a compile error is not red): M-44 (the entry resolves through the pooled lookup
/// instead of <c>(conn, tx)</c>) turns <see cref="TransactionalDerivation_UsesTransactionConfig"/> red;
/// M-46 (the entry uses the request's stretch set instead of a call-local one) turns
/// <see cref="TransactionalDerivation_IgnoresRequestStretchCache"/> red and no other fact.</para>
/// </summary>
public sealed class TransactionalDerivationTests
{
    private static readonly DateOnly Wed10 = new(2026, 6, 10); // a Wednesday, OK26 side of the 1 April cutover

    private static readonly EmploymentProfile Profile = new()
    {
        EmployeeId = "EMP-S150",
        AgreementCode = "HK",
        OkVersion = "OK26",
        EmploymentCategory = "Standard",
        PartTimeFraction = 1.0m,
        OrgId = "STY01",
    };

    private static IReadOnlyList<QuotaUseRow> ThreePointSevenHoursVacation() =>
        [new QuotaUseRow(Guid.Parse("00000000-0000-0000-0000-000000000001"), "VACATION", 3.7m, RecordedUse: null)];

    private static ConsumptionCalculator Build(TwoReadsLookup lookup) =>
        new(new DailyNormCalculator(new NoProfileResolver(), lookup), new NoProfileResolver());

    /// <summary>
    /// Kind N (<see cref="ConsumptionCalculator.DeriveUseAsync"/> over <see cref="DailyNormCalculator"/>'s
    /// transactional entry). The transactional read says 35 h, the pooled read 37 h: 3.7 / 7.0 = 0.5286, one
    /// transactional read and no pooled read at all. Red conditions: M-44 (the entry reads through the pool)
    /// gives 3.7 / 7.4 = 0.5, the pooled-read count moves off 0 and the transactional one off 1.
    /// </summary>
    [Fact]
    public async Task TransactionalDerivation_UsesTransactionConfig()
    {
        var lookup = new TwoReadsLookup();
        var calculator = Build(lookup);

        var uses = await calculator.DeriveUseAsync(
            null!, null!, Profile, Wed10, "STY01", worked: 0m, ThreePointSevenHoursVacation());

        Assert.Multiple(
            () => Assert.Equal([0.5286m], uses.ToArray()),
            () => Assert.Equal(0, lookup.PoolReads),
            () => Assert.Equal(1, lookup.TransactionalReads));
    }

    /// <summary>
    /// Kind N (the call-local stretch set, R14/R20). The request already holds the day's configuration from a
    /// pooled read (37 h, day 7.40; asserted as the premise, one pooled read). The transactional entry must not
    /// reuse it: 3.7 / 7.0 = 0.5286, one transactional read, and no further pooled read (the count stays at the
    /// premise's one). The calculator is built with an HTTP context, so the request's stretch set is live
    /// (<see cref="ComputeMonthNormMemoBoundTests"/>' seam). Red conditions: M-46 (the entry takes the request's
    /// stretch set) finds the 37 h stretch covering the day, answers 3.7 / 7.4 = 0.5 and makes no transactional
    /// read. M-44 turns it red too (it answers from the pool), so the fact is M-46's own red only among the
    /// request-cache mutations: <see cref="TransactionalDerivation_UsesTransactionConfig"/> stays green under M-46.
    /// </summary>
    [Fact]
    public async Task TransactionalDerivation_IgnoresRequestStretchCache()
    {
        var lookup = new TwoReadsLookup();
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        var dailyNorm = new DailyNormCalculator(new NoProfileResolver(), lookup, httpContextAccessor: accessor);

        // The request reads Wednesday 10 June on the pool: 37 h / 5 = 7.40, and that stretch stays in the request.
        var pooledNorm = await dailyNorm.ComputeNormForProfileAsync(Profile, Wed10, "STY01");
        Assert.Equal(7.40m, pooledNorm);
        Assert.Equal(1, lookup.PoolReads);

        // The same calculator instance filled the request's cache, so the derivation goes through it.
        var uses = await new ConsumptionCalculator(dailyNorm, new NoProfileResolver()).DeriveUseAsync(
            null!, null!, Profile, Wed10, "STY01", worked: 0m, ThreePointSevenHoursVacation());

        Assert.Multiple(
            () => Assert.Equal([0.5286m], uses.ToArray()),
            () => Assert.Equal(1, lookup.PoolReads),
            () => Assert.Equal(1, lookup.TransactionalReads));
    }

    /// <summary>Answers 37 h on the pooled path and 35 h on the transactional path, counting each.</summary>
    private sealed class TwoReadsLookup : IAgreementConfigLookup, IAgreementConfigTransactionalLookup
    {
        public int PoolReads { get; private set; }
        public int TransactionalReads { get; private set; }

        public Task<AgreementRuleConfig> ResolveAsync(
            string orgId, string agreementCode, string okVersion, string? position, DateOnly asOf,
            CancellationToken ct = default)
        {
            PoolReads++;
            return Task.FromResult(Config(agreementCode, okVersion, 37m));
        }

        public Task<AgreementRuleConfig> ResolveCentralAsync(
            string agreementCode, string okVersion, DateOnly asOf, CancellationToken ct = default)
        {
            PoolReads++;
            return Task.FromResult(Config(agreementCode, okVersion, 37m));
        }

        public Task<AgreementRuleConfig> ResolveAsync(
            NpgsqlConnection conn, NpgsqlTransaction tx,
            string orgId, string agreementCode, string okVersion, string? position, DateOnly asOf,
            CancellationToken ct = default)
        {
            TransactionalReads++;
            return Task.FromResult(Config(agreementCode, okVersion, 35m));
        }

        private static AgreementRuleConfig Config(string agreementCode, string okVersion, decimal weeklyNorm) => new()
        {
            AgreementCode = agreementCode,
            OkVersion = okVersion,
            WeeklyNormHours = weeklyNorm,
            HasOvertime = false,
            HasMerarbejde = false,
            MaxFlexBalance = 0m,
            EveningSupplementEnabled = false,
            NightSupplementEnabled = false,
            WeekendSupplementEnabled = false,
            HolidaySupplementEnabled = false,
        };
    }

    private sealed class NoProfileResolver : IEmploymentProfileResolver
    {
        public Task<EmploymentProfile?> GetByEmployeeIdAtAsync(string employeeId, DateOnly asOfDate, CancellationToken ct = default) =>
            Task.FromResult<EmploymentProfile?>(null);
    }
}
