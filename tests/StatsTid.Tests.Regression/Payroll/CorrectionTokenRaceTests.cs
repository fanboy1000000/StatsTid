using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.Integrations.Payroll.Services;
using static StatsTid.Tests.Regression.Payroll.FlexLedgerHostFixture;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S153 / TASK-15313-T (P-6b, P-6c; contract C7) — the same request number used twice at once. Each ordering is forced:
/// the test holds the employee's ledger lock until both requests are seen waiting, or holds the second request inside its
/// rule-engine call while the first commits. No sleep decides an outcome. Docker-gated: CI-verified.
/// </summary>
[Trait("Category", "Docker")]
public sealed class CorrectionTokenRaceTests : IClassFixture<FlexLedgerHostFixture>
{
    private static readonly DateOnly Jun = new(2026, 6, 1);

    private readonly FlexLedgerHostFixture _fx;

    public CorrectionTokenRaceTests(FlexLedgerHostFixture fixture) => _fx = fixture;

    private Task<string> SeedCorrectableJuneAsync(string tag) => SeedCorrectableJuneAsync(_fx, tag);

    internal static async Task<string> SeedCorrectableJuneAsync(FlexLedgerHostFixture _fx, string tag)
    {
        var employeeId = $"EMP-S153-RACE-{tag}-{Guid.NewGuid().ToString("N")[..6]}";
        await _fx.SeedEmployeeAsync(employeeId);
        await _fx.SeedApprovedMonthAsync(employeeId, Jun);
        await _fx.SeedWeekdayHoursAsync(employeeId, Jun, new DateOnly(2026, 6, 15));
        _fx.Engine.Configure(employeeId, Jun, closing: 0m);
        var exported = await _fx.CalculateAndExportMonthAsync(employeeId, Jun);
        Assert.True(exported.Status == HttpStatusCode.OK, $"seed export of June failed: {exported.Json}");
        await _fx.SeedWeekdayHoursAsync(employeeId, new DateOnly(2026, 6, 16), new DateOnly(2026, 6, 30));
        return employeeId;
    }

    internal static Task<(HttpStatusCode Status, string Json)> StartAsync(
        HttpClient client, string employeeId, Guid? token) =>
        Task.Run(() => CorrectionCaller.PostNeverThrowAsync(
            client, MintGlobalAdminToken(), CorrectionCaller.Body(employeeId, Jun, token)));

    /// <summary>Holds the employees' ledger locks in one open transaction until both requests are seen waiting on them.</summary>
    private async Task<(HttpStatusCode Status, string Json)[]> RaceOnLedgerLocksAsync(
        Guid token, string firstEmployee, string secondEmployee)
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        foreach (var employeeId in new[] { firstEmployee, secondEmployee }.Distinct())
            await LockLedgerAsync(conn, tx, employeeId);

