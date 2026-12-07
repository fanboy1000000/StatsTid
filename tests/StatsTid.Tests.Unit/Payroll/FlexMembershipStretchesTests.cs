using System.Globalization;
using System.Text.RegularExpressions;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;
using static StatsTid.Tests.Unit.Payroll.EmploymentWindowPcsFixture;

namespace StatsTid.Tests.Unit.Payroll;

/// <summary>
/// S150 / TASK-15043-T (r3.1 REF:186 "The record", C3-R1; R4, R5, R16, R-D17; R-D57, R-D58) - the flex-membership
/// stretches text a ledger record stores: which history it is cut from, how it is cut, how it is spelled, and what the
/// builder refuses. Locally runnable (no database).
///
/// <para>
/// <b>In plain language.</b> Each recorded month keeps the flex membership it was paid on as a line of text, for example
/// <c>2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-19 OFF; 2026-02-20..2026-03-01 ON</c>: the month's days plus the day
/// after, in runs of "on the scheme" and "off it". A later calculation compares that text with today's history to find
/// a month whose membership HR has changed since, so one history must always give one text. Three rules make that so.
/// The text is cut from the frozen membership timeline (built from HR's rows alone), never from the employment pieces,
/// so a hire date does not change it (R4). The builder only cuts: the runs it receives are already maximal, and it
/// clamps the first and the last to the window (R16). And the spelling is the column's documented one, which the
/// database checks only for shape, so the content (real dates, maximal runs, <c>d..d</c> for one day) is pinned here
/// (R-D58).
/// </para>
///
/// <para>
/// <b>Where the expected values come from.</b> Every text below is written out by hand from r3.1's example, the column's
/// documented format and the R-rulings; never read back from a run. Dates were checked: 1 February 2026 is a Sunday,
/// Tuesday 10, Sunday 15 and Friday 20 February; 1 March 2026 is a Sunday; 1 June a Monday; 1 July a Wednesday.
/// </para>
/// </summary>
public sealed class FlexMembershipStretchesTests
{
    private const string Emp = "EMP-S150-15043T-ST";

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private static FrozenMembershipRow On(DateOnly from) => new(from, true);

    private static FrozenMembershipRow Off(DateOnly from) => new(from, false);

    private static HrFactsMembershipRow Row(DateOnly from, DateOnly? to, bool? on) => new(from, to, on);

    // ═════════════════════════════════════════════════════════════════════
    // The source: the frozen timeline, never the pieces (R4; M-41)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>N (Unit; M-41's own fact; the name is contract).</b> R4: a person hired on Friday 20 February 2026 whose HR facts
    /// say off from Tuesday 10 February and on from Sunday 15 February. February's calculation (ledger empty, so
    /// <c>LEDGER_START</c>; the month holds employed days, so it is tracked) records the stretches over February's days
    /// plus the day after, 1 February to 1 March, from the frozen timeline, which holds the off interval although no
    /// employment piece does: <c>2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-14 OFF; 2026-02-15..2026-03-01 ON</c>.
    /// The text is also well formed (R-D58).
    /// <para><b>Red conditions (N).</b> M-41 (the builder fed a timeline built from the employed pieces, at
    /// <c>PeriodCalculationService.cs:1941-1948</c>) gives the pieces' history, which starts on the hire, 20 February, and
    /// knows no off interval: <c>2026-02-20..2026-03-01 ON</c>, so the <c>Assert.Equal</c> on the text fails.</para>
    /// </summary>
    [Fact]
    public async Task Stretches_FromTimelineNotPieces_MidMonthHire()
    {
        var result = await CalculateAsync(
            D(2026, 2, 1), D(2026, 2, 28),
            new[] { Row(D(2026, 2, 10), D(2026, 2, 15), false), Row(D(2026, 2, 15), null, true) },
            new EmploymentWindow(D(2026, 2, 20), null));

        Assert.Equal(
            "2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-14 OFF; 2026-02-15..2026-03-01 ON",
            result.FlexMembershipStretches);
        AssertWellFormed(result.FlexMembershipStretches!, D(2026, 2, 1));
    }

