using System.Net;
using System.Text;
using System.Text.Json;
using Npgsql;
using StatsTid.SharedKernel.Security;
using Xunit;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S155 / 15504-T (criteria B-5, B-6; contract K2; <c>SYSTEM_TARGET.md:198</c> "Rejection must include a
/// reason"). The reason is trimmed, then judged, and the trimmed text is what is stored: empty, spaces only or
/// JSON null is 400 <c>reason_required</c>, above 1000 characters 400 <c>reason_too_long</c>. It is judged
/// after 428, 404, 403, 409, the access check and the employment bound, and before the version (412).
/// </summary>
[Trait("Category", "Docker")]
[Collection("SendCommandMatrix")]
public sealed class RejectReasonTests : MonthVersionTestBase
{
    private const string RequiredError = "reason_required";
    private const string RequiredMessage = "Skriv en begrundelse.";
    private const string TooLongError = "reason_too_long";
    private const string TooLongMessage = "Begrundelsen må højst være 1000 tegn.";

    public RejectReasonTests(SendCommandMatrixFixture fx) : base(fx) { }

    // ── B-5: the reason itself ───────────────────────────────────────────────────────────────────

    /// <summary><b>Red conditions.</b> Before 15504: "expected 400, got 200" (the month is rejected, spaces
    /// stored).</summary>
    [Theory]
    [Trait("S155", "RED")]
    [InlineData("empty", "")]
    [InlineData("spaces", "   ")]
    [InlineData("null", null)]
    public async Task NoReason_Is400_AndNothingIsWritten(string tag, string? reason)
        => await RefusedReasonAsync($"s155_rj_none_{tag}", reason, RequiredError, RequiredMessage);

    /// <summary><b>Red conditions.</b> Before 15504: "expected 400, got 200".</summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task Reason_Of1001Characters_Is400_AndNothingIsWritten()
        => await RefusedReasonAsync("s155_rj_long", new string('a', 1001), TooLongError, TooLongMessage);

    private async Task RefusedReasonAsync(string id, string? reason, string error, string message)
    {
        var month = await SentMonthAsync(id);
        var before = await SnapshotAsync(month.PeriodId, id);

        var rsp = await RejectAsync(Hr(id + "_boss"), month.PeriodId, month.IfMatch, ReasonBody(reason));

        var body = await BodyAsync(rsp, HttpStatusCode.BadRequest);
        Assert.Equal(error, body.GetProperty("error").GetString());
        Assert.Equal(message, body.GetProperty("message").GetString());
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, id));
    }

    /// <summary><b>Red conditions (mutation).</b> Refuse 1000 characters (<c>&gt;=</c>): 400.</summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task Reason_Of1000Characters_Passes_AndIsStored()
        => await StoredReasonAsync("s155_rj_1000", sent: new string('a', 1000), stored: new string('a', 1000));

    /// <summary><b>Red conditions.</b> Before 15504 the text is stored with its surrounding white space: the
    /// response reason differs from the trimmed text.</summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task Reason_IsStoredTrimmed()
        => await StoredReasonAsync("s155_rj_trim", sent: "  Mangler fredag \n", stored: "Mangler fredag");

    /// <summary>The length is judged after trimming.
    /// <para><b>Red conditions.</b> Before 15504 the padded text is stored. Judging the length before trimming
    /// (mutation): 400.</para></summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task Reason_Of1000Characters_WithSpacesAround_Passes_Trimmed()
        => await StoredReasonAsync(
            "s155_rj_1000pad", sent: "   " + new string('b', 1000) + "   ", stored: new string('b', 1000));

    private async Task StoredReasonAsync(string id, string sent, string stored)
    {
        var month = await SentMonthAsync(id);

        var rsp = await RejectAsync(Hr(id + "_boss"), month.PeriodId, month.IfMatch, ReasonBody(sent));

        var body = await BodyAsync(rsp, HttpStatusCode.OK);
        Assert.Equal(stored, body.GetProperty("reason").GetString());
        var row = (await ReadRowAsync(month.PeriodId))!;
        Assert.Equal("REJECTED", row.Status);
        Assert.Equal(stored, row.RejectionReason);
        Assert.Equal(stored, await ReadFirstAuditCommentAsync(month.PeriodId, "REJECTED"));
        Assert.Equal(stored, await RejectedEventReasonAsync(id));
    }

    /// <summary>A body without the field is refused by the framework before any check, as today (K2).
    /// <para><b>Red conditions (mutation).</b> Make <c>reason</c> optional: the month's other refusals, or the
    /// reason check, answer instead of the framework, or the month is rejected.</para></summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task NoReasonField_IsRefusedByTheFramework()
    {
        const string id = "s155_rj_nofield";
        var month = await SentMonthAsync(id);
        var before = await SnapshotAsync(month.PeriodId, id);

        try
        {
            var rsp = await RejectAsync(Hr(id + "_boss"), month.PeriodId, ifMatch: null, "{}");
            var raw = await rsp.Content.ReadAsStringAsync();
            Assert.True(rsp.StatusCode == HttpStatusCode.BadRequest, $"expected 400, got {(int)rsp.StatusCode}: {raw}");
        }
        catch (Microsoft.AspNetCore.Http.BadHttpRequestException)
        {
            // A test host may surface the binding failure as the exception (status 400) instead.
        }

        Assert.Equal(before, await SnapshotAsync(month.PeriodId, id));
    }

    // ── B-6: with an empty reason and another error ──────────────────────────────────────────────

    /// <summary><b>Red conditions.</b> Before 15504: "expected 400, got 412".</summary>
    [Theory]
    [Trait("S155", "RED")]
    [InlineData("empty", "", RequiredError)]
    [InlineData("long", "long", TooLongError)]
    public async Task BadReason_AndOldVersion_Is400(string tag, string reason, string error)
    {
        var id = $"s155_rj_stale_{tag}";
        var month = await SentMonthAsync(id);
        var before = await SnapshotAsync(month.PeriodId, id);

        var rsp = await RejectAsync(Hr(id + "_boss"), month.PeriodId, Stale,
            ReasonBody(reason == "long" ? new string('a', 1001) : reason));

        var body = await BodyAsync(rsp, HttpStatusCode.BadRequest);
        Assert.Equal(error, body.GetProperty("error").GetString());
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, id));
    }

    /// <summary><b>Red conditions (mutation).</b> Judge the reason first: 400 where 428 is asserted.</summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task EmptyReason_AndNoVersionHeader_Is428()
    {
        const string id = "s155_rj_428";
        var month = await SentMonthAsync(id);
        var before = await SnapshotAsync(month.PeriodId, id);

        var rsp = await RejectAsync(Hr(id + "_boss"), month.PeriodId, ifMatch: null, ReasonBody(""));

        await BodyAsync(rsp, (HttpStatusCode)428);
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, id));
    }

    /// <summary><b>Red conditions (mutation).</b> Judge the reason before the month is looked up: 400.</summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task EmptyReason_AndUnknownMonth_Is404()
        => await BodyAsync(
            await RejectAsync(Hr("s155_rj_404_boss"), Guid.NewGuid(), Stale, ReasonBody("")),
            HttpStatusCode.NotFound);

    /// <summary><b>Red conditions (mutation).</b> Judge the reason before the own-month rule: 400.</summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task EmptyReason_OnOnesOwnMonth_Is403()
    {
        const string id = "s155_rj_own";
        var month = await SentMonthAsync(id);
        var before = await SnapshotAsync(month.PeriodId, id);

        var rsp = await RejectAsync(Hr(id), month.PeriodId, month.IfMatch, ReasonBody(""));

        var body = await BodyAsync(rsp, HttpStatusCode.Forbidden);
        Assert.Equal("self-rejection is not permitted (segregation of duties)", body.GetProperty("reason").GetString());
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, id));
    }

    /// <summary><b>Red conditions (mutation).</b> Judge the reason before the four-eyes rule: 400.</summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task EmptyReason_BySender_Is403()
    {
        const string id = "s155_rj_sender";
        await SeedEmployeeAsync(id);
        await CoverMonthWithAbsencesAsync(id);
        var sender = Hr(id + "_boss");
        var month = await OkAsync(await PostSendAsync(sender, id));
        var before = await SnapshotAsync(month.PeriodId, id);

        var rsp = await RejectAsync(sender, month.PeriodId, month.IfMatch, ReasonBody(""));

        var body = await BodyAsync(rsp, HttpStatusCode.Forbidden);
        Assert.Equal(SenderReason, body.GetProperty("reason").GetString());
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, id));
    }

    /// <summary><b>Red conditions (mutation).</b> Judge the reason before the status: 400.</summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task EmptyReason_AndWrongStatus_Is409()
    {
        const string id = "s155_rj_409";
        var month = await DraftMonthAsync(id);
        var before = await SnapshotAsync(month.PeriodId, id);

        var rsp = await RejectAsync(Hr(id + "_boss"), month.PeriodId, month.IfMatch, ReasonBody(""));

        await BodyAsync(rsp, HttpStatusCode.Conflict);
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, id));
    }

    /// <summary>A leader who is not the approver gets 403; HR with access, the control, can reject the same
    /// month.
    /// <para><b>Red conditions (mutation).</b> Judge the reason before access: the leader gets 400.</para></summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task EmptyReason_AndNoAccess_Is403()
    {
        const string id = "s155_rj_noaccess";
        var month = await SentMonthAsync(id);
        var before = await SnapshotAsync(month.PeriodId, id);

        var rsp = await RejectAsync(
            ClientForRole(id + "_leader", StatsTidRoles.LocalLeader), month.PeriodId, month.IfMatch, ReasonBody(""));

        await BodyAsync(rsp, HttpStatusCode.Forbidden);
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, id));
        await OkAsync(await RejectAsync(Hr(id + "_boss"), month.PeriodId, month.IfMatch, ReasonBody("Ret fredag")));
    }

    /// <summary><b>Red conditions (mutation).</b> Judge the reason before the employment bound: 400.</summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task EmptyReason_AndMonthOutsideEmployment_Is422()
    {
        const string id = "s155_rj_422";
        var month = await SentMonthAsync(id);
        await SetEmploymentWindowAsync(id, start: null, end: new DateOnly(2026, 2, 28));
        await DeactivateEmployeeAsync(id);
        var before = await SnapshotAsync(month.PeriodId, id);

        var rsp = await RejectAsync(Hr(id + "_boss"), month.PeriodId, month.IfMatch, ReasonBody(""));

        await AssertEmploymentWindow422Async(rsp);
        Assert.Equal(before, await SnapshotAsync(month.PeriodId, id));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────

    private static string ReasonBody(string? reason) => JsonSerializer.Serialize(new { reason });

    private static Task<HttpResponseMessage> RejectAsync(HttpClient client, Guid periodId, string? ifMatch, string json)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/approval/{periodId}/reject")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        if (ifMatch is not null)
            Assert.True(request.Headers.TryAddWithoutValidation("If-Match", ifMatch));
        return client.SendAsync(request);
    }

    private async Task<string?> RejectedEventReasonAsync(string employeeId)
    {
        await using var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT event_payload->>'rejectionReason' FROM outbox_events
            WHERE stream_id = @s AND event_type = 'PeriodRejected'
            """, conn);
        cmd.Parameters.AddWithValue("s", StreamId(employeeId));
        return await cmd.ExecuteScalarAsync() as string;
    }
}
