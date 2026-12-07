using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;
using static StatsTid.Tests.Unit.Payroll.EmploymentWindowPcsFixture;

namespace StatsTid.Tests.Unit.Payroll;

/// <summary>
/// S150 / TASK-15013-T (AC-1.6; r3.1 P-7 as amended by R4, R5, R-D15) - the frozen flex-membership timeline: which
/// window it covers, which rows it holds, and which HR-facts rows add none. Locally runnable (no database).
///
/// <para>
/// <b>In plain language.</b> Payroll now freezes, into each month's proof, a person's flex-scheme history as a short
/// list of dated rows ("on from 1 February, off from 10 February, on from 15 February"). Three rules decide that list.
/// (1) It runs from the first month of the person's flex ledger (or the month itself when there is none) to the day
/// after the month's last day, whether or not the person was employed on those days. (2) Its first row starts exactly
/// on the first day of that window, never on the date of the HR row that happens to cover it, so the window can be read
/// from the proof alone. (3) A row exists only where the answer changes: an HR row that changes only the overtime
/// regime, or that turns "not recorded" into an explicit "on", adds no row (a missing answer already counts as "on").
/// </para>
///
/// <para>
/// <b>Where the expected values come from.</b> Every row below is written out from the spec (the plan's R4 cases, R5's
/// "maximal runs of resolved membership, null = on", R-D15's window), never read back from a run. The pure functions
/// are the unit under test (<c>MembershipWindow</c>, <c>BuildMembershipTimeline</c>, <c>IsOnFlexScheme</c>); the frozen
/// rows themselves are read from a real calculation's proof (<c>PlanInputs.MembershipTimeline</c>).
/// </para>
/// </summary>
public sealed class MembershipTimelineTests
{
    private const string Emp = "EMP-S150-15013-TL";

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    /// <summary>
    /// January 2026's stretches under the rows of cases 3 and 4 (off from Monday 12 January to Monday 9 February): no row
    /// covers 1 to 11 January (on), and the off row covers 12 January to the window's last day, 1 February.
    /// </summary>
    // S150 R-D62: the seeded January record's true history (C3-R1: the walk compares it).
    private const string JanuaryOff12th = "2026-01-01..2026-01-11 ON; 2026-01-12..2026-02-01 OFF";

    /// <summary>An HR-facts row: effective from (inclusive) to (exclusive, null = open) with a membership answer.</summary>
    private static HrFactsMembershipRow Row(DateOnly from, DateOnly? to, bool? on) => new(from, to, on);

    private static (DateOnly From, bool On)[] Rows(IReadOnlyList<FrozenMembershipRow> timeline) =>
        timeline.Select(r => (r.From, r.OnFlexScheme)).ToArray();

