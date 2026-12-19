using System.Reflection;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Shared;

namespace StatsTid.Tests.Unit;

public class AbsenceRuleTests
{
    private static EmploymentProfile CreateProfile(decimal partTime = 1.0m) => new()
    {
        EmployeeId = "EMP001",
        AgreementCode = "AC",
        OkVersion = "OK24",
        EmploymentCategory = "Standard",
        PartTimeFraction = partTime
    };

    private static AbsenceEntry CreateAbsence(DateOnly date, string type, decimal hours = 7.4m) => new()
    {
        EmployeeId = "EMP001",
        Date = date,
        AbsenceType = type,
        Hours = hours,
        AgreementCode = "AC",
        OkVersion = "OK24"
    };

    private static TimeEntry Worked(DateOnly date, decimal hours) => new()
    {
        EmployeeId = "EMP001",
        Date = date,
        Hours = hours,
        AgreementCode = "AC",
        OkVersion = "OK24"
    };

    private static readonly DateOnly Monday = new(2024, 4, 8);

    // S150 TASK-15093-T (R-D92): the one absence arithmetic, on the compiled AC OK24 configuration (weekly norm
    // 37.0, no credit basis, no office hours: a day's planned hours are 37.0 x fraction / 5, ADR-043 D2).
    private static CalculationResult Evaluate(
        EmploymentProfile profile, IReadOnlyList<AbsenceEntry> absences, params TimeEntry[] entries) =>
        AbsenceRule.Evaluate(profile, absences, Monday, Monday.AddDays(6), EngineConfigRequests.ConfigFor(profile), entries);

    // The week's flex result through the monthly core, one piece on the flex scheme (what the stored-hours sums
    // used to answer, now on the bounded figures): AbsenceNormCredits and NormHours.
    private static FlexBalanceResult Flex(
        EmploymentProfile profile, IReadOnlyList<AbsenceEntry> absences, params TimeEntry[] entries) =>
        new RuleRegistry().EvaluateFlexBalance(
            profile, entries, absences, Monday, Monday.AddDays(6), 0m, EngineConfigRequests.ConfigFor(profile));

    [Fact]
    public void Vacation_GrantsNormCredit()
    {
        Assert.True(AbsenceRule.GrantsNormCredit(AbsenceTypes.Vacation));
    }

    [Fact]
    public void LeaveWithoutPay_DoesNotGrantNormCredit()
    {
        Assert.False(AbsenceRule.GrantsNormCredit(AbsenceTypes.LeaveWithoutPay));
    }

    /// <summary>
    /// S150 TASK-15093-T (R-D92, AC-3.8 clause 3), kind R (the configured Evaluate is on the parent and gives these figures, so the fact passes there; it is red under 15093-T/L-10 (no lines), the only mutation that turns its VACATION assertions red; L-3's fixed "VACATION" cannot). By hand (ADR-043 D2, r3.1 P-1):
    /// planned = 37.0 x 1.0 / 5 = 7.40; no work, so room = max(0, 7.40 - 0) = 7.40; one line = min(7.4, 7.40) = 7.40.
    /// <para><b>Red conditions.</b> 15093-T/L-10 (the configured Evaluate returns no lines): Assert.Single fails. L-3 does not redden it (its fixed type is "VACATION").</para>
    /// </summary>
    [Fact]
    public void Vacation_ProducesVacationTimeType()
    {
        var result = Evaluate(CreateProfile(), [CreateAbsence(Monday, AbsenceTypes.Vacation, 7.4m)]);

        Assert.True(result.Success);
        var line = Assert.Single(result.LineItems);
        Assert.Equal("VACATION", line.TimeType);
        Assert.Equal(7.40m, line.Hours);
    }

    /// <summary>
    /// S150 TASK-15093-T, kind R. As above for the child's first sick day: the line is the code itself, 7.40 h, rate 1.0.
    /// </summary>
    [Fact]
    public void ChildSick_ProducesCorrectTimeType()
    {
        var result = Evaluate(CreateProfile(), [CreateAbsence(Monday, AbsenceTypes.ChildSick1, 7.4m)]);

        var line = Assert.Single(result.LineItems);
        Assert.Equal("CHILD_SICK_DAY", line.TimeType);
        Assert.Equal(7.40m, line.Hours);
        Assert.Equal(1.0m, line.Rate);
    }

