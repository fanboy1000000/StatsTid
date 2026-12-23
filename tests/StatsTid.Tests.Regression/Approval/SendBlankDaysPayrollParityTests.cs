using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using StatsTid.Auth;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Payroll;
using Xunit;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S154 TASK-15405-T, A-11: the hours the send refusal says the blank days count under the norm are what payroll
/// subtracts. One database, both hosts: the Backend answers the 422 (which stores nothing), then the month is
/// approved by SQL and the Payroll host, with the real Rule Engine, calculates it; the month's flex movement, read from
/// the export record (opening 0 as the person's first month: closing balance + cap-removed + exit-forfeited -
/// exit-deficit), is compared. Every other weekday is worked at the
/// day's own norm (the first case at 7.40 h), so the month's flex is what was worked over norm minus the blank days.
///
/// <para><b>Red conditions, all four.</b> Payroll's figure is asserted first and passes today; then
/// <c>hoursUnderNorm</c>, which today's 422 does not carry: "the refusal carries no hoursUnderNorm".
/// Docker-gated.</para>
/// </summary>
[Trait("Category", "Docker")]
[Collection("SendCommandMatrix")]
public sealed class SendBlankDaysPayrollParityTests : SendBlankDaysTestBase
{
    public SendBlankDaysPayrollParityTests(SendCommandMatrixFixture fx) : base(fx) { }

    /// <summary>March, 0.8 of full time, Mon-Thu 7.40 h, four Fridays blank: 23.68 h under norm; payroll +2.96.</summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task MarchExample_23Point68_PayrollFlexPlus2Point96()
    {
        const string emp = "t154_pp_march";
        var org = await SeedOrgAndEmployeeAsync(emp, partTimeFraction: 0.8m);
        await EnterHoursAsync(emp, 2026, 3, _ => 7.4m, MarchFridays);

        await AssertParityAsync(emp, org, expectedHours: 23.68m, expectedFlex: 2.96m,
            [.. MarchFridays.Select(Ok)]);
    }

    /// <summary>
    /// A paid day off of 3.70 hours on a day with norm 7.40 leaves it blank and costs 3.70, not 7.40.
    /// <para><b>Mutation M14</b> (cost = the norm, credit forgotten) gives 7.40.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task PartPaidCustomaryDay_CostsNormMinusCredit_3Point70()
    {
        const string emp = "t154_pp_part";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await SeedCustomAsync(org, Mar(5), part: "HOURS", hours: 3.70m);
        await EnterHoursAsync(emp, 2026, 3, _ => 7.4m, Mar(5));

        await AssertParityAsync(emp, org, expectedHours: 3.70m, expectedFlex: -3.70m, [Ok(Mar(5))]);
    }

    /// <summary>
    /// Full time until 15 March, half time from 16 March: blank 6 March costs 7.40 and blank 20 March 3.70.
    /// <para><b>Mutation M15</b> (the fraction of the month's first day) gives 14.80.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task FractionChangeWithinTheMonth_EachDayCostsItsOwnNorm_11Point10()
    {
        const string emp = "t154_pp_frac";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await ExecAsync("UPDATE employee_profiles SET effective_to = @t WHERE employee_id = @e AND effective_to IS NULL",
            ("t", Mar(16)), ("e", emp));
        await ExecAsync(
            """
            INSERT INTO employee_profiles (profile_id, employee_id, part_time_fraction, position, effective_from, effective_to, version, employment_category)
            SELECT gen_random_uuid(), employee_id, 0.500, position, effective_to, NULL, 1, employment_category
            FROM employee_profiles WHERE employee_id = @e
            """, ("e", emp));
        await EnterHoursAsync(emp, 2026, 3, d => d < Mar(16) ? 7.4m : 3.7m, Mar(6), Mar(20));

        await AssertParityAsync(emp, org, expectedHours: 11.10m, expectedFlex: -11.10m, [Ok(Mar(6)), Ok(Mar(20))]);
    }

