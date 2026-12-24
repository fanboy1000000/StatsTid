using System.Net;
using System.Net.Http.Headers;
using StatsTid.Auth;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S155 / 15506 (REF C-1 and C-2, plan K1): a Skema save stores project hours only on an active project of the
/// employee's current organisation, and clearing is allowed whatever became of the project. Without the check,
/// hours land on a project nobody can see; with a check that also covers clearing, nobody could remove them.
///
/// <para><b>CI-pending</b> (Docker). Each test has its own employee and its own project code.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class SkemaUnknownProjectTests : SkemaCellClearTestBase, IClassFixture<SkemaCellClearFixture>
{
    public SkemaUnknownProjectTests(SkemaCellClearFixture fx) : base(fx) { }

    /// <summary>
    /// The refusal names the date and the code, and nothing else in the save is stored: it carries a good project
    /// cell, an absence and a work-time day beside the bad cell.
    ///
    /// <para><b>Red conditions</b>: without the check the save answers 200, so "expected 422, got 200" in all three
    /// cases. Deliberate error M2 (a closed project counts as real) turns the closed case to 200.</para>
    /// </summary>
    [Theory]
    [Trait("S155", "RED")]
    [InlineData("unknown")]
    [InlineData("closed")]
    [InlineData("another-organisation")]
    public async Task HoursOnAProjectThatIsNotActiveInTheOrganisation_422_AndStoresNothing(string kind)
    {
        var emp = await SeedEmployeeAsync();
        var code = kind switch
        {
            "unknown" => "X-99",
            "closed" => NewCode("CLOSED"),
            // init.sql seeds SYSDEV-01 in STY02 only; the employee is in STY01.
            _ => "SYSDEV-01",
        };
        if (kind == "closed")
        {
            await ProjectSeed.EnsureAsync(Fx.ConnectionString, Org, code);
            await CloseProjectAsync(code);
        }
        var before = await StoredStateAsync(emp);

        var body = await RefusalAsync(
            await PostSaveAsync(EmployeeClient(emp), emp, Save(
                entries: new[] { (Mon8, "PRJ-1", 3m), (Tue9, code, 2m) },
                absences: new[] { (Wed10, "SICK_DAY", 7.4m) },
                workTime: new[] { (Thu11, "08:00", "12:00") })),
            HttpStatusCode.UnprocessableEntity);

        Assert.Equal("skema_project_unknown", body.GetProperty("error").GetString());
        Assert.Equal(D(Tue9), body.GetProperty("date").GetString());
        Assert.Equal(code, body.GetProperty("projectCode").GetString());
        Assert.Equal(
            $"Timerne den 09-06-2026 kan ikke gemmes: {code} er ikke et aktivt projekt i medarbejderens organisation.",
            body.GetProperty("message").GetString());
        Assert.Equal(before, await StoredStateAsync(emp));
    }

    /// <summary>
    /// The list is the one of the organisation the employee is in, not the one the token names. init.sql seeds
    /// SYSDEV-01 in STY02 only and UDV-01 in STY01 only.
    ///
    /// <para><b>Red conditions</b> (mutation M1b): the check reads the actor's organisation; SYSDEV-01 answers 200
    /// where 422 is expected.</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task EmployeeWhoseTokenNamesAnotherOrganisation_IsJudgedByTheirOwn()
    {
        var emp = await SeedEmployeeAsync();
        var client = ClientFor(emp, StatsTidRoles.Employee, LeaderOrg);

        await AssertProjectRefusedAsync(client, emp, "SYSDEV-01");

        await SaveOkAsync(emp, Save(entries: new[] { (Mon8, "UDV-01", 2m) }), "own organisation's project", client);
        Assert.Equal("UDV-01", Assert.Single(await EntriesAsync(emp)).Task);
    }

    /// <summary>
    /// HR whose own primary organisation is STY02, with a scope on both, saves for an employee of STY01: the
    /// employee's projects count, HR's own do not.
    ///
    /// <para><b>Red conditions</b> (mutation M1b): the check reads the actor's organisation; SYSDEV-01 answers 200
    /// where 422 is expected.</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task HrSavingForSomebodyElse_IsJudgedByTheEmployeesOrganisation()
    {
        var emp = await SeedEmployeeAsync();
        var hr = HrHomedInSty02ScopedOnBoth();

        await AssertProjectRefusedAsync(hr, emp, "SYSDEV-01");

        await SaveOkAsync(emp, Save(entries: new[] { (Mon8, "UDV-01", 2m) }), "the employee's project, by HR", hr);
        Assert.Equal("UDV-01", Assert.Single(await EntriesAsync(emp)).Task);
    }

    /// <summary>
    /// Hours saved while the project was real are removed after it is gone, closed, or left behind in the
    /// organisation the employee has moved from.
    ///
    /// <para><b>Red conditions</b> (mutation M1): the project check also covers cleared cells; 422
    /// <c>skema_project_unknown</c> where 200 is expected.</para>
    /// </summary>
    [Theory]
    [Trait("S155", "GUARD")]
    [InlineData("unknown")]
    [InlineData("closed")]
    [InlineData("former-organisation")]
    public async Task ClearingHoursOnAProjectNoLongerOffered_IsDone(string kind)
    {
        var (emp, code) = await SeedHoursOnOwnProjectAsync();
        var orgNow = Org;
        switch (kind)
        {
            case "unknown":
                await ExecAsync("DELETE FROM projects WHERE org_id = @o AND project_code = @c", ("o", Org), ("c", code));
                break;
            case "closed":
                await CloseProjectAsync(code);
                break;
            default:
                await MoveToSty02Async(emp);
                orgNow = LeaderOrg;
                break;
        }

        var rsp = await PostSaveAsync(
            ClientFor(emp, StatsTidRoles.Employee, orgNow), emp, Save(clearEntries: new[] { (Mon8, code) }));

        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the clear");
        var clear = Assert.Single(await OutboxAsync(emp, "TimeEntryCleared"));
        Assert.Equal(clear.OutboxId, Assert.Single(await EntriesAsync(emp)).SupersededBy);
    }

    /// <summary>
    /// Lifting the project check lifts nothing else: a month that is sent, approved or sent to payroll, and a day
    /// outside the employment, refuse the clear as they do for any cell.
    ///
    /// <para><b>Red conditions</b> (mutation): clearing on a closed project skips the month lock or the employment
    /// window; 200 where 409 or 422 is expected. Under mutation M1 the employment-window case answers
    /// <c>skema_project_unknown</c>.</para>
    /// </summary>
    [Theory]
    [Trait("S155", "GUARD")]
    [InlineData("EMPLOYEE_APPROVED")]
    [InlineData("APPROVED")]
    [InlineData("SENT_TO_PAYROLL")]
    [InlineData("OUTSIDE_EMPLOYMENT")]
    public async Task ClearingOnAClosedProject_IsRefusedWhereAnyClearIs(string barrier)
    {
        var (emp, code) = await SeedHoursOnOwnProjectAsync();
        await CloseProjectAsync(code);
        var client = EmployeeClient(emp);
        switch (barrier)
        {
            case "OUTSIDE_EMPLOYMENT":
                // Last day employed is Monday 1 June; the cell is Monday 8 June. HR asks, because the employee's own
                // access has ended with the employment.
                await SetEmploymentWindowAsync(emp, null, new DateOnly(2026, 6, 1));
                client = ClientFor("hr_s155_c2", StatsTidRoles.LocalHR, Org);
                break;
            case "SENT_TO_PAYROLL":
                await InsertPeriodAsync(emp, "APPROVED");
                await ExecAsync(
                    """
                    INSERT INTO payroll_export_records
                        (export_id, period_id, employee_id, year, month, exported_at,
                         original_lines, current_effective_lines, content_hash, source)
                    SELECT gen_random_uuid(), period_id, employee_id, 2026, 6, NOW(), '[]'::jsonb, '[]'::jsonb,
                           'test-hash', 'CALCULATE_AND_EXPORT'
                    FROM approval_periods WHERE employee_id = @e
                    """, ("e", emp));
                break;
            default:
                await InsertPeriodAsync(emp, barrier);
                break;
        }
        var before = await StoredStateAsync(emp);

        var rsp = await PostSaveAsync(client, emp, Save(clearEntries: new[] { (Mon8, code) }));

        if (barrier == "OUTSIDE_EMPLOYMENT")
        {
            var body = await RefusalAsync(rsp, HttpStatusCode.UnprocessableEntity);
            Assert.Equal("outside_employment_period", body.GetProperty("error").GetString());
        }
        else
        {
            await AssertStatusAsync(rsp, HttpStatusCode.Conflict, "the clear");
        }
        Assert.Equal(before, await StoredStateAsync(emp));
    }

    /// <summary>Posting <paramref name="code"/> on Monday 8 June is refused as not a project, and stores nothing.</summary>
    private async Task AssertProjectRefusedAsync(HttpClient client, string emp, string code)
    {
        var before = await StoredStateAsync(emp);

        var body = await RefusalAsync(
            await PostSaveAsync(client, emp, Save(entries: new[] { (Mon8, code, 2m) })),
            HttpStatusCode.UnprocessableEntity);

        Assert.Equal("skema_project_unknown", body.GetProperty("error").GetString());
        Assert.Equal(code, body.GetProperty("projectCode").GetString());
        Assert.Equal(before, await StoredStateAsync(emp));
    }

    private HttpClient HrHomedInSty02ScopedOnBoth()
    {
        var client = Fx.Host.CreateClient();
        var token = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = DevFallbackSigningKey,
            ExpirationMinutes = 60,
        }).GenerateToken(
            employeeId: "hr_s155_org", name: "hr_s155_org", role: StatsTidRoles.LocalHR, agreementCode: "AC",
            orgId: LeaderOrg,
            scopes: new[]
            {
                new RoleScope(StatsTidRoles.LocalHR, Org, "ORG_ONLY"),
                new RoleScope(StatsTidRoles.LocalHR, LeaderOrg, "ORG_ONLY"),
            });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>An STY01 employee with 3 hours saved on Monday 8 June on a project of their own, real at the time.</summary>
    private async Task<(string Employee, string Code)> SeedHoursOnOwnProjectAsync()
    {
        var emp = await SeedEmployeeAsync();
        var code = NewCode("C2");
        await ProjectSeed.EnsureAsync(Fx.ConnectionString, Org, code);
        await SaveOkAsync(emp, Save(entries: new[] { (Mon8, code, 3m) }), "hours on a real project");
        return (emp, code);
    }

    private static string NewCode(string prefix) => $"{prefix}-{Guid.NewGuid().ToString("N")[..8]}";

    private Task CloseProjectAsync(string code) => ExecAsync(
        "UPDATE projects SET is_active = FALSE WHERE org_id = @o AND project_code = @c", ("o", Org), ("c", code));

    /// <summary>A transfer from STY01 to STY02 from 1 June 2026, the pinned today: the dated row and the live one.</summary>
    private async Task MoveToSty02Async(string emp)
    {
        var from = SkemaCellClearFixture.Clock;
        await ExecAsync("UPDATE user_organisations SET effective_to = @t WHERE user_id = @e AND effective_to IS NULL",
            ("t", from), ("e", emp));
        await ExecAsync(
            """
            INSERT INTO user_organisations (assignment_id, user_id, org_id, effective_from, effective_to, version)
            VALUES (gen_random_uuid(), @e, @o, @t, NULL, 1)
            """, ("e", emp), ("o", LeaderOrg), ("t", from));
        await ExecAsync("UPDATE users SET primary_org_id = @o WHERE user_id = @e", ("o", LeaderOrg), ("e", emp));
    }
}