    /// <summary>
    /// S150 TASK-15093-T, kind R. Same derivation: 7.40.
    /// </summary>
    [Fact]
    public void Evaluate_ChildSick2_ProducesCorrectTimeType()
    {
        var result = Evaluate(CreateProfile(), [CreateAbsence(Monday, AbsenceTypes.ChildSick2, 7.4m)]);

        Assert.True(result.Success);
        var line = Assert.Single(result.LineItems);
        Assert.Equal("CHILD_SICK_DAY_2", line.TimeType);
        Assert.Equal(7.40m, line.Hours);
        Assert.Equal(1.0m, line.Rate);
    }

    /// <summary>S150 TASK-15093-T, kind R. Same derivation: 7.40.</summary>
    [Fact]
    public void Evaluate_ChildSick3_ProducesCorrectTimeType()
    {
        var result = Evaluate(CreateProfile(), [CreateAbsence(Monday, AbsenceTypes.ChildSick3, 7.4m)]);

        Assert.True(result.Success);
        var line = Assert.Single(result.LineItems);
        Assert.Equal("CHILD_SICK_DAY_3", line.TimeType);
        Assert.Equal(7.40m, line.Hours);
        Assert.Equal(1.0m, line.Rate);
    }

    /// <summary>S150 TASK-15093-T, kind R. Same derivation: 7.40.</summary>
    [Fact]
    public void Evaluate_SpecialHolidayAllowance_ProducesCorrectTimeType()
    {
        var result = Evaluate(CreateProfile(), [CreateAbsence(Monday, AbsenceTypes.SpecialHolidayAllowance, 7.4m)]);

        Assert.True(result.Success);
        var line = Assert.Single(result.LineItems);
        Assert.Equal("SPECIAL_HOLIDAY_ALLOWANCE", line.TimeType);
        Assert.Equal(7.40m, line.Hours);
        Assert.Equal(1.0m, line.Rate);
    }

    /// <summary>
    /// S150 TASK-15093-T (the bound case of the five facts above), kind R. 3.00 h worked that Monday: room =
    /// max(0, 7.40 - 3.00) = 4.40, so a 7.4 h row is paid min(7.4, 4.40) = 4.40 h, whatever the code.
    /// <para><b>Red conditions.</b> A line at the stored 7.40 (15093-T/L-1: the allocation ignores worked hours;
    /// L-4: the pay line reads the stored hours).</para>
    /// </summary>
    [Theory]
    [InlineData(AbsenceTypes.Vacation, "VACATION")]
    [InlineData(AbsenceTypes.ChildSick1, "CHILD_SICK_DAY")]
    [InlineData(AbsenceTypes.ChildSick2, "CHILD_SICK_DAY_2")]
    [InlineData(AbsenceTypes.ChildSick3, "CHILD_SICK_DAY_3")]
    [InlineData(AbsenceTypes.SpecialHolidayAllowance, "SPECIAL_HOLIDAY_ALLOWANCE")]
    public void Evaluate_WithHoursWorkedThatDay_LineIsTheRoomLeft(string type, string code)
    {
        var result = Evaluate(CreateProfile(), [CreateAbsence(Monday, type, 7.4m)], Worked(Monday, 3.00m));

        var line = Assert.Single(result.LineItems);
        Assert.Equal(code, line.TimeType);
        Assert.Equal(4.40m, line.Hours);
        Assert.Equal(1.0m, line.Rate);
    }