    /// <summary>
    /// <b>N (Unit; mutation 15043-T/L-7).</b> R-D58, the maximal-run rule through the product: two ADJACENT HR-facts rows with
    /// the same membership (off from Tuesday 10 February to Sunday 15 February, then off from 15 February with another
    /// overtime regime) give ONE off run. February (employed throughout, ledger empty):
    /// <c>2026-02-01..2026-02-09 ON; 2026-02-10..2026-03-01 OFF</c>, well formed.
    /// <para><b>Red conditions (N).</b> L-7 (the timeline builder adds a row on every candidate day, not only where the
    /// resolved value changes; <c>BuildMembershipTimeline</c>) splits the off run at 15 February:
    /// <c>...; 2026-02-10..2026-02-14 OFF; 2026-02-15..2026-03-01 OFF</c>, failing the <c>Assert.Equal</c> (and the
    /// maximal-run check in <see cref="AssertWellFormed"/>).</para>
    /// </summary>
    [Fact]
    public async Task Stretches_TwoAdjacentFactsWithTheSameState_GiveOneRun()
    {
        var result = await CalculateAsync(
            D(2026, 2, 1), D(2026, 2, 28),
            new[] { Row(D(2026, 2, 10), D(2026, 2, 15), false), Row(D(2026, 2, 15), null, false) },
            window: null);

        Assert.Equal("2026-02-01..2026-02-09 ON; 2026-02-10..2026-03-01 OFF", result.FlexMembershipStretches);
        AssertWellFormed(result.FlexMembershipStretches!, D(2026, 2, 1));
    }

    /// <summary>
    /// <b>N (Unit; mutation 15043-T/L-3).</b> R-D58, a single-day run is written <c>d..d</c>, through the product: February
    /// 2026 of a person whose HR facts say off from Sunday 1 March (employed throughout). The record covers February's
    /// days plus the day after, and the day after is the one off day:
    /// <c>2026-02-01..2026-02-28 ON; 2026-03-01..2026-03-01 OFF</c> (the R-5a-69 leaver's text, ruling 5), well formed.
    /// <para><b>Red conditions (N).</b> L-3 (the runs joined by <c>";"</c> instead of <c>"; "</c>) gives
    /// <c>2026-02-01..2026-02-28 ON;2026-03-01..2026-03-01 OFF</c>, failing the <c>Assert.Equal</c>; a builder that wrote a
    /// one-day run as a bare date would fail it too.</para>
    /// </summary>
    [Fact]
    public async Task Stretches_OneDayRun_IsWrittenDayDotDotDay()
    {
        var result = await CalculateAsync(
            D(2026, 2, 1), D(2026, 2, 28),
            new[] { Row(D(2026, 3, 1), null, false) },
            window: null);

        Assert.Equal("2026-02-01..2026-02-28 ON; 2026-03-01..2026-03-01 OFF", result.FlexMembershipStretches);
        AssertWellFormed(result.FlexMembershipStretches!, D(2026, 2, 1));
    }

