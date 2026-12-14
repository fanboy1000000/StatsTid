using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;
using static StatsTid.Tests.Unit.Payroll.EmploymentWindowPcsFixture;

namespace StatsTid.Tests.Unit.Payroll;

/// <summary>
/// S150 / TASK-15061-T (AC-2.20; ADR-043 D6; HRP-029; R-D72 W2e-13, W2e-16; R-D73; R-D82) - payroll reads a manager's flex-cap
/// exception, freezes it on every piece of its month, sends it to the Rule Engine, and a replay sends what was frozen.
/// Locally runnable (no database).
///
/// <para>
/// <b>In plain language.</b> A manager can decide that, for one person and one month, the flex cap removes nothing at the month's
/// end. Payroll must carry that decision into the month's proof: "exception: yes" on every piece of the month (never on the week
/// before it), and nothing at all on a month without one, so an ordinary month's stored proof is exactly what it was before. A replay
/// proves the month from the proof and never asks the table again; and a service built without the reader refuses to calculate by
/// name rather than freeze every month as having no exception.
/// </para>
///
/// <para>
/// <b>Dates, each weekday checked.</b> March 2026 opens on a Sunday, so its first week holds Monday 23 to Saturday 28 February (the
/// context piece); 16 March is a Monday; Monday 1 June 2026 opens June. The month is cut in two by a membership change (off from
/// Monday 16 March), so it has two pieces holding a day of it. Expected values come from the spec (r3.1 REF:205, ADR-043 D6, the
/// W2e rulings), never from a run. Kind <b>N</b> throughout: every fact names <c>FrozenPiece.FlexCapException</c> or
/// <c>IFlexCapExceptionReader</c>, which the sprint created; the mutations are TASK-15061-T's <c>15061-T/L-1</c> to <c>L-5</c>.
/// </para>
/// </summary>
public sealed class FlexCapExceptionFreezeTests
{
    private const string Emp = "EMP-S150-15061T-FZ";

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    /// <summary>A reader answering "an ACTIVE exception" for the one (person, year, month) it is given; counts every ask.</summary>
    private sealed class ExceptionFor : IFlexCapExceptionReader
    {
        private readonly int _year, _month;
        public ExceptionFor(int year, int month) { _year = year; _month = month; }
        public List<(string Employee, int Year, int Month)> Asked { get; } = new();

        public Task<bool> HasActiveAsync(string employeeId, int year, int month, CancellationToken ct = default)
        {
            Asked.Add((employeeId, year, month));
            return Task.FromResult(year == _year && month == _month);
        }
    }

    /// <summary>March 2026: on the scheme until 15 March, off from Monday 16 March (two pieces of the month, one context piece).</summary>
    private static (PeriodCalculationService Pcs, InMemoryRecordedHoursReader Hours, RecordingRuleEngine Engine, InMemorySegmentManifestStore Store)
        MarchService(IFlexCapExceptionReader reader)
    {
        var engine = new RecordingRuleEngine();
        var store = new InMemorySegmentManifestStore();
        var hours = WeekdayHours(Emp, D(2026, 2, 23), D(2026, 3, 31));
        var hrFacts = new HrFactsRows(new[] { new HrFactsMembershipRow(D(2026, 3, 16), null, false) });
        var pcs = BuildPcs(engine, store, hoursReader: hours, employeeHrFactsReader: hrFacts, flexCapExceptionReader: reader);
        return (pcs, hours, engine, store);
    }

    private static async Task<PeriodCalculationService.PeriodCalculationOutcome> MarchAsync(PeriodCalculationService pcs)
    {
#pragma warning disable CS0618 // The planless shim IS the surviving production path (/calculate-and-export).
        var outcome = await pcs.CalculateWithOutcomeAsync(Profile(Emp), D(2026, 3, 1), D(2026, 3, 31));
#pragma warning restore CS0618
        Assert.True(outcome.Result.Success, outcome.Result.ErrorMessage);
        return outcome;
    }

    private static string PiecesJson(SegmentManifest manifest) =>
        JsonSerializer.Serialize(manifest.PlanInputs!.Pieces, PeriodCalculationService.JsonOptions);

