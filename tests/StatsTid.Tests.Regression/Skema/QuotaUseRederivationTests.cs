using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StatsTid.Auth;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S150 TASK-15003-T — the container, host and helpers of the quota-use re-derivation Docker facts
/// (<see cref="QuotaUseRederivationTests"/>, <see cref="SettledYearSkemaSaveTests"/>). One Postgres with the full
/// <c>init.sql</c> and one Backend host with the entitlement-validation stub and the clock pinned (PAT-008) at
/// Monday 1 June 2026, the cell-clearing suites' fixture reused under its own collection so a facts' configuration
/// rows never reach another suite. Isolation between facts is by case-unique employee ids; a fact that adds a
/// configuration row removes it again in a <c>finally</c> (facts of one collection run one at a time).
/// </summary>
public sealed class QuotaUseFixture : SkemaCellClearFixture { }

[CollectionDefinition("QuotaUse")]
public sealed class QuotaUseCollection : ICollectionFixture<QuotaUseFixture> { }

/// <summary>Helpers shared by the quota-use facts, on top of the cell-clearing base.</summary>
public abstract class QuotaUseTestBase : SkemaCellClearTestBase
{
    protected QuotaUseTestBase(QuotaUseFixture fx) : base(fx) { }

    protected async Task<object?> ScalarAsync(string sql, params (string Name, object? Value)[] ps)
    {
        await using var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): the SQL is a compile-time test constant; values go through parameters.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in ps)
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return await cmd.ExecuteScalarAsync();
    }

    protected async Task<decimal> ScalarDecimalAsync(string sql, params (string Name, object? Value)[] ps) =>
        Convert.ToDecimal(await ScalarAsync(sql, ps));

    /// <summary>The (type, year) balance row's figures; the row must exist.</summary>
    protected async Task<(decimal Total, decimal Used, decimal Pending, decimal Remaining)> BalanceAsync(
        string emp, string entitlementType, int year)
    {
        var total = await ScalarDecimalAsync(
            "SELECT total_quota FROM entitlement_balances WHERE employee_id = @e AND entitlement_type = @t AND entitlement_year = @y",
            ("e", emp), ("t", entitlementType), ("y", year));
        var used = await ScalarDecimalAsync(
            "SELECT used FROM entitlement_balances WHERE employee_id = @e AND entitlement_type = @t AND entitlement_year = @y",
            ("e", emp), ("t", entitlementType), ("y", year));
        var pending = await ScalarDecimalAsync(
            "SELECT pending_used_delta FROM entitlement_balances WHERE employee_id = @e AND entitlement_type = @t AND entitlement_year = @y",
            ("e", emp), ("t", entitlementType), ("y", year));
        // EntitlementBalance.Remaining = TotalQuota + CarryoverIn - Used - Planned
        var remaining = await ScalarDecimalAsync(
            "SELECT total_quota + carryover_in - used - planned FROM entitlement_balances WHERE employee_id = @e AND entitlement_type = @t AND entitlement_year = @y",
            ("e", emp), ("t", entitlementType), ("y", year));
        return (total, used, pending, remaining);
    }

    /// <summary>The Σ of the current (not retired) VACATION rows' stored days in the ferieår 2025 (1 Sep 2025 to 31 Aug 2026).</summary>
    protected Task<decimal> VacationRowsSum2025Async(string emp) => ScalarDecimalAsync(
        """
        SELECT COALESCE(SUM(feriedage), 0) FROM absences_projection
        WHERE employee_id = @e AND absence_type = 'VACATION' AND superseded_by_outbox_id IS NULL
          AND date BETWEEN DATE '2025-09-01' AND DATE '2026-08-31'
        """, ("e", emp));

    /// <summary>The employee's EntitlementBalanceRevalued events of one type and year, in order.</summary>
    protected async Task<List<OutboxRow>> RevaluedAsync(string emp, string entitlementType, int year) =>
        (await OutboxAsync(emp, "EntitlementBalanceRevalued"))
            .Where(e => e.Payload.GetProperty("entitlementType").GetString() == entitlementType
                        && e.Payload.GetProperty("entitlementYear").GetInt32() == year)
            .ToList();

    protected async Task<List<OutboxRow>> AdjustedAsync(string emp, string entitlementType, int year) =>
        (await OutboxAsync(emp, "EntitlementBalanceAdjusted"))
            .Where(e => e.Payload.GetProperty("entitlementType").GetString() == entitlementType
                        && e.Payload.GetProperty("entitlementYear").GetInt32() == year)
            .ToList();

    /// <summary>
    /// A published central version of the AC OK26 agreement, <paramref name="weeklyNorm"/> hours a week, in force from
    /// <paramref name="from"/> (the in-force read takes the published version with the latest applies-from date on or
    /// before the day). Stored ARCHIVED so the one-ACTIVE-per-agreement index is untouched. Returns its id for
    /// <see cref="DeleteConfigAsync"/>.
    /// </summary>
    protected Task<Guid> InsertAcWeeklyNormFromAsync(decimal weeklyNorm, DateOnly from) =>
        InsertWeeklyNormFromAsync("AC", weeklyNorm, from);

    /// <summary><see cref="InsertAcWeeklyNormFromAsync"/> for any agreement code (OK26).</summary>
    protected async Task<Guid> InsertWeeklyNormFromAsync(string agreementCode, decimal weeklyNorm, DateOnly from) =>
        (Guid)(await ScalarAsync(
            """
            INSERT INTO agreement_configs (agreement_code, ok_version, status, weekly_norm_hours, max_flex_balance,
                                           has_overtime, has_merarbejde, published_at, applies_from, created_by)
            VALUES (@a, 'OK26', 'ARCHIVED', @w, 150.0, FALSE, TRUE, NOW(), @from, 'S150-TEST')
            RETURNING config_id
            """, ("a", agreementCode), ("w", weeklyNorm), ("from", from)))!;

    protected Task DeleteConfigAsync(Guid configId) =>
        ExecAsync("DELETE FROM agreement_configs WHERE config_id = @id", ("id", configId));

    /// <summary>
    /// A host over the same database whose entitlement validation ALWAYS answers "allowed", so the advisory pre-check can
    /// never refuse and only the in-lock gate can (S150 R-5a-11). The caller disposes the host.
    /// </summary>
    protected (HttpClient Client, IDisposable Host) AlwaysAllowClientFor(string emp, string agreement)
    {
        var host = Fx.Host.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IHttpClientFactory>(new AlwaysAllowRuleStubFactory())));
        var client = host.CreateClient();
        var token = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = DevFallbackSigningKey,
            ExpirationMinutes = 60,
        }).GenerateToken(
            employeeId: emp, name: emp, role: StatsTidRoles.Employee, agreementCode: agreement, orgId: Org,
            scopes: new[] { new RoleScope(StatsTidRoles.Employee, Org, "ORG_ONLY") });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client, host);
    }
}

