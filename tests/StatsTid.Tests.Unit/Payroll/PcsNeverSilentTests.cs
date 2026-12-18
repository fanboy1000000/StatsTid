using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;
using static StatsTid.Tests.Unit.Payroll.EmploymentWindowPcsFixture;

namespace StatsTid.Tests.Unit.Payroll;

/// <summary>
/// S145 / TASK-14514 (rulings R21, R25, R42) — "optional but never silent". Payroll's calculation core
/// (<see cref="PeriodCalculationService"/>) takes its readers as OPTIONAL constructor parameters, because many
/// fixtures build it by hand; but an absent dependency must never quietly change what is paid.
///
/// <para>
/// <b>Plain language.</b>
/// <list type="bullet">
/// <item><b>No previous-month registration exists any more.</b> A month that opens in the middle of a week is
/// calculated on its own days; it no longer waits for the previous month's approval (S150 TASK-15070), so a
/// service needs no reader for it. A month opening mid-week calculates whatever the previous month's state.</item>
/// <item><b>The hours reader</b> is payroll's own read of the recorded hours. Without it a calculation would see
/// no hours at all: a month "paid" as zero. So any calculation without it throws, naming the registration, BEFORE
/// any read (the classification fetch, the history and window reads, the hours read).</item>
/// <item><b>Replay (R42)</b> proves what WAS calculated, from frozen inputs, and enters evaluation only.</item>
/// </list>
/// </para>
///
/// <para>
/// <b>Fixture.</b> A DB-free PCS (the <see cref="EmploymentWindowPcsFixture"/> idiom: a recording stub engine, an
/// in-memory event store, no mapping service because the stub returns no line items). The hours reader is an
/// in-memory fake over <see cref="TimeEntryProjectionRow"/> lists.
/// </para>
///
/// <para>
/// <b>Red conditions.</b> Fact 1 is F: on <c>0bd46dfa</c> the calculation threw naming the approval reader's missing
/// registration. Fact 2: MU-30 (a null hours reader yields empty hours) trips it (no exception). Fact 3 is R: a replay
/// that required a registration a replay never reads (MU-38's shape) throws.
/// </para>
/// </summary>
public sealed class PcsNeverSilentTests
{
    private const string Emp = "EMP-S145-NEVERSILENT";

    private static readonly DateOnly Jun01 = new(2026, 6, 1);
    private static readonly DateOnly Jun30 = new(2026, 6, 30);
    private static readonly DateOnly Oct01 = new(2026, 10, 1);
    private static readonly DateOnly Oct31 = new(2026, 10, 31);

    // ═════════════════════════════════════════════════════════════════════
    // 1. October opens mid-week: it calculates with no previous-month registration
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// <b>F (S150 TASK-15070; replaces <c>NoApprovalReader_OctoberWithEmployedSeptemberDays_Throws_NamesRegistration</c> and
    /// <c>NoApprovalReader_June2026_Succeeds</c>).</b> October 2026 opens on a Thursday, in the week of Monday 28 September, and
    /// the service has only the registrations a month needs (the hours reader and the fakes below): nothing for the previous
    /// month. The calculation SUCCEEDS and really ran (the engine received the per-plan timeline call).
    /// <para><b>Red conditions (F).</b> On <c>0bd46dfa</c> the calculation threw <see cref="InvalidOperationException"/>
    /// naming the previous-month approval reader's missing registration before any rule call, so the success assertion was never reached. A
    /// calculation that again refused a month opening mid-week fails it.</para>
    /// </summary>
    [Fact]
    public async Task October2026_OpensMidWeek_CalculatesWithNoPreviousMonthRegistration()
    {
        Assert.Equal(DayOfWeek.Thursday, Oct01.DayOfWeek);
        var engine = new StubEngine();
        var pcs = BuildPcs(engine, new InMemorySegmentManifestStore(), hours: new InMemoryHours());

        var outcome = await CalculateAsync(pcs, Oct01, Oct31);

        Assert.True(outcome.Result.Success, outcome.Result.ErrorMessage);
        Assert.Contains("/api/rules/evaluate-timeline", engine.Paths);
    }

    // ═════════════════════════════════════════════════════════════════════
    // 2. No hours reader: never calculate on no hours
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// With NO hours reader registered, any calculation throws <see cref="InvalidOperationException"/> naming
    /// <c>IRecordedHoursReader</c>, BEFORE any read (R25): the engine received no call and the employment-window
    /// resolver was never consulted. The only missing registration is the hours reader.
    /// </summary>
    [Fact]
    public async Task NoHoursReader_Calculation_Throws_NamesRegistration()
    {
        var engine = new StubEngine();
        var windows = new FakeWindowResolver(new EmploymentWindow(null, null));
        var pcs = BuildPcs(engine, new InMemorySegmentManifestStore(), hours: null, windows: windows);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CalculateAsync(pcs, Jun01, Jun30));

