using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using NpgsqlTypes;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.SharedKernel.Events;
using StatsTid.Tests.Regression.Skema;

namespace StatsTid.Tests.Regression.Outbox;

/// <summary>
/// S157 / TASK-15702 (QUAL-274), criteria 1 to 4 of REF. A save stores its event in the outbox; the publisher copies it
/// into the event log afterwards. A rebuild of Skema's read tables must therefore read both: the event log, and the
/// outbox rows that are not published yet (stuck rows included), the latter replayed last (PLAN-s157 K4).
///
/// <para>Real Skema saves on the real host; the publisher is the host's own, stopped and started through the service
/// provider; the rebuild is <see cref="ProjectionBackfillService.RunAsync"/>, as the Backend start calls it. One
/// database for the class: each fact has its own employee. Dates are weekdays of June 2026.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class ProjectionBackfillUnpublishedTests : SkemaCellClearTestBase, IClassFixture<SkemaCellClearFixture>
{
    public ProjectionBackfillUnpublishedTests(SkemaCellClearFixture fx) : base(fx) { }

    private OutboxPublisher Publisher() =>
        Fx.Host.Services.GetServices<IHostedService>().OfType<OutboxPublisher>().Single();

    private Task StopPublisherAsync() => Publisher().StopAsync(CancellationToken.None);

    private async Task RestartPublisherAsync()
    {
        await Publisher().StopAsync(CancellationToken.None);
        await Publisher().StartAsync(CancellationToken.None);
    }

    private async Task DrainAsync(string emp)
    {
        await RestartPublisherAsync();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (await ScalarLongAsync(
                   "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @s AND published_at IS NULL", ("s", $"employee-{emp}")) > 0)
        {
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(30), $"the outbox of employee-{emp} did not drain within 30s");
            await Task.Delay(100);
        }
    }

    private Task<ProjectionBackfillResult> RebuildAsync() =>
        new ProjectionBackfillService(Fx.Db, NullLogger<ProjectionBackfillService>.Instance).RunAsync();

    private async Task WipeAsync(string emp)
    {
        await ExecAsync("DELETE FROM absences_projection WHERE employee_id = @e", ("e", emp));
        await ExecAsync("DELETE FROM time_entries_projection WHERE employee_id = @e", ("e", emp));
        await ExecAsync("DELETE FROM work_time_projection WHERE employee_id = @e", ("e", emp));
    }

    private Task<long> UnpublishedAsync(string emp) => ScalarLongAsync(
        "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @s AND published_at IS NULL", ("s", $"employee-{emp}"));

    /// <summary>What the month GET shows, one line per value, so a failure names the cell and both figures.</summary>
    private async Task<string[]> ShownAsync(string emp)
    {
        var month = await MonthAsync(emp);
        var lines = new List<string>();
        foreach (var e in month.GetProperty("entries").EnumerateArray())
            lines.Add($"entry {e.GetProperty("date").GetString()} {e.GetProperty("projectCode").GetString()} {Number(e, "hours")}");
        foreach (var a in month.GetProperty("absences").EnumerateArray())
            lines.Add($"absence {a.GetProperty("date").GetString()} {a.GetProperty("absenceType").GetString()} {Number(a, "hours")}");
        foreach (var w in month.GetProperty("workTime").EnumerateArray())
            foreach (var i in w.GetProperty("intervals").EnumerateArray())
                lines.Add($"work {w.GetProperty("date").GetString()} {i.GetProperty("start").GetString()}-{i.GetProperty("end").GetString()}");
        return lines.OrderBy(l => l, StringComparer.Ordinal).ToArray();

        static string Number(JsonElement row, string name) =>
            row.GetProperty(name).GetDecimal().ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static object OneCell(string kind) => kind switch
    {
        "entry" => Save(entries: new[] { (Tue9, "PRJ-1", 8.0m) }),
        "absence" => Save(absences: new[] { (Mon8, "SICK_DAY", 7.4m) }),
        _ => Save(workTime: new[] { (Wed10, "08:00", "16:00") }),
    };

    private static object ClearOneCell(string kind) => kind switch
    {
        "entry" => Save(clearEntries: new[] { (Tue9, "PRJ-1") }),
        "absence" => Save(clearAbsences: new[] { (Mon8, "SICK_DAY") }),
        _ => Save(clearWorkTime: new[] { Wed10 }),
    };

    private static string CellLine(string kind) => kind switch
    {
        "entry" => "entry 2026-06-09 PRJ-1 8",
        "absence" => "absence 2026-06-08 SICK_DAY 7.4",
        _ => "work 2026-06-10 08:00-16:00",
    };

    /// <summary>
    /// Criterion 1, first half. A registration that is not published yet (8 hours on a project; also an absence day and a
    /// day of work time) is still in the month after the read tables are emptied and rebuilt.
    ///
    /// <para>RED. Red conditions: today the rebuild reads <c>events</c> only, so the month is empty:
    /// <c>Assert.Equal() Failure: Collections differ</c>, expected <c>["entry 2026-06-09 PRJ-1 8"]</c> (the absence and
    /// work-time line for the other cases), actual <c>[]</c>. Catches M1 (the outbox read is left out).</para>
    /// </summary>
    [Theory]
    [Trait("S157", "RED")]
    [InlineData("entry")]
    [InlineData("absence")]
    [InlineData("work")]
    public async Task UnpublishedRegistration_IsThereAfterARebuildFromEmpty(string kind)
    {
        var emp = await SeedEmployeeAsync();
        await StopPublisherAsync();
        await SaveOkAsync(emp, OneCell(kind), "register");
        Assert.Equal(1L, await UnpublishedAsync(emp));
        await WipeAsync(emp);

        await RebuildAsync();

        Assert.Equal(new[] { CellLine(kind) }, await ShownAsync(emp));
    }

    /// <summary>
    /// Criterion 1, second half. The registration is published, its removal is not: after emptying and rebuilding the cell
    /// stays empty.
    ///
    /// <para>RED. Red conditions: today only the published registration is replayed, so the removed cell comes back:
    /// <c>Assert.Equal() Failure</c>, expected <c>[]</c>, actual <c>["entry 2026-06-09 PRJ-1 8"]</c> (or the absence or
    /// work-time line). Catches M1, and M3 (outbox replayed first: the removal finds nothing and the registration
    /// follows it).</para>
    /// </summary>
    [Theory]
    [Trait("S157", "RED")]
    [InlineData("entry")]
    [InlineData("absence")]
    [InlineData("work")]
    public async Task UnpublishedRemoval_StaysRemovedAfterARebuildFromEmpty(string kind)
    {
        var emp = await SeedEmployeeAsync();
        await SaveOkAsync(emp, OneCell(kind), "register");
        await DrainAsync(emp);
        await StopPublisherAsync();
        await SaveOkAsync(emp, ClearOneCell(kind), "remove");
        Assert.Equal(1L, await UnpublishedAsync(emp));
        await WipeAsync(emp);

        await RebuildAsync();

        Assert.Equal(Array.Empty<string>(), await ShownAsync(emp));
    }

    /// <summary>
    /// Criterion 2. A stuck row (ten failed attempts, so the publisher never takes it) and a later row held back behind it
    /// are both rebuilt.
    ///
    /// <para>RED. Red conditions: today neither is in <c>events</c>, so the month is empty: <c>Assert.Equal() Failure:
    /// Collections differ</c>, expected the two entry lines, actual <c>[]</c>. Catches M2 (stuck rows left out: the
    /// 09-06 line is missing).</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task StuckRowAndTheRowBehindIt_AreBothRebuilt()
    {
        var emp = await SeedEmployeeAsync();
        await StopPublisherAsync();
        await SaveOkAsync(emp, Save(entries: new[] { (Tue9, "PRJ-1", 8.0m) }), "the row that sticks");
        await ExecAsync(
            "UPDATE outbox_events SET attempts = 10, last_error = 'test', last_attempt_at = NOW() WHERE stream_id = @s",
            ("s", $"employee-{emp}"));
        await SaveOkAsync(emp, Save(entries: new[] { (Wed10, "PRJ-1", 6.0m) }), "the row behind it");
        // The publisher runs and must leave both: the stream stops at its stuck head.
        await RestartPublisherAsync();
        await Task.Delay(1_500);
        await StopPublisherAsync();
        Assert.Equal(2L, await UnpublishedAsync(emp));
        await WipeAsync(emp);

        await RebuildAsync();

        Assert.Equal(new[] { "entry 2026-06-09 PRJ-1 8", "entry 2026-06-10 PRJ-1 6" }, await ShownAsync(emp));
    }

    /// <summary>
    /// Criterion 3. Tables not emptied: the vacation days of a row were revalued twice, the older value published and the
    /// newer one not. A rebuild (every Backend start runs one) leaves the newer value. The registration is a real save; the
    /// two revaluations and the value the live write would have left are put there by SQL, through the product's
    /// serializer, so that the two figures (1.5 and 2) differ from the registered 1.
    ///
    /// <para>RED. Red conditions: today the published revaluation is applied over the newer figure:
    /// <c>Assert.Equal() Failure: Values differ</c>, Expected: 2, Actual: 1.5. Catches M3 (the outbox rows replayed
    /// first: the older value is applied last).</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task NewerUnpublishedVacationDays_StandAfterARebuild()
    {
        var emp = await SeedEmployeeAsync();
        await SaveOkAsync(emp, Save(absences: new[] { (Mon8, "VACATION", 7.4m) }), "book a vacation day");
        await DrainAsync(emp);
        await StopPublisherAsync();
        var absence = Assert.Single(await AbsencesAsync(emp));
        Assert.Equal(1m, absence.Feriedage); // 7.4 h of a 7.4 h day

        await AppendRevaluationAsync(emp, absence.EventId, 1.5m, published: true);
        await AppendRevaluationAsync(emp, absence.EventId, 2m, published: false);
        await ExecAsync("UPDATE absences_projection SET feriedage = 2 WHERE event_id = @id", ("id", absence.EventId));

        await RebuildAsync();

        Assert.Equal(2m, Assert.Single(await AbsencesAsync(emp)).Feriedage);
    }

    private async Task AppendRevaluationAsync(string emp, Guid absenceEventId, decimal feriedage, bool published)
    {
        var evt = new EntitlementBalanceRevalued
        {
            EmployeeId = emp,
            EntitlementType = "VACATION",
            EntitlementYear = 2025,
            Replacements = new[] { new AbsenceFeriedageReplacement(absenceEventId, feriedage) },
            UsedDelta = 0.5m,
            TriggeringProfileEventId = Guid.NewGuid(),
        };
        var data = EventSerializer.Serialize(evt);
        await using var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using (var outbox = new NpgsqlCommand(
            """
            INSERT INTO outbox_events (service_id, stream_id, event_id, event_type, event_payload, published_at)
            VALUES ('backend-api', @s, @id, @t, @p::jsonb, CASE WHEN @published THEN NOW() END)
            """, conn, tx))
        {
            outbox.Parameters.AddWithValue("s", $"employee-{emp}");
            outbox.Parameters.AddWithValue("id", evt.EventId);
            outbox.Parameters.AddWithValue("t", evt.EventType);
            outbox.Parameters.AddWithValue("p", NpgsqlDbType.Text, data);
            outbox.Parameters.AddWithValue("published", published);
            await outbox.ExecuteNonQueryAsync();
        }
        if (published)
        {
            await using var log = new NpgsqlCommand(
                """
                INSERT INTO events (event_id, stream_id, stream_version, event_type, data, occurred_at)
                SELECT @id, @s, COALESCE(MAX(stream_version), 0) + 1, @t, @d::jsonb, NOW()
                FROM events WHERE stream_id = @s
                """, conn, tx);
            log.Parameters.AddWithValue("id", evt.EventId);
            log.Parameters.AddWithValue("s", $"employee-{emp}");
            log.Parameters.AddWithValue("t", evt.EventType);
            log.Parameters.AddWithValue("d", NpgsqlDbType.Text, data);
            await log.ExecuteNonQueryAsync();
        }
        await tx.CommitAsync();
    }

    /// <summary>
    /// Ruling 89 N4. A row rebuilt from the outbox carries the outbox row's <c>outbox_id</c> (the order later saves are
    /// judged by).
    ///
    /// <para>GUARD on 33e70612. Red conditions, by mutation: the unpublished read gives its rows no outbox id of their
    /// own (0, or the stream version): Expected: the outbox row's id, Actual: 0.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "GUARD")]
    public async Task RowRebuiltFromTheOutbox_HasTheOutboxRowsId()
    {
        var emp = await SeedEmployeeAsync();
        await StopPublisherAsync();
        await SaveOkAsync(emp, Save(
            entries: new[] { (Tue9, "PRJ-1", 8.0m) },
            absences: new[] { (Mon8, "SICK_DAY", 7.4m) },
            workTime: new[] { (Wed10, "08:00", "16:00") }), "register");
        var entry = Assert.Single(await OutboxAsync(emp, "TimeEntryRegistered"));
        var absence = Assert.Single(await OutboxAsync(emp, "AbsenceRegistered"));
        var work = Assert.Single(await OutboxAsync(emp, "WorkTimeRegistered"));
        await WipeAsync(emp);

        await RebuildAsync();

        Assert.Equal(entry.OutboxId, Assert.Single(await EntriesAsync(emp)).OutboxId);
        Assert.Equal(absence.OutboxId, Assert.Single(await AbsencesAsync(emp)).OutboxId);
        Assert.Equal(work.OutboxId, Assert.Single(await WorkAsync(emp)).OutboxId);
    }

    /// <summary>
    /// Criterion 4. A rebuild runs while rows are unpublished, the publisher then catches up, and a second rebuild changes
    /// no row: nothing is counted twice.
    ///
    /// <para>GUARD (passes today: the unpublished rows are not read, and the second run conflicts on every event id).
    /// Red conditions, by mutation: the replayed time-entry insert takes a fresh <c>event_id</c>
    /// (<c>Guid.NewGuid()</c>) instead of the event's, so it no longer conflicts and the second rebuild fails with 23505
    /// on <c>ux_time_entries_proj_current_skema_cell</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "GUARD")]
    public async Task SecondRebuildAfterThePublisherCaughtUp_ChangesNoRow()
    {
        var emp = await SeedEmployeeAsync();
        await StopPublisherAsync();
        await SaveOkAsync(emp, Save(
            entries: new[] { (Tue9, "PRJ-1", 8.0m) },
            absences: new[] { (Mon8, "SICK_DAY", 7.4m) },
            workTime: new[] { (Wed10, "08:00", "16:00") }), "register");
        Assert.Equal(3L, await UnpublishedAsync(emp));
        await RebuildAsync();
        await DrainAsync(emp);
        var (entries, absences, work) = (await EntriesAsync(emp), await AbsencesAsync(emp), await WorkAsync(emp));
        Assert.Equal(8m, Assert.Single(entries).Hours);
        Assert.Equal(7.4m, Assert.Single(absences).Hours);
        Assert.Equal("08:00-16:00", Assert.Single(work).Intervals);

        await RebuildAsync();

        Assert.Equal(entries, await EntriesAsync(emp));
        Assert.Equal(absences, await AbsencesAsync(emp));
        Assert.Equal(work, await WorkAsync(emp));
    }
}
