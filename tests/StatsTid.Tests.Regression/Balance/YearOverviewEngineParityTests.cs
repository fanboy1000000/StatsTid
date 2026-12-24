using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Npgsql;
using StatsTid.Auth;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Approval;
using StatsTid.Tests.Regression.Payroll;
using Xunit;

namespace StatsTid.Tests.Regression.Balance;

/// <summary>
/// S155 TASK-15507-T, A-2's engine leg: the March month of <see cref="YearOverviewDifferenceBase"/> (the day-by-day
/// table and the hand figure -9.80 stand on that class) calculated by payroll, with the real Rule Engine
/// (<c>evaluate-timeline</c>), and its flex movement read from the export record: opening 0 as the person's first
/// month, closing + cap-removed + exit-forfeited - exit-deficit (the method of
/// <c>SendBlankDaysPayrollParityTests</c>). The person leaves the flex scheme on 23 March, which records an exit,
/// and joins again on the 26th. Docker-gated: CI-pending.
/// </summary>
[Trait("Category", "Docker")]
[Collection("SendCommandMatrix")]
public sealed class YearOverviewEngineParityTests : YearOverviewDifferenceBase
{
    public YearOverviewEngineParityTests(SendCommandMatrixFixture fx) : base(fx) { }

    /// <summary>
    /// GUARD: payroll's flex movement for the month is -9.80.
    /// <para><b>Mutation</b>: in <c>FlexBalanceRule.Settle</c>, days off the flex scheme counted: -6.80.</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task HandWorkedMarch_PayrollFlexMovementIsMinus9Point80()
    {
        const string emp = "t15507_engine";
        var org = await SeedMarchWorldAsync(emp);

        Assert.Equal(ExpectedMarchDiff, await PayrollMarchFlexMovementAsync(emp, org));
    }

    /// <summary>
    /// The yearly overview's March difference is the movement payroll records for the same rows.
    /// <para><b>Red conditions.</b> Payroll's figure (-9.80) is asserted first and passes today; then the overview:
    /// "Expected: -9.80, Actual: -37.40".</para>
    /// </summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task HandWorkedMarch_OverviewEqualsPayrollMovement()
    {
        const string emp = "t15507_screen";
        var org = await SeedMarchWorldAsync(emp);

        var movement = await PayrollMarchFlexMovementAsync(emp, org);
        Assert.Equal(ExpectedMarchDiff, movement);

        var march = (await OwnMonthsAsync(emp, org))[2];

        Assert.Equal((decimal?)movement, Number(march, "diff"));
    }

    private async Task<decimal> PayrollMarchFlexMovementAsync(string emp, string org)
    {
        await using var payroll = new PayrollHostFactory(Fx.ConnectionString, new RuleRegistry().GetAll(), useRealRuleEngine: true);
        using var http = payroll.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            new JwtTokenService(new JwtSettings
            {
                Issuer = "statstid", Audience = "statstid", SigningKey = PayrollHostFactory.DevSigningKey, ExpirationMinutes = 60,
            }).GenerateToken(
                employeeId: "ROOT-S154", name: "ROOT-S154", role: StatsTidRoles.GlobalAdmin, agreementCode: "AC", orgId: null,
                scopes: new[] { new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL") }));

        var response = await http.PostAsJsonAsync("/api/payroll/calculate-and-export", new
        {
            profile = new EmploymentProfile
            {
                EmployeeId = emp, AgreementCode = "HK", OkVersion = "OK24", EmploymentCategory = "Standard",
                PartTimeFraction = 1.0m, OrgId = org,
            },
            entries = Array.Empty<TimeEntry>(),
            absences = Array.Empty<AbsenceEntry>(),
            periodStart = D(3, 1),
            periodEnd = D(3, 31),
        });
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"payroll: expected 200, got {(int)response.StatusCode}: {text}");

        await using var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT closing_balance + COALESCE(flex_cap_removed_hours, 0) + COALESCE(flex_exit_forfeited_hours, 0)
                   - COALESCE(flex_exit_deficit_hours, 0)
            FROM payroll_export_records WHERE employee_id = @e AND year = 2026 AND month = 3 AND opening_balance = 0
            """, conn);
        cmd.Parameters.AddWithValue("e", emp);
        var movement = await cmd.ExecuteScalarAsync();
        Assert.True(movement is not null, "payroll wrote no March export record with opening balance 0");
        return (decimal)movement!;
    }
}
