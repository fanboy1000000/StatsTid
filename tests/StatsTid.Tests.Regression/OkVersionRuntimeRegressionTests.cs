using StatsTid.Tests.Shared;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Regression;

// ---------------------------------------------------------------------------
// OK-version resolution at the OK24 to OK26 transition (ADR-003).
//
// What is here: the date lookup (OkVersionResolver) at the boundaries, and one
// calculation in which the TEST splits a straddling period and hands each
// segment its own OK config. No endpoint, service or database is run.
// Where the real chain is tested: Payroll/OkTransitionFlexChainTests.cs; the
// OK version on a retroactive correction: Unit/Payroll/OkVersionCanonicalizationTests.cs.
// ---------------------------------------------------------------------------
public class OkVersionRuntimeRegressionTests
{
    // Re-used fixtures mirroring RegressionTests.cs
    private static EmploymentProfile CreateProfile(string agreement, string okVersion) => new()
    {
        EmployeeId = "EMP001",
        AgreementCode = agreement,
        OkVersion = okVersion,
        EmploymentCategory = "Standard",
        PartTimeFraction = 1.0m
    };

    private static TimeEntry CreateEntry(DateOnly date, decimal hours, string agreement, string okVersion) => new()
    {
        EmployeeId = "EMP001",
        Date = date,
        Hours = hours,
        AgreementCode = agreement,
        OkVersion = okVersion
    };

