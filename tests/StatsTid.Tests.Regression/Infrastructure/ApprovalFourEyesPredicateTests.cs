using System.Data;
using Npgsql;
using NpgsqlTypes;
using StatsTid.Infrastructure;

namespace StatsTid.Tests.Regression.Infrastructure;

/// <summary>
/// <b>AC-12a — the four-eyes rule inside the SQL (RES-003 item 4: a rule written in two places needs each
/// copy tested).</b> The sender of a month cannot also sign it (approve or reject). The rule is enforced by
/// a C# guard at the endpoint and again by the predicate in the signature statement of
/// <see cref="ApprovalPeriodRepository.TryUpdateStatusConditionalAsync"/>
/// (<c>ApprovalPeriodRepository.cs:1955</c>: <c>COALESCE(t.employee_approved_by, t.submitted_by) IS DISTINCT
/// FROM @actorId</c>). The C# guard refuses first, so no endpoint test reaches the SQL's own LEGACY half, the
/// row with only <c>submitted_by</c> filled in. These facts call the repository directly, below the endpoint.
///
/// <para><b>Docker-gated; CI-pending</b> (Docker is unavailable on the dev machine). Uses the shared
/// real-<c>init.sql</c> fixture of <see cref="ApprovalPeriodSendPrimitivesTests"/>.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class ApprovalFourEyesPredicateTests : IClassFixture<ApprovalPeriodSendPrimitivesFixture>
{
    private const string Sender = "s148_fe_sender";
    private const string Other = "s148_fe_other";
    private static readonly DateOnly MarchStart = new(2026, 3, 1);
    private static readonly DateOnly MarchEnd = new(2026, 3, 31);

    private readonly ApprovalPeriodSendPrimitivesFixture _fx;
    private readonly ApprovalPeriodRepository _repo;

    public ApprovalFourEyesPredicateTests(ApprovalPeriodSendPrimitivesFixture fx)
    {
        _fx = fx;
        _repo = new ApprovalPeriodRepository(fx.Factory);
    }

    /// <summary>
    /// <b>AC-12a — kind R, regression pin, holds today.</b> A legacy month row (<c>SUBMITTED</c>,
    /// <c>submitted_by</c> = the sender, <c>employee_approved_by</c> NULL, seeded by SQL). Approving as the
    /// sender returns <c>null</c> and leaves the row <c>SUBMITTED</c> with <c>approved_by</c> NULL; approving
    /// the same row as a different actor, in its own transaction, returns <c>"SUBMITTED"</c> and leaves the
    /// row <c>APPROVED</c> with <c>approved_by</c> = that actor.
    ///
    /// <para><b>Red conditions (Docker; argued).</b> Holds today. The discriminating assertion is the first
    /// call's <c>Assert.Null</c>: with the legacy half dropped (<c>COALESCE(t.employee_approved_by,
    /// t.submitted_by)</c> reduced to <c>t.employee_approved_by</c>), <c>NULL IS DISTINCT FROM sender</c> is
    /// true, the UPDATE would run, the call would return <c>"SUBMITTED"</c> and the row would be
    /// <c>APPROVED</c> by the sender. The second call's <c>"SUBMITTED"</c> fails if the predicate refused
    /// every actor on a legacy row.</para>
    /// </summary>
    [Fact]
    public async Task LegacySubmittedByActor_Refused_DifferentActor_Admitted()
    {
        var periodId = await SeedLegacySubmittedRowAsync("s148_fe_legacy");

        // Refused: the sender signs their own month. Own transaction, ended before the next call
        // (a refusal keeps the row lock to the end of the transaction, ApprovalPeriodRepository.cs:1933-1941).
        await using (var conn = _fx.Factory.Create())
        {
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            var refused = await _repo.TryUpdateStatusConditionalAsync(
                conn, tx, periodId, "APPROVED", new[] { "SUBMITTED" }, Sender);
            Assert.Null(refused);
            await tx.CommitAsync();
        }
        var (statusAfterRefusal, approvedByAfterRefusal) = await ReadRowAsync(periodId);
        Assert.Equal("SUBMITTED", statusAfterRefusal);
        Assert.Null(approvedByAfterRefusal);

        // Admitted: a different actor on the same row.
        await using (var conn = _fx.Factory.Create())
        {
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            var admitted = await _repo.TryUpdateStatusConditionalAsync(
                conn, tx, periodId, "APPROVED", new[] { "SUBMITTED" }, Other);
            Assert.Equal("SUBMITTED", admitted?.PreviousStatus);
            await tx.CommitAsync();
        }
        var (statusAfterAdmit, approvedByAfterAdmit) = await ReadRowAsync(periodId);
        Assert.Equal("APPROVED", statusAfterAdmit);
        Assert.Equal(Other, approvedByAfterAdmit);
    }

    /// <summary>
    /// <b>The versions returned are those of the row the update wrote (ADR-019 D8, QUAL-309).</b> Another
    /// transaction has changed the month's status and raised its version, uncommitted; the status change under
    /// test waits for that row. After the commit it must report the other transaction's status and version as the
    /// previous ones. Both statement shapes: with the four-eyes rule (approve) and without it (reopen).
    ///
    /// <para><b>Red conditions (mutation).</b> Read the previous version without <c>FOR UPDATE</c>: it is 1
    /// where 2 is asserted.</para>
    /// </summary>
    [Theory]
    [InlineData("APPROVED")]
    [InlineData("DRAFT")]
    public async Task WaitsBehindAStatusChange_ReportsTheVersionThatChangeLeft(string to)
    {
        var periodId = await SeedLegacySubmittedRowAsync($"s152_wait_{to}");

        await using var side = _fx.Factory.Create();
        await side.OpenAsync();
        await using var sideTx = await side.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await using (var send = new NpgsqlCommand(
            "UPDATE approval_periods SET status = 'EMPLOYEE_APPROVED', employee_approved_by = submitted_by, version = version + 1 WHERE period_id = @id",
            side, sideTx))
        {
            send.Parameters.AddWithValue("id", periodId);
            Assert.Equal(1, await send.ExecuteNonQueryAsync());
        }

        await using var conn = _fx.Factory.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var waiting = _repo.TryUpdateStatusConditionalAsync(
            conn, tx, periodId, to, new[] { "SUBMITTED", "EMPLOYEE_APPROVED" }, Other);
        Assert.True(await IsBlockedByAsync(conn.ProcessID, side.ProcessID, waiting),
            "the status change did not wait for the row the other transaction holds");
        await sideTx.CommitAsync();

        Assert.Equal(new ApprovalStatusTransition("EMPLOYEE_APPROVED", 2, 3), await waiting);
        await tx.CommitAsync();
        Assert.Equal(to, (await ReadRowAsync(periodId)).Status);
    }

    // ── Seeding and reads ───────────────────────────────────────────────────────────────────

    /// <summary>A legacy row: <c>SUBMITTED</c>, <c>submitted_by</c> = <see cref="Sender"/>, no
    /// <c>employee_approved_by</c> (typed NULL: an untyped NULL fails 42P08). The columns are the init.sql
    /// ones, so the seed bypasses the send path on purpose.</summary>
    private async Task<Guid> SeedLegacySubmittedRowAsync(string employeeId)
    {
        await using var conn = _fx.Factory.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO approval_periods
                (employee_id, org_id, period_start, period_end, period_type, status, agreement_code, ok_version,
                 submitted_at, submitted_by, employee_approved_at, employee_approved_by)
            VALUES
                (@e, 'STY01', @s, @en, 'MONTHLY', 'SUBMITTED', 'HK', 'OK24', NOW(), @sb, NULL, @eab)
            RETURNING period_id
            """, conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("s", MarchStart);
        cmd.Parameters.AddWithValue("en", MarchEnd);
        cmd.Parameters.AddWithValue("sb", Sender);
        cmd.Parameters.Add(new NpgsqlParameter("eab", NpgsqlDbType.Text) { Value = DBNull.Value });
        var id = await cmd.ExecuteScalarAsync();
        Assert.NotNull(id);
        return (Guid)id!;
    }

    /// <summary>Waits, at most 10 seconds, until <paramref name="pid"/> is blocked by
    /// <paramref name="holder"/>; false when the call ends first.</summary>
    private async Task<bool> IsBlockedByAsync(int pid, int holder, Task call)
    {
        await using var conn = _fx.Factory.Create();
        await conn.OpenAsync();
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && !call.IsCompleted)
        {
            await using var cmd = new NpgsqlCommand("SELECT @holder = ANY(pg_blocking_pids(@pid))", conn);
            cmd.Parameters.AddWithValue("holder", holder);
            cmd.Parameters.AddWithValue("pid", pid);
            if ((bool)(await cmd.ExecuteScalarAsync())!)
                return true;
            await Task.Delay(50);
        }
        return false;
    }

    private async Task<(string Status, string? ApprovedBy)> ReadRowAsync(Guid periodId)
    {
        await using var conn = _fx.Factory.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT status, approved_by FROM approval_periods WHERE period_id = @id", conn);
        cmd.Parameters.AddWithValue("id", periodId);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1));
    }
}
