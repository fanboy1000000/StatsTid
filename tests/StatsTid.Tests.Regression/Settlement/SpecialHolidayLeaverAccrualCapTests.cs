using System.Data;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Settlement;

/// <summary>
/// The SPECIAL_HOLIDAY (særlige feriedage) leaver end-cap on the settlement's §15 stk.2/§17 godtgørelse
/// close (ADR-040 D9, owner ruling OQ-1a of S137): earned stops at the last employed day. Særlige
/// feriedage are earned by calendar year, 0.42 a month (S156, QUAL-308).
///
/// <para>
/// <b>Why a fixed clock.</b> The S80 guard in <c>SettleAsync</c> fails a SPECIAL_HOLIDAY tuple CLOSED when
/// the end date has already PASSED (<c>end &lt; today</c>), so the reachable case is an end date recorded
/// but not yet passed at settle time. The drive runs under a <see cref="FixedTimeProvider"/> pinned ON the
/// end date. The passed-end-date behaviour is pinned here too so the two are visibly distinct.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class SpecialHolidayLeaverAccrualCapTests : IAsyncLifetime
{
    private const string OrgId = "STY01";
    private const string SpecialHolidayType = "SPECIAL_HOLIDAY";
    private const string YearEnd = "YEAR_END";
    private const int AccrualYear = 2021; // calendar accrual 1 Jan .. 31 Dec 2021; seeded quota 5, MONTHLY_ACCRUAL

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        _ = _factory.CreateClient(); // boot the seeders (SPECIAL_HOLIDAY config: quota 5 / MONTHLY_ACCRUAL / reset_month 1)
    }

    public async Task DisposeAsync()
    {
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    // ════════════════════════════════════════════════════════════════════════
    // The end-cap: earned stops at the last employed day.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Mid-year leaver: last employed day 30 Jun 2021, settled with the clock ON the end date. Earned =
    /// 6 whole months (Jan..Jun) x 0.42 = <b>2.52</b>, used 0, planned 0 ⇒ godtgørelse payout 2.52,
    /// SETTLED, forfeit 0. Vacation's formula on a quota of 5 would give 2.50, so a swapped type is seen
    /// (ruling 62).
    /// </summary>
    [Fact]
    public async Task MidYearLeaver_EarnedCapsAtLeaveDate_Payout2Point52_Not5()
    {
        var employeeId = await SeedEmployeeAsync();
        var leaveDate = new DateOnly(AccrualYear, 6, 30);
        await SetEmploymentEndDateAsync(employeeId, leaveDate);

        using var host = FixedClockHost(today: leaveDate);
        var outcome = await SettleAsync(host, employeeId, AccrualYear);

        Assert.True(outcome.DidSettle);
        Assert.NotNull(outcome.Partition);
        Assert.Equal(2.52m, outcome.Partition!.PayoutDays);
        Assert.Equal(0m, outcome.Partition.ForfeitDays);
        Assert.Equal(0m, outcome.Partition.TransferDays);
        Assert.Equal("SETTLED", outcome.Row!.SettlementState);

        var row = await ReadActiveSettlementAsync(employeeId, AccrualYear);
        Assert.NotNull(row);
        Assert.Equal(2.52m, row!.Value.Payout);
        using var snap = JsonDocument.Parse(row.Value.SnapshotJson);
        Assert.Equal(2.52m, snap.RootElement.GetProperty("earned").GetDecimal());
        Assert.Equal(0m, snap.RootElement.GetProperty("used").GetDecimal());
    }

    /// <summary>
    /// The cap composes with mid-year HIRE pro-ration: hired 1 Mar 2021, left 31 Aug 2021 ⇒
    /// Mar..Aug = 6 whole months x 0.42 = 2.52.
    /// </summary>
    [Fact]
    public async Task MidYearHireAndLeaver_EarnedIsHireToLeaveMonths()
    {
        var employeeId = await SeedEmployeeAsync();
        await SetEmploymentDatesAsync(employeeId, start: new DateOnly(AccrualYear, 3, 1), end: new DateOnly(AccrualYear, 8, 31));

        using var host = FixedClockHost(today: new DateOnly(AccrualYear, 8, 31));
        var outcome = await SettleAsync(host, employeeId, AccrualYear);

        Assert.True(outcome.DidSettle);
        Assert.Equal(2.52m, outcome.Partition!.PayoutDays);
    }

    // ════════════════════════════════════════════════════════════════════════
    // Idempotence at the rail — an end date AFTER the accrual end changes nothing.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// End date 31 Mar 2022 (after the 31 Dec 2021 accrual end), clock on the end date: the cap is
    /// a no-op — earned stays the full 5, payout 5, byte-identical to the S80 baseline.
    /// </summary>
    [Fact]
    public async Task EndDateAfterAccrualEnd_CapIsNoOp_FullQuotaUnchanged()
    {
        var employeeId = await SeedEmployeeAsync();
        var end = new DateOnly(AccrualYear + 1, 3, 31);
        await SetEmploymentEndDateAsync(employeeId, end);

        using var host = FixedClockHost(today: end);
        var outcome = await SettleAsync(host, employeeId, AccrualYear);

        Assert.True(outcome.DidSettle);
        Assert.Equal(5m, outcome.Partition!.PayoutDays);
        var row = await ReadActiveSettlementAsync(employeeId, AccrualYear);
        using var snap = JsonDocument.Parse(row!.Value.SnapshotJson);
        Assert.Equal(5m, snap.RootElement.GetProperty("earned").GetDecimal());
    }

    // ════════════════════════════════════════════════════════════════════════
    // The S80 BLOCKER-1 guard is UNCHANGED — a PASSED end date still fails closed.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Same mid-year leaver, but the clock is a day AFTER the end date: the in-lock leaver guard
    /// fires first (NotDue — no row, no event). The cap only governs the reachable not-yet-passed
    /// case; the termination×godtgørelse interaction stays the R12 non-goal.
    /// </summary>
    [Fact]
    public async Task PassedEndDate_StillFailsClosed_NotDue_NoRow()
    {
        var employeeId = await SeedEmployeeAsync();
        var leaveDate = new DateOnly(AccrualYear, 6, 30);
        await SetEmploymentEndDateAsync(employeeId, leaveDate);

        using var host = FixedClockHost(today: leaveDate.AddDays(1));
        var outcome = await SettleAsync(host, employeeId, AccrualYear);

        Assert.False(outcome.DidSettle);
        Assert.True(outcome.NotDue);
        Assert.Null(await ReadActiveSettlementAsync(employeeId, AccrualYear));
    }

    // ─────────────────────────────── drivers ───────────────────────────────

    /// <summary>
    /// A derived host whose <see cref="TimeProvider"/> is pinned to <paramref name="today"/> —
    /// the <c>SettleAsync</c> leaver guard reads Copenhagen "today" from it. Booted via
    /// <c>CreateClient</c> (the established fixed-clock idiom); the poller it starts settles
    /// nothing for these tuples (SPECIAL_HOLIDAY is R5-dormant by default).
    /// </summary>
    private WebApplicationFactory<Program> FixedClockHost(DateOnly today)
    {
        var derived = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(today))));
        _ = derived.CreateClient();
        return derived;
    }

    private static async Task<SettlementOutcome> SettleAsync(WebApplicationFactory<Program> host, string employeeId, int accrualYear)
    {
        var service = host.Services.GetRequiredService<VacationSettlementService>();
        await using var conn = host.Services.GetRequiredService<DbConnectionFactory>().Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var outcome = await service.SettleAsync(employeeId, SpecialHolidayType, accrualYear, YearEnd, conn, tx);
        await tx.CommitAsync();
        return outcome;
    }

    // ─────────────────────────────── seeding ───────────────────────────────

    private async Task<string> SeedEmployeeAsync()
    {
        var employeeId = "emp_s137_shcap_" + Guid.NewGuid().ToString("N")[..8];
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, employeeId, OrgId, "AC", "OK24");
        return employeeId;
    }

    /// <summary>Records the end date ONLY — is_active stays TRUE (the window is a date fact, ADR-040 D3).</summary>
    private Task SetEmploymentEndDateAsync(string employeeId, DateOnly endDate)
        => SetEmploymentDatesAsync(employeeId, start: null, end: endDate);

    private async Task SetEmploymentDatesAsync(string employeeId, DateOnly? start, DateOnly? end)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "UPDATE users SET employment_start_date = @s, employment_end_date = @e WHERE user_id = @id", conn);
        cmd.Parameters.Add(new NpgsqlParameter("s", NpgsqlTypes.NpgsqlDbType.Date) { Value = (object?)start ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("e", NpgsqlTypes.NpgsqlDbType.Date) { Value = (object?)end ?? DBNull.Value });
        cmd.Parameters.AddWithValue("id", employeeId);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }

    // ─────────────────────────────── reads ───────────────────────────────

    private async Task<(string State, decimal Payout, decimal Forfeit, string SnapshotJson)?>
        ReadActiveSettlementAsync(string employeeId, int year)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT settlement_state, payout_days, forfeit_days, snapshot::text
            FROM vacation_settlements
            WHERE employee_id = @e AND entitlement_type = @t AND entitlement_year = @y
              AND settlement_state <> 'REVERSED'
            """, conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("t", SpecialHolidayType);
        cmd.Parameters.AddWithValue("y", year);
        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        return (reader.GetString(0), reader.GetDecimal(1), reader.GetDecimal(2), reader.GetString(3));
    }
}
