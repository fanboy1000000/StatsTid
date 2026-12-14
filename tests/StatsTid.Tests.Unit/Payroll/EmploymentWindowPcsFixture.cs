using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using StatsTid.Infrastructure;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Config;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;

namespace StatsTid.Tests.Unit.Payroll;

/// <summary>
/// S137 / TASK-13702 — shared, DB-free harness for the ADR-040 D5 payroll pins
/// (<see cref="EmploymentWindowSegmentSkipTests"/>, <see cref="EmploymentWindowHydrationTests"/>).
///
/// <para>
/// Plain-language: these tests need a real <see cref="PeriodCalculationService"/> ("PCS" —
/// the service that turns one employee's month into rule-engine calls and payroll lines)
/// but NO database and NO Docker. So every I/O edge is replaced by a recording fake: the
/// rule engine is an <see cref="HttpMessageHandler"/> that records what PCS asked it and
/// answers with configurable success/failure; the event store is an in-memory list (so the
/// emitted segment manifest can be inspected); the employment-window and profile resolvers
/// are fakes that record which dates PCS asked about — which is exactly the ADR-040 D10
/// question ("did PCS ask for a profile on a pre-hire date?").
/// </para>
///
/// <para>
/// Two harness choices are deliberate and load-bearing for what these tests CAN pin:
/// <list type="bullet">
///   <item>The rule-engine stub returns ZERO line items, so <c>PayrollMappingService</c>
///     (sealed, DB-backed) is never dereferenced and is passed as <c>null!</c> — the same
///     idiom as <c>RuleEngineFailureLoggingTests</c>. Consequence: the opening flex balance
///     is pinned STRUCTURALLY here (S145 F1: it reaches the one timeline call unchanged; there is
///     no per-segment flex call) with a ZERO delta; the
///     NON-ZERO-delta variant needs seeded wage-type mappings and lives in the Docker-gated
///     <c>EmploymentWindowPayrollTests</c>.</item>
///   <item>PCS persists its manifest through <c>ISegmentManifestStore</c> (S146 TASK-14604); this
///     fixture hands it the in-memory <c>InMemorySegmentManifestStore</c>, so no database is
///     needed, the outcome is <c>AuditState.Complete</c>, and the persisted manifest and legacy
///     event are what these tests read.</item>
/// </list>
/// </para>
/// </summary>
internal static class EmploymentWindowPcsFixture
{
    // Segment-safe classifications for the five stubbed rules — an interior boundary must be
    // PLANNABLE here (the production AlignedWindow OVERTIME_CALC would trip ADR-016 D4 on any
    // interior boundary with PlannerOptions.Default; that contract is pinned elsewhere).
    // FLEX_BALANCE keeps its Custom merge so MergePerSegmentRuleResults' fallback path runs.
    public static readonly RuleClassification[] RuleSet =
    {
        new("SUPPLEMENT_CALC", Span.Entry,       SplitBehavior.SegmentSafe, Family.Calculation, MergeStrategy.Concatenate, SnapshotContract: null),
        new("ON_CALL_DUTY",    Span.Entry,       SplitBehavior.SegmentSafe, Family.Calculation, MergeStrategy.Concatenate, SnapshotContract: null),
        new("OVERTIME_CALC",   Span.Entry,       SplitBehavior.SegmentSafe, Family.Calculation, MergeStrategy.Concatenate, SnapshotContract: null),
        new("NORM_CHECK_37H",  Span.Period,      SplitBehavior.SegmentSafe, Family.Calculation, MergeStrategy.Concatenate, SnapshotContract: null),
        new("FLEX_BALANCE",    Span.CrossPeriod, SplitBehavior.Mergeable,   Family.Calculation, MergeStrategy.Custom,      SnapshotContract: null),
    };

