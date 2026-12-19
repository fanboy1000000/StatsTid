using System.Data;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StatsTid.Tests.Regression.Contracts;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.TestSupport;
using static StatsTid.Tests.Regression.Organisation.TransferWriteTests;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S150 TASK-15004-T - the shared world of the writer facts: <see cref="QuotaUseWriterCensusTests"/>,
/// <see cref="SettledYearRederivationTests"/>, <see cref="SettlementReversalRederivationTests"/> and
/// <see cref="ParkedSkemaSaveTests"/>.
///
/// <para><b>One container per fact.</b> The class is an <see cref="IAsyncLifetime"/> that starts its own
/// <see cref="QuotaUseFixture"/> (Postgres with the full <c>init.sql</c> and a Backend host pinned at Monday
/// 1 June 2026), and xUnit builds a new instance per fact, so every fact owns its database. A fact may therefore
/// publish a central agreement version, write a local profile or an override without a later fact seeing it:
/// these writers change what EVERY employee of an agreement, organisation or position is worth, so they cannot share
/// a database with other facts (the <c>DatedConfigDockerFixture</c> convention). A fact that needs a later clock (a
/// backdated write, a supersede that needs the year boundary passed) derives <see cref="HostB"/> in
/// <see cref="InitializeAsync"/>, BEFORE it seeds anything (the boot-order rule of <see cref="FixedTimeProvider"/>).</para>
///
/// <para><b>The numbers every writer fact shares</b> (worked from ADR-032 D1, ADR-043 D2; never from a run). A full
/// time employee on the seeded 37 hour agreement has a day of 7.40 h, so a 3.7 h vacation counts
/// round(3.7 / 7.40, 4) = <b>0.5000</b> day. When a writer moves the day to 35 h a week (7.00 h) the same booking
/// counts round(3.7 / 7.00, 4) = <b>0.5286</b>, a rise of <b>0.0286</b>. Wednesday 10 June 2026 is a weekday (1 June
/// 2026 is a Monday); it lies in the holiday year 2025 (1 September 2025 to 31 August 2026).</para>
///
/// <para><b>The lock order.</b> <see cref="SendUnderLockOrderAsync"/> shows it from PostgreSQL's own lock table: the
/// test holds the pay-inputs lock <c>(148, 1)</c> and the employee's lock, starts the request, and observes (1) the
/// request waiting on <c>(148, 1)</c> while holding no advisory lock, then, after the pay-inputs lock is released,
/// (2) the request waiting on the employee's key while holding <c>(148, 1)</c>. That is pay-inputs first, the employee
/// second (Block C), and nothing else taken before either.</para>
///
/// Docker-gated: every fact built on this class is <b>CI-pending</b>, never locally green.
/// </summary>
public abstract class QuotaUseWriterTestBase : QuotaUseTestBase, IAsyncLifetime
{
    protected const string Vac = "VACATION";
    protected const int Year = 2025;

    protected static readonly DateOnly June1 = new(2026, 6, 1);
    protected static readonly DateOnly Mon2Mar = new(2026, 3, 2);
    protected static readonly DateOnly Tue10Mar = new(2026, 3, 10);

    protected QuotaUseWriterTestBase() : base(new QuotaUseFixture()) { }

    /// <summary>A later clock for facts that need one (a derived host over the same database), or null.</summary>
    protected virtual DateOnly? LaterClock => null;

    /// <summary>The host with the later clock and the settlement go-live date 1 January 2025; null unless <see cref="LaterClock"/> is set.</summary>
    protected WebApplicationFactory<Program>? HostB { get; private set; }