    private static IReadOnlyList<(string From, string To, bool? Exception)> Frozen(SegmentManifest manifest) =>
        manifest.PlanInputs!.Pieces.Select(p => (p.From.ToString("yyyy-MM-dd"), p.To.ToString("yyyy-MM-dd"), p.FlexCapException)).ToList();

    private static IReadOnlyList<(string From, string To, string? Exception)> Sent(RecordingRuleEngine engine)
    {
        using var body = JsonDocument.Parse(Assert.Single(engine.TimelineCalls).Body!);
        return body.RootElement.GetProperty("pieces").EnumerateArray()
            .Select(p => (p.GetProperty("from").GetString()!, p.GetProperty("to").GetString()!,
                p.TryGetProperty("flexCapException", out var e) ? e.GetRawText() : null))
            .ToList();
    }

    // ═════════════════════════════════════════════════════════════════════
    // Frozen on every piece holding a day of the month
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>N (Unit; AC-2.20; r3.1 REF:205).</b> March 2026 holds an ACTIVE exception and is cut in two by a membership change. Expected:
    /// <b>both</b> pieces holding a day of March (1-15 and 16-31 March) freeze <c>flexCapException</c> true, the context piece (23-28
    /// February) freezes none (null, never false); the request to the engine says the same (<c>true</c> on the two, no key on the
    /// context piece); the reader was asked for (person, 2026, 3) and nothing else.
    /// <para><b>Red conditions (N).</b> <c>15061-T/L-2</c> (the member set on the first segment's piece only) leaves the second piece
    /// null, failing the frozen and the sent assertions; <c>15061-T/L-1</c> is the recheck's (see
    /// <c>FlexCapExceptionRecheckTests</c>' facts).</para>
    /// </summary>
    [Fact]
    public async Task ActiveException_CutMonth_FreezesTrueOnBothPieces_NeverOnTheContextPiece()
    {
        var reader = new ExceptionFor(2026, 3);
        var (pcs, _, engine, store) = MarchService(reader);

        var outcome = await MarchAsync(pcs);

        var manifest = store.Manifests[outcome.ManifestId];
        Assert.Equal(
            new (string, string, bool?)[] { ("2026-02-23", "2026-02-28", null), ("2026-03-01", "2026-03-15", true), ("2026-03-16", "2026-03-31", true) },
            Frozen(manifest));
        Assert.Equal(
            new (string, string, string?)[] { ("2026-02-23", "2026-02-28", null), ("2026-03-01", "2026-03-15", "true"), ("2026-03-16", "2026-03-31", "true") },
            Sent(engine));
        Assert.Equal(new[] { (Emp, 2026, 3) }, reader.Asked.Distinct().ToArray());
    }

    /// <summary>
    /// <b>N (Unit; AC-2.20).</b> A month with NO exception freezes the member nowhere: the key is absent from every frozen piece (so the
    /// stored bytes equal a pre-W2e proof's) and from the request's pieces; never <c>false</c>. Non-vacuity: the same month with an
    /// exception differs from this one's piece JSON by exactly the one key <c>flexCapException</c> on the two in-month pieces.
    /// <para><b>Red conditions (N).</b> <c>15061-T/L-3</c> (the member frozen as <c>false</c> instead of omitted) writes
    /// <c>"flexCapException":false</c> on each piece, failing the <c>DoesNotContain</c>.</para>
    /// </summary>
    [Fact]
    public async Task NoException_MemberIsAbsentFromTheFrozenBytesAndTheRequest()
    {
        var (plain, _, plainEngine, plainStore) = MarchService(new ExceptionFor(2026, 4)); // an exception, but for April
        var plainOutcome = await MarchAsync(plain);
        var (excepted, _, _, exceptedStore) = MarchService(new ExceptionFor(2026, 3));
        var exceptedOutcome = await MarchAsync(excepted);

        var plainJson = PiecesJson(plainStore.Manifests[plainOutcome.ManifestId]);
        Assert.DoesNotContain("flexCapException", plainJson);
        Assert.DoesNotContain("flexCapException", JsonSerializer.Serialize(plainStore.Manifests[plainOutcome.ManifestId].PlanInputs, PeriodCalculationService.JsonOptions));
        Assert.All(Sent(plainEngine), p => Assert.Null(p.Exception));

        var exceptedPieces = JsonDocument.Parse(PiecesJson(exceptedStore.Manifests[exceptedOutcome.ManifestId])).RootElement.EnumerateArray().ToList();
        var plainPieces = JsonDocument.Parse(plainJson).RootElement.EnumerateArray().ToList();
        Assert.Equal(plainPieces.Count, exceptedPieces.Count);
        for (var i = 0; i < plainPieces.Count; i++)
        {
            var plainKeys = plainPieces[i].EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToList();
            var exceptedKeys = exceptedPieces[i].EnumerateObject().Select(p => p.Name).Where(n => n != "flexCapException").OrderBy(n => n, StringComparer.Ordinal).ToList();
            Assert.Equal(plainKeys, exceptedKeys);
        }
        Assert.Equal(2, exceptedPieces.Count(p => p.TryGetProperty("flexCapException", out _)));
    }

