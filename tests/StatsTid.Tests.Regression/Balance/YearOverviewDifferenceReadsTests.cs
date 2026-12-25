using System.Collections.Concurrent;
using System.Diagnostics;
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
using Xunit.Abstractions;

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
/// <b>Upper limits.</b> Today's code (c50530d1) makes one configuration lookup per stretch (3), the request's
/// stretches carrying it across months; and, measured, 256 dated-record reads (254 working days in 2026 for
/// <c>normHours</c> and two for the request itself). The limits are today's figures plus one configuration lookup
/// per stretch (6), and no further record reads (256). A configuration read per day gives some 250, a record read
/// per working day in the new reader some 510.
/// </para>
///
/// <para>
/// <b>Database commands.</b> A read by another route than those two interfaces (a repository, the dated-record
/// timeline) shows here. The count is Npgsql's own command activities (source "Npgsql") that carry the trace id the
/// test sends as <c>traceparent</c>, so other hosts and background services are not counted.
/// </para>
///
/// <para>
/// <b>How to measure <see cref="DbCommandLimit"/>.</b> Run this class on the finished server code:
/// <c>dotnet test tests/StatsTid.Tests.Regression --filter FullyQualifiedName~YearOverviewDifferenceReadsTests
/// --logger "console;verbosity=detailed"</c>. The line "database commands: one day N, sixty days M" is written to
/// the output and repeated in the failure text. Set the constant to M.
/// </para>
/// Docker-gated: CI-pending.
/// </summary>
[Trait("Category", "Docker")]
[Collection("SendCommandMatrix")]
public sealed class YearOverviewDifferenceReadsTests : YearOverviewDifferenceBase
{
    private const int Stretches = 3;
    private const int ConfigReadsToday = 3;
    private const int RecordReadsToday = 256;

    /// <summary>Measured: 681 with absence on one day and on sixty. One of them looks for vacation debts.</summary>
    private const int DbCommandLimit = 681;

    /// <summary>Far below what the page needs: only a counter that hears nothing stays under it.</summary>
    private const int DbCommandFloor = 10;

    private readonly ITestOutputHelper _output;

    public YearOverviewDifferenceReadsTests(SendCommandMatrixFixture fx, ITestOutputHelper output) : base(fx) => _output = output;

    /// <summary>
    /// A year with absence on 60 working days makes no more reads than the fixed limits, and no more
    /// configuration reads or database commands than a year with absence on one day.
    /// <para><b>Mutation M24</b> (the configuration read per day) exceeds the configuration limit; a dated-record
    /// read per working day in the new reader exceeds the record limit; <c>DatedRecordTimeline.ReadAsync</c> or any
    /// statement moved inside the daily loop exceeds the command limit.</para>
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

        using var commands = new CommandCounter();
        await ReadYearAsync(host, one, oneOrg, counts, commands); // first-use work of the host is not counted
        var oneDay = await ReadYearAsync(host, one, oneOrg, counts, commands);
        var sixtyDays = await ReadYearAsync(host, many, manyOrg, counts, commands);
        var measured = $"database commands: one day {oneDay.Db}, sixty days {sixtyDays.Db}";
        _output.WriteLine(measured);

        Assert.True(sixtyDays.Config <= ConfigReadsToday + Stretches,
            $"{sixtyDays.Config} configuration reads for the year, limit {ConfigReadsToday + Stretches}");
        Assert.True(oneDay.Config >= Stretches && sixtyDays.Config >= Stretches,
            $"{oneDay.Config} and {sixtyDays.Config} configuration reads counted; fewer than one per stretch ({Stretches}) means the counter hears nothing");
        Assert.True(sixtyDays.Records <= RecordReadsToday,
            $"{sixtyDays.Records} dated-record reads for the year, limit {RecordReadsToday}");
        Assert.True(sixtyDays.Config <= oneDay.Config,
            $"{sixtyDays.Config} configuration reads with absence on 60 days, {oneDay.Config} with one day");
        Assert.True(oneDay.Db >= DbCommandFloor, $"the command counter hears nothing; {measured}");
        Assert.True(sixtyDays.Db <= oneDay.Db, $"absence on 60 days costs more commands than one day; {measured}");
        Assert.True(sixtyDays.Db <= DbCommandLimit, $"over the limit {DbCommandLimit}; {measured}");
    }

    private static async Task<(int Config, int Records, int Db)> ReadYearAsync(
        WebApplicationFactory<Program> host, string emp, string org, ReadCounts counts, CommandCounter commands)
    {
        using var client = S120ContractAssert.EmployeeClient(host, emp, org);
        counts.Config = 0;
        counts.Records = 0;
        var trace = ActivityTraceId.CreateRandom();
        client.DefaultRequestHeaders.Add("traceparent", $"00-{trace}-{ActivitySpanId.CreateRandom()}-01");
        await MonthsAsync(client, emp);
        return (counts.Config, counts.Records, commands.Of(trace));
    }

    /// <summary>Npgsql's command activities, by trace id. The hosting source is listened to as well, so that the
    /// request has an activity of its own that takes the trace id from <c>traceparent</c>.</summary>
    private sealed class CommandCounter : IDisposable
    {
        private readonly ConcurrentQueue<ActivityTraceId> _commands = new();
        private readonly ActivityListener _listener;

        public CommandCounter()
        {
            _listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name is "Npgsql" or "Microsoft.AspNetCore",
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped = activity =>
                {
                    // A command carries its text; a physical connection open does not.
                    if (activity.Source.Name == "Npgsql"
                        && (activity.GetTagItem("db.query.text") ?? activity.GetTagItem("db.statement")) is not null)
                        _commands.Enqueue(activity.TraceId);
                },
            };
            ActivitySource.AddActivityListener(_listener);
        }

        public int Of(ActivityTraceId trace) => _commands.Count(id => id == trace);

        public void Dispose() => _listener.Dispose();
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
