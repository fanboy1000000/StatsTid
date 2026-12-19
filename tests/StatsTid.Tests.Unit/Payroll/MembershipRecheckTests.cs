using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Config;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;
using StatsTid.Tests.Shared;
using static StatsTid.Tests.Unit.Payroll.EmploymentWindowPcsFixture;

namespace StatsTid.Tests.Unit.Payroll;

/// <summary>
/// S150 / TASK-15013-T (AC-1.2, AC-1.6; R-D17, R-D20; r3.1 P-7, P-8) - the pay-inputs recheck covers the frozen membership
/// timeline, the customary days and the membership on every piece, and refuses a `used` with no timeline. Locally runnable
/// (no database); the Docker twins that race a committed edit against a recording are
/// <c>CustomEdit_TripsTheRecheck</c> and <c>MembershipEdit_TripsTheRecheck</c>.
///
/// <para>
/// <b>In plain language.</b> Payroll calculates a month, then records it. Just before recording it works the month's inputs
/// out again and compares them with what the calculation used; if anything differs, nothing is recorded and the caller is
/// told the inputs changed. The recheck now also looks at a person's flex-membership history, including a change dated
/// BEFORE the month (a change no part of the month can show, because it lies in the ledger history the month's proof now
/// carries), at the institution's customary days, and at the membership on each part. A calculation whose proof holds no
/// membership history at all (an old one, or a damaged one) is refused, never waved through.
/// </para>
///
/// <para>
/// <b>How the facts are built.</b> Each calculates a real month (so the frozen inputs are the service's own), edits the
/// reader's rows in memory (the edit that "commits between the calculation and the recording"), and calls
/// <c>RecheckPayInputsUnderLockAsync</c>, which re-derives through the same code. The recheck reads no ledger record: its
/// window start is the frozen timeline's first row (R-D17), which one fact proves by counting ledger reads.
/// </para>
/// </summary>
public sealed class MembershipRecheckTests
{
    private const string Emp = "EMP-S150-15013-RC";

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private static HrFactsMembershipRow Row(DateOnly from, DateOnly? to, bool? on) => new(from, to, on);

    // ─── (R) control: nothing changed ─────────────────────────────────────

    /// <summary>
    /// <b>R (Unit; control).</b> A month calculated and rechecked with nothing changed passes, on both routes: the
    /// frozen inputs (pieces with their membership, runs with their customs, the timeline) equal the fresh ones. The
    /// control that keeps the refusal facts below from passing for the wrong reason (a recheck that refused everything).
    /// <para><b>Red conditions (kind R).</b> A comparison that refused on an unrelated member, or a freeze that was not
    /// deterministic, throws <see cref="PayInputsChangedException"/> here.</para>
    /// </summary>
    [Theory]
    [InlineData(PeriodCalculationService.PayInputsRoute.Export)]
    [InlineData(PeriodCalculationService.PayInputsRoute.Correction)]
    public async Task NothingChanged_Passes(PeriodCalculationService.PayInputsRoute route)
    {
        var (pcs, _, _, _, used) = await CalculateMarchAsync(
            new[] { Row(D(2026, 1, 5), D(2026, 3, 16), true), Row(D(2026, 3, 16), null, false) },
            CustomOn(D(2026, 3, 17)));

        await pcs.RecheckPayInputsUnderLockAsync(Profile(Emp), D(2026, 3, 1), D(2026, 3, 31), used, route);
    }

    // ─── (F) one edit at a time ───────────────────────────────────────────

