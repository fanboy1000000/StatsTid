using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;
using static StatsTid.Tests.Unit.Payroll.EmploymentWindowPcsFixture;

namespace StatsTid.Tests.Unit.Payroll;

/// <summary>
/// S150 / TASK-15043-T (R-D43; R-5a-127; R-D60's declared deviations 7 and 9) - payroll now SENDS the Rule Engine the
/// three inputs it had only frozen (the institution's customary days, each piece's flex membership and the membership on
/// the day after the month), sends a replay exactly what was frozen, and refuses a damaged customs list by name before
/// any engine call. Locally runnable (no database).
///
/// <para>
/// <b>In plain language.</b> Since wave 1 every month's proof holds the customary days (a paid 24 December, say) and
/// whether the person was on the flex scheme. Until TASK-15043 payroll did not pass them on, so the engine credited no
/// customary day and treated everyone as on the scheme. These facts read the requests payroll sends and check the three
/// values are on them: as one flat list of customs on the month's call, the piece's own customs on each per-segment
/// absence call, the membership on every piece, and the day after on the call. They also check what payroll does with
/// a damaged customs list (an unknown kind, a paid day off with no paid mode, two on one date): it stops, says which
/// entry is wrong without naming a date, and asks the engine nothing, because the engine looks only at the days it
/// evaluates and a bad entry on another day would slip through.
/// </para>
///
/// <para>
/// <b>Harness and precedent.</b> The real <see cref="PeriodCalculationService"/> over the DB-free fixture
/// (<see cref="EmploymentWindowPcsFixture"/>): the recording rule-engine stub captures each request body, and a damaged
/// proof is replayed from a fixed store, the method of <c>FrozenInputsRefusalTests.ReplayDamagedAsync</c> (S148
/// TASK-14830 FU-T). Dates were checked: 25 February 2026 is a Wednesday (before March: no piece covers it), 16 March a Monday, 17 March a Tuesday; 1 June 2026 is a Monday.
/// </para>
/// </summary>
public sealed class PayrollFlexInputsRequestTests
{
    private const string Emp = "EMP-S150-15043T-RQ";

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private static HrFactsMembershipRow Row(DateOnly from, DateOnly? to, bool? on) => new(from, to, on);

    private static CustomaryDay Custom(DateOnly single, string kind, string part, string? paidMode) =>
        new(null, single, null, null, kind, part, null, null, paidMode, D(2026, 1, 1), null, false);

    // ═════════════════════════════════════════════════════════════════════
    // The requests carry the three inputs (R-D43)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (Unit).</b> R-D43 (ADR-043 D2, D9). March 2026 for a person on the scheme until Sunday 15 March, off from
    /// Monday 16 March and on again from Wednesday 1 April, at an institution (STY01) with a paid day off given to all on
    /// Wednesday 25 February (a day before March, which no piece covers) and a closure day on Tuesday 17 March. Expected:
    /// <list type="bullet">
    ///   <item>the timeline request's pieces are 1 to 15 March and 16 to 31 March (S150 TASK-15070: no piece before the
    ///   month), with <c>onFlexScheme</c> true, false;</item>
    ///   <item>its <c>onFlexSchemeDayAfter</c> is true, the membership on 1 April (not the last piece's false);</item>
    ///   <item>its <c>customaryDays</c> is ONE flat list in piece order: 17 March (CLOSURE_DAY, WHOLE_DAY, no paid mode)
    ///   alone: the 25 February custom lies before the month and is sent nowhere;</item>
    ///   <item>the two per-segment absence requests carry their own piece's customs: 1 to 15 March an empty list, 16 to 31
    ///   March the 17 March closure day.</item>
    /// </list>
    /// <para><b>Red conditions (F).</b> On master (<c>b9d94383</c>, before TASK-15043) the timeline payload carries no
    /// <c>onFlexScheme</c>, no <c>onFlexSchemeDayAfter</c> and no <c>customaryDays</c>, and the absence payload no
    /// <c>customaryDays</c>; the first <c>GetProperty</c> on a missing member throws <see cref="KeyNotFoundException"/>
    /// (run on <c>b9d94383</c>; the failure is quoted in TASK-15043-T's report).</para>
    /// </summary>
    [Fact]
    public async Task Requests_CarryTheFrozenCustoms_EachPiecesMembership_AndTheDayAfter()
    {
        var engine = new RecordingRuleEngine();
        var (pcs, _) = MarchService(engine);

#pragma warning disable CS0618 // The planless shim IS the surviving production path (/calculate-and-export).
        var outcome = await pcs.CalculateWithOutcomeAsync(Profile(Emp), D(2026, 3, 1), D(2026, 3, 31));
#pragma warning restore CS0618
        Assert.True(outcome.Result.Success, outcome.Result.ErrorMessage);

        using var timeline = JsonDocument.Parse(Assert.Single(engine.TimelineCalls).Body!);
        AssertMarchTimelineRequest(timeline.RootElement);
        AssertMarchAbsenceRequests(engine);
    }

