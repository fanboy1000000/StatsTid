using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Regression.Approval;
using StatsTid.Tests.Regression.Contracts;
using Xunit;

namespace StatsTid.Tests.Regression.Balance;

/// <summary>
/// S155 TASK-15507-T, A-5: counting absence does not bring back one settings read per day on the yearly overview.
///
/// <para>
/// The agreement configuration lookup and the dated employment-record resolver are wrapped to count calls (the
/// method of <c>ScreenNoRecordRosterOrderTests</c>). The year 2026 of one person has three unchanged stretches of
/// configuration: HK/OK24 January to March, HK/OK26 from 1 April, AC/OK26 from 15 June.
/// </para>
///
/// <para>
/// <b>Upper limits.</b> Today's code (c50530d1) makes, read from the code: one configuration lookup per stretch
/// (3), the request's stretches carrying it across months; and one dated-record read per working day of the year
/// for <c>normHours</c> (254 working days in 2026) plus one for today's weekly norm. The limits are today's figures
/// plus one configuration lookup per stretch (6), and no further record reads (255). A configuration read per day
/// gives some 250, a record read per working day in the new reader some 509.
/// </para>
/// Docker-gated: CI-pending.
/// </summary>
[Trait("Category", "Docker")]
[Collection("SendCommandMatrix")]
public sealed class YearOverviewDifferenceReadsTests : YearOverviewDifferenceBase
{
    private const int Stretches = 3;
    private const int ConfigReadsToday = 3;

    public YearOverviewDifferenceReadsTests(SendCommandMatrixFixture fx) : base(fx) { }

    /// <summary>
    /// A year with absence on 60 working days makes no more reads than the fixed limits, and no more
    /// configuration reads than a year with absence on one day.
    /// <para><b>Mutation M24</b> (the configuration read per day) exceeds the configuration limit; a dated-record
    /// read per working day in the new reader exceeds the record limit.</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task AbsenceOnSixtyDays_ReadsStayWithinTheFixedLimits()
    {
        var counts = new ReadCounts();
        var host = HostAt().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IAgreementConfigLookup>(sp =>
                new CountingLookup(sp.GetRequiredService<ConfigResolutionService>(), counts));
            services.AddSingleton<IEmploymentProfileResolver>(sp =>
                new CountingResolver(ActivatorUtilities.CreateInstance<EmploymentProfileResolver>(sp), counts));
        }));
        _ = host.CreateClient();

        var workingDays = Enumerable.Range(0, 365).Select(i => D(1, 1).AddDays(i))
            .Where(DanishCalendar.IsWorkingDay).ToList();
        Assert.Equal(254, workingDays.Count); // the premise of the record limit

        const string many = "t15507_reads60";
        const string one = "t15507_reads1";
        var manyOrg = await SeedAgreementChangeAsync(many);
        var oneOrg = await SeedAgreementChangeAsync(one);
        foreach (var day in workingDays.Take(60))
            await InsertAbsenceAsync(many, day, "VACATION", 7.4m);
        await InsertAbsenceAsync(one, workingDays[0], "VACATION", 7.4m);

        var oneDay = await ReadYearAsync(host, one, oneOrg, counts);
        var sixtyDays = await ReadYearAsync(host, many, manyOrg, counts);

        Assert.True(sixtyDays.Config <= ConfigReadsToday + Stretches,
            $"{sixtyDays.Config} configuration reads for the year, limit {ConfigReadsToday + Stretches}");
        Assert.True(sixtyDays.Records <= workingDays.Count + 1,
            $"{sixtyDays.Records} dated-record reads for the year, limit {workingDays.Count + 1}");
        Assert.True(sixtyDays.Config <= oneDay.Config,
            $"{sixtyDays.Config} configuration reads with absence on 60 days, {oneDay.Config} with one day");
    }

    private static async Task<(int Config, int Records)> ReadYearAsync(
        WebApplicationFactory<Program> host, string emp, string org, ReadCounts counts)
    {
        using var client = S120ContractAssert.EmployeeClient(host, emp, org);
        counts.Config = 0;
        counts.Records = 0;
        await MonthsAsync(client, emp);
        return (counts.Config, counts.Records);
    }

    private sealed class ReadCounts
    {
        public int Config;
        public int Records;
    }

    private sealed class CountingLookup(IAgreementConfigLookup inner, ReadCounts counts) : IAgreementConfigLookup
    {
        public Task<AgreementRuleConfig> ResolveAsync(
            string orgId, string agreementCode, string okVersion, string? position, DateOnly asOf, CancellationToken ct = default)
        {
            Interlocked.Increment(ref counts.Config);
            return inner.ResolveAsync(orgId, agreementCode, okVersion, position, asOf, ct);
        }

        public Task<AgreementRuleConfig> ResolveCentralAsync(
            string agreementCode, string okVersion, DateOnly asOf, CancellationToken ct = default)
        {
            Interlocked.Increment(ref counts.Config);
            return inner.ResolveCentralAsync(agreementCode, okVersion, asOf, ct);
        }
    }

    private sealed class CountingResolver(IEmploymentProfileResolver inner, ReadCounts counts) : IEmploymentProfileResolver
    {
        public Task<EmploymentProfile?> GetByEmployeeIdAtAsync(
            string employeeId, DateOnly asOfDate, CancellationToken ct = default)
        {
            Interlocked.Increment(ref counts.Records);
            return inner.GetByEmployeeIdAtAsync(employeeId, asOfDate, ct);
        }
    }
}