    /// <summary>
    /// <b>N (Unit; the unit twin of M-19's Docker fact).</b> AC-1.2, P-8: a customary day added after the calculation (a
    /// public-sector institution gives Tuesday 17 March a paid day off) changes the March run's customs, so the recheck
    /// refuses the month: <c>payroll-inputs-changed</c>, month March 2026, the export's sentence; the server-side detail
    /// names a configuration run and no value. No rule is called.
    /// <para><b>Red conditions.</b> M-19 (customs left out of the recheck's comparison) lets the month pass, so
    /// <c>ThrowsAsync</c> fails with "No exception was thrown".</para>
    /// </summary>
    [Fact]
    public async Task CustomAddedAfterTheCalculation_Refused()
    {
        var (pcs, engine, _, customs, used) = await CalculateMarchAsync(Array.Empty<HrFactsMembershipRow>());
        var callsBefore = engine.Calls.Count;

        customs.ByOrg["STY01"] = new[] { CustomOn(D(2026, 3, 17)) };

        var ex = await Assert.ThrowsAsync<PayInputsChangedException>(() =>
            pcs.RecheckPayInputsUnderLockAsync(
                Profile(Emp), D(2026, 3, 1), D(2026, 3, 31), used, PeriodCalculationService.PayInputsRoute.Export));

        AssertRefusedForMarch(ex);
        Assert.Contains("configuration run", ex.Message);
        Assert.Equal(callsBefore, engine.Calls.Count); // the recheck calls no rule
    }

    /// <summary>
    /// <b>N (Unit; M-19's twin).</b> AC-1.2, P-7: a custom whose paid mode is edited
    /// (given to all becomes on request) is a change of a frozen value, so the month is refused although the same day
    /// holds a custom before and after.
    /// <para><b>Red conditions.</b> A comparison that looked only at which days hold a custom, not at their paid mode,
    /// lets the month pass.</para>
    /// </summary>
    [Fact]
    public async Task CustomPaidModeEditedAfterTheCalculation_Refused()
    {
        var (pcs, _, _, customs, used) = await CalculateMarchAsync(Array.Empty<HrFactsMembershipRow>(), CustomOn(D(2026, 3, 17)));

        customs.ByOrg["STY01"] = new[] { CustomOn(D(2026, 3, 17)) with { PaidMode = "ON_REQUEST" } };

        var ex = await Assert.ThrowsAsync<PayInputsChangedException>(() =>
            pcs.RecheckPayInputsUnderLockAsync(
                Profile(Emp), D(2026, 3, 1), D(2026, 3, 31), used, PeriodCalculationService.PayInputsRoute.Export));

        AssertRefusedForMarch(ex);
    }

    /// <summary>
    /// <b>N (Unit).</b> AC-1.2, P-7: a membership edit dated inside the month after the calculation (off from Monday 16
    /// March) cuts the month and changes the pieces, so the recheck refuses it; the correction route carries the
    /// correction's sentence.
    /// <para><b>Red conditions.</b> Observed red under M-7 ("compare nothing": <c>EnsurePayInputsUnchanged</c> returns before it
    /// compares), on both route cases, "No exception was thrown". No single-comparison break can redden it: the pieces, the
    /// configuration runs (a cut month has two runs, not one) and the timeline each catch the edit, so removing one or two of
    /// them leaves it green (observed green under L-14, which removed the piece and timeline comparisons).</para>
    /// </summary>
    [Theory]
    [InlineData(PeriodCalculationService.PayInputsRoute.Export)]
    [InlineData(PeriodCalculationService.PayInputsRoute.Correction)]
    public async Task MembershipEditedInsideTheMonthAfterTheCalculation_Refused(PeriodCalculationService.PayInputsRoute route)
    {
        var (pcs, _, hr, _, used) = await CalculateMarchAsync(Array.Empty<HrFactsMembershipRow>());

        hr.Rows = new[] { Row(D(2026, 3, 16), null, false) };

        var ex = await Assert.ThrowsAsync<PayInputsChangedException>(() =>
            pcs.RecheckPayInputsUnderLockAsync(Profile(Emp), D(2026, 3, 1), D(2026, 3, 31), used, route));

        AssertRefusedForMarch(ex, route == PeriodCalculationService.PayInputsRoute.Correction
            ? PayInputsChangedException.CorrectionSentence
            : PayInputsChangedException.ExportSentence);
    }