    /// <summary>
    /// S137 Step-5a (Reviewer WARNING 2): the same five rules, but OVERTIME_CALC is an
    /// <c>AlignedWindow</c> FIXTURE — <c>Span.Window / SplitBehavior.AlignedWindow /
    /// MergeStrategy.RejectIfMultipleSegments</c>. It was the production classification shape when this was
    /// written; since S145 B1 production's <c>OVERTIME_CALC</c> is <c>TimelineAware</c> (and this set's
    /// <c>FLEX_BALANCE</c> stays Mergeable/Custom, which is also not production's), so this set is no longer
    /// production's classification — it is the fixture that keeps the merger's backstop pinned (S145 B2, R-63).
    /// Lets the DB-free suite pin the MERGE half of the 2026-09-02 truncation ruling: a whole-window
    /// rule evaluated in exactly ONE EMPLOYED segment reaches the merger as a single segment
    /// and passes; one that reaches it with TWO EMPLOYED segments gets the merger's failure
    /// row (the backstop the ruling assumes). See <c>EmploymentWindowAlignedWindowMergeTests</c>.
    /// </summary>
    public static readonly RuleClassification[] AlignedWindowRuleSet =
    {
        new("SUPPLEMENT_CALC", Span.Entry,       SplitBehavior.SegmentSafe,   Family.Calculation, MergeStrategy.Concatenate,              SnapshotContract: null),
        new("ON_CALL_DUTY",    Span.Entry,       SplitBehavior.SegmentSafe,   Family.Calculation, MergeStrategy.Concatenate,              SnapshotContract: null),
        new("OVERTIME_CALC",   Span.Window,      SplitBehavior.AlignedWindow, Family.Calculation, MergeStrategy.RejectIfMultipleSegments, SnapshotContract: null),
        new("NORM_CHECK_37H",  Span.Period,      SplitBehavior.SegmentSafe,   Family.Calculation, MergeStrategy.Concatenate,              SnapshotContract: null),
        new("FLEX_BALANCE",    Span.CrossPeriod, SplitBehavior.Mergeable,     Family.Calculation, MergeStrategy.Custom,                   SnapshotContract: null),
    };

    /// <summary>
    /// S145 R14: the rule RESULTS a plan with an employed segment yields: 3 from the one timeline
    /// call (overtime, norm, flex) + supplement, on-call and absence from the per-segment lane.
    /// (Before S145 this was "calls per employed segment", 6; the calls are now counted by
    /// <see cref="TimelineCallsPerPlan"/> + <see cref="PerSegmentCallsPerEmployedSegment"/>.)
    /// </summary>
    public const int RuleResultsPerPlan = 6;

    /// <summary>S145 R14: the one timeline call a plan with any EMPLOYED segment makes.</summary>
    public const int TimelineCallsPerPlan = 1;

    /// <summary>S145 R14: supplement + on-call + absence, per EMPLOYED segment.</summary>
    public const int PerSegmentCallsPerEmployedSegment = 3;

    /// <summary>
    /// S145 F1: the timeline's pieces form one gap-free run: ordered, each starting the day after the
    /// previous one ends, the first starting on <paramref name="firstDay"/> and the last ending on
    /// <paramref name="lastDay"/>. (Whether the opening-week context days are a separate piece or part
    /// of the first is the implementation's choice; the covered days are the contract.)
    /// </summary>
    public static void AssertPiecesRun(
        IReadOnlyList<RecordingRuleEngine.TimelinePiece>? pieces, DateOnly firstDay, DateOnly lastDay)
    {
        Xunit.Assert.NotNull(pieces);
        Xunit.Assert.NotEmpty(pieces!);
        Xunit.Assert.Equal(firstDay, pieces![0].From);
        Xunit.Assert.Equal(lastDay, pieces[^1].To);
        for (var i = 1; i < pieces.Count; i++)
            Xunit.Assert.Equal(pieces[i - 1].To.AddDays(1), pieces[i].From);
    }

    public static readonly DateOnly Mar01 = new(2026, 3, 1);
    public static readonly DateOnly Mar31 = new(2026, 3, 31);

    public static EmploymentProfile Profile(string employeeId) => new()
    {
        EmployeeId = employeeId,
        AgreementCode = "HK",
        OkVersion = "OK24",
        EmploymentCategory = "Standard",
        PartTimeFraction = 1.0m,
        // S148 TASK-14828-T (TASK-14827's rule): a calculating run is refused without an organisation on the dated
        // record, so the fixture's profile carries one; the fixtures are not about which organisation it is.
        OrgId = "STY01",
    };