    /// <summary>
    /// <b>F (Unit).</b> R-D43: "a replay sends the frozen values; nothing is re-read". The March month above is replayed
    /// from its proof on a service whose live readers now say "no HR-facts rows" (on all month) and "no customs": the
    /// replay's timeline and absence requests carry exactly the forward values (the same pieces' membership, the same
    /// day-after value, the same flat customs list, the same per-segment customs).
    /// <para><b>Red conditions (F).</b> On master the payloads carry none of the members (as above). A replay that
    /// re-read the live sources would send three on pieces, a day after of true and no customs, failing the
    /// <c>onFlexScheme</c> and <c>customaryDays</c> assertions.</para>
    /// </summary>
    [Fact]
    public async Task Replay_SendsTheFrozenValues_NotTheLiveOnes()
    {
        var store = new InMemorySegmentManifestStore();
        var (forwardPcs, hours) = MarchService(new RecordingRuleEngine(), store);
#pragma warning disable CS0618 // The planless shim IS the surviving production path (/calculate-and-export).
        var forward = await forwardPcs.CalculateWithOutcomeAsync(Profile(Emp), D(2026, 3, 1), D(2026, 3, 31));
#pragma warning restore CS0618
        Assert.True(forward.Result.Success, forward.Result.ErrorMessage);

        var replayEngine = new RecordingRuleEngine();
        var replayPcs = BuildPcs(replayEngine, store, hoursReader: hours); // live readers: no rows, no customs
        var replay = await replayPcs.ReplayAsync(forward.ManifestId);

        Assert.True(replay.Success, replay.ErrorMessage);
        using var timeline = JsonDocument.Parse(Assert.Single(replayEngine.TimelineCalls).Body!);
        AssertMarchTimelineRequest(timeline.RootElement);
        AssertMarchAbsenceRequests(replayEngine);
    }

