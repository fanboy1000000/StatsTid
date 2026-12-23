using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.Tests.Regression.Overtime;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S153 / TASK-15313-T (P-14, P-14b "nothing is read"; contract C7) — the two refusals answer on a payroll host whose
/// database cannot be reached, so they read nothing from it. The control shows that on this host a correction which is not
/// refused does fail. No database and no Docker needed. (The access-log line written after the answer fails silently.)
///
/// <para><b>Red conditions</b> (RED): today both refusals read the database first (the departed-person read, then the token
/// lookup), so each request ends in an unhandled Npgsql connection error instead of a 403. Mutation: read the export record
/// before the check.</para>
/// </summary>
public sealed class CorrectionOwnMonthNothingReadTests
{
    private const string Unreachable = "Host=localhost;Port=1;Database=na;Username=na;Password=na;Timeout=1;Command Timeout=1";
    private const string Self = "EMP-S153-NOREAD";
    private static readonly DateOnly Jun = new(2026, 6, 1);

    private static async Task<(HttpStatusCode Status, string Json)> PostAsync(string bearer, string employeeId)
    {
        await using var factory = new PayrollHostFactory(Unreachable, new RuleRegistry().GetAll());
        return await CorrectionCaller.PostNeverThrowAsync(
            factory.CreateClient(), bearer, CorrectionCaller.Body(employeeId, Jun, Guid.NewGuid()));
    }

    [Fact]
    [Trait("S153", "RED")]
    public async Task OwnMonth_Is403_WithoutReadingTheDatabase() =>
        CorrectionCaller.AssertRefused(
            await PostAsync(CorrectionCaller.SignIn(Self), Self), CorrectionCaller.OwnMonthReason);

    [Theory]
    [Trait("S153", "RED")]
    [InlineData("null")]
    [InlineData("empty")]
    [InlineData("blank")]
    public async Task CallerWithoutId_Is403_WithoutReadingTheDatabase(string id) =>
        CorrectionCaller.AssertRefused(
            await PostAsync(CorrectionCaller.SignInWithoutId(id), Self), CorrectionCaller.NoIdReason);

    /// <summary>
    /// Both refusals are logged as a warning with the clause <c>own-month-correction</c> and the id of the caller, as the
    /// sign-in gave it (C7; ruling 15313-c1, 3).
    ///
    /// <para><b>Kind GUARD.</b> Mutations: drop the log line; log it as information; leave the actor out.</para>
    /// </summary>
    [Theory]
    [Trait("S153", "GUARD")]
    [InlineData("own", Self)]
    [InlineData("null", "(null)")]
    [InlineData("empty", "")]
    [InlineData("blank", "   ")]
    public async Task Refusal_IsLoggedAsAWarning_WithTheClauseAndTheActor(string caller, string actor)
    {
        var logs = new OvertimeSelfDecisionFixture.CapturingLogProvider();
        await using var factory = new PayrollHostFactory(Unreachable, new RuleRegistry().GetAll());
        await using var host = factory.WithWebHostBuilder(b =>
            b.ConfigureTestServices(services => services.AddSingleton<ILoggerProvider>(logs)));

        var response = await CorrectionCaller.PostNeverThrowAsync(
            host.CreateClient(),
            caller == "own" ? CorrectionCaller.SignIn(Self) : CorrectionCaller.SignInWithoutId(caller),
            CorrectionCaller.Body(Self, Jun, Guid.NewGuid()));

        CorrectionCaller.AssertRefused(
            response, caller == "own" ? CorrectionCaller.OwnMonthReason : CorrectionCaller.NoIdReason);
        var line = Assert.Single(logs.Snapshot(), l => l.Message.Contains("own-month-correction", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Contains($"Actor={actor} Role=", line.Message);
    }

    /// <summary>
    /// The all-zero token, what a client sends when it never set one, is refused with the other checks of the body: 400,
    /// before the caller is looked at and before anything is read (C7 row 1; ruling 15313-c1, 4). Otherwise every later
    /// correction of the month would be answered with the first one's result.
    ///
    /// <para><b>Red conditions</b> (RED): at c946dd37 it is an ordinary token: "expected 400, got 500" (the lookup fails
    /// here) and, for one's own month, "expected 400, got 403".</para>
    /// </summary>
    [Theory]
    [Trait("S153", "RED")]
    [InlineData("ADMIN-S153")]
    [InlineData(Self)]
    public async Task AllZeroToken_Is400_BeforeAnythingElse(string caller)
    {
        await using var factory = new PayrollHostFactory(Unreachable, new RuleRegistry().GetAll());

        var response = await CorrectionCaller.PostNeverThrowAsync(
            factory.CreateClient(), CorrectionCaller.SignIn(caller), CorrectionCaller.Body(Self, Jun, Guid.Empty));

        Assert.True(response.Status == HttpStatusCode.BadRequest, $"expected 400, got {(int)response.Status}: {response.Json}");
        using var doc = JsonDocument.Parse(response.Json);
        Assert.False(doc.RootElement.GetProperty("success").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("error").GetString()));
        Assert.Equal("payroll-correction-token-not-accepted", doc.RootElement.GetProperty("kind").GetString());
    }

    /// <summary>The control: another person's month on the same host fails, because the database is really absent.</summary>
    [Fact]
    [Trait("S153", "GUARD")]
    public async Task Control_AnotherPersonsMonth_FailsOnThisHost()
    {
        var response = await PostAsync(CorrectionCaller.SignIn("ADMIN-S153"), Self);

        Assert.True((int)response.Status >= 500, $"expected a failure, got {(int)response.Status}: {response.Json}");
    }
}