        var client = _fx.StubHost.CreateClient();
        var first = StartAsync(client, firstEmployee, token);
        await AssertLedgerWaitersAsync(1, first);
        var second = StartAsync(client, secondEmployee, token);
        await AssertLedgerWaitersAsync(2, second);
        await tx.CommitAsync();
        return await Task.WhenAll(first, second);
    }

    private static async Task LockLedgerAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string employeeId)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtext('payroll-ledger-' || @e))", conn, tx);
        cmd.Parameters.AddWithValue("e", employeeId);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>Starts one correction, waits until it is past the first token lookup and waiting on the ledger lock, runs
    /// <paramref name="meanwhile"/>, then lets it go on.</summary>
    private async Task<(HttpStatusCode Status, string Json)> HeldAtTheLedgerLockAsync(
        HttpClient client, string employeeId, Guid? token, Func<Task> meanwhile)
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await LockLedgerAsync(conn, tx, employeeId);

        var request = StartAsync(client, employeeId, token);
        await AssertLedgerWaitersAsync(1, request);
        await meanwhile();
        await tx.CommitAsync();
        return await request;
    }

    private async Task AssertLedgerWaitersAsync(int count, Task<(HttpStatusCode Status, string Json)> request)
    {
        var observed = await PriorMonthExportRaceTests.WaitUntilAsync(
            async () => await _fx.CountAsync(
                """
                SELECT COUNT(*) FROM pg_stat_activity
                WHERE datname = current_database() AND pid <> pg_backend_pid() AND wait_event_type = 'Lock'
                  AND query LIKE '%pg_advisory_xact_lock%' AND query LIKE '%payroll-ledger-%'
                """) >= count,
            TimeSpan.FromSeconds(30), () => request.IsCompleted);
        Assert.True(observed,
            $"request {count} was never seen waiting on the ledger lock. " +
            (request.IsCompletedSuccessfully ? $"It answered {(int)request.Result.Status}: {request.Result.Json}" : ""));
    }

    /// <summary>
    /// P-6b, same month: both requests are past the first token check and waiting when the lock is released. Both answer 200
    /// with the same stored answer; one correction event and audit row exist.
    ///
    /// <para><b>Red conditions</b> (RED): today the second commit hits the unique index on the token (an unhandled
    /// <c>23505</c>, counted as 500), so "expected 200, got 500" fails. Mutation: drop both the token lookup under the lock
    /// and the re-read after a refused insert.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task SameTokenTwiceAtOnce_SameMonth_BothAnswerTheStoredCorrection()
    {
        var employeeId = await SeedCorrectableJuneAsync("SAME");

        var answers = await RaceOnLedgerLocksAsync(Guid.NewGuid(), employeeId, employeeId);

        foreach (var answer in answers)
            Assert.True(answer.Status == HttpStatusCode.OK, $"expected 200, got {(int)answer.Status}: {answer.Json}");
        CorrectionCaller.AssertSameAnswer(answers[0].Json, answers[1].Json);
        Assert.Single(ReadCorrection(answers[1].Json).CorrectionLines);
        Assert.Equal(1, await _fx.CountCorrectionEventsAsync(employeeId));
        Assert.Equal(1, await _fx.CountAuditRowsAsync(employeeId, "RetroactiveCorrectionRequested"));
        Assert.Equal(1, await CorrectionCaller.CountMessagesAsync(_fx, employeeId));
    }

    /// <summary>
    /// P-6b, different employees: one 200, one 409, never a 500, and one correction in all.
    ///
    /// <para><b>Red conditions</b> (RED): today the loser hits the unique index (500), so the 200/409 pair fails. This
    /// ordering does not force both past the lookup under the lock, so it does not by itself fail the mutation "drop
    /// <c>ON CONFLICT</c>"; <c>CorrectionTokenStoreRaceTests</c> does.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task SameTokenTwiceAtOnce_DifferentEmployees_One200One409()
    {
        var a = await SeedCorrectableJuneAsync("DIFF-A");
        var b = await SeedCorrectableJuneAsync("DIFF-B");

        var answers = await RaceOnLedgerLocksAsync(Guid.NewGuid(), a, b);

        AssertOneWinnerOne409(answers, a, b);
        Assert.Equal(1, await _fx.CountCorrectionEventsAsync(a) + await _fx.CountCorrectionEventsAsync(b));
        Assert.Equal(1, await CorrectionCaller.CountMessagesAsync(_fx, a, b));
    }

    internal static void AssertOneWinnerOne409((HttpStatusCode Status, string Json)[] answers, params string[] employeeIds)
    {
        Assert.Equal(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict },
            answers.Select(x => x.Status).OrderBy(x => (int)x).ToArray());
        CorrectionCaller.AssertTokenUsed(answers.Single(x => x.Status == HttpStatusCode.Conflict), employeeIds);
    }

    /// <summary>
    /// P-6c: the second request is held inside its calculation, the first commits with the same token, then the second's
    /// calculation fails. The failure is not answered: the token is looked up once more and the stored answer is.
    ///
    /// <para>Control: the same held-then-failed call with an unused token does not answer 200.</para>
    ///
    /// <para><b>Red conditions</b> (RED): today the second answers its failure (422 "Recalculation failed"), so "expected
    /// 200, got 422" fails. Mutation: drop the last token lookup.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task SecondFailsAfterFirstCommitted_AnswersTheStoredCorrection()
    {
        var employeeId = await SeedCorrectableJuneAsync("LATE");
        var engine = new HoldingEngine(_fx.Engine);
        await using var host = HostWith(engine);
        var client = host.CreateClient();

        var control = await HeldThenFailedAsync(
            engine.Arm(employeeId), client, employeeId, Guid.NewGuid(), meanwhile: null);
        Assert.True(control.Second.Status != HttpStatusCode.OK,
            $"the control must fail, got {(int)control.Second.Status}: {control.Second.Json}");

        var token = Guid.NewGuid();
        var (first, second) = await HeldThenFailedAsync(
            engine.Arm(employeeId), client, employeeId, token, () => StartAsync(client, employeeId, token));

        Assert.True(first!.Value.Status == HttpStatusCode.OK, first.Value.Json);
        Assert.True(second.Status == HttpStatusCode.OK, $"expected 200, got {(int)second.Status}: {second.Json}");
        CorrectionCaller.AssertSameAnswer(first.Value.Json, second.Json);
        Assert.Equal(1, await _fx.CountCorrectionEventsAsync(employeeId));
    }

    /// <summary>
    /// P-6c with row 5: the token was taken by another employee's correction while this one was calculating and failing:
    /// 409, not the failure.
    ///
    /// <para><b>Red conditions</b> (RED): today the second answers its failure (422), so "expected 409, got 422" fails.
    /// Mutation: drop the last token lookup.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task SecondFailsAfterAnotherEmployeeTookTheToken_Is409()
    {
        var owner = await SeedCorrectableJuneAsync("LATE-OWNER");
        var other = await SeedCorrectableJuneAsync("LATE-OTHER");
        var engine = new HoldingEngine(_fx.Engine);
        await using var host = HostWith(engine);
        var client = host.CreateClient();
        var token = Guid.NewGuid();

        var (first, second) = await HeldThenFailedAsync(
            engine.Arm(other), client, other, token, () => StartAsync(client, owner, token));

        Assert.True(first!.Value.Status == HttpStatusCode.OK, first.Value.Json);
        CorrectionCaller.AssertTokenUsed(second, owner, other);
        Assert.Equal(0, await _fx.CountCorrectionEventsAsync(other));
    }

    /// <summary>Starts <paramref name="heldEmployee"/>'s correction, waits until the armed step is held, runs
    /// <paramref name="meanwhile"/> to completion, then lets the held step fail.</summary>
    private static async Task<((HttpStatusCode Status, string Json)? First, (HttpStatusCode Status, string Json) Second)>
        HeldThenFailedAsync(
            (Task Held, TaskCompletionSource Release) hold, HttpClient client, string heldEmployee, Guid? token,
            Func<Task<(HttpStatusCode Status, string Json)>>? meanwhile)
    {
        var (held, release) = hold;
        var second = StartAsync(client, heldEmployee, token);
        try
        {
            var reached = await Task.WhenAny(held, second, Task.Delay(TimeSpan.FromSeconds(30)));
            Assert.True(reached == held,
                "the second request never reached the held step. " +
                (second.IsCompletedSuccessfully ? $"It answered {(int)second.Result.Status}: {second.Result.Json}" : ""));
            (HttpStatusCode Status, string Json)? first = meanwhile is null ? null : await meanwhile();
            release.SetResult();
            return (first, await second);
        }
        finally
        {
            release.TrySetResult(); // never leave a request held
        }
    }

    /// <summary>
    /// P-6c, "also for an error no branch handles" (C7; ruling 15313-c1, 2): the second request ends in an exception after the
    /// first has committed. It answers the stored correction, not a server error.
    ///
    /// <para>Control: the same exception with an unused token stays a server error.</para>
    ///
    /// <para><b>Kind GUARD.</b> Mutation: let the exception leave the route without the last token lookup: "expected 200, got
    /// 500".</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GUARD")]
    public async Task SecondThrowsAfterFirstCommitted_AnswersTheStoredCorrection()
    {
        var employeeId = await SeedCorrectableJuneAsync("THROW");
        var hours = new ThrowingHours(_fx.StubHost.Services.GetRequiredService<IRecordedHoursReader>());
        await using var host = HostWith(services => services.Replace(ServiceDescriptor.Singleton<IRecordedHoursReader>(hours)));
        var client = host.CreateClient();

        var control = await HeldThenFailedAsync(hours.Arm(employeeId), client, employeeId, Guid.NewGuid(), meanwhile: null);
        Assert.True(control.Second.Status == HttpStatusCode.InternalServerError && control.Second.Json.Contains(ThrowingHours.Text),
            $"the control must end in the thrown error, got {(int)control.Second.Status}: {control.Second.Json}");

        var token = Guid.NewGuid();
        var (first, second) = await HeldThenFailedAsync(
            hours.Arm(employeeId), client, employeeId, token, () => StartAsync(client, employeeId, token));

        Assert.True(first!.Value.Status == HttpStatusCode.OK, first.Value.Json);
        Assert.True(second.Status == HttpStatusCode.OK, $"expected 200, got {(int)second.Status}: {second.Json}");
        CorrectionCaller.AssertSameAnswer(first.Value.Json, second.Json);
        Assert.Equal(1, await _fx.CountCorrectionEventsAsync(employeeId));
        Assert.Equal(1, await CorrectionCaller.CountMessagesAsync(_fx, employeeId));
    }

    /// <summary>
    /// The last token lookup itself fails, after a handled refusal or an unhandled error (C7; ruling 15313-c1, 1). The first
    /// correction has committed, so the refusal would mislead: the answer is 503
    /// <c>payroll-correction-outcome-unknown</c>, both failures are logged, and the next repeat gives the stored answer.
    ///
    /// <para><b>Red conditions</b> (RED): at c946dd37 a failed lookup counts as "not used", so the first failure is answered:
    /// "expected 503, got 422" and "expected 503, got 500".</para>
    /// </summary>
    [Theory]
    [Trait("S153", "RED")]
    [InlineData("refusal")]
    [InlineData("error")]
    public async Task LastLookupFails_Is503_BothLogged_AndTheRepeatGivesTheStoredAnswer(string failure)
    {
        var employeeId = await SeedCorrectableJuneAsync("UNKNOWN");
        var engine = new HoldingEngine(_fx.Engine);
        var hours = new ThrowingHours(_fx.StubHost.Services.GetRequiredService<IRecordedHoursReader>());
        var logs = new RouteLogs();
        await using var host = HostWith(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IHttpClientFactory>(engine));
            services.Replace(ServiceDescriptor.Singleton<IRecordedHoursReader>(hours));
            services.AddSingleton<ILoggerProvider>(logs);
        });
        var client = host.CreateClient();
        var token = Guid.NewGuid();
        (HttpStatusCode Status, string Json)? first;
        (HttpStatusCode Status, string Json) second;
        try
        {
            (first, second) = await HeldThenFailedAsync(
                failure == "refusal" ? engine.Arm(employeeId) : hours.Arm(employeeId), client, employeeId, token,
                async () =>
                {
                    var committed = await StartAsync(client, employeeId, token);
                    await ExecuteAsync(new NpgsqlCommand("ALTER TABLE payroll_corrections RENAME TO s153_corrections_away"));
                    return committed;
                });
        }
        finally
        {
            await ExecuteAsync(new NpgsqlCommand("ALTER TABLE IF EXISTS s153_corrections_away RENAME TO payroll_corrections"));
        }

        Assert.True(first!.Value.Status == HttpStatusCode.OK, first.Value.Json);
        Assert.True(second.Status == HttpStatusCode.ServiceUnavailable, $"expected 503, got {(int)second.Status}: {second.Json}");
        Assert.Equal(token, AssertOutcomeUnknown(second));
        var logged = logs.Snapshot().Where(l => l.Message.Contains(token.ToString(), StringComparison.Ordinal)).ToList();
        Assert.All(logged, l => Assert.True(l.Level >= LogLevel.Warning, l.Message));
        Assert.Contains(logged, l => l.Exception is PostgresException { SqlState: PostgresErrorCodes.UndefinedTable });
        Assert.Contains(logged, l => failure == "refusal"
            ? l.Message.Contains("Recalculation failed", StringComparison.Ordinal)
            : l.Exception?.Message == ThrowingHours.Text);

        var repeat = await StartAsync(client, employeeId, token);
        Assert.True(repeat.Status == HttpStatusCode.OK, repeat.Json);
        CorrectionCaller.AssertSameAnswer(first.Value.Json, repeat.Json);
        Assert.Equal(1, await _fx.CountCorrectionEventsAsync(employeeId));
    }

    /// <summary>The 503 of an unknown outcome (C7). Returns the token it gives, with which the correction can be sent again.</summary>
    private static Guid AssertOutcomeUnknown((HttpStatusCode Status, string Json) response)
    {
        Assert.True(response.Status == HttpStatusCode.ServiceUnavailable, $"expected 503, got {(int)response.Status}: {response.Json}");
        using var doc = JsonDocument.Parse(response.Json);
        Assert.False(doc.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("payroll-correction-outcome-unknown", doc.RootElement.GetProperty("kind").GetString());
        var error = doc.RootElement.GetProperty("error").GetString()!;
        Assert.Contains("not known whether the correction was saved", error);
        Assert.Contains("same token", error);
        Assert.True(doc.RootElement.TryGetProperty("idempotencyToken", out var given), $"the 503 gives no token: {response.Json}");
        return given.GetGuid();
    }

    /// <summary>
    /// The correction itself finds the token on another employee's month, under the lock. That is a known answer, so it is
    /// given at once: 409, also when the token cannot be looked up any more (C7; ruling 15313-c1, 11).
    ///
    /// <para><b>Red conditions</b> (RED): at a3d57444 the token is looked up again: "expected 409, got 503".</para>
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task TokenTakenByAnotherEmployee_FoundUnderTheLock_Is409_WithoutAnotherLookup()
    {
        var owner = await SeedCorrectableJuneAsync("KNOWN-OWNER");
        var other = await SeedCorrectableJuneAsync("KNOWN-OTHER");
        var lookups = await RouteLookups.CreateAsync(this);
        await using var host = HostWith(lookups.Use);
        var client = host.CreateClient();
        var token = Guid.NewGuid();
        (HttpStatusCode Status, string Json) first = default;

        var second = await HeldAtTheLedgerLockAsync(client, other, token, async () =>
        {
            first = await StartAsync(_fx.StubHost.CreateClient(), owner, token);
            await lookups.BreakAsync();
        });

        Assert.True(first.Status == HttpStatusCode.OK, first.Json);
        CorrectionCaller.AssertTokenUsed(second, owner, other);
        await RouteLookups.AssertBrokenAsync(client, other);
        Assert.Equal(0, await _fx.CountCorrectionEventsAsync(other));
    }

    /// <summary>
    /// A handled refusal of a call that sent no token is final: nobody else can hold the token made for it. It is answered,
    /// also when the token cannot be looked up (C7; ruling 15313-c1, 11). With a token the same refusal is a 503, see
    /// <see cref="LastLookupFails_Is503_BothLogged_AndTheRepeatGivesTheStoredAnswer"/>.
    ///
    /// <para><b>Red conditions</b> (RED): at a3d57444 the token is looked up again: "expected 422, got 503".</para>
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task NoTokenSent_HandledRefusal_IsAnswered_WithoutAnotherLookup()
    {
        var employeeId = await SeedCorrectableJuneAsync("NOTOKEN");
        var engine = new HoldingEngine(_fx.Engine);
        var lookups = await RouteLookups.CreateAsync(this);
        await using var host = HostWith(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IHttpClientFactory>(engine));
            lookups.Use(services);
        });
        var client = host.CreateClient();

        var (_, refused) = await HeldThenFailedAsync(engine.Arm(employeeId), client, employeeId, token: null,
            async () =>
            {
                await lookups.BreakAsync();
                return default;
            });

        Assert.True(refused.Status == HttpStatusCode.UnprocessableEntity, $"expected 422, got {(int)refused.Status}: {refused.Json}");
        Assert.Contains("Recalculation failed", refused.Json);
        await RouteLookups.AssertBrokenAsync(client, employeeId);
        Assert.Equal(0, await _fx.CountCorrectionEventsAsync(employeeId));
    }

    /// <summary>
    /// A call without a token whose commit landed, whose reply was lost, and whose token then cannot be looked up: the 503
    /// gives the token made for the call, and sending the correction again with it gives the stored answer (C7; ruling
    /// 15313-c1, 12). It also shows that an unhandled error is looked up when no token was sent.
    ///
    /// <para><b>Red conditions</b> (RED): at a3d57444 "the 503 gives no token". Mutation: skip the last lookup for every call
    /// without a token: "expected 503, got 500".</para>
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task NoTokenSent_CommitReplyLost_The503GivesTheToken_AndSendingItGivesTheStoredAnswer()
    {
        var employeeId = await SeedCorrectableJuneAsync("CUT-NOTOKEN");
        var lookups = await RouteLookups.CreateAsync(this);
        await using var relay = new LostCommitReplyRelay(_fx.ConnectionString);
        await using var host = HostWith(services =>
        {
            services.Replace(ServiceDescriptor.Singleton(new DbConnectionFactory(relay.ConnectionString)));
            lookups.Use(services);
        });

        var unknown = await HeldAtTheLedgerLockAsync(host.CreateClient(), employeeId, token: null, lookups.BreakAsync);

        relay.AssertReplyHeldBack(unknown);
        var token = AssertOutcomeUnknown(unknown);
        var repeat = await StartAsync(_fx.StubHost.CreateClient(), employeeId, token);
        Assert.True(repeat.Status == HttpStatusCode.OK, $"expected 200, got {(int)repeat.Status}: {repeat.Json}");
        Assert.Single(ReadCorrection(repeat.Json).CorrectionLines);
        Assert.Equal(1, await _fx.CountCorrectionEventsAsync(employeeId));
        Assert.Equal(1, await CorrectionCaller.CountMessagesAsync(_fx, employeeId));
    }

    /// <summary>
    /// The connection is cut at the commit: the database has saved the correction, but its reply never arrives. The caller
    /// still gets the stored correction, once, and a repeat gives the same (ruling 15313-c1, 2). The host talks to the
    /// database through a relay that drops exactly that one reply.
    ///
    /// <para><b>Kind GUARD.</b> Mutation: drop the last token lookup after an error: "expected 200, got 500".</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GUARD")]
    public async Task CommitLandsButItsReplyIsLost_AnswersTheStoredCorrection()
    {
        var employeeId = await SeedCorrectableJuneAsync("CUT");
        await using var relay = new LostCommitReplyRelay(_fx.ConnectionString);
        await using var host = HostWith(services =>
            services.Replace(ServiceDescriptor.Singleton(new DbConnectionFactory(relay.ConnectionString))));
        var token = Guid.NewGuid();

        var answer = await StartAsync(host.CreateClient(), employeeId, token);

        relay.AssertReplyHeldBack(answer);
        Assert.True(answer.Status == HttpStatusCode.OK, $"expected 200, got {(int)answer.Status}: {answer.Json}");
        Assert.Single(ReadCorrection(answer.Json).CorrectionLines);
        CorrectionCaller.AssertSameAnswer(answer.Json, (await _fx.RecalculateMonthAsync(employeeId, Jun, token)).Json);
        Assert.Equal(1, await _fx.CountCorrectionEventsAsync(employeeId));
        Assert.Equal(1, await CorrectionCaller.CountMessagesAsync(_fx, employeeId));
    }

    private async Task ExecuteAsync(NpgsqlCommand command)
    {
        await using (command)
        {
            await using var conn = _fx.Db.Create();
            await conn.OpenAsync();
            command.Connection = conn;
            await command.ExecuteNonQueryAsync();
        }
    }

    private WebApplicationFactory<RetroactiveCorrectionService> HostWith(HoldingEngine engine) =>
        HostWith(services => services.Replace(ServiceDescriptor.Singleton<IHttpClientFactory>(engine)));

    private WebApplicationFactory<RetroactiveCorrectionService> HostWith(Action<IServiceCollection> configure) =>
        _fx.StubHost.WithWebHostBuilder(builder => builder.ConfigureTestServices(configure));

    /// <summary>
    /// The route's own token lookups, on a connection that finds <c>payroll_corrections</c> only as a view in a schema of its
    /// own. Dropping the schema makes those lookups fail and nothing else: the correction reads and inserts the token on its
    /// own transaction's connection. The service's re-read after a refused insert goes through the same view.
    /// </summary>
    private sealed class RouteLookups
    {
        private const string Schema = "s153_lookup"; // one at a time: a class's tests do not run in parallel

        private readonly CorrectionTokenRaceTests _test;

        private RouteLookups(CorrectionTokenRaceTests test) => _test = test;

        public static async Task<RouteLookups> CreateAsync(CorrectionTokenRaceTests test)
        {
            var lookups = new RouteLookups(test);
            await lookups.BreakAsync(); // what a failed test may have left
            await test.ExecuteAsync(new NpgsqlCommand("CREATE SCHEMA " + Schema));
            await test.ExecuteAsync(new NpgsqlCommand(
                "CREATE VIEW " + Schema + ".payroll_corrections AS SELECT * FROM payroll_corrections"));
            return lookups;
        }

        public void Use(IServiceCollection services) => services.Replace(ServiceDescriptor.Singleton(
            new PayrollCorrectionRepository(new DbConnectionFactory(
                new NpgsqlConnectionStringBuilder(_test._fx.ConnectionString) { SearchPath = Schema }.ConnectionString))));

        public Task BreakAsync() => _test.ExecuteAsync(new NpgsqlCommand("DROP SCHEMA IF EXISTS " + Schema + " CASCADE"));

        /// <summary>The control: on this host a lookup now does fail (the first one of a new correction).</summary>
        public static async Task AssertBrokenAsync(HttpClient client, string employeeId)
        {
            var next = await StartAsync(client, employeeId, Guid.NewGuid());
            Assert.True(next.Status == HttpStatusCode.InternalServerError && next.Json.Contains("payroll_corrections"),
                $"the lookups must fail by now, got {(int)next.Status}: {next.Json}");
        }
    }

    /// <summary>The production hours reader, except that the armed employee's next read is held until released and then
    /// throws. The route reads the hours itself, outside every branch that handles an error.</summary>
    private sealed class ThrowingHours(IRecordedHoursReader inner) : IRecordedHoursReader
    {
        public const string Text = "S153 test: the hours read fails";

        private sealed record Hold(string Employee, TaskCompletionSource Held, TaskCompletionSource Release);

        private Hold? _armed;

        public (Task Held, TaskCompletionSource Release) Arm(string employeeId)
        {
            var hold = new Hold(employeeId,
                new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
                new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
            Volatile.Write(ref _armed, hold);
            return (hold.Held.Task, hold.Release);
        }

        public async Task<RecordedHours> ReadCurrentAsync(
            string employeeId, DateOnly fromInclusive, DateOnly toInclusive, CancellationToken ct)
        {
            if (Volatile.Read(ref _armed) is { } hold && hold.Employee == employeeId
                && Interlocked.CompareExchange(ref _armed, null, hold) == hold)
            {
                hold.Held.SetResult();
                await hold.Release.Task.WaitAsync(ct);
                throw new InvalidOperationException(Text);
            }
            return await inner.ReadCurrentAsync(employeeId, fromInclusive, toInclusive, ct);
        }

        public Task<RecordedHours> ReadByEventIdsAsync(
            string employeeId, IReadOnlyList<Guid> entryEventIds, IReadOnlyList<Guid> absenceEventIds, CancellationToken ct) =>
            inner.ReadByEventIdsAsync(employeeId, entryEventIds, absenceEventIds, ct);
    }

    /// <summary>What the route itself logged (its category), with the exceptions.</summary>
    private sealed class RouteLogs : ILoggerProvider, ILogger
    {
        private readonly List<(LogLevel Level, string Message, Exception? Exception)> _entries = new();

        public IReadOnlyList<(LogLevel Level, string Message, Exception? Exception)> Snapshot()
        {
            lock (_entries) return _entries.ToArray();
        }

        public ILogger CreateLogger(string categoryName) => categoryName == "StatsTid.Integrations.Payroll.Recalculate"
            ? this
            : Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Dispose() { }

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_entries) _entries.Add((logLevel, formatter(state, exception), exception));
        }
    }

    /// <summary>
    /// Passes a PostgreSQL connection through unchanged, except once: when a connection that has inserted a correction sends
    /// its COMMIT, the server's reply is awaited (so the commit has landed) and the connection is closed instead. It relies
    /// on Npgsql sending the commit as a plain <c>COMMIT</c> query of its own, after every earlier reply has been read.
    /// </summary>
    private sealed class LostCommitReplyRelay : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly NpgsqlConnectionStringBuilder _target;
        private int _commitSeen;
        private string? _heldBack;

        public LostCommitReplyRelay(string connectionString)
        {
            _target = new NpgsqlConnectionStringBuilder(connectionString);
            _listener.Start();
            _ = AcceptAsync();
        }

        /// <summary>The commit was seen, and what was kept from the client is the server's word that it succeeded: a
        /// CommandComplete message ('C', length 11) that says COMMIT.</summary>
        public void AssertReplyHeldBack((HttpStatusCode Status, string Json) answer)
        {
            Assert.True(Volatile.Read(ref _commitSeen) == 1, $"no commit was seen. The answer: {(int)answer.Status}: {answer.Json}");
            Assert.StartsWith("C\0\0\0\u000BCOMMIT\0", Volatile.Read(ref _heldBack) ?? "(nothing)", StringComparison.Ordinal);
        }

        /// <summary>Unencrypted, so the relay can see the COMMIT.</summary>
        public string ConnectionString => new NpgsqlConnectionStringBuilder(_target.ConnectionString)
        {
            Host = IPAddress.Loopback.ToString(),
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port,
            SslMode = SslMode.Disable,
        }.ConnectionString;

        private async Task AcceptAsync()
        {
            try
            {
                while (true)
                    _ = RelayAsync(await _listener.AcceptTcpClientAsync(_stop.Token));
            }
            catch (Exception) when (_stop.IsCancellationRequested)
            {
                // The test is over.
            }
        }

        private async Task RelayAsync(TcpClient client)
        {
            using var _ = client;
            using var server = new TcpClient();
            await server.ConnectAsync(_target.Host!, _target.Port, _stop.Token);
            client.NoDelay = server.NoDelay = true;
            var dropReply = 0;
            await Task.WhenAny(ToServerAsync(), ToClientAsync()); // either side closing closes both

            async Task ToServerAsync()
            {
                var sent = new StringBuilder();
                var buffer = new byte[16384];
                int read;
                while ((read = await client.GetStream().ReadAsync(buffer, _stop.Token)) > 0)
                {
                    sent.Append(Encoding.Latin1.GetString(buffer, 0, read));
                    var text = sent.ToString();
                    if (text.EndsWith("COMMIT\0", StringComparison.Ordinal)
                        && text.Contains("INSERT INTO payroll_corrections", StringComparison.Ordinal)
                        && Interlocked.Exchange(ref _commitSeen, 1) == 0)
                        Volatile.Write(ref dropReply, 1);
                    await server.GetStream().WriteAsync(buffer.AsMemory(0, read), _stop.Token);
                }
            }

            async Task ToClientAsync()
            {
                var buffer = new byte[16384];
                int read;
                while ((read = await server.GetStream().ReadAsync(buffer, _stop.Token)) > 0)
                {
                    if (Volatile.Read(ref dropReply) == 1)
                    {
                        Volatile.Write(ref _heldBack, Encoding.Latin1.GetString(buffer, 0, read));
                        return;
                    }
                    await client.GetStream().WriteAsync(buffer.AsMemory(0, read), _stop.Token);
                }
            }
        }

        public ValueTask DisposeAsync()
        {
            _stop.Cancel();
            _listener.Stop();
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>The shared stub engine, except that the armed employee's next timeline call is held until released and then
    /// answered 500 (a failed calculation).</summary>
    private sealed class HoldingEngine : HttpMessageHandler, IHttpClientFactory
    {
        private readonly FlexLedgerStubEngine _inner;
        private (string Employee, TaskCompletionSource Held, TaskCompletionSource Release)? _armed;
        private readonly object _gate = new();

        public HoldingEngine(FlexLedgerStubEngine inner) => _inner = inner;

        public (Task Held, TaskCompletionSource Release) Arm(string employeeId)
        {
            var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_gate)
                _armed = (employeeId, held, release);
            return (held.Task, release);
        }

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            (string Employee, TaskCompletionSource Held, TaskCompletionSource Release)? mine = null;
            if (request.RequestUri!.AbsolutePath.EndsWith("/api/rules/evaluate-timeline", StringComparison.Ordinal))
            {
                using var doc = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
                var employeeId = doc.RootElement.GetProperty("employeeId").GetString();
                lock (_gate)
                {
                    if (_armed is { } armed && armed.Employee == employeeId)
                    {
                        mine = armed;
                        _armed = null;
                    }
                }
            }

            if (mine is not { } holding)
                return _inner.Handle(request);

            holding.Held.SetResult();
            await holding.Release.Task.WaitAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json"),
            };
        }
    }
}
