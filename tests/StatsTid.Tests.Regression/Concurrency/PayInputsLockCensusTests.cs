using System.Data;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.Tests.Regression.Config;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Payroll;
using StatsTid.Tests.Regression.Segmentation;
using static StatsTid.Tests.Regression.Organisation.TransferWriteTests;

namespace StatsTid.Tests.Regression.Concurrency;

/// <summary>
/// S148 / TASK-14821-T (AC-PIL-e row (1); ADR-034 D8's ledger column) - the pay-inputs lock is taken first
/// and alone by the Backend writers that date a pay input into the past, and by nobody else.
///
/// <para>
/// <b>In plain language.</b> Payroll first calculates a month and then records it. A correction dated back
/// into that month must take turns with the recording, so every Backend writer of a pay input takes one
/// shared "pay inputs" lock as its very first step. "First and alone" matters: a writer that held some other
/// lock while waiting for this one could form a circle with another request and the whole system would stall.
/// Each fact below holds the lock itself, starts a request, waits until PostgreSQL shows that request waiting
/// on exactly that lock, and then checks from PostgreSQL's own lock table that the waiting request holds
/// nothing except its own transaction id. A negative proves the lock is not taken where it should not be.
/// </para>
///
/// <para>
/// <b>Why nothing here is timing.</b> The test, not a race, decides the order: it holds the lock before the
/// request starts, and PostgreSQL grants a waiting lock in queue order. "Observed waiting" is a bounded wait on
/// a condition PostgreSQL reports (<c>pg_locks</c>), never a sleep. A negative proves "does not take the lock" by
/// completing WHILE the test still holds it, which a request that takes the lock cannot do.
/// </para>
///
/// <para>
/// <b>The serial-collections premise (ruling 5.6; every lock fact depends on it).</b> The key is system-wide, so
/// these facts are safe only because the Regression suite runs one test collection at a time
/// (<c>xunit.runner.json:3</c>, <c>parallelizeTestCollections</c> false): one class's held lock never meets another
/// class's request. Each fact also has its own database (a fresh container), so a request left running by another
/// fact cannot be the one waiter.
/// </para>
///
/// <para>
/// <b>Machinery.</b> The held lock uses the literal key <c>(148, 1)</c>, never a production constant, so a wrong key
/// in production fails the fact. In <c>pg_locks</c> the key is <c>locktype = 'advisory'</c>, <c>classid = 148</c>,
/// <c>objid = 1</c>, <c>objsubid = 2</c> (the two-integer form), requested as <c>ExclusiveLock</c>.
/// <see cref="WaitingPidsSql"/> returns the waiting backend's pid (one row asserted: one waiter);
/// <see cref="HoldsSql"/> lists that pid's locks: among the granted ones only <c>virtualxid</c>, and exactly one
/// ungranted lock, the pay-inputs key. TASK-14823-T (row (2)) and TASK-14831-T (row (3), the full census) add their
/// facts to this file; the machinery stays private here.
/// </para>
///
/// <para>
/// <b>Fixture.</b> A Backend host with the clock fixed at Thursday 5 March 2026 and the settlement go-live date
/// 1 January 2025 (the <c>SettlementReversalEndpointTests</c> supersede precedent: leaver ending 28 February 2026,
/// ferieår 2025, a TERMINATION settlement, a correction to 31 December 2025). The actor is a LocalHR scoped to STY01
/// and STY02 and is not the subject. Docker-gated: <b>CI-pending</b>.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class PayInputsLockCensusTests : IAsyncLifetime
{
    private static readonly DateOnly Today = new(2026, 3, 5);
    private static readonly DateOnly LeaverEnd = new(2026, 2, 28);
    private static readonly DateOnly GoLive = new(2025, 1, 1);
    private const int LeaverFerieaar = 2025;
    private const string ActorId = "hr_s148_pil_census";

    /// <summary>The waiters on the pay-inputs key: <c>(148, 1)</c> in the two-integer key space.</summary>
    private const string WaitingPidsSql =
        "SELECT pid FROM pg_locks WHERE locktype = 'advisory' AND classid = 148 AND objid = 1 AND objsubid = 2 AND NOT granted";

    /// <summary>Everything one backend holds or waits for. The three key columns are NULL on a <c>virtualxid</c> row
    /// (the one lock every waiting request holds), so they are read through <c>COALESCE</c>: a bare read would make
    /// <c>GetInt64</c> throw on a correct writer.</summary>
    private const string HoldsSql =
        "SELECT locktype, mode, granted, COALESCE(classid::bigint, -1), COALESCE(objid::bigint, -1), COALESCE(objsubid::int, -1) FROM pg_locks WHERE pid = @pid";

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;
    private WebApplicationFactory<Program> _host = null!;

    private string Cs => _harness.ConnectionString;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(Cs);
        // No leaver-flip job: a leaver seeded below must not be settled or flipped by a poll while a fact holds the lock.
        _factory = new StatsTidWebApplicationFactory(Cs, withoutLeaverJob: true);
        _host = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Settlement:GoLiveDate"] = GoLive.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                }));
            builder.ConfigureTestServices(services =>
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(Today)));
        });
        _ = _host.CreateClient(); // boot seeders before any fact seeds
    }

    public async Task DisposeAsync()
    {
        _host?.Dispose();
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    // ─── the positives: each writer takes the lock first and holds nothing else while it waits ───

    /// <summary>
    /// <b>F (CI).</b> The user edit that carries an organisation (a transfer STY01 to STY02 of someone who
    /// manages nobody) waits on <c>(148, 1)</c>, holds only its virtual transaction id, and completes 200 once
    /// the lock is released.
    /// <para><b>Red conditions (on <c>ac47d9f1</c>, no writer takes <c>(148, 1)</c>).</b> The request completes
    /// 200 before it is observed waiting: <c>Assert.True(observed)</c> in <see cref="AssertWaitsFirstAsync"/> fails.
    /// A request that took another lock first would fail the granted-locks assertion.</para>
    /// </summary>
    [Fact]
    public async Task UserEdit_CarryingOrganisationChange_WaitsFirst_HoldsNothingElse()
    {
        var person = await SeedPersonAsync(Cs, "STY01");
        var client = LocalHrClient(_host, ActorId, "STY01", "STY02");

        await AssertWaitsFirstAsync(
            () => PutUserAsync(client, Cs, person, new { primaryOrgId = "STY02" }),
            HttpStatusCode.OK, "the user edit carrying an organisation");
    }

    /// <summary>
    /// <b>F (CI).</b> The user edit that carries an agreement code (organisation absent) waits on the lock.
    /// <para><b>Red conditions.</b> As above: no writer takes the lock, so the request completes before it is
    /// observed waiting.</para>
    /// </summary>
    [Fact]
    public async Task UserEdit_CarryingAgreementCode_WaitsFirst_HoldsNothingElse()
    {
        var person = await SeedPersonAsync(Cs, "STY01");
        var client = LocalHrClient(_host, ActorId, "STY01");

        await AssertWaitsFirstAsync(
            () => PutUserAsync(client, Cs, person, new { agreementCode = "HK", effectiveFrom = "2026-03-05" }),
            HttpStatusCode.OK, "the user edit carrying an agreement code");
    }

    /// <summary><b>F (CI).</b> <c>PUT /api/admin/users/{id}/agreement-code</c> waits on the lock.
    /// <para><b>Red conditions.</b> As above.</para></summary>
    [Fact]
    public async Task DedicatedAgreementCodeRoute_WaitsFirst_HoldsNothingElse()
    {
        var person = await SeedPersonAsync(Cs, "STY01");
        var client = LocalHrClient(_host, ActorId, "STY01");

        await AssertWaitsFirstAsync(
            async () => await SendAsync(client, HttpMethod.Put, $"/api/admin/users/{person}/agreement-code",
                new { agreementCode = "HK", effectiveFrom = "2026-03-05" }, await VersionAsync(person)),
            HttpStatusCode.OK, "the dedicated agreement-code route");
    }

    /// <summary><b>F (CI).</b> <c>PUT /api/admin/employee-profiles/{id}</c> (the fraction 1.0 to 0.8, dated today)
    /// waits on the lock, before the employee lock and before any profile row lock.
    /// <para><b>Red conditions.</b> As above (and BC-11: a statement sent before the lock would show up as a granted
    /// <c>relation</c> lock and fail the granted-locks assertion, a production defect to report, never to loosen).</para></summary>
    [Fact]
    public async Task EmployeeProfilePut_WaitsFirst_HoldsNothingElse()
    {
        var person = await SeedPersonAsync(Cs, "STY01");
        var client = LocalHrClient(_host, ActorId, "STY01");

        await AssertWaitsFirstAsync(
            async () => await SendAsync(client, HttpMethod.Put, $"/api/admin/employee-profiles/{person}",
                new { effectiveFrom = "2026-03-05", partTimeFraction = 0.8m, position = (string?)null, employmentCategory = (string?)null },
                await VersionAsync(person)),
            HttpStatusCode.OK, "the employee-profile PUT");
    }

    /// <summary><b>F (CI).</b> AC-Q268f. The profile re-create (<c>PUT /api/admin/employee-profiles/{id}</c> with <c>If-None-Match: *</c>, dated
    /// Thursday 5 March 2026, the day the profile was closed) waits on the lock first, before the employee lock and before any profile row lock,
    /// holds nothing else, and answers 200 once the lock is released. The profile is closed through the route at the class clock (204) before the
    /// test takes the lock.
    /// <para><b>Red conditions.</b> On <c>319f8b68</c> the re-create answers 428 before its transaction, so the request completes while the test
    /// still holds the lock and <c>Assert.True(observed)</c> in <see cref="AssertWaitsFirstAsync"/> fails. A re-create that took another lock first
    /// would fail the granted-locks assertion.</para></summary>
    [Fact]
    public async Task EmployeeProfileRecreate_WaitsFirst_HoldsNothingElse()
    {
        var person = await SeedPersonAsync(Cs, "STY01");
        var client = LocalHrClient(_host, ActorId, "STY01");
        using (var closed = await SendAsync(client, HttpMethod.Delete, $"/api/admin/employee-profiles/{person}",
                   body: null, await VersionAsync(person)))
            Assert.True(closed.StatusCode == HttpStatusCode.NoContent, $"the set-up close: {(int)closed.StatusCode}: {await closed.Content.ReadAsStringAsync()}");

        await AssertWaitsFirstAsync(
            () => SendCreateAsync(client, $"/api/admin/employee-profiles/{person}",
                new { effectiveFrom = "2026-03-05", partTimeFraction = 0.8m, position = (string?)null, employmentCategory = (string?)null }),
            HttpStatusCode.OK, "the employee-profile re-create");
    }

    /// <summary><b>F (CI).</b> <c>DELETE /api/admin/employee-profiles/{id}</c> (the profile close) waits on the lock;
    /// the transaction is at explicit READ COMMITTED, so nothing but the virtual transaction id is held.
    /// <para><b>Red conditions.</b> As above.</para></summary>
    [Fact]
    public async Task ProfileClose_WaitsFirst_HoldsNothingElse()
    {
        var person = await SeedPersonAsync(Cs, "STY01");
        var client = LocalHrClient(_host, ActorId, "STY01");

        await AssertWaitsFirstAsync(
            async () => await SendAsync(client, HttpMethod.Delete, $"/api/admin/employee-profiles/{person}",
                body: null, await VersionAsync(person)),
            HttpStatusCode.NoContent, "the profile close");
    }

    /// <summary><b>F (CI).</b> The employment start-date PUT (none to Monday 5 January 2026) waits on the lock.
    /// <para><b>Red conditions.</b> As above.</para></summary>
    [Fact]
    public async Task EmploymentStartDatePut_WaitsFirst_HoldsNothingElse()
    {
        var person = await SeedPersonAsync(Cs, "STY01");
        var client = LocalHrClient(_host, ActorId, "STY01");

        await AssertWaitsFirstAsync(
            async () => await SendAsync(client, HttpMethod.Put, $"/api/admin/employees/{person}/employment-start-date",
                new { employmentStartDate = "2026-01-05" }, await VersionAsync(person)),
            HttpStatusCode.OK, "the employment start-date PUT");
    }

    /// <summary><b>F (CI).</b> The employment end-date PUT (none to Thursday 31 December 2026) waits on the lock.
    /// <para><b>Red conditions.</b> As above.</para></summary>
    [Fact]
    public async Task EmploymentEndDatePut_WaitsFirst_HoldsNothingElse()
    {
        var person = await SeedPersonAsync(Cs, "STY01");
        var client = LocalHrClient(_host, ActorId, "STY01");

        await AssertWaitsFirstAsync(
            async () => await SendAsync(client, HttpMethod.Put, $"/api/admin/employees/{person}/employment-end-date",
                new { employmentEndDate = "2026-12-31" }, await VersionAsync(person)),
            HttpStatusCode.OK, "the employment end-date PUT");
    }

    /// <summary><b>F (CI).</b> A settlement reversal that carries an end-date correction (reverse-and-supersede,
    /// the leaver's end date 28 February 2026 corrected to 31 December 2025) waits on the lock, before the employee
    /// lock and the users row lock.
    /// <para><b>Red conditions.</b> As above: <c>SettlementReversalService</c> takes no <c>(148, 1)</c> lock, so the
    /// reversal completes 200 before it is observed waiting.</para></summary>
    [Fact]
    public async Task SettlementReversalWithEndDateCorrection_WaitsFirst_HoldsNothingElse()
    {
        var leaver = await SeedSettledLeaverAsync();
        var client = LocalHrClient(_host, ActorId, "STY01");

        await AssertWaitsFirstAsync(
            () => SendAsync(client, HttpMethod.Post, $"/api/admin/employees/{leaver}/settlement-reversal", new
            {
                entitlementYear = LeaverFerieaar,
                expectedSettlementSequence = 1,
                mode = "REVERSE_AND_SUPERSEDE",
                hasEndDateCorrection = true,
                correctedEndDate = "2025-12-31",
                expectedUserVersion = 1,
            }, 1L),
            HttpStatusCode.OK, "the settlement reversal with an end-date correction");
    }

    // ─── the negatives: the lock is not taken where it should not be ───

    /// <summary>
    /// <b>R.</b> A user edit with no organisation and no agreement code (a display-name change) completes 200
    /// WHILE the test holds the lock.
    /// <para><b>Red conditions.</b> Taking the lock unconditionally (the user edit's guard
    /// <c>request.PrimaryOrgId is not null || request.AgreementCode is not null</c> removed) makes the request
    /// wait: <c>AssertCompletesWhileHeldAsync</c> fails with "still waiting".</para>
    /// </summary>
    [Fact]
    public async Task UserEdit_CarryingNeither_DoesNotWait()
    {
        var person = await SeedPersonAsync(Cs, "STY01");
        var client = LocalHrClient(_host, ActorId, "STY01");

        await AssertCompletesWhileHeldAsync(
            () => PutUserAsync(client, Cs, person, new { displayName = "S148 Renamed Under The Lock" }),
            HttpStatusCode.OK, "the display-name edit");
    }

    /// <summary>
    /// <b>N (CI; mutation M-12).</b> // S150 R3 (REF:152, :278): this fact was <c>BareSettlementReversal_DoesNotWait</c>.
    /// A reversal re-derives the reversed year's quota use in every mode, and the re-derivation reads the dated
    /// configuration, so a bare reversal (no end-date correction) now waits for the pay-inputs lock, SHARED (the payroll
    /// routes' mode: it runs beside a recording and waits for a dated configuration writer), as the first statement,
    /// holding nothing else, and answers 200 once the lock is released. The census's purpose is kept: a writer takes the
    /// lock first and alone, in the right mode. Spec (REF:152, :278; owner R3): "waits first, shared, holds nothing else",
    /// like <see cref="CalculateAndExport_WaitsFirst_Shared_HoldsNothingElse"/>.
    /// <para><b>Red conditions.</b> M-12 (the bare reversal takes the <c>employee-</c> lock before the pay-inputs lock):
    /// the granted-locks assertion in <see cref="AssertHoldsNothingElseSharedAsync"/> finds an advisory lock besides the
    /// virtual transaction id. A reversal that takes no pay-inputs lock completes before it is observed waiting
    /// (<c>Assert.True(observed)</c>); one that takes it exclusive fails the <c>ShareLock</c> assertion.</para>
    /// </summary>
    [Fact]
    public async Task BareSettlementReversal_WaitsFirst_Shared_HoldsNothingElse()
    {
        var leaver = await SeedSettledLeaverAsync();
        var client = LocalHrClient(_host, ActorId, "STY01");

        await AssertWaitsFirstSharedAsync(
            () => SendAsync(client, HttpMethod.Post, $"/api/admin/employees/{leaver}/settlement-reversal",
                new { entitlementYear = LeaverFerieaar, expectedSettlementSequence = 1, mode = "BARE" }, 1L),
            HttpStatusCode.OK, "the bare settlement reversal");
    }

    /// <summary>
    /// <b>N (CI).</b> R3: a reverse-and-supersede WITHOUT an end-date correction waits for the lock SHARED too, first,
    /// holding nothing else (the leaver ends 28 February 2026, the TERMINATION settlement of ferieår 2025 is reversed and
    /// re-settled against the unchanged end date, 200 after the release). The fact with a correction,
    /// <see cref="SettlementReversalWithEndDateCorrection_WaitsFirst_HoldsNothingElse"/>, keeps its exclusive take.
    /// <para><b>Red conditions.</b> A reversal that takes the lock exclusive in every supersede mode fails the
    /// <c>ShareLock</c> assertion; one that takes none is never observed waiting.</para>
    /// </summary>
    [Fact]
    public async Task ReverseAndSupersedeWithoutCorrection_WaitsFirst_Shared_HoldsNothingElse()
    {
        var leaver = await SeedSettledLeaverAsync();
        var client = LocalHrClient(_host, ActorId, "STY01");

        await AssertWaitsFirstSharedAsync(
            () => SendAsync(client, HttpMethod.Post, $"/api/admin/employees/{leaver}/settlement-reversal",
                new { entitlementYear = LeaverFerieaar, expectedSettlementSequence = 1, mode = "REVERSE_AND_SUPERSEDE", hasEndDateCorrection = false }, 1L),
            HttpStatusCode.OK, "the reverse-and-supersede without an end-date correction");
    }

    /// <summary>
    /// <b>F (CI).</b> R23 (BC-11): <c>POST /api/admin/users</c> takes the pay-inputs lock EXCLUSIVE as its first statement.
    /// A new employee's agreement-code, organisation and profile rows decide which employees a dated configuration write
    /// covers, so a creation must not land in the middle of one: it waits on <c>(148, 1)</c>, holds only its virtual
    /// transaction id, and answers 201 once the lock is released.
    /// <para><b>Red conditions.</b> On <c>43228bf7</c> the creation takes no pay-inputs lock, so it completes 201 while the
    /// test holds the lock and <c>Assert.True(observed)</c> in <see cref="AssertWaitsFirstAsync"/> fails.</para>
    /// </summary>
    [Fact]
    public async Task UserCreation_WaitsFirst_HoldsNothingElse()
    {
        var client = GlobalAdminClient(_host);
        var newUserId = "emp_s150_pil_" + Guid.NewGuid().ToString("N")[..8];

        await AssertWaitsFirstAsync(
            () => client.PostAsJsonAsync("/api/admin/users", new
            {
                userId = newUserId,
                username = newUserId,
                password = "TestPassword123!",
                displayName = "S150 PIL creation",
                email = "s150.pil.creation@example.com",
                primaryOrgId = "STY01",
                agreementCode = "AC",
                okVersion = "OK24",
            }),
            HttpStatusCode.Created, "the user creation");
    }

    // ─── row (2) (TASK-14823-T): the six configuration writes wait first and hold nothing else ───
    //
    // The actor is a GlobalAdmin (the five configuration routes are GlobalAdminOnly or, for the local profile,
    // LocalAdminOrAbove). Everything a request needs before its transaction (a published predecessor, a draft, a
    // deactivation) is done through the real routes BEFORE the test takes the lock; the dates are on or before the
    // class clock (Thursday 5 March 2026) and a Monday where a Monday-only field could change.

    /// <summary>
    /// <b>F (CI).</b> <c>POST /api/agreement-configs/{id}/publish</c> (a draft whose Monday-only fields equal its
    /// predecessor's, date omitted, so today) waits on <c>(148, 1)</c>, holds only its virtual transaction id, and
    /// answers 200 once the lock is released.
    /// <para><b>Red conditions (before TASK-14823 no configuration write takes <c>(148, 1)</c>).</b> The publish
    /// completes 200 while the lock is held, so <c>Assert.True(observed)</c> in <see cref="AssertWaitsFirstAsync"/>
    /// fails. A publish that took another lock first would fail the granted-locks assertion. The serial premise is
    /// the class's.</para>
    /// </summary>
    [Fact]
    public async Task AgreementConfigPublish_WaitsFirst_HoldsNothingElse()
    {
        var client = GlobalAdminClient(_host);
        var code = "PILPUB" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var (firstId, firstVersion) = await CreateConfigDraftAsync(client, code, "S148 pay-inputs lock census, predecessor");
        using (var first = await SendAsync(client, HttpMethod.Post, $"/api/agreement-configs/{firstId}/publish",
                   new { appliesFrom = "2026-03-02" }, firstVersion))
            Assert.True(first.StatusCode == HttpStatusCode.OK, $"the predecessor publish: {await first.Content.ReadAsStringAsync()}");
        var (draftId, draftVersion) = await CreateConfigDraftAsync(client, code, "S148 pay-inputs lock census, successor");

        await AssertWaitsFirstAsync(
            () => SendAsync(client, HttpMethod.Post, $"/api/agreement-configs/{draftId}/publish", body: null, draftVersion),
            HttpStatusCode.OK, "the agreement-config publish");
    }

    /// <summary>
    /// <b>F (CI).</b> <c>POST /api/admin/position-overrides</c> ((AC, OK24, <c>SPECIALIST</c>), a weekly norm of 35 h,
    /// dated Monday 2 March 2026) waits on the lock and answers 201 after the release. S150 TASK-15072-T (R-5a-136): the
    /// body set the retired norm period 8; the override's one field is the weekly norm, which a Monday date admits.
    /// <para><b>Red conditions.</b> As above: the create completes before it is observed waiting.</para>
    /// </summary>
    [Fact]
    public async Task PositionOverrideCreate_WaitsFirst_HoldsNothingElse()
    {
        var client = GlobalAdminClient(_host);

        await AssertWaitsFirstAsync(
            () => client.PostAsJsonAsync("/api/admin/position-overrides", OverrideBody("SPECIALIST", 35m, "2026-03-02")),
            HttpStatusCode.Created, "the position-override create");
    }

    /// <summary>
    /// <b>F (CI).</b> <c>PUT /api/admin/position-overrides/{id}</c> on the fact's own (AC, OK24, <c>RESEARCHER</c>)
    /// override (created in the set-up through the route at a weekly norm of 35 h, dated Monday 23 February 2026; the PUT
    /// changes it to 36 h, dated Monday 2 March 2026, with its real version) waits on the lock and answers 200 after the
    /// release. S150 TASK-15072-T (R-5a-136): the PUT changed the retired norm period (4 to 8) of the seeded override, which
    /// no longer exists.
    /// <para><b>Red conditions</b> (<c>15072-T/L-5</c>). As above: the PUT takes a row lock before it waits for the
    /// pay-inputs lock, so the waiting backend holds a relation or tuple lock and <c>AssertHoldsNothingElseAsync</c> fails.</para>
    /// </summary>
    [Fact]
    public async Task PositionOverrideUpdate_WaitsFirst_HoldsNothingElse()
    {
        var client = GlobalAdminClient(_host);
        var (overrideId, version) = await CreateOwnOverrideAsync(client, "RESEARCHER", 35m, "2026-02-23");

        await AssertWaitsFirstAsync(
            () => SendAsync(client, HttpMethod.Put, $"/api/admin/position-overrides/{overrideId}",
                OverrideBody("RESEARCHER", 36m, "2026-03-02"), version),
            HttpStatusCode.OK, "the position-override PUT");
    }

    /// <summary>
    /// <b>F (CI).</b> <c>POST /api/admin/position-overrides/{id}/deactivate</c> on the fact's own (AC, OK24,
    /// <c>TEACHING_STAFF</c>) override (created in the set-up through the route; it sets no weekly norm, so switching it off
    /// changes none and needs no Monday), its real version, date omitted, waits on the lock and answers 200 after the
    /// release. S150 TASK-15072-T: the fact read the seeded RESEARCHER override, which no longer exists.
    /// <para><b>Red conditions.</b> As above.</para>
    /// </summary>
    [Fact]
    public async Task PositionOverrideDeactivate_WaitsFirst_HoldsNothingElse()
    {
        var client = GlobalAdminClient(_host);
        var (overrideId, version) = await CreateOwnOverrideAsync(client, "TEACHING_STAFF", null, null);

        await AssertWaitsFirstAsync(
            () => SendAsync(client, HttpMethod.Post, $"/api/admin/position-overrides/{overrideId}/deactivate", body: null, version),
            HttpStatusCode.OK, "the position-override deactivate");
    }

    /// <summary>
    /// <b>F (CI).</b> <c>POST /api/admin/position-overrides/{id}/activate</c> on the fact's own (AC, OK24,
    /// <c>DEPARTMENT_HEAD</c>) override (created in the set-up through the route, setting no weekly norm, dated Monday
    /// 23 February 2026 so the later deactivation does not precede it), deactivated
    /// beforehand (dated Monday 2 March 2026, through the route, before the test takes the lock), its real version, date
    /// omitted, waits on the lock and answers 200 after the release. S150 TASK-15072-T: the fact read the seeded
    /// RESEARCHER override, which no longer exists.
    /// <para><b>Red conditions.</b> As above.</para>
    /// </summary>
    [Fact]
    public async Task PositionOverrideActivate_WaitsFirst_HoldsNothingElse()
    {
        var client = GlobalAdminClient(_host);
        var (overrideId, version) = await CreateOwnOverrideAsync(client, "DEPARTMENT_HEAD", null, "2026-02-23");
        using (var deactivated = await SendAsync(client, HttpMethod.Post, $"/api/admin/position-overrides/{overrideId}/deactivate",
                   new { appliesFrom = "2026-03-02" }, version))
            Assert.True(deactivated.StatusCode == HttpStatusCode.OK, $"the set-up deactivation: {await deactivated.Content.ReadAsStringAsync()}");
        var inactiveVersion = await OverrideVersionAsync(overrideId);

        await AssertWaitsFirstAsync(
            () => SendAsync(client, HttpMethod.Post, $"/api/admin/position-overrides/{overrideId}/activate", body: null, inactiveVersion),
            HttpStatusCode.OK, "the position-override activate");
    }

    /// <summary>
    /// <b>F (CI).</b> <c>PUT /api/config/STY01/profile/HK/OK24</c> (<c>If-None-Match: *</c>, dated Monday 2 March 2026,
    /// <c>maxOvertimeHoursPerPeriod</c> only) waits on the lock and answers 200 after the release.
    /// <para><b>Red conditions.</b> As above: before TASK-14823 the profile write takes no pay-inputs lock.</para>
    /// </summary>
    [Fact]
    public async Task LocalProfileWrite_WaitsFirst_HoldsNothingElse()
    {
        var client = GlobalAdminClient(_host);

        await AssertWaitsFirstAsync(
            () => PutProfileAsync(client, "STY01", ifMatchVersion: null, "2026-03-02", 30m),
            HttpStatusCode.OK, "the local-profile write");
    }

    /// <summary>
    /// <b>F (CI).</b> AC-C2u case 1 (ruling A9, Case A). A local-profile save whose predecessor is superseded while it
    /// waits for the pay-inputs lock is refused with the route's existing 412 and writes nothing. R1 of STY01's (HK,
    /// OK24) profile runs from Monday 5 January 2026 at version 1. The request (<c>If-Match: "1"</c>, dated Monday
    /// 2 March 2026, <c>maxOvertimeHoursPerPeriod</c> only) reads R1 before its transaction, then waits for the lock the test
    /// holds. Once PostgreSQL shows it waiting, the test closes R1 at Monday 2 February 2026 and inserts R2 from that
    /// date at version 1. On release the request locks R2, whose version also satisfies <c>If-Match: "1"</c> and
    /// whose start is BEFORE the request's date, so only the comparison of the locked row with the row the request
    /// read can refuse it: 412 whose <c>currentState</c> names R2, R1 closed and R2 open and no third profile row,
    /// and no audit row, outbox event or worklist row from the request. One HK person in STY01 has March 2026
    /// exported, so a save that went through would list March and "no worklist row" can fail.
    /// <para><b>Red conditions.</b> Before TASK-14823 the local-profile write takes no pay-inputs lock, so the
    /// request never waits and the "observed waiting" assertion fails. The guard's own RED is M-49 (CI-M5): with BOTH
    /// identity checks removed (the repository's step 2b and the id half of the route's guard 6b) and both version
    /// checks kept, the stale <c>If-Match: "1"</c> passes against R2, the
    /// request supersedes R2 at 2 March and answers 200, so the 412 assertion, the "R2 open" assertion, the "no
    /// audit row" assertion and the "no worklist row" assertion (March) all fail.</para>
    /// </summary>
    [Fact]
    public async Task LocalProfileWrite_PredecessorSupersededDuringTheWait_Refused412_NothingWritten() =>
        await RunStalePredecessorCaseAsync(requestDate: "2026-03-02", r2From: new DateOnly(2026, 2, 2));

    /// <summary>
    /// <b>F (CI).</b> AC-C2u case 2 (the ordering Step 5a cycle 1 found). As case 1, but R2 is inserted from Monday
    /// 9 March 2026, AFTER the request's date (Monday 2 March 2026): R1 is closed at 9 March and R2 opens that day at
    /// version 1. The request locks R2, its version passes, and the date it carries is before R2's start, so the
    /// repository's backdate guard ("a new profile cannot start before its predecessor") would refuse it with a 400
    /// naming a predecessor the caller never saw. The ruled answer is the same 412 "refresh and retry" whose
    /// <c>currentState</c> names R2, and nothing is written.
    /// <para><b>Red conditions.</b> On <c>bb72fea1</c> (identity check absent, backdate guard first) the request
    /// answers 400 <c>Invalid profile supersession</c>, so the 412 assertion fails. M-49 (both identity checks removed,
    /// both version checks kept) reproduces that 400 here; removing the repository's step 2b alone already does.</para>
    /// </summary>
    [Fact]
    public async Task LocalProfileWrite_PredecessorSupersededLaterThanTheRequestDate_Refused412Not400_NothingWritten() =>
        await RunStalePredecessorCaseAsync(requestDate: "2026-03-02", r2From: new DateOnly(2026, 3, 9));

    private async Task RunStalePredecessorCaseAsync(string requestDate, DateOnly r2From)
    {
        const string org = "STY01";
        var r1 = Guid.NewGuid();
        var r2 = Guid.NewGuid();
        await ExecProfileSqlAsync(
            """
            INSERT INTO local_agreement_profiles
                (profile_id, org_id, agreement_code, ok_version, effective_from, effective_to, max_overtime_hours_per_period, created_by, version)
            VALUES (@id, 'STY01', 'HK', 'OK24', @from, NULL, 20, 'seed_r1', 1)
            """, ("id", r1), ("from", new DateOnly(2026, 1, 5)));
        // March 2026 is exported for one HK person of STY01: a save that reached the hand-off would list it.
        var person = await SeedPersonAsync(Cs, org, "HK");
        await ExecProfileSqlAsync(
            """
            INSERT INTO payroll_export_records
                (export_id, period_id, employee_id, year, month, original_lines, current_effective_lines, content_hash)
            VALUES (gen_random_uuid(), NULL, @e, 2026, 3,
                    '[{"wageType":"SLS_0110","hours":7.4}]'::jsonb, '[{"wageType":"SLS_0110","hours":7.4}]'::jsonb, 'hash-2026-3')
            """, ("e", person));
        var client = GlobalAdminClient(_host);
        const string who = "the local-profile save with a stale predecessor";

        await using var held = await HeldLock.AcquireAsync(Cs);
        var request = PutProfileAsync(client, org, ifMatchVersion: 1, requestDate, 30m);

        var observed = await PriorMonthExportRaceTests.WaitUntilAsync(
            async () => (await WaitingPidsAsync()).Count > 0, TimeSpan.FromSeconds(30), () => request.IsCompleted);
        var early = string.Empty;
        if (request.IsCompletedSuccessfully)
        {
            var answered = await request;
            early = $" The request already answered {(int)answered.StatusCode}: {await answered.Content.ReadAsStringAsync()}";
        }
        Assert.True(observed,
            $"{who} was never observed waiting on the pay-inputs lock (148, 1) (request status: {request.Status}).{early}" +
            PriorMonthExportRaceTests.DescribeFault(request));
        Assert.False(request.IsCompleted, $"{who} finished while the pay-inputs lock was still held.");
        await AssertHoldsNothingElseAsync(Assert.Single(await WaitingPidsAsync()), who);

        // The other administrator's save, committed while the request waits: R1 closed, R2 opened from the same day.
        await ExecProfileSqlAsync(
            "UPDATE local_agreement_profiles SET effective_to = @cut WHERE profile_id = @r1",
            ("r1", r1), ("cut", r2From));
        await ExecProfileSqlAsync(
            """
            INSERT INTO local_agreement_profiles
                (profile_id, org_id, agreement_code, ok_version, effective_from, effective_to, max_overtime_hours_per_period, created_by, version)
            VALUES (@r2, 'STY01', 'HK', 'OK24', @cut, NULL, 25, 'seed_r2', 1)
            """, ("r2", r2), ("cut", r2From));

        await held.ReleaseAsync();
        using var rsp = await request;
        var body = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.PreconditionFailed,
            $"{who} should answer 412 once the lock is released, got {(int)rsp.StatusCode}: {body}");
        // The 412 tells the caller what is current now: R2.
        using (var json = System.Text.Json.JsonDocument.Parse(body))
        {
            var current = json.RootElement.GetProperty("currentState");
            Assert.Equal(r2, current.GetProperty("profileId").GetGuid());
        }

        Assert.Equal(2L, await ScalarLongAsync(Cs,
            "SELECT COUNT(*) FROM local_agreement_profiles WHERE org_id = 'STY01' AND agreement_code = 'HK' AND ok_version = 'OK24'"));
        Assert.Equal(1L, await ScalarLongAsync(Cs,
            "SELECT COUNT(*) FROM local_agreement_profiles WHERE profile_id = @r1 AND effective_to = @cut",
            ("r1", r1), ("cut", r2From)));
        Assert.Equal(1L, await ScalarLongAsync(Cs,
            "SELECT COUNT(*) FROM local_agreement_profiles WHERE profile_id = @r2 AND effective_to IS NULL AND version = 1 AND max_overtime_hours_per_period = 25",
            ("r2", r2)));
        Assert.Equal(0L, await ScalarLongAsync(Cs,
            "SELECT COUNT(*) FROM local_agreement_profile_audit WHERE actor_id = @a", ("a", "ADMIN_S148_ORG")));
        Assert.Equal(0L, await ScalarLongAsync(Cs,
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = 'local-agreement-profile-STY01-HK-OK24'"));
        Assert.Equal(0L, await ScalarLongAsync(Cs,
            "SELECT COUNT(*) FROM audit_projection WHERE actor_id = @a", ("a", "ADMIN_S148_ORG")));
        Assert.Equal(0L, await ScalarLongAsync(Cs,
            "SELECT COUNT(*) FROM hr_backdate_worklist WHERE employee_id = @e", ("e", person)));
    }

    // ─── row (3) (TASK-14831-T): the two recording routes take the lock SHARED, first, and hold nothing else ───
    //
    // Each fact builds a payroll host over this class's container (the class's fixture is unchanged), makes the month ready
    // through the product's own routes, and only then takes the lock. The class clock is Thursday 5 March 2026, so the month
    // is February 2026 (it opens on a Sunday, so the months-in-order check needs January APPROVED). A shared waiter shows
    // mode ShareLock in pg_locks where the writers of rows (1) and (2) show ExclusiveLock.

    private static readonly (DateOnly Start, DateOnly End) January2026 = (new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
    private static readonly (DateOnly Start, DateOnly End) February2026 = (new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28));

    /// <summary>
    /// <b>F (CI).</b> <c>POST /api/payroll/calculate-and-export</c> of February 2026 (January and February APPROVED) is
    /// started while the test holds <c>(148, 1)</c> exclusive. The calculation runs first (it takes no lock); the export then
    /// waits on the key, holds only its virtual transaction id, waits in <c>ShareLock</c> mode, and answers 200 once the lock
    /// is released.
    /// <para><b>Red conditions (before TASK-14831 the export takes no pay-inputs lock).</b> The request completes 200 while
    /// the lock is held, so <c>Assert.True(observed)</c> in <see cref="AssertWaitsFirstSharedAsync"/> fails. An export that
    /// took the lock exclusive would fail the <c>ShareLock</c> assertion; one that took another lock first would fail the
    /// granted-locks assertion.</para>
    /// </summary>
    [Fact]
    public async Task CalculateAndExport_WaitsFirst_Shared_HoldsNothingElse()
    {
        await TestFixtures.SeedWageTypeMappingsAsync(_harness.Factory);
        await using var payroll = PayInputsLockTestKit.PayrollHost.Start(Cs);
        var employee = await PayInputsLockTestKit.SeedPayableEmployeeAsync(Cs, "STY01", January2026, February2026);

        await AssertWaitsFirstSharedAsync(
            () => payroll.ExportAsync(employee, "STY01", February2026.Start, February2026.End),
            HttpStatusCode.OK, "the export (calculate-and-export)");
    }

    /// <summary>
    /// <b>F (CI).</b> <c>POST /api/payroll/recalculate</c> of February 2026, already exported through the route, is started
    /// while the test holds <c>(148, 1)</c> exclusive. The recalculation runs first; the correction then waits on the key,
    /// holds only its virtual transaction id, waits in <c>ShareLock</c> mode, and answers 200 once the lock is released.
    /// <para><b>Red conditions.</b> As above: before TASK-14831 the correction takes no pay-inputs lock, so it completes
    /// before it is observed waiting.</para>
    /// </summary>
    [Fact]
    public async Task Recalculate_WaitsFirst_Shared_HoldsNothingElse()
    {
        await TestFixtures.SeedWageTypeMappingsAsync(_harness.Factory);
        await using var payroll = PayInputsLockTestKit.PayrollHost.Start(Cs);
        var employee = await PayInputsLockTestKit.SeedPayableEmployeeAsync(Cs, "STY01", January2026, February2026);
        using (var first = await payroll.ExportAsync(employee, "STY01", February2026.Start, February2026.End))
            Assert.True(first.StatusCode == HttpStatusCode.OK, $"the set-up export: {await first.Content.ReadAsStringAsync()}");

        await AssertWaitsFirstSharedAsync(
            () => payroll.RecalculateAsync(employee, "STY01", February2026.Start, February2026.End, Guid.NewGuid()),
            HttpStatusCode.OK, "the correction (recalculate)");
    }

    /// <summary>The wait of <see cref="AssertWaitsFirstAsync"/> for a SHARED taker: one waiter, holding nothing else, in
    /// <c>ShareLock</c> mode, completing with <paramref name="success"/> after the release.</summary>
    private async Task AssertWaitsFirstSharedAsync(
        Func<Task<HttpResponseMessage>> send, HttpStatusCode success, string who)
    {
        await using var held = await HeldLock.AcquireAsync(Cs);
        var request = send();

        var observed = await PriorMonthExportRaceTests.WaitUntilAsync(
            async () => (await WaitingPidsAsync()).Count > 0, TimeSpan.FromSeconds(30), () => request.IsCompleted);
        var early = request.IsCompletedSuccessfully
            ? $" The request already answered {(int)request.Result.StatusCode}: {await request.Result.Content.ReadAsStringAsync()}"
            : string.Empty;
        Assert.True(observed,
            $"{who} was never observed waiting on the pay-inputs lock (148, 1) (request status: {request.Status}). " +
            $"No recording route takes the lock here, or the request ended before it.{early}" +
            PriorMonthExportRaceTests.DescribeFault(request));
        Assert.False(request.IsCompleted, $"{who} finished while the pay-inputs lock was still held.");

        var pid = Assert.Single(await WaitingPidsAsync()); // one waiter: the key is system-wide (ruling 5.6)
        await AssertHoldsNothingElseSharedAsync(pid, who);

        await held.ReleaseAsync();
        var rsp = await request;
        Assert.True(rsp.StatusCode == success,
            $"{who} should answer {(int)success} once the lock is released, got {(int)rsp.StatusCode}: {await rsp.Content.ReadAsStringAsync()}");
    }

    /// <summary>As <see cref="AssertHoldsNothingElseAsync"/>, for a shared taker: among the granted locks only
    /// <c>virtualxid</c>, and exactly one ungranted lock, the pay-inputs key, requested as <c>ShareLock</c>.</summary>
    private async Task AssertHoldsNothingElseSharedAsync(int pid, string who)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(HoldsSql, conn);
        cmd.Parameters.AddWithValue("pid", pid);
        var granted = new List<string>();
        var waiting = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var row = $"{reader.GetString(0)}/{reader.GetString(1)}/{reader.GetInt64(3)}/{reader.GetInt64(4)}/{reader.GetInt32(5)}";
            (reader.GetBoolean(2) ? granted : waiting).Add(row);
        }

        Assert.True(granted.All(g => g.StartsWith("virtualxid/", StringComparison.Ordinal)),
            $"{who} holds a lock other than its virtual transaction id while waiting for the pay-inputs lock: {string.Join("; ", granted)}");
        var only = Assert.Single(waiting);
        Assert.Equal("advisory/ShareLock/148/1/2", only);
    }

    // ─── S150 TASK-15011-T (AC-1.2; P-9, REF:170): the four customary-day routes wait first and hold nothing else ───
    //
    // "Both writers in the lock census": the customs writer takes the pay-inputs lock exclusive as the first statement of every
    // route's transaction. Every request here is a LocalAdmin of STY01 (the routes' policy); the custom each route acts on is
    // seeded by SQL BEFORE the test takes the lock, so the request's only wait is the lock. The class clock is Thursday 5 March 2026.

    private const string CustomsActorId = "ladm_s150_pil_customs";

    /// <summary>
    /// <b>F (CI).</b> AC-1.2, P-9. <c>POST /api/config/STY01/customary-days</c> (24 December, a whole-day paid day off given to
    /// all, valid from Monday 2 March 2026) waits on <c>(148, 1)</c>, holds only its virtual transaction id, and answers 201
    /// once the lock is released.
    /// <para><b>Red conditions (on <c>f717007d</c>, the customs routes take no pay-inputs lock).</b> The create completes 201
    /// while the test holds the lock, so <c>Assert.True(observed)</c> in <see cref="AssertWaitsFirstAsync"/> fails. A route that
    /// took the organisation row lock first would fail the granted-locks assertion.</para>
    /// </summary>
    [Fact]
    public async Task CustomaryDayCreate_WaitsFirst_HoldsNothingElse()
    {
        var client = CustomaryDaysTests.LocalAdminClient(_host, CustomsActorId, "STY01");

        await AssertWaitsFirstAsync(
            () => client.PostAsJsonAsync("/api/config/STY01/customary-days", new
            {
                recurringMonth = 12, recurringDay = 24, kind = "PAID_DAY_OFF", part = "WHOLE_DAY",
                paidMode = "GIVEN_TO_ALL", validFrom = "2026-03-02",
            }),
            HttpStatusCode.Created, "the customary-day create");
    }

    /// <summary>
    /// <b>F (CI).</b> AC-1.2, P-9. <c>POST …/customary-days/{id}/withdraw</c> on an open custom (valid from Monday 5 January 2026;
    /// <c>validTo</c> Monday 2 March 2026) waits on the lock, holds only its virtual transaction id, and answers 200 after the release.
    /// <para><b>Red conditions.</b> As the create: no customs route takes the lock on <c>f717007d</c>, so the withdraw completes
    /// before it is observed waiting.</para>
    /// </summary>
    [Fact]
    public async Task CustomaryDayWithdraw_WaitsFirst_HoldsNothingElse()
    {
        var client = CustomaryDaysTests.LocalAdminClient(_host, CustomsActorId, "STY01");
        var customId = await SeedCustomAsync(validFrom: new DateOnly(2026, 1, 5), validTo: null);

        await AssertWaitsFirstAsync(
            () => client.PostAsJsonAsync($"/api/config/STY01/customary-days/{customId}/withdraw", new { validTo = "2026-03-02" }),
            HttpStatusCode.OK, "the customary-day withdraw");
    }

    /// <summary>
    /// <b>F (CI).</b> AC-1.2, P-9. <c>POST …/customary-days/{id}/reinstate</c> on a withdrawn custom (valid from Monday 5 January
    /// 2026 to Monday 2 March 2026; reinstated from Monday 2 March 2026) waits on the lock, holds only its virtual transaction id,
    /// and answers 201 after the release.
    /// <para><b>Red conditions.</b> As the create: the reinstate completes before it is observed waiting.</para>
    /// </summary>
    [Fact]
    public async Task CustomaryDayReinstate_WaitsFirst_HoldsNothingElse()
    {
        var client = CustomaryDaysTests.LocalAdminClient(_host, CustomsActorId, "STY01");
        var customId = await SeedCustomAsync(validFrom: new DateOnly(2026, 1, 5), validTo: new DateOnly(2026, 3, 2));

        await AssertWaitsFirstAsync(
            () => client.PostAsJsonAsync($"/api/config/STY01/customary-days/{customId}/reinstate", new { validFrom = "2026-03-02" }),
            HttpStatusCode.Created, "the customary-day reinstate");
    }

    /// <summary>
    /// <b>F (CI).</b> AC-1.2, AC-1.3, P-9, P-11. <c>POST …/customary-days/{id}/void</c> on a custom not yet started (valid from
    /// Wednesday 1 April 2026, after the class clock) waits on the lock, holds only its virtual transaction id, and answers 200
    /// after the release.
    /// <para><b>Red conditions.</b> On <c>f717007d</c> the route does not exist, so the request answers 404 at once and
    /// <c>Assert.True(observed)</c> fails ("The request already answered 404"). Once the route exists without the lock (mutation
    /// <c>15011-T/L-5</c>), it completes 200 before it is observed waiting and the same assertion fails.</para>
    /// </summary>
    [Fact]
    public async Task CustomaryDayVoid_WaitsFirst_HoldsNothingElse()
    {
        var client = CustomaryDaysTests.LocalAdminClient(_host, CustomsActorId, "STY01");
        var customId = await SeedCustomAsync(validFrom: new DateOnly(2026, 4, 1), validTo: null);

        await AssertWaitsFirstAsync(
            () => client.PostAsync($"/api/config/STY01/customary-days/{customId}/void", content: null),
            HttpStatusCode.OK, "the customary-day void");
    }

    // ─── S150 TASK-15012-T (AC-1.2; P-9, REF:170): the three HR-facts routes wait first and hold nothing else ───
    //
    // The HR-facts writer takes the pay-inputs lock exclusive as the first statement of every route's transaction. Every request is
    // a LocalHR of STY01 and STY02 who is not the subject (the routes' policy and scope floor). The scheduled row the void and the
    // replace act on is seeded by SQL BEFORE the test takes the lock, so the request's only wait is the lock. Dates (clock Thursday
    // 5 March 2026): Monday 2 March 2026 is past; Wednesday 1 April 2026 is not yet started; Wednesday 15 April 2026 is after it.

    private const string HrFactsActorId = "hr_s150_pil_hrfacts";

    /// <summary>A person of STY01 and, when <paramref name="scheduledFrom"/> is given, one open HR-facts row (off the flex scheme) starting then, by SQL (version 1).</summary>
    private async Task<string> SeedPersonWithScheduledRowAsync(DateOnly? scheduledFrom)
    {
        var person = await SeedPersonAsync(Cs, "STY01");
        if (scheduledFrom is { } from)
            await ExecProfileSqlAsync(
                "INSERT INTO employee_hr_facts (employee_id, on_flex_scheme, effective_from) VALUES (@e, FALSE, @from)",
                ("e", person), ("from", from));
        return person;
    }

    private static HttpRequestMessage HrFactsRequest(HttpMethod method, string url, object? body, string? ifMatch, bool ifNoneMatchStar)
    {
        var req = new HttpRequestMessage(method, url);
        if (body is not null)
            req.Content = JsonContent.Create(body);
        if (ifMatch is not null)
            req.Headers.TryAddWithoutValidation("If-Match", $"\"{ifMatch}\"");
        if (ifNoneMatchStar)
            req.Headers.TryAddWithoutValidation("If-None-Match", "*");
        return req;
    }

    /// <summary>
    /// <b>F (CI).</b> AC-1.2, P-9. <c>PUT /api/admin/employees/{id}/hr-facts</c> (a create, <c>If-None-Match: *</c>, off the flex scheme from
    /// Monday 2 March 2026) waits on <c>(148, 1)</c>, holds only its virtual transaction id, and answers 200 once the lock is released.
    /// <para><b>Red conditions (on <c>19cf6280</c>, the HR-facts routes take no pay-inputs lock).</b> The save completes 200 while the
    /// test holds the lock, so <c>Assert.True(observed)</c> in <see cref="AssertWaitsFirstAsync"/> fails. A route that took the
    /// person's <c>users</c> row first would fail the granted-locks assertion.</para>
    /// </summary>
    [Fact]
    public async Task HrFactsPut_WaitsFirst_HoldsNothingElse()
    {
        var client = LocalHrClient(_host, HrFactsActorId, "STY01", "STY02");
        var person = await SeedPersonWithScheduledRowAsync(null);

        await AssertWaitsFirstAsync(
            () => client.SendAsync(HrFactsRequest(HttpMethod.Put, $"/api/admin/employees/{person}/hr-facts",
                new { effectiveFrom = "2026-03-02", onFlexScheme = false }, ifMatch: null, ifNoneMatchStar: true)),
            HttpStatusCode.OK, "the HR-facts save");
    }

    /// <summary>
    /// <b>F (CI).</b> AC-1.2, AC-1.3, P-9, P-14. <c>POST …/hr-facts/{factsId}/void</c> on the open row starting Wednesday 1 April 2026
    /// (after the clock; <c>If-Match: "1"</c>) waits on the lock, holds only its virtual transaction id, and answers 204 after the release.
    /// <para><b>Red conditions.</b> On <c>19cf6280</c> the route does not exist: the request answers 404 at once and
    /// <c>Assert.True(observed)</c> fails ("The request already answered 404"). Once it exists without the lock it completes 204 before
    /// it is observed waiting and the same assertion fails.</para>
    /// </summary>
    [Fact]
    public async Task HrFactsVoid_WaitsFirst_HoldsNothingElse()
    {
        var client = LocalHrClient(_host, HrFactsActorId, "STY01", "STY02");
        var person = await SeedPersonWithScheduledRowAsync(new DateOnly(2026, 4, 1));
        var factsId = await ScalarFactsIdAsync(person);

        await AssertWaitsFirstAsync(
            () => client.SendAsync(HrFactsRequest(HttpMethod.Post, $"/api/admin/employees/{person}/hr-facts/{factsId}/void",
                null, ifMatch: "1", ifNoneMatchStar: false)),
            HttpStatusCode.NoContent, "the HR-facts void");
    }

    /// <summary>
    /// <b>F (CI).</b> AC-1.2, AC-1.3, P-9, P-14. <c>POST …/hr-facts/{factsId}/replace</c> on the open row starting Wednesday 1 April 2026
    /// (replaced by off the flex scheme from Wednesday 15 April 2026; <c>If-Match: "1"</c>) waits on the lock, holds only its virtual
    /// transaction id, and answers 200 after the release.
    /// <para><b>Red conditions.</b> As the void: 404 at once on <c>19cf6280</c>; 200 before it is observed waiting once the route
    /// exists without the lock.</para>
    /// </summary>
    [Fact]
    public async Task HrFactsReplace_WaitsFirst_HoldsNothingElse()
    {
        var client = LocalHrClient(_host, HrFactsActorId, "STY01", "STY02");
        var person = await SeedPersonWithScheduledRowAsync(new DateOnly(2026, 4, 1));
        var factsId = await ScalarFactsIdAsync(person);

        await AssertWaitsFirstAsync(
            () => client.SendAsync(HrFactsRequest(HttpMethod.Post, $"/api/admin/employees/{person}/hr-facts/{factsId}/replace",
                new { effectiveFrom = "2026-04-15", onFlexScheme = false }, ifMatch: "1", ifNoneMatchStar: false)),
            HttpStatusCode.OK, "the HR-facts replace");
    }

    private async Task<Guid> ScalarFactsIdAsync(string person)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT facts_id FROM employee_hr_facts WHERE employee_id = @e", conn);
        cmd.Parameters.AddWithValue("e", person);
        return (Guid)(await cmd.ExecuteScalarAsync())!;
    }

    // ─── S150 TASK-15060-T (W2e-6, R-D75; ADR-043 D6): the two cap-exception write routes wait first, hold nothing else, and take their locks in order ───
    //
    // The cap-exception writer (grant, revoke) takes the pay-inputs lock exclusive as the first statement of each route's transaction, then
    // the person's reporting-tree advisory (hashtext('reporting-org-' || organisation)), then the person's unit-org advisory
    // (hashtext('unit-org-' || organisation)) (W2e-6's order). The read route takes none. Every request is a LocalHR of STY01 and STY02
    // who is not the subject (the org-scope arm admits them). The exception the revoke acts on is seeded by SQL BEFORE the test takes the
    // lock, so the request's only wait is the lock. The class clock is Thursday 5 March 2026; the month is March 2026.

    private const string CapExceptionActorId = "hr_s150_pil_capexc";

    private static HttpRequestMessage CapExceptionGrantRequest(string person) =>
        new(HttpMethod.Post, $"/api/flex-cap-exceptions/{person}") { Content = JsonContent.Create(new { year = 2026, month = 3 }) };

    private static HttpRequestMessage CapExceptionRevokeRequest(string person, Guid exceptionId)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, $"/api/flex-cap-exceptions/{person}/{exceptionId}/revoke");
        req.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        return req;
    }

    /// <summary>An ACTIVE exception of the person for March 2026 at version 1, by SQL; its id.</summary>
    private async Task<Guid> SeedCapExceptionAsync(string person)
    {
        var exceptionId = Guid.NewGuid();
        await ExecProfileSqlAsync(
            "INSERT INTO flex_cap_exceptions (exception_id, employee_id, year, month, decided_by, decided_via) VALUES (@id, @e, 2026, 3, 'S150-TEST', 'HR_SCOPE')",
            ("id", exceptionId), ("e", person));
        return exceptionId;
    }

    /// <summary>
    /// <b>F (CI).</b> W2e-6, R-D75 departure 3. <c>POST /api/flex-cap-exceptions/{id}</c> (March 2026) waits on <c>(148, 1)</c> as the
    /// transaction's first statement, holds only its virtual transaction id while it waits, and answers 201 once the lock is released.
    /// <para><b>Red conditions (on <c>bac5e7bb</c> the route does not exist).</b> The request answers 404 at once and
    /// <c>Assert.True(observed)</c> in <see cref="AssertWaitsFirstAsync"/> fails ("The request already answered 404"). A route that took
    /// the person's tree lock first would fail the granted-locks assertion.</para>
    /// </summary>
    [Fact]
    public async Task FlexCapExceptionGrant_WaitsFirst_HoldsNothingElse()
    {
        var client = LocalHrClient(_host, CapExceptionActorId, "STY01", "STY02");
        var person = await SeedPersonAsync(Cs, "STY01");

        await AssertWaitsFirstAsync(() => client.SendAsync(CapExceptionGrantRequest(person)), HttpStatusCode.Created, "the cap exception grant");
    }

    /// <summary>
    /// <b>F (CI).</b> W2e-6, R-D75 departure 3. <c>POST …/{exceptionId}/revoke</c> (<c>If-Match</c> "1") on an ACTIVE exception waits on
    /// the lock first, holds only its virtual transaction id, and answers 200 after the release.
    /// <para><b>Red conditions.</b> As the grant: 404 at once on <c>bac5e7bb</c>; completes before it is observed waiting once the route
    /// exists without the lock.</para>
    /// </summary>
    [Fact]
    public async Task FlexCapExceptionRevoke_WaitsFirst_HoldsNothingElse()
    {
        var client = LocalHrClient(_host, CapExceptionActorId, "STY01", "STY02");
        var person = await SeedPersonAsync(Cs, "STY01");
        var exceptionId = await SeedCapExceptionAsync(person);

        await AssertWaitsFirstAsync(() => client.SendAsync(CapExceptionRevokeRequest(person, exceptionId)), HttpStatusCode.OK, "the cap exception revoke");
    }

    /// <summary>
    /// <b>F (CI).</b> W2e-6's order, as far as <c>pg_locks</c> shows it: the grant takes the pay-inputs lock, THEN the person's
    /// reporting-tree advisory, THEN the person's unit-org advisory. The test holds the tree key and the unit key (and not the pay-inputs
    /// key), starts the request, and observes: first the request holds exactly the pay-inputs key among advisory locks and waits on the
    /// tree key; after the tree key is released it holds the pay-inputs key and the tree key and waits on the unit key; after the unit key
    /// is released it answers 201. The keys are read from the holders' own <c>pg_locks</c> rows, so no hash is recomputed here.
    /// <para><b>Red conditions (F).</b> At <c>bac5e7bb</c>: 404 at once, so the first observation fails. A writer that took the tree lock
    /// before the pay-inputs lock (<c>15060-T/L-19</c>) waits on the tree key while holding no advisory lock: the "holds exactly the
    /// pay-inputs key" assertion fails. One that took the unit key before the tree key fails the second observation.</para>
    /// </summary>
    [Fact]
    public async Task FlexCapExceptionGrant_TakesPayInputs_ThenTree_ThenUnitOrg()
    {
        var client = LocalHrClient(_host, CapExceptionActorId, "STY01", "STY02");
        var person = await SeedPersonAsync(Cs, "STY01");

        await AssertLockOrderAsync(() => client.SendAsync(CapExceptionGrantRequest(person)), HttpStatusCode.Created, "the cap exception grant");
    }

    /// <summary>
    /// <b>F (CI).</b> The revoke takes the same order (<see cref="FlexCapExceptionGrant_TakesPayInputs_ThenTree_ThenUnitOrg"/>), on its own
    /// call of the shared helper.
    /// <para><b>Red conditions (F).</b> As the grant's: 404 on <c>bac5e7bb</c>; <c>15060-T/L-19</c> applied to the revoke's lock sequence.</para>
    /// </summary>
    [Fact]
    public async Task FlexCapExceptionRevoke_TakesPayInputs_ThenTree_ThenUnitOrg()
    {
        var client = LocalHrClient(_host, CapExceptionActorId, "STY01", "STY02");
        var person = await SeedPersonAsync(Cs, "STY01");
        var exceptionId = await SeedCapExceptionAsync(person);

        await AssertLockOrderAsync(() => client.SendAsync(CapExceptionRevokeRequest(person, exceptionId)), HttpStatusCode.OK, "the cap exception revoke");
    }

    private async Task AssertLockOrderAsync(Func<Task<HttpResponseMessage>> send, HttpStatusCode success, string who)
    {
        await using var tree = await HeldKeyLock.AcquireAsync(Cs, "reporting-org-STY01");
        await using var unit = await HeldKeyLock.AcquireAsync(Cs, "unit-org-STY01");
        var request = send();

        // Step 1: the request holds the pay-inputs key and waits on the tree key.
        var pid = await WaitForSingleKeyWaiterAsync(request, tree.Key, who);
        Assert.Equal(new[] { "148/1/2" }, await GrantedAdvisoryKeysAsync(pid));
        Assert.Equal(tree.Key, Assert.Single(await WaitingAdvisoryKeysAsync(pid)));

        // Step 2: the tree key released, the request holds the pay-inputs and tree keys and waits on the unit key.
        await tree.ReleaseAsync();
        Assert.True(await PriorMonthExportRaceTests.WaitUntilAsync(
                async () => (await WaitingAdvisoryKeysAsync(pid)).SequenceEqual(new[] { unit.Key }), TimeSpan.FromSeconds(30), () => request.IsCompleted),
            $"{who} never waited on the unit-org key after the tree key was released (request status: {request.Status})");
        Assert.Equal(new[] { "148/1/2", tree.Key }.OrderBy(k => k, StringComparer.Ordinal), await GrantedAdvisoryKeysAsync(pid));

        // Step 3: the unit key released, the request finishes.
        await unit.ReleaseAsync();
        var rsp = await request;
        Assert.True(rsp.StatusCode == success,
            $"{who} should answer {(int)success} once every lock is released, got {(int)rsp.StatusCode}: {await rsp.Content.ReadAsStringAsync()}");
    }

    /// <summary>Waits until a backend waits on the single-key advisory lock <paramref name="key"/> and returns its pid.</summary>
    private async Task<int> WaitForSingleKeyWaiterAsync(Task<HttpResponseMessage> request, string key, string who)
    {
        int found = 0;
        var observed = await PriorMonthExportRaceTests.WaitUntilAsync(async () =>
        {
            foreach (var pid in await PayInputsLockTestKit.PidsAsync(Cs, PayInputsLockTestKit.WaitingOnSingleKeySql))
                if ((await WaitingAdvisoryKeysAsync(pid)).SequenceEqual(new[] { key }))
                {
                    found = pid;
                    return true;
                }
            return false;
        }, TimeSpan.FromSeconds(30), () => request.IsCompleted);
        var early = request.IsCompletedSuccessfully
            ? $" The request already answered {(int)request.Result.StatusCode}: {await request.Result.Content.ReadAsStringAsync()}"
            : string.Empty;
        Assert.True(observed,
            $"{who} was never observed waiting on the tree key {key} (request status: {request.Status}).{early}" + PriorMonthExportRaceTests.DescribeFault(request));
        return found;
    }

    private Task<string[]> GrantedAdvisoryKeysAsync(int pid) => AdvisoryKeysAsync(pid, granted: true);

    private Task<string[]> WaitingAdvisoryKeysAsync(int pid) => AdvisoryKeysAsync(pid, granted: false);

    /// <summary>The advisory locks one backend holds (or waits for), as <c>classid/objid/objsubid</c>, ordinal order. Relation and
    /// transaction-id locks are not listed: a read inside the transaction legitimately holds relation locks.</summary>
    private async Task<string[]> AdvisoryKeysAsync(int pid, bool granted)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT COALESCE(classid::bigint, -1) || '/' || COALESCE(objid::bigint, -1) || '/' || COALESCE(objsubid::int, -1) FROM pg_locks WHERE pid = @pid AND locktype = 'advisory' AND granted = @g",
            conn);
        cmd.Parameters.AddWithValue("pid", pid);
        cmd.Parameters.AddWithValue("g", granted);
        var keys = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            keys.Add(reader.GetString(0));
        keys.Sort(StringComparer.Ordinal);
        return keys.ToArray();
    }

    /// <summary>One single-key advisory lock <c>pg_advisory_xact_lock(hashtext(key))</c>, held on its own connection and transaction, released by
    /// commit and always rolled back on dispose. <see cref="Key"/> is the lock's own <c>classid/objid/objsubid</c> as <c>pg_locks</c> reports it
    /// for the holder, so a waiter's row is compared with it and no hash is recomputed in the test.</summary>
    private sealed class HeldKeyLock : IAsyncDisposable
    {
        private readonly NpgsqlConnection _conn;
        private readonly NpgsqlTransaction _tx;
        private bool _released;

        private HeldKeyLock(NpgsqlConnection conn, NpgsqlTransaction tx, string key)
        {
            _conn = conn;
            _tx = tx;
            Key = key;
        }

        public string Key { get; }

        public static async Task<HeldKeyLock> AcquireAsync(string connectionString, string name)
        {
            var conn = new NpgsqlConnection(connectionString);
            await conn.OpenAsync();
            var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await using (var lockCmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext(@k))", conn, tx))
            {
                lockCmd.Parameters.AddWithValue("k", name);
                await lockCmd.ExecuteNonQueryAsync();
            }
            await using var keyCmd = new NpgsqlCommand(
                "SELECT classid::bigint || '/' || objid::bigint || '/' || objsubid::int FROM pg_locks WHERE pid = pg_backend_pid() AND locktype = 'advisory' AND objsubid = 1 AND granted",
                conn, tx);
            var key = (string)(await keyCmd.ExecuteScalarAsync())!;
            return new HeldKeyLock(conn, tx, key);
        }

        public async Task ReleaseAsync()
        {
            if (_released)
                return;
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

    /// <summary>One whole-day paid day off of STY01 on Thursday 24 December 2026, given to all, by SQL; its id.</summary>
    private async Task<Guid> SeedCustomAsync(DateOnly validFrom, DateOnly? validTo)
    {
        var customId = Guid.NewGuid();
        await ExecProfileSqlAsync(
            """
            INSERT INTO customary_days (custom_id, org_id, single_date, kind, part, paid_mode, valid_from, valid_to, created_by)
            VALUES (@id, 'STY01', DATE '2026-12-24', 'PAID_DAY_OFF', 'WHOLE_DAY', 'GIVEN_TO_ALL', @from, @to, 'S150-TEST')
            """,
            ("id", customId), ("from", validFrom), ("to", (object?)validTo ?? DBNull.Value));
        return customId;
    }

    // ─── machinery (private; rows (2) and (3) of AC-PIL-e add their facts to this class) ───

    /// <summary>The held lock: a connection and open transaction that ran <c>pg_advisory_xact_lock(148, 1)</c>,
    /// released by commit and always by rollback on dispose, so a failed assertion never leaves it held.</summary>
    private sealed class HeldLock : IAsyncDisposable
    {
        private readonly NpgsqlConnection _conn;
        private readonly NpgsqlTransaction _tx;
        private bool _released;

        private HeldLock(NpgsqlConnection conn, NpgsqlTransaction tx)
        {
            _conn = conn;
            _tx = tx;
        }

        public static async Task<HeldLock> AcquireAsync(string connectionString)
        {
            var conn = new NpgsqlConnection(connectionString);
            await conn.OpenAsync();
            var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await using var cmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(148, 1)", conn, tx);
            await cmd.ExecuteNonQueryAsync();
            return new HeldLock(conn, tx);
        }

        public async Task ReleaseAsync()
        {
            if (_released)
                return;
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

    private async Task<IReadOnlyList<int>> WaitingPidsAsync()
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(WaitingPidsSql, conn);
        var pids = new List<int>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            pids.Add(reader.GetInt32(0));
        return pids;
    }

    private async Task AssertWaitsFirstAsync(
        Func<Task<HttpResponseMessage>> send, HttpStatusCode success, string who)
    {
        await using var held = await HeldLock.AcquireAsync(Cs);
        var request = send();

        var observed = await PriorMonthExportRaceTests.WaitUntilAsync(
            async () => (await WaitingPidsAsync()).Count > 0, TimeSpan.FromSeconds(30), () => request.IsCompleted);
        var early = request.IsCompletedSuccessfully
            ? $" The request already answered {(int)request.Result.StatusCode}: {await request.Result.Content.ReadAsStringAsync()}"
            : string.Empty;
        Assert.True(observed,
            $"{who} was never observed waiting on the pay-inputs lock (148, 1) (request status: {request.Status}). " +
            $"No writer takes the lock here, or the request ended before it.{early}" +
            PriorMonthExportRaceTests.DescribeFault(request));
        Assert.False(request.IsCompleted, $"{who} finished while the pay-inputs lock was still held.");

        var pids = await WaitingPidsAsync();
        var pid = Assert.Single(pids); // one waiter: the key is system-wide (ruling 5.6)

        await AssertHoldsNothingElseAsync(pid, who);

        await held.ReleaseAsync();
        var rsp = await request;
        Assert.True(rsp.StatusCode == success,
            $"{who} should answer {(int)success} once the lock is released, got {(int)rsp.StatusCode}: {await rsp.Content.ReadAsStringAsync()}");
    }

    /// <summary>For the waiting backend: among the granted locks only <c>virtualxid</c> (no relation, tuple,
    /// transactionid, page or other advisory row), and exactly one ungranted lock: the pay-inputs key.</summary>
    private async Task AssertHoldsNothingElseAsync(int pid, string who)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(HoldsSql, conn);
        cmd.Parameters.AddWithValue("pid", pid);
        var granted = new List<string>();
        var waiting = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var row = $"{reader.GetString(0)}/{reader.GetString(1)}/{reader.GetInt64(3)}/{reader.GetInt64(4)}/{reader.GetInt32(5)}";
            (reader.GetBoolean(2) ? granted : waiting).Add(row);
        }

        Assert.True(granted.All(g => g.StartsWith("virtualxid/", StringComparison.Ordinal)),
            $"{who} holds a lock other than its virtual transaction id while waiting for the pay-inputs lock: {string.Join("; ", granted)}");
        var only = Assert.Single(waiting);
        Assert.Equal("advisory/ExclusiveLock/148/1/2", only);
    }

    private async Task AssertCompletesWhileHeldAsync(
        Func<Task<HttpResponseMessage>> send, HttpStatusCode success, string who)
    {
        await using var held = await HeldLock.AcquireAsync(Cs);
        var request = send();

        var completed = await PriorMonthExportRaceTests.WaitUntilAsync(
            () => Task.FromResult(request.IsCompleted), TimeSpan.FromSeconds(30), () => false);
        Assert.True(completed, $"{who} is still waiting while the pay-inputs lock is held: it takes the lock.");
        var rsp = await request;
        Assert.True(rsp.StatusCode == success,
            $"{who} should answer {(int)success}, got {(int)rsp.StatusCode}: {await rsp.Content.ReadAsStringAsync()}");
        Assert.Empty(await WaitingPidsAsync());
    }

    // ─── fixtures ───

    // Row (2)'s request helpers (TASK-14823-T).

    /// <summary>A draft agreement config on (<paramref name="agreementCode"/>, OK24) through the real create route; its id and ETag version.</summary>
    private static async Task<(Guid Id, long Version)> CreateConfigDraftAsync(
        HttpClient client, string agreementCode, string description) // S150 TASK-15041 (RQ-j): the two drafts differ by description, was by the retired flex cap (100 and 150)
    {
        using var rsp = await client.PostAsJsonAsync("/api/agreement-configs", new
        {
            agreementCode,
            okVersion = "OK24",
            description,
            normModel = "WEEKLY_HOURS",
            weeklyNormHours = 37m,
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
        });
        var text = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.Created, $"the set-up draft create: {(int)rsp.StatusCode}: {text}");
        var id = System.Text.Json.JsonDocument.Parse(text).RootElement.GetProperty("configId").GetGuid();
        return (id, long.Parse(rsp.Headers.ETag!.Tag.Trim('"'), CultureInfo.InvariantCulture));
    }

    /// <summary>An override write body for (AC, OK24, <paramref name="positionCode"/>): the weekly norm (the override's one
    /// field; S150 TASK-15072-T: the body set the retired norm period) and the date, each null when omitted.</summary>
    private static object OverrideBody(string positionCode, decimal? weeklyNormHours = null, string? appliesFrom = null) => new
    {
        agreementCode = "AC",
        okVersion = "OK24",
        positionCode,
        weeklyNormHours,
        appliesFrom,
        description = "S148 pay-inputs lock census",
    };

    /// <summary>
    /// The fact's own (AC, OK24, <paramref name="positionCode"/>) override, created through the route in the set-up (the
    /// seeded overrides retired with the norm period they set, TASK-15072): its id and its head version off the ETag.
    /// </summary>
    private async Task<(Guid Id, long Version)> CreateOwnOverrideAsync(
        HttpClient client, string positionCode, decimal? weeklyNormHours, string? appliesFrom)
    {
        using var rsp = await client.PostAsJsonAsync("/api/admin/position-overrides", OverrideBody(positionCode, weeklyNormHours, appliesFrom));
        var text = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.Created, $"the set-up override create: {(int)rsp.StatusCode}: {text}");
        var id = System.Text.Json.JsonDocument.Parse(text).RootElement.GetProperty("overrideId").GetGuid();
        return (id, long.Parse(rsp.Headers.ETag!.Tag.Trim('"'), CultureInfo.InvariantCulture));
    }

    /// <summary>An override's CURRENT head version.</summary>
    private async Task<long> OverrideVersionAsync(Guid overrideId)
        => await ScalarLongAsync(Cs, $"SELECT version FROM position_override_configs WHERE override_id = '{overrideId}'");

    // S150 TASK-15041 (RQ-j): the profile body's one member is maxOvertimeHoursPerPeriod, was the retired flex cap (the same 30 and the same R1 20 / R2 25 seeds).
    /// <summary>The local-profile PUT for (<paramref name="orgId"/>, HK, OK24) with <c>maxOvertimeHoursPerPeriod</c> only: <c>If-Match "n"</c>, or <c>If-None-Match: *</c> when null.</summary>
    private static async Task<HttpResponseMessage> PutProfileAsync(
        HttpClient client, string orgId, long? ifMatchVersion, string effectiveFrom, decimal maxOvertimeHoursPerPeriod)
    {
        var req = new HttpRequestMessage(HttpMethod.Put, $"/api/config/{orgId}/profile/HK/OK24")
        {
            Content = JsonContent.Create(new { effectiveFrom, maxOvertimeHoursPerPeriod }),
        };
        if (ifMatchVersion is { } version)
            req.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        else
            req.Headers.TryAddWithoutValidation("If-None-Match", "*");
        return await client.SendAsync(req);
    }

