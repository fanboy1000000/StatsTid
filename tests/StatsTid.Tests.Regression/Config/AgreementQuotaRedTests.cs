using System.Net;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S152 / 15230-T, the facts that fail before TASK-15230. Plain language: quotas belong to the agreement and OK
/// version. With an ACTIVE version, only that version edits them; with none, every draft may, and the version
/// check stops one draft from overwriting another. The agreement's own quota route refuses bad numbers exactly
/// as the other quota route does. Docker-gated: CI-verified, never locally green.
/// </summary>
[Trait("Category", "Docker")]
public sealed class AgreementQuotaRedTests : AgreementQuotaFixture
{
    /// <summary>
    /// AC-13. Two drafts and no ACTIVE row: both have the flag false and can create, change and delete, and they
    /// see the same quota.
    /// <para><b>Kind: RED</b>. <b>Red conditions:</b> the base refuses as soon as a second row shares the key,
    /// so it fails with "first draft: entitlementsReadOnly must be false".</para>
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task TwoDrafts_NoActive_BothMayEdit()
    {
        using var client = AdminAt(Today);
        var code = UniqueCode("Q_TWO_");
        var (first, _) = await CreateDraftAsync(client, ConfigBody(code));
        var (second, _) = await CreateDraftAsync(client, ConfigBody(code));

        await AssertMayEditAsync(client, first, "CHILD_SICK", "first draft");
        await AssertMayEditAsync(client, second, "SPECIAL_HOLIDAY", "second draft");
    }

    /// <summary>
    /// AC-13. The second draft changes a quota; the first draft, still holding version 1, is refused 412 on
    /// change and delete, and the second draft's number stands.
    /// <para><b>Kind: RED</b>. <b>Red conditions:</b> the base answers 409 (read-only) for the wrong cause and
    /// never reaches the version check: it fails with "first draft creates: expected 201, got 409".</para>
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task TwoDrafts_StaleWrite_412_TheOtherDraftsNumberStands()
    {
        using var client = AdminAt(Today);
        var code = UniqueCode("Q_STALE_");
        var (first, _) = await CreateDraftAsync(client, ConfigBody(code));
        var (second, _) = await CreateDraftAsync(client, ConfigBody(code));
        var quota = await CreateQuotaAsync(client, first, Quota("CHILD_SICK", annualQuota: 1m), "first draft creates");

        using (var put = await SendAsync(client, HttpMethod.Put, ChildUrl(second, quota), Quota("CHILD_SICK", annualQuota: 2m), 1))
            await ExpectAsync(put, HttpStatusCode.OK, "second draft changes");
        var before = await QuotaStateAsync(code);

        using (var stale = await SendAsync(client, HttpMethod.Put, ChildUrl(first, quota), Quota("CHILD_SICK", annualQuota: 3m), 1))
        {
            var root = await ExpectAsync(stale, HttpStatusCode.PreconditionFailed, "first draft changes with version 1");
            Assert.Equal(1L, root.GetProperty("expectedVersion").GetInt64());
            Assert.Equal(2L, root.GetProperty("actualVersion").GetInt64());
        }
        using (var staleDelete = await SendAsync(client, HttpMethod.Delete, ChildUrl(first, quota), ifMatch: 1))
            await ExpectAsync(staleDelete, HttpStatusCode.PreconditionFailed, "first draft deletes with version 1");

        Assert.Equal(before, await QuotaStateAsync(code));
        Assert.Equal(2m, await ScalarAsync<decimal>(
            "SELECT annual_quota FROM entitlement_configs WHERE config_id = @id", ("id", quota)));
    }

    /// <summary>
    /// AC-13 and C6, through publish. Publishing one draft locks the other, with the 409 body naming the ACTIVE
    /// row; publishing that other one as successor moves the right to edit to it.
    /// <para><b>Kind: RED</b>. <b>Red conditions:</b> the base locks the ACTIVE row too once a second row
    /// exists: it fails with "published row: entitlementsReadOnly must be false".</para>
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task Publish_OnlyTheActiveRowEdits_TheOthersAreRefusedNamingIt()
    {
        using var client = AdminAt(Today);
        var code = UniqueCode("Q_PUB_");
        var (first, firstVersion) = await CreateDraftAsync(client, ConfigBody(code));
        var quota = await CreateQuotaAsync(client, first, Quota("CHILD_SICK"), "lone draft creates");
        var (second, secondVersion) = await CreateDraftAsync(client, ConfigBody(code));

        await PublishOkAsync(client, first, firstVersion, PreviousMonday);
        await AssertMayEditAsync(client, first, "SPECIAL_HOLIDAY", "published row");
        await AssertMayNotEditAsync(client, second, code, quota, "CHILD_SICK", 1, first, "draft beside the ACTIVE row");

        await PublishOkAsync(client, second, secondVersion, TodayText);
        await AssertMayEditAsync(client, second, "CARE_DAY", "successor");
        await AssertMayNotEditAsync(client, first, code, quota, "CHILD_SICK", 1, second, "superseded row");
    }