    /// <summary>
    /// S150 TASK-15093-T fix c1 (kind R: the configured Evaluate filters on the parent too). Only absences inside
    /// [periodStart, periodEnd] are paid. Period Tuesday 9 to Thursday 11 April 2024, a 7.4 h vacation on each of
    /// Monday 8 (the day before), Wednesday 10 (inside) and Friday 12 (the day after), no work: planned 7.40 each day,
    /// so without the filter three lines of 7.40; with it exactly one, Wednesday 10 April, 7.40.
    /// <para><b>Red conditions.</b> 15093-T/L-12 (the period filter removed from Evaluate): three lines.</para>
    /// </summary>
    [Fact]
    public void Evaluate_AbsencesOutsideThePeriod_GiveNoLine()
    {
        var profile = CreateProfile();
        var absences = new List<AbsenceEntry>
        {
            CreateAbsence(Monday, AbsenceTypes.Vacation),
            CreateAbsence(Monday.AddDays(2), AbsenceTypes.Vacation),
            CreateAbsence(Monday.AddDays(4), AbsenceTypes.Vacation),
        };

        var result = AbsenceRule.Evaluate(
            profile, absences, Monday.AddDays(1), Monday.AddDays(3), EngineConfigRequests.ConfigFor(profile), []);

        var line = Assert.Single(result.LineItems);
        Assert.Equal((Monday.AddDays(2), 7.40m), (line.Date, line.Hours));
    }

    /// <summary>
    /// S150 TASK-15093-T, kind R. The bound is a ceiling, not a price: 2.00 h stored on an empty 7.40 h day stays
    /// min(2.00, 7.40) = 2.00. Red if a row is allocated the day's whole planned hours instead of its own (15093-T/L-8): 7.40.
    /// </summary>
    [Fact]
    public void Evaluate_StoredHoursBelowTheRoom_AreKept()
    {
        var result = Evaluate(CreateProfile(), [CreateAbsence(Monday, AbsenceTypes.Vacation, 2.00m)]);

        Assert.Equal(2.00m, Assert.Single(result.LineItems).Hours);
    }

    /// <summary>
    /// S150 TASK-15093-T, kind R. A 0.5 part-timer's 0-hour vacation stands for one day at the fraction:
    /// DayNorm.ForWeekday(37.0, 0.5) = 3.70, and the day's planned hours are 37.0 x 0.5 / 5 = 3.70, so the line is
    /// min(3.70, 3.70) = 3.70. Bound case: 1.00 h worked, room = 3.70 - 1.00 = 2.70, line 2.70.
    /// <para><b>Red conditions.</b> A 0-hour row paid as 0 h (15093-T/L-2) gives no line, so the first assertion
    /// fails; a work-blind allocation (L-1) pays 3.70 for the second (2.70 expected).</para>
    /// </summary>
    [Fact]
    public void PartTime_ProRatedAbsenceHours()
    {
        var profile = CreateProfile(partTime: 0.5m);
        var absences = new List<AbsenceEntry> { CreateAbsence(Monday, AbsenceTypes.Vacation, 0m) }; // 0 = use default

        var result = Evaluate(profile, absences);
        Assert.True(result.Success);
        Assert.Equal(3.70m, Assert.Single(result.LineItems).Hours);

        var bound = Evaluate(profile, absences, Worked(Monday, 1.00m));
        Assert.Equal(2.70m, Assert.Single(bound.LineItems).Hours);
    }

    // --- Sprint 4: New absence type tests ---

    [Fact]
    public void SpecialHolidayAllowance_GrantsNormCredit()
    {
        Assert.True(AbsenceRule.GrantsNormCredit(AbsenceTypes.SpecialHolidayAllowance));
    }

    [Fact]
    public void ChildSick2_GrantsNormCredit()
    {
        Assert.True(AbsenceRule.GrantsNormCredit(AbsenceTypes.ChildSick2));
    }

    [Fact]
    public void ChildSick3_GrantsNormCredit()
    {
        Assert.True(AbsenceRule.GrantsNormCredit(AbsenceTypes.ChildSick3));
    }

