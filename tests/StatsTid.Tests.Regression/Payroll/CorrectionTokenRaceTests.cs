using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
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
        HttpClient client, string employeeId, Guid token) =>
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
        {
            await using var cmd = new NpgsqlCommand(
                "SELECT pg_advisory_xact_lock(hashtext('payroll-ledger-' || @e))", conn, tx);
            cmd.Parameters.AddWithValue("e", employeeId);
            await cmd.ExecuteNonQueryAsync();
        }

        var client = _fx.StubHost.CreateClient();
        var first = StartAsync(client, firstEmployee, token);
        await AssertLedgerWaitersAsync(1, first);
        var second = StartAsync(client, secondEmployee, token);
        await AssertLedgerWaitersAsync(2, second);
        await tx.CommitAsync();
        return await Task.WhenAll(first, second);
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

        var control = await HeldThenFailedAsync(engine, client, employeeId, Guid.NewGuid(), meanwhile: null);
        Assert.True(control.Second.Status != HttpStatusCode.OK,
            $"the control must fail, got {(int)control.Second.Status}: {control.Second.Json}");

        var token = Guid.NewGuid();
        var (first, second) = await HeldThenFailedAsync(
            engine, client, employeeId, token, () => StartAsync(client, employeeId, token));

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
            engine, client, other, token, () => StartAsync(client, owner, token));

        Assert.True(first!.Value.Status == HttpStatusCode.OK, first.Value.Json);
        CorrectionCaller.AssertTokenUsed(second, owner, other);
        Assert.Equal(0, await _fx.CountCorrectionEventsAsync(other));
    }

    /// <summary>Starts <paramref name="heldEmployee"/>'s correction, waits until its calculation is held, runs
    /// <paramref name="meanwhile"/> to completion, then fails the held calculation.</summary>
    private static async Task<((HttpStatusCode Status, string Json)? First, (HttpStatusCode Status, string Json) Second)>
        HeldThenFailedAsync(
            HoldingEngine engine, HttpClient client, string heldEmployee, Guid token,
            Func<Task<(HttpStatusCode Status, string Json)>>? meanwhile)
    {
        var (held, release) = engine.Arm(heldEmployee);
        var second = StartAsync(client, heldEmployee, token);
        try
        {
            var reached = await Task.WhenAny(held, second, Task.Delay(TimeSpan.FromSeconds(30)));
            Assert.True(reached == held,
                "the second request never reached its calculation. " +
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

    private WebApplicationFactory<RetroactiveCorrectionService> HostWith(HoldingEngine engine) =>
        _fx.StubHost.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IHttpClientFactory>();
            services.AddSingleton<IHttpClientFactory>(engine);
        }));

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
