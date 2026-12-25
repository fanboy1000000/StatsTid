using System.Diagnostics;
using StatsTid.Tests.Regression.HrFollowUp;
using Xunit.Abstractions;
using static StatsTid.Tests.Regression.HrFollowUp.VacationDebtWorld;

namespace StatsTid.Tests.Regression.Performance;

/// <summary>
/// TASK-15706, the speed of HR's debt list (the tile and the list are one call). <b>Size:</b> one organisation
/// with 2,000 people, one finished vacation year each, all with vacation taken, 20 of them with a debt
/// (25 earned, 27 taken: 2 owed; the others took 10). <b>Limit:</b> the median of five reads after a warm-up
/// is at most 2 seconds. The figure is printed for the performance register (F17).
/// <para><b>Red:</b> the list is wrong or slower than 2 s. Red on the base: the route does not exist.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class VacationDebtTimingTests : IClassFixture<VacationDebtWorld>
{
    private const int People = 2000;
    private const int Debtors = 20;
    private const int LimitMs = 2000;
    private const string Org = "VDPERF";

    private readonly VacationDebtWorld _w;
    private readonly ITestOutputHelper _output;

    public VacationDebtTimingTests(VacationDebtWorld w, ITestOutputHelper output)
    {
        _w = w;
        _output = output;
    }

    [Fact]
    public async Task DebtList_2000People_MedianOfFiveReads_AtMost2Seconds()
    {
        var host = _w.At(Noon(2026, 10, 12));
        await SeedAsync();
        using var hr = Hr(host, Org);

        var warmUp = await ListAsync(hr);
        Assert.Equal(Debtors, warmUp.GetProperty("items").GetArrayLength());
        Assert.Equal(0, warmUp.GetProperty("cannotCompute").GetArrayLength());
        Assert.All(warmUp.GetProperty("items").EnumerateArray().ToList(), i => Assert.Equal(2m, Number(i, "daysOwed")));

        var reads = new long[5];
        for (var i = 0; i < reads.Length; i++)
        {
            var watch = Stopwatch.StartNew();
            await ListAsync(hr);
            reads[i] = watch.ElapsedMilliseconds;
        }

        var median = reads.Order().ElementAt(2);
        _output.WriteLine($"VACATIONDEBT-TIMING people={People} reads_ms=[{string.Join(",", reads)}] median_ms={median}");
        Assert.True(median <= LimitMs, $"median {median} ms is over {LimitMs} ms (reads: {string.Join(",", reads)})");
    }

    private async Task SeedAsync()
    {
        await _w.ExecAsync(
            """
            INSERT INTO organizations (org_id, org_name, org_type, parent_org_id, materialized_path, agreement_code, ok_version)
            VALUES (@org, 'Vacation debt perf', 'ORGANISATION', NULL, '/VDPERF/', 'AC', 'OK24') ON CONFLICT DO NOTHING
            """, ("org", Org));
        await _w.ExecAsync(
            """
            INSERT INTO users (user_id, username, password_hash, display_name, primary_org_id, agreement_code, ok_version)
            SELECT 'vdp_' || g, 'vdp_' || g, 'dev-only', 'Perf ' || g, @org, 'AC', 'OK24'
            FROM generate_series(1, @n) AS g
            """, ("org", Org), ("n", People));
        await _w.ExecAsync(
            """
            INSERT INTO employee_profiles (profile_id, employee_id, part_time_fraction, position, effective_from,
                                           effective_to, version, employment_category)
            SELECT gen_random_uuid(), u.user_id, 1.000, NULL, DATE '0001-01-01', NULL, 1, u.employment_category
            FROM users u WHERE u.primary_org_id = @org
            """, ("org", Org));
        await _w.ExecAsync(
            """
            INSERT INTO user_organisations (assignment_id, user_id, org_id, effective_from, effective_to, version)
            SELECT gen_random_uuid(), user_id, @org, '0001-01-01', NULL, 1 FROM users WHERE primary_org_id = @org
            """, ("org", Org));
        await _w.ExecAsync(
            """
            INSERT INTO user_agreement_codes (assignment_id, user_id, agreement_code, effective_from, effective_to, version)
            SELECT gen_random_uuid(), user_id, 'AC', DATE '0001-01-01', NULL, 1 FROM users WHERE primary_org_id = @org
            """, ("org", Org));
        await _w.ExecAsync(
            """
            INSERT INTO entitlement_balances (balance_id, employee_id, entitlement_type, entitlement_year,
                                              total_quota, used, planned, carryover_in, updated_at)
            SELECT gen_random_uuid(), 'vdp_' || g, 'VACATION', 2025, 25,
                   CASE WHEN g <= @debtors THEN 27 ELSE 10 END, 0, 0, NOW()
            FROM generate_series(1, @n) AS g
            """, ("debtors", Debtors), ("n", People));
        await _w.ExecAsync("ANALYZE");
    }
}
