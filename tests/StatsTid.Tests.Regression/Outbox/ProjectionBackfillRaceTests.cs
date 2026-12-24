using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json.Nodes;
using Npgsql;
using NpgsqlTypes;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.SharedKernel.Events;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Skema;

namespace StatsTid.Tests.Regression.Outbox;

/// <summary>
/// S157 / TASK-15702 (QUAL-274), criteria 5 and 6 of REF and an event in both sources. GATE: they need
/// <c>BetweenReads</c>, <c>FromOutbox</c> and <c>Unreadable</c> (PLAN-s157 K4).
///
/// <para>Every fact has its own database, because the rebuild and its counters cover every employee.</para>
/// </summary>
public abstract class ProjectionBackfillGateBase : SkemaCellClearTestBase, IAsyncLifetime
{
    protected ProjectionBackfillGateBase() : base(new SkemaCellClearFixture()) { }

    public Task InitializeAsync() => Fx.InitializeAsync();

    public Task DisposeAsync() => Fx.DisposeAsync();

    protected Task StopPublisherAsync() =>
        Fx.Host.Services.GetServices<IHostedService>().OfType<OutboxPublisher>().Single().StopAsync(CancellationToken.None);

    protected async Task WipeAsync(string emp)
    {
        await ExecAsync("DELETE FROM absences_projection WHERE employee_id = @e", ("e", emp));
        await ExecAsync("DELETE FROM time_entries_projection WHERE employee_id = @e", ("e", emp));
        await ExecAsync("DELETE FROM work_time_projection WHERE employee_id = @e", ("e", emp));
    }

    /// <summary>What the publisher does to one row, in one transaction: copy it into the log and, when
    /// <paramref name="markPublished"/>, mark it published. SQL, so that exactly this row moves.</summary>
    protected async Task CopyToLogAsync(long outboxId, bool markPublished)
    {
        await ExecAsync(
            """
            INSERT INTO event_streams (stream_id) SELECT stream_id FROM outbox_events WHERE outbox_id = @id
            ON CONFLICT (stream_id) DO NOTHING
            """, ("id", outboxId));
        await ExecAsync(
            """
            WITH copied AS (
                INSERT INTO events (event_id, stream_id, stream_version, event_type, data, occurred_at)
                SELECT o.event_id, o.stream_id,
                       (SELECT COALESCE(MAX(stream_version), 0) + 1 FROM events e WHERE e.stream_id = o.stream_id),
                       o.event_type, o.event_payload, o.created_at
                FROM outbox_events o WHERE o.outbox_id = @id
                RETURNING stream_version)
            UPDATE outbox_events SET published_at = NOW(), stream_version = copied.stream_version
            FROM copied WHERE outbox_id = @id AND @mark
            """, ("id", outboxId), ("mark", markPublished));
    }

    protected async Task<(string Employee, long OutboxId)> OneUnpublishedEntryAsync()
    {
        var emp = await SeedEmployeeAsync();
        await StopPublisherAsync();
        await SaveOkAsync(emp, Save(entries: new[] { (Tue9, "PRJ-1", 8.0m) }), "register");
        var row = Assert.Single(await OutboxAsync(emp, "TimeEntryRegistered"));
        Assert.False(row.Published, "precondition: the registration is unpublished");
        await WipeAsync(emp);
        return (emp, row.OutboxId);
    }

    protected static ProjectionBackfillService Service(DbConnectionFactory db) =>
        new(db, NullLogger<ProjectionBackfillService>.Instance);
}