/// <summary>The rule-engine seam that allows every quota request: the advisory pre-check never refuses.</summary>
internal sealed class AlwaysAllowRuleStubFactory : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(new Handler(), disposeHandler: false)
    {
        BaseAddress = new Uri("http://rule-engine:8080"),
    };

    private sealed class Handler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;
            return Task.FromResult(path.EndsWith("/api/rules/validate-entitlement", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """{"allowed":true,"status":"OK","effectiveQuota":0,"remainingAfter":0,"message":null}""",
                        System.Text.Encoding.UTF8, "application/json"),
                }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}

/// <summary>
/// S150 TASK-15003-T (AC-0.4, AC-0.5; r3.1 REF:148-150, REF:276-277; M-8) — a vacation booking's use follows its day
/// when a Skema save touches the day.
///
/// <para><b>Plain language.</b> A vacation of 3.7 h booked while the agreement said 37 h a week (a 7.4 h day) counts
/// 3.7 / 7.4 = 0.5000 days. The agreement is then lowered to 35 h a week from 1 June 2026 (a 7.0 h day), so the same
/// booking counts 3.7 / 7.0 = 0.5286 days, or 3.3 / 7.0 = 0.4714 when 3.7 h of work also sit on the day (the day has
/// only 7.0 - 3.7 = 3.3 h left for the vacation). Nothing re-counts it until a Skema save touches the date; then the
/// save re-counts it, tells HR's audit trail with an <c>EntitlementBalanceRevalued</c> (trigger <c>SKEMA_SAVE</c>),
/// and never refuses the save for the higher count: a count that rises because the day shrank is the delayed effect of
/// the agreement change, not a new booking (N-1 (a)).</para>
///
/// <para><b>Dates and fixture</b> (each checked). The 35 h version is in force from Monday 1 June 2026; every fact
/// touches Wednesday 10 June 2026. The employee is AC, full time, booked while the central agreement says 37 h. The
/// stored row's use stays at 0.5000 until the touching save, as the configuration is added by SQL (the publish's own
/// re-derivation is TASK-15004's). Docker-gated: <b>CI-pending</b>, never locally green.</para>
///
/// <para><b>Kind F</b> on the base <c>5b557e1e</c> / the pre-S150 code (the Skema save re-derives no stored row, and
/// records a posted row at hours ÷ the day's hours). Red conditions are on each fact.</para>
/// </summary>
[Trait("Category", "Docker")]
[Collection("QuotaUse")]
public sealed class QuotaUseRederivationTests : QuotaUseTestBase
{
    private static readonly DateOnly June1 = new(2026, 6, 1);

    public QuotaUseRederivationTests(QuotaUseFixture fx) : base(fx) { }