    [Theory]
    [InlineData(AbsenceTypes.SickDay)] // S147 T3 (QUAL-231): a paid sick day is credited (Statens arbejdstidsaftale § 7 nr. 2); new row
    [InlineData("VACATION")]
    [InlineData("CARE_DAY")]
    [InlineData(AbsenceTypes.ChildSick1)] // S147 T3 (QUAL-231): "CHILD_SICK_1" -> the stored spelling "CHILD_SICK_DAY"
    [InlineData(AbsenceTypes.ChildSick2)] // S147 T3 (QUAL-231): "CHILD_SICK_2" -> "CHILD_SICK_DAY_2"
    [InlineData(AbsenceTypes.ChildSick3)] // S147 T3 (QUAL-231): "CHILD_SICK_3" -> "CHILD_SICK_DAY_3"
    [InlineData("PARENTAL_LEAVE")]
    [InlineData("SENIOR_DAY")]
    [InlineData("SPECIAL_HOLIDAY_ALLOWANCE")]
    [InlineData("LEAVE_WITH_PAY")]
    public void AllPaidAbsenceTypes_GrantNormCredit(string absenceType)
    {
        Assert.True(AbsenceRule.GrantsNormCredit(absenceType));
    }

    // --- The week's credit and norm reduction, as the monthly core counts them (S150 TASK-15093-T, R-D92) ---
    // Each fact reads FlexBalanceResult.AbsenceNormCredits (the paid absences' allocated hours) and NormHours
    // (the window's norm days less unpaid leave's allocated hours). The window 8-14 April 2024 holds five
    // working days: 5 x 7.40 = 37.00 (full-time), 5 x 3.70 = 18.50 (0.5). Every figure below is derived by hand
    // from ADR-043 D2 / r3.1 P-1; each fact's second block is the day bound biting.

    /// <summary>
    /// Kind R (the stored-hours sum was deleted; this is its figure on the bounded arithmetic, which the core already has). Vacation Monday +
    /// care day Tuesday, no work: 7.40 + 7.40 = 14.80. Bound: 3.00 h worked Monday, vacation gets 4.40, so
    /// 4.40 + 7.40 = 11.80. <b>Red conditions.</b> 15093-T/L-5 (the core credits stored hours) gives 14.80 for the bound
    /// assertion; 15093-T/L-1 gives it too.
    /// </summary>
    [Fact]
    public void NormCreditHours_IncludesVacationAndCareDay()
    {
        var absences = new List<AbsenceEntry>
        {
            CreateAbsence(Monday, AbsenceTypes.Vacation, 7.4m),
            CreateAbsence(Monday.AddDays(1), AbsenceTypes.CareDay, 7.4m),
        };

        Assert.Equal(14.80m, Flex(CreateProfile(), absences).AbsenceNormCredits);
        Assert.Equal(11.80m, Flex(CreateProfile(), absences, Worked(Monday, 3.00m)).AbsenceNormCredits);
    }

    /// <summary>
    /// Kind R. Vacation Monday + unpaid leave Tuesday, no work: credits 7.40, norm 37.00 - 7.40 = 29.60.
    /// Bound: 3.00 h worked Monday: credits 4.40, the Tuesday leave is unbound by work, norm still 29.60.
    /// </summary>
    [Fact]
    public void NormCreditHours_ExcludesLeaveWithoutPay()
    {
        var absences = new List<AbsenceEntry>
        {
            CreateAbsence(Monday, AbsenceTypes.Vacation, 7.4m),
            CreateAbsence(Monday.AddDays(1), AbsenceTypes.LeaveWithoutPay, 7.4m),
        };

        var plain = Flex(CreateProfile(), absences);
        Assert.Equal(7.40m, plain.AbsenceNormCredits);
        Assert.Equal(29.60m, plain.NormHours);

        var bound = Flex(CreateProfile(), absences, Worked(Monday, 3.00m));
        Assert.Equal(4.40m, bound.AbsenceNormCredits);
        Assert.Equal(29.60m, bound.NormHours);
    }

