using System.Text.Json;
using System.Text.Json.Nodes;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;
using StatsTid.Tests.Unit.Payroll;

namespace StatsTid.Tests.Unit.Segmentation;

/// <summary>
/// S150 TASK-15010-T (AC-1.1; ADR-043 D2, D6, D9; ADR-016 D10) - the members wave 1 adds to a month's frozen
/// inputs survive a write and a read, and a manifest written before wave 1 still reads.
///
/// <para>
/// <b>Plain language.</b> Wave 1 gives a month's stored proof room for three new things: the institution's flex
/// settings (on the agreement configuration), the person's flex-scheme membership (on each piece of the month, and
/// as a short dated timeline), and the customary days (on each configuration run). Nothing reads them for pay yet,
/// but a replay must later see exactly what was frozen, and a proof stored before this change must still open, with
/// each new member reading as "not set". These facts write each new member and read it back through the three
/// places a manifest is written (the event serializer, payroll's own options, and the options the Rule Engine
/// request is written with), check that a member that is not set leaves no key at all (so every old month keeps its
/// exact stored text), and read two real pre-change manifests (stored text from before wave 1).
/// </para>
///
/// <para>
/// <b>The timeline case</b> is the plan's R4 case: a person hired on Friday 20 February 2026, whose flex ledger
/// starts in February, is off the flex scheme from Tuesday 10 February and on from Sunday 15 February. The frozen
/// window runs from the ledger start's first day to the month's last day plus one (Sunday 1 March 2026), and its
/// first row starts exactly on the window's first day (R-D15), so the rows are on from 1 February, off from 10
/// February and on from 15 February. A row has no end date: it runs to the day before the next row, the last to the
/// window's end, so the end (1 March) is not a stored member and cannot be asserted here.
/// </para>
///
/// <para>
/// <b>Kind N</b> (names members TASK-15010 creates). Red conditions, by named mutation at the wave gate
/// (15010-T/L-1 to L-5): a null member that is written (the omit attribute dropped) fails the "leaves no key" fact;
/// a new member made <c>[JsonRequired]</c> makes the pre-change literals throw; a member that is not serialized
/// fails the round-trip; the office-hours weekday converter dropped fails the engine-options write. Expected
/// values come from the spec's R4 case and the members' documented shapes, not from a run of the code.
/// </para>
/// </summary>
public sealed class PlanInputsStageOneMembersTests
{
    private static readonly DateOnly WindowStart = new(2026, 2, 1);

    // ─────────────────────────────────────────────────────────────────────────
    // Fixtures
    // ─────────────────────────────────────────────────────────────────────────

    private static readonly OfficeHoursWindow[] OfficeHours =
    [
        new(DayOfWeek.Monday, new TimeOnly(8, 30), new TimeOnly(16, 0)),
        new(DayOfWeek.Friday, new TimeOnly(9, 0), new TimeOnly(14, 15)),
    ];

    private static readonly FrozenMembershipRow[] R4Timeline =
    [
        new(new DateOnly(2026, 2, 1), true),   // the window's first day, never the HR row's own date (R-D15)
        new(new DateOnly(2026, 2, 10), false), // Tuesday
        new(new DateOnly(2026, 2, 15), true),  // Sunday
    ];

    private static readonly FrozenCustomaryDay[] Customs =
    [
        new(new DateOnly(2026, 2, 23), "PAID_DAY_OFF", "WHOLE_DAY", null, null, "GIVEN_TO_ALL"),
        new(new DateOnly(2026, 2, 24), "CLOSURE_DAY", "WHOLE_DAY", null, null, null),
        new(new DateOnly(2026, 2, 26), "PAID_DAY_OFF", "FROM_TIME", new TimeOnly(12, 0), null, "ON_REQUEST"),
        new(new DateOnly(2026, 2, 27), "PAID_DAY_OFF", "HOURS", null, 3.5m, "GIVEN_TO_ALL"),
    ];

