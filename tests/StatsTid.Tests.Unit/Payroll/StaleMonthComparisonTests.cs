using System.Runtime.CompilerServices;
using Npgsql;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;
using static StatsTid.Tests.Unit.Payroll.EmploymentWindowPcsFixture;

namespace StatsTid.Tests.Unit.Payroll;

/// <summary>
/// S150 / TASK-15044-T (AC-2.11; r3.1 REF:198-202, C3-R1; rulings R-D61, R-D62) - the stale-month comparison as unit facts:
/// the walk compares each recorded month's flex-membership stretches with today's history cut to that month, and names
/// the earliest month that differs.
///
/// <para>
/// <b>In plain language.</b> Each paid month records the flex-scheme membership it was paid on, as text
/// (<c>2026-05-01..2026-06-01 ON</c>). Before payroll calculates a later month, it cuts the person's membership history
/// as it is TODAY to each recorded month's days (plus the day after) and compares the two texts. The first month whose
/// text no longer matches is refused by name (<c>payroll-prior-month-stale</c>), so HR corrects it before anything is
/// paid on a balance settled under a membership that has since changed. These facts pin which month is named, which
/// months are never compared, what the refusal's body may and may not say, and that the history compared is built from
/// the rows the calculation already read.
/// </para>
///
/// <para>
/// <b>Where the expected values come from.</b> r3.1 REF:198-202 (the comparison, S included, raw records skipped, the
/// earliest stale month named first, cycle 2's predicates (i) and (ii) as consequences), the R5 trace (a month with no
/// EMPLOYED day is compared in neither way), R-D57 (one history, one spelling: an ordinal compare), and TASK-15044's
/// accepted deviations 2, 3, 4, 6 and 8 (R-D62). Every text below is written out from the documented format
/// (<c>first..last ON|OFF</c>, runs joined by <c>"; "</c>, a window of the month's days plus the day after), never read back
/// from a run.
/// </para>
///
/// <para>
/// <b>Kind N for every fact:</b> each names a member TASK-15044 creates (the five-argument <c>Derive</c>,
/// <c>FlexLedgerRecord.FlexMembershipStretches</c>, <c>FlexOpening.MembershipTimeline</c>), so a compile error is not a RED;
/// each fact's RED is the named mutation in its docstring, run in a detached worktree at this pass's tip (the plan's
/// M-26, M-28 and M-42 at their CI-M2 spots, run locally here too; the task-local ones 15044-T/L-1 to L-8).
/// </para>
/// </summary>
public sealed class StaleMonthComparisonTests
{
    private const string EmployeeId = "EMP-S150-15044T-WALK";

    private static readonly DateOnly Apr = new(2026, 4, 1);
    private static readonly DateOnly May = new(2026, 5, 1);
    private static readonly DateOnly Jun = new(2026, 6, 1);
    private static readonly DateOnly Jul = new(2026, 7, 1);
    private static readonly DateOnly Aug = new(2026, 8, 1);

    private const string LS = FlexLedgerOpening.LedgerStart;
    private const string C = FlexLedgerOpening.Chained;
    private const string Stale = FlexLedgerRefusalException.PriorMonthStale;

    private const string AprilOn = "2026-04-01..2026-05-01 ON";
    private const string MayOn = "2026-05-01..2026-06-01 ON";
    private const string JuneOn = "2026-06-01..2026-07-01 ON";

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private static FlexLedgerRecord Ledger(DateOnly month, decimal opening, decimal closing, string provenance, string stretches) =>
        new(month.Year, month.Month, opening, closing, provenance) { FlexMembershipStretches = stretches };

    private static FlexLedgerRecord Raw(DateOnly month) => new(month.Year, month.Month, null, null, null);

    private static FrozenMembershipRow Row(DateOnly from, bool on) => new(from, on);

    private static FlexLedgerRefusal AssertStale(FlexLedgerDecision decision, DateOnly named)
    {
        Assert.Null(decision.Opening);
        var refusal = Assert.IsType<FlexLedgerRefusal>(decision.Refusal);
        Assert.Equal((Stale, named), (refusal.Kind, refusal.Month));
        Assert.Equal(FlexLedgerOpening.PriorMonthStaleSentence, refusal.ErrorSentence);
        return refusal;
    }