        Assert.Contains("IRecordedHoursReader", ex.Message);
        Assert.DoesNotContain("IOrganisationHistoryReader", ex.Message);
        Assert.Empty(engine.Paths);
        Assert.Empty(windows.Calls);
    }

    // ═════════════════════════════════════════════════════════════════════
    // 3. Replay enters evaluation only (R42)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// R42. <b>R (S150 TASK-15070: renamed from <c>NoApprovalReader_Replay_Succeeds</c>; the approval reader it did
    /// not need no longer exists).</b> A fresh calculation of October runs on a PCS with an in-memory hours reader; its
    /// manifest is persisted into the in-memory manifest store (the audit state is Complete, S146 R-22). A SECOND PCS
    /// over the same manifest store and the same hours then replays that manifest by id and SUCCEEDS: replay enters
    /// evaluation only (TASK-14512 Do 2). Replay really evaluated (the engine received the timeline call), so the success is not
    /// vacuous. (The replay loads the manifest through <c>ISegmentManifestStore.TryLoadAsync</c>, which the in-memory
    /// store answers without a database, which is what lets a unit fixture replay. S146 TASK-14604-T: this cite
    /// replaces the pre-S146 pointer into <c>PeriodCalculationService.LoadManifestAsync</c>.)
    /// </summary>
    [Fact]
    public async Task Replay_OfAMonthOpeningMidWeek_Succeeds()
    {
        var store = new InMemorySegmentManifestStore();
        var hours = new InMemoryHours(
            Row(new DateOnly(2026, 9, 28), 9.0m, 1), Row(new DateOnly(2026, 9, 29), 9.0m, 2),
            Row(new DateOnly(2026, 9, 30), 9.0m, 3), Row(Oct01, 7.4m, 4), Row(new DateOnly(2026, 10, 2), 7.4m, 5));

        // The forward calculation.
        var forwardEngine = new StubEngine();
        var forwardPcs = BuildPcs(forwardEngine, store, hours);
        var forward = await CalculateAsync(forwardPcs, Oct01, Oct31);
        Assert.True(forward.Result.Success, forward.Result.ErrorMessage);
        Assert.NotNull(store.Manifest);

        // The replay: a fresh engine.
        var replayEngine = new StubEngine();
        var replayPcs = BuildPcs(replayEngine, store, hours);
        var replay = await replayPcs.ReplayAsync(forward.ManifestId);

        Assert.True(replay.Success, replay.ErrorMessage);
        Assert.Contains("/api/rules/evaluate-timeline", replayEngine.Paths);
    }

    // ═════════════════════════════════════════════════════════════════════
    // Harness
    // ═════════════════════════════════════════════════════════════════════

    private static async Task<PeriodCalculationService.PeriodCalculationOutcome> CalculateAsync(
        PeriodCalculationService pcs, DateOnly periodStart, DateOnly periodEnd)
    {
#pragma warning disable CS0618 // The planless shim IS the surviving production path (/calculate-and-export).
        return await pcs.CalculateWithOutcomeAsync(Profile(Emp), periodStart, periodEnd);
#pragma warning restore CS0618
    }

    private static PeriodCalculationService BuildPcs(
        StubEngine engine,
        ISegmentManifestStore store,
        IRecordedHoursReader? hours,
        IEmploymentWindowResolver? windows = null) =>
        new(
            new SingleClientHttpFactory(engine),
            // Never dereferenced: the stub engine returns no line items, so no mapping lookup happens.
            mappingService: null!,
            store,
            Configuration(),
            NullLogger<PeriodCalculationService>.Instance,
            classificationProvider: new Classifications(RuleSet),
            localAgreementProfileRepo: null,
            profileResolver: null,
            employmentWindowResolver: windows,
            employeeProfileRepo: null,
            hoursReader: hours,
            // S148 TASK-14822-T: not about transfers; a fake answering "no transfer dates" (the service refuses a plan without an organisation reader).
            organisationHistoryReader: new NoTransferDates(),
            // S150 TASK-15013-T (R-D16): not about membership or customs; fakes answering "no HR-facts rows" (on the scheme) and "no customs" (the service refuses a plan without these readers).
            employeeHrFactsReader: new NoHrFactsRows(),
            // S150 TASK-15061-T (R-D82): not about the manager's flex-cap exception; a fake answering "no exception" (the service refuses a calculation without the reader).
            flexCapExceptionReader: new NoFlexCapException(),
            customaryDayReader: new NoCustoms(),
            // S148 TASK-14828-T: not about configurations; a fake answering the compiled config (the service refuses a calculation without a lookup).
            configLookup: new FakeConfigLookup(),
            // S146 R-14: not about the chain; empty ledger → LEDGER_START 0 (the opening the former caller-supplied 0m said).
            flexLedgerReader: new InMemoryFlexLedgerReader());

    private static TimeEntryProjectionRow Row(DateOnly date, decimal hours, long outboxId) => new()
    {
        EventId = Guid.NewGuid(),
        EmployeeId = Emp,
        Date = date,
        Hours = hours,
        AgreementCode = "HK",
        OkVersion = "OK26",
        OccurredAt = new DateTime(2026, 10, 5, 8, 0, 0, DateTimeKind.Utc),
        OutboxId = outboxId,
    };

    /// <summary>An in-memory <see cref="IRecordedHoursReader"/> over time-entry rows (no absences).</summary>
    private sealed class InMemoryHours : IRecordedHoursReader
    {
        private readonly IReadOnlyList<TimeEntryProjectionRow> _rows;

        public InMemoryHours(params TimeEntryProjectionRow[] rows) => _rows = rows;

        public Task<RecordedHours> ReadCurrentAsync(
            string employeeId, DateOnly fromInclusive, DateOnly toInclusive, CancellationToken ct) =>
            Task.FromResult(new RecordedHours(
                _rows.Where(r => r.EmployeeId == employeeId && r.Date >= fromInclusive && r.Date <= toInclusive).ToList(),
                Array.Empty<AbsenceProjectionRow>()));

        public Task<RecordedHours> ReadByEventIdsAsync(
            string employeeId, IReadOnlyList<Guid> entryEventIds, IReadOnlyList<Guid> absenceEventIds, CancellationToken ct) =>
            Task.FromResult(new RecordedHours(
                _rows.Where(r => entryEventIds.Contains(r.EventId)).ToList(),
                Array.Empty<AbsenceProjectionRow>()));
    }

    /// <summary>
    /// A stub Rule Engine that records the request paths and answers every endpoint with an empty success, the
    /// timeline endpoint with its full response shape (three result rows, the flex block, and the
    /// evaluation-model marker), so a calculation and its replay both complete.
    /// </summary>
    private sealed class StubEngine : HttpMessageHandler
    {
        private readonly List<string> _paths = new();

        public IReadOnlyList<string> Paths
        {
            get { lock (_paths) return _paths.ToList(); }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;
            lock (_paths) _paths.Add(path);

            var body = request.Content is null ? "{}" : await request.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var employeeId = root.TryGetProperty("employeeId", out var eid) ? eid.GetString() ?? Emp
                : root.TryGetProperty("profile", out var prof) && prof.TryGetProperty("employeeId", out var pid) ? pid.GetString() ?? Emp
                : Emp;

            if (path.EndsWith("/api/rules/evaluate-timeline", StringComparison.Ordinal))
            {
                return Json(new
                {
                    results = new object[]
                    {
                        Empty("OVERTIME_CALC", employeeId),
                        Empty("NORM_CHECK_37H", employeeId),
                        Empty("FLEX_BALANCE", employeeId),
                    },
                    flex = new
                    {
                        ruleId = "FLEX_BALANCE", employeeId, success = true, lineItems = Array.Empty<object>(),
                        previousBalance = 0m, newBalance = 0m, delta = 0m, workedHours = 0m,
                        absenceNormCredits = 0m, effectiveNorm = 0m, excessForPayout = 0m,
                    },
                    evaluationModel = MonthlyTimelineCore.EvaluationModel,
                });
            }

            var ruleId = path.EndsWith("/evaluate-flex", StringComparison.Ordinal) ? "FLEX_BALANCE"
                : path.EndsWith("/evaluate-absence", StringComparison.Ordinal) ? "ABSENCE"
                : root.TryGetProperty("ruleId", out var rid) ? rid.GetString() ?? "UNKNOWN" : "UNKNOWN";
            return Json(Empty(ruleId, employeeId));
        }

        private static object Empty(string ruleId, string employeeId) =>
            new { ruleId, employeeId, success = true, lineItems = Array.Empty<object>() };

        private static HttpResponseMessage Json(object payload) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(payload, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }),
                Encoding.UTF8, "application/json"),
        };
    }

    private sealed class Classifications : IRuleClassificationProvider
    {
        private readonly IReadOnlyList<RuleClassification> _set;
        public Classifications(IReadOnlyList<RuleClassification> set) => _set = set;
        public IReadOnlyList<RuleClassification> GetClassifications() => _set;
    }
}