    /// <summary>
    /// S148 TASK-14828-T: the fake configuration lookup for every PCS-level fact that calculates or replays but
    /// is not ABOUT configurations. Payroll refuses to calculate without a lookup (ADR-043 D12, never silent), and
    /// this fake answers the compiled config of the agreement, OK version and position it is asked about, the one
    /// the engine would have resolved before the switch, so no expected value moves. A fact about what payroll
    /// reads from the database does not use it.
    /// </summary>
    public sealed class FakeConfigLookup : IAgreementConfigLookup
    {
        public Task<AgreementRuleConfig> ResolveAsync(
            string orgId, string agreementCode, string okVersion, string? position, DateOnly asOf,
            CancellationToken ct = default)
            => Task.FromResult(StatsTid.Tests.Shared.EngineConfigRequests.Config(agreementCode, okVersion, position));

        public Task<AgreementRuleConfig> ResolveCentralAsync(
            string agreementCode, string okVersion, DateOnly asOf, CancellationToken ct = default)
            => Task.FromResult(StatsTid.Tests.Shared.EngineConfigRequests.Config(agreementCode, okVersion));
    }

    /// <summary>
    /// The WtmNaturalKey snapshot enrollment PCS's export mapper REQUIRES on every EMPLOYED
    /// segment (ADR-020 D1) — mirrors <c>BuildPlanWithHistoriesAsync</c>. Plans built for
    /// the plan-first entry point must register it or PCS throws at export time.
    /// </summary>
    public static IPlannerEnrollment WtmEnrollment()
    {
        var enrollment = new PlannerEnrollment();
        enrollment.RegisterSnapshotContract("WtmNaturalKey", p => new WtmNaturalKey(
            OkVersion: p.OkVersion,
            AgreementCode: p.AgreementCode,
            Position: p.Position ?? ""));
        return enrollment;
    }

    /// <summary>
    /// Builds a plan the way the payroll host does — the SAME windows feed both the
    /// employment boundary dates (Start as-is; End + 1, the ADR-040 D1 fencepost) and the
    /// segment typing. <paramref name="windows"/> semantics follow the planner: null =
    /// windowless (all EMPLOYED); empty = no employed day in the period (all NOT_EMPLOYED).
    /// <paramref name="ruleSet"/> / <paramref name="options"/> default to <see cref="RuleSet"/> /
    /// <see cref="PlannerOptions.Default"/>; <paramref name="profileChangeDates"/> feeds the
    /// EmployeeProfileChange boundary (a split between two EMPLOYED segments).
    /// </summary>
    public static PlannedCalculation Plan(
        string employeeId,
        DateOnly periodStart,
        DateOnly periodEnd,
        IReadOnlyList<EmploymentWindow>? windows,
        IReadOnlyList<RuleClassification>? ruleSet = null,
        PlannerOptions? options = null,
        IReadOnlyList<DateOnly>? profileChangeDates = null)
    {
        List<DateOnly>? started = null;
        List<DateOnly>? ended = null;
        if (windows is not null)
        {
            started = new List<DateOnly>();
            ended = new List<DateOnly>();
            foreach (var w in windows)
            {
                if (w.Start is { } s) started.Add(s);
                if (w.End is { } e) ended.Add(e.AddDays(1));
            }
        }

        var sources = new BoundarySources(
            OkTransitions: Array.Empty<(DateOnly, string, string)>(),
            AgreementConfigPromotions: Array.Empty<(DateOnly, string)>(),
            PositionOverrideEffectiveDates: Array.Empty<(DateOnly, string)>(),
            EuWtdRulesetTransitions: Array.Empty<(DateOnly, int, int)>(),
            NonDatedSourceValues: new Dictionary<string, object?>(),
            LocalProfileActivations: null,
            EmploymentStartedDates: started,
            EmploymentEndedDates: ended,
            EmployeeProfileEffectiveDates: profileChangeDates);

        return PeriodPlanner.Plan(
            employeeId: employeeId,
            periodStart: periodStart,
            periodEnd: periodEnd,
            calculationKind: "forward-calc",
            ruleSet: ruleSet ?? RuleSet,
            sources: sources,
            options: options ?? PlannerOptions.Default,
            enrollment: WtmEnrollment(),
            profile: Profile(employeeId),
            employmentWindows: windows);
    }