#pragma warning disable CA2100 // each sql is a literal at its call site; values flow through parameters (QUAL-073).
    private async Task ExecProfileSqlAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        await cmd.ExecuteNonQueryAsync();
    }
#pragma warning restore CA2100

    private Task<long> VersionAsync(string userId) =>
        ScalarLongAsync(Cs, "SELECT version FROM users WHERE user_id = @u", ("u", userId));

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string url, object? body, long ifMatchVersion)
    {
        var req = new HttpRequestMessage(method, url);
        if (body is not null)
            req.Content = JsonContent.Create(body);
        req.Headers.TryAddWithoutValidation("If-Match", $"\"{ifMatchVersion}\"");
        return await client.SendAsync(req);
    }

    /// <summary>A create-only PUT (<c>If-None-Match: *</c>, no <c>If-Match</c>) with a JSON body.</summary>
    private static async Task<HttpResponseMessage> SendCreateAsync(HttpClient client, string url, object body)
    {
        var req = new HttpRequestMessage(HttpMethod.Put, url) { Content = JsonContent.Create(body) };
        req.Headers.TryAddWithoutValidation("If-None-Match", "*");
        return await client.SendAsync(req);
    }

    /// <summary>A leaver ending 28 February 2026 (users.version stays 1: a direct seed) with a SETTLED TERMINATION
    /// settlement for ferieår 2025 written by the real settlement service, as the reversal endpoint fixtures do.</summary>
    private async Task<string> SeedSettledLeaverAsync()
    {
        var employeeId = await SeedPersonAsync(Cs, "STY01");
        await using (var conn = new NpgsqlConnection(Cs))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """
                UPDATE users SET employment_end_date = @endDate, is_active = FALSE,
                                 end_date_deactivated = TRUE, updated_at = NOW()
                WHERE user_id = @id
                """, conn);
            cmd.Parameters.AddWithValue("id", employeeId);
            cmd.Parameters.AddWithValue("endDate", LeaverEnd);
            await cmd.ExecuteNonQueryAsync();
        }

        var service = _host.Services.GetRequiredService<VacationSettlementService>();
        await using var settleConn = _host.Services.GetRequiredService<DbConnectionFactory>().Create();
        await settleConn.OpenAsync();
        await using var tx = await settleConn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var outcome = await service.SettleAsync(employeeId, "VACATION", LeaverFerieaar, "TERMINATION", settleConn, tx);
        await tx.CommitAsync();
        Assert.True(outcome.DidSettle, "the TERMINATION settle drive must produce the settled row");
        return employeeId;
    }
}

