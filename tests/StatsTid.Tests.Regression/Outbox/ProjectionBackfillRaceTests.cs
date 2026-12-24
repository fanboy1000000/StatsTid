using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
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

        var log = new CapturingProvider();
        await using var factory = new StatsTidWebApplicationFactory(Fx.ConnectionString, withoutLeaverJob: true);
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureTestServices(
            s => s.AddSingleton<ILoggerProvider>(log)));
        using var client = host.CreateClient(); // the Backend starts, and runs the rebuild

        var errors = log.Errors
            .Where(e => e.Category.EndsWith(".ProjectionBackfillService", StringComparison.Ordinal)
                        && e.Message.Contains(removal.EventId.ToString(), StringComparison.OrdinalIgnoreCase))
            .ToList();
        var line = Assert.Single(errors).Message;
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

    private sealed class CapturingProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<(string Category, string Message)> _errors = new();
        public IEnumerable<(string Category, string Message)> Errors => _errors.ToArray();
        public ILogger CreateLogger(string categoryName) => new Capture(categoryName, _errors);
        public void Dispose() { }

        private sealed class Capture(string category, ConcurrentQueue<(string, string)> errors) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (logLevel == LogLevel.Error)
                    errors.Enqueue((category, formatter(state, exception)));
            }
        }
    }
}