    /// <summary>One 7.4h entry per weekday in <c>[start, end]</c>.</summary>
    public static List<TimeEntry> WeekdayEntries(string employeeId, DateOnly start, DateOnly end)
    {
        var entries = new List<TimeEntry>();
        for (var d = start; d <= end; d = d.AddDays(1))
        {
            if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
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

    public static PeriodCalculationService BuildPcs(
        RecordingRuleEngine engine,
        ISegmentManifestStore? manifestStore = null,
        IEmploymentProfileResolver? profileResolver = null,
        IEmploymentWindowResolver? windowResolver = null,
        IReadOnlyList<RuleClassification>? ruleSet = null,
        IRecordedHoursReader? hoursReader = null,
        IFlexLedgerReader? flexLedgerReader = null,
        IAgreementConfigLookup? configLookup = null,
        AgreementConfigRepository? agreementConfigRepo = null,
        PositionOverrideRepository? positionOverrideRepo = null,
        LocalAgreementProfileRepository? localAgreementProfileRepo = null,
        IEmployeeHrFactsReader? employeeHrFactsReader = null,
        ICustomaryDayReader? customaryDayReader = null,
        IFlexCapExceptionReader? flexCapExceptionReader = null)
    {
        // S137 Step-5a (Reviewer WARNING 1): PCS REFUSES a profile resolver without a window
        // resolver — that pairing is the dropped-DI shape that would silently pay a leaver all
        // month. Plan-first tests that only need a counting profile resolver get an unbounded
        // fake window here (every segment EMPLOYED — the shape of every pre-S136 employee) so
        // the fixture never trips the guard by accident. Tests ABOUT the guard construct PCS
        // directly (PcsConstructionCouplingTests).
        if (profileResolver is not null && windowResolver is null)
            windowResolver = new FakeWindowResolver(new EmploymentWindow(null, null));

        return new PeriodCalculationService(
            new SingleClientHttpFactory(engine),
            // Never dereferenced: the stub rule engine returns no line items, so the
            // export mapper's per-line mapping lookup is never reached (see class doc).
            mappingService: null!,
            manifestStore ?? new InMemorySegmentManifestStore(),
            Configuration(),
            NullLogger<PeriodCalculationService>.Instance,
            classificationProvider: new InMemoryRuleClassificationProvider(ruleSet ?? RuleSet),
            localAgreementProfileRepo: localAgreementProfileRepo,
            profileResolver: profileResolver,
            employmentWindowResolver: windowResolver,
            employeeProfileRepo: null,
            // S145 / TASK-14508-T (R14, R25): PCS refuses to calculate or replay without an hours
            // reader. Default = an EMPTY in-memory reader (right for the tests that only plan); a test
            // that calculates passes the hours it used to hand to the call (see WeekdayHours).
            hoursReader: hoursReader ?? new InMemoryRecordedHoursReader(),
            // S145 R26: this suite is not about the prior-month check; M−1 is treated as APPROVED
            priorPeriodApprovalReader: new AlwaysApprovedPriorPeriods(),
            // S148 TASK-14822-T: not about transfers; a fake answering "no transfer dates" (the service refuses a plan without an organisation reader).
            organisationHistoryReader: new NoTransferDates(),
            // S150 TASK-15013-T (R-D16): not about membership or customs; fakes answering "no HR-facts rows" (on the scheme) and "no customs" (the service refuses a plan without these readers).
            employeeHrFactsReader: employeeHrFactsReader ?? new NoHrFactsRows(),
            customaryDayReader: customaryDayReader ?? new NoCustoms(),
            // S150 TASK-15061-T (R-D82): not about the manager's flex-cap exception; a fake answering "no exception" (the service refuses a calculation without the reader).
            flexCapExceptionReader: flexCapExceptionReader ?? new NoFlexCapException(),
            // S148 TASK-14828-T: not about configurations; a fake answering the compiled config (the service refuses a calculation without a lookup).
            configLookup: configLookup ?? new FakeConfigLookup(),
            // S146 R-14: the opening comes from the recorded ledger now, never from the caller. A fact that is
            // not about the chain gets an EMPTY ledger (no records), so the month opens at LEDGER_START 0, which
            // is what the former caller-supplied 0m said. A fact that needs a non-zero opening passes
            // InMemoryFlexLedgerReader.ClosedAt(month, closing): an employed P (implicit, no resolver) with a
            // recorded closing -> R-14 case 4a, CHAINED.
            flexLedgerReader: flexLedgerReader ?? new InMemoryFlexLedgerReader(),
            // S148 T14b FU-T: the three configuration-date repositories, for the one fact about a failed date read.
            agreementConfigRepo: agreementConfigRepo,
            positionOverrideRepo: positionOverrideRepo);
    }

    /// <summary>
    /// S145 R26: the fake prior-month approval reader for every PCS-level fact that is not ABOUT the
    /// prior-month check — it answers APPROVED for any period, so the check passes without a database.
    /// </summary>
    public sealed class AlwaysApprovedPriorPeriods : IPriorPeriodApprovalReader
    {
        public Task<string?> GetApprovalStatusAsync(
            string employeeId, DateOnly periodStart, DateOnly periodEnd, CancellationToken ct)
            => Task.FromResult<string?>("APPROVED");
    }

    /// <summary>
    /// The fake organisation-history reader for every PCS-level fact that is not ABOUT transfers: it answers "no
    /// transfer dates", so the month is planned as the profile and agreement dates alone cut it (ADR-040 D4). The
    /// service refuses a plan without a reader (<see cref="IOrganisationHistoryReader"/>), so a fixture passes this
    /// one and says so in a comment. One fake for the whole Unit project.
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

    /// <summary>
    /// S145 R14: an in-memory hours reader holding <see cref="WeekdayEntries"/> for the range and no
    /// absences — what these tests used to pass as the <c>entries</c> / <c>absences</c> arguments.
    /// </summary>
    public static InMemoryRecordedHoursReader WeekdayHours(string employeeId, DateOnly start, DateOnly end)
        => new(WeekdayEntries(employeeId, start, end));

    /// <summary>The in-memory configuration every PCS in this suite is built with.</summary>
    public static IConfiguration Configuration() => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ServiceUrls:RuleEngine"] = "http://rule-engine.test",
        })
        .Build();

