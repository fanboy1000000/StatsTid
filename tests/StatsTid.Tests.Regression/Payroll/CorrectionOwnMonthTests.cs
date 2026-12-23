using System.Net;
using static StatsTid.Tests.Regression.Payroll.FlexLedgerHostFixture;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S153 / TASK-15313-T (P-14, P-14b; contract C7 rows 2 and 3; owner ruling OQ-2) — nobody corrects their own month, and a
/// caller whose sign-in carries no id corrects nobody's. The departed employee's case is in
/// <c>RecalculateDepartedSelfTests</c>; "nothing is read first" is in <c>CorrectionOwnMonthNothingReadTests</c>.
/// Docker-gated: CI-verified.
/// </summary>
[Trait("Category", "Docker")]
public sealed class CorrectionOwnMonthTests : IClassFixture<FlexLedgerHostFixture>
{
    private static readonly DateOnly Jun = new(2026, 6, 1);

    private readonly FlexLedgerHostFixture _fx;

    public CorrectionOwnMonthTests(FlexLedgerHostFixture fixture) => _fx = fixture;

    private async Task<string> SeedEmployeeAsync(string tag, bool exported)
    {
        var employeeId = $"EMP-S153-OWN-{tag}-{Guid.NewGuid().ToString("N")[..6]}";
        await _fx.SeedEmployeeAsync(employeeId);
        await _fx.SeedApprovedMonthAsync(employeeId, Jun);
        await _fx.SeedWeekdayHoursAsync(employeeId, Jun, new DateOnly(2026, 6, 30));
        _fx.Engine.Configure(employeeId, Jun, closing: 0m);
        if (exported)
        {
            var response = await _fx.CalculateAndExportMonthAsync(employeeId, Jun);
            Assert.True(response.Status == HttpStatusCode.OK, $"seed export failed: {response.Json}");
        }
        return employeeId;
    }

    private Task<(HttpStatusCode Status, string Json)> PostAsync(string bearer, string employeeId, Guid token) =>
        CorrectionCaller.PostAsync(_fx.StubHost.CreateClient(), bearer, CorrectionCaller.Body(employeeId, Jun, token));

    private async Task<(int Events, int Audits, int Manifests, int Calls, ExportRecordRow? Record)> StateAsync(string id) =>
        (await _fx.CountCorrectionEventsAsync(id), await _fx.CountAuditRowsAsync(id, "RetroactiveCorrectionRequested"),
            await _fx.CountManifestsAsync(id), _fx.Engine.CallCountFor(id), await _fx.ReadRecordAsync(id, Jun));

    /// <summary>
    /// P-14: an employed GlobalAdmin asking to correct their own month is refused 403 with the same sentence whether or not
    /// the month was ever exported, and nothing is calculated or written.
    ///
    /// <para><b>Red conditions</b> (RED): today an exported month is corrected (200) and a never-exported one answers 422
    /// <c>payroll-not-exported</c>, so "expected 403" fails. Mutation: move the check after the export record is read: the
    /// never-exported case answers 422.</para>
    /// </summary>
    [Theory]
    [Trait("S153", "RED")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OwnMonth_Is403_SameAnswerExportedOrNot_NothingWritten(bool exported)
    {
        var self = await SeedEmployeeAsync("SELF", exported);
        var before = await StateAsync(self);

        var response = await PostAsync(CorrectionCaller.SignIn(self), self, Guid.NewGuid());

        CorrectionCaller.AssertRefused(response, CorrectionCaller.OwnMonthReason);
        Assert.Equal(before, await StateAsync(self));
    }

    /// <summary>
    /// P-14: with a token another administrator already used on this month, the employee themselves is still refused (the
    /// check comes before the token lookup) and gets none of the stored answer.
    ///
    /// <para><b>Red conditions</b> (RED): today 200 "Correction already processed", so "expected 403, got 200" fails.
    /// Mutation: put the check after the token lookup: 200.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task OwnMonth_UsedToken_Is403_NoStoredAnswer()
    {
        var self = await SeedEmployeeAsync("USED", exported: true);
        var token = Guid.NewGuid();
        var other = await PostAsync(MintGlobalAdminToken(), self, token);
        Assert.True(other.Status == HttpStatusCode.OK, other.Json);
        var before = await StateAsync(self);

        var response = await PostAsync(CorrectionCaller.SignIn(self), self, token);

        CorrectionCaller.AssertRefused(response, CorrectionCaller.OwnMonthReason);
        Assert.DoesNotContain("correctionLines", response.Json);
        Assert.Equal(before, await StateAsync(self));
    }

    /// <summary>
    /// P-14: another GlobalAdmin corrects the employee's month.
    ///
    /// <para><b>Kind GUARD</b> (holds today). Mutation: refuse every administrator.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GUARD")]
    public async Task AnotherAdministrator_CorrectsTheMonth_200()
    {
        var employeeId = await SeedEmployeeAsync("OTHER", exported: true);

        var response = await PostAsync(MintGlobalAdminToken(), employeeId, Guid.NewGuid());

        Assert.True(response.Status == HttpStatusCode.OK, $"expected 200, got {(int)response.Status}: {response.Json}");
        Assert.True(ReadCorrection(response.Json).Success);
        Assert.Equal(1, await _fx.CountCorrectionEventsAsync(employeeId));
    }

    /// <summary>
    /// P-14b: a sign-in that carries no id (none, empty or blank) is refused 403 for anyone's month: an exported one, a
    /// never-exported one, and a token already used. Nothing is written.
    ///
    /// <para><b>Red conditions</b> (RED): today the request is treated as somebody else's: exported month 200, never
    /// exported 422, used token 200 "Correction already processed", so "expected 403" fails. Mutations: treat a blank id
    /// as an id; put the check after the export record is read (422 for the never-exported month).</para>
    /// </summary>
    [Theory]
    [Trait("S153", "RED")]
    [InlineData("null", "exported")]
    [InlineData("null", "never-exported")]
    [InlineData("null", "used-token")]
    [InlineData("empty", "exported")]
    [InlineData("empty", "never-exported")]
    [InlineData("empty", "used-token")]
    [InlineData("blank", "exported")]
    [InlineData("blank", "never-exported")]
    [InlineData("blank", "used-token")]
    public async Task CallerWithoutId_Is403_ForAnyMonth_NothingWritten(string id, string month)
    {
        var employeeId = await SeedEmployeeAsync("NOID", exported: month != "never-exported");
        var token = Guid.NewGuid();
        if (month == "used-token")
        {
            var used = await PostAsync(MintGlobalAdminToken(), employeeId, token);
            Assert.True(used.Status == HttpStatusCode.OK, used.Json);
        }
        var before = await StateAsync(employeeId);

        var response = await PostAsync(CorrectionCaller.SignInWithoutId(id), employeeId, token);

        CorrectionCaller.AssertRefused(response, CorrectionCaller.NoIdReason);
        Assert.Equal(before, await StateAsync(employeeId));
    }
}