    /// <summary>
    /// AC-13, through archive (only a draft can be archived). With no ACTIVE row, archiving one draft leaves
    /// the other editing; for the archived row the flag and the writes still agree (C6).
    /// <para><b>Kind: RED</b>. <b>Red conditions:</b> the base counts the archived row too: it fails with
    /// "remaining draft: entitlementsReadOnly must be false".</para>
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task ArchiveOneDraft_NoActive_TheOtherStillEdits()
    {
        using var client = AdminAt(Today);
        var code = UniqueCode("Q_ARC_");
        var (kept, _) = await CreateDraftAsync(client, ConfigBody(code));
        var (archived, archivedVersion) = await CreateDraftAsync(client, ConfigBody(code));
        using (var archive = await SendAsync(client, HttpMethod.Post, $"/api/agreement-configs/{archived}/archive", ifMatch: archivedVersion))
            await ExpectAsync(archive, HttpStatusCode.OK, "archive of a draft");

        await AssertMayEditAsync(client, kept, "CHILD_SICK", "remaining draft");

        // Neither the spec nor C6 says whether an archived row may edit when nothing is ACTIVE; C6 does say the
        // flag and the writes agree.
        var flag = await ReadOnlyFlagAsync(client, archived);
        using var create = await SendAsync(client, HttpMethod.Post, ChildUrl(archived), Quota("CARE_DAY"));
        Assert.Equal(flag ? HttpStatusCode.Conflict : HttpStatusCode.Created, create.StatusCode);
    }

    /// <summary>
    /// AC-14 on the agreement's own route, create: the status, the body is the other route's, nothing stored.
    /// <para><b>Kind: RED</b>. <b>Red conditions:</b> the base has no number check there: the negative numbers
    /// and months 0 and 13 fail with "agreement route: expected 400, got 201"; VACATION month 1 hits the
    /// database check and fails with "agreement route: expected 422, got 500".</para>
    /// </summary>
    [Theory]
    [Trait("S152", "RED")]
    [InlineData("CHILD_SICK", -5, 0, 1, null, 400)]
    [InlineData("CHILD_SICK", 2, -1, 1, null, 400)]
    [InlineData("CHILD_SICK", 2, 0, 13, null, 400)]
    [InlineData("CHILD_SICK", 2, 0, 0, null, 400)]
    [InlineData("CHILD_SICK", 2, 0, 1, -1, 400)]
    [InlineData("VACATION", 25, 5, 1, null, 422)]
    public async Task Create_BadNumber_AnswersAsTheOtherRoute_NothingStored(
        string type, int annualQuota, int carryoverMax, int resetMonth, int? minAge, int status)
    {
        using var client = AdminAt(Today);
        var code = UniqueCode("Q_NUM_");
        var (draft, _) = await CreateDraftAsync(client, ConfigBody(code));

        using var twin = await SendAsync(client, HttpMethod.Post, "/api/admin/entitlement-configs",
            TwinQuota(code, type, annualQuota, carryoverMax, resetMonth, minAge));
        var twinBody = await ExpectAsync(twin, (HttpStatusCode)status, "other route");

        using var own = await SendAsync(client, HttpMethod.Post, ChildUrl(draft),
            Quota(type, annualQuota, carryoverMax, resetMonth, minAge));
        var ownBody = await ExpectAsync(own, (HttpStatusCode)status, "agreement route");

        Assert.Equal(twinBody.GetRawText(), ownBody.GetRawText());
        Assert.Equal("rows=[] audit=0 events=0", await QuotaStateAsync(code));
    }

    /// <summary>
    /// AC-14 on the agreement's own route, change: same status and body as the other route on the same row, and
    /// the row is untouched.
    /// <para><b>Kind: RED</b>. <b>Red conditions:</b> the base stores the number: it fails with "agreement
    /// route: expected 400, got 200".</para>
    /// </summary>
    [Theory]
    [Trait("S152", "RED")]
    [InlineData(-5, 0, null)]
    [InlineData(2, -1, null)]
    [InlineData(2, 0, -1)]
    public async Task Change_BadNumber_AnswersAsTheOtherRoute_NothingStored(int annualQuota, int carryoverMax, int? minAge)
    {
        using var client = AdminAt(Today);
        var code = UniqueCode("Q_NUMC_");
        var (draft, _) = await CreateDraftAsync(client, ConfigBody(code));
        var quota = await CreateQuotaAsync(client, draft, Quota("CHILD_SICK"), "create");
        var before = await QuotaStateAsync(code);

        using var twin = await SendAsync(client, HttpMethod.Put, $"/api/admin/entitlement-configs/{quota}",
            TwinQuota(code, "CHILD_SICK", annualQuota, carryoverMax, minAge: minAge), 1);
        var twinBody = await ExpectAsync(twin, HttpStatusCode.BadRequest, "other route");

        using var own = await SendAsync(client, HttpMethod.Put, ChildUrl(draft, quota),
            Quota("CHILD_SICK", annualQuota, carryoverMax, minAge: minAge), 1);
        var ownBody = await ExpectAsync(own, HttpStatusCode.BadRequest, "agreement route");

        Assert.Equal(twinBody.GetRawText(), ownBody.GetRawText());
        Assert.Equal(before, await QuotaStateAsync(code));
    }
}