    /// <summary>
    /// <b>N (Unit; R-D60, TASK-15043's declared deviation 9).</b> A proof frozen before wave 1 (no membership on any piece,
    /// no day-after value, no customs on any run) replays with <c>customaryDays</c> sent as an EMPTY list (<c>[]</c>), never
    /// null, on the timeline request; every piece's <c>onFlexScheme</c> and the <c>onFlexSchemeDayAfter</c> are null (read by
    /// the engine as on, and as no exit at the month's end); and the absence request's <c>customaryDays</c> is null (the
    /// frozen list is null). June 2026, one piece.
    /// <para><b>Red conditions (N).</b> On master the members are absent (a <see cref="KeyNotFoundException"/>). Mutation
    /// 15043-T/L-9 (the timeline payload's flat list built as null when every frozen list is null) sends <c>null</c>,
    /// failing the <c>JsonValueKind.Array</c> assertion.</para>
    /// </summary>
    [Fact]
    public async Task Replay_OfAProofWithoutCustoms_SendsAnEmptyCustomsList_AndNoMembership()
    {
        var hours = WeekdayHours(Emp, D(2026, 6, 1), D(2026, 6, 30));
        var store = new InMemorySegmentManifestStore();
#pragma warning disable CS0618 // The planless shim IS the surviving production path (/calculate-and-export).
        var forward = await BuildPcs(new RecordingRuleEngine(), store, hoursReader: hours)
            .CalculateWithOutcomeAsync(Profile(Emp), D(2026, 6, 1), D(2026, 6, 30));
#pragma warning restore CS0618
        Assert.True(forward.Result.Success, forward.Result.ErrorMessage);

        var manifest = store.Manifests[forward.ManifestId];
        var frozen = manifest.PlanInputs!;
        var w0 = frozen with
        {
            MembershipTimeline = null,
            Pieces = frozen.Pieces.Select(p => p with { OnFlexScheme = null, OnFlexSchemeDayAfter = null }).ToList(),
            ConfigRuns = frozen.ConfigRuns!.Select(r => r with { CustomaryDays = null }).ToList(),
        };

        var engine = new RecordingRuleEngine();
        var replay = await ReplayOverAsync(engine, manifest with { PlanInputs = w0 }, hours);

        Assert.True(replay.Success, replay.ErrorMessage);
        using var timeline = JsonDocument.Parse(Assert.Single(engine.TimelineCalls).Body!);
        var customs = timeline.RootElement.GetProperty("customaryDays");
        Assert.Equal(JsonValueKind.Array, customs.ValueKind);
        Assert.Equal(0, customs.GetArrayLength());
        Assert.Equal(JsonValueKind.Null, timeline.RootElement.GetProperty("onFlexSchemeDayAfter").ValueKind);
        Assert.All(timeline.RootElement.GetProperty("pieces").EnumerateArray(),
            p => Assert.Equal(JsonValueKind.Null, p.GetProperty("onFlexScheme").ValueKind));
        var absence = Assert.Single(engine.Calls, c => c.Path.EndsWith("/api/rules/evaluate-absence", StringComparison.Ordinal));
        using var absenceBody = JsonDocument.Parse(absence.Body!);
        Assert.Equal(JsonValueKind.Null, absenceBody.RootElement.GetProperty("customaryDays").ValueKind);
    }

    // ═════════════════════════════════════════════════════════════════════
    // The customs vocabulary, checked before any call (R-5a-127)
    // ═════════════════════════════════════════════════════════════════════

    public static TheoryData<string, FrozenCustomaryDay?[], string> DamagedCustoms() => new()
    {
        {
            "unknown kind",
            new FrozenCustomaryDay?[] { new(D(2026, 6, 10), "HOLIDAY", "WHOLE_DAY", null, null, null) },
            "frozen customary day 0 of piece 0 has an unknown kind"
        },
        {
            "unknown part",
            new FrozenCustomaryDay?[] { new(D(2026, 6, 10), "PAID_DAY_OFF", "HALF_DAY", null, null, "GIVEN_TO_ALL") },
            "frozen customary day 0 of piece 0 has an unknown part"
        },
        {
            "paid day off without a paid mode",
            new FrozenCustomaryDay?[] { new(D(2026, 6, 10), "PAID_DAY_OFF", "WHOLE_DAY", null, null, null) },
            "frozen customary day 0 of piece 0 does not carry a paid mode exactly when it is a paid day off"
        },
        {
            "closure day with a paid mode",
            new FrozenCustomaryDay?[] { new(D(2026, 6, 10), "CLOSURE_DAY", "WHOLE_DAY", null, null, "GIVEN_TO_ALL") },
            "frozen customary day 0 of piece 0 does not carry a paid mode exactly when it is a paid day off"
        },
        {
            "unknown paid mode",
            new FrozenCustomaryDay?[] { new(D(2026, 6, 10), "PAID_DAY_OFF", "WHOLE_DAY", null, null, "ALWAYS") },
            "frozen customary day 0 of piece 0 has an unknown paid mode"
        },
        {
            "FROM_TIME without a time",
            new FrozenCustomaryDay?[] { new(D(2026, 6, 10), "PAID_DAY_OFF", "FROM_TIME", null, null, "GIVEN_TO_ALL") },
            "frozen customary day 0 of piece 0 does not carry a clock time exactly when its part is FROM_TIME"
        },
        {
            "HOURS without hours",
            new FrozenCustomaryDay?[] { new(D(2026, 6, 10), "PAID_DAY_OFF", "HOURS", null, null, "ON_REQUEST") },
            "frozen customary day 0 of piece 0 does not carry hours exactly when its part is HOURS"
        },
        {
            "two entries on one date",
            new FrozenCustomaryDay?[]
            {
                new(D(2026, 6, 10), "CLOSURE_DAY", "WHOLE_DAY", null, null, null),
                new(D(2026, 6, 10), "PAID_DAY_OFF", "WHOLE_DAY", null, null, "GIVEN_TO_ALL"),
            },
            "frozen customary day 1 of piece 0 falls on a date another frozen customary day already holds"
        },
        {
            "a missing entry",
            new FrozenCustomaryDay?[] { null },
            "frozen customary day 0 of piece 0 is missing"
        },
    };

