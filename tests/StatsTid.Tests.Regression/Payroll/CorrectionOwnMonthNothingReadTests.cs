using System.Net;
using StatsTid.RuleEngine.Api.Rules;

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

    /// <summary>The control: another person's month on the same host fails, because the database is really absent.</summary>
    [Fact]
    [Trait("S153", "GUARD")]
    public async Task Control_AnotherPersonsMonth_FailsOnThisHost()
    {
        var response = await PostAsync(CorrectionCaller.SignIn("ADMIN-S153"), Self);

        Assert.True((int)response.Status >= 500, $"expected a failure, got {(int)response.Status}: {response.Json}");
    }
}
