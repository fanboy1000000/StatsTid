using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;
using static StatsTid.Tests.Unit.Payroll.EmploymentWindowPcsFixture;

namespace StatsTid.Tests.Unit.Payroll;

/// <summary>
/// S150 / TASK-15013-T (r3.1 P-7, P-8, P-12; R4, R5, R-D15, R-D16, R-D20, R-D22) - payroll cuts a month where a person's
/// flex membership changes, freezes each piece's membership and the day after the month, freezes each configuration run's
/// customary days, and never reads either source when it is not wired. Locally runnable (no database).
///
/// <para>
/// <b>In plain language.</b> If someone leaves the flex scheme on 16 March, March is cut there, so each part has one
/// membership, as a mid-month transfer already cuts a month. A change that does not change the answer (an overtime-regime
/// edit, or "not recorded" becoming an explicit "on") cuts nothing. Each part of the month records its membership; the last
/// part also records the membership on the first day of the next month (an exit sits in the month that holds the last day
/// on the scheme). Each part also records the institution's customary days on its days, one per day, with the paid mode.
/// A service built without either source refuses to calculate, by name, before it sends anything to the rule engine,
/// rather than quietly planning as if nobody ever changed membership and no institution had a custom.
/// </para>
///
/// <para>
/// <b>Where the expected values come from.</b> The cuts, the pieces, the day-after value and the customs are written out
/// from the spec (P-7's "a change date is a planner boundary; null = on", R-D20's day-after rule, P-12's precedence, R-D22's
/// exact-organisation rule), never read back from a run. Dates were checked: 1 March 2026 is a Sunday, 16 March a Monday,
/// 23 February a Monday.
/// </para>
/// </summary>
public sealed class MembershipBoundaryFreezeTests
{
    private const string Emp = "EMP-S150-15013-BF";

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private static HrFactsMembershipRow Row(DateOnly from, DateOnly? to, bool? on) => new(from, to, on);