/// <summary>
/// S150 TASK-15004-T (AC-0.8; BC-11; r3.1 REF:151, REF:280; owner R3, R23; brief obligation 11) - the STATIC census of
/// every pay-inputs lock call site, each with its re-derivation disposition. It lives in its own class, without the
/// Docker trait of <see cref="PayInputsLockCensusTests"/>, because it reads source files and needs no database: it runs
/// in the local <c>Category!=Docker</c> suite.
///
/// <para><b>In plain language.</b> The pay-inputs lock is the one lock every writer of a dated pay input takes first.
/// From S150 a writer that changes what a past day is worth must also recount the vacation days it touches, in the same
/// transaction. This test lists every place in <c>src</c> that takes the lock and says, for each, whether it recounts
/// ("REDERIVES") or why it does not ("EXCLUDED" with the reason). A new place that takes the lock, or one that stops,
/// fails the test until its disposition is written here, so a writer cannot start taking the lock without someone
/// deciding whether it owes a recount.</para>
///
/// <para><b>The counting rule.</b> A call site is a line of a <c>*.cs</c> file under <c>src</c> that contains
/// <c>PayInputsLock.AcquireExclusiveAsync</c> or <c>PayInputsLock.AcquireSharedAsync</c> and whose trimmed text does not
/// start with <c>//</c>. That one rule excludes every doc-comment <c>&lt;see cref&gt;</c> hit (they sit on <c>///</c> lines:
/// <c>EmployeeConsumptionLock.cs</c>, <c>PayrollExportRecordRepository.cs</c>, <c>PeriodCalculationService.cs</c>). The
/// declaring file <c>PayInputsLock.cs</c> is skipped. A line naming some other <c>PayInputsLock.Acquire*</c> method is an
/// unclassified site and fails the test. The expected result after S150 W2e is <b>23 exclusive and 3 shared</b>
/// (S150 P-9, REF:170: the 14 of W0 plus the four customary-day routes and the three HR-facts routes; S150 W2e-6, R-D75: plus the two write
/// routes of the flex-cap exception writer, one site each; at the pre-W0 head it was 13 and 2: <c>git grep -n "PayInputsLock.Acquire" -- src</c>).</para>
///
/// <para><b>Kind F</b> on <c>43228bf7</c>, where the user creation and the shared reversal take are absent (13 and 2).
/// Red conditions: a site added or removed without its row here, a changed mode, or a total other than 23 and 3.
/// S150 TASK-15012-T (P-9, REF:170) added the <c>EmployeeHrFactsEndpoints.cs</c> row (Exclusive x3: PUT, void, replace); on <c>93e09b43</c>
/// without it the table is red with "Without a disposition: [EmployeeHrFactsEndpoints.cs Exclusive x3 (table: 0)]", and on <c>19cf6280</c>,
/// where the HR-facts routes take no lock, with it the table is red the other way round ("In the table but not found").
/// S150 TASK-15011-T (P-9, REF:170) added the <c>CustomaryDayEndpoints.cs</c> row. Against <c>f717007d</c>, where the customs routes
/// take no lock, the same table is red the other way round ("In the table but not found: [CustomaryDayEndpoints.cs Exclusive x4
/// (found 0)]"; total 14, not 18). On <c>cfa87b44</c> with the old table it was "Without a disposition: [CustomaryDayEndpoints.cs
/// Exclusive x4 (table: 0)]". S150 R-D68: from W2d (TASK-15051) the customs row is a re-deriving one and says REDERIVES, so the
/// test requires the literal <c>Rederive</c> in the endpoint file (<c>RederiveAndListAsync</c>); until then it avoided the word on purpose, the file saying only "re-derives".</para>
/// </summary>
public sealed class PayInputsLockCallSiteCensusTests
{
    private const string Rederives = "REDERIVES";

