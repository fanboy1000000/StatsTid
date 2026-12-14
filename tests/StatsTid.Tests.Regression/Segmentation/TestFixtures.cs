using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;
using StatsTid.Tests.Regression.TestSupport;
using Testcontainers.PostgreSql;

namespace StatsTid.Tests.Regression.Segmentation;

/// <summary>
/// Shared test fixtures for the Sprint 20 segmentation regression suite. Centralises
/// the rule-engine HTTP stubbing pattern, profile/entry builders, wage-type-mapping
/// seed data, and the "build a real <see cref="PeriodCalculationService"/> wired to a
/// mocked <see cref="IHttpClientFactory"/>" helper.
///
/// <para>
/// The Rule Engine is stubbed (not containerised) because the manifest-emission and
/// replay-determinism contracts under test are properties of <see cref="PeriodCalculationService"/>
/// itself — the rule outputs only need to be plausible enough that <c>CalculateAsync</c>
/// proceeds through to the export-line + manifest stage. A second container would
/// double the cold-start cost without exercising any contract this suite cares about.
/// </para>
/// </summary>
internal static class TestFixtures
{
    // S132 TASK-132-2b (QUAL-002) → S137 Step-5a: THE REAL PeriodCalculationService.JsonOptions
    // object — the production segments_jsonb writer/reader — obtained by reflection, no longer a
    // hand-copied replica with a "KEEP IN SYNC" promise. The encoding tests use it to model the
    // production projection deserialization contract when comparing a live-written manifest row to
    // its rebuilt-from-events twin; binding to the real instance means any drift in PCS's options
    // (e.g. a DefaultIgnoreCondition someone adds) is EXERCISED here instead of hidden by a stale
    // copy. Reflection is required because the Web-SDK Payroll assembly cannot expose internals to
    // this project without a Program-type clash against Backend.Api. Renaming the (now internal) field
    // fails loudly at fixture load (the throw below) rather than silently diverging.
    public static readonly JsonSerializerOptions ManifestReadOptions =
        (JsonSerializerOptions?)typeof(PeriodCalculationService)
            .GetField("JsonOptions", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            ?.GetValue(null)
        ?? throw new InvalidOperationException(
            "PeriodCalculationService.JsonOptions (internal static) was not found by reflection — " +
            "the field was renamed or made non-static. Update TestFixtures.ManifestReadOptions; " +
            "do NOT reintroduce a hand-copied replica.");

    public static List<PlannedSegment> DeserializeSegments(string segmentsJson) =>
        JsonSerializer.Deserialize<List<PlannedSegment>>(segmentsJson, ManifestReadOptions)
            ?? new List<PlannedSegment>();

    /// <summary>
    /// Asserts two <c>segments_jsonb</c> payloads (e.g. a PCS live-write and its rebuilt-from-events
    /// twin) deserialize to the SAME <see cref="PlannedSegment"/> set — the contract QUAL-002
    /// enforces. This is deliberately NOT a text comparison: a null <see cref="PlannedSegment.Snapshot"/>
    /// serializes as <c>"snapshot":null</c> from PCS but is OMITTED by EventSerializer
    /// (<c>WhenWritingNull</c>), so the two rows are byte-different yet deserialized-equivalent (both
    /// read back to <c>Snapshot == null</c>). Compares each segment's date range, its
    /// <see cref="BoundaryCause"/> value (the enum whose encoding QUAL-002 unifies), and its snapshot
    /// (null-ness, then a canonical re-serialization for non-null snapshots — record equality can't be
    /// used because <c>SegmentSnapshot.Values</c> is a dictionary compared by reference).
    /// </summary>
    public static void AssertSegmentsDeserializeEquivalent(string liveJson, string rebuiltJson)
    {
        var live = DeserializeSegments(liveJson);
        var rebuilt = DeserializeSegments(rebuiltJson);

        Assert.Equal(live.Count, rebuilt.Count);
        for (int i = 0; i < live.Count; i++)
        {
            Assert.Equal(live[i].StartDate, rebuilt[i].StartDate);
            Assert.Equal(live[i].EndDate, rebuilt[i].EndDate);
            Assert.Equal(live[i].BoundaryCause, rebuilt[i].BoundaryCause);
            Assert.Equal(live[i].Snapshot is null, rebuilt[i].Snapshot is null);
            if (live[i].Snapshot is not null)
                Assert.Equal(
                    JsonSerializer.Serialize(live[i].Snapshot, ManifestReadOptions),
                    JsonSerializer.Serialize(rebuilt[i].Snapshot, ManifestReadOptions));
        }
    }

    public static EmploymentProfile Profile(string employeeId, string okVersion = "OK24") => new()
    {
        EmployeeId = employeeId,
        AgreementCode = "HK",
        OkVersion = okVersion,
        EmploymentCategory = "Standard",
        PartTimeFraction = 1.0m,
        // S148 TASK-14828-T (TASK-14827's rule): a calculating run is refused without an organisation on the dated record
        // (the caller's profile where no resolver is wired); these facts are not about which organisation it is.
        OrgId = "STY01",
    };

    /// <summary>
    /// Five 7.4-hour weekday entries plus one weekend entry across a straddling period
    /// — enough volume that NormCheckRule produces a NORMAL_HOURS line item per day,
    /// which exercises wage-type mapping AND per-line manifest-id stamping.
    /// </summary>
    public static List<TimeEntry> WeekdayEntriesForPeriod(
        string employeeId, DateOnly periodStart, DateOnly periodEnd)
    {
        var entries = new List<TimeEntry>();
        for (var d = periodStart; d <= periodEnd; d = d.AddDays(1))
        {
            // Skip weekends to keep the entry stream lean — we don't need full coverage.
            if (d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday)
                continue;
            entries.Add(new TimeEntry
            {
                EmployeeId = employeeId,
                Date = d,
                Hours = 7.4m,
                AgreementCode = "HK",
                OkVersion = d < new DateOnly(2026, 4, 1) ? "OK24" : "OK26",
            });
        }
        return entries;
    }

    /// <summary>
    /// Boundary sources containing the OK24 -> OK26 transition on 2026-04-01 and nothing else.
    /// </summary>
    public static BoundarySources OkStraddleSources() => new(
        OkTransitions: new List<(DateOnly, string, string)>
        {
            (new DateOnly(2026, 4, 1), "OK24", "OK26")
        },
        AgreementConfigPromotions: Array.Empty<(DateOnly, string)>(),
        PositionOverrideEffectiveDates: Array.Empty<(DateOnly, string)>(),
        EuWtdRulesetTransitions: Array.Empty<(DateOnly, int, int)>(),
        NonDatedSourceValues: new Dictionary<string, object?>());

    /// <summary>
    /// The five canonical cell-test rule shapes, registered with the merge strategies
    /// that <see cref="PeriodCalculationService"/> uses to dispatch per-rule merges.
    /// A hand-built FIXTURE set, not production's classification (S145 B2, R-63): it carries payroll's own
    /// rule ids and covers the 5 populated cells, but production's <c>OVERTIME_CALC</c> has been
    /// <c>TimelineAware</c> since S145 B1 (as are <c>NORM_CHECK_37H</c> and <c>FLEX_BALANCE</c>), while this set
    /// keeps <c>OVERTIME_CALC</c> as <c>AlignedWindow</c> (so the planner's split refusal stays reachable and
    /// payroll's evaluated-set filter keeps it) and <c>FLEX_BALANCE</c> as Mergeable/Custom.
    /// </summary>
    public static readonly RuleClassification[] RuleSet =
    {
        new("SUPPLEMENT_CALC",  Span.Entry,       SplitBehavior.SegmentSafe,    Family.Calculation, MergeStrategy.Concatenate,             SnapshotContract: null),
        new("ON_CALL_DUTY",     Span.Entry,       SplitBehavior.SegmentSafe,    Family.Calculation, MergeStrategy.Concatenate,             SnapshotContract: null),
        new("OVERTIME_CALC",    Span.Window,      SplitBehavior.AlignedWindow,  Family.Calculation, MergeStrategy.RejectIfMultipleSegments, SnapshotContract: null),
        new("NORM_CHECK_37H",   Span.Period,      SplitBehavior.SegmentSafe,    Family.Calculation, MergeStrategy.Concatenate,             SnapshotContract: null),
        new("FLEX_BALANCE",     Span.CrossPeriod, SplitBehavior.Mergeable,      Family.Calculation, MergeStrategy.Custom,                  SnapshotContract: null),
    };

    /// <summary>
    /// Straddle-safe variant of <see cref="RuleSet"/> for the PCS-round-trip tests that
    /// plan across an interior OK boundary. Identical to <see cref="RuleSet"/> except
    /// OVERTIME_CALC is SegmentSafe/Concatenate rather than AlignedWindow/RejectIfMultipleSegments.
    ///
    /// S20 (97881dd) + ADR-016 D4 — AlignedWindow + interior OK-boundary rejects by design;
    /// these round-trip tests need a plannable straddle. The shared <see cref="RuleSet"/>'s
    /// AlignedWindow OVERTIME_CALC causes PeriodPlanner.Plan to throw PlannerInvariantViolation
    /// for any period containing an interior boundary (PlannerOptions.AllowUpstreamAlignment
    /// false). The file-local SegmentSafeCalc pattern used by the planner-only _Valid_ tests in
    /// BoundaryScenarioTests is mirrored here for the manifest/replay/export round-trips that
    /// must actually segment the OkStraddleSources() boundary. The _Invalid_AlignedWindowRejects
    /// twins keep asserting the throw on the AlignedWindow rule, so the rejection contract stays
    /// pinned. NOTE: PeriodCalculationService still merges via its own IRuleClassificationProvider
    /// (the full AlignedWindow RuleSet wired by BuildPcs), so per-rule merge behaviour is unchanged
    /// — this set only governs the planner's rule-side invariants at Plan() time.
    /// </summary>
    public static readonly RuleClassification[] StraddleSafeRuleSet =
    {
        new("SUPPLEMENT_CALC",  Span.Entry,       SplitBehavior.SegmentSafe,    Family.Calculation, MergeStrategy.Concatenate, SnapshotContract: null),
        new("ON_CALL_DUTY",     Span.Entry,       SplitBehavior.SegmentSafe,    Family.Calculation, MergeStrategy.Concatenate, SnapshotContract: null),
        new("OVERTIME_CALC",    Span.Entry,       SplitBehavior.SegmentSafe,    Family.Calculation, MergeStrategy.Concatenate, SnapshotContract: null),
        new("NORM_CHECK_37H",   Span.Period,      SplitBehavior.SegmentSafe,    Family.Calculation, MergeStrategy.Concatenate, SnapshotContract: null),
        new("FLEX_BALANCE",     Span.CrossPeriod, SplitBehavior.Mergeable,      Family.Calculation, MergeStrategy.Custom,      SnapshotContract: null),
    };

    /// <summary>
    /// Builds the planner enrollment the PCS export path requires — the WtmNaturalKey
    /// snapshot hydrator (ADR-020 D1 / S29 TASK-2907). MIRRORS
    /// <c>PeriodCalculationService.BuildPlanWithHistoriesAsync</c>, which registers this seam
    /// on the plans the service builds itself, so every segment's
    /// snapshot carries the (OkVersion, AgreementCode, Position) triple that
    /// <c>MapSegmentToExportLinesAsync</c> reads back to drive the dated wage-type-mapping
    /// lookup. The straddle round-trip tests call <see cref="PeriodPlanner.Plan"/> DIRECTLY
    /// (to assert the segment count) and then <c>CalculateAsync(plan, …)</c>, so they must
    /// register the SAME enrollment + pass the profile here — otherwise the segment snapshot
    /// lacks WtmNaturalKey and the PCS throws InvalidOperationException at export time. This
    /// requirement was previously MASKED by the AlignedWindow PlannerInvariantViolation that
    /// the StraddleSafeRuleSet removes (F4-1) — confirming the tests were never green on this
    /// path (ADR-024 D3 F4-1 verdict (a)).
    /// </summary>
    public static IPlannerEnrollment StraddleEnrollment()
    {
        var enrollment = new PlannerEnrollment();
        enrollment.RegisterSnapshotContract("WtmNaturalKey", p => new WtmNaturalKey(
            OkVersion: p.OkVersion,
            AgreementCode: p.AgreementCode,
            Position: p.Position ?? ""));
        return enrollment;
    }

    // effective_from is passed EXPLICITLY (S144 post-close): the real init.sql column is
    // NOT NULL with no default. The value equals the DockerHarness DDL default below, so
    // harness-built databases see exactly the rows they always did; a class that builds its
    // schema from init.sql alone (PayrollHostRecalcBlockedTests) no longer fails in setup.
    public static async Task SeedWageTypeMappingsAsync(DbConnectionFactory factory)
    {
        var rows = new (string TimeType, string WageType, string Ok)[]
        {
            ("NORMAL_HOURS", "SLS_0110", "OK24"),
            ("NORMAL_HOURS", "SLS_0110", "OK26"),
            ("OVERTIME_50",  "SLS_0210", "OK24"),
            ("OVERTIME_50",  "SLS_0210", "OK26"),
            ("OVERTIME_100", "SLS_0220", "OK24"),
            ("OVERTIME_100", "SLS_0220", "OK26"),
            ("VACATION",     "SLS_0310", "OK24"),
            ("VACATION",     "SLS_0310", "OK26"),
        };
        await using var conn = factory.Create();
        await conn.OpenAsync();
        foreach (var r in rows)
        {
            await using var cmd = new NpgsqlCommand(
                """
                INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, position, description, effective_from)
                VALUES (@t, @w, @ok, 'HK', '', NULL, DATE '2020-01-01')
                ON CONFLICT (time_type, ok_version, agreement_code, position) WHERE effective_to IS NULL DO NOTHING
                """, conn);
            cmd.Parameters.AddWithValue("t", r.TimeType);
            cmd.Parameters.AddWithValue("w", r.WageType);
            cmd.Parameters.AddWithValue("ok", r.Ok);
            await cmd.ExecuteNonQueryAsync();
        }
    }

    /// <summary>
    /// Builds a <see cref="PeriodCalculationService"/> wired to a stub HTTP handler that
    /// returns a deterministic NORMAL_HOURS line item per matched entry — enough to
    /// produce export lines and exercise per-line manifest stamping. The default handler
    /// shape returns a fresh <see cref="CalculationResult"/> for every rule call.
    ///
    /// <para>
    /// S29 / TASK-2909 D-test #6 (replay-determinism marquee): <see cref="PayrollMappingService"/>
    /// now receives a <see cref="WageTypeMappingRepository"/> so the dated-read path
    /// (<c>asOfDate = segmentStart</c> per <c>PCS.MapSegmentToExportLinesAsync</c>) functions
    /// in tests. Without the repo, any test going through the planner-driven export with a
    /// segment snapshot containing <c>WtmNaturalKey</c> would throw
    /// <see cref="InvalidOperationException"/> from <see cref="PayrollMappingService.GetMappingAsync"/>.
    /// </para>
    /// </summary>
    public static PeriodCalculationService BuildPcs(
        DbConnectionFactory factory,
        PostgresEventStore eventStore,
        Func<HttpRequestMessage, HttpResponseMessage>? handler = null,
        IRecordedHoursReader? hoursReader = null,
        IFlexLedgerReader? flexLedgerReader = null)
    {
        var stubHandler = new StubHandler(handler ?? DefaultRuleEngineHandler);
        var httpFactory = new SingleClientFactory(stubHandler);

        var wtmRepo = new WageTypeMappingRepository(factory);
        var mappingService = new PayrollMappingService(factory, NullLogger<PayrollMappingService>.Instance, wtmRepo);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ServiceUrls:RuleEngine"] = "http://rule-engine.test",
            })
            .Build();

