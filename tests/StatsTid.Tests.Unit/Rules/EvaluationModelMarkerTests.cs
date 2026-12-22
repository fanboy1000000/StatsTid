using StatsTid.RuleEngine.Api.Rules;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// The evaluation-model marker a replay must match (<c>replay-evaluation-model-changed</c>, ADR-016 D10).
/// Re-homed here from the retired fingerprint tests (S148 TASK-14830: the fingerprint check is gone, the
/// marker stays). Kind R: a regression pin on an existing constant. What fails when the arithmetic
/// changes under an unchanged marker is <see cref="FrozenMonthTests"/> (QUAL-307): bump the string here together
/// with a new capture of the frozen months.
/// </summary>
public sealed class EvaluationModelMarkerTests
{
    [Fact]
    public void Timeline_EvaluationModel_IsMonthlyNormV1()
    {
        // The marker a replay must match (`replay-evaluation-model-changed`, refinement A7). Changing
        // the arithmetic means bumping this string on purpose; changing the string by accident would
        // make every stored manifest read as "arithmetic changed".
        //
        // S147 T3 (QUAL-231): v1 -> v2 (test renamed from ..._IsWeeklyTimelineV1). Kind R (a regression pin, re-pinned).
        // Why v2: a stored SICK_DAY and the stored child's-sick-day codes are now credited toward the norm
        // (Statens arbejdstidsaftale § 7 nr. 2; AbsenceClassification), so the same hours give a different
        // flex closing than under v1, and a manifest recorded under v1 must be refused on replay, never
        // silently re-read under the new rule (ADR-016 D10).
        //
        // S148 S0-2 (R-24): v2 -> v3 (renamed from ..._IsWeeklyTimelineV2). Kind F ("v3" fails on the base, which
        // returns v2). Why v3: the child's call-home day (CHILD_SICK_CALL_HOME) is a credited absence code, so a
        // period holding call-home hours closes differently than v2 would close it; a manifest recorded under
        // v2 is refused on replay (ADR-016 D10).
        //
        // S150 r3.1 P-5: v3 -> v4 (renamed from ..._IsWeeklyTimelineV3). Kind F ("v4" fails on the base, which
        // returns v3; AC-0.11). Why v4: a day's absences now share the day's planned hours minus the hours
        // worked (DayAllocation, QUAL-284), so a month holding an absence stored above its day closes
        // differently than v3 would close it; a manifest recorded under v3 is refused on replay by name
        // (ADR-016 D10). Red conditions: any other value of the constant fails the exact-string assertion.
        //
        // S150 r3.1 S1-2: v4 -> v1 (renamed from ..._IsWeeklyTimelineV4; the marker's name changes with the
        // arithmetic: weekly-timeline-vN became monthly-norm-v1). Kind F ("monthly-norm-v1" fails on the base,
        // which returns weekly-timeline-v4; AC-2.20). Why v1: the engine judges the calendar month, not
        // Monday-Sunday weeks: the norm is 7.40 h per working day minus the weekday holidays, every hour above it
        // is flex, and no overtime, merarbejde or supplement line is produced, so a month recorded under
        // weekly-timeline-v4 closes differently and is refused on replay by name (ADR-016 D10; the v4 manifest
        // fact is Replay_V4ManifestUnderV1Engine_RefusesReplayEvaluationModelChanged). Red conditions: any other
        // value of the constant fails the exact-string assertion.
        Assert.Equal("monthly-norm-v1", MonthlyTimelineCore.EvaluationModel); // S150 r3.1 S1-2: v4 -> v1
    }
}