    private sealed record Site(string File, string Mode, int Count, string Disposition);

    /// <summary>The dispositions, from the spec (REF:151, the per-writer table of the plan, R3, R23); never from a run.</summary>
    private static readonly Site[] Expected =
    {
        // Exclusive, 23. // S150 P-9 (REF:170): the four customary-day routes and the three HR-facts routes are seven new exclusive sites;
        // S150 W2e-6, R-D75: the flex-cap exception writer's two write routes (grant, revoke) are two more.
        new("src/Backend/StatsTid.Backend.Api/Endpoints/AdminEndpoints.cs", "Exclusive", 3,
            "user creation (R23): EXCLUDED, no rows to re-derive, the lock keeps coverage stable; user edit and agreement-code route: REDERIVES"),
        new("src/Backend/StatsTid.Backend.Api/Endpoints/AgreementConfigEndpoints.cs", "Exclusive", 1, Rederives + " (publish)"),
        new("src/Backend/StatsTid.Backend.Api/Endpoints/ConfigEndpoints.cs", "Exclusive", 1, Rederives + " (local profile)"),
        // S150 P-9 (REF:170): the customs writer (create, withdraw, reinstate, void: one site each) takes the lock first and
        // lists the paid months and settled years it reaches.
        // S150 R-D68: from W2d (TASK-15051) it also re-derives the quota use of the days it changes (REF:151: "the customs writer re-derives quota
        // use for its scope"), so the row is no longer EXCLUDED (R-D24's text, which named the interim) but a re-deriving one: its disposition carries
        // the word REDERIVES, and the test then requires the literal Rederive in the endpoint file. The counts stay 21 exclusive and 3 shared.
        new("src/Backend/StatsTid.Backend.Api/Endpoints/CustomaryDayEndpoints.cs", "Exclusive", 4,
            Rederives + " (customs: create, withdraw, reinstate, void)"),
        // S150 W2e-6, R-D75 (REF:151, ADR-043 D6): the cap exception writer (grant, revoke: one site each, each the transaction's first
        // statement; the read route takes no lock) lists the paid months it reaches and re-derives nothing, because a cap exception is
        // not allocation.
        new("src/Backend/StatsTid.Backend.Api/Endpoints/FlexCapExceptionEndpoints.cs", "Exclusive", 2,
            "EXCLUDED: a cap exception is not allocation"),
        // S150 P-9 (REF:170): the HR-facts writer (PUT, void, replace: one site each) takes the lock first and lists the paid months
        // a membership change reaches; REF:151: "membership is not allocation", so it re-derives nothing.
        new("src/Backend/StatsTid.Backend.Api/Endpoints/EmployeeHrFactsEndpoints.cs", "Exclusive", 3,
            "EXCLUDED: membership is not allocation"),
        new("src/Backend/StatsTid.Backend.Api/Endpoints/EmployeeProfileEndpoints.cs", "Exclusive", 2,
            "profile PUT: REDERIVES; profile close: EXCLUDED, no profile after it"),
        new("src/Backend/StatsTid.Backend.Api/Endpoints/EmploymentDateEndpoints.cs", "Exclusive", 2,
            "EXCLUDED: the strand guard, the date PUTs re-derive nothing"),
        new("src/Backend/StatsTid.Backend.Api/Endpoints/PositionOverrideEndpoints.cs", "Exclusive", 4, Rederives + " (the four override writes)"),
        new("src/Infrastructure/StatsTid.Infrastructure/SettlementReversalService.cs", "Exclusive", 1,
            Rederives + " (reversal with an end-date correction)"),
        // Shared, 3.
        new("src/Infrastructure/StatsTid.Infrastructure/SettlementReversalService.cs", "Shared", 1,
            Rederives + " (reversal without an end-date correction, R3)"),
        new("src/Integrations/StatsTid.Integrations.Payroll/Services/PayrollExportService.cs", "Shared", 1,
            "EXCLUDED: the export writes no quota use"),
        new("src/Integrations/StatsTid.Integrations.Payroll/Services/RetroactiveCorrectionService.cs", "Shared", 1,
            "EXCLUDED: the correction writes no quota use"),
    };

