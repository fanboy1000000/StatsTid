using StatsTid.Tests.Shared;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Models;
using StatsTid.Integrations.Payroll.Services;

namespace StatsTid.Tests.Regression;

public class RegressionTests
{
    private static EmploymentProfile CreateProfile(string agreement, string okVersion = "OK24") => new()
    {
        EmployeeId = "EMP001",
        AgreementCode = agreement,
        OkVersion = okVersion,
        EmploymentCategory = "Standard",
        PartTimeFraction = 1.0m
    };

    private static TimeEntry CreateEntry(DateOnly date, decimal hours, string agreement = "AC", string okVersion = "OK24") => new()
    {
        EmployeeId = "EMP001",
        Date = date,
        Hours = hours,
        AgreementCode = agreement,
        OkVersion = okVersion
    };

    private static readonly DateOnly Monday = new(2024, 4, 8);
    private static readonly DateOnly Sunday = Monday.AddDays(6);

    // S145 TASK-14505-T: OvertimeRule.Evaluate, every public NormCheckRule.Evaluate* and
    // FlexBalanceRule.Evaluate were retired by R8/R34. Each is now one result of the monthly core, run
    // as a legacy call: a one-piece timeline [periodStart, periodEnd] at the profile's fraction and
    // the given config, with NO settlement cutoff (a cutoff means "this person left on this day" and closes
    // the balance in a LEAVER exit; these are stayers' facts, as RuleRegistry.LegacyTimeline sends them).
    // S150 TASK-15031-T: re-pinned (the helper sent the period end as the cutoff). Every period in this
    // class is exactly one Monday-Sunday week, so the per-day norm and thresholds sum to the old
    // weekly figures (37.00 / 37.00 / 40.00 full-time; the week of 8 April 2024 holds no public holiday, so the month norm equals the weekday sum) and no expected value below changes.
    private static TimelineCoreResult RunCore(
        EmploymentProfile profile,
        IReadOnlyList<TimeEntry> entries,
        IReadOnlyList<AbsenceEntry> absences,
        DateOnly periodStart,
        DateOnly periodEnd,
        AgreementRuleConfig config,
        decimal previousFlexBalance,
        TimelineNormMode? forcedNormMode = null) =>
        MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            profile.EmployeeId,
            periodStart,
            periodEnd,
            null,
            [new ResolvedPiece(periodStart, periodEnd, profile.PartTimeFraction, config)],
            entries,
            absences,
            previousFlexBalance,
            forcedNormMode));

    private static CalculationResult EvaluateOvertime(
        EmploymentProfile profile,
        IReadOnlyList<TimeEntry> entries,
        DateOnly periodStart,
        DateOnly periodEnd,
        AgreementRuleConfig config) =>
        RunCore(profile, entries, [], periodStart, periodEnd, config, 0m).Overtime;

    // The weekly mode forced (R34) forces the month norm on every day (S150 TASK-15073-T: re-pinned, the row reports
    // no norm period). The result keeps the NORM_CHECK_37H id (the core's default NormRuleId).
    private static CalculationResult EvaluateNorm(
        EmploymentProfile profile,
        IReadOnlyList<TimeEntry> entries,
        DateOnly periodStart,
        DateOnly periodEnd,
        AgreementRuleConfig config,
        TimelineNormMode? forcedNormMode) =>
        RunCore(profile, entries, [], periodStart, periodEnd, config, 0m, forcedNormMode).Norm;

    private static FlexBalanceResult EvaluateFlex(
        EmploymentProfile profile,
        IReadOnlyList<TimeEntry> entries,
        IReadOnlyList<AbsenceEntry> absences,
        DateOnly periodStart,
        DateOnly periodEnd,
        AgreementRuleConfig config,
        decimal previousBalance) =>
        RunCore(profile, entries, absences, periodStart, periodEnd, config, previousBalance).Flex;

    /// <summary>
    /// Regression 1: Same inputs evaluated under OK24 and OK26 must produce structurally
    /// identical results (since OK26 is a placeholder with identical values).
    /// </summary>
    [Fact]
    public void OkVersionTransition_OK24ToOK26_RecalculatesCorrectly()
    {
        var entriesOk24 = Enumerable.Range(0, 5)
            .Select(i => CreateEntry(Monday.AddDays(i), 8m, "HK", "OK24"))
            .ToList();
        var entriesOk26 = Enumerable.Range(0, 5)
            .Select(i => CreateEntry(Monday.AddDays(i), 8m, "HK", "OK26"))
            .ToList();

        var profileOk24 = CreateProfile("HK", "OK24");
        var profileOk26 = CreateProfile("HK", "OK26");

        var configOk24 = EngineConfigRequests.Config("HK", "OK24");
        var configOk26 = EngineConfigRequests.Config("HK", "OK26");

        var overtimeOk24 = EvaluateOvertime(profileOk24, entriesOk24, Monday, Sunday, configOk24);
        var overtimeOk26 = EvaluateOvertime(profileOk26, entriesOk26, Monday, Sunday, configOk26);

        Assert.Equal(overtimeOk24.LineItems.Count, overtimeOk26.LineItems.Count);
        for (int i = 0; i < overtimeOk24.LineItems.Count; i++)
        {
            Assert.Equal(overtimeOk24.LineItems[i].TimeType, overtimeOk26.LineItems[i].TimeType);
            Assert.Equal(overtimeOk24.LineItems[i].Hours, overtimeOk26.LineItems[i].Hours);
            Assert.Equal(overtimeOk24.LineItems[i].Rate, overtimeOk26.LineItems[i].Rate);
        }

        // S150 TASK-15030-T: the line lists are empty now (r3.1 REF:20), so the loop above compares nothing; the
        // arithmetic that carries the comparison is flex: 5 x 8 = 40.00 h against 37.00 h is +3.00 under either version.
        Assert.Equal(3.00m, EvaluateFlex(profileOk24, entriesOk24, [], Monday, Sunday, configOk24, 0m).Delta);
        Assert.Equal(3.00m, EvaluateFlex(profileOk26, entriesOk26, [], Monday, Sunday, configOk26, 0m).Delta);
    }

    /// <summary>
    /// Regression 2: Replaying the same inputs must produce identical results (determinism).
    /// </summary>
    [Fact]
    public void HistoricalReplay_ProducesSameResult()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");
        var entries = Enumerable.Range(0, 5)
            .Select(i => CreateEntry(Monday.AddDays(i), 7.8m))
            .ToList();

        var result1 = EvaluateOvertime(profile, entries, Monday, Sunday, config);
        var result2 = EvaluateOvertime(profile, entries, Monday, Sunday, config);

        Assert.Equal(result1.LineItems.Count, result2.LineItems.Count);
        for (int i = 0; i < result1.LineItems.Count; i++)
        {
            Assert.Equal(result1.LineItems[i].TimeType, result2.LineItems[i].TimeType);
            Assert.Equal(result1.LineItems[i].Hours, result2.LineItems[i].Hours);
            Assert.Equal(result1.LineItems[i].Rate, result2.LineItems[i].Rate);
        }

        // S150 TASK-15030-T: the line lists are empty now (r3.1 REF:20); the replayed arithmetic is flex:
        // 5 x 7.8 = 39.00 h against 37.00 h is +2.00, the same both times.
        var flex1 = EvaluateFlex(profile, entries, [], Monday, Sunday, config, 0m);
        var flex2 = EvaluateFlex(profile, entries, [], Monday, Sunday, config, 0m);
        Assert.Equal(2.00m, flex1.Delta);
        Assert.Equal(flex1.NewBalance, flex2.NewBalance);
    }

    /// <summary>
    /// Regression 3: After a retroactive correction (additional entry), new calculation
    /// produces a different (updated) result.
    ///
    /// <para>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20: the correction no longer produces an overtime line, it moves flex).
    /// Kind F (master returns OVERTIME_50 after the correction). By hand: 5 x 7.4 = 37.00 h against the week's norm
    /// 37.00 h is flex delta 0; the added 2 h on Monday make 39.00 h, delta +2.00; no overtime line either time.
    /// </para>
    /// </summary>
    [Fact]
    public void RetroactiveCorrection_UpdatesCalculation()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");

        var entries = Enumerable.Range(0, 5)
            .Select(i => CreateEntry(Monday.AddDays(i), 7.4m))
            .ToList();

        var resultBefore = EvaluateOvertime(profile, entries, Monday, Sunday, config);
        Assert.Empty(resultBefore.LineItems); // Exactly at norm
        Assert.Equal(0m, EvaluateFlex(profile, entries, [], Monday, Sunday, config, 0m).Delta);

        // Retroactive correction: add 2 extra hours on Monday
        entries.Add(CreateEntry(Monday, 2m));

        var resultAfter = EvaluateOvertime(profile, entries, Monday, Sunday, config);
        Assert.Empty(resultAfter.LineItems); // S150 TASK-15030-T: re-pinned (was NotEmpty: the hours are flex, not overtime)
        Assert.Equal(2.00m, EvaluateFlex(profile, entries, [], Monday, Sunday, config, 0m).Delta);
    }

    /// <summary>
    /// Regression 4: AC employees must NEVER produce OVERTIME_50 or OVERTIME_100.
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20: no MERARBEJDE line either). Kind F (master returns MERARBEJDE 23.00 h).
    /// By hand: 5 x 12 = 60.00 h against 37.00 h: no line of any overtime kind, flex delta +23.00.
    /// </summary>
    [Fact]
    public void AC_NeverProducesOvertime()
    {
        var profile = CreateProfile("AC");
        var config = EngineConfigRequests.Config("AC", "OK24");
        var entries = Enumerable.Range(0, 5)
            .Select(i => CreateEntry(Monday.AddDays(i), 12m))
            .ToList();

        var result = EvaluateOvertime(profile, entries, Monday, Sunday, config);

        Assert.DoesNotContain(result.LineItems, li => li.TimeType == OvertimeTypes.Overtime50);
        Assert.DoesNotContain(result.LineItems, li => li.TimeType == OvertimeTypes.Overtime100);
        Assert.Empty(result.LineItems); // S150 TASK-15030-T: re-pinned (was Contains MERARBEJDE)
        Assert.Equal(23.00m, EvaluateFlex(profile, entries, [], Monday, Sunday, config, 0m).Delta);
    }

    /// <summary>
    /// Regression 5: HK employees produce overtime, not merarbejde.
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20: HK produces no overtime line either; the excess is flex). Kind F
    /// (master returns OVERTIME_50). By hand: 5 x 9 = 45.00 h against 37.00 h: no line, flex delta +8.00. Renamed from
    /// HK_ProducesOvertime_NotMerarbejde.
    /// </summary>
    [Fact]
    public void HK_ProducesNoOvertimeAndNoMerarbejde_TheExcessIsFlex()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");
        var entries = Enumerable.Range(0, 5)
            .Select(i => CreateEntry(Monday.AddDays(i), 9m))
            .ToList();

        var result = EvaluateOvertime(profile, entries, Monday, Sunday, config);

        Assert.DoesNotContain(result.LineItems, li => li.TimeType == OvertimeTypes.Merarbejde);
        Assert.Empty(result.LineItems); // S150 TASK-15030-T: re-pinned (was Contains OVERTIME_50)
        Assert.Equal(8.00m, EvaluateFlex(profile, entries, [], Monday, Sunday, config, 0m).Delta);
    }

    /// <summary>
    /// Regression 6: 100 iterations produce identical results (determinism proof).
    /// </summary>
    [Fact]
    public void DeterminismProof_100Iterations_IdenticalResults()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");
        var entries = Enumerable.Range(0, 5)
            .Select(i => CreateEntry(Monday.AddDays(i), 8.5m))
            .ToList();

        var referenceResult = EvaluateOvertime(profile, entries, Monday, Sunday, config);

        for (int run = 0; run < 100; run++)
        {
            var result = EvaluateOvertime(profile, entries, Monday, Sunday, config);

            Assert.Equal(referenceResult.LineItems.Count, result.LineItems.Count);
            for (int i = 0; i < referenceResult.LineItems.Count; i++)
            {
                Assert.Equal(referenceResult.LineItems[i].TimeType, result.LineItems[i].TimeType);
                Assert.Equal(referenceResult.LineItems[i].Hours, result.LineItems[i].Hours);
                Assert.Equal(referenceResult.LineItems[i].Rate, result.LineItems[i].Rate);
            }

            // S150 TASK-15030-T: the line lists are empty now (r3.1 REF:20); flex carries the determinism proof:
            // 5 x 8.5 = 42.50 h against 37.00 h is +5.50 on every run.
            Assert.Equal(5.50m, EvaluateFlex(profile, entries, [], Monday, Sunday, config, 0m).Delta);
        }
    }

    // --- Sprint 4: Payroll Chain Regression Tests ---

    private static AbsenceEntry CreateAbsence(DateOnly date, string type, decimal hours = 7.4m, string agreement = "AC", string okVersion = "OK24") => new()
    {
        EmployeeId = "EMP001",
        Date = date,
        AbsenceType = type,
        Hours = hours,
        AgreementCode = agreement,
        OkVersion = okVersion
    };

    /// <summary>
    /// Regression 7: AC employee full payroll chain — produces MERARBEJDE (not OVERTIME),
    /// no supplements, and each line item traces to a rule.
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20: no MERARBEJDE line; the 8 h are flex, which the fact already asserted).
    /// Kind F (master returns MERARBEJDE 8.00 at 1.0). By hand: 45.00 - 37.00 = 8.00 h of flex. Renamed from
    /// PayrollChain_ACEmployee_ProducesMerarbejde_NoOvertime.
    /// </summary>
    [Fact]
    public void PayrollChain_ACEmployee_ProducesNoMerarbejde_NoOvertime()
    {
        var profile = CreateProfile("AC");
        var config = EngineConfigRequests.Config("AC", "OK24");

        // AC employee works 45 hours in a week (5 days x 9h)
        var entries = Enumerable.Range(0, 5)
            .Select(i => CreateEntry(Monday.AddDays(i), 9m))
            .ToList();
        var absences = new List<AbsenceEntry>();

        // Run the norm, supplement, overtime, absence and flex results in sequence (S150 TASK-15093-T: the absence
        // rule is the configured one, bounded by each day's planned hours less the hours worked)
        var normResult = EvaluateNorm(profile, entries, Monday, Sunday, config, TimelineNormMode.Weekly);
        var supplementResult = SupplementRule.Evaluate(profile, entries, Monday, Sunday, config);
        var overtimeResult = EvaluateOvertime(profile, entries, Monday, Sunday, config);
        var absenceResult = AbsenceRule.Evaluate(profile, absences, Monday, Sunday, config, entries);
        var flexResult = EvaluateFlex(profile, entries, absences, Monday, Sunday, config, 0m);

        // S150 TASK-15030-T: re-pinned (was: AC must produce MERARBEJDE, not OVERTIME): the overtime result has no line at all
        Assert.Empty(overtimeResult.LineItems);
        Assert.DoesNotContain(overtimeResult.LineItems, li => li.TimeType == OvertimeTypes.Merarbejde);
        Assert.DoesNotContain(overtimeResult.LineItems, li => li.TimeType == OvertimeTypes.Overtime50);
        Assert.DoesNotContain(overtimeResult.LineItems, li => li.TimeType == OvertimeTypes.Overtime100);

        // AC has all supplements disabled
        Assert.Empty(supplementResult.LineItems);

        // Verify each result traces to the correct rule
        Assert.Equal(NormCheckRule.RuleId, normResult.RuleId);
        Assert.Equal(SupplementRule.RuleId, supplementResult.RuleId);
        Assert.Equal(OvertimeRule.RuleId, overtimeResult.RuleId);
        // S150 TASK-15093-T (R-D92): kind R (the configured call is on the parent). The rule-id assertion is red under 15093-T/L-11 (the result stamps another id); the empty-list assertion is not mutation-proven (no realistic mutation adds a line for no absence). No absence is recorded, so the one
        // arithmetic has nothing to pay: the result names ABSENCE_CALC and carries no line.
        Assert.Equal(AbsenceRule.RuleId, absenceResult.RuleId);
        Assert.Empty(absenceResult.LineItems);

        // Flex should reflect the excess
        Assert.Equal(8m, flexResult.Delta);
    }

    /// <summary>
    /// Regression 8: HK employee full payroll chain — produces OVERTIME_50, OVERTIME_100,
    /// and EVENING_SUPPLEMENT. No MERARBEJDE.
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20, S1-10: no overtime and no timed supplement line in stage 1; the
    /// hours are flex). Kind F (master returns OVERTIME_50 3 h, OVERTIME_100 2 h and an EVENING_SUPPLEMENT line). By
    /// hand: 4 x 8 + 10 = 42.00 h against 37.00 h: flex delta +5.00. Renamed from
    /// PayrollChain_HKEmployee_ProducesOvertime_WithSupplements.
    /// </summary>
    [Fact]
    public void PayrollChain_HKEmployee_ProducesNoOvertimeAndNoSupplementLines()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");

        // HK employee works 42 hours: 5 days, some with evening hours
        // Mon-Thu: 8h (8:00-16:00), Fri: 10h (8:00-18:00) including evening
        var entries = new List<TimeEntry>
        {
            new() { EmployeeId = "EMP001", Date = Monday, Hours = 8m, StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(16, 0), AgreementCode = "HK", OkVersion = "OK24" },
            new() { EmployeeId = "EMP001", Date = Monday.AddDays(1), Hours = 8m, StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(16, 0), AgreementCode = "HK", OkVersion = "OK24" },
            new() { EmployeeId = "EMP001", Date = Monday.AddDays(2), Hours = 8m, StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(16, 0), AgreementCode = "HK", OkVersion = "OK24" },
            new() { EmployeeId = "EMP001", Date = Monday.AddDays(3), Hours = 8m, StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(16, 0), AgreementCode = "HK", OkVersion = "OK24" },
            new() { EmployeeId = "EMP001", Date = Monday.AddDays(4), Hours = 10m, StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(18, 0), AgreementCode = "HK", OkVersion = "OK24" },
        };
        var absences = new List<AbsenceEntry>();

        // Run all rules
        var normResult = EvaluateNorm(profile, entries, Monday, Sunday, config, TimelineNormMode.Weekly);
        var supplementResult = SupplementRule.Evaluate(profile, entries, Monday, Sunday, config);
        var overtimeResult = EvaluateOvertime(profile, entries, Monday, Sunday, config);
        var flexResult = EvaluateFlex(profile, entries, absences, Monday, Sunday, config, 0m);

        // S150 TASK-15030-T: re-pinned (was: 3 h OVERTIME_50 + 2 h OVERTIME_100 and an evening supplement for Friday
        // 17:00-18:00). Total = 42h, norm = 37h: no overtime line, no merarbejde line, no supplement line; 5 h flex.
        Assert.Empty(overtimeResult.LineItems);
        Assert.Empty(supplementResult.LineItems);
        Assert.Equal(5m, flexResult.Delta);

        // Verify rule IDs
        Assert.Equal(OvertimeRule.RuleId, overtimeResult.RuleId);
        Assert.Equal(SupplementRule.RuleId, supplementResult.RuleId);
    }

    /// <summary>
    /// Regression 9: All 3 new absence types (SPECIAL_HOLIDAY_ALLOWANCE, CHILD_SICK_DAY_2,
    /// CHILD_SICK_DAY_3 — S147 T3 (QUAL-231): the stored spelling, was the numbered "CHILD_SICK_2"/"_3") produce correct time types and grant norm credit.
    /// <para>
    /// S150 TASK-15093-T (R-D92), kind R (the configured call and the core are on the parent; red by 15093-T/L-3): HK OK24 full-timer,
    /// a 7.4 h row on each of Monday 8, Tuesday 9 and Wednesday 10 April 2024, no work. Planned = 37.0 / 5 = 7.40 each
    /// day, room 7.40, so three lines of min(7.4, 7.40) = 7.40, rate 1.0, in order; the week's credit is
    /// 3 x 7.40 = 22.20.
    /// </para>
    /// <para><b>Red conditions.</b> A wrong time type, hours or order; the credit sum (read through the monthly core)
    /// differing from 22.20 (15093-T/L-5, L-1: only the next fact tells these apart, as every row here fits its day).</para>
    /// </summary>
    [Fact]
    public void PayrollChain_AbsenceScenarios_AllNewTypesCorrect()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");

        var absences = new List<AbsenceEntry>
        {
            CreateAbsence(Monday, AbsenceTypes.SpecialHolidayAllowance, 7.4m, "HK"),
            CreateAbsence(Monday.AddDays(1), AbsenceTypes.ChildSick2, 7.4m, "HK"),
            CreateAbsence(Monday.AddDays(2), AbsenceTypes.ChildSick3, 7.4m, "HK"),
        };

        var result = AbsenceRule.Evaluate(profile, absences, Monday, Sunday, config, []);

        Assert.True(result.Success);
        Assert.Equal(3, result.LineItems.Count);

        // Verify time type mappings
        Assert.Equal("SPECIAL_HOLIDAY_ALLOWANCE", result.LineItems[0].TimeType);
        Assert.Equal("CHILD_SICK_DAY_2", result.LineItems[1].TimeType);
        Assert.Equal("CHILD_SICK_DAY_3", result.LineItems[2].TimeType);

        // All three must grant norm credit: 7.40 x 3, as the monthly core credits them
        var normCredits = EvaluateFlex(profile, [], absences, Monday, Sunday, config, 0m).AbsenceNormCredits;
        Assert.Equal(22.20m, normCredits);

        // Verify each line item has correct hours
        foreach (var li in result.LineItems)
        {
            Assert.Equal(7.40m, li.Hours);
            Assert.Equal(1.0m, li.Rate);
        }

        // Verify the rule ID
        Assert.Equal(AbsenceRule.RuleId, result.RuleId);
    }

    /// <summary>
    /// S150 TASK-15093-T (R-D92, W3c-4), kind R (red by 15093-T/L-1, L-4, L-5): the bound case of <see cref="PayrollChain_AbsenceScenarios_AllNewTypesCorrect"/>.
    /// The same three 7.4 h rows with 3.00 h worked on the Monday only: Monday's room = 7.40 - 3.00 = 4.40, so the lines
    /// are 4.40, 7.40, 7.40 and the week's credit is 4.40 + 7.40 + 7.40 = 19.20.
    /// <para><b>Red conditions.</b> Lines or credit at the stored hours (7.40 first line; 22.20 credit): 15093-T/L-1 (both), L-4 (the line), L-5 (the credit).</para>
    /// </summary>
    [Fact]
    public void PayrollChain_AbsenceScenarios_DayBoundCutsTheMondayRow()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");
        var absences = new List<AbsenceEntry>
        {
            CreateAbsence(Monday, AbsenceTypes.SpecialHolidayAllowance, 7.4m, "HK"),
            CreateAbsence(Monday.AddDays(1), AbsenceTypes.ChildSick2, 7.4m, "HK"),
            CreateAbsence(Monday.AddDays(2), AbsenceTypes.ChildSick3, 7.4m, "HK"),
        };
        var entries = new List<TimeEntry> { CreateEntry(Monday, 3.00m, "HK") };

        var result = AbsenceRule.Evaluate(profile, absences, Monday, Sunday, config, entries);

        Assert.Equal(new[] { 4.40m, 7.40m, 7.40m }, result.LineItems.Select(li => li.Hours).ToArray());
        Assert.Equal(19.20m, EvaluateFlex(profile, entries, absences, Monday, Sunday, config, 0m).AbsenceNormCredits);
    }

    /// <summary>
    /// Regression 10: Flex payout produces FLEX_PAYOUT line item when balance exceeds the local plus cap
    /// and the institution agreed to pay it 1:1.
    /// S150 TASK-15031-T: re-pinned (r3.1 S1-7, ADR-043 D6, RQ-j: the automatic payout above the central
    /// flex cap is retired; a FLEX_PAYOUT line exists only as the configured 1:1 action). Kind F (the
    /// old rule paid with no configuration). AC OK24 with FlexPlusCapHours 150 and FlexAboveCapAction PAY_1_1,
    /// previous = 145, works 45h (5 x 9) → delta 45 - 37 = 8 → raw 153; the cap test removes 3.00, state PAID_1_1,
    /// one FLEX_PAYOUT line of 3.00 h, rate 1.0, dated the period's last day; closing 150.
    /// Identity: 145 + 8 - 3 - 0 + 0 = 150.
    /// </summary>
    [Fact]
    public void PayrollChain_FlexPayout_ProducesLineItem()
    {
        var profile = CreateProfile("AC");
        var config = EngineConfigRequests.With(
            EngineConfigRequests.With(EngineConfigRequests.Config("AC", "OK24"), nameof(AgreementRuleConfig.FlexPlusCapHours), (decimal?)150m),
            nameof(AgreementRuleConfig.FlexAboveCapAction), "PAY_1_1");

        // AC employee works 45h in a week
        var entries = Enumerable.Range(0, 5)
            .Select(i => CreateEntry(Monday.AddDays(i), 9m))
            .ToList();
        var absences = new List<AbsenceEntry>();

        // Previous balance = 145
        var core = RunCore(profile, entries, absences, Monday, Sunday, config, 145m);
        var flexResult = core.Flex;

        // Delta = 45 - 37 = 8, raw = 145 + 8 = 153, the cap test removes 3 and pays it 1:1
        Assert.Equal(150m, flexResult.NewBalance);
        Assert.Equal(3m, flexResult.ExcessForPayout);

        var payoutItem = Assert.Single(core.FlexPayouts);
        Assert.Equal("FLEX_PAYOUT", payoutItem.TimeType);
        Assert.Equal(3m, payoutItem.Hours);
        Assert.Equal(1.0m, payoutItem.Rate);
        Assert.Equal(Sunday, payoutItem.Date);
    }

    /// <summary>
    /// Regression 11: Traceability proof — every line item from every rule can be attributed
    /// to a RuleId. This is the end-to-end traceability guarantee for the payroll chain.
    /// </summary>
    [Fact]
    public void PayrollChain_TraceabilityProof_EveryLineItemHasRuleId()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");

        // S150 TASK-15030-T: re-pinned (r3.1 REF:20, S1-10: overtime and supplement carry no line). Kind F (master has
        // lines from NORM_CHECK_37H, OVERTIME_CALC, SUPPLEMENT_CALC and ABSENCE_CALC). Now the lines trace to exactly
        // two rules: NORM_CHECK_37H (one NORMAL_HOURS per entry) and ABSENCE_CALC (the vacation, 7.4 h), and the
        // overtime and supplement results are line-free.
        // HK employee works 42h with evening hours, plus one vacation day absence
        // Mon-Wed: 10h each (8-18), Thu: 12h (10-22, includes evening), Fri: vacation
        // Total worked = 42h, above 37h norm → overtime triggered
        var entries = new List<TimeEntry>
        {
            new() { EmployeeId = "EMP001", Date = Monday, Hours = 10m, StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(18, 0), AgreementCode = "HK", OkVersion = "OK24" },
            new() { EmployeeId = "EMP001", Date = Monday.AddDays(1), Hours = 10m, StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(18, 0), AgreementCode = "HK", OkVersion = "OK24" },
            new() { EmployeeId = "EMP001", Date = Monday.AddDays(2), Hours = 10m, StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(18, 0), AgreementCode = "HK", OkVersion = "OK24" },
            new() { EmployeeId = "EMP001", Date = Monday.AddDays(3), Hours = 12m, StartTime = new TimeOnly(10, 0), EndTime = new TimeOnly(22, 0), AgreementCode = "HK", OkVersion = "OK24" },
        };

        var absences = new List<AbsenceEntry>
        {
            CreateAbsence(Monday.AddDays(4), AbsenceTypes.Vacation, 7.4m, "HK")
        };

        // Run all 5 rules (S150 TASK-15093-T: the absence rule is the configured one; the Friday vacation has no
        // entry that day, so its room is the whole 7.40 h day)
        var normResult = EvaluateNorm(profile, entries, Monday, Sunday, config, TimelineNormMode.Weekly);
        var supplementResult = SupplementRule.Evaluate(profile, entries, Monday, Sunday, config);
        var overtimeResult = EvaluateOvertime(profile, entries, Monday, Sunday, config);
        var absenceResult = AbsenceRule.Evaluate(profile, absences, Monday, Sunday, config, entries);
        var flexResult = EvaluateFlex(profile, entries, absences, Monday, Sunday, config, 50m);

        // Collect all results with their rule IDs
        var allResults = new List<CalculationResult>
        {
            normResult,
            supplementResult,
            overtimeResult,
            absenceResult
        };

        // Every result must have a non-empty RuleId
        foreach (var result in allResults)
        {
            Assert.False(string.IsNullOrEmpty(result.RuleId),
                $"Result for {result.EmployeeId} has empty RuleId");
        }

        // Collect all line items with their source rule
        var allLineItemsWithRules = new List<(string RuleId, CalculationLineItem Item)>();
        foreach (var result in allResults)
        {
            foreach (var item in result.LineItems)
            {
                allLineItemsWithRules.Add((result.RuleId, item));
            }
        }

        // Add the flex payout lines if any (S150 TASK-15031-T: re-pinned, GetPayoutLineItem is retired; the
        // core returns the 1:1 lines, none here because no plus cap is configured)
        foreach (var payoutItem in RunCore(profile, entries, absences, Monday, Sunday, config, 50m).FlexPayouts)
        {
            allLineItemsWithRules.Add((FlexBalanceRule.RuleId, payoutItem));
        }

        // Line items come from the norm and absence rules only
        // S150 TASK-15093-T: kind R. The Friday 12 April vacation of 7.4 h, no entry that day: planned 37.0 / 5 = 7.40,
        // room 7.40, one ABSENCE_CALC line of min(7.4, 7.40) = 7.40.
        var absenceLine = Assert.Single(absenceResult.LineItems);
        Assert.Equal(("VACATION", 7.40m), (absenceLine.TimeType, absenceLine.Hours));
        var distinctRules = allLineItemsWithRules.Select(x => x.RuleId).Distinct().OrderBy(r => r, StringComparer.Ordinal).ToList();
        Assert.Equal(new[] { AbsenceRule.RuleId, NormCheckRule.RuleId }, distinctRules);

        // Every single line item must trace to a valid rule
        foreach (var (ruleId, item) in allLineItemsWithRules)
        {
            Assert.False(string.IsNullOrEmpty(ruleId),
                $"Line item {item.TimeType} on {item.Date} has no RuleId");
            Assert.False(string.IsNullOrEmpty(item.TimeType),
                $"Line item from {ruleId} on {item.Date} has no TimeType");
        }

        // Verify we have the expected known rules
        Assert.Contains(NormCheckRule.RuleId, distinctRules);
        Assert.DoesNotContain(OvertimeRule.RuleId, distinctRules);
        Assert.DoesNotContain(SupplementRule.RuleId, distinctRules);
        Assert.Contains(AbsenceRule.RuleId, distinctRules);
    }

    // --- Sprint 5: On-Call Duty & Retroactive Correction Regression Tests ---

    private static AgreementRuleConfig CreateOnCallConfig(string agreement, bool enabled, decimal rate = 0.33m)
    {
        var baseConfig = EngineConfigRequests.Config(agreement, "OK24");
        return new AgreementRuleConfig
        {
            AgreementCode = baseConfig.AgreementCode,
            OkVersion = baseConfig.OkVersion,
            WeeklyNormHours = baseConfig.WeeklyNormHours,
            HasOvertime = baseConfig.HasOvertime,
            HasMerarbejde = baseConfig.HasMerarbejde,
            EveningSupplementEnabled = baseConfig.EveningSupplementEnabled,
            NightSupplementEnabled = baseConfig.NightSupplementEnabled,
            WeekendSupplementEnabled = baseConfig.WeekendSupplementEnabled,
            HolidaySupplementEnabled = baseConfig.HolidaySupplementEnabled,
            OnCallDutyEnabled = enabled,
            OnCallDutyRate = rate,
        };
    }

    private static TimeEntry CreateOnCallEntry(DateOnly date, decimal hours, string agreement = "HK") => new()
    {
        EmployeeId = "EMP001",
        Date = date,
        Hours = hours,
        ActivityType = "ON_CALL",
        AgreementCode = agreement,
        OkVersion = "OK24"
    };

    /// <summary>
    /// Regression 12: AC on-call duty is always disabled — AC employees must never produce
    /// ON_CALL_DUTY line items regardless of the entries provided.
    /// </summary>
    [Fact]
    public void OnCallDuty_AC_AlwaysDisabled_NeverProducesLineItems()
    {
        var profile = CreateProfile("AC");
        var config = CreateOnCallConfig("AC", enabled: false);

        var entries = new List<TimeEntry>
        {
            CreateOnCallEntry(Monday, 8m, "AC"),
            CreateOnCallEntry(Monday.AddDays(1), 12m, "AC"),
            CreateOnCallEntry(Monday.AddDays(2), 4m, "AC"),
        };

        var result = OnCallDutyRule.Evaluate(profile, entries, Monday, Sunday, config);

        Assert.True(result.Success);
        Assert.Empty(result.LineItems);
        Assert.DoesNotContain(result.LineItems, li => li.TimeType == "ON_CALL_DUTY");
    }

    /// <summary>
    /// Regression 13: HK on-call duty produces correct ON_CALL_DUTY time type that maps
    /// to SLS wage code 0710. Verifies agreement fidelity and traceability.
    /// </summary>
    [Fact]
    public void OnCallDuty_HK_Enabled_ProducesCorrectTimeType()
    {
        var profile = CreateProfile("HK");
        var config = CreateOnCallConfig("HK", enabled: true, rate: 0.33m);

        var entries = new List<TimeEntry>
        {
            CreateOnCallEntry(Monday, 8m),
            CreateOnCallEntry(Monday.AddDays(2), 12m),
        };

        var result = OnCallDutyRule.Evaluate(profile, entries, Monday, Sunday, config);

        Assert.True(result.Success);
        Assert.Equal(OnCallDutyRule.RuleId, result.RuleId);
        Assert.Equal(2, result.LineItems.Count);

        // All line items must be ON_CALL_DUTY (mappable to SLS 0710)
        Assert.All(result.LineItems, li =>
        {
            Assert.Equal("ON_CALL_DUTY", li.TimeType);
            Assert.Equal(0.33m, li.Rate);
        });

        // Verify hours match input
        Assert.Equal(8m, result.LineItems[0].Hours);
        Assert.Equal(12m, result.LineItems[1].Hours);
    }

    /// <summary>
    /// Regression 14: Flex payout produces FLEX_PAYOUT line item with correct time type.
    /// This is the unified flex response pattern — the FLEX_PAYOUT time type must be
    /// consistent across the system for payroll mapping.
    /// S150 TASK-15031-T: re-pinned (as Regression 10: only the configured 1:1 action pays). Kind F. AC OK24,
    /// FlexPlusCapHours 150, FlexAboveCapAction PAY_1_1, previous 145, 5 x 10h = 50 → delta 13 → raw 158; removed 8.00
    /// paid 1:1, one FLEX_PAYOUT line of 8.00 h at rate 1.0, closing 150. Identity: 145 + 13 - 8 - 0 + 0 = 150.
    /// </summary>
    [Fact]
    public void FlexPayout_ProducesFlexPayoutTimeType()
    {
        var profile = CreateProfile("AC");
        var config = EngineConfigRequests.With(
            EngineConfigRequests.With(EngineConfigRequests.Config("AC", "OK24"), nameof(AgreementRuleConfig.FlexPlusCapHours), (decimal?)150m),
            nameof(AgreementRuleConfig.FlexAboveCapAction), "PAY_1_1");

        // AC employee works 50h in a week (excess will trigger payout)
        var entries = Enumerable.Range(0, 5)
            .Select(i => CreateEntry(Monday.AddDays(i), 10m))
            .ToList();
        var absences = new List<AbsenceEntry>();

        // Previous balance = 145, delta = 13 → raw = 158, clamped to 150, excess = 8
        var core = RunCore(profile, entries, absences, Monday, Sunday, config, 145m);
        var flexResult = core.Flex;

        Assert.Equal(150m, flexResult.NewBalance);
        Assert.Equal(8m, flexResult.ExcessForPayout);

        var payoutItem = Assert.Single(core.FlexPayouts);
        Assert.Equal("FLEX_PAYOUT", payoutItem.TimeType);
        Assert.Equal(8m, payoutItem.Hours);
        Assert.Equal(1.0m, payoutItem.Rate);
    }

    /// <summary>
    /// Regression 15: CorrectionExportLine diff calculation is correct when comparing
    /// previous and corrected PayrollExportLines. Verifies retroactive correction
    /// arithmetic integrity.
    /// </summary>
    [Fact]
    public void CorrectionExportLine_DiffMatchesBetweenOriginalAndCorrected()
    {
        // Original: 3h overtime at 1.5x = 4.50 amount
        var originalLine = new PayrollExportLine
        {
            EmployeeId = "EMP001",
            WageType = "1020",
            Hours = 3.0m,
            Amount = 4.5m,
            PeriodStart = Monday,
            PeriodEnd = Sunday,
            OkVersion = "OK24",
            SourceRuleId = "OVERTIME_CALC",
            SourceTimeType = "OVERTIME_50"
        };

        // Corrected: 5h overtime at 1.5x = 7.50 amount
        var correctedLine = new PayrollExportLine
        {
            EmployeeId = "EMP001",
            WageType = "1020",
            Hours = 5.0m,
            Amount = 7.5m,
            PeriodStart = Monday,
            PeriodEnd = Sunday,
            OkVersion = "OK24",
            SourceRuleId = "OVERTIME_CALC",
            SourceTimeType = "OVERTIME_50"
        };

        // Build the correction line
        var correction = new CorrectionExportLine
        {
            EmployeeId = originalLine.EmployeeId,
            WageType = originalLine.WageType,
            OriginalHours = originalLine.Hours,
            CorrectedHours = correctedLine.Hours,
            DifferenceHours = correctedLine.Hours - originalLine.Hours,
            OriginalAmount = originalLine.Amount,
            CorrectedAmount = correctedLine.Amount,
            DifferenceAmount = correctedLine.Amount - originalLine.Amount,
            PeriodStart = originalLine.PeriodStart,
            PeriodEnd = originalLine.PeriodEnd,
            OkVersion = originalLine.OkVersion,
            SourceRuleId = originalLine.SourceRuleId,
            SourceTimeType = originalLine.SourceTimeType
        };

        // Verify diff arithmetic
        Assert.Equal(2.0m, correction.DifferenceHours);
        Assert.Equal(3.0m, correction.DifferenceAmount);
        Assert.Equal(correction.CorrectedHours - correction.OriginalHours, correction.DifferenceHours);
        Assert.Equal(correction.CorrectedAmount - correction.OriginalAmount, correction.DifferenceAmount);

        // Verify traceability
        Assert.Equal("OVERTIME_CALC", correction.SourceRuleId);
        Assert.Equal("OVERTIME_50", correction.SourceTimeType);
    }
}
