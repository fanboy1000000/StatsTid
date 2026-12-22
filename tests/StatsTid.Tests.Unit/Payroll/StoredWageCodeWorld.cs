using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using StatsTid.Infrastructure;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;
using static StatsTid.Tests.Unit.Payroll.EmploymentWindowPcsFixture;

namespace StatsTid.Tests.Unit.Payroll;

/// <summary>
/// S152 / TASK-15221-T - a DB-free recorded June and its replay on a service with NO pay-code lookup
/// (<c>mappingService: null</c>). The forward month's engine answers no lines, so its proof is complete without a lookup; the
/// proof's JSON is then edited and served from a fixed store to a replay whose engine may answer one <c>NORMAL_HOURS</c> line on
/// 2 June (<paramref name="lines"/>).
/// </summary>
internal static class StoredWageCodeWorld
{
    private const string Emp = "EMP-S152-CODEU";
    private static readonly DateOnly Jun1 = new(2026, 6, 1);
    private static readonly DateOnly Jun30 = new(2026, 6, 30);

    internal sealed record Run(Exception? Thrown, PeriodCalculationResult? Result, int ClassificationCalls, int EngineRequests);

    internal static JsonObject Entry(string? timeType, string? wageType) =>
        new() { ["segmentStart"] = "2026-06-01", ["timeType"] = timeType, ["wageType"] = wageType };

    internal static async Task<Run> ReplayAsync(Action<JsonObject> edit, bool lines, string marker = "monthly-norm-v1")
    {
        var hours = WeekdayHours(Emp, Jun1, Jun30);
        var store = new InMemorySegmentManifestStore();
        var forwardPcs = BuildPcs(new RecordingRuleEngine(), store, hoursReader: hours);
#pragma warning disable CS0618 // the planless shim is the production path
        var forward = await forwardPcs.CalculateWithOutcomeAsync(Profile(Emp), Jun1, Jun30);
#pragma warning restore CS0618
        Assert.True(forward.Result.Success, forward.Result.ErrorMessage);

        var manifest = store.Manifests[forward.ManifestId];
        var proof = JsonNode.Parse(JsonSerializer.Serialize(manifest.PlanInputs, PcsJsonOptions.Real))!.AsObject();
        edit(proof);
        var edited = manifest with { PlanInputs = proof.Deserialize<PlanInputs>(PcsJsonOptions.Real) };

        var engine = new RecordingRuleEngine(call => lines && call.Path.EndsWith(RecordingRuleEngine.TimelinePath, StringComparison.Ordinal)
            ? OneLine(marker)
            : RecordingRuleEngine.AllSucceedWithNoLineItems(call));
        var classifications = new CountingClassifications();
        var replayPcs = new PeriodCalculationService(
            new SingleClientHttpFactory(engine),
            mappingService: null!,
            new FixedStore(edited),
            Configuration(),
            NullLogger<PeriodCalculationService>.Instance,
            classificationProvider: classifications,
            hoursReader: hours,
            flexLedgerReader: new InMemoryFlexLedgerReader(),
            organisationHistoryReader: new NoTransferDates(),
            employeeHrFactsReader: new NoHrFactsRows(),
            flexCapExceptionReader: new NoFlexCapException(),
            customaryDayReader: new NoCustoms(),
            configLookup: new FakeConfigLookup());

        try
        {
            var result = await replayPcs.ReplayAsync(forward.ManifestId);
            return new Run(null, result, classifications.Calls, engine.Calls.Count);
        }
        catch (Exception ex)
        {
            return new Run(ex, null, classifications.Calls, engine.Calls.Count);
        }
    }

    /// <summary>A complete timeline answer whose norm result holds one 7.4 h NORMAL_HOURS line on 2 June.</summary>
    private static HttpResponseMessage OneLine(string marker)
    {
        object Row(string ruleId, object[] items) => new { ruleId, employeeId = "EMP", success = true, lineItems = items };
        var body = new
        {
            results = new[]
            {
                Row("OVERTIME_CALC", Array.Empty<object>()),
                Row("NORM_CHECK_37H", new object[] { new { timeType = "NORMAL_HOURS", hours = 7.4m, rate = 1.0m, date = "2026-06-02" } }),
                Row("FLEX_BALANCE", Array.Empty<object>()),
            },
            flex = new
            {
                ruleId = "FLEX_BALANCE", employeeId = "EMP", success = true, lineItems = Array.Empty<object>(),
                previousBalance = 0m, newBalance = 0m, delta = 0m, workedHours = 0m, absenceNormCredits = 0m,
                effectiveNorm = 0m, excessForPayout = 0m,
            },
            evaluationModel = marker,
        };
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
        };
    }

    private sealed class CountingClassifications : IRuleClassificationProvider
    {
        public int Calls { get; private set; }

        public IReadOnlyList<RuleClassification> GetClassifications()
        {
            Calls++;
            return RuleSet;
        }
    }

    private sealed class FixedStore : ISegmentManifestStore
    {
        private readonly SegmentManifest _manifest;
        public FixedStore(SegmentManifest manifest) => _manifest = manifest;

        public Task PersistAsync(
            SegmentManifestCreated manifestEvent, SegmentManifest manifest, PeriodCalculationCompleted legacyEvent,
            CancellationToken ct = default) => throw new InvalidOperationException("a replay never persists");

        public Task<SegmentManifest?> TryLoadAsync(Guid manifestId, CancellationToken ct = default)
            => Task.FromResult<SegmentManifest?>(manifestId == _manifest.ManifestId ? _manifest : null);
    }
}