    private static AgreementRuleConfig ConfigWith(bool setNine) => new()
    {
        AgreementCode = "HK",
        OkVersion = "OK26",
        WeeklyNormHours = 37m,
        HasOvertime = true,
        HasMerarbejde = false,
        EveningSupplementEnabled = true,
        NightSupplementEnabled = true,
        WeekendSupplementEnabled = true,
        HolidaySupplementEnabled = true,
        // Values the database CHECKs allow (init.sql, local_agreement_profiles: the period columns allow only MONTH,
        // the above-cap action FORFEIT or PAY_1_1, the leaving action only FORFEIT_POSITIVE_RECORD_NEGATIVE, the credit
        // basis PARAGRAPH_7_NR_2 or OFFICE_HOURS).
        FlexSettlementPeriod = setNine ? "MONTH" : null,
        FlexCapTestPeriod = setNine ? "MONTH" : null,
        FlexPlusCapHours = setNine ? 148.25m : null,
        FlexMinusCapHours = setNine ? 0m : null, // zero is a set value, not "not set"
        FlexDailyCreditCapHours = setNine ? 7.4m : null,
        FlexAboveCapAction = setNine ? "FORFEIT" : null,
        FlexLeavingAction = setNine ? "FORFEIT_POSITIVE_RECORD_NEGATIVE" : null,
        OfficeHours = setNine ? OfficeHours : null,
        PaidAbsenceCreditBasis = setNine ? "OFFICE_HOURS" : null,
    };

    /// <summary>The R4 case as a month's frozen inputs, with every wave-1 member set (or none).</summary>
    private static PlanInputs R4Inputs(bool setStageOne)
    {
        var from = new DateOnly(2026, 2, 20); // the Friday of the hire
        var to = new DateOnly(2026, 2, 28);
        return new PlanInputs(
            Pieces:
            [
                new FrozenPiece(from, to, 1.0m, "HK", "DEPARTMENT_HEAD")
                {
                    OrgId = "STY01",
                    OnFlexScheme = setStageOne ? true : null,
                    // Deliberately different from OnFlexScheme, so a swap of the two members is caught. This is a
                    // shape fixture: it does not claim the day after M differs from the R4 timeline's last row.
                    OnFlexSchemeDayAfter = setStageOne ? false : null,
                },
            ],
            SettlementCutoff: null,
            OpeningFlexBalance: 3.5m,
            EntryEventIds: [Guid.Parse("00000000-0000-0000-0000-000000000001")],
            AbsenceEventIds: [],
            AsOfOutboxId: 812,
            EntriesDigest: new string('a', 64),
            AbsencesDigest: new string('b', 64),
            EvaluationModel: "monthly-norm-v1") // S150 r3.1 S1-2: v4 -> v1
        {
            ConfigRuns =
            [
                new FrozenConfigRun(from, to, "HK", "OK26", "DEPARTMENT_HEAD", "STY01", ConfigWith(setStageOne))
                {
                    CustomaryDays = setStageOne ? Customs : null,
                },
            ],
            MembershipTimeline = setStageOne ? R4Timeline : null,
        };
    }