    /// <summary>
    /// <b>N (Unit; R-D82, the carry C-1).</b> A leaver's month (last day Sunday 15 March 2026, cut again by a profile change on
    /// Wednesday 11 March) with an exception: the 16-31 March segment is not employed and has no piece; EVERY piece holding a day of the
    /// period (1-10 and 11-15 March) carries true and so does the request's - the engine compares every in-period piece and refuses a
    /// disagreement, so the mark is never filtered by the cutoff or by the membership.
    /// <para><b>Red conditions (N).</b> <c>15061-T/L-2</c> (first piece only) leaves 11-15 March null.</para>
    /// </summary>
    [Fact]
    public async Task LeaverMonth_EveryInPeriodPieceCarriesTheException()
    {
        var engine = new RecordingRuleEngine();
        var store = new InMemorySegmentManifestStore();
        var hours = WeekdayHours(Emp, D(2026, 2, 23), D(2026, 3, 31));
        var pcs = BuildPcs(engine, store, hoursReader: hours, flexCapExceptionReader: new ExceptionFor(2026, 3));
        // The planner cuts March at the last day (15 March) and at a profile change on 11 March: two EMPLOYED segments, then NOT_EMPLOYED.
        var plan = Plan(Emp, D(2026, 3, 1), D(2026, 3, 31), new[] { new EmploymentWindow(null, D(2026, 3, 15)) }, profileChangeDates: new[] { D(2026, 3, 11) });

#pragma warning disable CS0618
        var outcome = await pcs.CalculateWithOutcomeAsync(plan, Profile(Emp));
#pragma warning restore CS0618
        Assert.True(outcome.Result.Success, outcome.Result.ErrorMessage);

        var inPeriod = Frozen(store.Manifests[outcome.ManifestId]).Where(p => string.CompareOrdinal(p.To, "2026-03-01") >= 0).ToList();
        Assert.Equal(
            new (string, string, bool?)[] { ("2026-03-01", "2026-03-10", true), ("2026-03-11", "2026-03-15", true) },
            inPeriod);
        Assert.Equal(
            new (string, string, string?)[] { ("2026-03-01", "2026-03-10", "true"), ("2026-03-11", "2026-03-15", "true") },
            Sent(engine).Where(p => string.CompareOrdinal(p.To, "2026-03-01") >= 0).ToList());
    }