    // ═════════════════════════════════════════════════════════════════════
    // Cycle 2's predicates (i) and (ii), now consequences of the comparison (REF:200)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>N (Unit).</b> Predicate (i), REF:200: M's first day is off and P's closing is not 0. April 2026 is the ledger start
    /// (0 to 0, all on); May (P) opened <c>CHAINED</c> 0 and closed at +3.00, recorded on <c>2026-05-01..2026-06-01 ON</c>.
    /// Today the person is off the scheme from Monday 1 June, so the timeline M = June freezes is (1 April on), (1 June off),
    /// to 1 July. P's text ends <c>ON</c> on M's first day, while today's cut of May's window
    /// [1 May, 1 June] is <c>2026-05-01..2026-05-31 ON; 2026-06-01..2026-06-01 OFF</c>: the texts differ, so May is named,
    /// and the diagnostic holds both texts. (In a consistent history the exit on 31 May would have closed May at 0; the
    /// non-zero closing is what a later off-change leaves behind.)
    /// <para><b>Red conditions.</b> 15044-T/L-2 (the stretch comparison removed from the walk) opens June
    /// <c>CHAINED</c> 3.00: <c>Assert.Null(decision.Opening)</c> fails.</para>
    /// </summary>
    [Fact]
    public void PredicateI_FirstDayOfMOff_PriorClosingNotZero_PNamedByItsStretches()
    {
        var records = new[] { Ledger(Apr, 0m, 0m, LS, AprilOn), Ledger(May, 0m, 3m, C, MayOn) };
        var timeline = new[] { Row(Apr, true), Row(Jun, false) };

        var refusal = AssertStale(FlexLedgerOpening.Derive(Jun, records, null, timeline, Jul), May);

        Assert.Contains($"'{MayOn}'", refusal.Diagnostic);
        Assert.Contains("'2026-05-01..2026-05-31 ON; 2026-06-01..2026-06-01 OFF'", refusal.Diagnostic);
    }

    /// <summary>
    /// <b>N (Unit).</b> Predicate (ii), REF:200: M's first day is on and P holds a <c>LEFT_SCHEME</c> exit dated its last
    /// day. May (P) was paid while the person was off from 1 June: exit (31 May, <c>LEFT_SCHEME</c>), closing 0, recorded on
    /// <c>2026-05-01..2026-05-31 ON; 2026-06-01..2026-06-01 OFF</c>. HR has since undone the off-change, so today's timeline
    /// is on all through (1 April on, to 1 July) and May's window cuts to <c>2026-05-01..2026-06-01 ON</c>. P's text ends
    /// <c>OFF</c> on M's first day while the timeline says <c>ON</c>: May is named. The exit's kind and date are carried on the
    /// record as recorded; the walk reads only the stretches.
    /// <para><b>Red conditions.</b> 15044-T/L-2 opens June <c>CHAINED</c> 0: <c>Assert.Null(decision.Opening)</c> fails.</para>
    /// </summary>
    [Fact]
    public void PredicateII_FirstDayOfMOn_PriorLeftSchemeExitOnItsLastDay_PNamedByItsStretches()
    {
        const string mayWithTheExit = "2026-05-01..2026-05-31 ON; 2026-06-01..2026-06-01 OFF";
        var may = Ledger(May, 0m, 0m, C, mayWithTheExit) with { LastExitKind = "LEFT_SCHEME", LastExitDate = D(2026, 5, 31) };
        var records = new[] { Ledger(Apr, 0m, 0m, LS, AprilOn), may };
        var timeline = new[] { Row(Apr, true) };

        var refusal = AssertStale(FlexLedgerOpening.Derive(Jun, records, null, timeline, Jul), May);

        Assert.Contains($"'{mayWithTheExit}'", refusal.Diagnostic);
        Assert.Contains($"'{MayOn}'", refusal.Diagnostic);
    }

