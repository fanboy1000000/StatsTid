using System.Net;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S152 / 15230-T, the facts that hold before TASK-15230 and must keep holding (AC-13, AC-14). Each names the
/// mutation that trips it. Docker-gated: CI-verified, never locally green.
/// </summary>
[Trait("Category", "Docker")]
public sealed class AgreementQuotaGuardTests : AgreementQuotaFixture
{
    /// <summary>
    /// AC-13. A draft beside an ACTIVE row: flag true, all three writes 409, nothing written.
    /// <para><b>Kind: GATE</b> (the 409's body is new in TASK-15230). <b>Red conditions</b> (mutation): drop the "is this the ACTIVE row" test from
    /// the shared rule, so any draft may edit: "draft beside the ACTIVE row: entitlementsReadOnly must be true",
    /// or, when only the writes drop it, "draft beside the ACTIVE row: create: expected 409, got 201".</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task DraftBesideActive_Refused_NothingWritten()
    {
        using var client = AdminAt(Today);
        var code = UniqueCode("Q_BESIDE_");
        var (first, firstVersion) = await CreateDraftAsync(client, ConfigBody(code));
        var quota = await CreateQuotaAsync(client, first, Quota("CHILD_SICK"), "lone draft creates");
        await PublishOkAsync(client, first, firstVersion, PreviousMonday);
        var (draft, _) = await CreateDraftAsync(client, ConfigBody(code));

        await AssertMayNotEditAsync(client, draft, code, quota, "CHILD_SICK", 1, activeConfigId: first,
            "draft beside the ACTIVE row");
    }

    /// <summary>
    /// AC-14, the other route's own checks (the reference the agreement route is compared with).
    /// <para><b>Kind: GUARD</b>. <b>Red conditions</b> (mutation): remove that route's range check: the -5 row
    /// fails with "other route: expected 400, got 201". Remove its VACATION check: "expected 422, got 500".</para>
    /// </summary>
    [Theory]
    [Trait("S152", "GUARD")]
    [InlineData("CHILD_SICK", -5, 1, 400, "AnnualQuota must be >= 0")]
    [InlineData("VACATION", 25, 1, 422, "VACATION reset_month must be 9 (the statutory 1 Sep – 31 Aug ferieår).")]
    public async Task OtherRoute_BadNumber_Refused_NothingStored(
        string type, int annualQuota, int resetMonth, int status, string error)
    {
        using var client = AdminAt(Today);
        var code = UniqueCode("Q_TWIN_");

        using var response = await SendAsync(client, HttpMethod.Post, "/api/admin/entitlement-configs",
            TwinQuota(code, type, annualQuota, resetMonth: resetMonth));
        var root = await ExpectAsync(response, (HttpStatusCode)status, "other route");

        Assert.Equal(error, root.GetProperty("error").GetString());
        Assert.Equal("rows=[] audit=0 events=0", await QuotaStateAsync(code));
    }

    /// <summary>
    /// AC-14, change of a vacation quota to start month 1: 422 on both routes with one body, row untouched.
    /// <para><b>Kind: GUARD</b>. <b>Red conditions</b> (mutation): remove the reset-month immutability check from
    /// the agreement route's change: "agreement route: expected 422, got 500". Adding the create-time VACATION
    /// check to one route's change only fails the body equality.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task Change_VacationStartMonth1_422OnBothRoutes_NothingStored()
    {
        using var client = AdminAt(Today);
        var code = UniqueCode("Q_VAC_");
        var (draft, _) = await CreateDraftAsync(client, ConfigBody(code));
        var quota = await CreateQuotaAsync(client, draft, Quota("VACATION", annualQuota: 25m), "create");
        var before = await QuotaStateAsync(code);

        using var twin = await SendAsync(client, HttpMethod.Put, $"/api/admin/entitlement-configs/{quota}",
            TwinQuota(code, "VACATION", annualQuota: 25m, resetMonth: 1), 1);
        var twinBody = await ExpectAsync(twin, HttpStatusCode.UnprocessableEntity, "other route");

        using var own = await SendAsync(client, HttpMethod.Put, ChildUrl(draft, quota),
            Quota("VACATION", annualQuota: 25m, resetMonth: 1), 1);
        var ownBody = await ExpectAsync(own, HttpStatusCode.UnprocessableEntity, "agreement route");

        Assert.Equal(twinBody.GetRawText(), ownBody.GetRawText());
        Assert.Equal(before, await QuotaStateAsync(code));
    }

    /// <summary>
    /// AC-14, the boundary: 0 is a legal quota and carry-over on the agreement's own route.
    /// <para><b>Kind: GUARD</b>. <b>Red conditions</b> (mutation): write the new check as "must be above 0":
    /// "agreement route: expected 201, got 400".</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task Create_ZeroQuota_Accepted()
    {
        using var client = AdminAt(Today);
        var code = UniqueCode("Q_ZERO_");
        var (draft, _) = await CreateDraftAsync(client, ConfigBody(code));

        using var response = await SendAsync(client, HttpMethod.Post, ChildUrl(draft),
            Quota("CHILD_SICK", annualQuota: 0m, carryoverMax: 0m));
        var root = await ExpectAsync(response, HttpStatusCode.Created, "agreement route");

        Assert.Equal(0m, root.GetProperty("annualQuota").GetDecimal());
    }
}