    // ---------------------------------------------------------------------
    // Recording rule-engine stub
    // ---------------------------------------------------------------------

    /// <summary>
    /// Records every rule-engine call PCS makes (endpoint, rule id, the segment range PCS
    /// asked about, and the flex <c>previousBalance</c> it sent) and answers via a
    /// configurable responder. Time-rule calls within a segment run concurrently
    /// (<c>Task.WhenAll</c>), hence the lock; segments themselves are evaluated in order,
    /// so per-endpoint call order reflects segment order.
    /// </summary>
    public sealed class RecordingRuleEngine : HttpMessageHandler
    {
        public sealed record Call(
            string Path,
            string? RuleId,
            DateOnly PeriodStart,
            DateOnly PeriodEnd,
            decimal? PreviousBalance,
            decimal? ProfilePartTimeFraction,
            // S145 F1: the timeline call's own shape (null on the per-segment calls): the pieces the
            // per-plan lane sent and the entries it sent with them (context days included).
            IReadOnlyList<TimelinePiece>? Pieces = null,
            IReadOnlyList<TimelineEntry>? TimelineEntries = null,
            decimal? TimelinePreviousFlexBalance = null,
            // S150: the request body as sent, for a fact about which members payroll puts on a call.
            string? Body = null);

        /// <summary>One piece of the timeline request: its inclusive range and part-time fraction.</summary>
        public sealed record TimelinePiece(DateOnly From, DateOnly To, decimal PartTimeFraction, string? Position = null, string? AgreementCode = null);

        /// <summary>One entry of the timeline request.</summary>
        public sealed record TimelineEntry(DateOnly Date, decimal Hours);

        public const string TimelinePath = "/api/rules/evaluate-timeline";

        private readonly List<Call> _calls = new();
        private readonly Func<Call, HttpResponseMessage> _responder;

        public RecordingRuleEngine(Func<Call, HttpResponseMessage>? responder = null)
            => _responder = responder ?? AllSucceedWithNoLineItems;

        public IReadOnlyList<Call> Calls
        {
            get { lock (_calls) return _calls.ToList(); }
        }

        public IReadOnlyList<Call> FlexCalls =>
            Calls.Where(c => c.Path.EndsWith("/evaluate-flex", StringComparison.Ordinal)).ToList();

        /// <summary>S145 F1: the timeline calls (one per plan).</summary>
        public IReadOnlyList<Call> TimelineCalls =>
            Calls.Where(c => c.Path.EndsWith(TimelinePath, StringComparison.Ordinal)).ToList();

        /// <summary>S145 F1: every call except the timeline call (the per-segment lane).</summary>
        public IReadOnlyList<Call> PerSegmentCalls =>
            Calls.Where(c => !c.Path.EndsWith(TimelinePath, StringComparison.Ordinal)).ToList();

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? "{}"
                : await request.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;