[Trait("Category", "Docker")]
public sealed class ProjectionBackfillRaceTests : ProjectionBackfillGateBase
{
    /// <summary>
    /// Criterion 6, hours. The rebuild is stopped between its two reads, the publisher's work on the row is done and
    /// committed, and the rebuild goes on: the row is there once. Because both reads are one snapshot, the rebuild still
    /// sees the row as unpublished (<c>FromOutbox</c> 1).
    ///
    /// <para>GATE. Red conditions, by mutation M4 (the second read runs outside the snapshot): the row is in neither read,
    /// so <c>Assert.Single() Failure: The collection was empty</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "GATE")]
    public async Task RowPublishedBetweenTheReads_IsStillRebuiltOnce()
    {
        var (emp, outboxId) = await OneUnpublishedEntryAsync();
        var service = Service(Fx.Db);
        var paused = 0;
        service.BetweenReads = async _ =>
        {
            paused++;
            await CopyToLogAsync(outboxId, markPublished: true);
        };

        var result = await service.RunAsync();

        Assert.Equal(1, paused);
        Assert.Equal(8m, Assert.Single(await EntriesAsync(emp)).Hours);
        Assert.Equal((1, 1), (result.InsertedTime, result.FromOutbox));
    }

    /// <summary>
    /// An event already in the log while its outbox row is unpublished is read once, from the log.
    ///
    /// <para>GATE. Red conditions, by mutation M4a (rows already in the event log are not excluded):
    /// <c>FromOutbox</c> Expected: 0, Actual: 1.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "GATE")]
    public async Task EventInBothSources_IsReadFromTheLogOnly()
    {
        var (emp, outboxId) = await OneUnpublishedEntryAsync();
        await CopyToLogAsync(outboxId, markPublished: false);
        Assert.False(Assert.Single(await OutboxAsync(emp, "TimeEntryRegistered")).Published);

        var result = await Service(Fx.Db).RunAsync();

        Assert.Equal(0, result.FromOutbox);
        Assert.Equal((1, 0), (result.InsertedTime, result.ConflictsTime));
        Assert.Equal(8m, Assert.Single(await EntriesAsync(emp)).Hours);
    }
}

/// <summary>Criterion 5: a removal the rebuild cannot read.</summary>
[Trait("Category", "Docker")]
public sealed class ProjectionBackfillUnreadableTests : ProjectionBackfillGateBase
{
    /// <summary>
    /// A project cell of 8 hours is registered (published) and removed. The removal's content is then made valid JSON of
    /// the wrong shape (a number where the project code is a string, the id of the retired event missing), with person and
    /// date still readable; once while it is unpublished, once when it is in the log. From empty tables: the Backend
    /// starts, one Error line names the event, the person and the date, <c>Unreadable</c> is 1, the cell shows the 8 hours
    /// of the registration (the removal could not be applied), and the tool ends with 4 (0 before the damage).
    ///
    /// <para>GATE. Red conditions, by mutation M5 (an unreadable row skipped without being counted): <c>Unreadable</c>
    /// Expected: 1, Actual: 0, and the tool ends 0 instead of 4.</para>
    /// </summary>
    [Theory]
    [Trait("S157", "GATE")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnreadableRemoval_StartsLogsCountsAndFailsTheTool(bool removalIsPublished)
    {
        var emp = await SeedEmployeeAsync();
        await SaveOkAsync(emp, Save(entries: new[] { (Tue9, "PRJ-1", 8.0m) }), "register");
        if (!removalIsPublished)
        {
            await WaitUntilPublishedAsync(emp);
            await StopPublisherAsync();
        }
        await SaveOkAsync(emp, Save(clearEntries: new[] { (Tue9, "PRJ-1") }), "remove");
        if (removalIsPublished)
        {
            await WaitUntilPublishedAsync(emp);
            await StopPublisherAsync();
        }
        var removal = Assert.Single(await OutboxAsync(emp, "TimeEntryCleared"));
        Assert.Equal(removalIsPublished, removal.Published);
        await WipeAsync(emp);
        Assert.Equal(0, await RunToolAsync()); // control: the tool succeeds while everything can be read
        await WipeAsync(emp);

        var damaged = $$"""{"employeeId":"{{emp}}","date":"{{D(Tue9)}}","taskId":5}""";
        await ExecAsync("UPDATE outbox_events SET event_payload = @p::jsonb WHERE event_id = @id",
            ("p", damaged), ("id", removal.EventId));
        await ExecAsync("UPDATE events SET data = @p::jsonb WHERE event_id = @id",
            ("p", damaged), ("id", removal.EventId));

        var log = new RebuildLog();
        await using var factory = new StatsTidWebApplicationFactory(Fx.ConnectionString, withoutLeaverJob: true);
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureTestServices(
            s => s.AddSingleton<ILoggerProvider>(log)));
        using var client = host.CreateClient(); // the Backend starts, and runs the rebuild

        var line = Assert.Single(log.ErrorsNaming("ProjectionBackfillService", removal.EventId)).Message;
        Assert.Contains(emp, line);
        Assert.True(
            new[] { "2026-06-09", "09-06-2026", "09.06.2026", "06/09/2026" }.Any(line.Contains),
            $"the Error line does not name the date 9 June 2026: {line}");

        Assert.Equal(8m, Assert.Single(await EntriesAsync(emp)).Hours);
        var month = await MonthAsync(emp);
        Assert.Equal(8m, Assert.Single(month.GetProperty("entries").EnumerateArray()).GetProperty("hours").GetDecimal());

        await WipeAsync(emp);
        var result = await Service(Fx.Db).RunAsync();
        Assert.Equal(1, result.Unreadable);
        Assert.Equal(8m, Assert.Single(await EntriesAsync(emp)).Hours);
        Assert.Equal(4, await RunToolAsync());
    }

