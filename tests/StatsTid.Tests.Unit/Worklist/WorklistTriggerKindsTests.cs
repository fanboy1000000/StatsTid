using System.Reflection;
using StatsTid.Infrastructure;

namespace StatsTid.Tests.Unit.Worklist;

/// <summary>
/// S148 / TASK-14823-T (AC-C2h, the Unit half; the page's Danish label is TASK-14824's vitest) - the worklist knows
/// the reason "a configuration changed" (<c>CONFIG_PUBLISHED</c>) and that reason never stops HR recalculating.
///
/// <para>
/// <b>In plain language.</b> A configuration saved with a past date puts paid months on HR's worklist under a new
/// reason. The worklist must accept that reason (an unknown reason is refused), and it must not tell HR that the
/// month cannot be recalculated: a configuration change touches no wage-type key, so nothing blocks. The control is
/// an agreement-code change in the middle of a week, which no longer blocks either (payroll pays a month part by part,
/// ADR-043 stage 1); it is kept as the control so the "no block" answer is shown to hold on the date the retired
/// week rule used to refuse.
/// </para>
///
/// <para>
/// The kind is written as a literal, never through <c>WorklistTriggerKinds.ConfigPublished</c>, so a wrong constant
/// fails the fact and the fact compiles against code that lacks the constant.
/// </para>
/// </summary>
public sealed class WorklistTriggerKindsTests
{
    /// <summary>
    /// <b>F (Unit; red on the TASK-15071 base).</b> <c>CONFIG_PUBLISHED</c> is a known trigger kind and derives no
    /// recalculation block, on Wednesday 3 June 2026, and so does the control kind <c>AGREEMENT_CODE_CHANGE</c> on the
    /// same date (a mid-week day the retired week rule blocked).
    /// <para><b>Red conditions.</b> Before TASK-14823 <c>IsKnown("CONFIG_PUBLISHED")</c> returns false, so the first
    /// assertion fails. On the TASK-15071 base (<c>f31d9397</c>) the control answers <c>QUAL-209</c>, so
    /// <c>Assert.Null</c> on it fails. The <c>CONFIG_PUBLISHED</c> null alone also holds for any unknown kind; the first
    /// assertion is what makes it mean "known and never blocks".</para>
    /// </summary>
    [Fact]
    public void ConfigPublished_KnownAndDerivesNoBlock()
    {
        Assert.True(WorklistTriggerKinds.IsKnown("CONFIG_PUBLISHED"));

        var wednesdayInsideJune = new DateOnly(2026, 6, 3);
        Assert.Equal(DayOfWeek.Wednesday, wednesdayInsideJune.DayOfWeek);
        Assert.Null(
            BackdateWorklistDerivation.RecalcBlockedByForTrigger("AGREEMENT_CODE_CHANGE", wednesdayInsideJune, 2026, 6));
        Assert.Null(BackdateWorklistDerivation.RecalcBlockedByForTrigger("CONFIG_PUBLISHED", wednesdayInsideJune, 2026, 6));
    }

    /// <summary>
    /// <b>F (Unit; red on the TASK-15071 base).</b> The known trigger kinds are exactly these ten, as literals: the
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
    public void KnownKinds_AreExactlyTheTen_AndEachDerivesNoBlock()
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
            Assert.Null(BackdateWorklistDerivation.RecalcBlockedByForTrigger(kind, new DateOnly(2026, 9, 8), 2026, 9));
        }
    }
}