            var call = new Call(
                Path: request.RequestUri?.AbsolutePath ?? string.Empty,
                RuleId: root.TryGetProperty("ruleId", out var rid) ? rid.GetString() : null,
                PeriodStart: DateOnly.Parse(root.GetProperty("periodStart").GetString()!),
                PeriodEnd: DateOnly.Parse(root.GetProperty("periodEnd").GetString()!),
                PreviousBalance: root.TryGetProperty("previousBalance", out var pb) ? pb.GetDecimal() : null,
                ProfilePartTimeFraction: root.TryGetProperty("profile", out var prof)
                    && prof.TryGetProperty("partTimeFraction", out var ptf)
                    && ptf.ValueKind == JsonValueKind.Number
                    ? ptf.GetDecimal()
                    : null,
                Pieces: root.TryGetProperty("pieces", out var pcs) && pcs.ValueKind == JsonValueKind.Array
                    ? pcs.EnumerateArray().Select(p => new TimelinePiece(
                        DateOnly.Parse(p.GetProperty("from").GetString()!),
                        DateOnly.Parse(p.GetProperty("to").GetString()!),
                        p.GetProperty("partTimeFraction").GetDecimal(),
                        p.TryGetProperty("position", out var pos) && pos.ValueKind == JsonValueKind.String ? pos.GetString() : null,
                        p.TryGetProperty("agreementCode", out var ac) && ac.ValueKind == JsonValueKind.String ? ac.GetString() : null)).ToList()
                    : null,
                TimelineEntries: (request.RequestUri?.AbsolutePath ?? string.Empty).EndsWith(TimelinePath, StringComparison.Ordinal)
                    && root.TryGetProperty("entries", out var tents)
                    ? tents.EnumerateArray().Select(e => new TimelineEntry(
                        DateOnly.Parse(e.GetProperty("date").GetString()!),
                        e.GetProperty("hours").GetDecimal())).ToList()
                    : null,
                TimelinePreviousFlexBalance: root.TryGetProperty("previousFlexBalance", out var pfb)
                    && pfb.ValueKind == JsonValueKind.Number
                    ? pfb.GetDecimal()
                    : null,
                Body: body);

            lock (_calls) _calls.Add(call);
            return _responder(call);
        }

        /// <summary>Every endpoint succeeds with an EMPTY line-item list (flex delta = 0).</summary>
        public static HttpResponseMessage AllSucceedWithNoLineItems(Call call) =>
            call.Path.EndsWith(TimelinePath, StringComparison.Ordinal)
                ? TimelineSuccess()
                : Json(new
                {
                    ruleId = RuleIdFor(call),
                    employeeId = "EMP",
                    success = true,
                    lineItems = Array.Empty<object>(),
                });

        /// <summary>
        /// S145 F1: a COMPLETE timeline answer: exactly the three results (overtime, norm, flex) with
        /// no line items (this harness has no wage-type mappings), the full flex block with delta 0
        /// and <c>evaluationModel: "monthly-norm-v1"</c>. PCS
        /// refuses anything less as a failed call.
        /// </summary>
        public static HttpResponseMessage TimelineSuccess(
            bool failedOvertimeRow = false, bool failedFlexBlock = false, object? clippedAbsences = null)
        {
            object Row(string ruleId, bool ok = true) => new
            {
                ruleId,
                employeeId = "EMP",
                success = ok,
                lineItems = Array.Empty<object>(),
            };
            return Json(new
            {
                results = new[] { Row("OVERTIME_CALC", !failedOvertimeRow), Row("NORM_CHECK_37H"), Row("FLEX_BALANCE") },
                flex = new
                {
                    ruleId = "FLEX_BALANCE",
                    employeeId = "EMP",
                    success = !failedFlexBlock,
                    lineItems = Array.Empty<object>(),
                    previousBalance = 0m,
                    newBalance = 0m,
                    delta = 0m,
                    workedHours = 0m,
                    absenceNormCredits = 0m,
                    effectiveNorm = 0m,
                    excessForPayout = 0m,
                    // S150: the engine's clip list, only when a fact gives one (the engine omits it when empty).
                    clippedAbsences,
                },
                evaluationModel = "monthly-norm-v1", // S150 r3.1 S1-2: v4 -> v1, the stub stands for the live engine, whose marker moved
            });
        }