    // ═════════════════════════════════════════════════════════════════════
    // The boundary (R5): a resolved membership change cuts the month; nothing else does
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/L-4).</b> P-7, R5: a resolved membership change inside the month is a segment boundary.
    /// On from Monday 2 March 2026, off from Monday 16 March: March is cut into 1 to 15 March and 16 to 31 March, and the
    /// cut is recorded as an <c>EmployeeProfileChange</c> (the cause a transfer is recorded under; no new cause exists).
    /// The row that starts on 2 March, answering on, changes nothing (the person was already on), so there is no cut there.
    /// <para><b>Red conditions.</b> L-4 (membership dates are not merged into the planner's profile-change dates) gives one
    /// segment, 1 to 31 March, so <c>Assert.Equal(2, segments)</c> fails.</para>
    /// </summary>
    [Fact]
    public async Task MembershipChange_CutsTheMonth_AtTheChangeDay_AsAnEmployeeProfileChange()
    {
        var plan = await PlanAsync(
            D(2026, 3, 1), D(2026, 3, 31),
            Row(D(2026, 3, 2), D(2026, 3, 16), true), Row(D(2026, 3, 16), null, false));

        Assert.Equal(
            new[] { (D(2026, 3, 1), D(2026, 3, 15)), (D(2026, 3, 16), D(2026, 3, 31)) },
            plan.Segments.Select(s => (s.StartDate, s.EndDate)).ToArray());
        Assert.All(plan.Segments, s => Assert.Equal(BoundaryCause.EmployeeProfileChange, s.BoundaryCause));
    }

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/L-4).</b> P-7, R5: two changes cut the month into three: off from Tuesday 10 March, on
    /// again from Tuesday 24 March gives 1 to 9, 10 to 23 and 24 to 31 March.
    /// <para><b>Red conditions.</b> L-4 gives one segment; a merge that kept only the first change gives two.</para>
    /// </summary>
    [Fact]
    public async Task TwoMembershipChanges_CutTheMonthIntoThree()
    {
        var plan = await PlanAsync(
            D(2026, 3, 1), D(2026, 3, 31),
            Row(D(2026, 3, 10), D(2026, 3, 24), false), Row(D(2026, 3, 24), null, true));

        Assert.Equal(
            new[] { (D(2026, 3, 1), D(2026, 3, 9)), (D(2026, 3, 10), D(2026, 3, 23)), (D(2026, 3, 24), D(2026, 3, 31)) },
            plan.Segments.Select(s => (s.StartDate, s.EndDate)).ToArray());
    }

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/M-38 and 15013-T/L-7).</b> R5 (the unit-level inversion of
    /// <c>EmployeeHrFactsTests.Edit_RegimeOnlySupersede_CreatesNoPayrollBoundary</c>): a row that changes only the overtime regime
    /// (same membership answer, dated Monday 16 March) adds NO boundary; nor does a null to explicit-on row on the same
    /// date. March stays one segment, 1 to 31 March.
    /// <para><b>Red conditions.</b> M-38 (one run per HR-facts row) makes the planner see a change on 16 March and cut
    /// there, so <c>Assert.Single</c> fails with two segments. A merge that took every HR-facts row's start as a boundary
    /// fails the same way; one that read null as off fails the null arm.</para>
    /// </summary>
    [Fact]
    public async Task RegimeOnlyRow_AndNullToExplicitOnRow_AddNoBoundary()
    {
        var regimeOnly = await PlanAsync(
            D(2026, 3, 1), D(2026, 3, 31),
            Row(D(2026, 3, 2), D(2026, 3, 16), true), Row(D(2026, 3, 16), null, true));
        var onlySegment = Assert.Single(regimeOnly.Segments);
        Assert.Equal((D(2026, 3, 1), D(2026, 3, 31)), (onlySegment.StartDate, onlySegment.EndDate));

        var nullToOn = await PlanAsync(
            D(2026, 3, 1), D(2026, 3, 31),
            Row(D(2026, 3, 2), D(2026, 3, 16), null), Row(D(2026, 3, 16), null, true));
        var onlyNullSegment = Assert.Single(nullToOn.Segments);
        Assert.Equal((D(2026, 3, 1), D(2026, 3, 31)), (onlyNullSegment.StartDate, onlyNullSegment.EndDate));
    }

    // ═════════════════════════════════════════════════════════════════════
    // The freeze of membership (P-7; R-D20)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/L-4).</b> P-7: each piece freezes the RESOLVED membership of its days, and a change
    /// cuts the context pieces too (the days before the month that complete its first week). March 2026 opens on a Sunday,
    /// so its week context is Monday 23 to Saturday 28 February. Membership: on until Wednesday 25 February, off from 25
    /// February to Sunday 15 March, on from Monday 16 March. Expected pieces, in order: 23 to 24 February on; 25 to 28
    /// February off; 1 to 15 March off; 16 to 31 March on. The day after the month (1 April) is on, so only the last piece
    /// carries <c>OnFlexSchemeDayAfter</c> = true and every other piece carries none.
    /// <para><b>Red conditions.</b> L-4 (no membership boundary) leaves both pieces uncut, one 23 to 28 February and one 1 to
    /// 31 March, so the <c>Assert.Equal</c> on the piece list fails.</para>
    /// </summary>
    [Fact]
    public async Task EachPieceFreezesItsResolvedMembership_ContextPiecesAreCutToo()
    {
        var frozen = await FrozenAsync(
            D(2026, 3, 1), D(2026, 3, 31),
            new[]
            {
                Row(D(2026, 1, 5), D(2026, 2, 25), true),
                Row(D(2026, 2, 25), D(2026, 3, 16), false),
                Row(D(2026, 3, 16), null, true),
            });

        Assert.Equal(
            new (DateOnly, DateOnly, bool?, bool?)[]
            {
                (D(2026, 2, 23), D(2026, 2, 24), true, null),
                (D(2026, 2, 25), D(2026, 2, 28), false, null),
                (D(2026, 3, 1), D(2026, 3, 15), false, null),
                (D(2026, 3, 16), D(2026, 3, 31), true, true),
            },
            frozen.Pieces.Select(p => (p.From, p.To, p.OnFlexScheme, p.OnFlexSchemeDayAfter)).ToArray());
    }

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/L-7).</b> P-7, R-D20: "not recorded" is frozen as the RESOLVED value, on, never as null
    /// (a null appears only in a record written before wave 1). With no HR-facts rows at all, every piece's
    /// <c>OnFlexScheme</c> is true and the last piece's <c>OnFlexSchemeDayAfter</c> is true.
    /// <para><b>Red conditions.</b> A freeze that wrote the raw answer would leave null and fail the
    /// <c>Assert.Equal</c>; one that resolved "no row" as off would write false.</para>
    /// </summary>
    [Fact]
    public async Task NotRecorded_IsFrozenAsTheResolvedValueOn_NeverNull()
    {
        var frozen = await FrozenAsync(D(2026, 3, 1), D(2026, 3, 31), Array.Empty<HrFactsMembershipRow>());

        Assert.Equal(
            new (DateOnly, DateOnly, bool?, bool?)[]
            {
                (D(2026, 2, 23), D(2026, 2, 28), true, null),
                (D(2026, 3, 1), D(2026, 3, 31), true, true),
            },
            frozen.Pieces.Select(p => (p.From, p.To, p.OnFlexScheme, p.OnFlexSchemeDayAfter)).ToArray());
    }

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/L-5).</b> R-D20: the day-after membership is the RESOLVED membership on M's last day plus
    /// one, set on the LAST piece only, for a stayer too (it is not tied to the settlement cutoff, which is null for a
    /// stayer). A stayer whose membership turns off on Wednesday 1 April 2026, the first day of the month after March:
    /// March is not cut (the change lies outside it), every piece is on, and the last piece carries
    /// <c>OnFlexSchemeDayAfter</c> = false while the earlier piece carries none. The value equals the timeline's value on
    /// 1 April (the cross-check), and the settlement cutoff is null.
    /// <para><b>Red conditions.</b> L-5 (the day after read on M's last day, 31 March, instead of 1 April) writes true and
    /// fails the <c>Assert.Equal</c>; a freeze that set the value only when a settlement cutoff exists writes null.</para>
    /// </summary>
    [Fact]
    public async Task DayAfter_ForAStayerWhoseMembershipTurnsOffOnThe1stOfNextMonth_IsFalseOnTheLastPieceOnly()
    {
        var frozen = await FrozenAsync(
            D(2026, 3, 1), D(2026, 3, 31),
            new[] { Row(D(2026, 1, 5), D(2026, 4, 1), true), Row(D(2026, 4, 1), null, false) });

        Assert.Null(frozen.SettlementCutoff); // a stayer: the day-after value is not tied to a settlement
        Assert.Equal(
            new (DateOnly, DateOnly, bool?, bool?)[]
            {
                (D(2026, 2, 23), D(2026, 2, 28), true, null),
                (D(2026, 3, 1), D(2026, 3, 31), true, false),
            },
            frozen.Pieces.Select(p => (p.From, p.To, p.OnFlexScheme, p.OnFlexSchemeDayAfter)).ToArray());

        // The cross-check: the day-after value equals the timeline's value on 1 April.
        Assert.Equal(
            new[] { (D(2026, 3, 1), true), (D(2026, 4, 1), false) },
            frozen.MembershipTimeline!.Select(r => (r.From, r.OnFlexScheme)).ToArray());
        Assert.Equal(
            frozen.MembershipTimeline!.Last(r => r.From <= D(2026, 4, 1)).OnFlexScheme,
            frozen.Pieces[^1].OnFlexSchemeDayAfter);
    }

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/L-9).</b> R-D20 for a leaver: last day Tuesday 10 March 2026 (so the settlement cutoff is
    /// set), membership off from Friday 20 March. The only EMPLOYED piece after the context is 1 to 10 March and it is on
    /// (the change lies after the last day); the day after the month, 1 April, resolves to off (the change on 20 March
    /// still holds), so the last piece carries <c>OnFlexSchemeDayAfter</c> = false. The leaver's exit is the frozen cutoff's
    /// job, not this value's.
    /// <para><b>Red conditions.</b> L-9 (the day-after value left null when a settlement cutoff exists) writes null and
    /// fails the <c>Assert.Equal</c>. L-5 (read on 31 March) does not turn this fact red, because 31 March is also off here; a
    /// freeze that read the leaver's last day (10 March, on) would.</para>
    /// </summary>
    [Fact]
    public async Task DayAfter_ForALeaver_IsTheResolvedValueOnTheDayAfterTheMonth_NotOnTheLastDayWorked()
    {
        var frozen = await FrozenAsync(
            D(2026, 3, 1), D(2026, 3, 31),
            new[] { Row(D(2026, 1, 5), D(2026, 3, 20), true), Row(D(2026, 3, 20), null, false) },
            new EmploymentWindow(null, D(2026, 3, 10)));

        Assert.NotNull(frozen.SettlementCutoff);
        Assert.Equal(
            new (DateOnly, DateOnly, bool?, bool?)[]
            {
                (D(2026, 2, 23), D(2026, 2, 28), true, null),
                (D(2026, 3, 1), D(2026, 3, 10), true, false),
            },
            frozen.Pieces.Select(p => (p.From, p.To, p.OnFlexScheme, p.OnFlexSchemeDayAfter)).ToArray());
    }

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/L-17).</b> P-7, R-D15: a membership change dated exactly on M's first day (on until 28
    /// February, off from Sunday 1 March 2026) is no cut inside M: March stays one segment, 1 to 31 March, and the pieces are
    /// the context piece 23 to 28 February (on, the old value) and March (off, the new value, which is also the day-after
    /// value, 1 April being off too). The timeline's window starts on 1 March (no ledger start), so its one row, (1 Mar off),
    /// is where the change shows.
    /// <para><b>Red conditions.</b> The timeline assertion is proved by L-17 (the timeline's first row reads the day before the
    /// window start): it gives (1 Mar on) where the change makes it off, failing <c>Assert.Equal</c> on that row; among the three
    /// membership unit classes run, L-17 also reddens two timeline-builder facts that have a change on the window's first day. A
    /// freeze that gave the context piece the new value fails the piece assertion (a reasoned red, not a run one).
    /// L-15 (<c>.Skip(1)</c> removed in <c>MembershipChangeDates</c>) does NOT redden
    /// the segment assertion: it adds 1 March, the period's own start, to the plan's dates, which the boundary detector's strict
    /// lower bound ignores. It reddens this fact's piece assertion only through the freeze, where the context edges take 23
    /// February and add an empty piece at index 0, the same artefact that reddens every March fact asserting pieces by index. The
    /// "no cut inside M" half (<c>Assert.Single</c> on the segments) is therefore held by the planner's strict lower bound and
    /// has no mutation in this stack.</para>
    /// </summary>
    [Fact]
    public async Task MembershipChangeOnTheFirstDayOfM_IsNoCutInsideM_ContextKeepsTheOldValue()
    {
        var rows = new[] { Row(D(2026, 1, 5), D(2026, 3, 1), true), Row(D(2026, 3, 1), null, false) };

        var plan = await PlanAsync(D(2026, 3, 1), D(2026, 3, 31), rows);
        var only = Assert.Single(plan.Segments);
        Assert.Equal((D(2026, 3, 1), D(2026, 3, 31)), (only.StartDate, only.EndDate));

        var frozen = await FrozenAsync(D(2026, 3, 1), D(2026, 3, 31), rows);
        Assert.Equal(
            new (DateOnly, DateOnly, bool?, bool?)[]
            {
                (D(2026, 2, 23), D(2026, 2, 28), true, null),
                (D(2026, 3, 1), D(2026, 3, 31), false, false),
            },
            frozen.Pieces.Select(p => (p.From, p.To, p.OnFlexScheme, p.OnFlexSchemeDayAfter)).ToArray());
        Assert.Equal(new[] { (D(2026, 3, 1), false) }, frozen.MembershipTimeline!.Select(r => (r.From, r.OnFlexScheme)).ToArray());
    }

    // ═════════════════════════════════════════════════════════════════════
    // The freeze of customs (P-8, P-12, R-D22)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/L-16).</b> P-8, P-12: a custom on a context day (Wednesday 25 February 2026, in the opening
    /// week 23 to 28 February before March) is frozen in the CONTEXT run by precedence, as on any day: an "all" single date
    /// (paid day off, whole day, given to all). Expected: the context run holds (25 Feb, PAID_DAY_OFF, WHOLE_DAY, no time, no
    /// hours, GIVEN_TO_ALL); the March run holds none.
    /// <para><b>Red conditions.</b> L-16 (customs frozen only for days inside the month) leaves the context run empty and
    /// fails the <c>Assert.Equal</c>.</para>
    /// </summary>
    [Fact]
    public async Task CustomOnAContextDay_IsFrozenInTheContextRun()
    {
        var customs = new CustomsByOrg();
        customs.ByOrg["STY01"] = new[]
        {
            Custom(null, D(2026, 2, 25), null, "PAID_DAY_OFF", "WHOLE_DAY", null, null, "GIVEN_TO_ALL"),
        };

        var frozen = await FrozenAsync(D(2026, 3, 1), D(2026, 3, 31), Array.Empty<HrFactsMembershipRow>(), customs: customs);

        Assert.Equal(
            new[] { new FrozenCustomaryDay(D(2026, 2, 25), "PAID_DAY_OFF", "WHOLE_DAY", null, null, "GIVEN_TO_ALL") },
            frozen.ConfigRuns![0].CustomaryDays!);
        Assert.Empty(frozen.ConfigRuns[1].CustomaryDays!);
    }

    private static CustomaryDay Custom(
        string? agreement, DateOnly? single, (int Month, int Day)? recurring, string kind, string part,
        TimeOnly? fromTime, decimal? hours, string? paidMode, DateOnly? validFrom = null, DateOnly? validTo = null,
        bool voided = false) =>
        new(agreement, single, recurring?.Month, recurring?.Day, kind, part, fromTime, hours, paidMode,
            validFrom ?? D(2026, 1, 1), validTo, voided);

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/L-6).</b> P-8, P-12: each configuration run freezes, per day, the one custom of the
    /// piece's organisation that counts that day for the piece's agreement (HK), with its paid mode; days with none are
    /// left out. Customs of STY01 (all CHECK-valid shapes):
    /// <list type="bullet">
    ///   <item>Tue 17 March: an HK-scoped single date (paid day off, whole day, given to all) and an "all" recurring
    ///   (3/17) closure day: the agreement-scoped custom wins.</item>
    ///   <item>Wed 18 March: an "all" single date (paid day off from 12:00, given to all) and an "all" recurring (3/18)
    ///   closure day: the single date wins.</item>
    ///   <item>Thu 19 March: an HK-scoped recurring (3/19, 3.5 hours, on request) and an "all" single date: the
    ///   agreement-scoped custom wins although it is the recurring one.</item>
    ///   <item>Fri 20 March: an AC-scoped single date: no custom for HK.</item>
    ///   <item>Mon 23 March: an "all" recurring (3/23) valid to 23 March (end-exclusive): not in force.</item>
    ///   <item>Wed 25 March: an "all" recurring (3/25) valid from 25 March (start-inclusive) closure day: in force.</item>
    ///   <item>Thu 26 March: a voided "all" single date: skipped.</item>
    /// </list>
    /// Expected March run: 17 March (PAID_DAY_OFF, WHOLE_DAY, GIVEN_TO_ALL); 18 March (PAID_DAY_OFF, FROM_TIME 12:00,
    /// GIVEN_TO_ALL); 19 March (PAID_DAY_OFF, HOURS 3.5, ON_REQUEST); 25 March (CLOSURE_DAY, WHOLE_DAY, no paid mode).
    /// The context run (23 to 28 February) holds none: an empty list, not null.
    /// <para><b>Red conditions.</b> L-6 (the precedence is asked for no agreement, so an agreement-scoped custom never
    /// applies) freezes the "all" customs on 17 and 19 March and nothing agreement-scoped, so the
    /// <c>Assert.Equal</c> on the March run fails.</para>
    /// </summary>
    [Fact]
    public async Task CustomsPerConfigurationRun_PrecedenceValidityAndPaidMode()
    {
        var customs = new CustomsByOrg();
        customs.ByOrg["STY01"] = new[]
        {
            Custom("HK", D(2026, 3, 17), null, "PAID_DAY_OFF", "WHOLE_DAY", null, null, "GIVEN_TO_ALL"),
            Custom(null, null, (3, 17), "CLOSURE_DAY", "WHOLE_DAY", null, null, null),
            Custom(null, D(2026, 3, 18), null, "PAID_DAY_OFF", "FROM_TIME", new TimeOnly(12, 0), null, "GIVEN_TO_ALL"),
            Custom(null, null, (3, 18), "CLOSURE_DAY", "WHOLE_DAY", null, null, null),
            Custom("HK", null, (3, 19), "PAID_DAY_OFF", "HOURS", null, 3.5m, "ON_REQUEST"),
            Custom(null, D(2026, 3, 19), null, "PAID_DAY_OFF", "WHOLE_DAY", null, null, "GIVEN_TO_ALL"),
            Custom("AC", D(2026, 3, 20), null, "PAID_DAY_OFF", "WHOLE_DAY", null, null, "GIVEN_TO_ALL"),
            Custom(null, null, (3, 23), "CLOSURE_DAY", "WHOLE_DAY", null, null, null, validTo: D(2026, 3, 23)),
            Custom(null, null, (3, 25), "CLOSURE_DAY", "WHOLE_DAY", null, null, null, validFrom: D(2026, 3, 25)),
            Custom(null, D(2026, 3, 26), null, "CLOSURE_DAY", "WHOLE_DAY", null, null, null, voided: true),
        };

        var frozen = await FrozenAsync(D(2026, 3, 1), D(2026, 3, 31), Array.Empty<HrFactsMembershipRow>(), customs: customs);

        Assert.Equal(
            new[] { (D(2026, 2, 23), D(2026, 2, 28)), (D(2026, 3, 1), D(2026, 3, 31)) },
            frozen.ConfigRuns!.Select(r => (r.From, r.To)).ToArray());
        Assert.NotNull(frozen.ConfigRuns![0].CustomaryDays);
        Assert.Empty(frozen.ConfigRuns[0].CustomaryDays!);
        Assert.Equal(
            new[]
            {
                new FrozenCustomaryDay(D(2026, 3, 17), "PAID_DAY_OFF", "WHOLE_DAY", null, null, "GIVEN_TO_ALL"),
                new FrozenCustomaryDay(D(2026, 3, 18), "PAID_DAY_OFF", "FROM_TIME", new TimeOnly(12, 0), null, "GIVEN_TO_ALL"),
                new FrozenCustomaryDay(D(2026, 3, 19), "PAID_DAY_OFF", "HOURS", null, 3.5m, "ON_REQUEST"),
                new FrozenCustomaryDay(D(2026, 3, 25), "CLOSURE_DAY", "WHOLE_DAY", null, null, null),
            },
            frozen.ConfigRuns[1].CustomaryDays!);
    }

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/L-11).</b> R-D22: customs come from the employee's own organisation (here STY01), never
    /// from a ministry or other parent. Customs stored under another organisation key (a MAO, "MIN01") are never asked for
    /// and reach no run: only STY01 is asked, and its run holds none of MIN01's customs.
    /// <para><b>Red conditions.</b> A reader that also asked the parent organisation would put MIN01 into
    /// <c>Asked</c> and its custom (Monday 16 March) into the run, failing both assertions.</para>
    /// </summary>
    [Fact]
    public async Task Customs_AreReadFromTheExactOrganisation_NeverAParent()
    {
        var customs = new CustomsByOrg();
        customs.ByOrg["MIN01"] = new[]
        {
            Custom(null, D(2026, 3, 16), null, "PAID_DAY_OFF", "WHOLE_DAY", null, null, "GIVEN_TO_ALL"),
        };

        var frozen = await FrozenAsync(D(2026, 3, 1), D(2026, 3, 31), Array.Empty<HrFactsMembershipRow>(), customs: customs);

        Assert.Equal(new[] { "STY01" }, customs.Asked.Distinct().ToArray());
        Assert.All(frozen.ConfigRuns!, run => Assert.Empty(run.CustomaryDays!));
    }

    // ═════════════════════════════════════════════════════════════════════
    // Never silent (R-D16): the two wiring pins
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/L-1).</b> R-D16: a service built WITHOUT the HR-facts reader refuses to plan or
    /// calculate, by name, before anything is read or sent. A calculation of June 2026 on such a service throws
    /// <see cref="InvalidOperationException"/>; the message names <c>IEmployeeHrFactsReader</c>, the file to fix
    /// (<c>src/Integrations/StatsTid.Integrations.Payroll/Program.cs</c>) and the fake a fixture should pass
    /// ("no HR-facts rows"), names neither of the other two readers (so no other refusal can satisfy this fact), the
    /// engine received no call and nothing was persisted. The model is <see cref="OrganisationHistoryWiringTests"/>.
    /// <para><b>Red conditions.</b> L-1 (skip the HR-facts read when unwired: an absent reader reads as "no rows") lets the
    /// calculation complete, so <c>Assert.ThrowsAsync</c> fails with "No exception was thrown".</para>
    /// </summary>
    [Fact]
    public async Task HrFactsReaderUnwired_RefusesByName_EngineReceivesNoCall()
    {
        var engine = new RecordingRuleEngine();
        var store = new InMemorySegmentManifestStore();
        var pcs = new PeriodCalculationService(
            new SingleClientHttpFactory(engine),
            mappingService: null!, // never dereferenced: the refusal comes before any rule call
            store,
            Configuration(),
            NullLogger<PeriodCalculationService>.Instance,
            classificationProvider: new FixedClassifications(),
            hoursReader: new InMemoryRecordedHoursReader(),
            priorPeriodApprovalReader: new AlwaysApprovedPriorPeriods(),
            flexLedgerReader: new InMemoryFlexLedgerReader(),
            organisationHistoryReader: new NoTransferDates(),
            // S150 TASK-15061-T (R-D82): not about the manager's flex-cap exception; a fake answering "no exception" (the service refuses a calculation without the reader).
            flexCapExceptionReader: new NoFlexCapException(),
            customaryDayReader: new NoCustoms(),
            configLookup: new FakeConfigLookup());
        // employeeHrFactsReader deliberately omitted: this fact is ABOUT the missing registration.

#pragma warning disable CS0618 // The planless shim IS the surviving production path (/calculate-and-export).
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            pcs.CalculateWithOutcomeAsync(Profile(Emp), D(2026, 6, 1), D(2026, 6, 30)));
#pragma warning restore CS0618

        Assert.Contains("IEmployeeHrFactsReader", ex.Message);
        Assert.Contains("src/Integrations/StatsTid.Integrations.Payroll/Program.cs", ex.Message);
        Assert.Contains("no HR-facts rows", ex.Message); // the fake a fixture should pass
        Assert.DoesNotContain("IOrganisationHistoryReader", ex.Message);
        Assert.DoesNotContain("ICustomaryDayReader", ex.Message);
        Assert.Empty(engine.Calls);
        Assert.Equal(0, store.PersistCalls);
    }

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/L-2).</b> R-D16: a service built WITHOUT the customary-day reader refuses to calculate,
    /// by name, before any rule-engine call and with nothing persisted. A calculation of June 2026 throws
    /// <see cref="InvalidOperationException"/>; the message names <c>ICustomaryDayReader</c>, the file to fix and the fake a
    /// fixture should pass ("no customs"), and names neither of the other readers.
    /// <para><b>Red conditions.</b> L-2 (skip the customs read when unwired: an absent reader reads as "no customs") lets
    /// the calculation complete, so <c>Assert.ThrowsAsync</c> fails with "No exception was thrown".</para>
    /// </summary>
    [Fact]
    public async Task CustomaryDayReaderUnwired_RefusesByName_EngineReceivesNoCall()
    {
        var engine = new RecordingRuleEngine();
        var store = new InMemorySegmentManifestStore();
        var pcs = new PeriodCalculationService(
            new SingleClientHttpFactory(engine),
            mappingService: null!, // never dereferenced: the refusal comes before any rule call
            store,
            Configuration(),
            NullLogger<PeriodCalculationService>.Instance,
            classificationProvider: new FixedClassifications(),
            hoursReader: new InMemoryRecordedHoursReader(),
            priorPeriodApprovalReader: new AlwaysApprovedPriorPeriods(),
            flexLedgerReader: new InMemoryFlexLedgerReader(),
            organisationHistoryReader: new NoTransferDates(),
            employeeHrFactsReader: new NoHrFactsRows(),
            // S150 TASK-15061-T (R-D82): not about the manager's flex-cap exception; a fake answering "no exception" (the service refuses a calculation without the reader).
            flexCapExceptionReader: new NoFlexCapException(),
            configLookup: new FakeConfigLookup());
        // customaryDayReader deliberately omitted: this fact is ABOUT the missing registration.

#pragma warning disable CS0618 // The planless shim IS the surviving production path (/calculate-and-export).
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            pcs.CalculateWithOutcomeAsync(Profile(Emp), D(2026, 6, 1), D(2026, 6, 30)));
#pragma warning restore CS0618

        Assert.Contains("ICustomaryDayReader", ex.Message);
        Assert.Contains("src/Integrations/StatsTid.Integrations.Payroll/Program.cs", ex.Message);
        Assert.Contains("no customs", ex.Message);
        Assert.DoesNotContain("IOrganisationHistoryReader", ex.Message);
        Assert.DoesNotContain("IEmployeeHrFactsReader", ex.Message);
        Assert.Empty(engine.Calls);
        Assert.Equal(0, store.PersistCalls);
    }

    // ═════════════════════════════════════════════════════════════════════
    // A manifest stored before wave 1 still replays (CI-W1; kind R)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>R (Unit; the local twin of the Docker replay fact).</b> CI-W1: a manifest stored without the wave-1 members
    /// (no membership timeline, no piece membership, no day-after value, no customs on any run), under the same marker
    /// <c>monthly-norm-v1</c>, replays. June 2026 is calculated forward; the stored inputs are then stripped of exactly
    /// the new members, and the replay runs on a service built with NEITHER new reader (a replay never plans, so it must
    /// not reach them; it reads only what is frozen). It succeeds, its result equals the forward result as JSON text in every
    /// member but one, and the replay engine received the timeline request. The one member is the stretches text (S150 R-D60):
    /// a manifest without a frozen membership timeline has none, so the replay's <c>FlexMembershipStretches</c> is null
    /// (asserted) where the forward result holds <c>2026-06-01..2026-07-01 ON</c>, and the JSON is compared without it.
    /// <para><b>Red conditions (kind R: an existing behaviour kept).</b> A replay that required the new members
    /// (<c>IsComplete</c> refusing a null timeline, mutation 15013-T/L-8) is refused by name and fails the success
    /// assertion; a replay that read either reader (R-D16's refusal on an unwired service) throws
    /// <see cref="InvalidOperationException"/>. Non-vacuity: the stripped manifest holds none of the new JSON keys.</para>
    /// </summary>
    [Fact]
    public async Task W0Manifest_WithoutTheWaveOneMembers_Replays_OnAServiceWithNeitherReader()
    {
        var hours = WeekdayHours(Emp, D(2026, 6, 1), D(2026, 6, 30));
        var forwardStore = new InMemorySegmentManifestStore();
        var forwardPcs = BuildPcs(new RecordingRuleEngine(), forwardStore, hoursReader: hours);
#pragma warning disable CS0618 // The planless shim IS the surviving production path (/calculate-and-export).
        var forward = await forwardPcs.CalculateWithOutcomeAsync(Profile(Emp), D(2026, 6, 1), D(2026, 6, 30));
#pragma warning restore CS0618
        Assert.True(forward.Result.Success, forward.Result.ErrorMessage);

        var manifest = forwardStore.Manifests[forward.ManifestId];
        var frozen = manifest.PlanInputs!;
        Assert.NotNull(frozen.MembershipTimeline); // non-vacuity: the forward calculation did freeze the new members
        var w0 = frozen with
        {
            MembershipTimeline = null,
            Pieces = frozen.Pieces.Select(p => p with { OnFlexScheme = null, OnFlexSchemeDayAfter = null }).ToList(),
            ConfigRuns = frozen.ConfigRuns!.Select(r => r with { CustomaryDays = null }).ToList(),
        };
        Assert.Contains("membershipTimeline", JsonSerializer.Serialize(frozen, PcsJsonOptions.Real)); // non-vacuity: the key exists to be stripped
        Assert.Equal("monthly-norm-v1", w0.EvaluationModel); // S150 r3.1 S1-2: v4 -> v1: the live marker the forward calculation recorded
        var w0Json = JsonSerializer.Serialize(w0, PcsJsonOptions.Real);
        Assert.DoesNotContain("membershipTimeline", w0Json);
        Assert.DoesNotContain("onFlexScheme", w0Json);
        Assert.DoesNotContain("customaryDays", w0Json);

        var replayEngine = new RecordingRuleEngine();
        var replayPcs = new PeriodCalculationService(
            new SingleClientHttpFactory(replayEngine),
            mappingService: null!,
            new FixedManifestStore(manifest with { PlanInputs = w0 }),
            Configuration(),
            NullLogger<PeriodCalculationService>.Instance,
            classificationProvider: new FixedClassifications(),
            hoursReader: hours,
            priorPeriodApprovalReader: new AlwaysApprovedPriorPeriods(),
            flexLedgerReader: new InMemoryFlexLedgerReader(),
            organisationHistoryReader: new NoTransferDates());
        // employeeHrFactsReader, customaryDayReader and configLookup deliberately omitted: a replay reads only the proof.

        var replay = await replayPcs.ReplayAsync(forward.ManifestId);

        Assert.True(replay.Success, replay.ErrorMessage);
        Assert.Contains(replayEngine.Calls, c => c.Path.EndsWith(RecordingRuleEngine.TimelinePath, StringComparison.Ordinal));
        // S150 R-D60: a manifest without a frozen timeline has no stretches, so the replay's text is null while the forward
        // result's is June's all-on text (no HR-facts row is on; the month's days plus the day after, R-D17). What is compared
        // byte for byte is every other member of the result: its JSON with only FlexMembershipStretches removed.
        Assert.Equal("2026-06-01..2026-07-01 ON", forward.Result.FlexMembershipStretches);
        Assert.Null(replay.FlexMembershipStretches);
        Assert.Equal(WithoutStretches(forward.Result), WithoutStretches(replay));
    }

    /// <summary>The result's JSON with the one member a replay without a frozen timeline cannot carry removed.</summary>
    private static string WithoutStretches(PeriodCalculationResult result)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(result))!.AsObject();
        node.Remove(nameof(PeriodCalculationResult.FlexMembershipStretches));
        return node.ToJsonString();
    }

    // ─── helpers ──────────────────────────────────────────────────────────

    private sealed class FixedClassifications : IRuleClassificationProvider
    {
        public IReadOnlyList<RuleClassification> GetClassifications() => RuleSet;
    }

    /// <summary>Serves one manifest; a replay never writes, so a write is a failure.</summary>
    private sealed class FixedManifestStore : ISegmentManifestStore
    {
        private readonly SegmentManifest _manifest;
        public FixedManifestStore(SegmentManifest manifest) => _manifest = manifest;

        public Task PersistAsync(
            StatsTid.SharedKernel.Events.SegmentManifestCreated manifestEvent, SegmentManifest manifest,
            StatsTid.SharedKernel.Events.PeriodCalculationCompleted legacyEvent, CancellationToken ct = default)
            => throw new InvalidOperationException("a replay never persists");

        public Task<SegmentManifest?> TryLoadAsync(Guid manifestId, CancellationToken ct = default)
            => Task.FromResult<SegmentManifest?>(manifestId == _manifest.ManifestId ? _manifest : null);
    }

    /// <summary>The plan the payroll host builds for the period, with the HR-facts rows given (the hydration seam, by reflection).</summary>
    private static async Task<PlannedCalculation> PlanAsync(
        DateOnly periodStart, DateOnly periodEnd, params HrFactsMembershipRow[] hrFacts)
    {
        var pcs = BuildPcs(new RecordingRuleEngine(), employeeHrFactsReader: new HrFactsRows(hrFacts));

        // The method is private and returns Task<(PlannedCalculation Plan, PlanHistories Histories)>, PlanHistories being
        // private: the task is awaited untyped and the plan is the tuple's first element (the EmploymentWindowHydrationTests
        // idiom).
        var method = typeof(PeriodCalculationService).GetMethod(
            "BuildPlanWithHistoriesAsync", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(method);
        var task = (Task)method!.Invoke(
            pcs, new object[] { Profile(Emp), periodStart, periodEnd, CancellationToken.None })!;
        await task;
        var planAndHistories = (System.Runtime.CompilerServices.ITuple)method.ReturnType
            .GetProperty(nameof(Task<object>.Result))!.GetValue(task)!;
        return (PlannedCalculation)planAndHistories[0]!;
    }

    /// <summary>A real calculation's frozen proof (<c>PlanInputs</c>), with the HR-facts rows and customs given.</summary>
    private static async Task<PlanInputs> FrozenAsync(
        DateOnly periodStart, DateOnly periodEnd, IReadOnlyList<HrFactsMembershipRow> hrFacts,
        EmploymentWindow? window = null, ICustomaryDayReader? customs = null)
    {
        var pcs = BuildPcs(
            new RecordingRuleEngine(),
            windowResolver: window is null ? null : new FakeWindowResolver(window),
            employeeHrFactsReader: new HrFactsRows(hrFacts),
            customaryDayReader: customs);

#pragma warning disable CS0618 // The planless shim IS the surviving production path (/calculate-and-export).
        var outcome = await pcs.CalculateWithOutcomeAsync(Profile(Emp), periodStart, periodEnd);
#pragma warning restore CS0618
        Assert.True(outcome.Result.Success, outcome.Result.ErrorMessage);
        return Assert.IsType<PlanInputs>(outcome.PlanInputs);
    }
}