    // ═════════════════════════════════════════════════════════════════════
    // A replay sends the frozen value and never asks
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>N (Unit; the precedents <c>PayrollFlexInputsRequestTests.Replay_SendsTheFrozenValues_NotTheLiveOnes</c> and
    /// <c>MembershipBoundaryFreezeTests.W0Manifest_…OnAServiceWithNeitherReader</c>).</b> March's proof, frozen with the exception, is replayed
    /// twice: on a service whose live reader says "no exception" and counts its asks, and on a service built WITHOUT the reader. Both
    /// replays succeed and send <c>true</c> on the two in-month pieces (the frozen value, not the live answer); the counting reader was
    /// never asked (zero).
    /// <para><b>Red conditions (N).</b> <c>15061-T/L-4</c> (the replay consults the reader) makes the counting reader's asks 1 and sends no
    /// <c>true</c> from the live answer; the reader-less replay would refuse.</para>
    /// </summary>
    [Fact]
    public async Task Replay_SendsTheFrozenException_NeverAsksTheReader_AndNeedsNone()
    {
        var (forwardPcs, hours, _, store) = MarchService(new ExceptionFor(2026, 3));
        var forward = await MarchAsync(forwardPcs);

        var live = new ExceptionFor(2026, 99); // answers "no exception" for March
        var withReaderEngine = new RecordingRuleEngine();
        var withReader = BuildPcs(withReaderEngine, store, hoursReader: hours, flexCapExceptionReader: live);
        var first = await withReader.ReplayAsync(forward.ManifestId);

        var withoutEngine = new RecordingRuleEngine();
        var without = new PeriodCalculationService(
            new SingleClientHttpFactory(withoutEngine),
            mappingService: null!,
            store,
            Configuration(),
            NullLogger<PeriodCalculationService>.Instance,
            classificationProvider: new FixedClassifications(),
            hoursReader: hours,
            priorPeriodApprovalReader: new AlwaysApprovedPriorPeriods(),
            flexLedgerReader: new InMemoryFlexLedgerReader(),
            organisationHistoryReader: new NoTransferDates());
        // flexCapExceptionReader, employeeHrFactsReader, customaryDayReader and configLookup deliberately omitted: a replay reads only the proof.
        var second = await without.ReplayAsync(forward.ManifestId);

        Assert.True(first.Success, first.ErrorMessage);
        Assert.True(second.Success, second.ErrorMessage);
        Assert.Empty(live.Asked);
        var expected = new (string, string, string?)[] { ("2026-02-23", "2026-02-28", null), ("2026-03-01", "2026-03-15", "true"), ("2026-03-16", "2026-03-31", "true") };
        Assert.Equal(expected, Sent(withReaderEngine));
        Assert.Equal(expected, Sent(withoutEngine));
    }

    private sealed class FixedClassifications : IRuleClassificationProvider
    {
        public IReadOnlyList<RuleClassification> GetClassifications() => RuleSet;
    }

    // ═════════════════════════════════════════════════════════════════════
    // The wire: the pieces of the timeline request, byte for byte
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>N (Unit; carry C-2's payroll half; R-5a-170 item 6).</b> June 2026 (Monday 1 June; one piece, 1-30 June; HK, fraction 1.0, no
    /// position, on the scheme) is calculated twice and the timeline request's body is read as text. Expected, member by member and in
    /// this order: the body's own members are <c>employeeId, periodStart, periodEnd, settlementCutoff, pieces, entries, absences,
    /// previousFlexBalance, customaryDays, onFlexSchemeDayAfter</c>. The piece with NO exception begins
    /// <c>{"from":"2026-06-01","to":"2026-06-30","partTimeFraction":1.0,"agreementCode":"HK","position":null,"config":{</c> and ends
    /// <c>,"onFlexScheme":true}</c> (the bytes the piece had before the member existed: the probe of TASK-15061 compared them with the
    /// old anonymous body); the same month WITH an exception ends <c>,"onFlexScheme":true,"flexCapException":true}</c>: the key is
    /// appended last and nothing else of the piece differs. The configuration object between the two is not pinned here (this task
    /// does not touch it).
    /// <para><b>Red conditions (N).</b> <c>15061-T/L-3</c> (frozen false) ends the no-exception piece
    /// <c>,"flexCapException":false}</c>; a body that wrote the key as null on every piece ends it <c>,"flexCapException":null}</c>.</para>
    /// </summary>
    [Fact]
    public async Task TimelineRequestBody_PieceBytes_WithoutAndWithTheException()
    {
        const string Start = """{"from":"2026-06-01","to":"2026-06-30","partTimeFraction":1.0,"agreementCode":"HK","position":null,"config":{""";
        var plain = await JuneBodyAsync(new ExceptionFor(2026, 7)); // an exception, but for July
        var excepted = await JuneBodyAsync(new ExceptionFor(2026, 6));

        var members = new[] { "employeeId", "periodStart", "periodEnd", "settlementCutoff", "pieces", "entries", "absences", "previousFlexBalance", "customaryDays", "onFlexSchemeDayAfter" };
        Assert.Equal(members, plain.Members);
        Assert.Equal(members, excepted.Members);
        var plainPiece = Assert.Single(plain.Pieces);
        var exceptedPiece = Assert.Single(excepted.Pieces);
        Assert.StartsWith(Start, plainPiece);
        Assert.EndsWith(""","onFlexScheme":true}""", plainPiece);
        Assert.StartsWith(Start, exceptedPiece);
        Assert.EndsWith(""","onFlexScheme":true,"flexCapException":true}""", exceptedPiece);
        Assert.Equal(plainPiece[..^1] + ""","flexCapException":true}""", exceptedPiece);
    }

    private static async Task<(IReadOnlyList<string> Members, IReadOnlyList<string> Pieces)> JuneBodyAsync(IFlexCapExceptionReader reader)
    {
        var engine = new RecordingRuleEngine();
        var pcs = BuildPcs(engine, hoursReader: WeekdayHours(Emp, D(2026, 6, 1), D(2026, 6, 30)), flexCapExceptionReader: reader);
#pragma warning disable CS0618 // The planless shim IS the surviving production path (/calculate-and-export).
        var outcome = await pcs.CalculateWithOutcomeAsync(Profile(Emp), D(2026, 6, 1), D(2026, 6, 30));
#pragma warning restore CS0618
        Assert.True(outcome.Result.Success, outcome.Result.ErrorMessage);
        using var body = JsonDocument.Parse(Assert.Single(engine.TimelineCalls).Body!);
        return (body.RootElement.EnumerateObject().Select(p => p.Name).ToList(),
            body.RootElement.GetProperty("pieces").EnumerateArray().Select(p => p.GetRawText()).ToList());
    }

    // ═════════════════════════════════════════════════════════════════════
    // Never silent
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>N (Unit; the precedent <c>PcsNeverSilentTests.NoHoursReader_Calculation_Throws_NamesRegistration</c>).</b> A forward calculation on a
    /// service built WITHOUT <see cref="IFlexCapExceptionReader"/> throws <see cref="InvalidOperationException"/> naming
    /// <c>IFlexCapExceptionReader</c> and the registration file, and it observes exactly three things: the customs reader (the derivation's own read, which comes
    /// after the refusal) was never asked, the engine received no call and no manifest was stored. It does NOT prove that admission's
    /// earlier reads (HR facts, approval, hours) did not run; the refusal is the first statement of the derivation, not of the call.
    /// <para><b>Red conditions (N).</b> <c>15061-T/L-5</c> (the refusal moved after the customs read) asks the customs reader once; with the
    /// refusal removed the calculation would succeed and freeze the month as having no exception.</para>
    /// </summary>
    [Fact]
    public async Task NoExceptionReader_Calculation_Throws_NamesRegistration_ReadsNoCustoms_CallsNoEngine_StoresNothing()
    {
        var engine = new RecordingRuleEngine();
        var store = new InMemorySegmentManifestStore();
        var customs = new CustomsByOrg();
        var pcs = new PeriodCalculationService(
            new SingleClientHttpFactory(engine),
            mappingService: null!,
            store,
            Configuration(),
            NullLogger<PeriodCalculationService>.Instance,
            classificationProvider: new FixedClassifications(),
            hoursReader: WeekdayHours(Emp, D(2026, 6, 1), D(2026, 6, 30)),
            priorPeriodApprovalReader: new AlwaysApprovedPriorPeriods(),
            flexLedgerReader: new InMemoryFlexLedgerReader(),
            organisationHistoryReader: new NoTransferDates(),
            employeeHrFactsReader: new NoHrFactsRows(),
            customaryDayReader: customs,
            configLookup: new FakeConfigLookup());
        // flexCapExceptionReader deliberately omitted: this fact is ABOUT the missing registration.

#pragma warning disable CS0618 // The planless shim IS the surviving production path (/calculate-and-export).
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            pcs.CalculateWithOutcomeAsync(Profile(Emp), D(2026, 6, 1), D(2026, 6, 30)));
#pragma warning restore CS0618

        Assert.Contains("IFlexCapExceptionReader", ex.Message);
        Assert.Contains("src/Integrations/StatsTid.Integrations.Payroll/Program.cs", ex.Message);
        Assert.Empty(customs.Asked);
        Assert.Empty(engine.Calls);
        Assert.Empty(store.Manifests);
    }
}