    // ═════════════════════════════════════════════════════════════════════
    // The comparison's rules
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>N (Unit).</b> S included (REF:198): a difference only in the ledger-start month's stretches names S, with M = S + 1.
    /// April (S) closed at +2.00, recorded all on; today the person was off from Monday 13 to Sunday 19 April, so April's
    /// window cuts to <c>2026-04-01..2026-04-12 ON; 2026-04-13..2026-04-19 OFF; 2026-04-20..2026-05-01 ON</c>. May (M) is named
    /// nothing else: its own link would chain April's +2.00. Expected: April named.
    /// <para><b>Red conditions.</b> M-28 (the loop starts at <c>s.AddMonths(1)</c>, so S is left out) walks nothing for
    /// M = S + 1 and opens May <c>CHAINED</c> 2.00: <c>Assert.Null(decision.Opening)</c> fails. M-26 (only P's stretches)
    /// cannot produce this red, because P is S here.</para>
    /// </summary>
    [Fact]
    public void SIncluded_ADifferenceOnlyInTheLedgerStartMonth_NamesS_MBeingSPlusOne()
    {
        var records = new[] { Ledger(Apr, 0m, 2m, LS, AprilOn) };
        var timeline = new[] { Row(Apr, true), Row(D(2026, 4, 13), false), Row(D(2026, 4, 20), true) };

        var refusal = AssertStale(FlexLedgerOpening.Derive(May, records, null, timeline, Jun), Apr);

        Assert.Contains("'2026-04-01..2026-04-12 ON; 2026-04-13..2026-04-19 OFF; 2026-04-20..2026-05-01 ON'", refusal.Diagnostic);
    }

    /// <summary>
    /// <b>N (Unit).</b> A raw record is skipped, whatever its month (REF:198: "a raw record has none and is skipped"). March
    /// (before S) and May are raw records, which carry no stretches; April (S) and June are ledger records, consistent and all
    /// on; the timeline is on all through. M = July. Compared, May's absent text would differ from
    /// <c>2026-05-01..2026-06-01 ON</c> and name May. Skipped, the walk reaches June, whose link refuses (its P, May, is
    /// employed but raw: case 4b), so June is named by its refusing link, the inner kind
    /// <c>payroll-prior-month-not-recorded</c> in the diagnostic only.
    /// <para><b>Red conditions.</b> 15044-T/L-5 (the walk compares the stretches of every record, raw included) names May:
    /// the month assertion fails (2026-05-01 against 2026-06-01).</para>
    /// </summary>
    [Fact]
    public void RawRecord_IsSkipped_NeverComparedByItsStretches()
    {
        var records = new[]
        {
            Raw(D(2026, 3, 1)), Ledger(Apr, 0m, 0m, LS, AprilOn), Raw(May), Ledger(Jun, 0m, 0m, C, JuneOn),
        };
        var timeline = new[] { Row(Apr, true) };

        var refusal = AssertStale(FlexLedgerOpening.Derive(Jul, records, null, timeline, Aug), Jun);

        Assert.Contains(FlexLedgerRefusalException.PriorMonthNotRecorded, refusal.Diagnostic);
        Assert.Contains("S147 R-2, the refusing link", refusal.Diagnostic);
    }

    /// <summary>
    /// <b>N (Unit).</b> A month with no EMPLOYED day is skipped and its successor compared (the R5 trace; R-14). The person's
    /// start date was corrected to Monday 1 June, so April (S) and May hold no EMPLOYED day; all three months were recorded
    /// before the correction (April 0 to 4, May <c>CHAINED</c> 4 to 4, June <c>CHAINED</c> 4 to 5), each all on. Today the person
    /// was off from Monday 11 to Sunday 17 May, so May's text differs from today's cut. M = July. May is not named (its
    /// correction derives nothing, so naming it would be a dead end); June is compared: its stretches match, and its link
    /// re-derives <c>REHIRE</c> 0 (case 4c: P has no EMPLOYED day) against its recorded <c>CHAINED</c> 4, so June is named.
    /// <para><b>Red conditions.</b> M-42 (the stretch comparison moved above the <c>EmployedIn</c> skip) compares May and
    /// names it: the month assertion fails (2026-05-01 against 2026-06-01).</para>
    /// </summary>
    [Fact]
    public void NoEmployedDayMonth_IsSkipped_ItsSuccessorIsCompared()
    {
        var records = new[] { Ledger(Apr, 0m, 4m, LS, AprilOn), Ledger(May, 4m, 4m, C, MayOn), Ledger(Jun, 4m, 5m, C, JuneOn) };
        var windows = new[] { new EmploymentWindow(Jun, null) };
        var timeline = new[] { Row(Apr, true), Row(D(2026, 5, 11), false), Row(D(2026, 5, 18), true) };

        var refusal = AssertStale(FlexLedgerOpening.Derive(Jul, records, windows, timeline, Aug), Jun);

        Assert.Contains("opened at CHAINED 4", refusal.Diagnostic);
        Assert.Contains("REHIRE 0", refusal.Diagnostic);
    }