    // ═════════════════════════════════════════════════════════════════════
    // The window (R-D15, ruling 2.1) - four cases, through the window function
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/M-20 and the window function).</b> R-D15 ruling 2.1: the window starts on the ledger
    /// start S's first day when S exists and is before M, otherwise on M's first day; it ends on M's last day plus one.
    /// The four cases: M after S (starts on S); M is S, or the ledger is empty or holds only raw records (M's first day,
    /// the ledger start arriving as M itself or as null); M before S (untracked: M's first day); M holds no EMPLOYED day
    /// (no opening derived, so null: M's first day). The end is the period's last day plus one, across a year end too.
    /// <para><b>Red conditions.</b> A window that ignored S starts every row on M's first day (case 1 fails). A window
    /// that took S whenever it exists starts on a later S for M before S (case 3 fails). An end at M's last day, or at
    /// M's first day (draft 1's window), fails every <c>To</c> assertion.</para>
    /// </summary>
    [Fact]
    public void Window_FourCases_StartsOnLedgerStartOnlyWhenItIsBeforeM_EndsOnMonthEndPlusOne()
    {
        // 1. M after S: March 2026, the ledger started in January -> from 1 January.
        Assert.Equal(
            (D(2026, 1, 1), D(2026, 4, 1)),
            PeriodCalculationService.MembershipWindow(D(2026, 3, 1), D(2026, 3, 31), D(2026, 1, 1)));

        // 2a. M is S: the ledger starts in March itself -> M's first day.
        Assert.Equal(
            (D(2026, 3, 1), D(2026, 4, 1)),
            PeriodCalculationService.MembershipWindow(D(2026, 3, 1), D(2026, 3, 31), D(2026, 3, 1)));
        // 2b. An empty ledger (or only raw records) derives S = null -> M's first day.
        Assert.Equal(
            (D(2026, 3, 1), D(2026, 4, 1)),
            PeriodCalculationService.MembershipWindow(D(2026, 3, 1), D(2026, 3, 31), null));

        // 3. M before S (untracked): the ledger starts in June, M is March -> M's first day, never June.
        Assert.Equal(
            (D(2026, 3, 1), D(2026, 4, 1)),
            PeriodCalculationService.MembershipWindow(D(2026, 3, 1), D(2026, 3, 31), D(2026, 6, 1)));

        // 4. No EMPLOYED day in M: admission derives no opening, so the ledger start is null -> M's first day.
        // (The same call as 2b by design: the function cannot tell the two apart and must not need to.)
        Assert.Equal(
            (D(2026, 2, 1), D(2026, 3, 1)),
            PeriodCalculationService.MembershipWindow(D(2026, 2, 1), D(2026, 2, 28), null));

        // The end across a year end: December's last day plus one is 1 January of the next year.
        Assert.Equal(
            (D(2025, 11, 1), D(2027, 1, 1)),
            PeriodCalculationService.MembershipWindow(D(2026, 12, 1), D(2026, 12, 31), D(2025, 11, 1)));
    }

    // ═════════════════════════════════════════════════════════════════════
    // The frozen rows (AC-1.6; M-20's own fact)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>N (Unit; M-20's own fact, R9).</b> AC-1.6: the frozen membership timeline runs from the ledger start to M's last
    /// day plus one, independent of employment, and the fact asserts the frozen ROWS (their dates, values and order), read
    /// from a real calculation's proof.
    /// <list type="number">
    ///   <item><b>The hire (R4).</b> Hired Friday 20 February 2026; membership off from Tuesday 10 February and on from
    ///   Sunday 15 February; M = February, the ledger empty (so M is the ledger start). Expected rows:
    ///   (1 Feb on), (10 Feb off), (15 Feb on). The timeline runs to Sunday 1 March; the off interval lies before the
    ///   hire and is still held, because the timeline is independent of employment.</item>
    ///   <item><b>The leaver (R4).</b> Last day Tuesday 10 March 2026; membership off from Friday 20 March; M = March.
    ///   Expected rows: (1 Mar on), (20 Mar off). The off change after the last day is held; the timeline runs to
    ///   Wednesday 1 April.</item>
    ///   <item><b>S before M (R-D15).</b> The ledger starts in January 2026 and M = February (employed throughout);
    ///   membership off from Monday 12 January and on from Monday 9 February. Expected rows: (1 Jan on), (12 Jan off),
    ///   (9 Feb on): the window starts on S's first day, 1 January, so "from the ledger start" is asserted and not only
    ///   the empty-ledger case.</item>
    ///   <item><b>No EMPLOYED day (R-D15).</b> The same ledger and membership but the person is hired only on 1 June, so
    ///   February holds no EMPLOYED day: no opening is derived and the window starts on M's first day. Expected rows:
    ///   (1 Feb off), (9 Feb on); the January off interval is not held.</item>
    /// </list>
    /// <para><b>Red conditions (kind N).</b> Proved by mutation M-20 (the frozen timeline cut at M's first day, draft 1's
    /// window: <c>MembershipWindow</c> returns M's first day as its end), run in a detached worktree at the reviewed tip.
    /// Under it the timeline ends on M's first day, so the hire case holds one row instead of three and the
    /// <c>Assert.Equal</c> on the rows fails.</para>
    /// </summary>
    [Fact]
    public async Task FrozenMembershipTimeline_RunsFromLedgerStartToMonthEndPlusOne()
    {
        // 1. The hire: the off interval [10 Feb, 15 Feb) lies before the hire on 20 February and is still held.
        var hire = await FrozenAsync(
            D(2026, 2, 1), D(2026, 2, 28),
            new[] { Row(D(2026, 2, 10), D(2026, 2, 15), false), Row(D(2026, 2, 15), null, true) },
            new EmploymentWindow(D(2026, 2, 20), null));
        Assert.Equal(
            new[] { (D(2026, 2, 1), true), (D(2026, 2, 10), false), (D(2026, 2, 15), true) },
            Rows(hire.MembershipTimeline!));

        // 2. The leaver: the off change on 20 March lies after the last day (10 March) and is still held.
        var leaver = await FrozenAsync(
            D(2026, 3, 1), D(2026, 3, 31),
            new[] { Row(D(2026, 1, 5), D(2026, 3, 20), true), Row(D(2026, 3, 20), null, false) },
            new EmploymentWindow(null, D(2026, 3, 10)));
        Assert.Equal(
            new[] { (D(2026, 3, 1), true), (D(2026, 3, 20), false) },
            Rows(leaver.MembershipTimeline!));

        // 3. S before M: the ledger starts in January; the rows run from 1 January, S's first day.
        var afterS = await FrozenAsync(
            D(2026, 2, 1), D(2026, 2, 28),
            new[] { Row(D(2026, 1, 12), D(2026, 2, 9), false), Row(D(2026, 2, 9), null, true) },
            window: null,
            // S150 R-D62: January's record carries January's true history (off from 12 January, the window's day after
            // 1 February off too), the walk now compares it; before, it carried none and January read as stale.
            ledger: InMemoryFlexLedgerReader.ClosedAt(D(2026, 2, 1), 0m, JanuaryOff12th));
        Assert.Equal(
            new[] { (D(2026, 1, 1), true), (D(2026, 1, 12), false), (D(2026, 2, 9), true) },
            Rows(afterS.MembershipTimeline!));

        // 4. No EMPLOYED day in February: no opening is derived, so the window starts on 1 February although the ledger
        // started in January (and the January off interval is therefore not held).
        var notEmployed = await FrozenAsync(
            D(2026, 2, 1), D(2026, 2, 28),
            new[] { Row(D(2026, 1, 12), D(2026, 2, 9), false), Row(D(2026, 2, 9), null, true) },
            new EmploymentWindow(D(2026, 6, 1), null),
            // S150 R-D62: the same true history as case 3 (never compared here: February holds no EMPLOYED day).
            ledger: InMemoryFlexLedgerReader.ClosedAt(D(2026, 2, 1), 0m, JanuaryOff12th));
        Assert.Equal(
            new[] { (D(2026, 2, 1), false), (D(2026, 2, 9), true) },
            Rows(notEmployed.MembershipTimeline!));
    }

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/L-12).</b> R-D15: the first row
    /// starts exactly on the window's first day, never on the HR-facts row's own <c>effective_from</c>, so the window is
    /// readable from the proof alone. An HR row dated 0001-01-01 (the demo's shape) and answering off gives one row, off,
    /// on 1 March; a month with no HR row at all is one row, on, on 1 March. The timeline is never empty.
    /// <para><b>Red conditions.</b> A builder that started its first row on the covering row's own start would give
    /// 0001-01-01 and fail the <c>Assert.Equal</c> on the row's date; one that gave no row for "no rows" would fail on
    /// the empty list.</para>
    /// </summary>
    [Fact]
    public void FirstRow_StartsOnTheWindowStart_NeverOnTheHrRowsOwnDate_AndIsNeverEmpty()
    {
        var march = D(2026, 3, 1);
        var aprilFirst = D(2026, 4, 1);

        var dated0001 = PeriodCalculationService.BuildMembershipTimeline(
            new[] { Row(DateOnly.MinValue, null, false) }, march, aprilFirst);
        Assert.Equal(new[] { (march, false) }, Rows(dated0001));

        var none = PeriodCalculationService.BuildMembershipTimeline(Array.Empty<HrFactsMembershipRow>(), march, aprilFirst);
        Assert.Equal(new[] { (march, true) }, Rows(none));

        // A row that starts inside the window does not move the first row either: on from 1 March (nothing covers it),
        // off from 10 March.
        var inside = PeriodCalculationService.BuildMembershipTimeline(
            new[] { Row(D(2026, 3, 10), null, false) }, march, aprilFirst);
        Assert.Equal(new[] { (march, true), (D(2026, 3, 10), false) }, Rows(inside));
    }

    // ═════════════════════════════════════════════════════════════════════
    // Maximal runs (R5; M-38)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>N (Unit; M-38).</b> R5, AC-1.6: an HR-facts row that changes only the overtime regime leaves the resolved
    /// membership as it was, so the timeline stays ONE run. The rows: on (true) until Tuesday 10 March 2026, then a new row
    /// from 10 March that also answers true (only the regime differs, which the timeline never reads); and the same for a
    /// person with no recorded answer (null then null). Window 1 March to 1 April: one row each, on from 1 March.
    /// <para><b>Red conditions.</b> M-38 (the timeline makes one run per HR-facts row) gives two rows, (1 Mar on) and
    /// (10 Mar on), so <c>Assert.Equal</c> on the rows fails with the extra row.</para>
    /// </summary>
    [Fact]
    public void FrozenTimeline_RegimeOnlyRow_OneRun()
    {
        var timeline = PeriodCalculationService.BuildMembershipTimeline(
            new[] { Row(D(2026, 1, 5), D(2026, 3, 10), true), Row(D(2026, 3, 10), null, true) },
            D(2026, 3, 1), D(2026, 4, 1));
        Assert.Equal(new[] { (D(2026, 3, 1), true) }, Rows(timeline));

        var notRecorded = PeriodCalculationService.BuildMembershipTimeline(
            new[] { Row(D(2026, 1, 5), D(2026, 3, 10), null), Row(D(2026, 3, 10), null, null) },
            D(2026, 3, 1), D(2026, 4, 1));
        Assert.Equal(new[] { (D(2026, 3, 1), true) }, Rows(notRecorded));

        // The off run is one run too: two consecutive rows that both answer false.
        var off = PeriodCalculationService.BuildMembershipTimeline(
            new[] { Row(D(2026, 1, 5), D(2026, 3, 10), false), Row(D(2026, 3, 10), null, false) },
            D(2026, 3, 1), D(2026, 4, 1));
        Assert.Equal(new[] { (D(2026, 3, 1), false) }, Rows(off));
    }

    /// <summary>
    /// <b>N (Unit; M-38).</b> R5, AC-1.6: a row that turns "not recorded" (null) into an explicit "on" (true) changes no
    /// resolved value, because null resolves to on; so the timeline stays ONE run. The rows: null until Tuesday 10 March
    /// 2026, then true. The reverse (true then null) is one run as well.
    /// <para><b>Red conditions.</b> M-38 (one run per HR-facts row) gives (1 Mar on), (10 Mar on), so the
    /// <c>Assert.Equal</c> on the rows fails. A builder that read null as off would give (1 Mar off), (10 Mar on).</para>
    /// </summary>
    [Fact]
    public void FrozenTimeline_NullToExplicitOn_OneRun()
    {
        var nullThenOn = PeriodCalculationService.BuildMembershipTimeline(
            new[] { Row(D(2026, 1, 5), D(2026, 3, 10), null), Row(D(2026, 3, 10), null, true) },
            D(2026, 3, 1), D(2026, 4, 1));
        Assert.Equal(new[] { (D(2026, 3, 1), true) }, Rows(nullThenOn));

        var onThenNull = PeriodCalculationService.BuildMembershipTimeline(
            new[] { Row(D(2026, 1, 5), D(2026, 3, 10), true), Row(D(2026, 3, 10), null, null) },
            D(2026, 3, 1), D(2026, 4, 1));
        Assert.Equal(new[] { (D(2026, 3, 1), true) }, Rows(onThenNull));
    }

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/L-7).</b> R5: the resolved membership of a day is the answer of the row covering it
    /// (start inclusive, end exclusive; the latest start wins), and a day no row covers, like a null answer, is on. So
    /// rows [1 Jan, 1 Feb) off and [1 Mar, open) off leave 1 February to 28 February uncovered, therefore on: the
    /// timeline over 1 January to 1 April is (1 Jan off), (1 Feb on), (1 Mar off). The end is exclusive: the day a row
    /// ends is no longer covered by it. Two rows overlapping on one day (a state the writers' overlap index forbids)
    /// resolve to the one that starts later.
    /// <para><b>Red conditions.</b> A resolution that read "no covering row" or null as off gives (1 Feb off) and fails the
    /// <c>Assert.Equal</c>; one that treated the end as inclusive keeps 1 February off.</para>
    /// </summary>
    [Fact]
    public void ResolvedMembership_UncoveredDayAndNullAreOn_EndIsExclusive_LatestStartWins()
    {
        var timeline = PeriodCalculationService.BuildMembershipTimeline(
            new[] { Row(D(2026, 1, 1), D(2026, 2, 1), false), Row(D(2026, 3, 1), null, false) },
            D(2026, 1, 1), D(2026, 4, 1));
        Assert.Equal(
            new[] { (D(2026, 1, 1), false), (D(2026, 2, 1), true), (D(2026, 3, 1), false) },
            Rows(timeline));

        var rows = new[] { Row(D(2026, 1, 1), null, false), Row(D(2026, 2, 1), null, true) };
        Assert.False(PeriodCalculationService.IsOnFlexScheme(rows, D(2026, 1, 31)));
        Assert.True(PeriodCalculationService.IsOnFlexScheme(rows, D(2026, 2, 1)));
        Assert.True(PeriodCalculationService.IsOnFlexScheme(Array.Empty<HrFactsMembershipRow>(), D(2026, 2, 1)));
        // A null answer on a covering row is on.
        Assert.True(PeriodCalculationService.IsOnFlexScheme(new[] { Row(D(2026, 1, 1), null, null) }, D(2026, 2, 1)));
        // The day before any row starts is uncovered, so on.
        Assert.True(PeriodCalculationService.IsOnFlexScheme(new[] { Row(D(2026, 2, 1), null, false) }, D(2026, 1, 31)));
    }

    /// <summary>
    /// <b>N (Unit; mutations 15013-T/L-13 and L-7).</b> The window's two edges: a row that starts on the day after M's last day
    /// (the window's inclusive end, 1 April) is held, one that starts a day later is not; and a row that ends on the
    /// window's first day (its end is exclusive) leaves the first day uncovered, so on.
    /// <para><b>Red conditions.</b> An end-exclusive window would drop (1 Apr off); an end one day too far would keep the
    /// row starting 2 April.</para>
    /// </summary>
    [Fact]
    public void WindowEdges_ARowStartingTheDayAfterTheMonthIsHeld_OneStartingLaterIsNot()
    {
        var march = D(2026, 3, 1);
        var aprilFirst = D(2026, 4, 1);

        Assert.Equal(
            new[] { (march, true), (aprilFirst, false) },
            Rows(PeriodCalculationService.BuildMembershipTimeline(new[] { Row(aprilFirst, null, false) }, march, aprilFirst)));
        Assert.Equal(
            new[] { (march, true) },
            Rows(PeriodCalculationService.BuildMembershipTimeline(new[] { Row(D(2026, 4, 2), null, false) }, march, aprilFirst)));
        // Ends exactly on the first day: [.., 1 March) off no longer covers 1 March.
        Assert.Equal(
            new[] { (march, true) },
            Rows(PeriodCalculationService.BuildMembershipTimeline(new[] { Row(D(2026, 1, 1), march, false) }, march, aprilFirst)));
    }

    // ─── helper: a real calculation's frozen proof ───────────────────────

    private static async Task<PlanInputs> FrozenAsync(
        DateOnly periodStart, DateOnly periodEnd, IReadOnlyList<HrFactsMembershipRow> hrFacts,
        EmploymentWindow? window, InMemoryFlexLedgerReader? ledger = null)
    {
        var engine = new RecordingRuleEngine();
        var pcs = BuildPcs(
            engine,
            windowResolver: window is null ? null : new FakeWindowResolver(window),
            flexLedgerReader: ledger,
            employeeHrFactsReader: new HrFactsRows(hrFacts));

#pragma warning disable CS0618 // The planless shim IS the surviving production path (/calculate-and-export).
        var outcome = await pcs.CalculateWithOutcomeAsync(Profile(Emp), periodStart, periodEnd);
#pragma warning restore CS0618
        Assert.True(outcome.Result.Success, outcome.Result.ErrorMessage);
        return Assert.IsType<PlanInputs>(outcome.PlanInputs);
    }
}

