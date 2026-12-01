using StatsTid.Backend.Api.Services;
using StatsTid.Infrastructure;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Config;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Shared;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S145 / TASK-14514 — "screen parity" (refinement Stage A criterion :629): what the employee SEES as the week's
/// norm on the screen equals what payroll JUDGES the week against.
///
/// <para>
/// <b>Plain language.</b> The Skema screen shows a per-day norm (<c>DailyNormCalculator</c>); the payslip rules
/// compare a week's hours with a week norm. Before S145 the screen added five rounded days (30.00 h for a
/// 30-hour employee) while payroll multiplied the week (37 x 0.811 = 30.007 h): the employee saw one figure and
/// was paid against another. Both now go through ONE helper (<c>DayNorm</c>), so the week norm the engine uses
/// equals the sum of the screen's daily values. A 30-hour contract is stored as 0.811 (NUMERIC(4,3)), so a
/// weekday is Round(37 x 0.811 / 5, 2) = Round(6.0014, 2) = <b>6.00</b> and a Monday-Sunday week is <b>30.00</b>
/// (weekends carry 0).
/// </para>
///
/// <para>
/// <b>Cross-assembly.</b> The left side is the Backend's <c>DailyNormCalculator</c> (the real class, with no local
/// agreement profile and a fake <c>IAgreementConfigLookup</c> that answers the compiled HK / OK26 configuration for
/// any day; the real lookup reads the database and refuses rather than fall back, so a Unit fact cannot use it,
/// S148 TASK-14825, B8). The right
/// side is the Rule Engine's <c>WeeklyTimelineCore</c>: one piece Monday 7 - Sunday 13 September 2026 (no public
/// holiday) at fraction 0.811. Both are asserted against the hand-derived 30.00 as well as against each other, so
/// the two cannot drift together.
/// </para>
///
/// <para>
/// <b>Red conditions</b> (RED by MUTATION at the A.4 gate; <c>docs/AGENTS.md</c> § "RED evidence"): MU-31 (the
/// core's week norm = <c>weekly x fraction</c> instead of the per-day sum) gives 30.007 and trips the rule-side
/// 30.00 assertion and the parity assertion. The fact compiles and passes on the merged A.1 core today.
/// </para>
/// </summary>
public sealed class ScreenParityTests
{
    private static readonly DateOnly Monday = new(2026, 9, 7);

    [Fact]
    public async Task Fraction0811_RuleWeekNorm3000_EqualsSumOfDailyNormCalculator()
    {
        var profile = new EmploymentProfile
        {
            EmployeeId = "EMP-S145-PARITY",
            AgreementCode = "HK",
            OkVersion = "OK26",
            EmploymentCategory = "Standard",
            PartTimeFraction = 0.811m,
        };

        // The screen: the per-day norms of the real calculator, Monday-Sunday.
        var screen = CreateScreenCalculator();
        var screenDays = new List<decimal>();
        for (var i = 0; i < 7; i++)
        {
            var norm = await screen.ComputeNormForProfileAsync(profile, Monday.AddDays(i), "ORG-PARITY");
            Assert.NotNull(norm);
            screenDays.Add(norm!.Value);
        }
        var screenWeek = screenDays.Sum();

        // The rule: the core's norm for the same Monday-Sunday week, one piece at fraction 0.811.
        var hk26 = CentralAgreementConfigs.GetConfig("HK", "OK26");
        var entries = Enumerable.Range(0, 5).Select(i => new TimeEntry
        {
            EmployeeId = profile.EmployeeId,
            Date = Monday.AddDays(i),
            Hours = 6.00m,
            AgreementCode = "HK",
            OkVersion = "OK26",
        }).ToList();
        var core = WeeklyTimelineCore.Evaluate(new TimelineCoreInput(
            profile.EmployeeId, Monday, Monday.AddDays(6), null,
            [new ResolvedPiece(Monday, Monday.AddDays(6), 0.811m, hk26)],
            entries, Array.Empty<AbsenceEntry>(), 0m));
        var ruleWeekNorm = core.Norm.NormHoursTotal;

        Assert.Multiple(
            // Five weekdays at 6.00 and a zero weekend: the screen's own figures.
            () => Assert.Equal(new[] { 6.00m, 6.00m, 6.00m, 6.00m, 6.00m, 0m, 0m }, screenDays),
            () => Assert.Equal(30.00m, screenWeek),
            // The rule's week norm: 30.00, not the week-level 37 x 0.811 = 30.007.
            () => Assert.Equal(30.00m, ruleWeekNorm),
            // And the parity itself.
            () => Assert.Equal(screenWeek, ruleWeekNorm));
    }