    /// <summary>
    /// <b>N (Unit).</b> The earliest difference wins (REF:199): when two recorded months differ, the earlier is named first.
    /// April (S), May and June recorded all on, the chain consistent; today the person was off Monday 11 to Sunday 17 May and
    /// Monday 8 to Sunday 14 June, so May's and June's texts both differ. M = July. Expected: May.
    /// <para><b>Red conditions.</b> M-26 (the stretch comparison guarded by <c>x == p</c>: only P's stretches) compares
    /// June alone and names it: the month assertion fails (2026-06-01 against 2026-05-01).</para>
    /// </summary>
    [Fact]
    public void EarliestDifferenceWins_TwoMonthsDiffer_TheEarlierIsNamed()
    {
        var records = new[] { Ledger(Apr, 0m, 0m, LS, AprilOn), Ledger(May, 0m, 0m, C, MayOn), Ledger(Jun, 0m, 0m, C, JuneOn) };
        var timeline = new[]
        {
            Row(Apr, true), Row(D(2026, 5, 11), false), Row(D(2026, 5, 18), true), Row(D(2026, 6, 8), false), Row(D(2026, 6, 15), true),
        };

        AssertStale(FlexLedgerOpening.Derive(Jul, records, null, timeline, Aug), May);
    }

    /// <summary>
    /// <b>N (Unit).</b> The body is the fixed sentence; the texts and the inner kind live in the diagnostic only (REF:198,
    /// ADR-040 D7; TASK-15044's deviation 8: the widened sentence stays fixed and value-free). Two refusals: a stretch
    /// refusal (predicate (i)'s shape) and a refusing link (the raw-record shape). Each body is exactly
    /// <see cref="FlexLedgerOpening.PriorMonthStaleSentence"/>; the sentence holds no digit (so no date, no id, no figure),
    /// names the new cause (the flex-scheme history), and holds neither text nor the inner kind; the stretch diagnostic holds
    /// both texts and says which comparison failed (C3-R1, the stretches).
    /// <para><b>Red conditions.</b> 15044-T/L-3 (the stretch refusal's body set to its diagnostic) fails the first
    /// <c>Assert.Equal</c> on the sentence.</para>
    /// </summary>
    [Fact]
    public void Body_IsTheFixedValueFreeSentence_TheTextsAndInnerKindOnlyInTheDiagnostic()
    {
        var sentence = FlexLedgerOpening.PriorMonthStaleSentence;
        Assert.DoesNotContain(sentence, char.IsDigit);
        Assert.Contains("flex-scheme", sentence);
        Assert.DoesNotContain(" ON", sentence);
        Assert.DoesNotContain(" OFF", sentence);
        Assert.DoesNotContain(FlexLedgerRefusalException.PriorMonthNotRecorded, sentence);

        var stretch = FlexLedgerOpening.Derive(
            Jun, new[] { Ledger(Apr, 0m, 0m, LS, AprilOn), Ledger(May, 0m, 3m, C, MayOn) }, null,
            new[] { Row(Apr, true), Row(Jun, false) }, Jul).Refusal!;
        Assert.Equal(sentence, stretch.ErrorSentence);
        Assert.Contains($"'{MayOn}'", stretch.Diagnostic);
        Assert.Contains("(C3-R1, the stretches)", stretch.Diagnostic);

        var link = FlexLedgerOpening.Derive(
            Jul, new[] { Ledger(Apr, 0m, 0m, LS, AprilOn), Raw(May), Ledger(Jun, 0m, 0m, C, JuneOn) }, null,
            new[] { Row(Apr, true) }, Aug).Refusal!;
        Assert.Equal(sentence, link.ErrorSentence);
        Assert.Contains(FlexLedgerRefusalException.PriorMonthNotRecorded, link.Diagnostic);
    }

