using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StatsTid.Auth;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Balance;

/// <summary>
/// S137 / TASK-13703 — Docker-gated HTTP pins for two Balance-side correctness fixes:
///
/// <list type="bullet">
///   <item><description><b>ADR-040 D9 — the leaver END-cap.</b> A leaver's RUNNING vacation
///   balance stops accruing at the last employed day across <c>/summary</c>, <c>/series</c> and
///   the <c>/year-overview</c> matrix + tile. Fixture: a leaver whose last day is 15 Mar 2026 in the
///   Sep-2025 ferieår (VACATION 25 d, reset month 9). Sep..Feb are six whole months (6 × 2.08 =
///   12.48) and March has 15 employed days (15 × 0.07 = 1.05) ⇒ <c>13.53</c>; every later month
///   repeats that value instead of climbing to 25.
///   The next ferieår (from 1 Sep 2026) starts AFTER the leave date ⇒ 0.</description></item>
///   <item><description><b>ADR-040 D4 / QUAL-147 — the OK version follows the MONTH READ.</b>
///   <c>/summary</c>'s norm-hours lookup used the live <c>users.ok_version</c>; for a now-OK26
///   employee an OK24 month must be valued under the OK24 agreement config. Observable through
///   <c>normHoursExpected</c> once the AC/OK24 row's <c>weekly_norm_hours</c> is made to differ
///   from OK26's (the seeded values are identical — 37.0 — so the fixture mutates OK24 to 36.0 for
///   the duration of the test and restores it).</description></item>
/// </list>
///
/// <para>
/// Today seam: the year-overview derives "today" from <see cref="TimeProvider"/>; the derived host
/// pins it to 2026-06-15 (the <see cref="YearOverviewTests"/> anchor) — inside the 2025 ferieår,
/// after the leave date. Employees stay <c>is_active = TRUE</c>: the window is a DATE fact (ADR-040
/// D3), and the summary/series read the active-only <c>GetByIdAsync</c>.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class LeaverAccrualEndCapTests : IAsyncLifetime
{
    private const string DevFallbackSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";
    private const string OrgId = "STY01";
    private static readonly DateOnly FixedToday = new(2026, 6, 15);
    private static readonly DateOnly LeaveDate = new(2026, 3, 15);

    /// <summary>Sep..Feb 6 × 2.08 = 12.48, plus 1–15 March 15 × 0.07 = 1.05.</summary>
    private const decimal EarnedAtLeave = 13.53m;

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;
    private WebApplicationFactory<Program> _fixedTodayHost = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString, withoutLeaverJob: true); // the job would switch the leavers off mid-test
        _ = _factory.CreateClient(); // boot seeders (entitlement + agreement configs)

        _fixedTodayHost = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(FixedToday))));
        _ = _fixedTodayHost.CreateClient();
    }

    public async Task DisposeAsync()
    {
        _fixedTodayHost?.Dispose();
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    // ════════════════════════════════════════════════════════════════════════
    // D9 — /summary
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// The running <c>earned</c> for VACATION climbs until the leave month and then holds: Feb =
    /// 6 whole months (6 × 2.08 = 12.48), Mar = 12.48 + 15 × 0.07 = 13.53, Apr / Jun / Aug = still 13.53.
    /// </summary>
    [Theory]
    [InlineData(2026, 2, "12.48")]
    [InlineData(2026, 3, "13.53")]
    [InlineData(2026, 4, "13.53")]
    [InlineData(2026, 6, "13.53")]
    [InlineData(2026, 8, "13.53")]
    public async Task Summary_LeaverVacationEarned_StopsAtLeaveMonth(int year, int month, string expected)
    {
        var employeeId = await SeedLeaverAsync(LeaveDate);

        var earned = await GetSummaryEarnedAsync(Client(employeeId), employeeId, year, month, "VACATION");

        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), earned);
    }

    /// <summary>A windowless employee: 25 by August (twelve whole months are exactly the quota), 14.56 at
    /// the end of March (7 × 2.08).</summary>
    [Fact]
    public async Task Summary_WindowlessEmployee_Unchanged_FullQuotaByFerieaarEnd()
    {
        var employeeId = await SeedLeaverAsync(end: null);

        Assert.Equal(25m, await GetSummaryEarnedAsync(Client(employeeId), employeeId, 2026, 8, "VACATION"));
        Assert.Equal(14.56m, await GetSummaryEarnedAsync(Client(employeeId), employeeId, 2026, 3, "VACATION")); // 7 × 2.08
    }

    // ════════════════════════════════════════════════════════════════════════
    // D9 — /series
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// The 12-point VACATION curve (Sep 2025 .. Aug 2026) rises by 2.08 per whole month through February,
    /// adds 15 × 0.07 in March (point index 6) and then PLATEAUS: points 7..11 (Apr..Aug) all equal the March value. Still
    /// monotonic non-decreasing; the selected point reconciles with /summary.
    /// </summary>
    [Fact]
    public async Task Series_LeaverCurve_PlateausFromLeaveMonth()
    {
        var employeeId = await SeedLeaverAsync(LeaveDate);
        var client = Client(employeeId);

        var body = await GetJsonAsync(client, $"/api/balance/{employeeId}/series?year=2026&month=4");
        var points = body.GetProperty("series").EnumerateArray()
            .Single(s => s.GetProperty("type").GetString() == "VACATION")
            .GetProperty("points").EnumerateArray()
            .Select(p => p.GetProperty("earned").GetDecimal())
            .ToList();

        Assert.Equal(12, points.Count);
        // Sep..Feb: n × 2.08. March: 12.48 + 15 × 0.07 = 13.53.
        var rising = new[] { 2.08m, 4.16m, 6.24m, 8.32m, 10.40m, 12.48m, EarnedAtLeave };
        Assert.Equal(rising, points.Take(7));                                // Sep..Mar rising
        for (var i = 7; i < 12; i++)
            Assert.Equal(EarnedAtLeave, points[i]);                          // Apr..Aug plateau
        Assert.Equal(points[6], points[11]);

        // Reconciliation with /summary for the selected month (April) still holds.
        Assert.Equal(points[7], await GetSummaryEarnedAsync(client, employeeId, 2026, 4, "VACATION"));
    }

    // ════════════════════════════════════════════════════════════════════════
    // D9 — /year-overview (matrix saldo, disposition projection, today tile)
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Calendar-2026 VACATION matrix: Jan 10.40 → Feb 12.48 → Mar 13.53, then Apr..Aug hold 13.53;
    /// Sep..Dec belong to the 2026 ferieår, which begins AFTER the leave date ⇒ 0.00. The
    /// closed-ferieår disposition projection (<c>expiring</c>) is <c>max(0, 13.53 − cap 5) = 8.53</c>,
    /// and the today tile (<c>ferieRemaining</c>, today 2026-06-15, after the last day) reads 13.53.
    /// </summary>
    [Fact]
    public async Task YearOverview_LeaverSaldo_PlateausThenZeroInNextFerieaar_ExpiringAndTileCapped()
    {
        var employeeId = await SeedLeaverAsync(LeaveDate);

        var body = await GetJsonAsync(Client(employeeId), $"/api/balance/{employeeId}/year-overview?year=2026");
        var vacation = body.GetProperty("categories").EnumerateArray()
            .Single(c => c.GetProperty("type").GetString() == "VACATION");
        var saldo = vacation.GetProperty("saldo").EnumerateArray()
            .Select(s => s.ValueKind == JsonValueKind.Null ? (decimal?)null : s.GetDecimal())
            .ToList();

        Assert.Equal(12, saldo.Count);
        Assert.Equal(10.40m, saldo[0]);                          // Jan  — 5 × 2.08
        Assert.Equal(12.48m, saldo[1]);                          // Feb  — 6 × 2.08
        Assert.Equal(EarnedAtLeave, saldo[2]);                   // Mar  — 12.48 + 15 × 0.07 (the leave month)
        for (var m = 3; m <= 7; m++)
            Assert.Equal(EarnedAtLeave, saldo[m]);               // Apr..Aug — plateau
        for (var m = 8; m <= 11; m++)
            Assert.Equal(0m, saldo[m]);                          // Sep..Dec — ferieår 2026 starts after the leave

        Assert.Equal(8.53m, vacation.GetProperty("expiring").GetDecimal()); // 13.53 − 5

        var tile = body.GetProperty("tiles").GetProperty("ferieRemaining");
        Assert.NotEqual(JsonValueKind.Null, tile.ValueKind);
        Assert.Equal(EarnedAtLeave, tile.GetDecimal());
    }

    // ════════════════════════════════════════════════════════════════════════
    // D4 / QUAL-147 — /summary OK version follows the MONTH read (BalanceEndpoints L152-157)
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// A live-OK26 employee reading March 2026 (an OK24 month) gets <c>normHoursExpected</c> from
    /// the AC/OK24 agreement config (mutated to 36.0 h/week for this test), NOT from the live-OK26
    /// config (37.0). April 2026 (OK26) reads 37.0. Pre-S137 both months used the live OK26 row —
    /// March would have read <c>weekdays/5 × 37.0</c>.
    ///
    /// <para>S150 R-D64 (ADR-043 D1; W2d's month norm): a weekday søgnehelligdag counts 0. March 2026 has none, so it stays
    /// 22 × 7.20 = 158.40; April 2026 has 22 weekdays of which three are søgnehelligdage (Thursday 2 April skærtorsdag, Friday
    /// 3 April langfredag, Monday 6 April 2. påskedag), so it reads 19 × 7.40 = <b>140.60</b>, not 22 × 7.40 = 162.80. Red
    /// conditions: F on master <c>800dbf99</c> (162.80, the holidays counted).</para>
    /// </summary>
    [Fact]
    public async Task Summary_NormHours_UseTheOkVersionOfTheMonthRead_NotTheLiveUsersColumn()
    {
        var employeeId = await SeedLeaverAsync(end: null, okVersion: "OK26");
        Assert.Equal("OK26", await ReadUsersOkVersionAsync(employeeId));

        await SetActiveWeeklyNormAsync("AC", "OK24", 36.0m);
        try
        {
            var client = Client(employeeId);

            var march = await GetJsonAsync(client, $"/api/balance/{employeeId}/summary?year=2026&month=3");
            var marchExpected = (CountWeekdays(2026, 3) / 5.0m) * 36.0m;
            Assert.Equal(marchExpected, march.GetProperty("normHoursExpected").GetDecimal());
            Assert.NotEqual((CountWeekdays(2026, 3) / 5.0m) * 37.0m, march.GetProperty("normHoursExpected").GetDecimal());

            var april = await GetJsonAsync(client, $"/api/balance/{employeeId}/summary?year=2026&month=4");
            // S150 R-D64 (ADR-043 D1): 22 weekdays less 2, 3 and 6 April (søgnehelligdage) = 19 x 7.40 (was 22 x 7.40 = 162.80).
            Assert.Equal(140.60m, april.GetProperty("normHoursExpected").GetDecimal());
        }
        finally
        {
            await SetActiveWeeklyNormAsync("AC", "OK24", 37.0m);
        }
    }

    // ─────────────────────────────── helpers ───────────────────────────────

    private async Task<string> SeedLeaverAsync(DateOnly? end, string okVersion = "OK24")
    {
        var employeeId = "emp_s137_cap_" + Guid.NewGuid().ToString("N")[..8];
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, employeeId, OrgId, "AC", okVersion);
        if (end is { } e)
        {
            await using var conn = new NpgsqlConnection(_harness.ConnectionString);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "UPDATE users SET employment_end_date = @e WHERE user_id = @id", conn);
            cmd.Parameters.AddWithValue("e", e);
            cmd.Parameters.AddWithValue("id", employeeId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }
        return employeeId;
    }

    private async Task SetActiveWeeklyNormAsync(string agreementCode, string okVersion, decimal weeklyNorm)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            UPDATE agreement_configs SET weekly_norm_hours = @w
            WHERE agreement_code = @a AND ok_version = @ok AND status = 'ACTIVE'
            """, conn);
        cmd.Parameters.AddWithValue("w", weeklyNorm);
        cmd.Parameters.AddWithValue("a", agreementCode);
        cmd.Parameters.AddWithValue("ok", okVersion);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync()); // the seeded ACTIVE row must exist
    }

    // Literal SQL (CA2100: the CI ratchet counts non-constant command text in test projects too).
    private async Task<string> ReadUsersOkVersionAsync(string employeeId)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT ok_version FROM users WHERE user_id = @id", conn);
        cmd.Parameters.AddWithValue("id", employeeId);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private static decimal CountWeekdays(int year, int month)
    {
        var count = 0;
        for (var d = new DateOnly(year, month, 1); d.Month == month; d = d.AddDays(1))
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) count++;
        return count;
    }

    private static async Task<JsonElement> GetJsonAsync(HttpClient client, string url)
    {
        var rsp = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        return await rsp.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<decimal> GetSummaryEarnedAsync(HttpClient client, string employeeId, int year, int month, string type)
    {
        var body = await GetJsonAsync(client, $"/api/balance/{employeeId}/summary?year={year}&month={month}");
        return body.GetProperty("entitlements").EnumerateArray()
            .Single(e => e.GetProperty("type").GetString() == type)
            .GetProperty("earned").GetDecimal();
    }

    private HttpClient Client(string employeeId)
    {
        var client = _fixedTodayHost.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintEmployeeToken(employeeId));
        return client;
    }

    private static string MintEmployeeToken(string actorId)
    {
        var svc = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = DevFallbackSigningKey,
            ExpirationMinutes = 60,
        });
        return svc.GenerateToken(
            employeeId: actorId,
            name: actorId,
            role: StatsTidRoles.Employee,
            agreementCode: "AC",
            orgId: OrgId,
            scopes: new[] { new RoleScope(StatsTidRoles.Employee, OrgId, "ORG_ONLY") });
    }
}