    /// <summary>
    /// Kind R. Unpaid leave Monday alone, no work: norm 37.00 - 7.40 = 29.60. Bound: 3.00 h worked that Monday, the
    /// leave takes at most 7.40 - 3.00 - 0 = 4.40, so the norm is 37.00 - 4.40 = 32.60.
    /// <b>Red conditions.</b> 15093-T/L-9 (the core reduces the norm by the stored hours): 29.60 for the bound assertion.
    /// </summary>
    [Fact]
    public void NormReduction_FromLeaveWithoutPay()
    {
        var absences = new List<AbsenceEntry> { CreateAbsence(Monday, AbsenceTypes.LeaveWithoutPay, 7.4m) };

        Assert.Equal(29.60m, Flex(CreateProfile(), absences).NormHours);
        Assert.Equal(32.60m, Flex(CreateProfile(), absences, Worked(Monday, 3.00m)).NormHours);
    }

    // --- S66 / TASK-6607 / ADR-032 P6 — payroll/norm-credit byte-identical pin ---

    /// <summary>
    /// ADR-032 P6 / Census C: the norm credit is UNTOUCHED by the consumption (feriedage) cutover — a 0.5
    /// part-timer's defaulted VACATION day credits exactly 3.70 h (her norm is 5 x 3.70 = 18.50). S150 TASK-15093-T
    /// (kind R): now read through the core. Bound: 1.00 h worked that Monday: room 3.70 - 1.00 = 2.70, credits 2.70.
    /// </summary>
    [Fact]
    public void PartTime_NormCreditHours_StillSevenPointFourTimesFraction_Unchanged()
    {
        var profile = CreateProfile(partTime: 0.5m);
        var absences = new List<AbsenceEntry> { CreateAbsence(Monday, AbsenceTypes.Vacation, 0m) };

        var plain = Flex(profile, absences);
        Assert.Equal(3.70m, plain.AbsenceNormCredits);
        Assert.Equal(18.50m, plain.NormHours);
        Assert.Equal(2.70m, Flex(profile, absences, Worked(Monday, 1.00m)).AbsenceNormCredits);
    }

    /// <summary>
    /// ADR-032 P6: a FULL-TIME employee's norm credit is unchanged: an explicit 7.4 h VACATION day credits 7.40 h.
    /// S150 TASK-15093-T (kind R): through the core. Bound: 3.00 h worked that Monday: 4.40.
    /// </summary>
    [Fact]
    public void FullTime_NormCreditHours_Unchanged()
    {
        var absences = new List<AbsenceEntry> { CreateAbsence(Monday, AbsenceTypes.Vacation, 7.4m) };

        Assert.Equal(7.40m, Flex(CreateProfile(1.0m), absences).AbsenceNormCredits);
        Assert.Equal(4.40m, Flex(CreateProfile(1.0m), absences, Worked(Monday, 3.00m)).AbsenceNormCredits);
    }

    /// <summary>
    /// AC-3.8 clause 2 (kind F, Unit; S150 TASK-15093-T, W3c-15). The engine has one absence arithmetic: the type's
    /// public static methods are exactly the five below (the list is TASK-15093's report, not a run of the code), with
    /// one <c>Evaluate</c>, which takes the agreement configuration and the time entries. No stored-hours sum, no
    /// overload without them.
    /// <para><b>Red conditions (on the parent <c>16a628b5</c>).</b> Eight methods: a second <c>Evaluate</c> and the
    /// two sums, so the name list and the one-<c>Evaluate</c> assertion both fail. Mutation 15093-T/L-6 re-adds a
    /// public static <c>Evaluate</c> overload and turns it red.</para>
    /// </summary>
    [Fact]
    public void AbsenceRule_HasOneEvaluate_AndNoStoredHoursSum()
    {
        var methods = typeof(AbsenceRule)
            .GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .ToList();

        Assert.Equal(
            new[] { "DefaultHoursForZeroHourAbsence", "EffectiveHours", "Evaluate", "GrantsNormCredit", "ReducesNorm" },
            methods.Select(m => m.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray());

        var evaluate = Assert.Single(methods, m => m.Name == "Evaluate");
        var parameterTypes = evaluate.GetParameters().Select(p => p.ParameterType).ToList();
        Assert.Contains(typeof(AgreementRuleConfig), parameterTypes);
        Assert.Contains(typeof(IReadOnlyList<TimeEntry>), parameterTypes);
    }
}