    /// <summary>
    /// S150 TASK-15000-T (AC-0.10), kind <b>N</b> (names <c>ClippedAbsences</c>, which the sprint creates). An
    /// over-bound day: a 35-hour week makes each weekday 7.0 h, and a vacation day saved earlier at 7.4 h (on the
    /// 37-hour norm) no longer fits it. What the employee SEES for a whole-absence day is the day's norm, 7.0
    /// (the screen's per-day figure, <c>DailyNormCalculator</c>), a day with nothing owed and nothing earned; what
    /// payroll CREDITS the same day is the weekly core's flex credit. They must agree: 7.0 on both sides, the
    /// day's flex difference 0 and the row named as clipped (stored 7.4, credited 7.0). Before QUAL-284 the core
    /// credited 7.4, so the employee saw a day that closed even and payroll booked 0.4 h of flex nobody earned.
    ///
    /// <para>This is the C# half of AC-0.10: it compares the day's norm with the core's credit, not what the
    /// browser shows. The browser half (its day total and the unsaved-edit case) is TASK-15005's vitest.</para>
    ///
    /// <para><b>Expected, derived from the spec.</b> r3.1 P-1: room = max(0, planned - worked) = 7.0 - 0; a row
    /// gets min(stored, room) = min(7.4, 7.0) = 7.0; the day's difference = 0 + 7.0 - 7.0 = 0; REF:282 "an
    /// over-bound day (screen = payroll)".</para>
    ///
    /// <para><b>Red conditions.</b> M-1 (a row is granted its stored hours): the core credits 7.4, so the credit
    /// assertion, the parity assertion, the difference (0.4) and the clip list (empty) all fail.</para>
    /// </summary>
    [Fact]
    public async Task OverBoundDay_ScreenEqualsPayroll()
    {
        var day = new DateOnly(2026, 9, 9); // a Wednesday
        var profile = new EmploymentProfile
        {
            EmployeeId = "EMP-S150-PARITY",
            AgreementCode = "HK",
            OkVersion = "OK26",
            EmploymentCategory = "Standard",
        };
        var week35 = EngineConfigRequests.With(
            CentralAgreementConfigs.GetConfig("HK", "OK26"), nameof(AgreementRuleConfig.WeeklyNormHours), 35.0m);

        // The screen: the day's norm, from the real calculator on the 35-hour configuration.
        var screenNorm = await CreateScreenCalculator(week35).ComputeNormForProfileAsync(profile, day, "ORG-PARITY");

        // Payroll: the weekly core's credit for one vacation day stored at 7.4 on that day.
        var core = WeeklyTimelineCore.Evaluate(new TimelineCoreInput(
            profile.EmployeeId, day, day, null,
            [new ResolvedPiece(day, day, 1.0m, week35)],
            Array.Empty<TimeEntry>(),
            [new AbsenceEntry
            {
                EmployeeId = profile.EmployeeId,
                Date = day,
                AbsenceType = AbsenceTypes.Vacation,
                Hours = 7.4m,
                AgreementCode = "HK",
                OkVersion = "OK26",
            }],
            0m));

        Assert.Multiple(
            () => Assert.Equal(7.0m, screenNorm),
            () => Assert.Equal(7.0m, core.Flex.AbsenceNormCredits),
            () => Assert.Equal(screenNorm, core.Flex.AbsenceNormCredits),
            () => Assert.Equal(0m, core.Flex.Delta),
            () => Assert.Equal(
                [new ClippedAbsence { Date = day, AbsenceType = AbsenceTypes.Vacation, Stored = 7.4m, Credited = 7.0m }],
                core.ClippedAbsences.ToList()));
    }

    private static DailyNormCalculator CreateScreenCalculator(AgreementRuleConfig? config = null)
    {
        // S148 TASK-14825 (B8): the lookup is faked, the calculator is real. The compiled HK / OK26 config is the
        // value the seeds carry (PIN-2), so the screen's per-day norms are derived from the same figures as before.
        return new DailyNormCalculator(new NoProfileResolver(), new CompiledHkOk26Lookup(config));
    }

    /// <summary>Answers the compiled HK / OK26 configuration, or the one handed in, for any organisation, position and day.</summary>
    private sealed class CompiledHkOk26Lookup : IAgreementConfigLookup
    {
        private readonly AgreementRuleConfig _config;

        public CompiledHkOk26Lookup(AgreementRuleConfig? config = null) =>
            _config = config ?? CentralAgreementConfigs.GetConfig("HK", "OK26");

        public Task<AgreementRuleConfig> ResolveAsync(
            string orgId, string agreementCode, string okVersion, string? position, DateOnly asOf,
            CancellationToken ct = default) => Task.FromResult(_config);

        public Task<AgreementRuleConfig> ResolveCentralAsync(
            string agreementCode, string okVersion, DateOnly asOf, CancellationToken ct = default) =>
            Task.FromResult(_config);
    }

    /// <summary>Not used by <c>ComputeNormForProfileAsync</c> (the profile is handed in).</summary>
    private sealed class NoProfileResolver : IEmploymentProfileResolver
    {
        public Task<EmploymentProfile?> GetByEmployeeIdAtAsync(string employeeId, DateOnly asOfDate, CancellationToken ct = default) =>
            Task.FromResult<EmploymentProfile?>(null);
    }
}
