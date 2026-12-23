using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Regression.Overtime;
using static StatsTid.Tests.Regression.Payroll.FlexLedgerHostFixture;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S153 / TASK-15313-T (P-6, P-6d, P-7's removed route; contract C7) — a correction's request number ("token"): a repeat
/// gives the same answer, the same number for another month or person is refused, and the route that formatted typed
/// correction lines is gone. Docker-gated: CI-verified.
/// </summary>
[Trait("Category", "Docker")]
public sealed class CorrectionTokenTests : IClassFixture<FlexLedgerHostFixture>
{
    private static readonly DateOnly Jun = new(2026, 6, 1);
    private static readonly DateOnly Jul = new(2026, 7, 1);

    private readonly FlexLedgerHostFixture _fx;

    public CorrectionTokenTests(FlexLedgerHostFixture fixture) => _fx = fixture;

    /// <summary>June exported with 1-15 June recorded; 16-30 June recorded afterwards, so a correction has one line:
    /// 11 weekdays of 7.4 (81.4 hours) become 22 (162.8).</summary>
    private async Task<string> SeedCorrectableJuneAsync(string tag)
    {
        var employeeId = await SeedExportedAsync(tag, new DateOnly(2026, 6, 15));
        await _fx.SeedWeekdayHoursAsync(employeeId, new DateOnly(2026, 6, 16), new DateOnly(2026, 6, 30));
        return employeeId;
    }

    private async Task<string> SeedExportedAsync(string tag, DateOnly recordedTo)
    {
        var employeeId = $"EMP-S153-TOK-{tag}-{Guid.NewGuid().ToString("N")[..6]}";
        await _fx.SeedEmployeeAsync(employeeId);
        await _fx.SeedApprovedMonthAsync(employeeId, Jun);
        await _fx.SeedWeekdayHoursAsync(employeeId, Jun, recordedTo);
        _fx.Engine.Configure(employeeId, Jun, closing: 0m);
        var exported = await _fx.CalculateAndExportMonthAsync(employeeId, Jun);
        Assert.True(exported.Status == HttpStatusCode.OK, $"seed export of June failed: {exported.Json}");
        return employeeId;
    }

    /// <summary>
    /// P-6: the same token for the same month answers again with the same lines and the same correction id; one correction
    /// event and one audit row exist.
    ///
    /// <para><b>Red conditions</b> (RED): today the repeat answers <c>{success, message: "Correction already processed",
    /// idempotencyToken}</c>, so "the repeat answer has no correctionLines" fails. After the lines: <c>correctionId</c>,
    /// <c>idempotencyToken</c> and <c>delivery</c> are asserted. Mutation: answer the repeat by calculating again instead of
    /// from the stored text (the lines would be empty).</para>
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task SameTokenSameMonth_RepeatGivesSameLinesAndCorrectionId()
    {
        var employeeId = await SeedCorrectableJuneAsync("P6");
        var token = Guid.NewGuid();

        var first = await _fx.RecalculateMonthAsync(employeeId, Jun, token);
        Assert.True(first.Status == HttpStatusCode.OK, first.Json);
        var line = Assert.Single(ReadCorrection(first.Json).CorrectionLines);
        Assert.Equal(("SLS_0110", Jun, new DateOnly(2026, 6, 30), "OK26"),
            (line.WageType, line.PeriodStart, line.PeriodEnd, line.OkVersion));
        Assert.Equal((81.4m, 162.8m, 81.4m), (line.OriginalHours, line.CorrectedHours, line.DifferenceHours));

        var repeat = await _fx.RecalculateMonthAsync(employeeId, Jun, token);

        Assert.True(repeat.Status == HttpStatusCode.OK, repeat.Json);
        using var repeatDoc = JsonDocument.Parse(repeat.Json);
        Assert.True(repeatDoc.RootElement.TryGetProperty("correctionLines", out var lines),
            $"the repeat answer has no correctionLines: {repeat.Json}");
        Assert.Equal(1, lines.GetArrayLength());
        CorrectionCaller.AssertSameAnswer(first.Json, repeat.Json);

        using var firstDoc = JsonDocument.Parse(first.Json);
        Assert.NotEqual(Guid.Empty, repeatDoc.RootElement.GetProperty("correctionId").GetGuid());
        Assert.Equal(firstDoc.RootElement.GetProperty("correctionId").GetGuid(),
            repeatDoc.RootElement.GetProperty("correctionId").GetGuid());
        Assert.Equal(token, repeatDoc.RootElement.GetProperty("idempotencyToken").GetGuid());
        Assert.False(string.IsNullOrEmpty(repeatDoc.RootElement.GetProperty("delivery").GetString()));
        Assert.Equal(1, await _fx.CountCorrectionEventsAsync(employeeId));
        Assert.Equal(1, await _fx.CountAuditRowsAsync(employeeId, "RetroactiveCorrectionRequested"));
    }

    /// <summary>
    /// P-6, a correction that changes nothing: it is recorded, and its repeat answers with the same empty line list and
    /// correction id.
    ///
    /// <para><b>Red conditions</b> (RED): today the repeat answers with no <c>correctionLines</c> member, so "the repeat
    /// answer has no correctionLines" fails.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task SameToken_CorrectionWithoutLines_RepeatGivesStoredAnswer()
    {
        var employeeId = await SeedExportedAsync("P6-NOLINES", new DateOnly(2026, 6, 30));
        var token = Guid.NewGuid();

        var first = await _fx.RecalculateMonthAsync(employeeId, Jun, token);
        Assert.True(first.Status == HttpStatusCode.OK, first.Json);
        Assert.Empty(ReadCorrection(first.Json).CorrectionLines);

        var repeat = await _fx.RecalculateMonthAsync(employeeId, Jun, token);

        Assert.True(repeat.Status == HttpStatusCode.OK, repeat.Json);
        using var repeatDoc = JsonDocument.Parse(repeat.Json);
        Assert.True(repeatDoc.RootElement.TryGetProperty("correctionLines", out var lines),
            $"the repeat answer has no correctionLines: {repeat.Json}");
        Assert.Equal(0, lines.GetArrayLength());
        CorrectionCaller.AssertSameAnswer(first.Json, repeat.Json);
        using var firstDoc = JsonDocument.Parse(first.Json);
        Assert.Equal(firstDoc.RootElement.GetProperty("correctionId").GetGuid(),
            repeatDoc.RootElement.GetProperty("correctionId").GetGuid());
        Assert.Equal(1, await _fx.CountCorrectionEventsAsync(employeeId));
    }

    /// <summary>
    /// P-6: a token used for one employee and month is refused 409 <c>payroll-correction-token-used</c> for another employee
    /// and for another month of the same employee; the answer names nobody and nothing is corrected.
    ///
    /// <para><b>Red conditions</b> (RED): today both answer 200 "Correction already processed", so "expected 409, got 200"
    /// fails. Mutation: match the token alone, without employee and month.</para>
    /// </summary>
    [Theory]
    [Trait("S153", "RED")]
    [InlineData("other-employee")]
    [InlineData("other-month")]
    public async Task TokenUsedElsewhere_Is409_NamesNobody_NothingCorrected(string elsewhere)
    {
        var owner = await SeedCorrectableJuneAsync("P6-OWNER");
        var token = Guid.NewGuid();
        var first = await _fx.RecalculateMonthAsync(owner, Jun, token);
        Assert.True(first.Status == HttpStatusCode.OK, first.Json);

        var target = elsewhere == "other-employee" ? await SeedCorrectableJuneAsync("P6-OTHER") : owner;
        var month = elsewhere == "other-employee" ? Jun : Jul;
        var eventsBefore = await _fx.CountCorrectionEventsAsync(target);
        var callsBefore = _fx.Engine.CallCountFor(target);

        var response = await _fx.RecalculateMonthAsync(target, month, token);

        CorrectionCaller.AssertTokenUsed(response, owner, target);
        Assert.Equal(eventsBefore, await _fx.CountCorrectionEventsAsync(target));
        Assert.Equal(callsBefore, _fx.Engine.CallCountFor(target));
    }

    /// <summary>
    /// P-6d: a repeated token never calculates, also when the reason or the profile differs: the rule engine is not called
    /// again and the month's stored calculations are unchanged.
    ///
    /// <para><b>Kind GUARD</b> (holds today). Mutation: move the token lookup after the calculation: the engine-call count
    /// and the manifest count rise.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GUARD")]
    public async Task RepeatedToken_NeverCalculates_AlsoWithAnotherReasonAndProfile()
    {
        var employeeId = await SeedCorrectableJuneAsync("P6D");
        var token = Guid.NewGuid();
        var first = await _fx.RecalculateMonthAsync(employeeId, Jun, token);
        Assert.True(first.Status == HttpStatusCode.OK, first.Json);
        var calls = _fx.Engine.CallCountFor(employeeId);
        var manifests = await _fx.CountManifestsAsync(employeeId);
        Assert.True(calls > 0, "the first correction must have calculated");

        var client = _fx.StubHost.CreateClient();
        var otherProfile = new EmploymentProfile
        {
            EmployeeId = employeeId,
            AgreementCode = "AC",
            OkVersion = "OK24",
            EmploymentCategory = "Standard",
            PartTimeFraction = 0.5m,
            OrgId = OrgId,
        };
        var repeat = await CorrectionCaller.PostAsync(client, MintGlobalAdminToken(),
            CorrectionCaller.Body(employeeId, Jun, token, reason: "another reason", profile: otherProfile));

        Assert.True(repeat.Status == HttpStatusCode.OK, repeat.Json);
        Assert.Equal(calls, _fx.Engine.CallCountFor(employeeId));
        Assert.Equal(manifests, await _fx.CountManifestsAsync(employeeId));
        Assert.Equal(1, await _fx.CountCorrectionEventsAsync(employeeId));
    }

    /// <summary>
    /// A call without a token gets one back: a new one each time, and one that works, since a repeat with it gives the same
    /// answer (REF section 5, "No token"; ruling 15313-c1, 4).
    ///
    /// <para><b>Kind GUARD.</b> Mutations: leave the token out of the answer; make a fixed one.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GUARD")]
    public async Task WithoutAToken_EachCallGetsItsOwn_AndItCanBeRepeated()
    {
        var employeeId = await SeedCorrectableJuneAsync("NOTOKEN");
        var client = _fx.StubHost.CreateClient();
        Task<(HttpStatusCode Status, string Json)> CorrectAsync(Guid? token) => CorrectionCaller.PostAsync(
            client, MintGlobalAdminToken(), CorrectionCaller.Body(employeeId, Jun, token));

        var first = await CorrectAsync(null);
        var second = await CorrectAsync(null);
        Assert.True(first.Status == HttpStatusCode.OK, first.Json);
        Assert.True(second.Status == HttpStatusCode.OK, second.Json);
        var made = TokenIn(first.Json);

        Assert.NotEqual(Guid.Empty, made);
        Assert.NotEqual(Guid.Empty, TokenIn(second.Json));
        Assert.NotEqual(made, TokenIn(second.Json));
        Assert.Single(ReadCorrection(first.Json).CorrectionLines);
        CorrectionCaller.AssertSameAnswer(first.Json, (await CorrectAsync(made)).Json);
        Assert.Equal(2, await _fx.CountCorrectionEventsAsync(employeeId));
    }

    private static Guid TokenIn(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("idempotencyToken").GetGuid();
    }

    /// <summary>
    /// The correction is saved, but where the month's messages stand cannot be read (Step 7a, ruling 2). The answer is a 503
    /// that says so and gives the token and the correction's id, also to a caller who sent no token and for a repeat. Sent
    /// again with that token when the read works, it gives the stored lines: one correction, one message.
    ///
    /// <para><b>Red conditions</b> (RED): the failed read leaves the route as a server error: "expected 503, got 500".</para>
    /// </summary>
    [Theory]
    [Trait("S153", "RED")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SavedButDeliveryCannotBeRead_Is503WithTheToken_AndTheRepeatGivesTheAnswer(bool tokenSent)
    {
        var employeeId = await SeedCorrectableJuneAsync("INCOMPLETE");
        Guid? sent = tokenSent ? Guid.NewGuid() : null;
        var logs = new OvertimeSelfDecisionFixture.CapturingLogProvider();
        await using var host = HostWith(services =>
        {
            // Only the read of where the messages stand opens a connection here; the message itself is written on the
            // correction's own. In a schema that does not exist the read finds no table.
            services.Replace(ServiceDescriptor.Singleton(sp => new PayrollDeliveryRepository(
                new DbConnectionFactory(new NpgsqlConnectionStringBuilder(_fx.ConnectionString) { SearchPath = "s153_nowhere" }
                    .ConnectionString),
                sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<TimeProvider>())));
            services.AddSingleton<ILoggerProvider>(logs);
        });
        var client = host.CreateClient();
        Task<(HttpStatusCode Status, string Json)> CorrectAsync(HttpClient on, Guid? token) => CorrectionCaller.PostNeverThrowAsync(
            on, MintGlobalAdminToken(), CorrectionCaller.Body(employeeId, Jun, token));

        var (token, correctionId) = AssertSavedAnswerIncomplete(await CorrectAsync(client, sent));

        Assert.NotEqual(Guid.Empty, token);
        if (tokenSent)
            Assert.Equal(sent, token);
        Assert.Equal(1, await _fx.CountAsync(
            "SELECT COUNT(*) FROM payroll_corrections WHERE idempotency_token = @t AND correction_id = @c AND employee_id = @e",
            ("t", token), ("c", correctionId), ("e", employeeId)));
        Assert.Equal((token, correctionId), AssertSavedAnswerIncomplete(await CorrectAsync(client, token)));
        Assert.Equal(2, logs.Snapshot().Count(l =>
            l.Level == LogLevel.Warning && l.Message.Contains("could not be read", StringComparison.Ordinal)
            && l.Message.Contains(correctionId.ToString(), StringComparison.Ordinal)));

        var repeat = await CorrectAsync(_fx.StubHost.CreateClient(), token);

        Assert.True(repeat.Status == HttpStatusCode.OK, $"expected 200, got {(int)repeat.Status}: {repeat.Json}");
        var line = Assert.Single(ReadCorrection(repeat.Json).CorrectionLines);
        Assert.Equal((81.4m, 162.8m, 81.4m), (line.OriginalHours, line.CorrectedHours, line.DifferenceHours));
        Assert.Equal(token, TokenIn(repeat.Json));
        using var doc = JsonDocument.Parse(repeat.Json);
        Assert.Equal(correctionId, doc.RootElement.GetProperty("correctionId").GetGuid());
        Assert.Equal(1, await _fx.CountCorrectionEventsAsync(employeeId));
        Assert.Equal(1, await CorrectionCaller.CountMessagesAsync(_fx, employeeId));
    }

    private static (Guid Token, Guid CorrectionId) AssertSavedAnswerIncomplete((HttpStatusCode Status, string Json) response)
    {
        Assert.True(response.Status == HttpStatusCode.ServiceUnavailable, $"expected 503, got {(int)response.Status}: {response.Json}");
        using var doc = JsonDocument.Parse(response.Json);
        Assert.False(doc.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("payroll-correction-saved-answer-incomplete", doc.RootElement.GetProperty("kind").GetString());
        var error = doc.RootElement.GetProperty("error").GetString()!;
        Assert.Contains("The correction is saved", error);
        Assert.Contains("same token", error);
        return (TokenIn(response.Json), doc.RootElement.GetProperty("correctionId").GetGuid());
    }

    /// <summary>
    /// The caller goes away while the delivery is being read: the request ends as cancelled, and nothing is logged or answered
    /// as a failed read. The read is held by a lock on its table until the caller has cancelled.
    ///
    /// <para><b>Kind GUARD.</b> Mutation: catch the cancellation in <c>AnswerAsync</c> too: the request ends with an answer.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GUARD")]
    public async Task CancelledWhileDeliveryIsRead_StaysCancelled()
    {
        var employeeId = await SeedCorrectableJuneAsync("CANCEL");
        var token = Guid.NewGuid();
        var first = await _fx.RecalculateMonthAsync(employeeId, Jun, token);
        Assert.True(first.Status == HttpStatusCode.OK, first.Json);
        var ending = new RequestEnding();
        var logs = new OvertimeSelfDecisionFixture.CapturingLogProvider();
        await using var host = HostWith(services =>
        {
            services.AddSingleton<IStartupFilter>(ending);
            services.AddSingleton<ILoggerProvider>(logs);
        });
        var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, CorrectionCaller.Route)
        {
            Content = JsonContent.Create(CorrectionCaller.Body(employeeId, Jun, token)),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", MintGlobalAdminToken());
        using var caller = new CancellationTokenSource();

        await using var conn = _fx.Db.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using (var cmd = new NpgsqlCommand("LOCK TABLE payroll_deliveries IN ACCESS EXCLUSIVE MODE", conn, tx))
            await cmd.ExecuteNonQueryAsync();
        var repeat = client.SendAsync(request, caller.Token);
        Assert.True(
            await PriorMonthExportRaceTests.WaitUntilAsync(
                async () => await _fx.CountAsync(
                    """
                    SELECT COUNT(*) FROM pg_stat_activity
                    WHERE datname = current_database() AND pid <> pg_backend_pid() AND wait_event_type = 'Lock'
                      AND query LIKE '%FROM payroll_deliveries%'
                    """) == 1,
                TimeSpan.FromSeconds(30), () => repeat.IsCompleted),
            "the repeat was never seen reading the delivery");
        caller.Cancel();

        var ended = await ending.Exception.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(ended is OperationCanceledException, $"expected a cancelled request, got: {ended?.ToString() ?? "an answer"}");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repeat);
        Assert.DoesNotContain(logs.Snapshot(), l => l.Message.Contains("could not be read", StringComparison.Ordinal));
    }

    /// <summary>How the host's request ended: its exception, or null when it was answered.</summary>
    private sealed class RequestEnding : IStartupFilter
    {
        private readonly TaskCompletionSource<Exception?> _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<Exception?> Exception => _ended.Task;

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, rest) =>
            {
                try
                {
                    await rest(context);
                    _ended.TrySetResult(null);
                }
                catch (Exception ex)
                {
                    _ended.TrySetResult(ex);
                    throw;
                }
            });
            next(app);
        };
    }

    private WebApplicationFactory<RetroactiveCorrectionService> HostWith(Action<IServiceCollection> configure) =>
        _fx.StubHost.WithWebHostBuilder(builder => builder.ConfigureTestServices(configure));

    /// <summary>
    /// P-7: <c>POST /api/payroll/export-corrections</c>, which formatted whatever lines the caller typed, is removed.
    ///
    /// <para><b>Red conditions</b> (RED): today the route answers 200 with the SLS text, so "expected 404, got 200" fails.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task ExportCorrectionsRoute_IsGone()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/payroll/export-corrections")
        {
            Content = JsonContent.Create(new
            {
                correctionLines = new[]
                {
                    new CorrectionExportLine
                    {
                        EmployeeId = "EMP-S153-TOK-TYPED", WageType = "SLS_0110", PeriodStart = Jun,
                        PeriodEnd = new DateOnly(2026, 6, 30), OkVersion = "OK26",
                        OriginalHours = 1m, OriginalAmount = 0m, CorrectedHours = 2m, CorrectedAmount = 0m,
                        DifferenceHours = 1m, DifferenceAmount = 0m,
                    },
                },
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", MintGlobalAdminToken());

        var response = await _fx.StubHost.CreateClient().SendAsync(request);

        Assert.True(response.StatusCode == HttpStatusCode.NotFound,
            $"expected 404, got {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }
}