        /// <summary>Every endpoint fails with HTTP 500 — the "rule engine down" shape.</summary>
        public static HttpResponseMessage AllFail(Call call) =>
            new(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent("{\"error\":\"rule engine unavailable\"}", Encoding.UTF8, "application/json"),
            };

        private static string RuleIdFor(Call call) =>
            call.Path.EndsWith("/evaluate-flex", StringComparison.Ordinal) ? "FLEX_BALANCE"
            : call.Path.EndsWith("/evaluate-absence", StringComparison.Ordinal) ? "ABSENCE"
            : call.RuleId ?? "UNKNOWN";

        private static HttpResponseMessage Json(object payload)
        {
            var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
        }
    }

    // ---------------------------------------------------------------------
    // Recording fakes for the two resolvers (the in-memory manifest store is InMemorySegmentManifestStore)
    // ---------------------------------------------------------------------

    /// <summary>
    /// <see cref="IEmploymentProfileResolver"/> fake that RECORDS every as-of date PCS asks
    /// about and always answers with a covering profile. The recorded dates are the ADR-040
    /// D10 assertion surface: a NOT_EMPLOYED segment's start date must never appear.
    /// </summary>
    public sealed class CountingProfileResolver : IEmploymentProfileResolver
    {
        private readonly List<DateOnly> _asOfDates = new();
        private readonly Func<DateOnly, string?>? _positionFor;
        private readonly string? _agreementCode;

        public CountingProfileResolver() { }

        /// <summary>
        /// S145 R-10: a date-aware answer. <paramref name="positionFor"/> gives the DATED row's position
        /// (null = "no position, base config"); <paramref name="agreementCode"/> overrides the default HK.
        /// </summary>
        public CountingProfileResolver(Func<DateOnly, string?> positionFor, string? agreementCode = null)
        {
            _positionFor = positionFor;
            _agreementCode = agreementCode;
        }

        public IReadOnlyList<DateOnly> AsOfDates => _asOfDates;

        public Task<EmploymentProfile?> GetByEmployeeIdAtAsync(
            string employeeId, DateOnly asOfDate, CancellationToken ct = default)
        {
            _asOfDates.Add(asOfDate);
            var profile = Profile(employeeId);
            if (_agreementCode is not null)
                profile = profile with { AgreementCode = _agreementCode };
            if (_positionFor is not null)
                profile = profile with { Position = _positionFor(asOfDate) };
            return Task.FromResult<EmploymentProfile?>(profile);
        }
    }

    /// <summary>
    /// <see cref="IEmploymentWindowResolver"/> fake returning fixed windows and recording the
    /// (employee, from, to) range PCS asked for. <c>GetStatusAsync</c> is deliberately
    /// unsupported: planning must use the range-scoped read, never a per-date loop.
    /// </summary>
    public sealed class FakeWindowResolver : IEmploymentWindowResolver
    {
        private readonly IReadOnlyList<EmploymentWindow> _windows;
        private readonly List<(string EmployeeId, DateOnly From, DateOnly To)> _calls = new();

        public FakeWindowResolver(params EmploymentWindow[] windows) => _windows = windows;

        public IReadOnlyList<(string EmployeeId, DateOnly From, DateOnly To)> Calls => _calls;

        public Task<EmploymentWindowStatus> GetStatusAsync(string employeeId, DateOnly date, CancellationToken ct = default)
            => throw new NotSupportedException("Planning must use GetWindowsAsync (range-scoped), not a per-date status loop.");

        public Task<IReadOnlyList<EmploymentWindow>> GetWindowsAsync(string employeeId, DateOnly from, DateOnly to, CancellationToken ct = default)
        {
            _calls.Add((employeeId, from, to));
            return Task.FromResult(_windows);
        }
    }

    public sealed class SingleClientHttpFactory : IHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;
        public SingleClientHttpFactory(HttpMessageHandler handler) => _handler = handler;
        public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
    }

    private sealed class InMemoryRuleClassificationProvider : IRuleClassificationProvider
    {
        private readonly IReadOnlyList<RuleClassification> _set;
        public InMemoryRuleClassificationProvider(IReadOnlyList<RuleClassification> set) => _set = set;
        public IReadOnlyList<RuleClassification> GetClassifications() => _set;
    }
}