        return new PeriodCalculationService(
            httpFactory,
            mappingService,
            new PostgresSegmentManifestStore(factory, eventStore, eventStore),
            configuration,
            NullLogger<PeriodCalculationService>.Instance,
            classificationProvider: new InMemoryRuleClassificationProvider(RuleSet),
            // S145 / TASK-14508-T (R14, R25): PCS refuses to calculate or replay without an hours
            // reader, so BuildPcs always supplies one. Default = an EMPTY in-memory reader (enough for
            // the tests that only plan, or replay without needing hours); a test that calculates
            // passes a reader holding the hours it used to hand to the call as arguments.
            hoursReader: hoursReader ?? new InMemoryRecordedHoursReader(),
            // S145 R26: this suite is not about the prior-month check; M−1 is treated as APPROVED
            priorPeriodApprovalReader: new AlwaysApprovedPriorPeriods(),
            // S148 TASK-14822-T: not about transfers; a fake answering "no transfer dates" (the service refuses a plan without an organisation reader).
            organisationHistoryReader: new TestFixtures.NoTransferDates(),
            // S150 TASK-15013-T (R-D16): not about membership or customs; fakes answering "no HR-facts rows" (on the scheme) and "no customs" (the service refuses a plan without these readers).
            employeeHrFactsReader: new TestFixtures.NoHrFactsRows(),
            // S150 TASK-15061-T (R-D82): not about the manager's flex-cap exception; a fake answering "no exception" (the service refuses a calculation without the reader). The harness database holds only the tables the harness DDL copies, not flex_cap_exceptions, so the production reader is not used here.
            flexCapExceptionReader: new TestFixtures.NoFlexCapException(),
            customaryDayReader: new TestFixtures.NoCustoms(),
            // S148 TASK-14828-T: not about configurations; a fake answering the compiled config (the service refuses a calculation without a lookup).
            configLookup: new StatsTid.Tests.Shared.EngineConfigRequests.CompiledLookup(),
            // S146 R-14: the opening is derived from the recorded ledger, never handed in. Default = an EMPTY
            // in-memory ledger (not about the chain: LEDGER_START 0, the opening the former caller-supplied 0m
            // said); a fact over the database that records months passes the Postgres reader.
            flexLedgerReader: flexLedgerReader ?? new InMemoryFlexLedgerReader());
    }

    /// <summary>
    /// Default Rule Engine stub: every endpoint returns a NORMAL_HOURS line item per
    /// matched entry. The timeline endpoint (S145 F1) answers the three results in one call. The absence endpoint returns
    /// an empty success. This is the minimum shape PCS needs to walk the full code path
    /// (per-segment evaluation -> per-rule merge -> export-line mapping -> manifest emit).
    /// </summary>
    public static HttpResponseMessage DefaultRuleEngineHandler(HttpRequestMessage request)
    {
        var path = request.RequestUri?.AbsolutePath ?? string.Empty;

        if (path.EndsWith("/api/rules/evaluate", StringComparison.Ordinal))
        {
            return EvaluateTimeRuleResponse(request);
        }
        if (path.EndsWith("/api/rules/evaluate-timeline", StringComparison.Ordinal))
        {
            return EvaluateTimelineResponse(request);
        }
        if (path.EndsWith("/api/rules/evaluate-absence", StringComparison.Ordinal))
        {
            return SimpleSuccessResponse("ABSENCE");
        }
        if (path.EndsWith("/api/rules/evaluate-flex", StringComparison.Ordinal))
        {
            return SimpleSuccessResponse("FLEX_BALANCE");
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("unknown rule endpoint"),
        };
    }

    private static HttpResponseMessage EvaluateTimeRuleResponse(HttpRequestMessage request)
    {
        // Read the request body to get the rule id and entries — produces a NORMAL_HOURS
        // line item per entry so export-line counts vary with the input.
        string body = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? "{}";
        using var doc = JsonDocument.Parse(body);
        var ruleId = doc.RootElement.TryGetProperty("ruleId", out var rid) ? rid.GetString() ?? "UNKNOWN" : "UNKNOWN";
        var entries = doc.RootElement.TryGetProperty("entries", out var ents)
            ? ents.EnumerateArray().ToList()
            : new List<JsonElement>();
        var employeeId = doc.RootElement.TryGetProperty("profile", out var prof) &&
                          prof.TryGetProperty("employeeId", out var eid)
            ? eid.GetString() ?? "EMP"
            : "EMP";

        // Only NORM_CHECK_37H emits a line item per entry — others succeed with no items
        // so they don't multiply the export-line count.
        var lineItems = ruleId == "NORM_CHECK_37H"
            ? entries.Select(e =>
                {
                    var date = e.TryGetProperty("date", out var d) ? d.GetString() : null;
                    var hours = e.TryGetProperty("hours", out var h) ? h.GetDecimal() : 0m;
                    return new
                    {
                        timeType = "NORMAL_HOURS",
                        hours,
                        rate = 1.0m,
                        date,
                    };
                }).ToList<object>()
            : new List<object>();

        var payload = new
        {
            ruleId,
            employeeId,
            success = true,
            lineItems,
        };
        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }

    /// <summary>
    /// S145 F1 (TASK-14511-T): the default answer to <c>POST /api/rules/evaluate-timeline</c> — the
    /// per-plan lane's one call. A COMPLETE answer, because PCS refuses an incomplete one as a failed
    /// call: exactly the three results (<c>OVERTIME_CALC</c>, <c>NORM_CHECK_37H</c>, <c>FLEX_BALANCE</c>),
    /// the full flex block with delta 0 and closing 0, with the flex outcome a tracked month carries
    /// (<see cref="StubFlexSettlement"/>), and
    /// <c>evaluationModel: "monthly-norm-v1"</c>. The norm result carries a <c>NORMAL_HOURS</c> line per
    /// entry dated INSIDE the month (<c>periodStart</c>..<c>periodEnd</c>) — the request also carries
    /// the opening week's context days from the previous month, which the previous month settles, so no
    /// line is emitted for them (mirrors what the old per-segment default produced).
    /// <paramref name="normRowFactory"/> lets a marquee stub replace the norm result's shape (it receives
    /// the request root and the in-month entries).
    /// </summary>
    public static HttpResponseMessage EvaluateTimelineResponse(
        HttpRequestMessage request,
        Func<JsonElement, IReadOnlyList<JsonElement>, object>? normRowFactory = null)
    {
        string body = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? "{}";
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var employeeId = root.TryGetProperty("employeeId", out var eid) ? eid.GetString() ?? "EMP" : "EMP";
        var periodStart = DateOnly.Parse(root.GetProperty("periodStart").GetString()!);
        var periodEnd = DateOnly.Parse(root.GetProperty("periodEnd").GetString()!);
        var inMonth = (root.TryGetProperty("entries", out var ents) ? ents.EnumerateArray().ToList() : new List<JsonElement>())
            .Where(e =>
            {
                var d = DateOnly.Parse(e.GetProperty("date").GetString()!);
                return d >= periodStart && d <= periodEnd;
            })
            .ToList();

        object norm = normRowFactory is not null
            ? normRowFactory(root, inMonth)
            : new
            {
                ruleId = "NORM_CHECK_37H",
                employeeId,
                success = true,
                lineItems = inMonth.Select(e => (object)new
                {
                    timeType = "NORMAL_HOURS",
                    hours = e.GetProperty("hours").GetDecimal(),
                    rate = 1.0m,
                    date = e.GetProperty("date").GetString(),
                }).ToList(),
            };

        // S150 TASK-15043-T (R-D60): the flex outcome the real engine sets on a tracked month (cap state, removed hours,
        // daily excess, the exits the request has), so a tracked export is judged by the CHECK, not refused for want of it.
        var outcome = StubFlexSettlement.Settle(root, opening: 0m, delta: 0m);

        var payload = new
        {
            results = new object[]
            {
                new { ruleId = "OVERTIME_CALC", employeeId, success = true, lineItems = Array.Empty<object>() },
                norm,
                new { ruleId = "FLEX_BALANCE", employeeId, success = true, lineItems = Array.Empty<object>() },
            },
            flex = new
            {
                ruleId = "FLEX_BALANCE",
                employeeId,
                success = true,
                lineItems = Array.Empty<object>(),
                previousBalance = 0m,
                newBalance = outcome.NewBalance,
                delta = 0m,
                workedHours = 0m,
                absenceNormCredits = 0m,
                effectiveNorm = 0m,
                excessForPayout = 0m,
                capState = outcome.CapState,
                capRemovedHours = outcome.CapRemovedHours,
                exits = outcome.Exits,
                exitForfeitedHours = outcome.ExitForfeitedHours,
                exitDeficitHours = outcome.ExitDeficitHours,
                lastExitKind = outcome.LastExitKind,
                lastExitDate = outcome.LastExitDate,
                minusCapBreachHours = outcome.MinusCapBreachHours,
                dailyCapExcessHours = outcome.DailyCapExcessHours,
            },
            evaluationModel = "monthly-norm-v1", // S150 r3.1 S1-2: v4 -> v1, the stub stands for the live engine, whose marker moved
        };
        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }

    private static HttpResponseMessage SimpleSuccessResponse(string ruleId)
    {
        var payload = new
        {
            ruleId,
            employeeId = "EMP",
            success = true,
            lineItems = Array.Empty<object>(),
        };
        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }

    /// <summary>
    /// S145 R26: the fake prior-month approval reader for every PCS-level fact that is not ABOUT the
    /// prior-month check — it answers APPROVED for any period. (A fact about the check, a host fact,
    /// <c>WeeklyPayrollTests</c> and the smoke test use the real adapter with M−1 seeded APPROVED.)
    /// </summary>
    public sealed class AlwaysApprovedPriorPeriods : IPriorPeriodApprovalReader
    {
        public Task<string?> GetApprovalStatusAsync(
            string employeeId, DateOnly periodStart, DateOnly periodEnd, CancellationToken ct)
            => Task.FromResult<string?>("APPROVED");
    }

    /// <summary>
    /// The fake organisation-history reader for every PCS-level fact that is not ABOUT transfers: it answers "no
    /// transfer dates" (ADR-040 D4). The service refuses a plan without a reader, so a fixture passes this one and
    /// says so in a comment. One fake for the whole Regression project.
    /// </summary>
    public sealed class NoTransferDates : IOrganisationHistoryReader
    {
        public Task<IReadOnlyList<DateOnly>> GetEffectiveFromDatesAsync(
            string employeeId, DateOnly afterExclusive, DateOnly toInclusive, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<DateOnly>>(Array.Empty<DateOnly>());
    }

    /// <summary>
    /// The fake HR-facts reader for every PCS-level fact that is not ABOUT flex membership: it answers "no HR-facts
    /// rows", which resolves to on the scheme on every day, so no month is cut and every piece freezes as on. The
    /// service refuses a plan without a reader (<see cref="IEmployeeHrFactsReader"/>, ADR-043 D2, R-D16), so a fixture
    /// passes this one and says so in a comment. A fact about membership passes a reader holding the rows it needs.
    /// </summary>
    public sealed class NoHrFactsRows : IEmployeeHrFactsReader
    {
        public Task<IReadOnlyList<HrFactsMembershipRow>> GetMembershipRowsAsync(
            string employeeId, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<HrFactsMembershipRow>>(Array.Empty<HrFactsMembershipRow>());
    }

    /// <summary>
    /// The fake customary-day reader for every PCS-level fact that is not ABOUT customary days: it answers "no
    /// customs", so every configuration run freezes an empty customs list. The service refuses a calculation without
    /// a reader (<see cref="ICustomaryDayReader"/>, ADR-043 D9, R-D16), so a fixture passes this one and says so in a
    /// comment.
    /// </summary>
    public sealed class NoCustoms : ICustomaryDayReader
    {
        public Task<IReadOnlyList<CustomaryDay>> GetByOrgAsync(string orgId, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<CustomaryDay>>(Array.Empty<CustomaryDay>());
    }

    /// <summary>
    /// The fake flex-cap-exception reader for every PCS-level fact that is not ABOUT the manager's exception: it answers "no
    /// exception" for every person and month, so every piece freezes without the member and the engine's body carries no
    /// <c>flexCapException</c> key. The service refuses a calculation without a reader (<see cref="IFlexCapExceptionReader"/>,
    /// ADR-043 D6, R-D82), so a fixture passes this one and says so in a comment.
    /// </summary>
    public sealed class NoFlexCapException : IFlexCapExceptionReader
    {
        public Task<bool> HasActiveAsync(string employeeId, int year, int month, CancellationToken ct = default)
            => Task.FromResult(false);
    }

    public sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(_responder(request));

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
            => _responder(request);
    }

    private sealed class SingleClientFactory : IHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;
        public SingleClientFactory(HttpMessageHandler handler) => _handler = handler;
        public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
    }

    private sealed class InMemoryRuleClassificationProvider : IRuleClassificationProvider
    {
        private readonly IReadOnlyList<RuleClassification> _set;
        public InMemoryRuleClassificationProvider(IReadOnlyList<RuleClassification> set) => _set = set;
        public IReadOnlyList<RuleClassification> GetClassifications() => _set;
    }

    /// <summary>
    /// Per-test Postgres testcontainer harness for the Sprint 20 segmentation regression
    /// suite. Holds the container, a <see cref="DbConnectionFactory"/>, and a
    /// <see cref="PostgresEventStore"/> wired to it. Schema is initialised in
    /// <see cref="StartAsync"/> from the canonical <see cref="SchemaDdl"/> below — single
    /// source of truth for the post-S20 cleanup that absorbed five separate copies.
    ///
    /// <para>
    /// <c>init.sql</c>-<i>compatible</i> shape covering <c>segment_manifests</c> +
    /// <c>events</c> + <c>event_streams</c> + <c>wage_type_mappings</c> + <c>outbox_events</c>
    /// (the last since S146 R-24: the manifest moves onto the outbox in TASK-14604, and the
    /// harness store is enqueue-capable). It is NOT a byte copy
    /// (S145 / TASK-14501 corrected an earlier "byte-for-byte" claim that was false). The named
    /// differences:
    /// <list type="bullet">
    ///   <item><description><c>events</c> is hand-synthesised: production <c>init.sql</c> creates
    ///   the base table and adds <c>actor_id</c> / <c>actor_role</c> / <c>correlation_id</c> via
    ///   subsequent <c>ALTER TABLE</c> statements (S3 / S4); we collapse them inline here, and
    ///   none of production's six <c>idx_events_*</c> indexes is created. Schema drift in those
    ///   columns will NOT auto-surface — when adding columns to <c>events</c> in production,
    ///   mirror them here.</description></item>
    ///   <item><description><c>wage_type_mappings</c> is the base <c>CREATE</c> already carrying the
    ///   S29 additions (S144 post-close W). Against production's final table it has a
    ///   <c>DEFAULT '2020-01-01'</c> on <c>effective_from</c> that production lacks, and it omits
    ///   <c>idx_wtm_natural_key_history</c>. (Its <c>version BIGINT NOT NULL DEFAULT 1</c> column
    ///   matches production's final table: <c>init.sql</c> adds it in an S25 block (ADR-019, ledger key `s25-d2-2-version`), so it differs
    ///   from the base <c>CREATE</c> only.) Nothing checks this table against
    ///   <c>init.sql</c>.</description></item>
    ///   <item><description><c>segment_manifests</c> and <c>outbox_events</c> (the latter via the guard
    ///   row <c>TestFixtures.DockerHarness.SchemaDdl.Outbox</c>) — and the two hours projection tables copied in
    ///   <c>Outbox.ProjectionSchemaTestFixture</c> and <c>Infrastructure.TxContractTests</c> — are
    ///   checked column-by-column, index-by-index against a database built from <c>init.sql</c>
    ///   alone by <c>Migrations.HarnessDdlMatchesInitSqlTests</c>, so drift there fails CI with a
    ///   name.</description></item>
    /// </list>
    /// </para>
    /// </summary>
    public sealed class DockerHarness : IAsyncDisposable
    {
        private const string ImageTag = "postgres:16-alpine";

        public const string SchemaDdl = """
            CREATE TABLE IF NOT EXISTS event_streams (
                stream_id   TEXT        PRIMARY KEY,
                created_at  TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );

            CREATE TABLE IF NOT EXISTS events (
                global_position BIGSERIAL   PRIMARY KEY,
                event_id        UUID        NOT NULL UNIQUE,
                stream_id       TEXT        NOT NULL REFERENCES event_streams(stream_id),
                stream_version  INT         NOT NULL,
                event_type      TEXT        NOT NULL,
                data            JSONB       NOT NULL,
                occurred_at     TIMESTAMPTZ NOT NULL,
                stored_at       TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                actor_id        TEXT,
                actor_role      TEXT,
                correlation_id  UUID,
                UNIQUE (stream_id, stream_version)
            );

            CREATE TABLE IF NOT EXISTS segment_manifests (
                manifest_id             UUID        PRIMARY KEY,
                period_start            DATE        NOT NULL,
                period_end              DATE        NOT NULL,
                employee_id             TEXT        NOT NULL,
                calculation_kind        TEXT        NOT NULL,
                boundary_cause_summary  TEXT[]      NOT NULL,
                created_at              TIMESTAMPTZ NOT NULL DEFAULT now(),
                segments_jsonb          JSONB       NOT NULL,
                -- S145 / TASK-14500 (A7): what a calculation consumed, frozen so a replay
                -- reproduces it. NULL on a manifest written before S145.
                plan_inputs_jsonb       JSONB       NULL
            );

            CREATE INDEX IF NOT EXISTS idx_segment_manifests_employee_period
                ON segment_manifests (employee_id, period_start);

            CREATE INDEX IF NOT EXISTS idx_segment_manifests_boundary_cause
                ON segment_manifests USING GIN (boundary_cause_summary);

            CREATE TABLE IF NOT EXISTS wage_type_mappings (
                mapping_id      UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
                time_type       TEXT        NOT NULL,
                wage_type       TEXT        NOT NULL,
                ok_version      TEXT        NOT NULL,
                agreement_code  TEXT        NOT NULL,
                position        TEXT        NOT NULL DEFAULT '',
                description     TEXT,
                created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                version         BIGINT      NOT NULL DEFAULT 1,
                effective_from  DATE        NOT NULL DEFAULT '2020-01-01',
                effective_to    DATE
            );

            CREATE UNIQUE INDEX IF NOT EXISTS idx_wtm_natural_key_open
                ON wage_type_mappings (time_type, ok_version, agreement_code, position)
                WHERE effective_to IS NULL;

            -- S146 R-24: the outbox table, so a store built with an OutboxServiceContext can enqueue here.
            -- In S146 the segment manifest moves onto the transactional outbox (written to outbox_events in
            -- one transaction, copied into events by the publisher later); the facts that run on this
            -- harness must be able to follow it. Text-identical to docker/postgres/init.sql (outbox_events
            -- and its three indexes); HarnessDdl_Copies_MatchInitSqlSchema guards it (QUAL-195).
            CREATE TABLE IF NOT EXISTS outbox_events (
                outbox_id        BIGSERIAL    PRIMARY KEY,
                service_id       TEXT         NOT NULL,
                stream_id        TEXT         NOT NULL,
                event_id         UUID         NOT NULL UNIQUE,
                event_type       TEXT         NOT NULL,
                event_payload    JSONB        NOT NULL,
                correlation_id   TEXT         NULL,
                actor_id         TEXT         NULL,
                actor_role       TEXT         NULL,
                created_at       TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
                published_at     TIMESTAMPTZ  NULL,
                stream_version   INT          NULL,
                attempts         INT          NOT NULL DEFAULT 0,
                last_error       TEXT         NULL,
                last_attempt_at  TIMESTAMPTZ  NULL
            );

            CREATE INDEX IF NOT EXISTS idx_outbox_unpublished
                ON outbox_events (service_id, outbox_id)
                WHERE published_at IS NULL;

            CREATE INDEX IF NOT EXISTS idx_outbox_attempts
                ON outbox_events (service_id, attempts, last_attempt_at)
                WHERE published_at IS NULL AND attempts > 0;

            CREATE INDEX IF NOT EXISTS idx_outbox_stream
                ON outbox_events (stream_id, outbox_id)
                WHERE published_at IS NULL;
            """;

        public PostgreSqlContainer Container { get; }
        public DbConnectionFactory Factory { get; }
        public PostgresEventStore EventStore { get; }
        public string ConnectionString => Container.GetConnectionString();

        private DockerHarness(PostgreSqlContainer container, DbConnectionFactory factory, PostgresEventStore eventStore)
        {
            Container = container;
            Factory = factory;
            EventStore = eventStore;
        }

        /// <summary>
        /// Spins up a Postgres testcontainer, applies <see cref="SchemaDdl"/>, and returns
        /// a harness wired with <see cref="DbConnectionFactory"/> + <see cref="PostgresEventStore"/>.
        /// Disposed by the caller via <see cref="DisposeAsync"/>.
        /// </summary>
        public static async Task<DockerHarness> StartAsync()
        {
            var container = new PostgreSqlBuilder(ImageTag)
                .WithDatabase("statstid_test")
                .WithUsername("statstid")
                .WithPassword("statstid_test")
                .Build();

            await container.StartAsync();

            await using (var conn = new NpgsqlConnection(container.GetConnectionString()))
            {
                await conn.OpenAsync();
                await using var cmd = new NpgsqlCommand(SchemaDdl, conn);
                await cmd.ExecuteNonQueryAsync();
            }

            var factory = new DbConnectionFactory(container.GetConnectionString());
            // S146 R-24: the enqueue-capable store (the read-only constructor's EnqueueAndReturnIdAsync throws).
            // "payroll" is the partition PayrollOutboxDrain drains, the service id Payroll runs under.
            var eventStore = new PostgresEventStore(factory, new OutboxServiceContext("payroll"));
            return new DockerHarness(container, factory, eventStore);
        }

        public async ValueTask DisposeAsync()
        {
            await Container.DisposeAsync();
        }
    }
}
