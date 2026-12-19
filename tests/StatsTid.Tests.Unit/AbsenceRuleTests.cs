using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Models;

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

    private static readonly DateOnly Monday = new(2024, 4, 8);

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

    // --- S66 / TASK-6607 / ADR-032 P6 — payroll/norm-credit byte-identical pin ---
}
