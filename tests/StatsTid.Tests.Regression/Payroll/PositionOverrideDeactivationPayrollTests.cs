using System.Net;
using StatsTid.Tests.Regression.Contracts;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S148 / TASK-14828-T (AC-C1k), re-pinned S150 TASK-15031-T (R-5a-130) - a position override that a database
/// deactivation switched off before the month stops applying to that month's pay.
///
/// <para>
/// <b>In plain language.</b> An AC position may carry an override of the agreement's weekly norm. An administrator
/// deactivates the override from a Monday in May. From then on a person in that position is paid on the agreement's
/// ordinary norm, not the override's. Payroll must read the database's status, not an override compiled into the code.
/// The month's flex closing shows which norm was used.
/// </para>
///
/// <para>
/// S150 TASK-15031-T: the fact used to discriminate on the position override's flex cap (<c>MaxFlexBalance</c> 200 against
/// 150) and its <c>FLEX_PAYOUT</c> line. Those are retired (r3.1 S1-7, ADR-043 D6, RQ-j: no central or position-override
/// cap is read and no payout is automatic). <c>WeeklyNormHours</c> is the one override member the monthly core still reads for pay
/// (<c>PositionOverrideConfigs.cs</c> to <c>WeeklyTimelineCore.cs</c>'s day norm), so the fact creates its own override with it
/// (the seeded ones carry none) and discriminates on the closing. Docker, CI-pending.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class PositionOverrideDeactivationPayrollTests : DatedPayrollFixture
{
    private const string OrgId = "STY01";
    private const string Position = "SPECIALIST"; // no seeded AC / OK26 override, so the fact owns the key
    private static readonly DateOnly Clock = new(2026, 11, 10);
    private static readonly DateOnly May01 = new(2026, 5, 1);
    private static readonly DateOnly May31 = new(2026, 5, 31);
    private static readonly DateOnly Jun01 = new(2026, 6, 1);
    private static readonly DateOnly Jun30 = new(2026, 6, 30);

    /// <summary>
    /// <b>Kind F (CI; Docker, CI-pending).</b> AC-C1k. Two AC employees hold <c>SPECIALIST</c>; each has a recorded May closing
    /// of 160.00 and works 7.40 h on every June weekday (22 weekdays, 162.80 h worked). The fact creates an AC / OK26
    /// <c>SPECIALIST</c> override with <c>weeklyNormHours</c> 35.0, effective Monday 4 May 2026 (a weekly-norm change must start on a Monday, AppliesFromRules.RequireMondayForChangedFields), through the admin route.
    /// <list type="bullet">
    /// <item>Employee A, override in force: the day norm is 35.0 / 5 = 7.00, the norm 22 x 7.00 = 154.00, delta 162.80 -
    /// 154.00 = +8.80, closing 160.00 + 8.80 - 0 - 0 + 0 = <b>168.80</b> (the control: the override really applied).</item>
    /// <item>The override is then deactivated from Monday 11 May 2026 through the route (a Monday too: the in-force weekly norm changes back, and the date is not before the create's). Employee B: the agreement's 37.0 h
    /// applies, the day norm is 7.40, the norm 162.80, delta 0, closing 160.00 + 0 = <b>160.00</b>.</item>
    /// </list>
    ///
    /// <para>
    /// <b>Red conditions</b> (Docker-gated; CI-pending; argued statically). A payroll that applies the override whatever its
    /// status closes B at 168.80, failing the 160.00 assertion; a payroll that never applies a database override closes A at
    /// 160.00, failing the control's 168.80.
    /// </para>
    /// </summary>
    [Fact]
    public async Task DeactivatedBeforeMonth_StopsApplying_WeeklyNormReverts()
    {
        using var admin = AdminAt(Clock);
        const string inForce = "EMP-S148-PAY-OVR-A";
        const string deactivated = "EMP-S148-PAY-OVR-B";
        foreach (var employeeId in new[] { inForce, deactivated })
        {
            await SeedEmployeeAsync(employeeId, OrgId, "AC", position: Position);
            await FlexLedgerSeed.SeedAsync(ConnectionString, employeeId, May01, closing: 160m);
            await SeedApprovedMonthAsync(employeeId, OrgId, "AC", Ok26, May01, May31);
            await SeedWeekdayHoursAsync(employeeId, "AC", Ok26, Jun01, Jun30);
            await SeedApprovedMonthAsync(employeeId, OrgId, "AC", Ok26, Jun01, Jun30);
        }

        var (overrideId, version) = await CreateOverrideAsync(
            admin, OverrideBody("AC", Ok26, Position, maxFlexBalance: null, weeklyNormHours: 35.0m, appliesFrom: "2026-05-04"));

        // Control: the override applies (day norm 7.00), so June closes 160 + 8.80.
        var before = await CalculateAndExportAsync(inForce, "AC", Ok26, OrgId, Jun01, Jun30, Position);
        AssertOk(before);
        Assert.Equal((decimal?)168.80m, ReadResult(before.Json).ClosingFlexBalance);

        // The deactivation, dated Monday 11 May 2026, through the real route.
        using (var deactivate = await TransitionOverrideAsync(admin, overrideId, version, "deactivate", "2026-05-11"))
            Assert.True(deactivate.StatusCode == HttpStatusCode.OK, $"deactivate expected 200, got {(int)deactivate.StatusCode}: {await deactivate.Content.ReadAsStringAsync()}");

        var after = await CalculateAndExportAsync(deactivated, "AC", Ok26, OrgId, Jun01, Jun30, Position);

        AssertOk(after);
        Assert.Equal((decimal?)160.00m, ReadResult(after.Json).ClosingFlexBalance);
    }
}