    /// <summary>
    /// <b>N (Unit; the "compare nothing" mutation M-7's shape).</b> R-D20, O-2: a membership edit dated M's last day plus one
    /// (Wednesday 1 April 2026, the day after March), arriving after the calculation, changes the day-after value (true to
    /// false) that sits on March's last piece, and adds a timeline row. The recheck refuses it: <c>payroll-inputs-changed</c>
    /// for March, and the detail names the last piece (index <c>Pieces.Count - 1</c>, which R-D20 fixes; since S150 TASK-15070 a month has no piece before its first day)
    /// and no value.
    /// <para><b>Red conditions.</b> The <c>Contains</c> pins that the last piece's day-after value catches the edit: under L-5
    /// (the day-after value read on M's last day) both sides hold true, the pieces compare equal, the timeline refuses with a
    /// different detail, and the fact fails (observed, with <c>stayer</c> day-after fact the only other red among the three
    /// membership unit classes run). Any recheck that compared nothing (M-7) lets it pass.</para>
    /// </summary>
    [Fact]
    public async Task MembershipEditDatedTheDayAfterTheMonth_Refused_NamesTheLastPiece()
    {
        var (pcs, _, hr, _, used) = await CalculateMarchAsync(Array.Empty<HrFactsMembershipRow>());
        Assert.True(used.Pieces[^1].OnFlexSchemeDayAfter); // non-vacuity: on the day after, as calculated

        hr.Rows = new[] { Row(D(2026, 4, 1), null, false) };

        var ex = await Assert.ThrowsAsync<PayInputsChangedException>(() =>
            pcs.RecheckPayInputsUnderLockAsync(
                Profile(Emp), D(2026, 3, 1), D(2026, 3, 31), used, PeriodCalculationService.PayInputsRoute.Export));

        AssertRefusedForMarch(ex);
        // The last piece (R-D20 puts the day-after value there), not a literal index: it does not depend on how many pieces March has.
        Assert.Contains($"piece {used.Pieces.Count - 1} differs", ex.Message);
    }

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/L-3).</b> R-D17: a membership change dated BEFORE the month, inside the window, is the
    /// case no piece comparison can catch, and the timeline alone must name it. February 2026 is calculated with the ledger
    /// started in January (so the window starts on 1 January); the person was off from Monday 12 January to Monday 20
    /// January. After the calculation HR moves the end of that off interval to Thursday 22 January: no February piece
    /// (and no piece before February) changes, no customs change, and only the timeline differs. The recheck
    /// refuses with <c>payroll-inputs-changed</c>, and the detail names "membership timeline row 2 differs" and neither a
    /// piece nor a configuration run. The recheck reads no ledger record (its window start is the frozen first row).
    /// <para><b>Red conditions.</b> L-3 (the timeline left out of the comparison) lets the month pass: <c>ThrowsAsync</c>
    /// fails with "No exception was thrown". A comparison that covered the pieces only would fail the same way.</para>
    /// </summary>
    [Fact]
    public async Task MembershipEditedBeforeTheMonth_InsideTheWindow_IsNamedByTheTimelineAlone_NoLedgerRead()
    {
        var hr = new HrFactsRows(new[]
        {
            Row(D(2026, 1, 12), D(2026, 1, 20), false),
            Row(D(2026, 1, 20), null, true),
        });
        // S150 R-D62: January's record carries the history it was paid on, the rows above cut to its window (on 1-11
        // January, off 12-19, on from 20 January to 1 February), so admission's walk (C3-R1) finds January current and the
        // calculation runs. The edit below comes after the calculation, so the pay-inputs recheck is still the refusal.
        var ledger = InMemoryFlexLedgerReader.ClosedAt(
            D(2026, 2, 1), 0m, "2026-01-01..2026-01-11 ON; 2026-01-12..2026-01-19 OFF; 2026-01-20..2026-02-01 ON");
        var engine = new RecordingRuleEngine();
        var pcs = BuildPcs(engine, flexLedgerReader: ledger, employeeHrFactsReader: hr);
#pragma warning disable CS0618 // The planless shim IS the surviving production path (/calculate-and-export).
        var outcome = await pcs.CalculateWithOutcomeAsync(Profile(Emp), D(2026, 2, 1), D(2026, 2, 28));
#pragma warning restore CS0618
        Assert.True(outcome.Result.Success, outcome.Result.ErrorMessage);
        var used = Assert.IsType<PlanInputs>(outcome.PlanInputs);
        Assert.Equal(
            new[] { (D(2026, 1, 1), true), (D(2026, 1, 12), false), (D(2026, 1, 20), true) },
            used.MembershipTimeline!.Select(r => (r.From, r.OnFlexScheme)).ToArray()); // non-vacuity: three rows, from S

        hr.Rows = new[]
        {
            Row(D(2026, 1, 12), D(2026, 1, 22), false),
            Row(D(2026, 1, 22), null, true),
        };
        var ledgerReadsBefore = ledger.ReadCount;

        var ex = await Assert.ThrowsAsync<PayInputsChangedException>(() =>
            pcs.RecheckPayInputsUnderLockAsync(
                Profile(Emp), D(2026, 2, 1), D(2026, 2, 28), used, PeriodCalculationService.PayInputsRoute.Export));

        Assert.Equal(D(2026, 2, 1), ex.Month);
        Assert.Equal("2026-02", ex.MonthText);
        Assert.Equal(PayInputsChangedException.ExportSentence, ex.ErrorSentence);
        Assert.Contains("membership timeline row 2 differs", ex.Message);
        Assert.DoesNotContain("piece", ex.Message);
        Assert.DoesNotContain("configuration run", ex.Message);
        Assert.Equal(ledgerReadsBefore, ledger.ReadCount); // R-D17: no ledger record is read by the recheck
    }

    // ─── (F) a `used` with no timeline ────────────────────────────────────

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/L-3).</b> R-D17, R-D25: a `used` with NO membership timeline is refused, never passed
    /// (a record written before wave 1, or a damaged one), after a derivation that succeeds. March is calculated with the
    /// readers answering "nothing"; the frozen inputs are then given no timeline; the recheck answers
    /// <c>payroll-inputs-changed</c> for March with the route's sentence, the detail naming "frozen on one side only", and
    /// never an index exception. No rule is called and no manifest is persisted by the recheck.
    /// <para><b>Red conditions.</b> L-3 (the timeline left out of the comparison) lets it pass: "No exception was thrown".
    /// A recheck that took the window start from <c>used.MembershipTimeline[0]</c> unguarded throws
    /// <see cref="ArgumentOutOfRangeException"/> or <see cref="NullReferenceException"/> instead.</para>
    /// </summary>
    [Theory]
    [InlineData(PeriodCalculationService.PayInputsRoute.Export)]
    [InlineData(PeriodCalculationService.PayInputsRoute.Correction)]
    public async Task UsedWithNoTimeline_Refused_NeverPassed_NothingWritten(PeriodCalculationService.PayInputsRoute route)
    {
        var (pcs, engine, _, _, used) = await CalculateMarchAsync(Array.Empty<HrFactsMembershipRow>());
        var callsBefore = engine.Calls.Count;

        var ex = await Assert.ThrowsAsync<PayInputsChangedException>(() =>
            pcs.RecheckPayInputsUnderLockAsync(
                Profile(Emp), D(2026, 3, 1), D(2026, 3, 31), used with { MembershipTimeline = null }, route));

        AssertRefusedForMarch(ex, route == PeriodCalculationService.PayInputsRoute.Correction
            ? PayInputsChangedException.CorrectionSentence
            : PayInputsChangedException.ExportSentence);
        Assert.Contains("frozen on one side only", ex.Message);
        Assert.Equal(callsBefore, engine.Calls.Count);
    }

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/L-3).</b> R-D17, R-D25: a `used` with an EMPTY timeline is refused exactly as a missing
    /// one, by name, never with an index exception. March has no HR-facts rows, so the fresh timeline is one row; the detail
    /// names "0 membership timeline row(s) used, 1 now".
    /// <para><b>Red conditions.</b> L-3 lets it pass; an unguarded <c>[0]</c> on the empty list throws
    /// <see cref="ArgumentOutOfRangeException"/>, failing <c>ThrowsAsync&lt;PayInputsChangedException&gt;</c> on the type.</para>
    /// </summary>
    [Fact]
    public async Task UsedWithAnEmptyTimeline_Refused_ByName_NeverAnIndexException()
    {
        var (pcs, _, _, _, used) = await CalculateMarchAsync(Array.Empty<HrFactsMembershipRow>());

        var ex = await Assert.ThrowsAsync<PayInputsChangedException>(() =>
            pcs.RecheckPayInputsUnderLockAsync(
                Profile(Emp), D(2026, 3, 1), D(2026, 3, 31),
                used with { MembershipTimeline = Array.Empty<FrozenMembershipRow>() },
                PeriodCalculationService.PayInputsRoute.Export));

        AssertRefusedForMarch(ex);
        Assert.Contains("0 membership timeline row(s) used, 1 now", ex.Message);
    }

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/L-3).</b> R-D25: only a timeline difference is named as such. Two inputs equal in every
    /// piece, run and the cutoff and different in one timeline row are refused with "membership timeline row 0 differs".
    /// <para><b>Red conditions.</b> L-3 (timeline left out) lets the pair pass; a comparison that named the wrong member
    /// fails the <c>Assert.Contains</c>.</para>
    /// </summary>
    [Fact]
    public void OnlyTheTimelineDiffers_NamedAsTheTimelineRow()
    {
        var piece = new FrozenPiece(D(2026, 3, 1), D(2026, 3, 31), 1.0m, "HK", null) { OrgId = "STY01", OnFlexScheme = true };
        var run = new FrozenConfigRun(
            D(2026, 3, 1), D(2026, 3, 31), "HK", "OK24", null, "STY01",
            EngineConfigRequests.Config("HK", "OK24")) { CustomaryDays = Array.Empty<FrozenCustomaryDay>() };

        PlanInputs With(bool on) => new(
            Pieces: new[] { piece },
            SettlementCutoff: null,
            OpeningFlexBalance: 0m,
            EntryEventIds: Array.Empty<Guid>(),
            AbsenceEventIds: Array.Empty<Guid>(),
            AsOfOutboxId: 1,
            EntriesDigest: new string('a', 64),
            AbsencesDigest: new string('b', 64),
            EvaluationModel: "monthly-norm-v1") // S150 r3.1 S1-2: v4 -> v1
        {
            ConfigRuns = new[] { run },
            MembershipTimeline = new[] { new FrozenMembershipRow(D(2026, 3, 1), on) },
        };

        var ex = Assert.Throws<PayInputsChangedException>(() =>
            PeriodCalculationService.EnsurePayInputsUnchanged(
                With(true), With(false), D(2026, 3, 1), PeriodCalculationService.PayInputsRoute.Export));

        AssertRefusedForMarch(ex);
        Assert.Contains("membership timeline row 0 differs", ex.Message);
        Assert.DoesNotContain("piece", ex.Message);
        Assert.DoesNotContain("configuration run", ex.Message);

        // The control: equal timelines pass.
        PeriodCalculationService.EnsurePayInputsUnchanged(
            With(true), With(true), D(2026, 3, 1), PeriodCalculationService.PayInputsRoute.Export);
    }

    /// <summary>
    /// <b>N (Unit; mutation 15013-T/L-10).</b> R-D25: the derivation's own refusals keep their order and win over
    /// the timeline refusal. A `used` with no timeline whose fresh derivation cannot read the configuration answers the
    /// recording-time 503 (<see cref="RecordingConfigUnavailableException"/>), not <c>payroll-inputs-changed</c>: an outage
    /// is not "the inputs changed".
    /// <para><b>Red conditions.</b> A timeline refusal placed before the derivation answers 409 here and fails
    /// <c>ThrowsAsync&lt;RecordingConfigUnavailableException&gt;</c> on the type.</para>
    /// </summary>
    [Fact]
    public async Task UsedWithNoTimeline_AndAFailedConfigurationRead_Answers503_NotTheTimelineRefusal()
    {
        var engine = new RecordingRuleEngine();
        var pcs = BuildPcs(engine, configLookup: new ThrowingConfigLookup());
        var used = new PlanInputs(
            Pieces: new[] { new FrozenPiece(D(2026, 3, 1), D(2026, 3, 31), 1.0m, "HK", null) { OrgId = "STY01" } },
            SettlementCutoff: null,
            OpeningFlexBalance: 0m,
            EntryEventIds: Array.Empty<Guid>(),
            AbsenceEventIds: Array.Empty<Guid>(),
            AsOfOutboxId: 1,
            EntriesDigest: new string('a', 64),
            AbsencesDigest: new string('b', 64),
            EvaluationModel: "monthly-norm-v1"); // S150 r3.1 S1-2: v4 -> v1

        await Assert.ThrowsAsync<RecordingConfigUnavailableException>(() =>
            pcs.RecheckPayInputsUnderLockAsync(
                Profile(Emp), D(2026, 3, 1), D(2026, 3, 31), used, PeriodCalculationService.PayInputsRoute.Export));
    }

    // ─── helpers ──────────────────────────────────────────────────────────

    private static void AssertRefusedForMarch(PayInputsChangedException ex, string? sentence = null)
    {
        Assert.Equal(D(2026, 3, 1), ex.Month);
        Assert.Equal("2026-03", ex.MonthText);
        Assert.Equal(sentence ?? PayInputsChangedException.ExportSentence, ex.ErrorSentence);
    }

    /// <summary>A paid day off for everyone (an "all" single date, whole day, given to all) on <paramref name="day"/>.</summary>
    private static CustomaryDay CustomOn(DateOnly day) =>
        new(null, day, null, null, "PAID_DAY_OFF", "WHOLE_DAY", null, null, "GIVEN_TO_ALL", D(2026, 1, 1), null, false);

    private sealed class ThrowingConfigLookup : IAgreementConfigLookup
    {
        public Task<AgreementRuleConfig> ResolveAsync(
            string orgId, string agreementCode, string okVersion, string? position, DateOnly asOf, CancellationToken ct = default)
            => throw new ConfigLookupUnavailableException("central", new InvalidOperationException("the database is down"));

        public Task<AgreementRuleConfig> ResolveCentralAsync(
            string agreementCode, string okVersion, DateOnly asOf, CancellationToken ct = default)
            => throw new ConfigLookupUnavailableException("central", new InvalidOperationException("the database is down"));
    }

    /// <summary>Calculates March 2026 on a service whose readers hold the given rows and customs; returns what a recheck needs.</summary>
    private static async Task<(PeriodCalculationService Pcs, RecordingRuleEngine Engine, HrFactsRows Hr, CustomsByOrg Customs, PlanInputs Used)>
        CalculateMarchAsync(IReadOnlyList<HrFactsMembershipRow> hrFacts, params CustomaryDay[] customsOfSty01)
    {
        var hr = new HrFactsRows(hrFacts);
        var customs = new CustomsByOrg();
        customs.ByOrg["STY01"] = customsOfSty01;
        var engine = new RecordingRuleEngine();
        var pcs = BuildPcs(engine, employeeHrFactsReader: hr, customaryDayReader: customs);

#pragma warning disable CS0618 // The planless shim IS the surviving production path (/calculate-and-export).
        var outcome = await pcs.CalculateWithOutcomeAsync(Profile(Emp), D(2026, 3, 1), D(2026, 3, 31));
#pragma warning restore CS0618
        Assert.True(outcome.Result.Success, outcome.Result.ErrorMessage);
        var used = Assert.IsType<PlanInputs>(outcome.PlanInputs);
        Assert.NotNull(used.MembershipTimeline); // non-vacuity: the calculation froze a timeline
        return (pcs, engine, hr, customs, used);
    }
}
