using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.Validation;

/// <summary>
/// SEC-033 — pins the valid-norm-period set as the SharedKernel <see cref="AgreementRuleConfig.ValidNormPeriodWeeks"/>
/// constant. Its location is what lets Backend.Api validate norm-period input WITHOUT referencing
/// RuleEngine.Api (ARCHITECTURE.md hard rule #2).
///
/// <para>
/// S150 TASK-15073-T: retired (the two theories <c>InSetValues_AreHonoured</c> and
/// <c>OutOfSetValues_FallBackToOneWeek_BehaviourPreserved</c>, 11 cases, and their helper). They pinned that the
/// norm check honoured a value in the set and fell back to one week outside it, read off the norm period the
/// result reported. The norm row now reports the calendar month's norm and no norm period (ADR-043 D1), so
/// the behaviour they preserved is gone; what survives of the row is pinned by
/// <c>NormCheckRuleTests.MonthNorm_*</c>. The set itself is configuration, which the configuration task
/// retires.
/// </para>
/// </summary>
public class NormPeriodWeeksConstantTests
{
    [Fact]
    public void ValidNormPeriodWeeks_IsExactlyTheDomainSet()
    {
        Assert.Equal(new[] { 1, 2, 4, 8, 12 }, AgreementRuleConfig.ValidNormPeriodWeeks.OrderBy(w => w));
    }
}