    [Fact]
    public void EveryPayInputsLockCallSite_HasADisposition()
    {
        var root = LocateRepoRoot();
        var found = new Dictionary<(string File, string Mode), int>();
        var unclassified = new List<string>();
        foreach (var path in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(root, path).Replace('\\', '/');
            if (rel.Contains("/bin/", StringComparison.Ordinal) || rel.Contains("/obj/", StringComparison.Ordinal)
                || rel.EndsWith("/PayInputsLock.cs", StringComparison.Ordinal))
                continue;
            var lineNo = 0;
            foreach (var raw in File.ReadLines(path))
            {
                lineNo++;
                if (!raw.Contains("PayInputsLock.Acquire", StringComparison.Ordinal) || raw.TrimStart().StartsWith("//", StringComparison.Ordinal))
                    continue;
                var mode = raw.Contains("PayInputsLock.AcquireExclusiveAsync", StringComparison.Ordinal) ? "Exclusive"
                    : raw.Contains("PayInputsLock.AcquireSharedAsync", StringComparison.Ordinal) ? "Shared"
                    : null;
                if (mode is null)
                {
                    unclassified.Add($"{rel}:{lineNo}");
                    continue;
                }
                found[(rel, mode)] = found.GetValueOrDefault((rel, mode)) + 1;
            }
        }

        Assert.True(unclassified.Count == 0, "a PayInputsLock.Acquire* site of an unknown mode: " + string.Join(", ", unclassified));

        var expected = Expected.ToDictionary(s => (s.File, s.Mode), s => s.Count);
        var undisposed = found.Where(f => !expected.ContainsKey(f.Key) || expected[f.Key] != f.Value)
            .Select(f => $"{f.Key.File} {f.Key.Mode} x{f.Value} (table: {(expected.TryGetValue(f.Key, out var n) ? n : 0)})");
        var stale = expected.Where(e => !found.ContainsKey(e.Key)).Select(e => $"{e.Key.File} {e.Key.Mode} x{e.Value} (found 0)");
        Assert.True(!undisposed.Any() && !stale.Any(),
            "the call sites and the disposition table differ. Without a disposition: [" + string.Join("; ", undisposed)
            + "]. In the table but not found: [" + string.Join("; ", stale) + "].");

        Assert.Multiple(
            // S150 P-9 (REF:170): 14 + the four customary-day routes + the three HR-facts routes; S150 W2e-6, R-D75: + the cap exception's two write routes.
            () => Assert.Equal(23, found.Where(f => f.Key.Mode == "Exclusive").Sum(f => f.Value)),
            () => Assert.Equal(3, found.Where(f => f.Key.Mode == "Shared").Sum(f => f.Value)));

        // A REDERIVES disposition is evidence-checked: its file names a re-derivation. (The excluded files need none;
        // AdminEndpoints.cs and EmployeeProfileEndpoints.cs mix both, and the table says which site is which.)
        foreach (var site in Expected.Where(s => s.Disposition.Contains(Rederives, StringComparison.Ordinal)))
        {
            var text = File.ReadAllText(Path.Combine(root, site.File));
            Assert.True(text.Contains("Rederive", StringComparison.Ordinal),
                $"{site.File} is dispositioned {Rederives} but never names a re-derivation.");
        }
    }

    private static string LocateRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "StatsTid.sln")))
            dir = dir.Parent;

        Assert.NotNull(dir);
        return dir!.FullName;
    }
}