    private static SegmentManifestCreated Manifest(PlanInputs inputs) => new()
    {
        ManifestId = Guid.Parse("00000000-0000-0000-0000-0000000000aa"),
        EmployeeId = "EMP-S150",
        PeriodStart = new DateOnly(2026, 2, 1),
        PeriodEnd = new DateOnly(2026, 2, 28),
        CalculationKind = "forward-calc",
        CreatedAt = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero),
        Segments = Array.Empty<PlannedSegment>(),
        PlanInputs = inputs,
    };

    /// <summary>The event's <c>planInputs</c> object as <see cref="EventSerializer"/> wrote it.</summary>
    private static JsonObject EventPlanInputsNode(PlanInputs inputs) =>
        JsonNode.Parse(EventSerializer.Serialize(Manifest(inputs)))!["planInputs"]!.AsObject();

    /// <summary>The same inputs as payroll's own options write them (the projection column's writer).</summary>
    private static JsonObject PayrollPlanInputsNode(PlanInputs inputs) =>
        JsonNode.Parse(JsonSerializer.Serialize(inputs, PcsJsonOptions.Real))!.AsObject();

    private static PlanInputs ReadPayroll(JsonNode node) =>
        JsonSerializer.Deserialize<PlanInputs>(node.ToJsonString(), PcsJsonOptions.Real)!;

    // ─────────────────────────────────────────────────────────────────────────
    // 1. Every new member round-trips
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Every wave-1 member is written and read back equal, on the three read paths: the event written and read by
    /// <see cref="EventSerializer"/> (the record of truth), the event's own <c>planInputs</c> object read with payroll's
    /// options (the projection), and the inputs written and read with payroll's options.
    /// </summary>
    [Fact]
    public void EveryNewMember_RoundTrips_OnEveryPath()
    {
        var inputs = R4Inputs(setStageOne: true);

        var viaEvent = Assert.IsType<SegmentManifestCreated>(
            EventSerializer.Deserialize("SegmentManifestCreated", EventSerializer.Serialize(Manifest(inputs)))).PlanInputs!;
        AssertStageOneEqual(viaEvent, "event path");
        AssertStageOneEqual(ReadPayroll(EventPlanInputsNode(inputs)), "projection path");
        AssertStageOneEqual(ReadPayroll(PayrollPlanInputsNode(inputs)), "payroll write and read");
    }

    private static void AssertStageOneEqual(PlanInputs read, string where)
    {
        // The timeline: the plan's R4 rows, in order.
        Assert.True(read.MembershipTimeline is not null, $"{where}: the timeline read back null");
        Assert.Equal(R4Timeline, read.MembershipTimeline);
        Assert.Equal(WindowStart, read.MembershipTimeline![0].From);

        // The piece's two membership members.
        var piece = Assert.Single(read.Pieces);
        Assert.True(piece.OnFlexScheme.GetValueOrDefault());
        Assert.False(piece.OnFlexSchemeDayAfter.GetValueOrDefault(true)); // false, and not null

        // The run's customs, in order, with their paid mode.
        var run = Assert.Single(read.ConfigRuns!);
        Assert.True(run.CustomaryDays is not null, $"{where}: the customs read back null");
        Assert.Equal(Customs, run.CustomaryDays);

        // The nine configuration members (the eighteen columns; the office hours a window list).
        var config = run.Config;
        Assert.Equal("MONTH", config.FlexSettlementPeriod);
        Assert.Equal("MONTH", config.FlexCapTestPeriod);
        Assert.Equal(148.25m, config.FlexPlusCapHours);
        Assert.Equal(0m, config.FlexMinusCapHours);
        Assert.Equal(7.4m, config.FlexDailyCreditCapHours);
        Assert.Equal("FORFEIT", config.FlexAboveCapAction);
        Assert.Equal("FORFEIT_POSITIVE_RECORD_NEGATIVE", config.FlexLeavingAction);
        Assert.Equal(OfficeHours, config.OfficeHours);
        Assert.Equal("OFFICE_HOURS", config.PaidAbsenceCreditBasis);
    }

    /// <summary>
    /// The stored form of the new members, exactly: the weekday is its name, a time is <c>HH:mm:ss</c>, a date
    /// <c>yyyy-MM-dd</c>, and a customary day writes only the members it sets.
    /// </summary>
    [Fact]
    public void NewMembers_AreWrittenInTheirDocumentedForm()
    {
        foreach (var node in new[] { EventPlanInputsNode(R4Inputs(true)), PayrollPlanInputsNode(R4Inputs(true)) })
        {
            Assert.Equal(
                """[{"from":"2026-02-01","onFlexScheme":true},{"from":"2026-02-10","onFlexScheme":false},{"from":"2026-02-15","onFlexScheme":true}]""",
                node["membershipTimeline"]!.ToJsonString());

            var run = node["configRuns"]![0]!.AsObject();
            var customs = run["customaryDays"]!.AsArray();
            Assert.Equal(4, customs.Count);
            Assert.Equal(
                ["date", "kind", "part", "paidMode"],
                customs[0]!.AsObject().Select(p => p.Key).ToArray());
            Assert.Equal(
                ["date", "kind", "part"],
                customs[1]!.AsObject().Select(p => p.Key).ToArray());
            Assert.Equal("12:00:00", customs[2]!["partFromTime"]!.GetValue<string>());
            Assert.Equal(3.5m, customs[3]!["partHours"]!.GetValue<decimal>());

            var config = run["config"]!.AsObject();
            Assert.Equal(
                """[{"day":"Monday","start":"08:30:00","end":"16:00:00"},{"day":"Friday","start":"09:00:00","end":"14:15:00"}]""",
                config["officeHours"]!.ToJsonString());

            var piece = node["pieces"]![0]!.AsObject();
            Assert.True(piece["onFlexScheme"]!.GetValue<bool>());
            Assert.False(piece["onFlexSchemeDayAfter"]!.GetValue<bool>());
        }
    }

    /// <summary>
    /// A false is a value and is written; an empty list is a value, kept, and reads back empty, not null. ("Not set" and
    /// "set to nothing" must stay different: a month with no customary day is not a month frozen before customs.)
    /// For <c>CustomaryDays</c> an empty list is a valid value (a run with no customary day). For
    /// <c>MembershipTimeline</c> it is not (R-5a-64: a set timeline always has its first row, so a writer never produces
    /// <c>[]</c>); that part proves only that the serializer keeps <c>[]</c> and reads it back as empty, not that
    /// <c>[]</c> is a valid timeline.
    /// </summary>
    [Fact]
    public void ExplicitFalseAndEmptyLists_AreKept_AndDifferFromNull()
    {
        var inputs = R4Inputs(setStageOne: false) with
        {
            Pieces = [new FrozenPiece(new DateOnly(2026, 2, 20), new DateOnly(2026, 2, 28), 1.0m, "HK", null)
            {
                OnFlexScheme = false,
                OnFlexSchemeDayAfter = false,
            }],
            ConfigRuns = [new FrozenConfigRun(new DateOnly(2026, 2, 20), new DateOnly(2026, 2, 28), "HK", "OK26", null, null,
                ConfigWith(false)) { CustomaryDays = [] }],
            MembershipTimeline = [],
        };

        var nodes = new[] { EventPlanInputsNode(inputs), PayrollPlanInputsNode(inputs) };
        foreach (var node in nodes)
        {
            Assert.False(node["pieces"]![0]!["onFlexScheme"]!.GetValue<bool>());
            Assert.False(node["pieces"]![0]!["onFlexSchemeDayAfter"]!.GetValue<bool>());
            Assert.Equal("[]", node["membershipTimeline"]!.ToJsonString());
            Assert.Equal("[]", node["configRuns"]![0]!["customaryDays"]!.ToJsonString());

            var read = ReadPayroll(node);
            Assert.False(read.Pieces[0].OnFlexScheme.GetValueOrDefault(true)); // null would fail
            Assert.False(read.Pieces[0].OnFlexSchemeDayAfter.GetValueOrDefault(true));
            Assert.NotNull(read.MembershipTimeline);
            Assert.Empty(read.MembershipTimeline!);
            Assert.NotNull(read.ConfigRuns![0].CustomaryDays);
            Assert.Empty(read.ConfigRuns[0].CustomaryDays!);
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // 2. A member that is not set leaves no key
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// With no wave-1 member set, no wave-1 key is written, by each writer: the event serializer, payroll's options and
    /// the Rule Engine request options (the last for the configuration only). This is why every month stored before
    /// wave 1 keeps its exact text.
    /// </summary>
    [Fact]
    public void NullMembers_LeaveNoKey_OnEveryWriter()
    {
        var inputs = R4Inputs(setStageOne: false);

        foreach (var (writer, node) in new[]
                 {
                     ("event serializer", EventPlanInputsNode(inputs)),
                     ("payroll options", PayrollPlanInputsNode(inputs)),
                 })
        {
            Assert.False(node.ContainsKey("membershipTimeline"), $"{writer}: membershipTimeline written when null");
            var piece = node["pieces"]![0]!.AsObject();
            Assert.False(piece.ContainsKey("onFlexScheme"), $"{writer}: onFlexScheme written when null");
            Assert.False(piece.ContainsKey("onFlexSchemeDayAfter"), $"{writer}: onFlexSchemeDayAfter written when null");
            var run = node["configRuns"]![0]!.AsObject();
            Assert.False(run.ContainsKey("customaryDays"), $"{writer}: customaryDays written when null");
            AssertNoConfigKeys(run["config"]!.AsObject(), writer);
        }

        var engine = JsonNode.Parse(JsonSerializer.Serialize(
            inputs.ConfigRuns![0].Config, FrozenConfigRoundTripTests.EngineRequestOptions()))!.AsObject();
        AssertNoConfigKeys(engine, "rule engine request options");
    }

    private static void AssertNoConfigKeys(JsonObject config, string writer)
    {
        foreach (var key in new[]
                 {
                     "flexSettlementPeriod", "flexCapTestPeriod", "flexPlusCapHours", "flexMinusCapHours",
                     "flexDailyCreditCapHours", "flexAboveCapAction", "flexLeavingAction", "officeHours",
                     "paidAbsenceCreditBasis",
                 })
            Assert.False(config.ContainsKey(key), $"{writer}: {key} written when null");
    }

    /// <summary>
    /// The configuration set, written with the Rule Engine request options (which write enums as numbers), still carries
    /// each office-hours weekday as its name: the member's own converter, not the writer's setting, decides it.
    /// </summary>
    [Fact]
    public void OfficeHoursWeekday_IsItsName_OnTheEngineRequestOptions()
    {
        var engine = JsonNode.Parse(JsonSerializer.Serialize(
            ConfigWith(setNine: true), FrozenConfigRoundTripTests.EngineRequestOptions()))!.AsObject();

        Assert.Equal(
            """[{"day":"Monday","start":"08:30:00","end":"16:00:00"},{"day":"Friday","start":"09:00:00","end":"14:15:00"}]""",
            engine["officeHours"]!.ToJsonString());
        Assert.Equal(148.25m, engine["flexPlusCapHours"]!.GetValue<decimal>());
    }

    // ─────────────────────────────────────────────────────────────────────────
    // 3. A manifest written before wave 1 reads each new member as "not set"
    // ─────────────────────────────────────────────────────────────────────────

    // REAL stored bytes from before wave 1 (R-5a-63). The two fixture files hold, unchanged, text the serializers
    // wrote at 0d4d7bc5 (the commit before TASK-15010) and the persisted-bytes goldens then pinned:
    //   PreWaveOne-SegmentManifestCreated-event.json = the text after the tab on the `SegmentManifestCreated` line of
    //     G1-events.golden (the whole event, EventSerializer's form);
    //   PreWaveOne-PlanInputs-payroll.json = the text after the tab on the `1.serialize` line of G4-planinputs.golden
    //     (a bare PlanInputs, payroll's JsonOptions form).
    // Extracted with `git show 0d4d7bc5:<golden> | grep -aP '^<name>\t' | cut -f2-` (CR removed). They live outside
    // Serialization/Goldens and are not named *.golden, so G1 and G4's capture facts never read or regenerate them.
    private static string PreWaveOneBytes(string file) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Segmentation", "PreWaveOne", file)).Trim();

    /// <summary>
    /// The pre-wave-1 <c>SegmentManifestCreated</c> deserializes through <see cref="EventSerializer"/> and every new member
    /// reads null ("not set"); it does not throw (a wave-0 manifest replays at wave 1).
    /// </summary>
    [Fact]
    public void ManifestWrittenBeforeWaveOne_Event_ReadsEveryNewMemberAsNotSet()
    {
        var text = PreWaveOneBytes("PreWaveOne-SegmentManifestCreated-event.json");
        AssertIsPreWaveOneText(text);
        var evt = Assert.IsType<SegmentManifestCreated>(EventSerializer.Deserialize("SegmentManifestCreated", text));
        AssertPreWaveOne(evt.PlanInputs!, JsonNode.Parse(text)!["planInputs"]!.AsObject());
    }

    /// <summary>The pre-wave-1 bare <c>PlanInputs</c> in payroll's form (the projection column) reads the same way.</summary>
    [Fact]
    public void ManifestWrittenBeforeWaveOne_Projection_ReadsEveryNewMemberAsNotSet()
    {
        var text = PreWaveOneBytes("PreWaveOne-PlanInputs-payroll.json");
        AssertIsPreWaveOneText(text);
        AssertPreWaveOne(JsonSerializer.Deserialize<PlanInputs>(text, PcsJsonOptions.Real)!, JsonNode.Parse(text)!.AsObject());
    }

    /// <summary>
    /// <b>R (Unit; S150 TASK-15072-T fix c1 to c3, R-5a-183 to R-5a-185 item 5).</b> Replay equivalence for a stored month whose frozen
    /// configuration still carries members the model has since dropped (the two PreWaveOne fixtures, which are never edited). A replay
    /// reads the stored plan inputs (<c>PcsJsonOptions.Real</c>, the projection form; the event form for the manifest event) and sends each
    /// frozen configuration to the engine with the engine request options. This fact runs that pure path on the stored text and on the
    /// same inputs after one round trip in today's shape. The configuration the engine would receive is the same, text for text; and
    /// every key the written configuration still holds carries the value the stored text holds, key by key (numbers by decimal value). The
    /// two engine configurations alone cannot show a fault in the read, since both sides come from it; the comparison with the stored
    /// text does. And the round trip really dropped keys: the stored configuration holds exactly four keys the written one does not
    /// (this task's three and the flex cap an earlier task retired), none a member of the current model (so no retired name is spelt here).
    /// <para>Each fixture is run twice. <b>As stored</b>, and as an <b>in-memory variant</b> (the fixture is not touched) in which each
    /// configuration's dropped keys are moved to the end of the object and given values no other key holds. As stored, two dropped keys
    /// hold the same text as an earlier live member, so an alias onto that member would write the same value and go unseen; and a
    /// dropped key read before a live member's own key is overwritten by it. In the variant every dropped key is read last, with a value
    /// of its own, so an alias onto any live member shows.</para>
    /// <para><b>Red conditions</b> (task-local mutations, <c>15072-T/fix-c1/L-11</c>, <c>fix-c2/L-13</c>, <c>fix-c3/L-14</c>): a deserialiser
    /// that maps an unknown stored member into a live one (a write-only alias). The assertion that goes red is the comparison of every
    /// surviving key with the stored text (the two engine configurations stay equal, because the round trip writes the altered value
    /// back). L-11 aims the alias at the weekly norm (red as stored and in the variant); L-13 at the minimum rest hours (red in the
    /// variant only: as stored, that member's own key is read after the alias and overwrites it); L-14 at the holiday rate from the
    /// dropped key that holds the same text as it (red in the variant only).</para>
    /// </summary>
    [Theory]
    [InlineData("PreWaveOne-PlanInputs-payroll.json", false, false)]
    [InlineData("PreWaveOne-SegmentManifestCreated-event.json", true, false)]
    [InlineData("PreWaveOne-PlanInputs-payroll.json", false, true)]
    [InlineData("PreWaveOne-SegmentManifestCreated-event.json", true, true)]
    public void StoredConfigWithDroppedMembers_ReplaysAsTheRoundTrippedOne(string fixture, bool isEvent, bool droppedKeysLastWithOwnValues)
    {
        var text = PreWaveOneBytes(fixture);
        if (droppedKeysLastWithOwnValues)
        {
            // The dropped keys are the stored keys the written form lacks (found as the key-set block below does, no name spelt).
            var (_, asStored) = ReadPlanInputs(text, isEvent);
            var written = JsonNode.Parse(JsonSerializer.Serialize(ReadPlanInputs(text, isEvent).Read, PcsJsonOptions.Real))!.AsObject();
            var root = JsonNode.Parse(text)!.AsObject();
            var planNode = isEvent ? root["planInputs"]!.AsObject() : root;
            var next = 9001.5m;
            for (var i = 0; i < asStored["configRuns"]!.AsArray().Count; i++)
            {
                var config = planNode["configRuns"]![i]!["config"]!.AsObject();
                var writtenKeys = written["configRuns"]![i]!["config"]!.AsObject().Select(kv => kv.Key).ToHashSet(StringComparer.Ordinal);
                foreach (var key in config.Select(kv => kv.Key).Where(k => !writtenKeys.Contains(k)).ToList())
                {
                    config.Remove(key);
                    config[key] = JsonValue.Create(next);
                    next += 1m;
                }
            }
            text = root.ToJsonString();
        }

        var (stored, storedNode) = ReadPlanInputs(text, isEvent);
        var writtenText = JsonSerializer.Serialize(stored, PcsJsonOptions.Real);
        var roundTripped = JsonSerializer.Deserialize<PlanInputs>(writtenText, PcsJsonOptions.Real)!;
        var writtenNode = JsonNode.Parse(writtenText)!.AsObject();

        // The configuration the engine receives, run by run.
        Assert.Equal(stored.ConfigRuns!.Count, roundTripped.ConfigRuns!.Count);
        for (var i = 0; i < stored.ConfigRuns.Count; i++)
        {
            Assert.Equal(
                JsonSerializer.Serialize(stored.ConfigRuns[i].Config, FrozenConfigRoundTripTests.EngineRequestOptions()),
                JsonSerializer.Serialize(roundTripped.ConfigRuns[i].Config, FrozenConfigRoundTripTests.EngineRequestOptions()));

            // Every key the written configuration still holds carries the stored text's own value (the read invented none).
            var storedConfig = storedNode["configRuns"]![i]!["config"]!.AsObject();
            foreach (var (key, writtenValue) in writtenNode["configRuns"]![i]!["config"]!.AsObject())
                Assert.True(storedConfig.ContainsKey(key) && Comparable(storedConfig[key]) == Comparable(writtenValue),
                    $"configuration {i}, key '{key}': stored {storedConfig[key]?.ToJsonString()}, written {writtenValue?.ToJsonString()}");
        }

        // The round trip really dropped keys: the stored set is larger, by exactly four, none a member of the current model.
        var modelMembers = typeof(AgreementRuleConfig).GetProperties().Select(p => p.Name.ToLowerInvariant()).ToHashSet();
        for (var i = 0; i < stored.ConfigRuns.Count; i++)
        {
            var storedKeys = storedNode["configRuns"]![i]!["config"]!.AsObject().Select(kv => kv.Key).ToHashSet(StringComparer.Ordinal);
            var writtenKeys = writtenNode["configRuns"]![i]!["config"]!.AsObject().Select(kv => kv.Key).ToHashSet(StringComparer.Ordinal);
            Assert.True(storedKeys.Count > writtenKeys.Count, "the stored configuration must hold more keys than the written one");
            Assert.True(writtenKeys.IsSubsetOf(storedKeys));
            var dropped = storedKeys.Except(writtenKeys).ToList();
            Assert.Equal(4, dropped.Count);
            Assert.All(dropped, key => Assert.DoesNotContain(key.ToLowerInvariant(), modelMembers));
        }
    }

    /// <summary>The stored text read the way a replay reads it, and its plan-inputs object as text-parsed.</summary>
    private static (PlanInputs Read, JsonObject Node) ReadPlanInputs(string text, bool isEvent)
    {
        var node = isEvent ? JsonNode.Parse(text)!["planInputs"]!.AsObject() : JsonNode.Parse(text)!.AsObject();
        var read = isEvent
            ? Assert.IsType<SegmentManifestCreated>(EventSerializer.Deserialize("SegmentManifestCreated", text)).PlanInputs!
            : JsonSerializer.Deserialize<PlanInputs>(text, PcsJsonOptions.Real)!;
        return (read, node);
    }

    /// <summary>A JSON value in a form that compares by value: numbers as decimals without their scale, strings unescaped.</summary>
    private static string Comparable(JsonNode? node)
    {
        if (node is null) return "null";
        if (node is JsonValue value)
        {
            var element = value.GetValue<JsonElement>();
            return element.ValueKind switch
            {
                JsonValueKind.Number => "n:" + (element.GetDecimal() / 1.0000000000000000000000000000m).ToString(System.Globalization.CultureInfo.InvariantCulture),
                JsonValueKind.String => "s:" + element.GetString(),
                _ => element.GetRawText(),
            };
        }
        return node.ToJsonString();
    }

    /// <summary>The fixture really is pre-wave-1 (it holds no wave-1 key) and really carries pieces and config runs.</summary>
    private static void AssertIsPreWaveOneText(string text)
    {
        foreach (var key in new[]
                 {
                     "membershipTimeline", "customaryDays", "onFlexScheme", "flexSettlementPeriod", "flexCapTestPeriod",
                     "flexPlusCapHours", "flexMinusCapHours", "flexDailyCreditCapHours", "flexAboveCapAction",
                     "flexLeavingAction", "officeHours", "paidAbsenceCreditBasis",
                 })
            Assert.DoesNotContain($"\"{key}\"", text);
        Assert.Contains("\"configRuns\"", text);
    }

    private static void AssertPreWaveOne(PlanInputs read, JsonObject stored)
    {
        // What the old record held is read as before (compared with the stored text itself).
        Assert.Equal(stored["openingFlexBalance"]!.GetValue<decimal>(), read.OpeningFlexBalance);
        Assert.Equal(stored["pieces"]!.AsArray().Count, read.Pieces.Count);
        Assert.Equal(DateOnly.Parse(stored["pieces"]![0]!["from"]!.GetValue<string>()), read.Pieces[0].From);
        Assert.Equal(stored["configRuns"]!.AsArray().Count, read.ConfigRuns!.Count);
        Assert.Equal(stored["configRuns"]![0]!["config"]!["weeklyNormHours"]!.GetValue<decimal>(),
            read.ConfigRuns[0].Config.WeeklyNormHours);

        // Every wave-1 member is "not set", on every piece and every run.
        Assert.Null(read.MembershipTimeline);
        Assert.All(read.Pieces, p =>
        {
            Assert.Null(p.OnFlexScheme);
            Assert.Null(p.OnFlexSchemeDayAfter);
        });
        Assert.All(read.ConfigRuns, run =>
        {
            Assert.Null(run.CustomaryDays);
            var config = run.Config;
            Assert.Null(config.FlexSettlementPeriod);
            Assert.Null(config.FlexCapTestPeriod);
            Assert.Null(config.FlexPlusCapHours);
            Assert.Null(config.FlexMinusCapHours);
            Assert.Null(config.FlexDailyCreditCapHours);
            Assert.Null(config.FlexAboveCapAction);
            Assert.Null(config.FlexLeavingAction);
            Assert.Null(config.OfficeHours);
            Assert.Null(config.PaidAbsenceCreditBasis);
        });
    }
}
