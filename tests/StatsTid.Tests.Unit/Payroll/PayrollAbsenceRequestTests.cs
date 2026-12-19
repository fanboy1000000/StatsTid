using System.Text.Json;
using StatsTid.SharedKernel.Models;
using static StatsTid.Tests.Unit.Payroll.EmploymentWindowPcsFixture;

namespace StatsTid.Tests.Unit.Payroll;

/// <summary>
/// S150 / TASK-15002-T (QUAL-284; r3.1 P-2, P-3; ruling R-D1) — what payroll puts on the absence call, and what it
/// keeps of the engine's clip list. Locally runnable (no DB, no Docker); the engine is the recording stub.
///
/// <para>
/// <b>Plain language.</b> Payroll pays each absence the hours its day allows, and the engine can only work that
/// out if payroll hands it the day's agreement configuration and the days' worked hours. So payroll's absence
/// request must always carry both members, even for a month with no work at all, where the entries are an empty
/// list. The engine then names the absences it had to cut, and payroll must keep that list on its result.
/// A request that carries neither member is refused by the engine with the fixed 400 ("An agreement configuration is required."); payroll never sends one.
/// </para>
///
/// <para>
/// <b>Kind: N</b> (names <c>PeriodCalculationResult.ClippedAbsences</c>, a member S150 creates; the request facts fail
/// on master too, which sent neither member). Red conditions: payroll's absence call drops <c>config</c> or
/// <c>entries</c>, or writes the configuration's enum as a string (the engine's binder refuses it); the result drops
/// the engine's list, or keeps an empty one. The plan's M-list has none of these; the proof is the extra mutations
/// named in the TASK-15002-T report.
/// </para>
/// </summary>
public sealed class PayrollAbsenceRequestTests
{
    private const string EmployeeId = "EMP-S150-ABSREQ";

    private static JsonElement AbsenceRequest(RecordingRuleEngine engine)
    {
        var call = Assert.Single(engine.Calls, c => c.Path.EndsWith("/evaluate-absence", StringComparison.Ordinal));
        return JsonDocument.Parse(call.Body!).RootElement.Clone();
    }