    private async Task<AbsenceRow> CurrentVacationAsync(string emp) =>
        (await AbsencesAsync(emp)).Single(r => r.Type == "VACATION" && r.SupersededBy is null);

    /// <summary>
    /// AC-0.4, the half day (kind F). A 3.7 h vacation booked at the 37 h norm (0.5000); the 35 h version applies from
    /// 1 June; a work-only save of 1.0 h on the same Wednesday touches the day: the vacation keeps its 3.7 h and its use
    /// becomes 3.7 / 7.0 = 0.5286 (room 7.0 - 1.0 = 6.0 holds all 3.7 h); <c>used</c> follows, 0.5 + 0.0286 = 0.5286;
    /// one new <c>EntitlementBalanceRevalued</c> carries the replacement 0.5286, <c>usedDelta</c> 0.0286 and the trigger
    /// <c>SKEMA_SAVE</c>. Red conditions: the pre-S150 save never re-derives a stored row, so the row stays 0.5000 and
    /// the first assertion after the save fails.
    /// </summary>
    [Fact]
    public async Task HalfDay_NormLoweredAfterBooking_WorkOnlySave_UseGoesFrom05000To05286_HoursKept()
    {
        var emp = await SeedEmployeeAsync();
        await SaveOkAsync(emp, Save(absences: new[] { (Wed10, "VACATION", 3.7m) }), "VACATION 3.7 h Wednesday");
        Assert.Equal(0.5000m, (await CurrentVacationAsync(emp)).Feriedage); // premise: 3.7 / 7.4
        Assert.Equal(0.5000m, await UsedAsync(emp, "VACATION"));
        var eventsBefore = (await RevaluedAsync(emp, "VACATION", 2025)).Count;

        var config = await InsertAcWeeklyNormFromAsync(35.0m, June1);
        try
        {
            await AssertStatusAsync(
                await PostSaveAsync(EmployeeClient(emp), emp, Save(entries: new[] { (Wed10, "PRJ-1", 1.0m) })),
                HttpStatusCode.OK, "the work-only save");
        }
        finally
        {
            await DeleteConfigAsync(config);
        }

        var row = await CurrentVacationAsync(emp);
        Assert.Multiple(
            () => Assert.Equal(0.5286m, row.Feriedage),
            () => Assert.Equal(3.7m, row.Hours));
        Assert.Equal(0.5286m, await UsedAsync(emp, "VACATION"));
        var events = await RevaluedAsync(emp, "VACATION", 2025);
        Assert.Equal(eventsBefore + 1, events.Count);
        var revalued = events[^1].Payload;
        Assert.Multiple(
            () => Assert.Equal("SKEMA_SAVE", revalued.GetProperty("triggerKind").GetString()),
            () => Assert.Equal(0.0286m, revalued.GetProperty("usedDelta").GetDecimal()),
            () => Assert.Equal(0.5286m, revalued.GetProperty("replacements").EnumerateArray().Single().GetProperty("newFeriedage").GetDecimal()));
    }

    /// <summary>
    /// AC-0.4, the half day with work (kind F). A 3.7 h vacation, 3.7 h of project work and the same 3.7 h as a clock
    /// period (08:00-11:42, 222 minutes) fill the 7.4 h day at the 37 h norm (use 0.5000). After the 35 h version applies, a
    /// save clearing the clock period touches the day (a clear is not held to the day's bound): the day's worked
    /// hours stay 3.7 (the project entries), room 7.0 - 3.7 = 3.3, so the vacation keeps its 3.7 h but counts 3.3 / 7.0 =
    /// 0.4714. Red conditions: the pre-S150 save never re-derives a stored row (the row stays 0.5000).
    /// </summary>
    [Fact]
    public async Task HalfDay_NormLoweredAfterBooking_WithThreePointSevenWorked_UseGoesTo04714()
    {
        var emp = await SeedEmployeeAsync();
        await SaveOkAsync(emp, Save(
            entries: new[] { (Wed10, "PRJ-1", 3.7m) },
            workTime: new[] { (Wed10, "08:00", "11:42") },
            absences: new[] { (Wed10, "VACATION", 3.7m) }), "work and a 3.7 h vacation on one Wednesday");
        Assert.Equal(0.5000m, (await CurrentVacationAsync(emp)).Feriedage); // premise: room 7.4 - 3.7 holds all 3.7 h

        var config = await InsertAcWeeklyNormFromAsync(35.0m, June1);
        try
        {
            await AssertStatusAsync(
                await PostSaveAsync(EmployeeClient(emp), emp, Save(clearWorkTime: new[] { Wed10 })),
                HttpStatusCode.OK, "clearing the clock period");
        }
        finally
        {
            await DeleteConfigAsync(config);
        }

        var row = await CurrentVacationAsync(emp);
        Assert.Multiple(
            () => Assert.Equal(0.4714m, row.Feriedage),
            () => Assert.Equal(3.7m, row.Hours));
        Assert.Equal(0.4714m, await UsedAsync(emp, "VACATION"));
    }

