using System.Net;
using StatsTid.SharedKernel.Models;
using static StatsTid.Tests.Regression.Payroll.MissingPayCodeWorld;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S152 TASK-15220-T (QUAL-304; REF AC-15, AC-16, AC-18; PLAN C4) - a pay line with no payroll code stops the month.
///
/// <para><b>In plain language.</b> The payroll system needs a code for every kind of hour. When one is missing, the
/// month must not be sent with those hours left out: it is refused, the answer names each missing kind of hour, and
/// for which days there is no code (never the employee's own dates, such as the day they were hired), and nothing at
/// all is written.</para>
///
/// <para>All facts speak HTTP and SQL only. Docker-gated: CI-pending, never run locally.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class MissingPayCodeRefusalTests : IAsyncLifetime
{
    private MissingPayCodeWorld _w = null!;

    public async Task InitializeAsync() => _w = await MissingPayCodeWorld.CreateAsync();

    public async Task DisposeAsync() => await _w.DisposeAsync();

    /// <summary>
    /// AC-15. A person hired on Monday 15 June 2026 has hours, a sick day (17 June) and a parental-leave day
    /// (18 June), and the three codes are missing in three different shapes: normal hours between 1 May and 20 June,
    /// parental leave only from 1 July (no code ever before), sick days from 1 April on (never covered again). The
    /// export names all three, sorted by time type, with those bounds and no other date; nothing is recorded and the
    /// month can be reopened.
    ///
    /// <para><b>Red conditions.</b> Today the unmapped lines are skipped with a log warning and the export answers
    /// 200: the first assertion fails "Expected: UnprocessableEntity, Actual: OK".</para>
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task FirstExport_PersonHiredInTheMonth_RefusedNamingEveryGap_NothingRecorded()
    {
        var hired = new DateOnly(2026, 6, 15);
        var sickDay = new DateOnly(2026, 6, 17);
        var leaveDay = new DateOnly(2026, 6, 18);
        var employeeId = await _w.NewEmployeeAsync("HK", hired: hired);
        await _w.SaveAbsenceAsync(employeeId, "HK",
            (sickDay, AbsenceTypes.SickDay, 7.4m), (leaveDay, AbsenceTypes.ParentalLeave, 7.4m));
        await _w.SeedJuneHoursAsync(employeeId, "HK", hired, sickDay, leaveDay);
        await _w.Skema.SeedApprovedJuneAsync(employeeId, "HK");

        await _w.CloseGeneralCodeAsync("NORMAL_HOURS", "HK", new DateOnly(2026, 5, 1));
        await _w.AddCodeAsync("NORMAL_HOURS", "SLS_0110", "HK", "", new DateOnly(2026, 6, 20));
        await _w.DeleteGeneralCodeAsync(AbsenceTypes.ParentalLeave, "HK");
        await _w.AddCodeAsync(AbsenceTypes.ParentalLeave, "SLS_0540", "HK", "", new DateOnly(2026, 7, 1));
        await _w.CloseGeneralCodeAsync(AbsenceTypes.SickDay, "HK", new DateOnly(2026, 4, 1));
        var before = await _w.RecordedAsync(employeeId);

        var response = await _w.Skema.ExportJuneAsync(employeeId, "HK");

        AssertRefused(response, employeeId,
            new Line("NORMAL_HOURS", "HK", Ok26, "", "2026-05-01", "2026-06-20"),
            new Line(AbsenceTypes.ParentalLeave, "HK", Ok26, "", null, "2026-07-01"),
            new Line(AbsenceTypes.SickDay, "HK", Ok26, "", "2026-04-01", null));
        Assert.Equal(before, await _w.RecordedAsync(employeeId));
        var reopen = await _w.ReopenJuneAsync(employeeId);
        Assert.True(reopen.Status == HttpStatusCode.OK,
            $"the refused month must stay reopenable, got {(int)reopen.Status}: {reopen.Json}");
    }

    /// <summary>
    /// AC-15, the position. Payroll looks a code up for the person's position first and falls back to the general one,
    /// so the gap is where NEITHER covers. General normal-hours code: missing 1 May to 1 August; a code for
    /// <c>DEPARTMENT_HEAD</c> only: from 1 July. For a department head the gap therefore ends 1 July; for a colleague
    /// without a position it ends 1 August, and the position is empty.
    ///
    /// <para><b>Red conditions.</b> Today both exports answer 200 with the normal hours skipped: the first assertion
    /// fails "Expected: UnprocessableEntity, Actual: OK". After the fix it also goes red if the gap is read from the
    /// general mapping alone (the department head's end would be 2026-08-01) or from the position row alone.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task FirstExport_PositionLookup_GapBoundsFollowThePositionThenTheGeneralCode()
    {
        var head = await _w.NewEmployeeAsync("AC", position: "DEPARTMENT_HEAD");
        var plain = await _w.NewEmployeeAsync("AC");
        foreach (var employeeId in new[] { head, plain })
        {
            await _w.SeedJuneHoursAsync(employeeId, "AC");
            await _w.Skema.SeedApprovedJuneAsync(employeeId, "AC");
        }
        await _w.CloseGeneralCodeAsync("NORMAL_HOURS", "AC", new DateOnly(2026, 5, 1));
        await _w.AddCodeAsync("NORMAL_HOURS", "SLS_0110", "AC", "", new DateOnly(2026, 8, 1));
        await _w.AddCodeAsync("NORMAL_HOURS", "SLS_0110", "AC", "DEPARTMENT_HEAD", new DateOnly(2026, 7, 1));

        AssertRefused(await _w.Skema.ExportJuneAsync(head, "AC"), head,
            new Line("NORMAL_HOURS", "AC", Ok26, "DEPARTMENT_HEAD", "2026-05-01", "2026-07-01"));
        AssertRefused(await _w.Skema.ExportJuneAsync(plain, "AC"), plain,
            new Line("NORMAL_HOURS", "AC", Ok26, "", "2026-05-01", "2026-08-01"));
    }

    /// <summary>
    /// AC-16. June is exported; then 2,00 h more work turns up and the normal-hours code is missing from 1 April. The
    /// correction is refused (422, same body as the export's) and changes nothing: the export record (baseline and
    /// balances), the events, the audit rows and the idempotency token are as before. The code is added back and the
    /// SAME token then produces the correction: the month's normal hours go from 162,80 (22 weekdays x 7,40) to
    /// 164,80.
    ///
    /// <para><b>Red conditions.</b> Today the correction answers 200 and, the normal hours being skipped, takes all of
    /// them back off the payroll: the refusal assertion fails "Expected: UnprocessableEntity, Actual: OK".</para>
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task Correction_UnmappedLine_RefusedAndUnchanged_ThenTheSameTokenWorks()
    {
        var employeeId = await _w.NewEmployeeAsync("HK");
        await _w.SeedJuneHoursAsync(employeeId, "HK");
        await _w.Skema.SeedApprovedJuneAsync(employeeId, "HK");
        SkemaPayrollScenario.AssertOk(await _w.Skema.ExportJuneAsync(employeeId, "HK"));
        await _w.Skema.SeedHoursAsync(employeeId, "HK", SkemaPayrollScenario.SurplusDay, 2.0m);
        await _w.CloseGeneralCodeAsync("NORMAL_HOURS", "HK", new DateOnly(2026, 4, 1));
        var before = await _w.RecordedAsync(employeeId);
        // The export queued one message and no correction is stored yet; the accepted correction below moves both.
        Assert.EndsWith("messages=1 | corrections=0", before);
        var token = Guid.NewGuid();

        var refused = await _w.Fixture.RecalculateAsync(
            employeeId, SkemaPayrollScenario.June, SkemaPayrollScenario.JuneEnd, token, realEngine: true);

        AssertRefused(refused, employeeId, new Line("NORMAL_HOURS", "HK", Ok26, "", "2026-04-01", null));
        Assert.Equal(before, await _w.RecordedAsync(employeeId));

        await _w.ReopenGeneralCodeAsync("NORMAL_HOURS", "HK");
        var accepted = await _w.Fixture.RecalculateAsync(
            employeeId, SkemaPayrollScenario.June, SkemaPayrollScenario.JuneEnd, token, realEngine: true);

        SkemaPayrollScenario.AssertOk(accepted);
        Assert.EndsWith("messages=2 | corrections=1", await _w.RecordedAsync(employeeId));
        var correction = FlexLedgerHostFixture.ReadCorrection(accepted.Json);
        var line = Assert.Single(correction.CorrectionLines, l => l.WageType == "SLS_0110");
        Assert.Multiple(
            () => Assert.Equal(162.80m, line.OriginalHours),
            () => Assert.Equal(164.80m, line.CorrectedHours),
            () => Assert.Equal(2.00m, line.DifferenceHours));
    }

    /// <summary>
    /// AC-18. An <c>AC_RESEARCH</c> month with one parental-leave day (10 June, 7,40 h) exports a line for it. The
    /// code is the one AC uses, <c>SLS_0540</c>, which sick days share, so the fact selects by time type and asserts
    /// the hours.
    ///
    /// <para><b>Red conditions.</b> Today <c>AC_RESEARCH</c> has no code for parental leave, so the line is skipped:
    /// the export answers 200 and <c>Assert.Single</c> fails "The collection was expected to contain a single
    /// element".</para>
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task AcResearchMonth_WithParentalLeave_ExportsTheLine()
    {
        var leaveDay = SkemaPayrollScenario.AbsenceDay;
        var employeeId = await _w.NewEmployeeAsync("AC_RESEARCH");
        await _w.SaveAbsenceAsync(employeeId, "AC_RESEARCH", (leaveDay, AbsenceTypes.ParentalLeave, 7.4m));
        await _w.SeedJuneHoursAsync(employeeId, "AC_RESEARCH", null, leaveDay);
        await _w.Skema.SeedApprovedJuneAsync(employeeId, "AC_RESEARCH");

        var response = await _w.Skema.ExportJuneAsync(employeeId, "AC_RESEARCH");

        SkemaPayrollScenario.AssertOk(response);
        var result = FlexLedgerHostFixture.ReadResult(response.Json);
        var line = Assert.Single(result.ExportLines, l => l.SourceTimeType == AbsenceTypes.ParentalLeave);
        Assert.Multiple(
            () => Assert.Equal(7.40m, line.Hours),
            () => Assert.Equal("SLS_0540", line.WageType));
    }
}