/// <summary>An HR-facts reader holding the rows a fact gives it (settable, so a fact can edit them between a calculation and a recheck).</summary>
internal sealed class HrFactsRows : IEmployeeHrFactsReader
{
    public HrFactsRows(IReadOnlyList<HrFactsMembershipRow> rows) => Rows = rows;

    public IReadOnlyList<HrFactsMembershipRow> Rows { get; set; }

    public int Reads { get; private set; }

    public Task<IReadOnlyList<HrFactsMembershipRow>> GetMembershipRowsAsync(string employeeId, CancellationToken ct = default)
    {
        Reads++;
        return Task.FromResult(Rows);
    }
}

/// <summary>A customary-day reader holding the customs a fact gives it per organisation (settable; records which organisations were asked).</summary>
internal sealed class CustomsByOrg : ICustomaryDayReader
{
    public Dictionary<string, IReadOnlyList<CustomaryDay>> ByOrg { get; } = new(StringComparer.Ordinal);

    public List<string> Asked { get; } = new();

    public Task<IReadOnlyList<CustomaryDay>> GetByOrgAsync(string orgId, CancellationToken ct = default)
    {
        Asked.Add(orgId);
        return Task.FromResult(ByOrg.TryGetValue(orgId, out var rows) ? rows : Array.Empty<CustomaryDay>());
    }
}