    /// <summary>
    /// <b>N (Unit).</b> Inside a month the stretches are compared before the link (TASK-15044's deviation 6): for a month
    /// failing both, the month named is the same either way and the diagnostic reports the stretches. April (S) closed at 0;
    /// May was recorded <c>CHAINED</c> 9 (its link now gives <c>CHAINED</c> 0) on an all-on text, and today the person was off
    /// Monday 11 to Sunday 17 May. M = June. Expected: May, the diagnostic naming the stretches (C3-R1) and not the link
    /// (S147 R-2).
    /// <para><b>Red conditions.</b> 15044-T/L-4 (the link compared before the stretches) reports the link: the
    /// <c>Contains("(C3-R1, the stretches)")</c> fails.</para>
    /// </summary>
    [Fact]
    public void MonthFailingBothComparisons_IsNamed_TheDiagnosticReportsTheStretches()
    {
        var records = new[] { Ledger(Apr, 0m, 0m, LS, AprilOn), Ledger(May, 9m, 9m, C, MayOn) };
        var timeline = new[] { Row(Apr, true), Row(D(2026, 5, 11), false), Row(D(2026, 5, 18), true) };

        var refusal = AssertStale(FlexLedgerOpening.Derive(Jun, records, null, timeline, Jul), May);

        Assert.Contains("(C3-R1, the stretches)", refusal.Diagnostic);
        Assert.DoesNotContain("(S147 R-2)", refusal.Diagnostic);
    }

    // ═════════════════════════════════════════════════════════════════════
    // Admission: the timeline from the rows it already holds (fact 14; deviation 1)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>N (Unit).</b> The carry from wave 1 (R-D17, R-D61; TASK-15044's deviation 1): admission builds the timeline it walks
    /// against from the HR-facts rows it already holds, with no second read, and it is the very timeline the month then
    /// freezes. March 2026 is calculated; the ledger started in February (S), recorded on its true history; HR has the person
    /// off from Tuesday 10 to Sunday 15 February. Expected: one membership read for the whole calculation; the opening carries
    /// the timeline (1 February on), (10 February off), (16 February on), ending Wednesday 1 April (M's last day plus one), and
    /// it equals the frozen <c>PlanInputs.MembershipTimeline</c> row for row. Then the same month against an all-on February
    /// record: admission refuses, naming February, still after one read. The reader-counting stub is the pattern of
    /// <c>FlexLedgerOpeningTests</c>' counted hours and ledger reads (<c>hours.Reads</c>, <c>ledger.ReadCount</c>).
    /// <para><b>Red conditions.</b> 15044-T/L-1 (admission reads the HR facts again for its timeline) makes two reads:
    /// <c>Assert.Equal(1, hr.Reads)</c> fails with 2.</para>
    /// </summary>
    [Fact]
    public async Task Admission_BuildsTheTimelineFromTheRowsItHolds_OneMembershipRead_TheTimelineTheMonthFreezes()
    {
        var mar = D(2026, 3, 1);
        var rows = new[]
        {
            new HrFactsMembershipRow(D(2026, 2, 10), D(2026, 2, 16), false),
            new HrFactsMembershipRow(D(2026, 2, 16), null, true),
        };
        const string februaryTrue = "2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-15 OFF; 2026-02-16..2026-03-01 ON";

        var hr = new HrFactsRows(rows);
        var pcs = BuildPcs(new RecordingRuleEngine(), hoursReader: WeekdayHours(EmployeeId, mar, D(2026, 3, 31)),
            flexLedgerReader: InMemoryFlexLedgerReader.ClosedAt(mar, 0m, februaryTrue), employeeHrFactsReader: hr);
#pragma warning disable CS0618 // The planless shim IS the surviving production path (/calculate-and-export).
        var outcome = await pcs.CalculateWithOutcomeAsync(Profile(EmployeeId), mar, D(2026, 3, 31));
#pragma warning restore CS0618

        Assert.True(outcome.Result.Success, outcome.Result.ErrorMessage);
        Assert.Equal(1, hr.Reads);
        var opening = Assert.IsType<FlexOpening>(outcome.FlexOpening);
        var expected = new[] { (D(2026, 2, 1), true), (D(2026, 2, 10), false), (D(2026, 2, 16), true) };
        Assert.Equal(expected, opening.MembershipTimeline!.Select(r => (r.From, r.OnFlexScheme)).ToArray());
        Assert.Equal(D(2026, 4, 1), opening.MembershipTimelineEnd);
        Assert.Equal(expected, outcome.PlanInputs!.MembershipTimeline!.Select(r => (r.From, r.OnFlexScheme)).ToArray());

        var hrStale = new HrFactsRows(rows);
        var stale = BuildPcs(new RecordingRuleEngine(), hoursReader: WeekdayHours(EmployeeId, mar, D(2026, 3, 31)),
            flexLedgerReader: InMemoryFlexLedgerReader.ClosedAt(mar, 0m), employeeHrFactsReader: hrStale);
#pragma warning disable CS0618
        var ex = await Assert.ThrowsAsync<FlexLedgerRefusalException>(() =>
            stale.CalculateWithOutcomeAsync(Profile(EmployeeId), mar, D(2026, 3, 31)));
#pragma warning restore CS0618
        Assert.Equal((Stale, D(2026, 2, 1)), (ex.Kind, ex.Month));
        Assert.Equal(1, hrStale.Reads);
    }