    // ═════════════════════════════════════════════════════════════════════
    // The cut itself (R16): the builder's cases, through FlexMembershipStretches.Cut
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>N (Unit; mutation 15043-T/L-3).</b> The builder's whole-month cases, each a month's own window (its first day to the
    /// day after its last) over a timeline that ends there:
    /// <list type="bullet">
    ///   <item>June 2026 wholly on: <c>2026-06-01..2026-07-01 ON</c>.</item>
    ///   <item>REF:186's example, off from 10 to 19 February 2026: <c>2026-02-01..2026-02-09 ON;
    ///   2026-02-10..2026-02-19 OFF; 2026-02-20..2026-03-01 ON</c>.</item>
    ///   <item>Off from the 1st, July 2026: <c>2026-07-01..2026-08-01 OFF</c>.</item>
    ///   <item>One day off at the end (the day after February): <c>2026-02-01..2026-02-28 ON;
    ///   2026-03-01..2026-03-01 OFF</c>.</item>
    /// </list>
    /// Every text is well formed: real Gregorian dates inside the record's window, maximal alternating runs, <c>d..d</c> for
    /// one day (R-D58).
    /// <para><b>Red conditions (N).</b> L-3 (runs joined by <c>";"</c>) fails the REF:186 and the one-day rows; a run's
    /// last day written as the next run's first, or the window's end left out, fails every row.</para>
    /// </summary>
    [Fact]
    public void Cut_WholeMonthWindows_WriteTheDocumentedText()
    {
        Assert.Equal(
            "2026-06-01..2026-07-01 ON",
            FlexMembershipStretches.Cut(new[] { On(D(2026, 6, 1)) }, D(2026, 7, 1), D(2026, 6, 1), D(2026, 7, 1)));

        var ref186 = FlexMembershipStretches.Cut(
            new[] { On(D(2026, 2, 1)), Off(D(2026, 2, 10)), On(D(2026, 2, 20)) }, D(2026, 3, 1), D(2026, 2, 1), D(2026, 3, 1));
        Assert.Equal("2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-19 OFF; 2026-02-20..2026-03-01 ON", ref186);

        Assert.Equal(
            "2026-07-01..2026-08-01 OFF",
            FlexMembershipStretches.Cut(new[] { Off(D(2026, 7, 1)) }, D(2026, 8, 1), D(2026, 7, 1), D(2026, 8, 1)));

        var oneDay = FlexMembershipStretches.Cut(
            new[] { On(D(2026, 2, 1)), Off(D(2026, 3, 1)) }, D(2026, 3, 1), D(2026, 2, 1), D(2026, 3, 1));
        Assert.Equal("2026-02-01..2026-02-28 ON; 2026-03-01..2026-03-01 OFF", oneDay);

        AssertWellFormed(ref186, D(2026, 2, 1));
        AssertWellFormed(oneDay, D(2026, 2, 1));
    }

    /// <summary>
    /// <b>N (Unit; mutations 15043-T/L-1 and 15043-T/L-2).</b> R16, R-D15: a window INSIDE a longer timeline is cut at both
    /// ends, the first run clamped to the window's first day and the last to its last day, nothing merged or split.
    /// <list type="bullet">
    ///   <item>A timeline from the ledger start S = 1 March 2026, wholly on, ending on 1 July (M = June): cut to June's
    ///   window, <c>2026-06-01..2026-07-01 ON</c>; cut to March's window (an earlier record inside the same timeline),
    ///   <c>2026-03-01..2026-04-01 ON</c>.</item>
    ///   <item>REF:186's February history inside a timeline that runs on to 1 April (M = March): February's window gives
    ///   exactly REF:186's text, its last run ending on 1 March.</item>
    /// </list>
    /// <para><b>Red conditions (N).</b> L-1 (the last run not clamped to the window's end) writes March's text as
    /// <c>2026-03-01..2026-07-01 ON</c> and February's last run as <c>2026-02-20..2026-04-01 ON</c>; L-2 (the first run not
    /// clamped to the window's start) writes June's text as <c>2026-03-01..2026-07-01 ON</c>. Each fails an
    /// <c>Assert.Equal</c>.</para>
    /// </summary>
    [Fact]
    public void Cut_AWindowInsideALongerTimeline_ClampsTheFirstAndTheLastRun()
    {
        var fromLedgerStart = new[] { On(D(2026, 3, 1)) };
        Assert.Equal(
            "2026-06-01..2026-07-01 ON",
            FlexMembershipStretches.Cut(fromLedgerStart, D(2026, 7, 1), D(2026, 6, 1), D(2026, 7, 1)));
        Assert.Equal(
            "2026-03-01..2026-04-01 ON",
            FlexMembershipStretches.Cut(fromLedgerStart, D(2026, 7, 1), D(2026, 3, 1), D(2026, 4, 1)));

        Assert.Equal(
            "2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-19 OFF; 2026-02-20..2026-03-01 ON",
            FlexMembershipStretches.Cut(
                new[] { On(D(2026, 2, 1)), Off(D(2026, 2, 10)), On(D(2026, 2, 20)) },
                D(2026, 4, 1), D(2026, 2, 1), D(2026, 3, 1)));
    }

    /// <summary>
    /// <b>N (Unit; mutation 15043-T/L-4).</b> TASK-15043's declared refusal (R-D60), first of three: a window outside the
    /// timeline is refused BY NAME, never clamped silently. A timeline from 1 February 2026 to 1 March cut to January's
    /// window (1 January to 1 February), and cut to a window running past its end (1 February to 2 March), each throw
    /// <see cref="ArgumentException"/> whose message is the builder's sentence: "The stretches window 2026-01-01..2026-02-01
    /// lies outside the membership timeline 2026-02-01..2026-03-01; only a window inside the timeline can be cut."
    /// <para><b>Red conditions (N).</b> L-4 (the outside-window check removed) cuts both windows to what the timeline holds
    /// and returns a text, so <c>Assert.Throws</c> fails with "No exception was thrown".</para>
    /// </summary>
    [Fact]
    public void Cut_AWindowOutsideTheTimeline_IsRefusedByName()
    {
        var february = new[] { On(D(2026, 2, 1)) };

        var before = Assert.Throws<ArgumentException>(() =>
            FlexMembershipStretches.Cut(february, D(2026, 3, 1), D(2026, 1, 1), D(2026, 2, 1)));
        Assert.StartsWith(
            "The stretches window 2026-01-01..2026-02-01 lies outside the membership timeline 2026-02-01..2026-03-01; " +
            "only a window inside the timeline can be cut.",
            before.Message);

        var after = Assert.Throws<ArgumentException>(() =>
            FlexMembershipStretches.Cut(february, D(2026, 3, 1), D(2026, 2, 1), D(2026, 3, 2)));
        Assert.StartsWith(
            "The stretches window 2026-02-01..2026-03-02 lies outside the membership timeline 2026-02-01..2026-03-01; " +
            "only a window inside the timeline can be cut.",
            after.Message);
    }

    /// <summary>
    /// <b>N (Unit; mutation 15043-T/L-5).</b> TASK-15043's declared refusals (R-D60), second and third: an inverted window
    /// (1 March to 1 February) throws <see cref="ArgumentException"/> "The stretches window 2026-03-01..2026-02-01 ends
    /// before it starts.", and an empty timeline throws <see cref="ArgumentException"/> "An empty membership timeline has
    /// no stretches to cut." Neither returns a text.
    /// <para><b>Red conditions (N).</b> L-5 (both checks removed) returns an empty text for the inverted window, so the
    /// first <c>Assert.Throws</c> fails with "No exception was thrown"; with only the empty-timeline check removed the
    /// builder reads <c>timeline[0]</c> and throws <see cref="ArgumentOutOfRangeException"/>, which <c>Assert.Throws</c>
    /// (exact type) rejects.</para>
    /// </summary>
    [Fact]
    public void Cut_AnInvertedWindow_AndAnEmptyTimeline_AreRefused()
    {
        var inverted = Assert.Throws<ArgumentException>(() =>
            FlexMembershipStretches.Cut(new[] { On(D(2026, 2, 1)) }, D(2026, 3, 1), D(2026, 3, 1), D(2026, 2, 1)));
        Assert.StartsWith("The stretches window 2026-03-01..2026-02-01 ends before it starts.", inverted.Message);

        var empty = Assert.Throws<ArgumentException>(() =>
            FlexMembershipStretches.Cut(Array.Empty<FrozenMembershipRow>(), D(2026, 3, 1), D(2026, 2, 1), D(2026, 3, 1)));
        Assert.StartsWith("An empty membership timeline has no stretches to cut.", empty.Message);
    }

    // ─── helpers ──────────────────────────────────────────────────────────

    private static readonly Regex RunShape = new(
        @"^(\d{4}-\d{2}-\d{2})\.\.(\d{4}-\d{2}-\d{2}) (ON|OFF)$", RegexOptions.CultureInvariant);

    /// <summary>
    /// R-D58: the content the database's pattern cannot check. Runs joined by <c>"; "</c>; each run's dates real Gregorian
    /// dates (exact <c>yyyy-MM-dd</c>, so <c>2026-02-30</c> fails); the first run starts on the record's month's first day
    /// and the last ends on the day after its last; each run starts the day after the previous one ends; adjacent runs
    /// differ (maximal); no run ends before it starts (a single day is <c>d..d</c>).
    /// </summary>
    internal static void AssertWellFormed(string text, DateOnly month)
    {
        var first = new DateOnly(month.Year, month.Month, 1);
        var dayAfter = first.AddMonths(1);
        var runs = text.Split("; ");
        DateOnly? previousEnd = null;
        string? previousState = null;
        foreach (var run in runs)
        {
            var m = RunShape.Match(run);
            Assert.True(m.Success, $"run '{run}' is not '<yyyy-MM-dd>..<yyyy-MM-dd> ON|OFF' in '{text}'");
            Assert.True(DateOnly.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from),
                $"'{m.Groups[1].Value}' is not a real date in '{text}'");
            Assert.True(DateOnly.TryParseExact(m.Groups[2].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var to),
                $"'{m.Groups[2].Value}' is not a real date in '{text}'");
            Assert.True(from <= to, $"run '{run}' ends before it starts");
            Assert.True(from >= first && to <= dayAfter, $"run '{run}' lies outside {first:yyyy-MM-dd}..{dayAfter:yyyy-MM-dd}");
            Assert.Equal(previousEnd?.AddDays(1) ?? first, from);
            Assert.NotEqual(previousState, m.Groups[3].Value);
            previousEnd = to;
            previousState = m.Groups[3].Value;
        }
        Assert.Equal(dayAfter, previousEnd);
    }

    /// <summary>A real forward calculation of the period, with the HR-facts rows and the employment window given (an empty
    /// ledger, so the month opens <c>LEDGER_START</c> and is tracked).</summary>
    private static async Task<PeriodCalculationResult> CalculateAsync(
        DateOnly periodStart, DateOnly periodEnd, IReadOnlyList<HrFactsMembershipRow> hrFacts, EmploymentWindow? window)
    {
        var pcs = BuildPcs(
            new RecordingRuleEngine(),
            windowResolver: window is null ? null : new FakeWindowResolver(window),
            hoursReader: WeekdayHours(Emp, window?.Start ?? periodStart, periodEnd),
            employeeHrFactsReader: new HrFactsRows(hrFacts));

#pragma warning disable CS0618 // The planless shim IS the surviving production path (/calculate-and-export).
        var outcome = await pcs.CalculateWithOutcomeAsync(Profile(Emp), periodStart, periodEnd);
#pragma warning restore CS0618
        Assert.True(outcome.Result.Success, outcome.Result.ErrorMessage);
        Assert.Equal("LEDGER_START", outcome.Result.FlexProvenance); // non-vacuity: a tracked month, so the text is set
        return outcome.Result;
    }
}
