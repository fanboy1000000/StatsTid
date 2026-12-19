using System.Reflection;
using StatsTid.Infrastructure;

namespace StatsTid.Tests.Unit.Worklist;

/// <summary>
/// S148 / TASK-14823-T (AC-C2h, the Unit half; the page's Danish label is TASK-14824's vitest) - the worklist knows
/// the reason "a configuration changed" (<c>CONFIG_PUBLISHED</c>): an unknown reason is refused when a writer appends
/// a trigger, so the kind must be among the known ones.
///
/// <para>
/// The kind is written as a literal, never through <c>WorklistTriggerKinds.ConfigPublished</c>, so a wrong constant
/// fails the fact and the fact compiles against code that lacks the constant.
/// </para>
/// </summary>
public sealed class WorklistTriggerKindsTests
{
    /// <summary>
    /// <b>R (Unit).</b> <c>CONFIG_PUBLISHED</c> is a known trigger kind.
    /// <para><b>Red conditions.</b> Before TASK-14823 <c>IsKnown("CONFIG_PUBLISHED")</c> returns false, so the assertion
    /// fails; a changed spelling of the constant fails it too. The block half of this fact (nothing a configuration
    /// change lists is ever refused a recalculation) retired with the block mechanism (S150 R-D91).</para>
    /// </summary>
    [Fact]
    public void ConfigPublished_IsAKnownKind()
    {
        Assert.True(WorklistTriggerKinds.IsKnown("CONFIG_PUBLISHED"));
    }

    /// <summary>
    /// <b>R (Unit; was F against the TASK-15071 base).</b> The known trigger kinds are exactly these ten, as literals: the
    /// three corrections of dated history, the transfer, the employment window, a configuration publish, a Skema save
    /// into a settled year, a customary day, an HR-facts change and a flex-cap exception. A kind that was a retired
    /// week rule's own (a reopened month flagging the month after it) is not among them, and no constant may be added
    /// or left without being listed here. The literals come from the worklist's contract (ADR-040 D8, ADR-043 D6),
    /// not from reading the constants.
    /// <para><b>Red conditions.</b> On the TASK-15071 base the class declares an eleventh constant, so the reflected set
    /// has eleven members and the set comparison fails; a constant added without an entry here fails it too; an
    /// <c>IsKnown</c> that forgets one of the ten trips the per-kind assertion.</para>
    /// </summary>
    [Fact]
    public void KnownKinds_AreExactlyTheTen_AndEachIsKnown()
    {
        var expected = new[]
        {
            "AGREEMENT_CODE_CHANGE", "CONFIG_PUBLISHED", "CUSTOMARY_DAY_CHANGE", "EMPLOYMENT_CATEGORY_CHANGE",
            "EMPLOYMENT_WINDOW_CHANGE", "FLEX_CAP_EXCEPTION_CHANGE", "HR_FACTS_CHANGE", "ORGANISATION_TRANSFER",
            "PROFILE_CHANGE", "SKEMA_SAVE",
        };

        var declared = typeof(WorklistTriggerKinds)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(expected, declared);
        foreach (var kind in expected)
        {
            Assert.True(WorklistTriggerKinds.IsKnown(kind), kind);
        }
    }
}