    // ═════════════════════════════════════════════════════════════════════
    // The under-lock recheck (deviations 2, 3 and 4)
    // ═════════════════════════════════════════════════════════════════════

    // The recheck's signature requires a connection and a transaction; the in-memory ledger reader ignores both and no
    // window resolver is wired, so neither is ever used. An unopened connection and an uninitialised transaction stand in.
    private static readonly NpgsqlConnection NoConnection = new();
    private static readonly NpgsqlTransaction NoTransaction =
        (NpgsqlTransaction)RuntimeHelpers.GetUninitializedObject(typeof(NpgsqlTransaction));

    private static PeriodCalculationService RecheckPcs(params FlexLedgerRecord[] records) =>
        BuildPcs(new RecordingRuleEngine(), flexLedgerReader: new InMemoryFlexLedgerReader(records));

    /// <summary>
    /// <b>N (Unit).</b> TASK-15044's deviation 2: the timeline rides <see cref="FlexOpening"/>, so the CORRECTION route's
    /// under-lock recheck compares the recorded stretches too. A correction of July calculated on <c>CHAINED</c> 5 against the
    /// timeline (1 June on), (1 July off), to 1 August; under the lock June's record (<c>LEDGER_START</c> 0 to 5) holds the
    /// all-on text, which differs from that timeline's cut of June (<c>2026-06-01..2026-06-30 ON; 2026-07-01..2026-07-01
    /// OFF</c>). The re-run walk refuses June, so the recheck answers <c>payroll-ledger-changed</c> for July with the
    /// correction route's sentence, the inner <c>payroll-prior-month-stale</c> in the diagnostic. The control: the same
    /// recheck against June recorded on that very text passes.
    /// <para><b>Red conditions.</b> 15044-T/L-6 (the recheck re-runs the walk of the links alone, the three-argument
    /// <c>Derive</c>) re-derives <c>CHAINED</c> 5, the pair the correction used, and returns: <c>ThrowsAsync</c> fails with
    /// "No exception was thrown".</para>
    /// </summary>
    [Fact]
    public async Task CorrectionRecheck_ComparesTheStretches_AStaleEarlierMonthIsALedgerChange()
    {
        var used = new FlexOpening(5m, C, Jun)
        {
            MembershipTimeline = new[] { Row(Jun, true), Row(Jul, false) },
            MembershipTimelineEnd = Aug,
        };

        var ex = await Assert.ThrowsAsync<FlexLedgerRefusalException>(() =>
            RecheckPcs(Ledger(Jun, 0m, 5m, LS, JuneOn)).RecheckFlexOpeningUnderLockAsync(
                NoConnection, NoTransaction, EmployeeId, Jul, used, PeriodCalculationService.FlexLedgerRoute.Correction));

        Assert.Equal((FlexLedgerRefusalException.LedgerChanged, Jul), (ex.Kind, ex.Month));
        Assert.Equal(FlexLedgerOpening.LedgerChangedCorrectionSentence, ex.ErrorSentence);
        Assert.Contains(Stale, ex.Message);

        await RecheckPcs(Ledger(Jun, 0m, 5m, LS, "2026-06-01..2026-06-30 ON; 2026-07-01..2026-07-01 OFF"))
            .RecheckFlexOpeningUnderLockAsync(NoConnection, NoTransaction, EmployeeId, Jul, used, PeriodCalculationService.FlexLedgerRoute.Correction);
    }