    /// <summary>
    /// AC-0.4, the cleared work (kind F). From the state above (vacation 3.7 h at 0.4714 under 3.7 h of work), clearing the
    /// project entry too empties the day of work: the vacation keeps its 3.7 h and its use is back to 3.7 / 7.0 = 0.5286,
    /// and the <c>EntitlementBalanceRevalued</c> of that save names the trigger <c>SKEMA_SAVE</c>. Red conditions: the
    /// pre-S150 save re-derives nothing (the row stays 0.5000), so the 0.5286 assertion fails.
    /// </summary>
    [Fact]
    public async Task HalfDay_ClearedWork_UseBackTo05286_SkemaSaveTrigger()
    {
        var emp = await SeedEmployeeAsync();
        await SaveOkAsync(emp, Save(
            entries: new[] { (Wed10, "PRJ-1", 3.7m) },
            workTime: new[] { (Wed10, "08:00", "11:42") },
            absences: new[] { (Wed10, "VACATION", 3.7m) }), "work and a 3.7 h vacation on one Wednesday");

        var config = await InsertAcWeeklyNormFromAsync(35.0m, June1);
        try
        {
            await AssertStatusAsync(
                await PostSaveAsync(EmployeeClient(emp), emp, Save(clearWorkTime: new[] { Wed10 })),
                HttpStatusCode.OK, "clearing the clock period");
            Assert.Equal(0.4714m, (await CurrentVacationAsync(emp)).Feriedage); // premise: the state under 3.7 h of work
            var eventsBefore = (await RevaluedAsync(emp, "VACATION", 2025)).Count;

            await AssertStatusAsync(
                await PostSaveAsync(EmployeeClient(emp), emp, Save(clearEntries: new[] { (Wed10, "PRJ-1") })),
                HttpStatusCode.OK, "clearing the project entry");

            var row = await CurrentVacationAsync(emp);
            Assert.Multiple(
                () => Assert.Equal(0.5286m, row.Feriedage),
                () => Assert.Equal(3.7m, row.Hours));
            var events = await RevaluedAsync(emp, "VACATION", 2025);
            Assert.Equal(eventsBefore + 1, events.Count);
            Assert.Equal("SKEMA_SAVE", events[^1].Payload.GetProperty("triggerKind").GetString());
        }
        finally
        {
            await DeleteConfigAsync(config);
        }
    }

    /// <summary>
    /// AC-0.5, the ungated rise (kind F; mutation M-8: the quota gate applied to a re-derived rise). With the state above
    /// (the 35 h version in force, a 3.7 h vacation stored at 0.5000 under 3.7 h of mistaken project work) and the year's
    /// <c>used</c> set by SQL to 24.98 (0.02 days left of 25), clearing the mistaken work raises the vacation's use to
    /// 3.7 / 7.0 = 0.5286, a rise of 0.0286 over the 0.02 left. The clear is a 200, never refused: the rise is the delayed
    /// effect of the dated change, not a booking. <c>used</c> ends 25.0086 and the remaining shows negative, -0.0086.
    /// Red conditions: pre-S150, nothing re-derives the row (the row stays 0.5000, <c>used</c> 24.98); under M-8 the rise
    /// is judged against the 0.02 left and the clear answers 422.
    /// </summary>
    [Fact]
    public async Task ClearingMistakenWork_RaiseUngated_RemainingNegative()
    {
        var emp = await SeedEmployeeAsync();
        await SaveOkAsync(emp, Save(
            entries: new[] { (Wed10, "PRJ-1", 3.7m) },
            absences: new[] { (Wed10, "VACATION", 3.7m) }), "mistaken work and a 3.7 h vacation");
        await ExecAsync(
            "UPDATE entitlement_balances SET used = 24.98 WHERE employee_id = @e AND entitlement_type = 'VACATION'", ("e", emp));

        var config = await InsertAcWeeklyNormFromAsync(35.0m, June1);
        try
        {
            await AssertStatusAsync(
                await PostSaveAsync(EmployeeClient(emp), emp, Save(clearEntries: new[] { (Wed10, "PRJ-1") })),
                HttpStatusCode.OK, "clearing the mistaken work (the rise is ungated)");
        }
        finally
        {
            await DeleteConfigAsync(config);
        }

        Assert.Equal(0.5286m, (await CurrentVacationAsync(emp)).Feriedage);
        var balance = await BalanceAsync(emp, "VACATION", 2025);
        Assert.Multiple(
            () => Assert.Equal(25.0086m, balance.Used),
            () => Assert.Equal(25m, balance.Total),
            () => Assert.Equal(-0.0086m, balance.Remaining));
    }
}