    private async Task WaitUntilPublishedAsync(string emp)
    {
        var sw = Stopwatch.StartNew();
        while (await ScalarLongAsync(
                   "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @s AND published_at IS NULL", ("s", $"employee-{emp}")) > 0)
        {
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(30), $"the outbox of employee-{emp} did not drain within 30s");
            await Task.Delay(100);
        }
    }

    /// <summary>Runs <c>tools/ProjectionBackfill</c> (copied beside the tests by the project reference) and returns its
    /// exit code.</summary>
    private async Task<int> RunToolAsync()
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[]
                 {
                     Path.Combine(AppContext.BaseDirectory, "StatsTid.Tools.ProjectionBackfill.dll"),
                     "--connection", Fx.ConnectionString, "--target", "time_absences",
                 })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("the backfill tool did not end within 120s");
        }
        await Task.WhenAll(output, error);
        // 0 and 4 are the only codes a run that got as far as the rebuild may end with; show the output otherwise.
        Assert.True(process.ExitCode is 0 or 4, $"the tool ended with {process.ExitCode}: {await output}{await error}");
        return process.ExitCode;
    }

    // ── Rulings 86 and 89: damaged events ──

    /// <summary>A vacation day booked (1 day), revalued to 2 in the log, then one more, unpublished revaluation whose
    /// content is <paramref name="damage"/>d; the read tables emptied. Returns the damaged event's id.</summary>
    private async Task<(string Employee, Guid Damaged)> RevaluedThenDamagedAsync(Action<JsonObject> damage)
    {
        var emp = await SeedEmployeeAsync();
        await SaveOkAsync(emp, Save(absences: new[] { (Mon8, "VACATION", 7.4m) }), "book a vacation day");
        await WaitUntilPublishedAsync(emp);
        await StopPublisherAsync();
        var absence = Assert.Single(await AbsencesAsync(emp));
        Assert.Equal(1m, absence.Feriedage);
        var good = Revaluation(emp, absence.EventId, 2m);
        await CopyToLogAsync(await EnqueueRawAsync(emp, good.EventId, good.EventType, EventSerializer.Serialize(good)), markPublished: true);

        var next = Revaluation(emp, absence.EventId, 3m);
        var content = JsonNode.Parse(EventSerializer.Serialize(next))!.AsObject();
        damage(content["replacements"]![0]!.AsObject());
        await EnqueueRawAsync(emp, next.EventId, next.EventType, content.ToJsonString());
        await WipeAsync(emp);
        return (emp, next.EventId);
    }

    private static EntitlementBalanceRevalued Revaluation(string emp, Guid absenceEventId, decimal feriedage) => new()
    {
        EmployeeId = emp,
        EntitlementType = "VACATION",
        EntitlementYear = 2025,
        Replacements = new[] { new AbsenceFeriedageReplacement(absenceEventId, feriedage) },
        UsedDelta = 1m,
        TriggeringProfileEventId = Guid.NewGuid(),
    };

    /// <summary>An unpublished Backend outbox row with exactly this content. Returns its outbox id.</summary>
    private async Task<long> EnqueueRawAsync(string emp, Guid eventId, string type, string content)
    {
        await using var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO outbox_events (service_id, stream_id, event_id, event_type, event_payload)
            VALUES ('backend-api', @s, @id, @t, @p::jsonb) RETURNING outbox_id
            """, conn);
        cmd.Parameters.AddWithValue("s", $"employee-{emp}");
        cmd.Parameters.AddWithValue("id", eventId);
        cmd.Parameters.AddWithValue("t", type);
        cmd.Parameters.AddWithValue("p", NpgsqlDbType.Text, content);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync());
    }

    /// <summary>
    /// Ruling 86 (1). A replacement that has lost its number, or its target, is unreadable: skipped, counted and named,
    /// and the 2 days of the revaluation before it stand.
    ///
    /// <para>RED on 33e70612. Red conditions: without the number the missing member reads as 0 and is applied
    /// (days Expected: 2, Actual: 0); without the target the event is applied to no row and not counted
    /// (<c>Unreadable</c> Expected: 1, Actual: 0).</para>
    /// </summary>
    [Theory]
    [Trait("S157", "RED")]
    [InlineData("newFeriedage")]
    [InlineData("absenceEventId")]
    public async Task ReplacementMissingAMember_IsSkippedCountedAndNamed(string missing)
    {
        var (emp, damaged) = await RevaluedThenDamagedAsync(replacement => Assert.True(replacement.Remove(missing)));
        var log = new RebuildLog();

        var result = await log.HoursService(Fx.Db).RunAsync();

        Assert.Equal(2m, Assert.Single(await AbsencesAsync(emp)).Feriedage);
        Assert.Equal(1, result.Unreadable);
        Assert.Single(log.ErrorsNaming("ProjectionBackfillService", damaged));
    }

    /// <summary>
    /// Ruling 90. One good replacement (3 days) and, after it, one without its number: the revaluation is skipped as a
    /// whole and counted once, and the 2 days of the revaluation before it stand.
    ///
    /// <para>RED on 9a90254c. Red conditions: the damaged one is read as 0 and applied (days Expected: 2, Actual: 0); by
    /// mutation, only the damaged one is left out (Expected: 2, Actual: 3).</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task OneGoodAndOneDamagedReplacement_NeitherIsApplied()
    {
        var (emp, damaged) = await RevaluedThenDamagedAsync(good => good.Parent!.AsArray().Add(
            (JsonNode)new JsonObject { ["absenceEventId"] = good["absenceEventId"]!.DeepClone() }));
        var log = new RebuildLog();

        var result = await log.HoursService(Fx.Db).RunAsync();

        Assert.Equal(2m, Assert.Single(await AbsencesAsync(emp)).Feriedage);
        Assert.Equal(1, result.Unreadable);
        Assert.Single(log.ErrorsNaming("ProjectionBackfillService", damaged));
    }

    /// <summary>
    /// Ruling 86 (1), the other side: an explicit 0 is a value, and is applied.
    ///
    /// <para>GUARD. Red conditions, by mutation: a replacement is treated as unreadable when its number is 0
    /// (the missing-member check written on the value): days Expected: 0, Actual: 2.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "GUARD")]
    public async Task ReplacementWithAnExplicitZero_IsApplied()
    {
        var (emp, _) = await RevaluedThenDamagedAsync(replacement => replacement["newFeriedage"] = 0);

        var result = await Service(Fx.Db).RunAsync();

        Assert.Equal(0m, Assert.Single(await AbsencesAsync(emp)).Feriedage);
        Assert.Equal(0, result.Unreadable);
    }

    /// <summary>
    /// Ruling 86 (2). An unreadable event whose content is also nested deeper than the reader's limit of 64: the rebuild
    /// ends, counts it, names its id and says "unknown" for person and date; the readable row beside it is rebuilt.
    ///
    /// <para>RED on 33e70612. Red conditions: naming the event parses the content again and throws
    /// <c>JsonReaderException</c> ("maximum configured depth of 64"), so <c>RunAsync</c> fails.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task ContentNestedPastTheReadersLimit_IsCountedAndNamed()
    {
        var (emp, _) = await OneUnpublishedEntryAsync();
        var damaged = Guid.NewGuid();
        await EnqueueRawAsync(emp, damaged, "TimeEntryCleared",
            "{\"deep\":" + new string('[', 100) + new string(']', 100) + "}");
        var log = new RebuildLog();

        var result = await log.HoursService(Fx.Db).RunAsync();

        Assert.Equal(1, result.Unreadable);
        var line = Assert.Single(log.ErrorsNaming("ProjectionBackfillService", damaged)).Message;
        Assert.Equal(2, line.Split("unknown").Length - 1);
        Assert.Equal(8m, Assert.Single(await EntriesAsync(emp)).Hours);
    }

    /// <summary>
    /// Rulings 86 (3) and 89 N5. The Error entry holds nothing of the content, and carries no exception object (which
    /// would take its own messages and paths into the log).
    ///
    /// <para>RED on 33e70612. Red conditions: the exception is passed to the logger:
    /// <c>Assert.Null() Failure</c>, the value is a <c>JsonException</c>.</para>
    /// </summary>
    [Theory]
    [Trait("S157", "RED")]
    [InlineData("\"date\":\"2026-06-09\",\"taskId\":{\"S157MARKER\":\"S157MARKER\"}")]
    [InlineData("\"date\":\"S157MARKER\",\"taskId\":\"PRJ-1\"")] // a damaged date: "unknown", never the text itself
    public async Task ErrorEntryForDamagedContent_HoldsNoneOfItAndNoException(string members)
    {
        const string marker = "S157MARKER";
        var (emp, _) = await OneUnpublishedEntryAsync();
        var damaged = Guid.NewGuid();
        await EnqueueRawAsync(emp, damaged, "TimeEntryCleared",
            $$"""{"employeeId":"{{emp}}",{{members}}}""");
        var log = new RebuildLog();

        await log.HoursService(Fx.Db).RunAsync();

        var entry = Assert.Single(log.ErrorsNaming("ProjectionBackfillService", damaged));
        Assert.DoesNotContain(marker, entry.Everything);
        Assert.Null(entry.Exception);
    }
}

/// <summary>Keeps every Error entry whole: message, structured values and the exception.</summary>
internal sealed class RebuildLog : ILoggerProvider
{
    internal sealed record Entry(string Category, string Message, Exception? Exception, string Values)
    {
        public string Everything => $"{Message}\n{Values}\n{Exception}";
    }

    private readonly ConcurrentQueue<Entry> _errors = new();

    public ProjectionBackfillService HoursService(DbConnectionFactory db) =>
        new(db, new Logger<ProjectionBackfillService>(new LoggerFactory(new ILoggerProvider[] { this })));

    public Entry[] ErrorsNaming(string service, Guid eventId) => _errors
        .Where(e => e.Category.EndsWith("." + service, StringComparison.Ordinal)
                    && e.Message.Contains(eventId.ToString(), StringComparison.OrdinalIgnoreCase))
        .ToArray();

    public ILogger CreateLogger(string categoryName) => new Capture(categoryName, _errors);
    public void Dispose() { }

    private sealed class Capture(string category, ConcurrentQueue<Entry> errors) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel < LogLevel.Error) return;
            var values = state is IEnumerable<KeyValuePair<string, object?>> pairs
                ? string.Join("; ", pairs.Select(p => $"{p.Key}={p.Value}"))
                : state?.ToString() ?? "";
            errors.Enqueue(new Entry(category, formatter(state, exception), exception, values));
        }
    }
}