    /// <summary>
    /// <b>F (Unit).</b> R-5a-127 (TASK-15043's report, "The vocabulary check"): a frozen customs list with a damaged entry
    /// is refused BEFORE any engine call, with <see cref="InvalidOperationException"/> whose message is exactly
    /// "PeriodCalculationService evaluation invariant violated: &lt;the defect sentence&gt;. ManifestId=&lt;id&gt;.", the
    /// sentence naming the entry's and the piece's index and never a date (asserted: no "2026" in it). June 2026 (one
    /// piece, one configuration run) is calculated, its proof's run is given the damaged list, and the proof is replayed:
    /// an unknown kind, an unknown part, a paid day off without a paid mode, a closure day with one, an unknown paid mode,
    /// <c>FROM_TIME</c> without a time, <c>HOURS</c> without hours, two entries on one date (the second is named), a
    /// missing entry. The engine receives no request.
    /// <para><b>Red conditions (F).</b> On master there is no check: the replay sends the list on (or, before TASK-15043,
    /// sends no list at all) and succeeds, so <c>Assert.ThrowsAsync</c> fails with "No exception was thrown". Locally,
    /// mutation 15043-T/L-8 (<c>CustomaryDaysDefect</c> answers null) fails every row the same way.</para>
    /// </summary>
    [Theory]
    [MemberData(nameof(DamagedCustoms))]
    public async Task DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall(
        string why, FrozenCustomaryDay?[] customs, string sentence)
    {
        _ = why;
        var (manifest, hours) = await JuneProofAsync();
        var damaged = WithJuneCustoms(manifest, customs);

        var engine = new RecordingRuleEngine();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => ReplayOverAsync(engine, damaged, hours));