    /// <summary>
    /// <b>N (Unit).</b> TASK-15044's deviation 3: a ledger start that appeared before the timeline's first day since
    /// admission is a ledger change, answered <c>payroll-ledger-changed</c> before any cut, never the builder's
    /// <see cref="ArgumentException"/> (a 500). July was calculated on an empty ledger (<c>LEDGER_START</c> 0, so its timeline
    /// starts on 1 July); under the lock June's first export has committed (<c>LEDGER_START</c> 0 to 0). June lies outside the
    /// timeline (it starts on 1 July), so it cannot be cut. Expected: <c>payroll-ledger-changed</c> for July with the export
    /// route's sentence. This is the shape of the Docker race
    /// <c>FlexLedgerRaceTests.TwoFirstExports_EarlierMonthFirst_LaterGetsLedgerChanged_RetryChains</c>, here without a race.
    /// <para><b>Red conditions.</b> 15044-T/L-7 (the arm removed) lets the walk cut June's window outside the timeline:
    /// <c>ThrowsAsync&lt;FlexLedgerRefusalException&gt;</c> fails on an <see cref="ArgumentException"/>.</para>
    /// </summary>
    [Fact]
    public async Task Recheck_ALedgerStartBeforeTheTimeline_IsALedgerChange_NeverACutOutsideIt()
    {
        var used = new FlexOpening(0m, LS, Jul)
        {
            MembershipTimeline = new[] { Row(Jul, true) },
            MembershipTimelineEnd = Aug,
        };

        var ex = await Assert.ThrowsAsync<FlexLedgerRefusalException>(() =>
            RecheckPcs(Ledger(Jun, 0m, 0m, LS, JuneOn)).RecheckFlexOpeningUnderLockAsync(
                NoConnection, NoTransaction, EmployeeId, Jul, used, PeriodCalculationService.FlexLedgerRoute.Export));

        Assert.Equal((FlexLedgerRefusalException.LedgerChanged, Jul), (ex.Kind, ex.Month));
        Assert.Equal(FlexLedgerOpening.LedgerChangedExportSentence, ex.ErrorSentence);
    }

    /// <summary>
    /// <b>N (Unit).</b> TASK-15044's deviation 4: an opening handed to the recheck without its timeline is a defect, refused
    /// with <see cref="InvalidOperationException"/>, never passed and never a ledger refusal. June's record is consistent;
    /// the opening July used (<c>CHAINED</c> 0) carries no timeline.
    /// <para><b>Red conditions.</b> 15044-T/L-8 (the recheck falls back to the walk of the links alone when the timeline is
    /// missing) re-derives <c>CHAINED</c> 0 and returns: <c>ThrowsAsync</c> fails with "No exception was thrown".</para>
    /// </summary>
    [Fact]
    public async Task Recheck_AnOpeningWithoutItsTimeline_IsADefect_NeverPassed()
    {
        var used = new FlexOpening(0m, C, Jun);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RecheckPcs(Ledger(Jun, 0m, 0m, LS, JuneOn)).RecheckFlexOpeningUnderLockAsync(
                NoConnection, NoTransaction, EmployeeId, Jul, used, PeriodCalculationService.FlexLedgerRoute.Export));
    }
}
