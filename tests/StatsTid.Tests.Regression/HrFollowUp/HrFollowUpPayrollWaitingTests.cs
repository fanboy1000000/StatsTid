using System.Net;

namespace StatsTid.Tests.Regression.HrFollowUp;

/// <summary>
/// S153 / TASK-15316 (PLAN-s153 C9; P-9) — payouts waiting for a pay code. In a file of its own:
/// these cases need TASK-15314's two inbox columns and go with it if it is cut.
///
/// <para>
/// <b>Red conditions (GATE).</b> Before TASK-15314 seeding fails on <c>column "missing_pay_code" of
/// relation "settlement_payroll_inbox" does not exist</c>; before TASK-15316 the route answers 404.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class HrFollowUpPayrollWaitingTests : HrPayrollUndeliveredFixture
{
    private const string PayCode = "VACATION_SETTLEMENT_PAYOUT, AC, OK24";

    /// <summary>A <c>RETRY_PENDING</c> row at <c>_EVENT</c>; a null code is an ordinary retry.</summary>
    private Task SeedRetryAsync(string employeeId, DateTimeOffset createdAt, string? payCode, int attempts = 0) => ExecAsync(
        """
        INSERT INTO settlement_payroll_inbox
            (source_event_id, employee_id, entitlement_type, entitlement_year, sequence, bucket,
             processing_status, attempts, last_error, created_at, updated_at, missing_pay_code, next_attempt_at)
        VALUES (gen_random_uuid(), @p0, @p1, 2024, 1, '_EVENT', 'RETRY_PENDING', @p2, 'RAW-WAITING', @p3, @p3, @p4, @p5)
        """,
        employeeId, Vacation, attempts, createdAt, payCode, Now.AddHours(1));

    /// <summary>Red conditions: map a waiting row to GIVEN_UP; drop the code; list an ordinary retry;
    /// drop the organisation filter for payouts; return <c>errorDetail</c> to HR.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task WaitingPayout_IsListedWithItsMissingPayCode()
    {
        await SeedEmployeeAsync("wait_a", OrgA);
        await SeedEmployeeAsync("wait_b", OrgB);
        await SeedEmployeeAsync("wait_retry", OrgA);
        foreach (var id in new[] { "wait_a", "wait_b", "wait_retry" })
            await SeedSettlementAsync(id);
        await SeedRetryAsync("wait_a", At("2025-11-08T23:30:00Z"), PayCode, attempts: 2);
        await SeedRetryAsync("wait_b", At("2025-11-10T09:00:00Z"), PayCode);
        await SeedRetryAsync("wait_retry", At("2025-11-10T10:00:00Z"), payCode: null, attempts: 3);

        var root = await ReadAsync(Hr());

        Assert.Equal(new[] { "wait_a" }, Employees(root));
        Assert.Equal(1, root.GetProperty("count").GetInt32());
        var item = Items(root)[0];
        Assert.Equal("PAYOUT", item.GetProperty("kind").GetString());
        Assert.Equal("WAITING_PAY_CODE", item.GetProperty("reason").GetString());
        Assert.Equal(PayCode, item.GetProperty("missingPayCode").GetString());
        Assert.Equal(2, item.GetProperty("attempts").GetInt32());
        Assert.Equal(3, item.GetProperty("daysWaiting").GetInt32());
        Assert.Equal(At("2025-11-08T23:30:00Z"), item.GetProperty("waitingSince").GetDateTimeOffset());
        Assert.Equal(Vacation, item.GetProperty("entitlementType").GetString());
        Assert.Equal(2024, item.GetProperty("entitlementYear").GetInt32());
        AssertNull(item, "year", "month", "errorDetail");

        var admin = await ReadAsync(Admin());
        Assert.Equal(new[] { "wait_a", "wait_b" }, Employees(admin));
        Assert.Equal("RAW-WAITING", Items(admin)[0].GetProperty("errorDetail").GetString());
    }

    /// <summary>C9 limits given-up payouts only: a waiting one clears itself once the code exists, also for
    /// someone who has left. Red conditions: apply the given-up rule to waiting payouts; filter on active
    /// people.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task WaitingPayout_OfSomeoneWhoHasLeft_IsShownToHr()
    {
        const string code = "VACATION_TERMINATION_PAYOUT, AC, OK24";
        await SeedEmployeeAsync("wait_left", OrgA);
        await MarkLeaverAsync("wait_left");
        await SeedSettlementAsync("wait_left", trigger: "TERMINATION", payoutDays: 0m);
        await SeedRetryAsync("wait_left", At("2025-11-10T09:00:00Z"), code);

        var item = Item(await ReadAsync(Hr()), "wait_left");

        Assert.Equal("WAITING_PAY_CODE", item.GetProperty("reason").GetString());
        Assert.Equal(code, item.GetProperty("missingPayCode").GetString());
    }

    /// <summary>The inbox still says "waiting" for the first two: the list reads the settlement row.
    /// Red conditions: read the inbox instead of the settlement row; keep a row that has been
    /// prepared.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task WaitingPayout_LeavesAtOnce_WhenSettledByHandReversedOrPrepared()
    {
        var ids = new[] { "w_hand", "w_rev", "w_prep", "w_stays" };
        var created = At("2025-11-07T09:00:00Z");
        foreach (var id in ids)
        {
            await SeedEmployeeAsync(id, OrgA);
            await SeedSettlementAsync(id);
            await SeedRetryAsync(id, created = created.AddHours(1), PayCode);
        }
        Assert.Equal(ids, Employees(await ReadAsync(Hr())));

        var request = new HttpRequestMessage(HttpMethod.Post,
            $"/api/vacation-settlements/w_hand/{Vacation}/2024/reconcile-payout");
        request.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        var reconciled = await Hr().SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, reconciled.StatusCode);
        await ExecAsync("UPDATE vacation_settlements SET settlement_state = 'REVERSED' WHERE employee_id = @p0", "w_rev");
        // Prepared: the line is written and the event row is finished, as payroll leaves it.
        await SeedPreparedLineAsync("w_prep");
        await ExecAsync(
            "UPDATE settlement_payroll_inbox SET processing_status = 'PROCESSED', processed_at = updated_at WHERE employee_id = @p0",
            "w_prep");

        Assert.Equal(new[] { "w_stays" }, Employees(await ReadAsync(Hr())));
        Assert.Equal(new[] { "w_stays" }, Employees(await ReadAsync(Admin())));
    }
}