        Assert.Equal(
            $"PeriodCalculationService evaluation invariant violated: {sentence}. ManifestId={manifest.ManifestId}.",
            ex.Message);
        // S150 TASK-15072-T (R-D101): the message ends with the manifest's random id, whose hex digits can spell "2026";
        // the exact-message assertion above covers the id, so the date check reads the message without it.
        Assert.DoesNotContain("2026", ex.Message.Replace(manifest.ManifestId.ToString(), ""));
        Assert.Empty(engine.Calls);
    }

    /// <summary>
    /// <b>F (Unit).</b> R-5a-127, the other half: a list of valid entries of every shape (a paid day off for the whole day
    /// given to all; one from 12:00 given to all; one of 3.50 hours on request; a closure day) passes the check, and the
    /// replay sends all four on the timeline request (R-D43).
    /// <para><b>Red conditions (F).</b> On master (<c>b9d94383</c>) the list passes (there is no check) but no
    /// <c>customaryDays</c> member is sent, so the <c>GetProperty</c> throws <see cref="KeyNotFoundException"/>. A check stricter
    /// than the table's CHECKs (refusing a clock time on <c>FROM_TIME</c>, or a closure day without a paid mode) refuses this
    /// list and fails <c>replay.Success</c>.</para>
    /// </summary>
    [Fact]
    public async Task ValidCustomsList_PassesTheCheck_AndIsSent()
    {
        var (manifest, hours) = await JuneProofAsync();
        var valid = WithJuneCustoms(manifest, new FrozenCustomaryDay?[]
        {
            new(D(2026, 6, 10), "PAID_DAY_OFF", "WHOLE_DAY", null, null, "GIVEN_TO_ALL"),
            new(D(2026, 6, 11), "PAID_DAY_OFF", "FROM_TIME", new TimeOnly(12, 0), null, "GIVEN_TO_ALL"),
            new(D(2026, 6, 12), "PAID_DAY_OFF", "HOURS", null, 3.5m, "ON_REQUEST"),
            new(D(2026, 6, 15), "CLOSURE_DAY", "WHOLE_DAY", null, null, null),
        });

        var engine = new RecordingRuleEngine();
        var replay = await ReplayOverAsync(engine, valid, hours);

        Assert.True(replay.Success, replay.ErrorMessage);
        using var timeline = JsonDocument.Parse(Assert.Single(engine.TimelineCalls).Body!);
        Assert.Equal(
            new[] { "2026-06-10", "2026-06-11", "2026-06-12", "2026-06-15" },
            timeline.RootElement.GetProperty("customaryDays").EnumerateArray().Select(c => c.GetProperty("date").GetString()).ToArray());
    }

    /// <summary>
    /// <b>F (Unit).</b> R-5a-127 on a FORWARD calculation: the check runs on what the freeze produced too. The customs
    /// reader answers, for STY01, a custom on Wednesday 10 June 2026 whose kind is not in the vocabulary
    /// (<c>HOLIDAY</c>: the table's CHECK would refuse it, the reader is the defect). June's calculation throws with the
    /// sentence "frozen customary day 0 of piece 0 has an unknown kind" and the engine receives no request.
    /// <para><b>Red conditions (F).</b> On master the custom is frozen and the calculation completes (the engine is sent
    /// nothing about customs), so <c>Assert.ThrowsAsync</c> fails. L-8 fails it the same way.</para>
    /// </summary>
    [Fact]
    public async Task ForwardCalculation_WithAnUnknownCustomKind_IsRefusedBeforeAnyEngineCall()
    {
        var customs = new CustomsByOrg();
        customs.ByOrg["STY01"] = new[] { Custom(D(2026, 6, 10), "HOLIDAY", "WHOLE_DAY", null) };
        var engine = new RecordingRuleEngine();
        var pcs = BuildPcs(engine, hoursReader: WeekdayHours(Emp, D(2026, 6, 1), D(2026, 6, 30)), customaryDayReader: customs);

#pragma warning disable CS0618 // The planless shim IS the surviving production path (/calculate-and-export).
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            pcs.CalculateWithOutcomeAsync(Profile(Emp), D(2026, 6, 1), D(2026, 6, 30)));
#pragma warning restore CS0618

        Assert.StartsWith(
            "PeriodCalculationService evaluation invariant violated: frozen customary day 0 of piece 0 has an unknown kind. ManifestId=",
            ex.Message);
        Assert.Empty(engine.Calls);
    }

    // ─── helpers ──────────────────────────────────────────────────────────

    /// <summary>March 2026's service: on until 15 March, off 16 to 31 March, on from 1 April; STY01's customs on 25 February and 17 March.</summary>
    private static (PeriodCalculationService Pcs, InMemoryRecordedHoursReader Hours) MarchService(
        RecordingRuleEngine engine, ISegmentManifestStore? store = null)
    {
        var customs = new CustomsByOrg();
        customs.ByOrg["STY01"] = new[]
        {
            Custom(D(2026, 2, 25), "PAID_DAY_OFF", "WHOLE_DAY", "GIVEN_TO_ALL"),
            Custom(D(2026, 3, 17), "CLOSURE_DAY", "WHOLE_DAY", null),
        };
        var hrFacts = new HrFactsRows(new[]
        {
            Row(D(2026, 3, 16), D(2026, 4, 1), false),
            Row(D(2026, 4, 1), null, true),
        });
        var hours = WeekdayHours(Emp, D(2026, 2, 23), D(2026, 3, 31));
        return (BuildPcs(engine, store, hoursReader: hours, employeeHrFactsReader: hrFacts, customaryDayReader: customs), hours);
    }

    private static void AssertMarchTimelineRequest(JsonElement root)
    {
        var pieces = root.GetProperty("pieces").EnumerateArray().ToList();
        Assert.Equal(
            new (string?, string?, bool)[] { ("2026-03-01", "2026-03-15", true), ("2026-03-16", "2026-03-31", false) },
            pieces.Select(p => (p.GetProperty("from").GetString(), p.GetProperty("to").GetString(), p.GetProperty("onFlexScheme").GetBoolean())).ToArray());
        Assert.True(root.GetProperty("onFlexSchemeDayAfter").GetBoolean());
        Assert.Equal(
            new (string?, string?, string?, string?)[] { ("2026-03-17", "CLOSURE_DAY", "WHOLE_DAY", null) },
            root.GetProperty("customaryDays").EnumerateArray().Select(CustomTuple).ToArray());
    }

    private static void AssertMarchAbsenceRequests(RecordingRuleEngine engine)
    {
        var absences = engine.Calls
            .Where(c => c.Path.EndsWith("/api/rules/evaluate-absence", StringComparison.Ordinal))
            .OrderBy(c => c.PeriodStart)
            .ToList();
        Assert.Equal(new[] { D(2026, 3, 1), D(2026, 3, 16) }, absences.Select(c => c.PeriodStart).ToArray());
        using var first = JsonDocument.Parse(absences[0].Body!);
        using var second = JsonDocument.Parse(absences[1].Body!);
        Assert.Equal(0, first.RootElement.GetProperty("customaryDays").GetArrayLength());
        Assert.Equal(
            new (string?, string?, string?, string?)[] { ("2026-03-17", "CLOSURE_DAY", "WHOLE_DAY", null) },
            second.RootElement.GetProperty("customaryDays").EnumerateArray().Select(CustomTuple).ToArray());
    }

    private static (string?, string?, string?, string?) CustomTuple(JsonElement c) =>
        (c.GetProperty("date").GetString(),
         c.GetProperty("kind").GetString(),
         c.GetProperty("part").GetString(),
         c.TryGetProperty("paidMode", out var pm) && pm.ValueKind == JsonValueKind.String ? pm.GetString() : null);

    /// <summary>June 2026 calculated forward (one piece, one run), its stored proof and the hours it used.</summary>
    private static async Task<(SegmentManifest Manifest, InMemoryRecordedHoursReader Hours)> JuneProofAsync()
    {
        var hours = WeekdayHours(Emp, D(2026, 6, 1), D(2026, 6, 30));
        var store = new InMemorySegmentManifestStore();
#pragma warning disable CS0618 // The planless shim IS the surviving production path (/calculate-and-export).
        var forward = await BuildPcs(new RecordingRuleEngine(), store, hoursReader: hours)
            .CalculateWithOutcomeAsync(Profile(Emp), D(2026, 6, 1), D(2026, 6, 30));
#pragma warning restore CS0618
        Assert.True(forward.Result.Success, forward.Result.ErrorMessage);
        var manifest = store.Manifests[forward.ManifestId];
        Assert.Single(manifest.PlanInputs!.Pieces); // non-vacuity: one piece, so the sentence's "piece 0" is June's
        Assert.Single(manifest.PlanInputs.ConfigRuns!);
        return (manifest, hours);
    }

    private static SegmentManifest WithJuneCustoms(SegmentManifest manifest, FrozenCustomaryDay?[] customs)
    {
        var frozen = manifest.PlanInputs!;
        return manifest with
        {
            PlanInputs = frozen with
            {
                ConfigRuns = frozen.ConfigRuns!.Select(r => r with { CustomaryDays = customs.Select(c => c!).ToList() }).ToList(),
            },
        };
    }

    /// <summary>Replays <paramref name="manifest"/> from a fixed store on a service whose live readers say nothing.</summary>
    private static Task<PeriodCalculationResult> ReplayOverAsync(
        RecordingRuleEngine engine, SegmentManifest manifest, IRecordedHoursReader hours) =>
        BuildPcs(engine, new FixedManifestStore(manifest), hoursReader: hours).ReplayAsync(manifest.ManifestId);

    /// <summary>Serves one hand-made manifest; a replay never writes, so a write is a failure.</summary>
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
}
