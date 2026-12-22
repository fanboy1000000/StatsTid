using System.Net;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S152 / TASK-15210 (w0.md ruling 20): the control of the refusal facts. They compare
/// <see cref="SkemaCellClearTestBase.StoredStateAsync"/> before and after; here a send and an approval that succeed on
/// the same month must show in it, or an unchanged state would prove nothing.
///
/// <para><b>CI-pending</b> (Docker).</para>
/// </summary>
[Trait("Category", "Docker")]
[Trait("S152", "GUARD")]
public sealed class StoredStateControlTests : WorkClockTestBase, IClassFixture<SkemaCellClearFixture>
{
    private static readonly string[] ADecision = ["approvalAudit", "audit", "outbox", "periods"];

    public StoredStateControlTests(SkemaCellClearFixture fx) : base(fx) { }

    /// <summary><b>Red conditions</b> (mutation): drop one of the four parts from the state; it is missing from the
    /// changed parts. Compare the outbox by event id alone; the changed payload is not seen.</summary>
    [Fact]
    public async Task ASend_Shows_AndSoDoAChangedAndADeletedOutboxRow()
    {
        var (emp, _) = await SeedMonthAsync((GoodStart, GoodEnd));
        var before = await StoredStateAsync(emp);

        await AssertStatusAsync(await SendAsync(emp), HttpStatusCode.OK, "the send");
        var sent = await StoredStateAsync(emp);
        Assert.Equal(ADecision, ChangedParts(before, sent));

        const string itsRows = "WHERE stream_id LIKE 'approval-' || @e || '-%'";
        await ExecAsync("UPDATE outbox_events SET event_payload = event_payload || '{\"tampered\":true}'::jsonb " + itsRows, ("e", emp));
        var tampered = await StoredStateAsync(emp);
        Assert.Contains("outbox", ChangedParts(sent, tampered));

        await ExecAsync("DELETE FROM outbox_events " + itsRows, ("e", emp));
        Assert.Contains("outbox", ChangedParts(tampered, await StoredStateAsync(emp)));
    }

    /// <summary><b>Red conditions</b> (mutation): as above, for the approval.</summary>
    [Fact]
    public async Task AnApproval_Shows()
    {
        var (emp, leader) = await SeedMonthAsync((GoodStart, GoodEnd));
        await InsertPeriodAsync(emp, "EMPLOYEE_APPROVED", LeaderOrg, "HK");
        var before = await StoredStateAsync(emp);

        await AssertStatusAsync(await ApproveAsync(leader, emp), HttpStatusCode.OK, "the approval");

        Assert.Equal(ADecision, ChangedParts(before, await StoredStateAsync(emp)));
    }
}