    /// <summary>
    /// March 2026 for an HK full-timer with 7.4 h on each of its 22 weekdays: the one absence call carries the
    /// segment's <c>config</c> (HK's 37-hour week, the enum as a number, ruling 15) and its <c>entries</c> (the 22
    /// weekdays, in date order).
    /// </summary>
    [Fact]
    public async Task AbsenceCall_CarriesTheSegmentsConfigAndEntries()
    {
        var plan = Plan(EmployeeId, Mar01, Mar31, windows: null);
        var engine = new RecordingRuleEngine();
        var pcs = BuildPcs(engine, hoursReader: WeekdayHours(EmployeeId, Mar01, Mar31));

        var outcome = await pcs.CalculateWithOutcomeAsync(plan, Profile(EmployeeId));
        Assert.True(outcome.Result.Success, outcome.Result.ErrorMessage);

        var request = AbsenceRequest(engine);
        var config = request.GetProperty("config");
        Assert.Equal(37m, config.GetProperty("weeklyNormHours").GetDecimal());
        Assert.Equal(JsonValueKind.Number, config.GetProperty("normModel").ValueKind);

        var entries = request.GetProperty("entries").EnumerateArray().ToList();
        var weekdays = Enumerable.Range(0, 31).Select(i => Mar01.AddDays(i))
            .Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)).ToList();
        Assert.Equal(22, weekdays.Count);
        Assert.Equal(weekdays, entries.Select(e => DateOnly.Parse(e.GetProperty("date").GetString()!)).ToList());
        Assert.All(entries, e => Assert.Equal(7.4m, e.GetProperty("hours").GetDecimal()));
    }

    /// <summary>
    /// A month with no recorded work still sends both members: <c>config</c> present and <c>entries</c> an empty
    /// list, never omitted (a half request is refused by the engine, and so is a request without either, with
    /// the fixed 400 "An agreement configuration is required."; payroll must never produce one).
    /// </summary>
    [Fact]
    public async Task AbsenceCall_MonthWithNoWork_StillSendsConfigAndAnEmptyEntriesList()
    {
        var plan = Plan(EmployeeId, Mar01, Mar31, windows: null);
        var engine = new RecordingRuleEngine();
        var pcs = BuildPcs(engine);

        var outcome = await pcs.CalculateWithOutcomeAsync(plan, Profile(EmployeeId));
        Assert.True(outcome.Result.Success, outcome.Result.ErrorMessage);

        var request = AbsenceRequest(engine);
        Assert.Equal(JsonValueKind.Object, request.GetProperty("config").ValueKind);
        var entries = request.GetProperty("entries");
        Assert.Equal(JsonValueKind.Array, entries.ValueKind);
        Assert.Equal(0, entries.GetArrayLength());
    }

    /// <summary>
    /// The engine's timeline answer names one absence it cut (stored 7.4, credited 0): the result carries exactly
    /// that row. The expected values are the stub's own literals (3 March 2026, VACATION).
    /// </summary>
    [Fact]
    public async Task ClipListOnTheTimelineAnswer_ReachesTheResult()
    {
        var plan = Plan(EmployeeId, Mar01, Mar31, windows: null);
        var engine = new RecordingRuleEngine(call =>
            call.Path.EndsWith(RecordingRuleEngine.TimelinePath, StringComparison.Ordinal)
                ? RecordingRuleEngine.TimelineSuccess(clippedAbsences: new[]
                {
                    new { date = "2026-03-03", absenceType = "VACATION", stored = 7.4m, credited = 0m },
                })
                : RecordingRuleEngine.AllSucceedWithNoLineItems(call));
        var pcs = BuildPcs(engine, hoursReader: WeekdayHours(EmployeeId, Mar01, Mar31));

        var outcome = await pcs.CalculateWithOutcomeAsync(plan, Profile(EmployeeId));

        Assert.True(outcome.Result.Success, outcome.Result.ErrorMessage);
        var clipped = Assert.Single(outcome.Result.ClippedAbsences!);
        Assert.Equal(new DateOnly(2026, 3, 3), clipped.Date);
        Assert.Equal("VACATION", clipped.AbsenceType);
        Assert.Equal(7.4m, clipped.Stored);
        Assert.Equal(0m, clipped.Credited);
    }

    /// <summary>
    /// P-3: the list is omitted when empty. An engine answer with no list, and one with an empty list, both leave
    /// the result's <c>ClippedAbsences</c> null, and so absent from its JSON.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NoClips_TheResultCarriesNoList_AbsentFromItsJson(bool engineSendsAnEmptyList)
    {
        var plan = Plan(EmployeeId, Mar01, Mar31, windows: null);
        var engine = new RecordingRuleEngine(call =>
            call.Path.EndsWith(RecordingRuleEngine.TimelinePath, StringComparison.Ordinal)
                ? RecordingRuleEngine.TimelineSuccess(clippedAbsences: engineSendsAnEmptyList ? Array.Empty<object>() : null)
                : RecordingRuleEngine.AllSucceedWithNoLineItems(call));
        var pcs = BuildPcs(engine, hoursReader: WeekdayHours(EmployeeId, Mar01, Mar31));

        var outcome = await pcs.CalculateWithOutcomeAsync(plan, Profile(EmployeeId));

        Assert.True(outcome.Result.Success, outcome.Result.ErrorMessage);
        Assert.Null(outcome.Result.ClippedAbsences);
        var json = JsonSerializer.Serialize(outcome.Result, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.DoesNotContain("clippedAbsences", json);
    }

    /// <summary>
    /// A month split in two (a profile change on 16 March) with a 37-hour week before the 16th and a 32-hour week
    /// from it: each segment's absence call carries ITS OWN piece's config and entries, so the first call has 37 h and
    /// exactly the entries before the 16th, the second 32 h and exactly the entries from the 16th. Kind N (the new members
    /// on the call). Red conditions: a mutation sending the first segment's config to every absence call (the second call
    /// then says 37); <c>15006/L-4</c> (<c>PeriodCalculationService.CallAbsenceRuleAsync</c> sends only the first entry of its segment).
    /// </summary>
    [Fact]
    public async Task SplitMonth_EachAbsenceCallCarriesItsOwnSegmentsConfigAndEntries()
    {
        var change = new DateOnly(2026, 3, 16);
        var plan = Plan(EmployeeId, Mar01, Mar31, windows: null, profileChangeDates: new[] { change });
        Assert.Equal(2, plan.Segments.Count);
        var engine = new RecordingRuleEngine();
        var pcs = BuildPcs(engine, hoursReader: WeekdayHours(EmployeeId, Mar01, Mar31),
            profileResolver: new CountingProfileResolver(), configLookup: new NormByDateLookup(change, 32m));

        var outcome = await pcs.CalculateWithOutcomeAsync(plan, Profile(EmployeeId));
        Assert.True(outcome.Result.Success, outcome.Result.ErrorMessage);

        var calls = engine.Calls.Where(c => c.Path.EndsWith("/evaluate-absence", StringComparison.Ordinal))
            .OrderBy(c => c.PeriodStart).ToList();
        Assert.Equal(2, calls.Count);
        (decimal Norm, List<(DateOnly Date, decimal Hours)> Entries) Read(RecordingRuleEngine.Call c)
        {
            var root = JsonDocument.Parse(c.Body!).RootElement;
            return (root.GetProperty("config").GetProperty("weeklyNormHours").GetDecimal(),
                root.GetProperty("entries").EnumerateArray()
                    .Select(e => (DateOnly.Parse(e.GetProperty("date").GetString()!), e.GetProperty("hours").GetDecimal())).ToList());
        }
        var first = Read(calls[0]);
        var second = Read(calls[1]);
        Assert.Equal(37m, first.Norm);
        Assert.Equal(32m, second.Norm);

        // Each call carries exactly its own segment's entries, as the fixture seeds them (7.4 h on every weekday):
        // 2-6 and 9-13 March before the split (10 days), 16-20, 23-27 and 30-31 March from it (12 days).
        // A call that sends only the first entry of its segment, or any entry of the other segment, fails here.
        var expectedFirst = Weekdays(Mar01, change.AddDays(-1)).Select(d => (d, 7.4m)).ToList();
        var expectedSecond = Weekdays(change, Mar31).Select(d => (d, 7.4m)).ToList();
        Assert.Equal(10, expectedFirst.Count);
        Assert.Equal(12, expectedSecond.Count);
        Assert.Equal(expectedFirst, first.Entries);
        Assert.Equal(expectedSecond, second.Entries);
    }

    private static List<DateOnly> Weekdays(DateOnly from, DateOnly to) =>
        Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(i => from.AddDays(i))
            .Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)).ToList();

    private sealed class NormByDateLookup : StatsTid.Infrastructure.IAgreementConfigLookup
    {
        private readonly DateOnly _from;
        private readonly decimal _norm;
        public NormByDateLookup(DateOnly from, decimal norm) { _from = from; _norm = norm; }

        public Task<AgreementRuleConfig> ResolveAsync(
            string orgId, string agreementCode, string okVersion, string? position, DateOnly asOf, CancellationToken ct = default)
        {
            var config = StatsTid.Tests.Shared.EngineConfigRequests.Config(agreementCode, okVersion, position);
            return Task.FromResult(asOf >= _from
                ? StatsTid.Tests.Shared.EngineConfigRequests.With(config, nameof(AgreementRuleConfig.WeeklyNormHours), _norm)
                : config);
        }

        public Task<AgreementRuleConfig> ResolveCentralAsync(
            string agreementCode, string okVersion, DateOnly asOf, CancellationToken ct = default) =>
            ResolveAsync("", agreementCode, okVersion, null, asOf, ct);
    }
}