    public async Task InitializeAsync()
    {
        await Fx.InitializeAsync();
        if (LaterClock is { } clock)
        {
            HostB = Fx.Host.WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(
                    new Dictionary<string, string?> { ["Settlement:GoLiveDate"] = "2025-01-01" }));
                builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new FixedTimeProvider(clock)));
            });
            _ = HostB.CreateClient(); // boots the seeders once, before any fact seeds
        }
    }

    public async Task DisposeAsync()
    {
        HostB?.Dispose();
        await Fx.DisposeAsync();
    }

    // ─── clients ───

    protected HttpClient Admin() => GlobalAdminClient(Fx.Host);

    protected HttpClient AdminB() => GlobalAdminClient(HostB ?? throw new InvalidOperationException("no later clock"));

    protected HttpClient HrB() => LocalHrClient(HostB ?? throw new InvalidOperationException("no later clock"), "hr_s150_rev", Org);

    protected HttpClient HrA() => LocalHrClient(Fx.Host, "hr_s150_rev", Org);

    // ─── seeding ───

    /// <summary>
    /// A full time employee (organisation STY01, <paramref name="agreement"/>) with a 3.7 h vacation booked through the
    /// product on Wednesday 10 June 2026 at the seeded 37 h norm: the row counts 0.5000 and <c>used</c> is 0.5000
    /// (the premise, asserted).
    /// </summary>
    protected async Task<string> SeedBookedAsync(string agreement = "AC", string? position = null)
    {
        var emp = await SeedEmployeeAsync(agreement, employmentStart: new DateOnly(2024, 1, 1));
        if (position is not null)
            await ExecAsync(
                "UPDATE employee_profiles SET position = @p WHERE employee_id = @e AND effective_to IS NULL", ("p", position), ("e", emp));
        await SaveOkAsync(emp, Save(absences: new[] { (Wed10, Vac, 3.7m) }), "VACATION 3.7 h Wednesday 10 June",
            EmployeeClient(emp, agreement));
        Assert.Equal(0.5000m, (await CurrentVacationAsync(emp)).Feriedage); // premise: 3.7 / 7.40
        Assert.Equal(0.5000m, await UsedAsync(emp, Vac));
        return emp;
    }

    protected async Task<AbsenceRow> CurrentVacationAsync(string emp) =>
        (await AbsencesAsync(emp)).Single(r => r.Type == Vac && r.SupersededBy is null);

    /// <summary>An organisation's local profile for (agreement, OK26) in force since Monday 5 January 2026, set by SQL.</summary>
    protected Task SeedLocalProfileAsync(string org, string agreement, decimal weeklyNorm) => ExecAsync(
        """
        INSERT INTO local_agreement_profiles
            (profile_id, org_id, agreement_code, ok_version, effective_from, effective_to, weekly_norm_hours, created_by, version)
        VALUES (gen_random_uuid(), @o, @a, 'OK26', DATE '2026-01-05', NULL, @w, 'S150-TEST', 1)
        """, ("o", org), ("a", agreement), ("w", weeklyNorm));

    /// <summary>
    /// An employee whose holiday year 2025 is settled <c>YEAR_END</c> (or <c>TERMINATION</c>, then a leaver ending Friday
    /// 15 May 2026) with <c>used</c> frozen at 1.0, and one Skema save booked into it afterwards: HK, a 7.4 h vacation on
    /// Monday 2 March 2026 booked in the open year (row 1.0, <c>used</c> 1.0), the year settled by SQL (the snapshot
    /// carries <c>resetMonth</c> 9, which the reversal reads), then a 7.4 h vacation on Tuesday 10 March 2026 saved into
    /// the settled year: the row stores 1.0, <c>used</c> stays 1.0 and pending is set to 2.0 - 1.0 = <b>1.0</b> (owner
    /// Q3 = A, AC-0.7). The premises are asserted. The reversal will make <c>used</c> the would-be 2.0 and pending 0.
    /// </summary>
    protected async Task<string> SeedSettledWithPendingAsync(string trigger = "YEAR_END")
    {
        var emp = await SeedEmployeeAsync("HK", employmentStart: new DateOnly(2024, 1, 1));
        var client = EmployeeClient(emp, "HK");
        await SaveOkAsync(emp, Save(absences: new[] { (Mon2Mar, Vac, 7.4m) }, year: 2026, month: 3), "the open-year booking", client);
        Assert.Equal(1.0m, await UsedAsync(emp, Vac));
        await ExecAsync(
            """
            INSERT INTO vacation_settlements (employee_id, entitlement_type, entitlement_year, sequence,
                                              settlement_state, trigger, snapshot)
            VALUES (@e, 'VACATION', 2025, 1, 'SETTLED', @t,
                    jsonb_build_object('settlementBoundaryDate', '2026-12-31', 'resetMonth', 9))
            """, ("e", emp), ("t", trigger));
        await SaveOkAsync(emp, Save(absences: new[] { (Tue10Mar, Vac, 7.4m) }, year: 2026, month: 3), "the save into the settled year", client);
        var balance = await BalanceAsync(emp, Vac, Year);
        Assert.Equal((1.0m, 1.0m), (balance.Used, balance.Pending)); // premise: frozen 1.0, pending 2.0 - 1.0
        if (trigger == "TERMINATION")
            await ExecAsync(
                """
                UPDATE users SET employment_end_date = DATE '2026-05-15', is_active = FALSE,
                                 end_date_deactivated = TRUE, updated_at = NOW()
                WHERE user_id = @e
                """, ("e", emp));
        return emp;
    }

    // ─── requests ───

    /// <summary>A request with an <c>If-Match</c> header carrying <paramref name="version"/>.</summary>
    protected static async Task<HttpResponseMessage> SendIfMatchAsync(
        HttpClient client, HttpMethod method, string url, object? body, long version)
    {
        var req = new HttpRequestMessage(method, url);
        if (body is not null)
            req.Content = JsonContent.Create(body);
        req.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        return await client.SendAsync(req);
    }

    protected Task<long> UserVersionAsync(string emp) =>
        ScalarLongAsync("SELECT version FROM users WHERE user_id = @u", ("u", emp));

    /// <summary>The settlement reversal of the (VACATION, 2025) row at sequence 1 (version 1).</summary>
    protected static Task<HttpResponseMessage> ReverseAsync(HttpClient hr, string emp, string mode) =>
        SendIfMatchAsync(hr, HttpMethod.Post, $"/api/admin/employees/{emp}/settlement-reversal",
            mode == "BARE"
                ? new { entitlementYear = Year, expectedSettlementSequence = 1, mode }
                : (object)new { entitlementYear = Year, expectedSettlementSequence = 1, mode, hasEndDateCorrection = false },
            1L);

    /// <summary>A validation-passing agreement-config draft body for (<paramref name="code"/>, OK26).</summary>
    protected static object DraftBody(string code, decimal weeklyNorm) => new
    {
        agreementCode = code,
        okVersion = "OK26",
        description = "S150 writer fact",
        normModel = "WEEKLY_HOURS",
        weeklyNormHours = weeklyNorm,
        annualNormHours = 1924m,
        hasOvertime = true,
        hasMerarbejde = false,
        eveningSupplementEnabled = false,
        nightSupplementEnabled = false,
        weekendSupplementEnabled = false,
        holidaySupplementEnabled = false,
        eveningStart = 17,
        eveningEnd = 23,
        nightStart = 23,
        nightEnd = 6,
        eveningRate = 1.25m,
        nightRate = 1.5m,
        weekendSaturdayRate = 1.5m,
        weekendSundayRate = 2m,
        holidayRate = 2m,
        onCallDutyEnabled = false,
        onCallDutyRate = 0.33m,
        callInWorkEnabled = false,
        callInMinimumHours = 3m,
        callInRate = 1m,
        travelTimeEnabled = false,
        workingTravelRate = 1m,
        nonWorkingTravelRate = 0.5m,
        maxDailyHours = 13m,
        minimumRestHours = 11m,
        restPeriodDerogationAllowed = false,
        weeklyMaxHoursReferencePeriod = 17,
        voluntaryUnsocialHoursAllowed = true,
    };

    /// <summary>Creates a draft through the real route; its id and ETag version.</summary>
    protected static async Task<(Guid Id, long Version)> CreateDraftAsync(HttpClient admin, string code, decimal weeklyNorm)
    {
        using var rsp = await admin.PostAsJsonAsync("/api/agreement-configs", DraftBody(code, weeklyNorm));
        var text = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.Created, $"draft create expected 201, got {(int)rsp.StatusCode}: {text}");
        return (JsonDocument.Parse(text).RootElement.GetProperty("configId").GetGuid(), S118ContractAssert.EtagVersion(rsp));
    }

    /// <summary>The publish route; <paramref name="appliesFrom"/> null sends no body (today).</summary>
    protected static Task<HttpResponseMessage> PublishAsync(HttpClient admin, Guid id, long version, string? appliesFrom) =>
        admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Post, $"/api/agreement-configs/{id}/publish",
            appliesFrom is null ? null : $$"""{"appliesFrom":"{{appliesFrom}}"}""", version));

    /// <summary>A draft of (<paramref name="code"/>, OK26) at <paramref name="weeklyNorm"/> hours, published at <paramref name="appliesFrom"/>; asserts 200 and returns the config's id.</summary>
    protected static async Task<Guid> PublishWeeklyNormAsync(HttpClient admin, string code, decimal weeklyNorm, string? appliesFrom)
    {
        var (id, version) = await CreateDraftAsync(admin, code, weeklyNorm);
        using var rsp = await PublishAsync(admin, id, version, appliesFrom);
        await AssertStatusAsync(rsp, HttpStatusCode.OK, $"the {weeklyNorm} h publish dated {appliesFrom ?? "today"}");
        return id;
    }

    /// <summary>The event id of the <c>AgreementConfigPublished</c> event of the publish of <paramref name="configId"/>, the one its worklist triggers point at.</summary>
    protected async Task<Guid> PublishEventIdAsync(Guid configId) =>
        (Guid)(await ScalarAsync(
            "SELECT event_id FROM outbox_events WHERE stream_id = @s AND event_type = 'AgreementConfigPublished'",
            ("s", $"agreement-config-{configId}")))!;

    /// <summary>The local-profile PUT for (org, agreement, OK26) with a weekly norm only; <c>If-Match "n"</c>, or <c>If-None-Match: *</c> when null.</summary>
    protected static async Task<HttpResponseMessage> PutLocalProfileAsync(
        HttpClient admin, string org, string agreement, string effectiveFrom, decimal weeklyNorm, long? ifMatchVersion)
    {
        var req = new HttpRequestMessage(HttpMethod.Put, $"/api/config/{org}/profile/{agreement}/OK26")
        {
            Content = JsonContent.Create(new { effectiveFrom, weeklyNormHours = weeklyNorm }),
        };
        if (ifMatchVersion is { } v)
            req.Headers.TryAddWithoutValidation("If-Match", $"\"{v}\"");
        else
            req.Headers.TryAddWithoutValidation("If-None-Match", "*");
        return await admin.SendAsync(req);
    }

    /// <summary>An override write body for (AC, OK26, <paramref name="position"/>).</summary>
    protected static object OverrideBody(string position, decimal? weeklyNorm, string? appliesFrom) => new
    {
        agreementCode = "AC",
        okVersion = "OK26",
        positionCode = position,
        weeklyNormHours = weeklyNorm,
        description = "S150 writer fact",
        appliesFrom,
    };

    /// <summary>
    /// The fact's own (AC, OK26, RESEARCHER) override, created in its set-up through the route with no weekly norm, dated
    /// Monday 5 January 2026 (before every date a fact later writes, so the predecessor rule never refuses a later write):
    /// its id and head version. S150 TASK-15072-T: init.sql no longer seeds AC's four overrides (they set only the retired norm
    /// period), so the facts that edit, deactivate or activate an override make the one they act on.
    /// </summary>
    protected async Task<(Guid Id, long Version)> CreateOwnResearcherOverrideAsync(HttpClient admin)
    {
        using var rsp = await admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Post, "/api/admin/position-overrides",
            JsonSerializer.Serialize(OverrideBody("RESEARCHER", null, "2026-01-05"))));
        var text = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.Created, $"set-up: the override create expected 201, got {(int)rsp.StatusCode}: {text}");
        return (JsonDocument.Parse(text).RootElement.GetProperty("overrideId").GetGuid(), S118ContractAssert.EtagVersion(rsp));
    }

    /// <summary>An override's CURRENT head version.</summary>
    protected async Task<long> OverrideVersionAsync(Guid overrideId)
        => await ScalarLongAsync($"SELECT version FROM position_override_configs WHERE override_id = '{overrideId}'");

    protected static Task<HttpResponseMessage> EditOverrideAsync(HttpClient admin, Guid id, long version, object body) =>
        admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Put, $"/api/admin/position-overrides/{id}", JsonSerializer.Serialize(body), version));

    protected static Task<HttpResponseMessage> TransitionOverrideAsync(
        HttpClient admin, Guid id, long version, string action, string? appliesFrom) =>
        admin.SendAsync(SpecRuntimeTestSupport.JsonRequest(
            HttpMethod.Post, $"/api/admin/position-overrides/{id}/{action}",
            appliesFrom is null ? null : $$"""{"appliesFrom":"{{appliesFrom}}"}""", version));

    // ─── read-backs ───

    /// <summary>
    /// After a writer: the booking's row, <c>used</c> and the ONE new <c>EntitlementBalanceRevalued</c> since
    /// <paramref name="revaluedBefore"/>, with the writer's <paramref name="trigger"/> kind, the move of <c>used</c> and the
    /// replacement the event carries. An open year: no withheld use, no pending.
    /// </summary>
    protected async Task AssertRederivedAsync(
        string emp, decimal rowUse, decimal usedDelta, string trigger, int revaluedBefore, decimal? usedAfter = null)
    {
        Assert.Equal(rowUse, (await CurrentVacationAsync(emp)).Feriedage);
        Assert.Equal(usedAfter ?? rowUse, await UsedAsync(emp, Vac));
        var events = await RevaluedAsync(emp, Vac, Year);
        Assert.Equal(revaluedBefore + 1, events.Count);
        var p = events[^1].Payload;
        Assert.Multiple(
            () => Assert.Equal(trigger, p.GetProperty("triggerKind").GetString()),
            () => Assert.Equal(usedDelta, p.GetProperty("usedDelta").GetDecimal()),
            () => Assert.Equal(rowUse, p.GetProperty("replacements").EnumerateArray().Single().GetProperty("newFeriedage").GetDecimal()));
        Assert.Empty(await AdjustedAfterAsync(emp));
    }

    // The writers add no EntitlementBalanceAdjusted of their own (the Skema save's setup booking did, before): none after the
    // writer's own events. Kept as a helper so each fact states the same rule once.
    private async Task<List<OutboxRow>> AdjustedAfterAsync(string emp)
    {
        var lastRevalued = (await RevaluedAsync(emp, Vac, Year)).Last().OutboxId;
        return (await AdjustedAsync(emp, Vac, Year)).Where(a => a.OutboxId > lastRevalued).ToList();
    }

    protected async Task<int> RevaluedCountAsync(string emp) => (await RevaluedAsync(emp, Vac, Year)).Count;

    /// <summary>
    /// The (VACATION, 2025) SETTLED_YEAR row holds TWO triggers of a dated writer (S138 design, R-5a-47): the date-path
    /// prediction (no figures) and the skip-path report (stored and would-be figures); the upsert appends. This asserts
    /// the count, that BOTH triggers are the publish's own (kind <c>CONFIG_PUBLISHED</c>, event id <paramref name="publishEventId"/>), and
    /// returns the figure-bearing one, chosen by its fields (the one carrying <c>storedUse</c>), never by position. An unrelated
    /// figure-less trigger therefore cannot satisfy the count. Red conditions (kind N, mutation <c>15006/L-2</c>): the worklist hand-off
    /// of the publish points its date-path trigger at another event than the publish's own (<c>AgreementConfigEndpoints.cs</c> ~:657, a fresh
    /// id): the count of two and the figure-bearing pick stay green, the event-id assertion fails.
    /// </summary>
    protected async Task<JsonElement> SettledWorklistTriggerAsync(string emp, Guid publishEventId)
    {
        var worklist = await ScalarAsync(
            "SELECT triggers::text FROM hr_backdate_worklist WHERE employee_id = @e AND kind = 'SETTLED_YEAR' AND entitlement_type = 'VACATION' AND entitlement_year = 2025",
            ("e", emp));
        Assert.NotNull(worklist);
        var triggers = JsonDocument.Parse((string)worklist!).RootElement.EnumerateArray().Select(t => t.Clone()).ToList();
        Assert.Equal(2, triggers.Count);
        Assert.All(triggers, t => Assert.Multiple(
            () => Assert.Equal("CONFIG_PUBLISHED", t.GetProperty("kind").GetString()),
            () => Assert.Equal(publishEventId, t.GetProperty("eventId").GetGuid())));
        return Assert.Single(triggers, t => t.TryGetProperty("storedUse", out _));
    }

    // ─── the lock order, from pg_locks ───

    private const string PayInputsWaitersSql =
        "SELECT pid FROM pg_locks WHERE locktype = 'advisory' AND classid = 148 AND objid = 1 AND objsubid = 2 AND NOT granted";

    private const string PayInputsHolderSql =
        "SELECT pid FROM pg_locks WHERE locktype = 'advisory' AND classid = 148 AND objid = 1 AND objsubid = 2 AND granted";

    protected sealed class HeldPayInputs : IAsyncDisposable
    {
        private readonly NpgsqlConnection _conn;
        private readonly NpgsqlTransaction _tx;
        private bool _released;

        private HeldPayInputs(NpgsqlConnection conn, NpgsqlTransaction tx) { _conn = conn; _tx = tx; }

        /// <summary>The pay-inputs lock <c>(148, 1)</c> held exclusive on its own transaction (a literal key, never the production constant).</summary>
        public static async Task<HeldPayInputs> AcquireAsync(string connectionString)
        {
            var conn = new NpgsqlConnection(connectionString);
            await conn.OpenAsync();
            var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await using var cmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(148, 1)", conn, tx);
            await cmd.ExecuteNonQueryAsync();
            return new HeldPayInputs(conn, tx);
        }

        public async Task ReleaseAsync()
        {
            if (_released) return;
            _released = true;
            await _tx.CommitAsync();
        }

        public async ValueTask DisposeAsync()
        {
            if (!_released)
            {
                _released = true;
                await _tx.RollbackAsync();
            }
            await _tx.DisposeAsync();
            await _conn.DisposeAsync();
        }
    }

    /// <summary>Polls <paramref name="condition"/> every 50 ms until true, the timeout, or <paramref name="abandon"/> turns true.</summary>
    protected static async Task<bool> PollAsync(Func<Task<bool>> condition, Func<bool>? abandon = null, int seconds = 30)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(seconds))
        {
            if (await condition())
                return true;
            if (abandon?.Invoke() == true)
                return false;
            await Task.Delay(50);
        }
        return false;
    }

    protected async Task<List<int>> PidsAsync(string sql)
    {
        await using var conn = new NpgsqlConnection(Fx.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // the two sql constants above; no value reaches the text.
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        var pids = new List<int>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            pids.Add(reader.GetInt32(0));
        return pids;
    }

    protected Task<List<int>> PayInputsWaitersAsync() => PidsAsync(PayInputsWaitersSql);

    protected Task<List<int>> PayInputsHoldersAsync() => PidsAsync(PayInputsHolderSql);

    /// <summary>
    /// Runs <paramref name="send"/> while the test holds the pay-inputs lock AND the employee's lock, and shows the order
    /// from <c>pg_locks</c>: first the request waits on <c>(148, 1)</c> holding no advisory lock; once that lock is
    /// released it waits on the employee's key holding <c>(148, 1)</c>; once that is released it completes. Returns the
    /// response, which the caller judges. A writer that took the employee lock first, or took another lock before the
    /// pay-inputs lock, fails here.
    /// </summary>
    protected async Task<HttpResponseMessage> SendUnderLockOrderAsync(string emp, Func<Task<HttpResponseMessage>> send, string who)
    {
        await using var payInputs = await HeldPayInputs.AcquireAsync(Fx.ConnectionString);
        var (empConn, empTx) = await HoldEmployeeLockAsync(emp);
        try
        {
            var request = send();

            var firstObserved = await PollAsync(async () => (await PayInputsWaitersAsync()).Count > 0, () => request.IsCompleted);
            Assert.True(firstObserved,
                $"{who} was never observed waiting on the pay-inputs lock (148, 1) (request status: {request.Status}): it takes another lock first, or none.");
            var pid = Assert.Single(await PayInputsWaitersAsync());
            var heldWhileWaiting = await ScalarLongAsync(
                "SELECT COUNT(*) FROM pg_locks WHERE pid = @p AND locktype = 'advisory' AND granted", ("p", pid));
            Assert.True(heldWhileWaiting == 0, $"{who} holds {heldWhileWaiting} advisory lock(s) while waiting for the pay-inputs lock: not first.");

            await payInputs.ReleaseAsync();

            await WaitForWaitersAsync(emp, 1);
            var holdsPayInputs = await ScalarLongAsync(
                "SELECT COUNT(*) FROM pg_locks WHERE pid = @p AND locktype = 'advisory' AND classid = 148 AND objid = 1 AND objsubid = 2 AND granted",
                ("p", pid));
            Assert.True(holdsPayInputs == 1, $"{who} waits for the employee's lock without holding the pay-inputs lock: the order is wrong.");
            Assert.False(request.IsCompleted, $"{who} finished while the employee's lock was still held.");

            await empTx.CommitAsync();
            return await request;
        }
        finally
        {
            await empTx.DisposeAsync();
            await empConn.DisposeAsync();
        }
    }
}
