using Npgsql;
using StatsTid.Integrations.Payroll.Services;
using static StatsTid.Tests.Regression.Payroll.FlexLedgerHostFixture;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S153 / TASK-15313-T (P-6b, different employees; contract C7) — both requests are held at the INSERT of the token: the
/// test keeps an uncommitted row with it in <c>payroll_corrections</c> until both are waiting on that row, then rolls back.
/// Both are therefore past every lookup made before the insert.
///
/// <para><b>Kind GATE</b> (names the new table). Without <c>ON CONFLICT DO NOTHING</c> the pair still gives 200 and 409: the
/// loser's error leads to the route's last token lookup. That mutation is caught by
/// <see cref="TryInsert_TokenTaken_IsFalse_AndKeepsTheFirst"/>.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class CorrectionTokenStoreRaceTests : IClassFixture<FlexLedgerHostFixture>
{
    private readonly FlexLedgerHostFixture _fx;

    public CorrectionTokenStoreRaceTests(FlexLedgerHostFixture fixture) => _fx = fixture;

    [Fact]
    [Trait("S153", "GATE")]
    public async Task BothPastTheLookups_InsertConflict_One200One409()
    {
        var a = await CorrectionTokenRaceTests.SeedCorrectableJuneAsync(_fx, "STORE-A");
        var b = await CorrectionTokenRaceTests.SeedCorrectableJuneAsync(_fx, "STORE-B");
        var token = Guid.NewGuid();

        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using (var cmd = new NpgsqlCommand(
            """
            INSERT INTO payroll_corrections (
                correction_id, idempotency_token, employee_id, year, month, answer, created_at)
            VALUES (gen_random_uuid(), @t, 'EMP-S153-STORE-HOLDER', 2020, 1, '{}', NOW())
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("t", token);
            await cmd.ExecuteNonQueryAsync();
        }

        var client = _fx.StubHost.CreateClient();
        var first = CorrectionTokenRaceTests.StartAsync(client, a, token);
        var second = CorrectionTokenRaceTests.StartAsync(client, b, token);
        var observed = await PriorMonthExportRaceTests.WaitUntilAsync(
            async () => await _fx.CountAsync(
                """
                SELECT COUNT(*) FROM pg_stat_activity
                WHERE datname = current_database() AND pid <> pg_backend_pid() AND wait_event_type = 'Lock'
                  AND query LIKE '%INSERT INTO payroll_corrections%'
                """) >= 2,
            TimeSpan.FromSeconds(30), () => first.IsCompleted || second.IsCompleted);
        await tx.RollbackAsync();
        var answers = await Task.WhenAll(first, second);

        Assert.True(observed, "both requests were never seen waiting on the token's insert. " +
            $"Answers: {answers[0].Json} | {answers[1].Json}");
        CorrectionTokenRaceTests.AssertOneWinnerOne409(answers, a, b);
        Assert.Equal(1, await _fx.CountAsync(
            "SELECT COUNT(*) FROM payroll_corrections WHERE idempotency_token = @t", ("t", token)));
        Assert.Equal(1, await _fx.CountCorrectionEventsAsync(a) + await _fx.CountCorrectionEventsAsync(b));
        Assert.Equal(1, await CorrectionCaller.CountMessagesAsync(_fx, a, b));
    }

    /// <summary>
    /// The store itself: a second insert of a token is answered false, not thrown, and the first row stays.
    ///
    /// <para><b>Kind GATE.</b> Mutation: drop <c>ON CONFLICT DO NOTHING</c>: the second call throws <c>23505</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task TryInsert_TokenTaken_IsFalse_AndKeepsTheFirst()
    {
        var store = new PayrollCorrectionRepository(_fx.Db);
        var token = Guid.NewGuid();
        StoredCorrection Row(string employeeId) =>
            new(Guid.NewGuid(), token, employeeId, 2026, 6, "{}", new DateTimeOffset(2026, 7, 1, 8, 0, 0, TimeSpan.Zero));
        var first = Row("EMP-S153-STORE-FIRST");

        Assert.True(await InsertAsync(first));
        Assert.False(await InsertAsync(Row("EMP-S153-STORE-SECOND")));

        Assert.Equal(first, await store.FindAsync(token, CancellationToken.None));

        async Task<bool> InsertAsync(StoredCorrection row)
        {
            await using var conn = _fx.Db.Create();
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();
            var inserted = await store.TryInsertAsync(conn, tx, row, CancellationToken.None);
            await tx.CommitAsync();
            return inserted;
        }
    }
}
