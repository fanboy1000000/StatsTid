using Npgsql;
using NpgsqlTypes;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;

namespace StatsTid.Tests.Regression.Migrations;

/// <summary>
/// S150 / TASK-15040-T (DV-12; the W2c adjudication's "TASK-15040-T" row) — the database stores an institution's
/// "pay 1:1 above the cap" choice and still refuses a value it does not know. Run on the FULL canonical schema.
///
/// <para><b>Plain language.</b> When a flex balance rises above the institution's plus cap, the institution decides
/// what happens to the hours above it: they lapse (<c>FORFEIT</c>) or they are paid one for one (<c>PAY_1_1</c>).
/// Until this sprint only <c>FORFEIT</c> could be stored, so no institution could choose payment even though the pay
/// branch was built. <c>local_agreement_profiles.flex_above_cap_action</c> now accepts both, and nothing else
/// (<c>PAYOUT</c>, the retired name, is refused). The profile writer's half (a save through the route) is
/// TASK-15041-T's.</para>
///
/// <para><b>Kind F, CI-pending (Docker, cannot run locally).</b> Red conditions: on master the column's CHECK reads
/// <c>IN ('FORFEIT')</c>, so the <c>PAY_1_1</c> row is refused (<c>23514</c>) and its <c>Assert.Equal(1, rows)</c> is never
/// reached. The <c>PAYOUT</c> row is red if the CHECK is dropped or widened (the insert is accepted and
/// <c>ThrowsAsync</c> fails). The <c>FORFEIT</c> row is kind R (already accepted on master).</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class ProfileFlexAboveCapActionCheckTests : IClassFixture<ProfileFlexAboveCapActionCheckTests.Db>
{
    public sealed class Db : IAsyncLifetime
    {
        internal TestFixtures.DockerHarness Harness { get; private set; } = null!;
        public async Task InitializeAsync()
        {
            Harness = await TestFixtures.DockerHarness.StartAsync();
            await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(Harness.ConnectionString);
        }
        public async Task DisposeAsync() => await Harness.DisposeAsync();
    }

    private readonly Db _db;
    private static int _row;

    public ProfileFlexAboveCapActionCheckTests(Db db) => _db = db;

    // STY01 is seeded by init.sql. Each row gets its own closed period (effective_to set), so the one-active-profile
    // partial unique index never decides the outcome.
    private async Task<int> InsertAsync(string? action)
    {
        var n = Interlocked.Increment(ref _row);
        await using var conn = new NpgsqlConnection(_db.Harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO local_agreement_profiles
                (org_id, agreement_code, ok_version, effective_from, effective_to, flex_above_cap_action, created_by)
            VALUES
                ('STY01', 'HK', 'OK26', @from, @to, @action, 'qa-s150')
            """, conn);
        var from = new DateOnly(2000, 1, 1).AddDays(n * 2);
        cmd.Parameters.AddWithValue("from", from);
        cmd.Parameters.AddWithValue("to", from.AddDays(1));
        cmd.Parameters.Add(new NpgsqlParameter("action", NpgsqlDbType.Text) { Value = (object?)action ?? DBNull.Value });
        return await cmd.ExecuteNonQueryAsync();
    }

    /// <summary><b>Kind F, CI-pending.</b> <c>PAY_1_1</c> is accepted (DV-12: the CHECK reads <c>IN ('FORFEIT', 'PAY_1_1')</c>).</summary>
    [Fact]
    public async Task FlexAboveCapAction_Pay11_IsAccepted() => Assert.Equal(1, await InsertAsync("PAY_1_1"));

    /// <summary><b>Kind R, CI-pending.</b> <c>FORFEIT</c> and the unset value (NULL: inherit) are still accepted.</summary>
    [Theory]
    [InlineData("FORFEIT")]
    [InlineData(null)]
    public async Task FlexAboveCapAction_ForfeitAndUnset_StillAccepted(string? action) =>
        Assert.Equal(1, await InsertAsync(action));

    /// <summary>
    /// <b>Kind F, CI-pending.</b> A value outside the vocabulary is refused (SQLSTATE 23514, constraint
    /// <c>local_agreement_profiles_flex_above_cap_action_check</c>): <c>PAYOUT</c>, and a lower-case <c>pay_1_1</c>.
    /// </summary>
    [Theory]
    [InlineData("PAYOUT")]
    [InlineData("pay_1_1")]
    public async Task FlexAboveCapAction_OutsideTheVocabulary_IsRefused(string action)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(() => InsertAsync(action));
        Assert.Equal("23514", ex.SqlState);
        Assert.Equal("local_agreement_profiles_flex_above_cap_action_check", ex.ConstraintName);
    }
}