    /// <summary>
    /// Off the flex scheme from 16 March: blank 6 March costs 7.40, blank 20 March nothing.
    /// <para><b>Mutation M16</b> (count days off the scheme) gives 14.80.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task MonthPartlyOffTheFlexScheme_OffDaysCostNothing_7Point40()
    {
        const string emp = "t154_pp_off";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await ExecAsync(
            "INSERT INTO employee_hr_facts (employee_id, on_flex_scheme, effective_from) VALUES (@e, FALSE, @f)",
            ("e", emp), ("f", Mar(16)));
        await EnterHoursAsync(emp, 2026, 3, _ => 7.4m, Mar(6), Mar(20));

        // Leaving the scheme is an exit (FlexBalanceRule): the -7.40 is recorded as a deficit and the balance closes at 0.
        await AssertParityAsync(emp, org, expectedHours: 7.40m, expectedFlex: -7.40m, [Ok(Mar(6)), Ok(Mar(20))],
            payroll =>
            {
                Assert.Equal("LEFT_SCHEME", payroll.ExitKind);
                Assert.Equal(new DateOnly(2026, 3, 15), payroll.ExitDate);
                Assert.Equal(7.40m, payroll.ExitDeficit);
                Assert.Equal(0m, payroll.Closing);
            });
    }

    private async Task AssertParityAsync(
        string emp, string org, decimal expectedHours, decimal expectedFlex,
        (DateOnly, bool, string?)[] blankDays, Action<PayrollMonth>? alsoPayroll = null)
    {
        using var client = EmployeeClient(emp, org);
        var rsp = await PostSendAsync(client, emp);
        var raw = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.UnprocessableEntity, $"expected 422, got {(int)rsp.StatusCode}: {raw}");
        var root = JsonDocument.Parse(raw).RootElement;

        // Payroll first: this half passes on today's code, so the failure today is the missing figure, not the set-up.
        var payroll = await PayrollMarchFlexAsync(emp, org);
        Assert.Equal(expectedFlex, payroll.Movement);
        alsoPayroll?.Invoke(payroll);
        AssertHoursUnderNorm(root, expectedHours);
        Assert.Equal("coverage", root.GetProperty("kind").GetString());
        AssertBlankDays(root, blankDays);
    }

    private sealed record PayrollMonth(decimal Movement, decimal Closing, string? ExitKind, DateOnly? ExitDate, decimal ExitDeficit);

    /// <summary>Approves March by SQL and returns what payroll's real calculation records for it (opening 0).</summary>
    private async Task<PayrollMonth> PayrollMarchFlexAsync(string emp, string org)
    {
        await ExecAsync(
            """
            INSERT INTO approval_periods (period_id, employee_id, org_id, period_start, period_end, period_type, status,
                submitted_at, submitted_by, approved_by, approved_at, agreement_code, ok_version)
            VALUES (gen_random_uuid(), @emp, @org, @s, @en, 'MONTHLY', 'APPROVED', NOW(), @emp, 'ROOT-S154', NOW(), 'HK', 'OK24')
            """, ("emp", emp), ("org", org), ("s", MarchStart), ("en", MarchEnd));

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
            periodStart = MarchStart,
            periodEnd = MarchEnd,
        });
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"payroll: expected 200, got {(int)response.StatusCode}: {text}");

        await using var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT closing_balance, COALESCE(flex_cap_removed_hours, 0), COALESCE(flex_exit_forfeited_hours, 0),
                   COALESCE(flex_exit_deficit_hours, 0), flex_exit_kind, flex_exit_date
            FROM payroll_export_records WHERE employee_id = @e AND year = 2026 AND month = 3 AND opening_balance = 0
            """, conn);
        cmd.Parameters.AddWithValue("e", emp);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "payroll wrote no March export record with opening balance 0");
        var closing = reader.GetDecimal(0);
        var deficit = reader.GetDecimal(3);
        return new PayrollMonth(
            closing + reader.GetDecimal(1) + reader.GetDecimal(2) - deficit, closing,
            reader.IsDBNull(4) ? null : reader.GetString(4),
            reader.IsDBNull(5) ? null : reader.GetFieldValue<DateOnly>(5), deficit);
    }
}