    // S145 TASK-14505-T: OvertimeRule.Evaluate was retired by R8. A legacy single-period overtime
    // call is now the Overtime result of the weekly core: a one-piece timeline [periodStart,
    // periodEnd] at the profile's fraction and the given config, with the settlement cutoff on the
    // no settlement cutoff (a stayer's call). // S150 TASK-15031-T: re-pinned (the helper sent the period end as the settlement cutoff, which now means "this person left on this day" and closes the balance in a LEAVER exit; this is a stayer's fact, so it sends none; no figure of this class changes).
    // The window is the evaluated window: only the days inside it are evaluated.
    private static CalculationResult EvaluateOvertime(
        EmploymentProfile profile,
        IReadOnlyList<TimeEntry> entries,
        DateOnly periodStart,
        DateOnly periodEnd,
        AgreementRuleConfig config) =>
        MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            profile.EmployeeId,
            periodStart,
            periodEnd,
            null,
            [new ResolvedPiece(periodStart, periodEnd, profile.PartTimeFraction, config)],
            entries,
            [],
            0m)).Overtime;

    // S150 TASK-15030-T: the same legacy call's flex result (the overtime result no longer carries a line).
    private static FlexBalanceResult EvaluateFlexOf(
        EmploymentProfile profile,
        IReadOnlyList<TimeEntry> entries,
        DateOnly periodStart,
        DateOnly periodEnd,
        AgreementRuleConfig config) =>
        MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            profile.EmployeeId, periodStart, periodEnd, null,
            [new ResolvedPiece(periodStart, periodEnd, profile.PartTimeFraction, config)], entries, [], 0m)).Flex;

    // -----------------------------------------------------------------------
    // 1. A date strictly before the OK24 → OK26 transition resolves to OK24.
    //    This is the ADR-003 invariant the Backend + Payroll resolvers rely on.
    // -----------------------------------------------------------------------
    [Fact]
    public void TimeEntry_BeforeOkTransition_ResolvesToOk24()
    {
        var resolved = OkVersionResolver.ResolveVersion(new DateOnly(2026, 3, 30));

        Assert.Equal("OK24", resolved);
    }

    // -----------------------------------------------------------------------
    // 2. The transition date itself (inclusive) resolves to OK26. This is
    //    the left boundary of the OK26 period (2026-04-01 .. 2028-03-31).
    // -----------------------------------------------------------------------
    [Fact]
    public void TimeEntry_OnOkTransitionDate_ResolvesToOk26()
    {
        var resolved = OkVersionResolver.ResolveVersion(new DateOnly(2026, 4, 1));

        Assert.Equal("OK26", resolved);
    }

    // -----------------------------------------------------------------------
    // 3. The last day under OK24 (2026-03-31) must still resolve to OK24 —
    //    the right boundary is inclusive. Protects against off-by-one drift.
    // -----------------------------------------------------------------------
    [Fact]
    public void TimeEntry_OneDayBeforeTransition_ResolvesToOk24()
    {
        var resolved = OkVersionResolver.ResolveVersion(new DateOnly(2026, 3, 31));

        Assert.Equal("OK24", resolved);
    }

    // -----------------------------------------------------------------------
    // 4. Dates before the earliest known OK period fall back to the earliest
    //    version (OK24). Historical data predating OK24 must not silently
    //    become OK26.
    // -----------------------------------------------------------------------
    [Fact]
    public void TimeEntry_DateBeforeOk24Start_ResolvesToOk24()
    {
        var resolved = OkVersionResolver.ResolveVersion(new DateOnly(2023, 12, 1));

        Assert.Equal("OK24", resolved);
    }

    // -----------------------------------------------------------------------
    // 5. Dates past the last known OK period fall forward to the latest
    //    version (OK26). Future-dated entries (e.g. planned shifts beyond
    //    the current agreement window) must take the most recent version.
    // -----------------------------------------------------------------------
    [Fact]
    public void TimeEntry_DateAfterOk26End_ResolvesToOk26()
    {
        var resolved = OkVersionResolver.ResolveVersion(new DateOnly(2030, 1, 1));

        Assert.Equal("OK26", resolved);
    }

    // -----------------------------------------------------------------------
    // 6. A caller-split period: entries before 2026-04-01 are evaluated under
    //    the OK24 config, entries on or after it under the OK26 config, each in
    //    its own window of the pure monthly core. The split is made HERE, by the
    //    test; the product's own split is tested in
    //    Payroll/OkTransitionFlexChainTests.cs.
    //
    //    Red conditions: a partial window judged against a full week's norm
    //    (the QUAL-186 defect) changes the two flex deltas. It names a type
    //    S145 creates (MonthlyTimelineCore), so RED is proven by mutation.
    // -----------------------------------------------------------------------
    [Fact]
    public void MonthlyCore_PeriodSplitByTheTestAtOkTransition_GivesEachSegmentItsOwnFlex()
    {
        var transitionDate = new DateOnly(2026, 4, 1);
        // Period: Mon 2026-03-30 .. Sun 2026-04-05 (straddles the transition)
        var periodStart = new DateOnly(2026, 3, 30);
        var periodEnd   = new DateOnly(2026, 4, 5);

        // Seven daily entries of 8h each across the whole period
        var allEntries = Enumerable.Range(0, 7)
            .Select(i => CreateEntry(periodStart.AddDays(i), 8m, "HK", okVersion: "ignored"))
            .ToList();

        // Split on transition (same logic as RetroactiveCorrectionService)
        var entriesBefore      = allEntries.Where(e => e.Date < transitionDate).ToList();
        var entriesOnOrAfter   = allEntries.Where(e => e.Date >= transitionDate).ToList();

        Assert.Equal(2, entriesBefore.Count);        // Mon, Tue (30-31 Mar)
        Assert.Equal(5, entriesOnOrAfter.Count);     // Wed..Sun (01-05 Apr)

        // Every entry in each partition must resolve to the expected OK version
        Assert.All(entriesBefore,
            e => Assert.Equal("OK24", OkVersionResolver.ResolveVersion(e.Date)));
        Assert.All(entriesOnOrAfter,
            e => Assert.Equal("OK26", OkVersionResolver.ResolveVersion(e.Date)));

        // Per-segment configs
        var configOk24 = EngineConfigRequests.Config("HK", "OK24");
        var configOk26 = EngineConfigRequests.Config("HK", "OK26");

        Assert.Equal("OK24", configOk24.OkVersion);
        Assert.Equal("OK26", configOk26.OkVersion);

        // Per-segment profiles (match RetroactiveCorrectionService split)
        var profileOk24 = CreateProfile("HK", "OK24");
        var profileOk26 = CreateProfile("HK", "OK26");

        // Evaluate each segment under its own window (the split service calls
        // CalculateAsync with segmentEnd1 = transitionDate - 1)
        var segment1End   = transitionDate.AddDays(-1);
        var segment2Start = transitionDate;

        var result1 = EvaluateOvertime(
            profileOk24, entriesBefore, periodStart, segment1End, configOk24);
        var result2 = EvaluateOvertime(
            profileOk26, entriesOnOrAfter, segment2Start, periodEnd, configOk26);

        // Both segments must succeed and carry the same RuleId (structural consistency)
        Assert.True(result1.Success);
        Assert.True(result2.Success);
        Assert.Equal(OvertimeRule.RuleId, result1.RuleId);
        Assert.Equal(OvertimeRule.RuleId, result2.RuleId);

        // Neither segment may contain line items tagged with the *other* version's
        // config (the rule result itself carries no OkVersion; this invariant is
        // indirectly asserted by the fact each was evaluated with the correct
        // config and entry set). What we CAN assert directly: each per-segment
        // line item's hours are accounted for within the partition that produced
        // it.
        //
        // Each segment is a legacy single-period call: a one-piece timeline over its OWN window,
        // settled on the window's last day. Under the week-by-week rule (owner rulings Q2 and Q3) a
        // window is judged against the norm and thresholds of ITS OWN weekdays, never against one
        // full 37 h week; judging 16 h against a full week's norm was the defect (QUAL-186), not
        // the specification. The figures, from the spec (HK: norm 37, thresholds 37 / 40; a weekday
        // carries 7.40 / 7.40 / 8.00):
        //   segment 1, Mon 30 - Tue 31 March (OK24): 2 weekdays, so norm 2 x 7.40 = 14.80 and the
        //     100% threshold 2 x 8.00 = 16.00; 16.00 h worked is 1.20 h over the norm, all of it in
        //     the 50% band.
        //   segment 2, Wed 1 - Sun 5 April (OK26): 3 weekdays, so norm 22.20 and threshold 24.00;
        //     40.00 h worked is 17.80 h over = OVERTIME_50 1.80 + OVERTIME_100 16.00, dated 5 April.
        //
        // S145 R8: labelled change 4 — a non-aligned legacy period is judged week by week; the 30–31 March segment settles on 31 March (norm 14.80, threshold 16.00)
        //
        // S150 TASK-15030-T: re-pinned (r3.1 REF:20, S1-3: no weekly overtime line; every hour above the month's norm
        // is flex). Kind F (master returns OVERTIME_50 1.20 dated 31 March for segment 1 and a non-empty list for
        // segment 2). By hand, each segment under its own config and entry set: segment 1 holds 2 weekdays, norm
        // 2 x 7.40 = 14.80, worked 16.00, flex delta +1.20; segment 2 holds 1 April (a Wednesday, 7.40) and the
        // holidays Skaerthorsdag 2 April and Langfredag 3 April (no norm), 4-5 April the weekend (no norm), so norm
        // 7.40, worked 5 x 8.00 = 40.00, flex delta +32.60. Neither carries an overtime line.
        Assert.Empty(result1.LineItems);
        Assert.Empty(result2.LineItems);
        Assert.Equal(1.20m, EvaluateFlexOf(profileOk24, entriesBefore, periodStart, segment1End, configOk24).Delta);
        Assert.Equal(32.60m, EvaluateFlexOf(profileOk26, entriesOnOrAfter, segment2Start, periodEnd, configOk26).Delta);

        // Structural consistency: both results share the same RuleId shape and
        // are distinct objects (no shared mutable state leaking across versions).
        Assert.NotSame(result1, result2);
    }
}
